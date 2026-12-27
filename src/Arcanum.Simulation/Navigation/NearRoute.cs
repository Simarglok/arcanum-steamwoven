using Arcanum.Simulation.Movement;

namespace Arcanum.Simulation.Navigation;

/// <summary>What a walk near an object asks of its plan: the walk's <paramref name="Range"/> (1 or more; a walk onto the object's tile is a plain route), whether the target
/// <paramref name="StepsAside"/> for the search (<see cref="NearRoute.StepsAside"/>), and whether the run <paramref name="EndsBeside"/> a blocked target (the run's flag 0x4000).
/// With <paramref name="OntoOnly"/> the way to the target's own tile alone is asked, whole and
/// with the search's full budget, so that a walker nearer to the target finds the rest of the same way; <see cref="NearRoute.Segment"/> cuts it.</summary>
public readonly record struct NearRouteRequest(int Range, bool StepsAside, bool EndsBeside, bool OntoOnly = false);

/// <summary>
/// One segment of a walk near an object, of an NPC the AI host runs and of a companion's own run (ledgers R5879-1 and R6276-1 to R6276-4). The first plan goes to the target's own tile, so its last step is
/// tested like every other and the way leads round a wall behind which the target stands; without one a second plan ends beside the target whatever is on its tile.
/// </summary>
public static class NearRoute
{
    /// <summary>The object types the original switches off for the search (container, scenery, PC, NPC): the first plan ends on the tile before theirs. A wall, a portal or an item stays.</summary>
    public static bool StepsAside(int objectType) => objectType is 2 or 3 or 15 or 16;

    /// <summary>How many steps of a path to the target's own tile a segment walks: the path is cut to its first 8 steps and then loses one more, a cut path too.</summary>
    [OriginalFunction(0x427990, OriginalFunctionScope.Partial)]
    public static int SegmentSteps(int pathSteps) => Math.Min(pathSteps, OriginalPathRequest.ResultCap) - 1;

    /// <summary>The cells of the next segment from <paramref name="from"/>, or null for no way. With <paramref name="wholeSegments"/> it is the original's segment
    /// (<see cref="NavigationRuleProfile.FollowRunEndsBesideLeader"/>), else the way ends at the first cell within the range.</summary>
    public static IReadOnlyList<CellCoord>? Plan(IRouteStepSource source, CellCoord from, CellCoord target, NearRouteRequest request, bool wholeSegments)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(request.Range, 1);
        if (request.OntoOnly) return request.StepsAside && RoutePlanner.Plan(source, from, target) is { Outcome: RouteOutcome.Found, Cells.Count: > 1 } whole ? whole.Cells : null;
        if (request.StepsAside && RoutePlanner.Plan(source, from, target, new RouteLimits().WithBudget(RouteLimits.WalkBudget(from, target))) is { Outcome: RouteOutcome.Found, Cells.Count: > 1 } onto)
            return Segment(onto.Cells, target, request.Range, wholeSegments);
        // A wall, a portal or an item whose run has no flag 0x4000 is first planned onto its own tile in the original; no goal asks that of a range above 0, so it is not built.
        var beside = RoutePlanner.PlanApproach(source, from, target);
        if (beside.Outcome != RouteOutcome.Found) return null;
        if (!wholeSegments) return UpToRange(beside.Cells, target, request.Range);
        var steps = Math.Min(beside.Cells.Count, OriginalPathRequest.ResultCap) - (request.EndsBeside ? 0 : request.Range - 1);
        return steps > 0 ? [.. beside.Cells.Take(steps)] : null;
    }

    /// <summary>What a segment walks of a way to the target's own tile.</summary>
    public static IReadOnlyList<CellCoord> Segment(IReadOnlyList<CellCoord> onto, CellCoord target, int range, bool wholeSegments) =>
        wholeSegments ? [.. onto.Take(SegmentSteps(onto.Count))] : UpToRange(onto, target, range);

    private static List<CellCoord> UpToRange(IReadOnlyList<CellCoord> cells, CellCoord target, int range)
    {
        var way = new List<CellCoord>();
        foreach (var cell in cells)
        {
            way.Add(cell);
            if (Math.Max(Math.Abs((long)target.X - cell.X), Math.Abs((long)target.Y - cell.Y)) <= range) break;
        }
        return way;
    }
}
