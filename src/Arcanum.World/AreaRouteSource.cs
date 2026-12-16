using Arcanum.Data.Traversal;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;

namespace Arcanum.World;

/// <summary>
/// Route evidence over the whole-core T0 step snapshot, in <see cref="AreaGridSession"/> chart cells. It asks the same
/// <see cref="AreaStepSnapshot.Assess"/> the session admits steps with, so a planned Open step is the step the runtime
/// receives. Only Supported Open is Open; Unknown and Unsupported (core edge) stay distinct from Blocked. With an
/// <paramref name="occupancy"/> provider (ARC-WORLD-016) every step gets the same live overlay the session admits it with.
/// ARC-WORLD-073: while <paramref name="crittersPass"/> answers yes (a walk's plan outside combat mode in both rule modes, the request's
/// flag 0x10, ledger LR2; the owner's decision of 2026-10-21 that outside combat NPCs do not block the way), living critters do not block
/// a planned step: the T0 PC and NPC records on it count as moved and the live actors are left out, as the original's traversal mode 4
/// (DC5); removed objects still do not block; a living critter on the goal still refuses it (DC2, <see cref="GoalHoldsCritter"/>).
/// </summary>
public sealed class AreaRouteSource(AreaStepSnapshot snapshot, AreaChart? chart = null, Func<AreaOccupancy?>? occupancy = null,
    Func<IReadOnlyDictionary<Arcanum.Data.Area.AreaObjectKey, AreaPortalPassage>?>? portals = null, Func<bool>? crittersPass = null,
    Func<Arcanum.Data.Area.AreaObjectKey, bool>? dead = null) : IRouteStepSource
{
    public AreaStepSnapshot Snapshot { get; } = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
    public AreaChart Chart { get; } = chart ?? AreaChart.Exterior;

    public bool Contains(CellCoord cell) => Snapshot.IsAdmitted(Chart.ToWorld(cell));

    public RouteStepVerdict Assess(CellCoord from, NeighborDirection direction) => AreaOccupancyRules.Route(Overlaid(from, direction));

    // ARC-AI-4687: while a member reads the scratch's assessment and runs the callbacks (occupancy, critters pass, dead), a step the same source
    // is asked inside one of them gets its own evidence, so the read it interrupts keeps its step.
    private int _reading;

    /// <summary>ARC-WORLD-073 (ledger DC4): a refused step whose deciding blocker is an object other than a wall or portal (a container,
    /// scenery, a trap, a critter or a live actor), which drops the tile from the request's search on a cardinal step.</summary>
    public bool StepRefusedByObject(CellCoord from, NeighborDirection direction) =>
        Overlaid(from, direction).ReasonCode is "DESTINATION_OBJECT_BLOCKER" or AreaOccupancyRules.DestinationActor;

    /// <summary>ARC-WORLD-073 (ledger DC2): while critters pass, whether a living critter (a T0 PC or NPC that blocks, or a live actor)
    /// stands on the goal; the steps already refuse it otherwise.</summary>
    public bool GoalHoldsCritter(CellCoord goal)
    {
        if (crittersPass?.Invoke() != true) return false;
        foreach (var direction in Directions)
        {
            var delta = RoutePlanner.Neighbor(default, direction);
            var neighbor = new CellCoord(goal.X - delta.X, goal.Y - delta.Y);
            if (Contains(neighbor)) return StepEntersCritter(neighbor, direction);
        }
        return false;
    }

    /// <summary>ARC-WORLD-073 (ledger LR5): whether the cell the step enters holds a living PC or NPC (a T0 record the step's evidence
    /// blocks on, not moved by the overlay and not dead in the session by <c>dead</c>, or a live actor's cell).</summary>
    public bool StepEntersCritter(CellCoord from, NeighborDirection direction)
    {
        var live = occupancy?.Invoke();
        if (live?.Occupied.Contains(RoutePlanner.Neighbor(from, direction)) == true) return true;
        var objects = Assessment(from, direction).Objects;
        _reading++;
        try
        {
            for (var index = 0; index < objects.Count; index++)
                if (objects[index] is { Role: AreaStepObjectRole.Destination, ObjectType: AreaOccupancyRules.PcType or AreaOccupancyRules.NpcType } o
                    && o.Disposition == CardinalTraversalDisposition.Blocked && live?.Moved.Contains(o.Key) != true && dead?.Invoke(o.Key) != true) return true;
            return false;
        }
        finally { _reading--; }
    }

    private static readonly NeighborDirection[] Directions = Enum.GetValues<NeighborDirection>();

    private AreaStepVerdict Overlaid(CellCoord from, NeighborDirection direction)
    {
        var assessment = Assessment(from, direction);
        _reading++;
        try
        {
            var live = occupancy?.Invoke();
            return crittersPass?.Invoke() == true ? AreaOccupancyRules.ApplyPassingCritters(assessment, from, direction, live)
                : AreaOccupancyRules.Apply(assessment, from, direction, live, dead);
        }
        finally { _reading--; }
    }

    /// <summary>ARC-WORLD-021: a window jump costs 50 on top of the plain step, as the source's path search does
    /// (research ARC-RES-047 W7). The planner asks right after <see cref="Assess"/> for the same Open step, which reuses
    /// that assessment.</summary>
    public int ExtraCost(CellCoord from, NeighborDirection direction) => Assessment(from, direction).WindowJump is null ? 0 : WindowJumpCost;

    // The last assessed step: T0 evidence is immutable, so reusing it for the same step is exact. ARC-AI-4687: it is the scratch's own
    // assessment, refilled by the next step this source assesses; it never leaves this source (every member above answers from it and lets
    // go of it), so no caller holds it past the step. A step asked while a member reads it (from a callback) is assessed on its own, with
    // neither the scratch nor the cache.
    private AreaStepScratch? _scratch;
    private (CellCoord From, NeighborDirection Direction, AreaStepAssessment Value)? _last;
    private AreaStepAssessment Assessment(CellCoord from, NeighborDirection direction)
    {
        var to = RoutePlanner.Neighbor(from, direction);
        if (_reading > 0) return Snapshot.Assess(Snapshot.Request(Chart.ToWorld(from), Chart.ToWorld(to), GridReplay.MapDirection(direction)), portals?.Invoke());
        if (_last is { } last && last.From == from && last.Direction == direction) return last.Value;
        // The scratch is refilled below: a step that throws leaves no stale cache behind.
        _last = null;
        // ARC-WORLD-051: doors and windows by their runtime state, as the actor's steps admit them.
        var assessment = Snapshot.Assess(Chart.ToWorld(from), Chart.ToWorld(to), GridReplay.MapDirection(direction), portals?.Invoke(), _scratch ??= AreaStepScratch.Create());
        _last = (from, direction, assessment);
        return assessment;
    }

    public const int WindowJumpCost = 50;
}
