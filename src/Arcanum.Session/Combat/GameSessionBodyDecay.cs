using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>What the Decay Dead Bodies event of a critter came to (ARC-WORLD-1158, ledger PO10).</summary>
public enum SessionBodyDecayOutcome
{
    /// <summary>The body's inventory left it (<see cref="SessionBodyDecayFiring.Dropped"/> items lie on the ground, <see cref="SessionBodyDecayFiring.Destroyed"/> were destroyed) and the critter is destroyed.</summary>
    Removed,
    /// <summary>The critter is not dead (healed back to life): the original answers an error line and leaves it; the event is consumed.</summary>
    Alive,
    /// <summary>The session could not remove the body yet (no place for it from the host, or a budget): the event is scheduled again a minute on.</summary>
    Postponed,
    /// <summary>The session could not remove the body and the event queue had no room to wait: the event is gone and the body stays.</summary>
    Lost,
    /// <summary>ARC-SCRIPT-4203 (ledger BD8): the body's destroy script (point 2) kept it. The inventory has left it, the event is consumed and nothing schedules another, so the body stays.</summary>
    Kept,
}

/// <summary>A Decay Dead Bodies event that came due (ARC-WORLD-1158): the critter, its map, what it came to and the counts of its inventory's items placed on the ground and destroyed.</summary>
public sealed record SessionBodyDecayFiring(GameEvent Event, SessionMapId Map, string Entity, SessionBodyDecayOutcome Outcome)
{
    public int Dropped { get; init; }
    public int Destroyed { get; init; }
    /// <summary>ARC-SCRIPT-2879: the remove-item scripts (28) the walk ran, one per item with the point, with the corpse as the triggerer.</summary>
    public SessionPassRemovals Removals { get; init; } = SessionPassRemovals.None;
}

/// <summary>
/// ARC-WORLD-1158: a pass world that knows where a dead critter's body lies (the shown map's AI host: the cell the NPC stands on now, a created critter's or a map NPC's). The Decay Dead Bodies event
/// asks it where the body's inventory is dropped; a world without it makes a created critter's own cell or a companion's recorded one stand in, and any other critter's body waits a minute (the event is scheduled again).
/// </summary>
public interface ISessionBodyWorld : ISessionEventWorld
{
    CellCoord? BodyCell(SessionMapId map, string entity);

    /// <summary>
    /// ARC-SCRIPT-4203 (0x45EB50 → 0x43CCA0, ledger BD8): the object destroy's first step, asked after the body's inventory has left it and before anything of the destroy: the host runs the critter's destroy
    /// script (point 2) when it has one. False: the critter is not destroyed (the script skipped the default, or its run did not apply). A world without scripts destroys.
    /// </summary>
    bool BodyMayDestroy(SessionMapId map, string entity) => true;
}

public sealed partial class GameSessionOwner
{
    /// <summary>The map change a script's destroy of a map NPC writes (value 1); the Decay Dead Bodies event writes it too (ARC-WORLD-1158), so the body is gone from the map for every reader.</summary>
    public const string ObjectDestroyedProperty = "obj.destroyed";

    /// <summary>
    /// ARC-WORLD-1158 (the death's body-decay schedule, ledger PO10): the death of an NPC queues its Decay Dead Bodies event one game day on (kind 24, the game clock), one per critter (a new one replaces the
    /// old), unless its critter flags 2 carry "no decay" (<see cref="LifeTraits.NoBodyDecay"/>). The hero's death queues none here (it ends the game). Beyond the event queue's bound the body stays (project bound).
    /// </summary>
    internal bool ScheduleBodyDecay(string entity, int map, long now, LifeFacts facts, long delayMs = BloodPoolRules.CritterDecayDelayMs)
    {
        if (facts.Traits.HasFlag(LifeTraits.NoBodyDecay)) return false;
        if (!SessionEventKinds.AiTickNpc(entity) || _events.Count >= _events.Limits.MaxPending || _events.NextSequence == long.MaxValue || now > long.MaxValue - delayMs) return false;
        return _events.ScheduleAfter(SessionEventKinds.BodyDecay, GameEventPayload.Of([new(map, entity)], now, delayMs), delayMs, EventClocks(now)).Disposition != GameEventScheduleDisposition.Rejected;
    }

    /// <summary>The critter's pending Decay Dead Bodies events are removed (0x45EC80: its destroy; a revived critter's event finds it alive and does nothing).</summary>
    [OriginalFunction(0x45EC80, OriginalFunctionScope.Partial)]
    internal void CancelBodyDecay(string entity) => _events.RemoveAll(SessionEventKinds.BodyDecay, e => e.Payload.Entities[0].Code == entity);

    /// <summary>The pending Decay Dead Bodies events (ARC-WORLD-1158): the critter, its map and the deadline, in queue order.</summary>
    public IReadOnlyList<(string Entity, SessionMapId Map, long DeadlineMs)> QueryBodyDecays()
    {
        ThrowIfDisposed();
        return Array.AsReadOnly(_events.QueryPending(SessionEventKinds.BodyDecay)
            .Select(e => (e.Payload.Entities[0].Code, new SessionMapId(e.Payload.Entities[0].Map), e.DeadlineMs)).ToArray());
    }

    /// <summary>
    /// ARC-WORLD-1158 (the event 0x45EB50, the inventory walk 0x463860, the destroy 0x43CCA0; ledger PO10): a dead critter drops its whole inventory, last item first, and is destroyed. ARC-WORLD-1299 (VP24, VPG4): an item with spell flag
    /// 0x4000 (summoned) or item flag 0x10 (no display) is destroyed (<see cref="SessionItemFacts.Summoned"/>, <see cref="SessionItemFacts.NoDisplay"/>, read from the seed; a fact the session does not have reads as clear), every
    /// other one is laid on the body's cell by the drop rule (a junk pile with room, else loose, SettleDrop) and gets its decay event as any drop does, an item with the no-drop flag 0x20 included. A critter that is not dead is left
    /// as it is (the original's error line, no further action). A map NPC's destroy is the script destroy's map change (<see cref="ObjectDestroyedProperty"/>); a created critter's is <see cref="DestroyObject"/>'s.
    /// The host's runs of the critter end (<see cref="ISessionAiWorld.Destroy"/>). ARC-SCRIPT-4203 (ledger BD8): between the walk and the destroy the pass world is asked (<see cref="ISessionBodyWorld.BodyMayDestroy"/>, the destroy point of 0x43CCA0); a refusal keeps the critter
    /// (<see cref="SessionBodyDecayOutcome.Kept"/>), its inventory gone. Revision steps: the walk's change when it writes one, the destroy's map change of a map NPC and the event's own. ARC-WORLD-5752: a companion that died on a map of another number goes too: its record and list are its home map's, its cell the recorded one, its items get ground records here (<see cref="LayWalkItem"/>). One that died in another window of its home map's number goes from its recorded cell too (<see cref="OtherWindowBodyCell"/>). Limits: such a body waits
    /// while its list cannot be laid down whole (<see cref="CanLayAway"/>: a key ring of its map data, a destroy script of its own), a drop script is not run (the original's flag-1 walk is not read for it; the spill of a container does the same), the hero's death queues no event, a made item's flags read as clear (its prototype is the host's, not the session's), a key or key ring added to the NPC (the ground holds none)
    /// and, in a session with no hero, a given item, gold pile or ammunition stack (their ground records exist only as a hero's drops) are destroyed with the body (<see cref="AddedBodyItem"/>), and a map NPC's other pending events (a restock, a life timer) stay queued, as after a script's destroy, until they are due and the pass drops them (ARC-SCRIPT-4154).
    /// </summary>
    [OriginalFunction(0x463860, OriginalFunctionScope.Partial)]
    internal GameEventHandlerOutcome FireBodyDecay(GameEventFiring firing)
    {
        var at = firing.Event.Payload.Entities[0];
        var map = new SessionMapId(at.Map);
        if (_passWorld?.CritterFacts(map, at.Code) is not { } lifeFacts || !_life.Critters.TryGetValue(at.Code, out var saved)) return GameEventHandlerOutcome.Refused;
        bool WaitAMinute() => ScheduleBodyDecay(at.Code, at.Map, firing.NowMs, lifeFacts, ItemDecayRulesRetryMs);
        SessionBodyDecayFiring Report(SessionBodyDecayOutcome outcome, int dropped = 0, int destroyed = 0) =>
            new(firing.Event, map, at.Code, outcome) { Dropped = dropped, Destroyed = destroyed };

        var target = SessionLifeTarget.Critter(at.Code, lifeFacts, saved.State, _passWorld.CritterStoredEffects(map, at.Code));
        if (Resolve(target, out var record, out var facts, out _) != GameSessionFailure.None) return GameEventHandlerOutcome.Refused;
        if (BodyDecayRules.Fire(LifeRules.Evaluate(record.State, facts!).IsDead) == BodyDecayStep.NotDead)
        {
            _passBodyDecays?.Add(Report(SessionBodyDecayOutcome.Alive));
            return GameEventHandlerOutcome.Refused;
        }

        var created = _inventory.Objects.CreatedObject(at.Code);
        // ARC-WORLD-5752: a companion that died on a map of another number keeps its record and its list on its home map.
        var home = created is null ? BodyHome(map, at.Code) : map;
        var cell = PassWorldAs<ISessionBodyWorld>()?.BodyCell(map, at.Code) ?? (created is { } held ? held.Map == map ? held.Cell : null : home != map ? CompanionBodyCell(map, at.Code) : ListedWithoutDestroyScript(home, at.Code) ? OtherWindowBodyCell(map, at.Code) : null);
        // A body in another window of its home map's number is not the host's either: its cell is the recorded one too, once its list is attached (its items would be lost to the walk else; R6498-1).
        // The body's place is the host's; without it (or when the drop's cell does not fit the packing) the event waits a minute, as an item's decay waits. So does a body away from home whose list cannot be laid down whole here (CanLayAway).
        if (cell is not { } where || !DropCellFits(where) || _revision >= long.MaxValue - 3 || home != map && !CanLayAway(home, at.Code))
        {
            _passBodyDecays?.Add(Report(WaitAMinute() ? SessionBodyDecayOutcome.Postponed : SessionBodyDecayOutcome.Lost));
            return GameEventHandlerOutcome.Completed;
        }

        // 0x463860 walks the list last first: the seed's items of the critter on this map, then the items the session added to it. An item with spell flag 0x4000 (summoned) or item flag 0x10 (no display) is
        // destroyed, every other one is laid down, an item with the no-drop flag 0x20 included (the remove check's refusal is not asked on this path; ledger VP24, VPG4).
        var held2 = FullBodyWalk(home, at.Code, where, map);

        // The budgets first, so the event either does all of it or waits: the deleted-item records of the destroyed items, the created items' bound of the dropped made items, the hero's items' bound of the other placed ones.
        var destroyedItems = held2.Where(item => item.Destroy).ToArray();
        var droppedCreated = held2.Count(item => item.Placed is { Source: SessionPlacedSource.Created });
        var droppedHeld = held2.Count(item => item.Placed is { } placed && placed.Source != SessionPlacedSource.Created);
        // Away from home a seed gold pile becomes a made one (a coin record and a deleted-item record each), a seed ammunition stack takes a unit record.
        var coinPiles = held2.Count(item => item.Coins);
        var stacks = held2.Count(item => item is { Seed: true, Placed.Kind.Type: SessionItemType.Ammo } && !_inventory.Ammo.ContainsKey(item.Entity));
        if (_durability.Count + destroyedItems.Length + coinPiles > _limits.MaxDurabilityRecords || (long)GoldRecordCount + coinPiles > _limits.MaxGoldRecords || coinPiles > 0 && NextMadeNumber() + coinPiles - 1 > int.MaxValue || (long)AmmoRecordCount + stacks > _limits.MaxAmmoRecords || (long)_inventory.Created + droppedCreated > _limits.MaxCreatedItems ||
            (long)_inventory.Held + droppedHeld > _limits.MaxPcItems)
        {
            _passBodyDecays?.Add(Report(WaitAMinute() ? SessionBodyDecayOutcome.Postponed : SessionBodyDecayOutcome.Lost));
            return GameEventHandlerOutcome.Completed;
        }

        // The seed's items lie where they dropped (the item.dropped map change, as a critical's drop writes it). A map NPC's destroy is a second change after the walk (the destroy point is asked between them), whose
        // room is checked here with the drops', so that all refusals come before the first commit.
        var edits = new List<MapChangeEdit>();
        var toDrop = held2.Where(item => item.Seed && !item.Destroy && item.Placed is null).Select(item => item.Entity).ToArray();
        foreach (var entity in toDrop) edits.Add(new(map, MapChangeKey.ForEntity(entity, ItemDroppedProperty), DroppedValue(where)));
        MapChangeEdit? removal = created is null ? new(home, MapChangeKey.ForEntity(at.Code, ObjectDestroyedProperty), 1) : null;
        if ((removal is { } planned && !ChangesFit(EffectiveChanges([.. edits, planned])))
            || edits.Count > 0 && ApplyChanges(Version, null, edits).Disposition == GameSessionDisposition.Rejected)
        {
            _passBodyDecays?.Add(Report(WaitAMinute() ? SessionBodyDecayOutcome.Postponed : SessionBodyDecayOutcome.Lost));
            return GameEventHandlerOutcome.Completed;
        }

        var removals = new PassRemovals(this, _passWorld?.ItemScriptHost, map, npc => PassWorldAs<ISessionRestockWorld>()?.NpcWieldScripts(map, npc));
        RunBodyWalk(held2, map, where, at.Code, removals, home);
        // ARC-SCRIPT-4203 (0x43CCA0 at 0x43CD0E): the destroy asks the critter's destroy script first; 0 returns before everything, and the handler goes on as if the body were gone (the event is consumed).
        if (PassWorldAs<ISessionBodyWorld>()?.BodyMayDestroy(map, at.Code) == false)
        {
            Revise();
            _passBodyDecays?.Add(Report(SessionBodyDecayOutcome.Kept, held2.Count - destroyedItems.Length, destroyedItems.Length) with { Removals = removals.Result });
            return GameEventHandlerOutcome.Completed;
        }
        // The script's own writes may have taken the room the check above saw: the body then waits a minute, as for any refusal.
        if (removal is { } gone && ApplyChanges(Version, null, [gone]).Disposition == GameSessionDisposition.Rejected)
        {
            _passBodyDecays?.Add(Report(WaitAMinute() ? SessionBodyDecayOutcome.Postponed : SessionBodyDecayOutcome.Lost));
            return GameEventHandlerOutcome.Completed;
        }
        // 0x43CCA0: the object's runs end; the created critter's records go with the destroy (what is left of its list is destroyed with it).
        PassWorldAs<ISessionAiWorld>()?.Destroy(at.Code);
        if (created is not null) DestroyObject(at.Code);
        // ARC-SCRIPT-4146 (0x4AD7D0): a map NPC's body takes its AI tick with it, as a created one's does.
        else EndAiTicksOfDestroyed(at.Code);
        CancelBodyDecay(at.Code);
        Revise();
        _passBodyDecays?.Add(Report(SessionBodyDecayOutcome.Removed, held2.Count - destroyedItems.Length, destroyedItems.Length) with { Removals = removals.Result });
        return GameEventHandlerOutcome.Completed;
    }

    // The items leave their holder in the walk's order (last first); each placement sees the items still to come as not yet dropped (as a container's spill does).
    private void RunBodyWalk(List<BodyItem> walk, SessionMapId map, CellCoord where, string holderEntity, PassRemovals removals, SessionMapId? home = null)
    {
        var later = walk.Where(item => !item.Destroy).Select(item => item.Entity).ToHashSet(StringComparer.Ordinal);
        // ARC-SCRIPT-2879 (0x463860 → 0x467860, BD3): every item of the walk, destroyed or dropped, runs its remove-item script (28; ARC-SCRIPT-2885: the wield-off script 25 first when the corpse wore the item) with the corpse as the triggerer after its unlink and before it is destroyed or laid down. Limit: the runs come after the commit of the corpse's destroy and the seed items' drop changes above (the original runs point 28 before its destroy), so a script that reads the corpse or an item's drop state through the host sees them already changed.
        foreach (var item in walk)
        {
            var (entity, placed, _, destroy) = item;
            removals.Run(holderEntity, entity, PassItemPoints(home ?? map, entity));
            if (destroy) { DestroyObject(entity); continue; }
            later.Remove(entity);
            // ARC-WORLD-5752: a line of the item's own scripts that destroyed it or gave it away leaves nothing to lay down.
            if (_durability.Destroyed.Contains(entity) || (item.Seed ? _inventory.Taken.Contains(entity) : placed is not null && _inventory.NpcOf(entity) != holderEntity)) continue;
            var lies = entity;
            if (placed is not null) lies = LayWalkItem(item, placed);
            else _inventory.Unwear(entity);
            SettleDrop(lies, map, where, later);
            ScheduleDecay(lies, map);
        }
    }

    // One item of a holder's walk that gets a ground record of the session's. A given item goes back to the hero's side of the books: it is no longer given, it lies on the ground as a placed kit or taken item. A seed item laid on another map than its holder's
    // (ARC-SCRIPT-4119, ARC-WORLD-5752) leaves the holder's list as a taken item does and keeps its weight and units; a gold pile of the seed becomes a made pile of the same coins, the one gold the ground record holds. Returns the entity that lies there.
    private string LayWalkItem(BodyItem item, SessionPlacedItem placed)
    {
        var entity = item.Entity;
        if (!item.Seed)
        {
            _inventory.LayFromHolder(placed);
            return entity;
        }
        var facts = _inventory.Seeds.Values.Select(seed => seed.Items.GetValueOrDefault(entity)).First(row => row is not null)!.Facts;
        if (item.Coins)
        {
            var coins = SeedCoins(entity, facts);
            var weight = CreatedWeight(placed.Kind.Prototype); // the host callback runs before the first change
            var made = NextObjectEntity(SessionObjectOrigin.Made) ?? throw new InvalidOperationException("BODY_GOLD_NUMBER");
            DestroyObject(entity);
            CreateMadeItem(new(made, placed.Kind, SessionCreatePlace.Ground, weight, 0, null, placed.Map, placed.Cell, SessionPlacedSource.Made));
            _inventory.AddPile(made, coins);
            return made;
        }
        var ammo = facts.Kind.Type == SessionItemType.Ammo ? AmmoOf(entity, facts) : null;
        _inventory.Unwear(entity);
        _inventory.LayFromMap(placed, facts.WeightFacts, ammo);
        return entity;
    }

    // The coins of a seed gold pile now: its record when a payment changed it, else its row's quantity.
    private int SeedCoins(string entity, SessionItemFacts facts) => _inventory.Piles.TryGetValue(entity, out var left) ? left : facts.Quantity ?? 0;

    /// <summary>ARC-WORLD-5752: the map that keeps the record and the list of the map NPC whose body lies on <paramref name="map"/>: its home map when its away record names this map, else this map.</summary>
    private SessionMapId BodyHome(SessionMapId map, string entity)
    {
        foreach (var away in QueryEntityChanges(entity, EntityAwayProperty))
            if (away.Map != map && away.Value == map.RuntimeMap) return away.Map;
        return map;
    }

    // The cell recorded for a companion on the map (the one its body is drawn and looted on).
    private CellCoord? CompanionBodyCell(SessionMapId map, string entity) =>
        QueryMapChange(map, MapChangeKey.ForEntity(entity, CompanionCellProperty)) is { } value ? SessionNpcPlacement.Decode(value)?.World : null;

    // The same for a body on its home map's number: an older save can hold a place of the AI host beside it, which is the later record only for one that had left the party (as the residency reads the two). One that never was a companion has no such cell.
    private CellCoord? OtherWindowBodyCell(SessionMapId map, string entity) =>
        CompanionBodyCell(map, entity) is not { } cell ? null : !_party.Order.Contains(entity) && QueryNpcPlace(entity) is { } place && place.Map == map ? place.World : cell;

    // Whether the attached seed of the map lists the NPC and gives it no destroy script (point 2) of its own: what a body the host does not hold needs before it can go.
    private bool ListedWithoutDestroyScript(SessionMapId home, string entity) =>
        _inventory.Seeds.TryGetValue(home, out var seed) && seed.Holders.TryGetValue(entity, out var row) && row.Kind == SessionHolderKind.Npc && !row.ScriptPoints.Contains(SessionScriptPoint.Destroy);

    /// <summary>
    /// ARC-WORLD-5752: whether the body of a companion away from <paramref name="home"/> can go now with nothing lost: the attached home seed lists it, no destroy script (point 2) of its own has to be asked (the script host does not read the row of a fallen
    /// companion here) and every item of its map data can have a ground record. The record is the hero's (a save restores it only with one) and holds no key ring, so a body that holds one of its map data waits until it is taken (no installed NPC does).
    /// </summary>
    private bool CanLayAway(SessionMapId home, string entity)
    {
        if (!ListedWithoutDestroyScript(home, entity)) return false;
        var seed = _inventory.Seeds[home];
        var row = seed.Holders[entity];
        return _inventory.Current(seed, row, item => DroppedCell(home, seed, item), added: false).All(item => DestroyedWithBody(seed.Items[item.Entity].Facts) || _hero is not null && item.Facts.Kind.Type switch
        {
            SessionItemType.Gold or SessionItemType.Key => true,
            SessionItemType.Ammo => AmmoOf(item.Entity, item.Facts) is not null,
            var type => InventoryDomain.Admitted(type),
        });
    }

    private static bool DestroyedWithBody(SessionItemFacts facts) => facts is { Summoned: true } or { NoDisplay: true };

    /// <summary>
    /// ARC-SCRIPT-2948 (0x45DA20 at 0x45DA96 → 0x459740 → 0x463860 with mode 1): the death of a created critter with spell flag 0x4000 (a summoned one) empties its inventory at once, as the body decay's walk does (destroyed or laid on its
    /// cell, the removal scripts of the pass world's host); the corpse's later destroy then finds nothing. Nothing happens outside an event pass (no live cell, no script host), when the body's cell is unfit or a budget would refuse: the items stay for the destroy's walk.
    /// </summary>
    private void EmptySummonedAtDeath(string entity, SessionMapId map)
    {
        if (_inventory.Objects.CreatedObject(entity) is not { } made || (made.SpellFlags & SessionCreatedObject.SummonedFlag) == 0 || made.Kind != SessionCreatedKind.Critter) return;
        // Only inside a pass, where the host knows the body's cell and the removal scripts' host: outside one the items wait for the destroy's walk, which has the live cell and the script host.
        if (PassWorldAs<ISessionBodyWorld>()?.BodyCell(map, entity) is not { } where || !_walkingHolders.Add(entity)) return;
        try { WalkSummonedAtDeath(entity, map, where); }
        finally { _walkingHolders.Remove(entity); }
    }

    private void WalkSummonedAtDeath(string entity, SessionMapId map, CellCoord where)
    {
        var walk = FullBodyWalk(map, entity, where);
        if (walk.Count == 0) return;
        var droppedCreated = walk.Count(item => item.Placed is { Source: SessionPlacedSource.Created });
        var droppedHeld = walk.Count(item => item.Placed is { } placed && placed.Source != SessionPlacedSource.Created);
        if ((walk.Any(item => !item.Destroy) && !DropCellFits(where)) || _durability.Count + walk.Count(item => item.Destroy) > _limits.MaxDurabilityRecords
            || (long)_inventory.Created + droppedCreated > _limits.MaxCreatedItems || (long)_inventory.Held + droppedHeld > _limits.MaxPcItems) return;
        // The seed's items lie where they dropped (the item.dropped map change).
        var edits = walk.Where(item => item.Seed && !item.Destroy).Select(item => new MapChangeEdit(map, MapChangeKey.ForEntity(item.Entity, ItemDroppedProperty), DroppedValue(where))).ToList();
        if (edits.Count > 0 && ApplyChanges(Version, null, edits).Disposition == GameSessionDisposition.Rejected) return;
        RunBodyWalk(walk, map, where, entity, new PassRemovals(this, _passWorld?.ItemScriptHost, map, npc => PassWorldAs<ISessionRestockWorld>()?.NpcWieldScripts(map, npc)));
    }

    /// <summary>ARC-SCRIPT-2948: the whole body walk of 0x463860 as planned (last item first): the seed's items of the critter on <paramref name="map"/> (ARC-WORLD-5752: with a ground record on <paramref name="lies"/> when the body lies on another map), then the items the session added to it, each laid down or destroyed (<see cref="BodyItem.Destroy"/>).</summary>
    private List<BodyItem> FullBodyWalk(SessionMapId map, string entity, CellCoord where, SessionMapId? lies = null)
    {
        var walk = new List<BodyItem>();
        var ground = lies ?? map;
        if (_inventory.Seeds.TryGetValue(map, out var seed) && seed.Holders.TryGetValue(entity, out var holder) && holder.Kind == SessionHolderKind.Npc)
            foreach (var item in _inventory.Current(seed, holder, e => DroppedCell(map, seed, e), added: false))
            {
                var facts = seed.Items[item.Entity].Facts;
                var destroy = DestroyedWithBody(facts);
                var coins = facts.Kind.Type == SessionItemType.Gold;
                // An emptied pile is destroyed, as the original destroys one with its last coin.
                if (ground == map || destroy || coins && SeedCoins(item.Entity, facts) <= 0) walk.Add(new(item.Entity, null, true, destroy || ground != map));
                else walk.Add(new(item.Entity, coins ? new(item.Entity, facts.Kind, SessionPlacedSource.Made, null, ground, where) : new(item.Entity, facts.Kind, SessionPlacedSource.Pc, map, ground, where), true, false) { Coins = coins });
            }
        foreach (var made in _inventory.AddedTo(entity))
            walk.Add(AddedBodyItem(made, ground, where));
        walk.Reverse();
        return walk;
    }

    /// <summary>One item of a body's inventory walk: a seed item (<paramref name="Seed"/>), or an added one with the ground record it becomes (<paramref name="Placed"/>); <paramref name="Destroy"/> when it is destroyed instead.</summary>
    private readonly record struct BodyItem(string Entity, SessionPlacedItem? Placed, bool Seed, bool Destroy)
    {
        /// <summary>ARC-WORLD-5752: a gold pile of the map data laid on another map than its own: a made pile of its coins lies there instead.</summary>
        public bool Coins { get; init; }
    }

    /// <summary>
    /// ARC-WORLD-1299 (ledger BD3, the dead body's inventory walk of FireBodyDecay): what an item the session added to the dying NPC becomes. It is laid down like every other item unless its flags say it is destroyed: a made item's flags are not known to the session
    /// (its prototype is the host's), so it reads as clear, a given taken item's come from its origin seed's row when that seed is attached (else clear), a given kit item's read as clear. The ground record is the one the hero's own
    /// drops make, so that a save of it restores: a given kit or taken item goes back to the placed kit or taken items with its origin, a gold pile or an ammunition stack the made items of the hero with their coin or unit record, any other
    /// made item (not a key or key ring, which the ground does not hold) the created items. The limits left: a key or key ring is destroyed with the body, and so is every item whose ground record only a hero's drop makes (given, pile, stack) in a session
    /// with no hero.
    /// </summary>
    private BodyItem AddedBodyItem(SessionMadeItem item, SessionMapId map, CellCoord where)
    {
        var given = _inventory.Hero.GivenOf(item.Entity);
        var facts = AddedItemFacts(item);
        // ARC-MAGIC-1834 (SUM3, RK13): a made item the summon's mark flagged 0x4000 is destroyed, as a seed item with the flag is.
        if (facts is { Summoned: true } or { NoDisplay: true } || _inventory.Weights.TryGetValue(item.Entity, out var marked) && marked.Summoned) return new(item.Entity, null, false, true);
        if (given is { } record)
        {
            // Only a hero's drops place a kit, taken or made item (a save of such an item restores only with a hero).
            if (_hero is null) return new(item.Entity, null, false, true);
            var source = record.Origin is null ? SessionPlacedSource.Kit : SessionPlacedSource.Pc;
            return new(item.Entity, new(item.Entity, item.Kind, source, record.Origin, map, where), false, false);
        }
        if (SessionMadeItem.Number(item.Entity) is null) return new(item.Entity, null, false, true);
        var pile = _inventory.Piles.ContainsKey(item.Entity);
        if (pile || item.Kind.Type == SessionItemType.Ammo)
            return _hero is null || pile && item.Kind.Type != SessionItemType.Gold
                ? new(item.Entity, null, false, true)
                : new(item.Entity, new(item.Entity, item.Kind, SessionPlacedSource.Made, null, map, where, item.Complexity), false, false);
        return InventoryDomain.Admitted(item.Kind.Type)
            ? new(item.Entity, new(item.Entity, item.Kind, SessionPlacedSource.Created, null, map, where, item.Complexity), false, false)
            : new(item.Entity, null, false, true);
    }

    // The seed row's facts of an item the session added to an NPC when it is a given taken item (its origin seed attached), else null (a made or kit item's flags read as clear).
    private SessionItemFacts? AddedItemFacts(SessionMadeItem item) =>
        _inventory.Hero.GivenOf(item.Entity) is { Origin: { } origin } && _inventory.Seeds.TryGetValue(origin, out var seed) && seed.Items.TryGetValue(item.Entity, out var row) ? row.Facts : null;

    private const long ItemDecayRulesRetryMs = Arcanum.Simulation.Items.ItemDecayRules.RetryDelayMs;
}
