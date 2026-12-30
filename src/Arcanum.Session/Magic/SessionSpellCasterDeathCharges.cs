using Arcanum.Simulation.Items;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>What a creature leaves when it dies: the item that goes off on its tile and the prototype file it is from then on.</summary>
public sealed record SessionDeathCharge(SessionItemKind Item, int Spent);

/// <summary>
/// The death charge of a created creature (docs/formats/own-prototypes.md; the Explosive Decoy): the first time the creature lies dead while the run rules are idle, it becomes its spent prototype (so it goes off once, also after a raise), a real item is laid
/// on its tile and that item attacks the location as one the hero threw there does (<see cref="ItemTriggerEvent.ParentAttacksLocation"/>), so damage, reach, anger and credit are that item's own.
/// What is due is read from the session (a dead creature that is not spent), never kept: a kill inside a spell run or an event pass goes off after it, a save between the two goes off after the load. The item is there only while its event
/// runs: one that no run uses up is destroyed at once.
/// </summary>
public sealed partial class SessionSpellCaster
{
    /// <summary>What tells the death charge of a prototype file (null for one that has none), asked at every pass; null as long as the prototypes cannot be read, then nothing goes off and nothing is remembered.</summary>
    public Func<Func<int, SessionDeathCharge?>?>? DeathCharges { get; set; }

    private (long Stamp, SessionMapId Map, IReadOnlyList<(string Entity, SessionDeathCharge Charge)> Creatures)? _charged;
    private readonly List<string> _laidCharges = [];

    // The created creatures of the shown map that still hold a charge, read again when a created object comes, moves, changes or goes.
    private IReadOnlyList<(string Entity, SessionDeathCharge Charge)> ChargedCreatures(Func<int, SessionDeathCharge?> charges)
    {
        var map = _owner.QueryActor().Map;
        var stamp = _owner.QueryCreatedObjectsStamp();
        if (_charged is { } known && known.Stamp == stamp && known.Map == map) return known.Creatures;
        var creatures = _owner.QueryCreatedObjects(map).Where(made => made.Kind == SessionCreatedKind.Critter)
            .Select(made => (made.Entity, Charge: charges(made.Prototype))).Where(made => made.Charge is not null).Select(made => (made.Entity, made.Charge!)).ToArray();
        _charged = (stamp, map, creatures);
        return creatures;
    }

    // Sets off every charge that is due; each blast may kill the next creature, and each creature is spent before its own, so the walk ends. The firings join those of the caller.
    private IReadOnlyList<SessionItemTriggerFiring> SetOffDeathCharges(IReadOnlyList<SessionItemTriggerFiring> fired)
    {
        if (DeathCharges?.Invoke() is not { } charges || ItemTriggers is not { } triggers) return fired;
        List<SessionItemTriggerFiring>? all = null;
        try
        {
            while (ChargedCreatures(charges).Where(made => _owner.QueryNpcDeadByLife(made.Entity)).Select(made => ((string Entity, SessionDeathCharge Charge)?)made).FirstOrDefault() is { } due)
            {
                // Inside the run rules or an event pass nothing can fire: the outer action or pass comes back here.
                if (_owner.FireItemEvents(triggers, [], WornItemIds).Failure != GameSessionFailure.None) break;
                if (!_owner.SpendDeathCharge(due.Entity, due.Charge.Spent)) break;
                if (_owner.QueryCreatedObject(due.Entity) is not { } creature) continue;
                // Where it stands now: a push or a walk is recorded as its place and leaves the cell it was made on.
                var cell = _owner.QueryNpcPlace(due.Entity) is { } place && place.Map == creature.Map ? place.World : creature.Cell;
                var laid = _owner.CreateGroundItem(_owner.Version, due.Charge.Item, creature.Map, cell, OwnTile.Instance, DropOwner.PcSide);
                if (laid.Item is not { } item) continue;
                _laidCharges.Add(item);
                _itemEvents.Add(new(ItemTriggerEvent.ParentAttacksLocation, ChargeOwner(due.Entity), null) { Item = item, Tile = new((uint)cell.X, (uint)cell.Y) });
                (all ??= [.. fired]).AddRange(FireItemLoop());
                TellGoneObjects();
            }
        }
        finally { ClearLaidCharges(); }
        return all ?? fired;
    }

    // The hero made the creature by a throw, so the blast is credited to it as a thrown item's is; a dead hero owns nothing any more, and the creature answers for itself.
    private string ChargeOwner(string creature) => _owner.QueryHeroLife() is { Status.IsDead: false } ? Hero : creature;

    // A laid item that no run holds as its source any more is not left behind.
    private void ClearLaidCharges()
    {
        for (var i = _laidCharges.Count - 1; i >= 0; i--)
        {
            var item = _laidCharges[i];
            if (!_owner.IsItemDestroyed(item))
            {
                if (_itemEvents.Any(e => e.Item == item) || _owner.QuerySpellRuns().Runs.Any(run => run.Source?.Id == item)) continue;
                _owner.DestroyLyingItem(_owner.Version, item);
            }
            _laidCharges.RemoveAt(i);
        }
    }

    // No step leaves the tile, so what is laid lies on it.
    private sealed class OwnTile : IDropMap
    {
        public static readonly OwnTile Instance = new();
        public CellCoord? Step(CellCoord from, int rotation) => rotation is >= 0 and <= 7 ? null : from;
        public DropPath Path(CellCoord from, CellCoord to, DropOwner owner) => DropPath.None;
        public bool HasCritter(CellCoord cell) => false;
    }
}
