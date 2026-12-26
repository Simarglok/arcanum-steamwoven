using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Items;

namespace Arcanum.Session;

/// <summary>ARC-COMBAT-5707: what the encumbrance of an NPC is read from beside its list: its life target and its 28 stored base stats (the session lays a follower's saved sheet over them).</summary>
public sealed record SessionNpcLoadFacts(SessionLifeTarget Target, IReadOnlyList<int> Stored);

/// <summary>
/// ARC-COMBAT-5707 (the insertion 0x466640 and the removal 0x467860, ledger WE7): an item that enters or leaves an NPC's list recalculates its encumbrance as the hero's does (<see cref="GameSessionOwner.QueryHeroEncumbranceChange"/>).
/// The inventory's stores tell the session the NPC before its list changes: the added lists (<see cref="InventoryDomain.NpcListChanging"/>), the taken map items (<see cref="TakenItems.Changing"/>) and the dropped ones
/// (<see cref="SessionMapChanges.DropChanging"/>), so every way an item moves passes here, whichever call moved it. The first word in a revision keeps what the list held; the revision compares the levels.
/// </summary>
public sealed partial class GameSessionOwner
{
    // An NPC whose list changes in this revision: what it held before, whether an item entered or left, whether a held stack grew in place.
    private sealed class NpcListMark(CarriedItem[] before)
    {
        internal CarriedItem[] Before { get; } = before;
        internal bool Listed { get; set; }
        internal bool Merged { get; set; }
    }

    private readonly SortedDictionary<string, NpcListMark> _npcListMarks = new(StringComparer.Ordinal);

    /// <summary>
    /// The facts of an NPC the host can build, by identity, or null for one it has no combat values of. Asked only for an NPC whose load changed. Not state: set again after a restore; without it no item move recalculates an NPC.
    /// </summary>
    public Func<string, SessionNpcLoadFacts?>? NpcLoadFacts
    {
        get => _npcLoadFacts;
        set { _npcLoadFacts = value; _npcLevels.Clear(); }
    }

    private Func<string, SessionNpcLoadFacts?>? _npcLoadFacts;

    // ARC-COMBAT-5726: what an NPC's level is read from: the item moves (any list's: they are few), the seeds, the actor's map, the writes into stored stats, and the NPC's own effect list (by reference), sheet, poison and crippled legs.
    private readonly record struct NpcLevelStamp(long ItemMoves, long Seeds, int Map, long StatWrites, object? Effects, AdvancementSheet? Sheet, bool Lives, int Poison, bool Crippled);

    // No saved state. The aptitude is null for a list without magic weight, which no sector changes.
    private readonly Dictionary<string, (NpcLevelStamp Stamp, int? Aptitude, int Level)> _npcLevels = new(StringComparer.Ordinal);
    private long _itemMoves;

    /// <summary>ARC-COMBAT-5726: how often <see cref="QueryNpcEncumbranceLevel"/> read a list instead of answering what it knew (tests).</summary>
    internal long NpcLevelReads { get; private set; }

    /// <summary>
    /// ARC-COMBAT-5726: the encumbrance level of an NPC now, as <see cref="QueryNpcCarry"/> reads it from its list in the attached seeds and its stats (<see cref="NpcLoadFacts"/>), for the run decisions of a crowd: the level is kept until an
    /// item moves or the NPC's stats change, so a call is a few lookups. 0 when it cannot be read (no attached seed lists the NPC, or the host has no facts of it).
    /// </summary>
    /// <remarks>The level 0x45F790.</remarks>
    public int QueryNpcEncumbranceLevel(string npc)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(npc);
        if (_npcLoadFacts is not { } ask || !NpcEffectEntity(npc)) return 0;
        LifeState? life = _life.Critters.TryGetValue(npc, out var record) ? record.State : null;
        var stamp = new NpcLevelStamp(_itemMoves, _inventory.SeedGeneration, _actor.Map.RuntimeMap, _maps.IndexedWriteCount, _effects.Critters.GetValueOrDefault(npc),
            _advancement.Npcs.TryGetValue(npc, out var levelled) ? levelled.Sheet : null, life is not null, life?.PoisonLevel ?? 0, life?.Conditions.HasFlag(LifeConditions.CrippledLegsBoth) == true);
        if (_npcLevels.TryGetValue(npc, out var known) && known.Stamp == stamp && (known.Aptitude is not { } at || at == (NpcSectorAptitude?.Invoke(npc) ?? 0))) return known.Level;
        NpcLevelReads++;
        // An unlisted NPC stays at 0 until a seed is attached; one the host cannot build now is asked again.
        var level = 0;
        int? aptitude = null;
        if (NpcCarriedItems(NpcCarryMap(_actor.Map, npc), npc) is { } items)
        {
            if (ask(npc) is not { } facts) return 0;
            var stored = NpcStatsOverSheet(npc, facts.Stored);
            if (stored.Count > 0 && NpcCarryStats(facts.Target, stored, stored[0]) is { } stats && NpcCarry(items, stats) is { } carry) level = carry.Level;
            if (items.Any(item => item.MagicWeight != 0)) aptitude = NpcSectorAptitude?.Invoke(npc) ?? 0;
        }
        _npcLevels[npc] = (stamp, aptitude, level);
        return level;
    }

    private void WatchNpcLists()
    {
        _inventory.NpcListChanging = npc => { _itemMoves++; MarkNpcList(npc, listed: true); };
        _inventory.Taken.Changing = item => { _itemMoves++; MarkSeedHolder(item); };
        _maps.DropChanging = item => { _itemMoves++; MarkSeedHolder(item); };
        _inventory.StackChanging = stack =>
        {
            // The hero's own shots and stacks change no NPC's load.
            if (NpcHolding(stack.Entity) is not null) _itemMoves++;
            // Only a stack that grows: units spent or split off recalculate nothing (WEA1), as with the hero's.
            if (NpcLoadFacts is not null && NpcHolding(stack.Entity) is { } npc && stack.Units > HeldUnits(stack.Entity)) MarkNpcList(npc, listed: false);
        };
    }

    // The NPC whose list holds the item now (an added one's holder, else the seed's NPC it is still with), or null.
    private string? NpcHolding(string item) =>
        _inventory.NpcOf(item) is { } holder ? _inventory.Lists.IsContainer(holder) ? null : holder
            : _inventory.Taken.Contains(item) ? null : SeedNpcOf(item);

    // The units a stack holds: its record's, else the map data's; a stack just added has none yet and entered the list already.
    private int HeldUnits(string stack) => _inventory.Ammo.TryGetValue(stack, out var record) ? record.Units
        : _inventory.Seeds.Values.Select(seed => seed.Items.TryGetValue(stack, out var row) ? row.Facts.Quantity : null).FirstOrDefault(units => units is not null) ?? 0;

    private string? SeedNpcOf(string item)
    {
        foreach (var seed in _inventory.Seeds.Values)
            if (seed.HolderOf.TryGetValue(item, out var holder)) return seed.Holders[holder].Kind == SessionHolderKind.Npc ? holder : null;
        return null;
    }

    private void MarkSeedHolder(string item)
    {
        if (NpcLoadFacts is not null && SeedNpcOf(item) is { } npc) MarkNpcList(npc, listed: true);
    }

    private void MarkNpcHolderOf(string item)
    {
        if (NpcLoadFacts is not null && NpcHolding(item) is { } npc) MarkNpcList(npc, listed: true);
    }

    private void MarkNpcList(string npc, bool listed)
    {
        if (NpcLoadFacts is null) return;
        if (!_npcListMarks.TryGetValue(npc, out var mark))
        {
            // A list the session cannot read (no attached seed has the NPC) has no level to compare.
            if (NpcCarriedItems(NpcCarryMap(_actor.Map, npc), npc) is not { } held) return;
            _npcListMarks.Add(npc, mark = new(held));
        }
        if (listed) mark.Listed = true; else mark.Merged = true;
    }

    /// <summary>
    /// The recalculation of the NPCs whose list changed in this revision (0x45F820, WE5): the level of the list before against the level now, both by the NPC's stats now, and only a changed level writes. A stack that grew in place
    /// counts as the hero's does (WEA1: not under the Original setting). No revision of its own. An NPC no attached seed lists, one the host has no facts of and a level without the rule of effect 158 stay as they are.
    /// </summary>
    private void SettleNpcEncumbrance()
    {
        if (_npcListMarks.Count == 0) return;
        var marks = _npcListMarks.ToArray();
        _npcListMarks.Clear();
        foreach (var (npc, mark) in marks) SettleNpcList(npc, mark);
    }

    // The list changes so far of an NPC whose effect list is about to change in the same revision: they are settled by the strength it has still, and the next list change is compared from here on, as the original goes item by item.
    private void SettleNpcListBeforeEffects(string npc)
    {
        if (_npcListMarks.Remove(npc, out var mark)) SettleNpcList(npc, mark);
    }

    private void SettleNpcList(string npc, NpcListMark mark)
    {
        if (!mark.Listed && (!mark.Merged || _rules.Items.EncumbranceLagsOnStackMerge)) return;
        var listed = NpcCarryMap(_actor.Map, npc);
        // Most moves change no weight (gold, a list put back as it was): the host is asked only when one did.
        if (NpcCarriedItems(listed, npc) is not { } now || SameLoad(mark.Before, now) || NpcLoadFacts?.Invoke(npc) is not { } facts) return;
        var stored = NpcStatsOverSheet(npc, facts.Stored);
        if (stored.Count == 0 || NpcCarryStats(facts.Target, stored, stored[0]) is not { } stats || NpcCarry(mark.Before, stats) is not { } before || NpcCarry(now, stats) is not { } after) return;
        if (before.Level != after.Level && EncumbranceRule() is { } rule) RecalculateNpcEncumbrance(facts.Target, NpcTimerMap(npc, listed), rule, after.Level, revise: false);
    }

    // Whether a change of an effect list can move the strength: the rule it adds, or one of those it may remove (by number, else any the list has).
    private static bool TouchesStrength(NpcEffectOp op, IReadOnlyDictionary<int, SessionEffectDefinition> definitions)
    {
        static bool Touches(SessionEffectDefinition rule) => EffectDomain.Stats(rule) is { } stats && stats.Modifiers.Any(modifier => modifier.Stat == CharacterStat.Strength);
        return op.Add is { } rule ? Touches(rule) : op.RemoveNumber is { } number ? definitions.TryGetValue(number, out var known) && Touches(known) : definitions.Values.Any(Touches);
    }

    // An NPC's effective strength and encumbrance level now, or null when the host or the seeds cannot give them.
    private (int Strength, int Level, SessionMapId Listed)? NpcStrengthLoad(SessionLifeTarget target)
    {
        if (NpcLoadFacts is not { } ask || target.Entity is not { } npc) return null;
        var listed = NpcCarryMap(_actor.Map, npc);
        if (NpcCarriedItems(listed, npc) is not { } items || ask(npc) is not { } facts) return null;
        var stored = NpcStatsOverSheet(npc, facts.Stored);
        if (stored.Count == 0 || NpcCarryStats(target, stored, stored[0]) is not { } stats || NpcCarry(items, stats) is not { } carry) return null;
        return (stats.Strength, carry.Level, listed);
    }

    // The effect add and removal's own recalculation (0x4E9F70, 0x4EA520): only when the effective strength moved, and then as an item's. An effect on the carry weight or the aptitude alone recalculates nothing. Effect 158 changes the speed, so it calls no second one.
    private void SettleNpcStrength(SessionLifeTarget target, (int Strength, int Level, SessionMapId Listed) before)
    {
        if (NpcStrengthLoad(target) is not { } after || after.Strength == before.Strength || after.Level == before.Level || EncumbranceRule() is not { } rule) return;
        RecalculateNpcEncumbrance(target, NpcTimerMap(target.Entity!, after.Listed), rule, after.Level, revise: false);
    }

    private static bool SameLoad(CarriedItem[] before, CarriedItem[] now) => before.Where(Weighs).SequenceEqual(now.Where(Weighs));

    private static bool Weighs(CarriedItem item) => item.Type != CarryRules.GoldType && (item.Weight != 0 || item.MagicWeight != 0);

    // The map an NPC's timer belongs to: the one it stands on, the hero's for a companion that came along, else (one that waits, ARC-COMBAT-5710) the one its records place it on, else the map that lists it.
    private SessionMapId NpcTimerMap(string npc, SessionMapId listed) => _party.Order.Contains(npc) ? _actor.Map : RecordedNpcMap(_maps, npc) ?? listed;

    // The map the records place an NPC on: its away record's (npc.map), else the one its companion cell is recorded on; null for one that stands where its map data puts it.
    private static SessionMapId? RecordedNpcMap(SessionMapChanges maps, string npc)
    {
        foreach (var (_, away) in maps.RecordsOf(npc, AwayMapProperty))
            if (away is >= 1 and <= int.MaxValue) return new((int)away);
        return maps.RecordMap(MapChangeKey.ForEntity(npc, CompanionCellProperty));
    }

    // ARC-COMBAT-5710: a build before it set a waiting follower's encumbrance timer on the hero's map, and the drain there left its recovery timer beside it. A load puts every timer of the one-map rule (OneMapKinds: the life, wait, decay
    // and focus timers, always together, so a load never splits them) of a waiting follower on the map the records place it on, and those of one that follows again on the hero's map when the records place it there. Deadlines and
    // values stay; a follower no record places keeps its timers as saved (ReturnWaitingTimers finds it by its list).
    private static SessionPendingEvent OnFollowersMap(SessionPendingEvent pending, PartyDomain party, SessionMapChanges maps, int actorMap)
    {
        if (!OneMapKinds.Contains(pending.Kind) || pending.Entities.IsDefault || pending.Entities.Length != 1 || pending.Entities[0] is not { Map: >= 1 } at || !SessionValidation.Entity(at.Code)) return pending;
        var standing = party.Get(at.Code).Standing;
        if (standing == CompanionStanding.Free || RecordedNpcMap(maps, at.Code) is not { } stands || stands.RuntimeMap == at.Map || standing == CompanionStanding.Following && stands.RuntimeMap != actorMap) return pending;
        return pending with { Entities = [at with { Map = stands.RuntimeMap }] };
    }

    // ARC-COMBAT-5710: before a pass: the timers of a waiting follower whose encumbrance timer is due on the hero's map although it waits on another go to the map it waits on, so nothing drains here.
    private void ReturnWaitingTimers(long now)
    {
        if (!_events.HasPending(SessionEventKinds.NpcEncumbrance)) return;
        var here = _actor.Map;
        var moved = false;
        foreach (var due in _events.QueryPending(SessionEventKinds.NpcEncumbrance))
        {
            var at = due.Payload.Entities[0];
            if (due.DeadlineMs > now || at.Map != here.RuntimeMap || _party.Get(at.Code).Standing != CompanionStanding.Waiting) continue;
            var stands = NpcTimerMap(at.Code, NpcCarryMap(here, at.Code));
            if (stands != here && _events.Relocate(here.RuntimeMap, stands.RuntimeMap, e => e.Code == at.Code, OneMapKinds.Contains) is { Failure: GameEventFailure.None, Moved.Length: > 0 }) moved = true;
        }
        if (moved && _revision < long.MaxValue) Revise();
    }
}
