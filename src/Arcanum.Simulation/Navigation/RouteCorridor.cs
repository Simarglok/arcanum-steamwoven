using Arcanum.Simulation.Movement;

namespace Arcanum.Simulation.Navigation;

public enum RouteCorridorOutcome { Found, Partial, NoRoute, Refused }

/// <summary>Limits of a corridor search; they can be lowered, never raised above the policy maxima.</summary>
public sealed class RouteCorridorLimits
{
    /// <summary>Policy maxima: expanded cells (a 3×3-sector window has 36,864 cells) and steps between waypoints.</summary>
    public const int ExpansionMaximum = 262144, WaypointStepMaximum = 24;

    public RouteCorridorLimits(int expansions = 65536, int waypointSteps = WaypointStepMaximum)
    {
        if (expansions is < 1 or > ExpansionMaximum) throw new ArgumentOutOfRangeException(nameof(expansions));
        if (waypointSteps is < 1 or > WaypointStepMaximum) throw new ArgumentOutOfRangeException(nameof(waypointSteps));
        Expansions = expansions; WaypointSteps = waypointSteps;
    }
    public int Expansions { get; }
    public int WaypointSteps { get; }
}

/// <summary>
/// A corridor to a goal beyond the local planner's reach (ARC-WORLD-042): the cells of the shared search's core (ARC-WORLD-073, the
/// original request's best-first search with its costs: 10 a step, 50 more across a window piece, 1 a turn; ledger DC4) over every cell
/// the source contains, with no budget and an expansion limit instead of the 64 × 64 window, cut into waypoints at most
/// <see cref="RouteCorridorLimits.WaypointSteps"/> steps apart, each one within the local planner's reach of the one before. A goal the
/// source does not contain or no route reaches gives a <see cref="RouteCorridorOutcome.Partial"/> corridor to the reached cell nearest
/// it (Chebyshev, then cost). Project policy (the original has no long route, ledger LR7), parity NOT_APPLICABLE.
/// </summary>
public sealed class RouteCorridor
{
    private RouteCorridor(CellCoord from, CellCoord target, RouteCorridorOutcome outcome, string reason, IReadOnlyList<CellCoord> waypoints, int cells, int expansions, IReadOnlyList<CellCoord>? path = null)
    { From = from; Target = target; Outcome = outcome; ReasonCode = reason; Waypoints = waypoints; Cells = cells; Expansions = expansions; Path = path ?? []; }

    public CellCoord From { get; }
    public CellCoord Target { get; }
    public RouteCorridorOutcome Outcome { get; }
    public string ReasonCode { get; }
    /// <summary>The waypoints in order, the last one the corridor's end (the target when <see cref="Outcome"/> is Found).</summary>
    public IReadOnlyList<CellCoord> Waypoints { get; }
    /// <summary>Cells entered from <see cref="From"/> to the corridor's end.</summary>
    public int Cells { get; }
    public int Expansions { get; }
    /// <summary>The cells entered from <see cref="From"/> to the corridor's end, in order (the cells the shared search accepted step by step).</summary>
    public IReadOnlyList<CellCoord> Path { get; }
    public CellCoord? End => Waypoints.Count == 0 ? null : Waypoints[^1];

    private static readonly NeighborDirection[] Directions = Enum.GetValues<NeighborDirection>();

    /// <summary>The expansions of an NPC's far walk (<see cref="FarWalk"/>): a quarter of the corridor's default, since a walker with no way there may ask again and again.</summary>
    public const int FarWalkExpansions = 16384;

    /// <summary>
    /// ARC-SCRIPT-4165: the plan of an NPC's walk to a tile that the original's request cannot reach by its own bound (an axis offset of
    /// <see cref="OriginalPathRequest.DirectLimit"/> or more, where its search refuses): the corridor's cells as a walk plan. Null when the target is within that bound (the local
    /// planner's answer stands) or no corridor of <see cref="FarWalkExpansions"/> expansions reaches it. With <paramref name="nearToo"/> the bound is not asked. Project policy, parity NOT_APPLICABLE.
    /// </summary>
    public static RoutePlan? FarWalk(IRouteStepSource source, CellCoord from, CellCoord target, bool nearToo = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!nearToo && Math.Max(Math.Abs((long)target.X - from.X), Math.Abs((long)target.Y - from.Y)) < OriginalPathRequest.DirectLimit || !source.Contains(target)) return null;
        return Plan(source, from, target, new RouteCorridorLimits(expansions: FarWalkExpansions)).WalkPlan();
    }

    /// <summary>
    /// The corridor's own walk (ARC-DEV-2100): its cells from <see cref="From"/> to its end as a found plan, the segment its first steps. The
    /// follower walks it for a leg the local planner cannot find from where the walker stands (the original's request is a bounded search of
    /// its own, ledger LR1-LR3, and a detour around a wall can pass its limits) instead of the PC's straight line, which runs into the wall.
    /// Null unless the corridor <see cref="RouteCorridorOutcome.Found"/> its target.
    /// </summary>
    public RoutePlan? WalkPlan(RouteLimits? limits = null)
    {
        if (Outcome != RouteCorridorOutcome.Found || Path.Count == 0) return null;
        limits ??= new RouteLimits();
        var steps = new List<NeighborDirection>(Path.Count);
        var cell = From;
        foreach (var next in Path)
        {
            steps.Add(Directions.First(d => RoutePlanner.Neighbor(cell, d) == next));
            cell = next;
        }
        return new RoutePlan(From, Target, RouteOutcome.Found, RouteMethod.CorridorWalk, "ROUTE_CORRIDOR_WALK", steps.ToArray(), limits.SegmentSteps, 0, 0, 0, 0, 0);
    }

    public static RouteCorridor Plan(IRouteStepSource source, CellCoord from, CellCoord target, RouteCorridorLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        limits ??= new RouteCorridorLimits();
        if (!source.Contains(from)) return new(from, target, RouteCorridorOutcome.Refused, "ROUTE_SOURCE_OUTSIDE_AREA", [], 0, 0);
        if (from == target) return new(from, target, RouteCorridorOutcome.Found, "ROUTE_ALREADY_AT_TARGET", [], 0, 0);
        var search = BestFirst.Run(new RoutePlanner.SourceMap(source, target), from, target, source.Contains, null, limits.Expansions);
        if (search.Path is not null) return Done(RouteCorridorOutcome.Found, "ROUTE_CORRIDOR", target);
        // No route to the target inside the search: the corridor ends at the reached cell nearest it.
        return search.Nearest == from
            ? new(from, target, RouteCorridorOutcome.NoRoute, search.Limited ? "ROUTE_CORRIDOR_EXPANSION_LIMIT" : "ROUTE_NOT_FOUND", [], 0, search.Expansions)
            : Done(RouteCorridorOutcome.Partial, search.Limited ? "ROUTE_CORRIDOR_EXPANSION_LIMIT" : source.Contains(target) ? "ROUTE_CORRIDOR_PARTIAL" : "ROUTE_TARGET_OUTSIDE_AREA",
                search.Nearest);

        RouteCorridor Done(RouteCorridorOutcome outcome, string reason, CellCoord end)
        {
            var cells = new List<CellCoord>();
            for (var cell = end; cell != from; cell = search.Parents[cell].Parent) cells.Add(cell);
            cells.Reverse();
            var waypoints = new List<CellCoord>();
            for (var index = limits.WaypointSteps - 1; index < cells.Count - 1; index += limits.WaypointSteps) waypoints.Add(cells[index]);
            waypoints.Add(cells[^1]);
            return new(from, target, outcome, reason, waypoints.AsReadOnly(), cells.Count, search.Expansions, cells.AsReadOnly());
        }
    }
}
