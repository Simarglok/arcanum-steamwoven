using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>What the plan of a regeneration asks the rest of the session: where a holder's items lie loose, and how full the session's lists are.</summary>
internal interface IRestockPlanPort
{
    /// <summary>The records of worn and deleted items as they are now.</summary>
    DurabilityDomain Durability { get; }
    /// <summary>The gold and ammunition records, with the places kept for ones on their way.</summary>
    int GoldRecordCount { get; }
    int AmmoRecordCount { get; }
    /// <summary>The cell where a spilled container's items lie; null when it did not spill.</summary>
    CellCoord? SpillCell(SessionMapId map, InventoryDomain.Seed seed, string holder);
    /// <summary>The cell where an item of a holder's list lies after it was dropped; null when it was not.</summary>
    CellCoord? DroppedCell(SessionMapId map, InventoryDomain.Seed seed, string item);
}

/// <summary>What one regeneration will do: the holder's kind, its set (null for one that clears only), the items its clearing deletes and the
/// ones that stay (persistent), or an unsupported holder or set that keeps everything. ARC-WORLD-100: a container with flag 0x200 draws
/// from the original generator at <paramref name="Seed"/>, and with a source it is recorded as generated once (<paramref name="Generates"/>).</summary>
internal sealed record RestockPlan(string Holder, SessionHolderKind Kind, SessionRestockOutcome Outcome, RestockSet? Set,
    IReadOnlyList<string> Deleted, IReadOnlyList<SessionInventoryItem> Kept, int? Seed = null, bool Generates = false);

/// <summary>
/// What a regeneration of an NPC's or container's goods will do, before anything changes: the holder's facts, the plan and whether the session's lists hold it. It changes nothing; the session carries a plan out.
/// </summary>
internal sealed class RestockPlans(InventoryDomain inventory, HeroDomain? hero, GameSessionLimits limits, IRestockPlanPort session)
{
    private readonly InventoryDomain _inventory = inventory;
    private readonly HeroDomain? _hero = hero;
    private readonly GameSessionLimits _limits = limits;
    private readonly IRestockPlanPort _session = session;

    internal RestockPlan Plan(ISessionRestockWorld world, SessionMapId map, InventoryDomain.Seed seed, string holder, RestockHolder facts)
    {
        var kind = facts.Kind == RestockHolderKind.Npc ? SessionHolderKind.Npc : SessionHolderKind.Container;
        RestockPlan Unsupported() => new(holder, kind, SessionRestockOutcome.Unsupported, null, [], []);
        // A holder of the map's seed as that kind; a spilled container's items lie on the ground. ARC-SCRIPT-2857 (NT2): a holder's transfer script (point 32) is no gate here: a created item has no parent, so 0x461810 never
        // reaches the parented transfer 0x461CA0 for it.
        if (facts.Kind == RestockHolderKind.Other || !seed.Holders.TryGetValue(holder, out var row) || row.Kind != kind ||
            kind == SessionHolderKind.Container && _session.SpillCell(map, seed, holder) is not null) return Unsupported();
        // ARC-WORLD-100: a container with flag 0x200 (0x463E20, RK10) seeds its draws from the hero and the host's tile x and name bytes;
        // without them it keeps its list.
        var source = RestockRules.InventorySource(facts);
        int? draws = null;
        // A source of 0 draws nothing, so it needs no seed.
        if (kind == SessionHolderKind.Container && (facts.ContainerFlags & RestockRules.GeneratedOnceFlag) != 0 && source != 0)
        {
            if (world.GeneratedOnceFacts(map, holder) is not { PlayerName: { } name } once) return Unsupported();
            draws = RestockRules.GeneratedOnceSeed(GeneratedOncePc([.. name]), once.LocationX);
        }
        SessionRestockSet? read = null;
        if (source != 0)
        {
            read = world.RestockSet(source);
            if (read is null || !Enum.IsDefined(read.Status) || read.Status == SessionRestockSetStatus.Unsupported) return Unsupported();
            if (read.Status == SessionRestockSetStatus.Read && (read.Set?.Lines is not { } lines || lines.Count > RestockRules.MaxLines)) return Unsupported();
        }
        // The clear (0x463B30 with keep 1, RK5): every entry of the current list, worn items and gold included, but the persistent ones.
        // A source of 0 (only a first open's container with flag 0x200 reaches here with one) ends the regeneration after it.
        var current = _inventory.Current(seed, row, item => _session.DroppedCell(map, seed, item)).ToArray();
        var kept = current.Where(item => world.Persistent(map, item.Entity)).ToArray();
        var deleted = current.Where(item => !kept.Contains(item)).Select(item => item.Entity).ToArray();
        // After the lines, and only with a source, the container's source and flag 0x200 are cleared (0x4EFDD0, RK10); an unreachable
        // set (RK7) generates nothing but reaches that clearing too.
        var generates = draws is not null && source != 0;
        return read?.Status == SessionRestockSetStatus.Read
            ? new(holder, kind, SessionRestockOutcome.Regenerated, read.Set, deleted, kept, draws, generates)
            : new(holder, kind, SessionRestockOutcome.Cleared, null, deleted, kept, draws, generates);
    }

    // Whether the session-wide budgets hold the plans; otherwise nothing is cleared yet. A deletion of an item that is not a made one keeps
    // a deleted-item record; the item, pile and stack budgets must hold every line and a pile after the clear, or the clear would leave an
    // empty list; and (ARC-WORLD-100) every container generated once is recorded.
    internal bool Fits(IReadOnlyCollection<RestockPlan> plans)
    {
        var records = plans.SelectMany(plan => plan.Deleted).Count(item => SessionMadeItem.Number(item) is null && !_session.Durability.Records.ContainsKey(item));
        if (_session.Durability.Count + records > _limits.MaxDurabilityRecords) return false;
        var lines = plans.Sum(plan => plan.Set?.Lines.Count + 1 ?? 0);
        var freed = plans.SelectMany(plan => plan.Deleted).Count(item => _inventory.NpcOf(item) is not null);
        return _inventory.NpcHeld - freed + lines <= _limits.MaxNpcItems && _session.GoldRecordCount + plans.Count <= _limits.MaxGoldRecords &&
            _session.AmmoRecordCount + lines <= _limits.MaxAmmoRecords && _inventory.Generated.Count + plans.Count(plan => plan.Generates) <= SessionInventoryState.MaxGenerated &&
            // ARC-WORLD-103: and the record of every NPC its wield dresses.
            _inventory.DressedNpcs + plans.Count(plan => plan.Kind == SessionHolderKind.Npc && plan.Outcome != SessionRestockOutcome.Unsupported &&
                _inventory.WornBy(plan.Holder) is null) <= SessionInventoryState.MaxNpcWorn;
    }

    // ARC-WORLD-100: the host's facts of a container the session generated once have no source and no flag 0x200 any more (RK10).
    internal RestockHolder GeneratedFacts(SessionMapId map, string holder, RestockHolder facts) =>
        facts.Kind == RestockHolderKind.Container && _inventory.Generated.Contains(new(map, holder))
            ? facts with { InventorySource = 0, ContainerFlags = facts.ContainerFlags & ~RestockRules.GeneratedOnceFlag }
            : facts;

    // ARC-WORLD-100: the PC of a generated-once seed (0x40DA50): the hero's race (stat 27, the source's index) and gender (stat 26: female
    // 0, male 1), which no session effect changes, and its background (field 0x101), with the host's name bytes; none without a hero.
    private RestockSeedPc? GeneratedOncePc(byte[] name) => _hero is not { } hero ? null
        : new(HeroDomain.SourceRace(hero.State.Race), hero.State.Gender == Arcanum.Simulation.Character.CharacterGender.Female ? 0 : 1, hero.State.Background, name);
}
