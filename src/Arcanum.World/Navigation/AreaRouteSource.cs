using Arcanum.Data.Traversal;
using Arcanum.Simulation;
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
/// A step onto one of the <paramref name="refused"/> chart cells is blocked for this source's plans, whatever the evidence says.
/// </summary>
public sealed class AreaRouteSource(AreaStepSnapshot snapshot, AreaChart? chart = null, Func<AreaOccupancy?>? occupancy = null,
    Func<IReadOnlyDictionary<Arcanum.Data.Area.AreaObjectKey, AreaPortalPassage>?>? portals = null, Func<bool>? crittersPass = null,
    Func<Arcanum.Data.Area.AreaObjectKey, bool>? dead = null, Func<IReadOnlySet<CellCoord>?>? knownTraps = null,
    Func<IReadOnlySet<CellCoord>?>? fires = null, IReadOnlySet<CellCoord>? refused = null,
    Func<Func<CellCoord, int>?>? light = null) : IRouteStepSource
{
    /// <summary>ARC-WORLD-5470: the chart cells whose trap this walker knows (<see cref="AreaTrapCells"/>), as they are when a plan starts.</summary>
    public IReadOnlySet<CellCoord>? KnownTraps => knownTraps?.Invoke();

    /// <summary>The chart cells with burning scenery this walker keeps out of (<see cref="AreaBurningTiles"/>), as they are when a plan starts.</summary>
    public IReadOnlySet<CellCoord>? Fires => fires?.Invoke();

    /// <summary>The light of the chart's cells for a walker that keeps to the dark (<see cref="AreaPcOverlay.WayLight"/>), as it is when a plan starts.</summary>
    public Func<CellCoord, int>? Light => light?.Invoke();

    public AreaStepSnapshot Snapshot { get; } = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
    public AreaChart Chart { get; } = chart ?? AreaChart.Exterior;

    public bool Contains(CellCoord cell) => Snapshot.IsAdmitted(Chart.ToWorld(cell));

    public RouteStepVerdict Assess(CellCoord from, NeighborDirection direction)
    {
        if (refused?.Contains(RoutePlanner.Neighbor(from, direction)) == true) return RouteStepVerdict.Blocked;
        var outer = Hold();
        try { return AreaOccupancyRules.Route(Overlaid(Assessment(from, direction, outer), from, direction)); }
        finally { Release(outer); }
    }

    /// <summary>ARC-WORLD-5698 (ledger WO6): the step as the forced first step of a walk off the tile's centre is tested, whatever the walker's own rule for critters is: whether it is open when no living critter counts, and whether a living
    /// critter alone refuses it (on the tile it enters or beside a diagonal step).</summary>
    public (bool Open, bool Critter) StepPastCritters(CellCoord from, NeighborDirection direction)
    {
        if (!Contains(from)) return default;
        var outer = Hold();
        try
        {
            var assessment = Assessment(from, direction, outer);
            var live = occupancy?.Invoke();
            var open = AreaOccupancyRules.Route(AreaOccupancyRules.ApplyPassingCritters(assessment, from, direction, live)) == RouteStepVerdict.Open;
            return (open, open && AreaOccupancyRules.Route(AreaOccupancyRules.Apply(assessment, from, direction, live, dead)) != RouteStepVerdict.Open);
        }
        finally { Release(outer); }
    }

    /// <summary>The step half of the range test: the target's own tile is not blocked by terrain and the first thing on the first step toward it is no wall. An object or a critter there does not count, and hides a wall behind it; a door
    /// the walker cannot open counts unless <paramref name="passesDoors"/> (<see cref="NavigationRuleProfile.RangeTestPassesLockedDoors"/>). What stands on the target's tile is not asked.
    /// With <paramref name="blockedGround"/> off the target's tile may be blocked terrain (<see cref="NavigationRuleProfile.HeroRangeTestRefusesBlockedGround"/>). Ledger R6276-4 and R6350.</summary>
    [OriginalFunction(0x425840, OriginalFunctionScope.Partial)]
    public bool RangeStepClear(CellCoord from, CellCoord target, bool passesDoors) => RangeStepClear(from, target, passesDoors, blockedGround: true);

    /// <inheritdoc cref="RangeStepClear(CellCoord, CellCoord, bool)"/>
    public bool RangeStepClear(CellCoord from, CellCoord target, bool passesDoors, bool blockedGround)
    {
        if (from == target) return true;
        var there = Chart.ToWorld(target);
        if (!Contains(from) || blockedGround && Snapshot.Terrain(there)?.Disposition != CardinalTraversalDisposition.Open) return false;
        var live = occupancy?.Invoke();
        return Snapshot.FirstBlocker(Chart.ToWorld(from), GridReplay.MapDirection(RoutePlanner.Toward(from, target)), live?.WindowsBlock == true, portals?.Invoke(),
            o => o.Cell != there && live?.Moved.Contains(o.Key) != true && !(o.ObjectType is AreaOccupancyRules.PcType or AreaOccupancyRules.NpcType && dead?.Invoke(o.Key) == true),
            cell => cell != there && live is not null && Chart.ToChart(cell) is var at && (live.Occupied.Contains(at) || live.Pieces.Contains(at))) switch
        {
            AreaStepBlocker.Wall => false,
            AreaStepBlocker.Portal => passesDoors,
            _ => true,
        };
    }

    /// <summary>Whether a door that is shut stands on the edge a cardinal step crosses: one the walker cannot open, or one of those the step crosses is closed by <paramref name="closed"/>.</summary>
    public bool ShutDoorOn(CellCoord from, NeighborDirection direction, Func<AreaStepAssessment, bool> closed)
    {
        ArgumentNullException.ThrowIfNull(closed);
        if (!Contains(from)) return false;
        if (((int)direction & 1) == 1 && Snapshot.FirstBlocker(Chart.ToWorld(from), GridReplay.MapDirection(direction), windowsBlock: false, portals?.Invoke(), _ => false, _ => false) == AreaStepBlocker.Portal) return true;
        var outer = Hold();
        try { return Assessment(from, direction, outer) is { Portals.Count: > 0 } crossed && closed(crossed); }
        finally { Release(outer); }
    }

    /// <summary>ARC-WORLD-073 (ledger DC4): a refused step whose deciding blocker is an object other than a wall or portal (a container,
    /// scenery, a trap, a critter or a live actor), which drops the tile from the request's search on a cardinal step.</summary>
    public bool StepRefusedByObject(CellCoord from, NeighborDirection direction)
    {
        var outer = Hold();
        try { return Overlaid(Assessment(from, direction, outer), from, direction).ReasonCode is "DESTINATION_OBJECT_BLOCKER" or AreaOccupancyRules.DestinationActor; }
        finally { Release(outer); }
    }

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
        var outer = Hold();
        try
        {
            var live = occupancy?.Invoke();
            if (live?.Occupied.Contains(RoutePlanner.Neighbor(from, direction)) == true) return true;
            var objects = Assessment(from, direction, outer).Objects;
            for (var index = 0; index < objects.Count; index++)
                if (objects[index] is { Role: AreaStepObjectRole.Destination, ObjectType: AreaOccupancyRules.PcType or AreaOccupancyRules.NpcType } o
                    && o.Disposition == CardinalTraversalDisposition.Blocked && live?.Moved.Contains(o.Key) != true && dead?.Invoke(o.Key) != true) return true;
            return false;
        }
        finally { Release(outer); }
    }

    private static readonly NeighborDirection[] Directions = Enum.GetValues<NeighborDirection>();

    private AreaStepVerdict Overlaid(AreaStepAssessment assessment, CellCoord from, NeighborDirection direction)
    {
        var live = occupancy?.Invoke();
        var verdict = crittersPass?.Invoke() == true ? AreaOccupancyRules.ApplyPassingCritters(assessment, from, direction, live)
            : AreaOccupancyRules.Apply(assessment, from, direction, live, dead);
        if (verdict.ReasonCode == AreaOccupancyRules.WindowBlocks) MetWindow = true;
        return verdict;
    }

    /// <summary>Whether a step this source assessed was refused only because its walker jumps no window (<see cref="AreaOccupancy.WindowsBlock"/>).</summary>
    public bool MetWindow { get; private set; }

    /// <summary>The search this source would make is known to fail and met such a window: its answer is given without the search.</summary>
    public void NoteWindow() => MetWindow = true;

    /// <summary>ARC-WORLD-021: a window jump costs 50 on top of the plain step, as the source's path search does
    /// (research ARC-RES-047 W7). The planner asks right after <see cref="Assess"/> for the same Open step, which reuses
    /// that assessment.</summary>
    public int ExtraCost(CellCoord from, NeighborDirection direction)
    {
        var outer = Hold();
        try { return Assessment(from, direction, outer).WindowJump is null ? 0 : WindowJumpCost; }
        finally { Release(outer); }
    }

    // ARC-AI-4687: the scratch belongs to one read at a time. A member that finds it free holds it from its first line to its last (finally),
    // through every call into supplied code its read makes: the passage provider and the passage view's lookups inside the assessment, the
    // occupancy provider and its sets, the critters-pass test and the dead test. A member entered while the scratch is held (from one of
    // those calls) assesses its step on its own, with neither the scratch nor the cache, so the read it interrupts keeps its step.
    private bool _held;

    private bool Hold()
    {
        if (_held) return false;
        _held = true;
        return true;
    }

    private void Release(bool outer)
    {
        if (outer) _held = false;
    }

    // The last assessed step: T0 evidence is immutable, so reusing it for the same step is exact. It is the scratch's own assessment,
    // refilled by the next step the holder of the scratch assesses; it never leaves this source (every member above answers from it and
    // lets go of it), so no caller holds it past the step.
    private AreaStepScratch? _scratch;
    private (CellCoord From, NeighborDirection Direction, AreaStepAssessment Value)? _last;
    private AreaStepAssessment Assessment(CellCoord from, NeighborDirection direction, bool holder)
    {
        var to = RoutePlanner.Neighbor(from, direction);
        // ARC-WORLD-051: doors and windows by their runtime state, as the actor's steps admit them.
        if (!holder) return Snapshot.Assess(Snapshot.Request(Chart.ToWorld(from), Chart.ToWorld(to), GridReplay.MapDirection(direction)), portals?.Invoke());
        if (_last is { } last && last.From == from && last.Direction == direction) return last.Value;
        // The scratch is refilled below: a step that throws leaves no stale cache behind.
        _last = null;
        var assessment = Snapshot.Assess(Chart.ToWorld(from), Chart.ToWorld(to), GridReplay.MapDirection(direction), portals?.Invoke(), _scratch ??= AreaStepScratch.Create());
        _last = (from, direction, assessment);
        return assessment;
    }

    public const int WindowJumpCost = 50;
}
