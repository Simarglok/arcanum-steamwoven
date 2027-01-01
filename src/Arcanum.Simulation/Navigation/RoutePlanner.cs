using Arcanum.Simulation.Movement;

namespace Arcanum.Simulation.Navigation;

/// <summary>
/// The click route's plan (ARC-WORLD-073): the original's path request (<see cref="OriginalPathRequest"/>, ledger DC2–DC8, LR1) over the
/// caller's step evidence: the goal's gate (some admitted neighbour enters it by an Open step), the direct attempt up to 32 cells on the
/// larger axis, else the search over a 64 × 64 window when both axes are under 32 apart, which drops a tile whose estimate over 10
/// exceeds the budget (<see cref="RouteLimits.Budget"/>). No partial route. Only Open steps are taken; Blocked, Unknown and Unsupported
/// evidence is never promoted. The whole route found is returned (<see cref="RoutePlan.Steps"/>); a walker takes the first segment and
/// plans again (LR3).
/// </summary>
public static class RoutePlanner
{
    private const int MaximumExtraCost = 1000;

    /// <param name="avoid">Cells no step may enter in this plan (the follower's cells where a step was refused, ARC-WORLD-073).</param>
    public static RoutePlan Plan(IRouteStepSource source, CellCoord from, CellCoord target, RouteLimits? limits = null, IReadOnlySet<CellCoord>? avoid = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        limits ??= new RouteLimits();
        if (!source.Contains(from)) return Refused(from, target, "ROUTE_SOURCE_OUTSIDE_AREA");
        if (!source.Contains(target)) return Refused(from, target, "ROUTE_TARGET_OUTSIDE_AREA");
        if (from == target) return new(from, target, RouteOutcome.AlreadyAtTarget, null, "ROUTE_ALREADY_AT_TARGET", [], 0, 0, 0, 0, 0, 0);
        if (Math.Abs((long)target.X - from.X) > limits.AxisDistance || Math.Abs((long)target.Y - from.Y) > limits.AxisDistance)
            return Refused(from, target, "ROUTE_TARGET_OUT_OF_RANGE");
        using var map = new SourceMap(source, target, avoid);
        OriginalPath path;
        try { path = OriginalPathRequest.Request(map, from, target, limits.Budget); }
        catch (OverflowException) { return Refused(from, target, "ROUTE_COORDINATE_OVERFLOW"); }
        if (path.End is OriginalPathEnd.Direct or OriginalPathEnd.Search)
        {
            var steps = path.Rotations.Take(path.Length).Select(r => (NeighborDirection)r).ToArray();
            return map.Done(from, limits, RouteOutcome.Found, path.End == OriginalPathEnd.Direct ? RouteMethod.Direct : RouteMethod.LocalSearch, steps,
                path.End == OriginalPathEnd.Direct ? "ROUTE_DIRECT" : "ROUTE_LOCAL_SEARCH", path.Expansions);
        }
        // Unknown evidence or the window's edge may hide a route; say so instead of reporting a proven blockage.
        var reason = path.End switch
        {
            OriginalPathEnd.Gate => map.Unknown ? "ROUTE_EVIDENCE_INCOMPLETE" : "ROUTE_NOT_FOUND",
            OriginalPathEnd.SearchOutOfRange => "ROUTE_SEARCH_OUT_OF_RANGE",
            // The budget dropped a cell: a corridor may pass it, whatever evidence was Unknown.
            OriginalPathEnd.SearchPruned => "ROUTE_BUDGET_EXHAUSTED",
            _ when map.Unknown => "ROUTE_EVIDENCE_INCOMPLETE",
            _ when path.WindowEdge => "ROUTE_WINDOW_EXHAUSTED",
            _ => "ROUTE_NOT_FOUND",
        };
        return map.Done(from, limits, RouteOutcome.NoRoute, null, [], reason, path.Expansions);
    }

    /// <summary>
    /// The attack's approach (ARC-WORLD-073, ledger AP1–AP4, 0x4280D0): a route to the target's own tile with the request's flag 0x1 (the
    /// goal's gate skipped, the step onto it untested) and the walk's first budget toward it, ending one step short of it; the cell it
    /// ends on is <see cref="RoutePlan.Target"/>. No route, or one of no step (the target next to the walker and no step onto it), is
    /// <see cref="RouteOutcome.NoRoute"/>: the attack ends (the original after about a second outside a round). No straight-line retry.
    /// </summary>
    [OriginalFunction(0x4280D0, OriginalFunctionScope.Partial)]
    public static RoutePlan PlanApproach(IRouteStepSource source, CellCoord from, CellCoord target, RouteLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        limits ??= new RouteLimits();
        if (!source.Contains(from)) return Refused(from, target, "ROUTE_SOURCE_OUTSIDE_AREA");
        if (!source.Contains(target)) return Refused(from, target, "ROUTE_TARGET_OUTSIDE_AREA");
        if (from == target) return Refused(from, target, "ROUTE_APPROACH_ON_TARGET");
        if (Math.Abs((long)target.X - from.X) > limits.AxisDistance || Math.Abs((long)target.Y - from.Y) > limits.AxisDistance)
            return Refused(from, target, "ROUTE_TARGET_OUT_OF_RANGE");
        using var map = new SourceMap(source, target);
        OriginalPath path;
        try { path = OriginalPathRequest.Request(map, from, target, Math.Min(RouteLimits.WalkBudget(from, target), limits.Budget), intoGoal: true); }
        catch (OverflowException) { return Refused(from, target, "ROUTE_COORDINATE_OVERFLOW"); }
        if (path.End is OriginalPathEnd.Direct or OriginalPathEnd.Search && path.Length > 0)
        {
            var steps = path.Rotations.Take(path.Length).Select(r => (NeighborDirection)r).ToArray();
            var end = from;
            foreach (var step in steps) end = Neighbor(end, step);
            return map.Done(from, limits, RouteOutcome.Found, path.End == OriginalPathEnd.Direct ? RouteMethod.Direct : RouteMethod.LocalSearch,
                steps, "ROUTE_APPROACH", path.Expansions, end);
        }
        var reason = path.End switch
        {
            OriginalPathEnd.Direct or OriginalPathEnd.Search => "ROUTE_APPROACH_ADJACENT",
            OriginalPathEnd.SearchOutOfRange => "ROUTE_SEARCH_OUT_OF_RANGE",
            // The budget dropped a cell: a corridor may pass it, whatever evidence was Unknown.
            OriginalPathEnd.SearchPruned => "ROUTE_BUDGET_EXHAUSTED",
            _ when map.Unknown => "ROUTE_EVIDENCE_INCOMPLETE",
            _ when path.WindowEdge => "ROUTE_WINDOW_EXHAUSTED",
            _ => "ROUTE_NOT_FOUND",
        };
        return map.Done(from, limits, RouteOutcome.NoRoute, null, [], reason, path.Expansions);
    }

    /// <summary>
    /// Steamwoven's way to a blow at <paramref name="target"/> (<see cref="Combat.CombatAnomalyProfile.BlockedAttackerStandsStill"/>): the cheapest route to a cell beside the target from which
    /// <paramref name="strikesFrom"/> holds, at most <see cref="StrikeSteps"/> steps and never over a trap the walker knows. It goes round a fire the walker keeps out of when a way of that length is left (a fire counts as eight steps), else through it. The light is not priced: the way is bounded by its steps. The limit is the same wherever the walker stands, so a walker on its way
    /// finds the rest of the same way and does not turn back. None when no such cell is reached, or when the walker stands on one.
    /// </summary>
    public static RoutePlan PlanStrike(IRouteStepSource source, CellCoord from, CellCoord target, Func<CellCoord, bool> strikesFrom, RouteLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(strikesFrom);
        limits ??= new RouteLimits();
        if (!source.Contains(from)) return Refused(from, target, "ROUTE_SOURCE_OUTSIDE_AREA");
        if (!source.Contains(target)) return Refused(from, target, "ROUTE_TARGET_OUTSIDE_AREA");
        if (from == target) return Refused(from, target, "ROUTE_APPROACH_ON_TARGET");
        if (Math.Max(Math.Abs((long)target.X - from.X), Math.Abs((long)target.Y - from.Y)) > StrikeSteps + 1) return Refused(from, target, "ROUTE_TARGET_OUT_OF_RANGE");
        var round = PlanStrike(source, from, target, strikesFrom, limits, fire: true);
        return round.Outcome == RouteOutcome.NoRoute && source.Fires is { Count: > 0 } ? PlanStrike(source, from, target, strikesFrom, limits, fire: false) : round;
    }

    private static RoutePlan PlanStrike(IRouteStepSource source, CellCoord from, CellCoord target, Func<CellCoord, bool> strikesFrom, RouteLimits limits, bool fire)
    {
        using var map = new SourceMap(source, target, fire: fire);
        BestFirst.Outcome found;
        // The step onto the target is the blow, one more than the walk.
        try { found = BestFirst.Run(new StrikeMap(map, target, strikesFrom), from, target, _ => true, StrikeSteps + 1, null); }
        catch (OverflowException) { return Refused(from, target, "ROUTE_COORDINATE_OVERFLOW"); }
        if (found.Path is not { Count: > 1 } path) return map.Done(from, limits, RouteOutcome.NoRoute, null, [], found.Path is null ? "ROUTE_NOT_FOUND" : "ROUTE_APPROACH_ADJACENT", found.Expansions);
        var steps = path.Take(path.Count - 1).Select(r => (NeighborDirection)r).ToArray();
        var end = from;
        foreach (var step in steps) end = Neighbor(end, step);
        return map.Done(from, limits, RouteOutcome.Found, RouteMethod.LocalSearch, steps, "ROUTE_STRIKE", found.Expansions, end);
    }

    /// <summary>The most steps of <see cref="PlanStrike"/>.</summary>
    public const int StrikeSteps = 16;

    // The walker's map with the step onto the target allowed only from a cell that strikes it, and no step onto a known trap.
    private sealed class StrikeMap(SourceMap map, CellCoord target, Func<CellCoord, bool> strikesFrom) : IOriginalPathMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => map.Step(from, rotation);
        public bool TileBlocked(CellCoord cell) => cell != target && map.HoldsTrap(cell);
        public OriginalPathTraversal Traverse(CellCoord from, int rotation) =>
            OriginalPathRequest.Neighbor(from, rotation) != target ? map.Traverse(from, rotation) : strikesFrom(from) ? OriginalPathTraversal.Open : new(true, false, null);
        public int EnterCost(CellCoord to) => to == target ? OriginalPathRequest.BaseCost : map.EnterCost(to);
        public bool DestinationOpen(CellCoord to) => true;
    }

    /// <summary>
    /// The PC's retry after no path (ARC-WORLD-073, ledger LR4, 0x426040 with flags 0x78): a straight line toward the goal, one
    /// <see cref="Toward"/> step at a time, every step accepted and none tested when planned (the walk tests each as it goes and stops
    /// at the first refused one); nothing beyond 32 cells on the larger axis (the direct attempt's limit).
    /// A walker that keeps to the dark (<see cref="IRouteStepSource.Light"/>) has no retry: its flag leaves out the straight line and the retry's own flags forbid the search, so it stays (ledger R6995-3).
    /// </summary>
    [OriginalFunction(0x426040, OriginalFunctionScope.Partial)]
    public static RoutePlan StraightRetry(IRouteStepSource source, CellCoord from, CellCoord target, RouteLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        limits ??= new RouteLimits();
        if (!source.Contains(from)) return Refused(from, target, "ROUTE_SOURCE_OUTSIDE_AREA");
        if (!source.Contains(target)) return Refused(from, target, "ROUTE_TARGET_OUTSIDE_AREA");
        if (from == target) return new(from, target, RouteOutcome.AlreadyAtTarget, null, "ROUTE_ALREADY_AT_TARGET", [], 0, 0, 0, 0, 0, 0);
        if (source.Light is not null) return new(from, target, RouteOutcome.NoRoute, null, "ROUTE_NOT_FOUND", [], 0, 0, 0, 0, 0, 0);
        if (Math.Max(Math.Abs((long)target.X - from.X), Math.Abs((long)target.Y - from.Y)) > Math.Min(limits.AxisDistance, OriginalPathRequest.DirectLimit))
            return Refused(from, target, "ROUTE_TARGET_OUT_OF_RANGE");
        var steps = new List<NeighborDirection>();
        for (var cell = from; cell != target; cell = Neighbor(cell, steps[^1])) steps.Add(Toward(cell, target));
        return new(from, target, RouteOutcome.Found, RouteMethod.StraightRetry, "ROUTE_STRAIGHT_RETRY", steps.ToArray(), limits.SegmentSteps, 0, 0, 0, 0, 0);
    }

    /// <summary>
    /// The back-off's "away" destination (ARC-AI-1512, 0x41F6C0 behind the request flag 0x800 of 0x4AC7B0): <see cref="OriginalPathRequest.Away"/>
    /// over the caller's step evidence, in the caller's cells; none when <paramref name="from"/> lies outside the area or no line is clear.
    /// </summary>
    public static CellCoord? AwayTile(IRouteStepSource source, CellCoord from, CellCoord target, int range)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.Contains(from)) return null;
        // The back-off's request does not ask for fire (ledger R5779-14).
        using var map = new SourceMap(source, target, fire: false);
        try { return OriginalPathRequest.Away(map, from, target, range); }
        catch (OverflowException) { return null; }
    }

    /// <summary>The straight-line rule (0x4B8D50): diagonal unless the minor remaining delta is under half the major one.</summary>
    public static NeighborDirection Toward(CellCoord from, CellCoord target)
    {
        if (from == target) throw new ArgumentException("ROUTE_SAME_CELL");
        return (NeighborDirection)OriginalPathRequest.Rotation(from, target);
    }

    /// <summary>The adjacent cell in <paramref name="direction"/> (checked arithmetic).</summary>
    public static CellCoord Neighbor(CellCoord cell, NeighborDirection direction) => MovementGeometry.Neighbor(cell, direction);

    private static RoutePlan Refused(CellCoord from, CellCoord target, string reason) =>
        new(from, target, RouteOutcome.Refused, null, reason, [], 0, 0, 0, 0, 0, 0);

    /// <summary>
    /// The caller's step evidence as the request's map: a step leaves the area outside it; no tile is blocked by itself (the step's
    /// verdict decides); an Open step passes, across a window piece when it has extra cost; a refused cardinal step the source says an
    /// object refused drops its tile; every step costs 10, or 90 onto a trap the walker knows (ARC-WORLD-5470, ledger DC8), and 80 more onto a fire it keeps out of (R5779-5); the goal's gate is an admitted neighbour entering it by an Open step. Each
    /// directed step is asked at most once per plan. ARC-AI-4687: the steps asked are one table (verdict and extra cost) the thread lends
    /// to one plan at a time and gets back empty when the map is disposed; a plan that starts while another holds it (a source that plans
    /// again inside a step) gets a table of its own.
    /// </summary>
    internal sealed class SourceMap(IRouteStepSource source, CellCoord target, IReadOnlySet<CellCoord>? avoid = null, bool fire = true) : IOriginalPathMap, IDisposable
    {
        // A table grown past this many steps is not kept for the next plan (a 64 × 64 window has 32 768 directed steps).
        internal const int KeptSteps = 1 << 16;
        [ThreadStatic] private static Dictionary<(CellCoord, NeighborDirection), Asked>? t_spare;

        private Dictionary<(CellCoord, NeighborDirection), Asked>? _asked = Rent();
        private int _assessed, _blocked, _unknown, _unsupported;
        internal bool Unknown => _unknown > 0;

        // One asked step: its verdict, and its extra cost once asked (an Open step's), else -1.
        private readonly record struct Asked(RouteStepVerdict Verdict, int Extra);

        private static Dictionary<(CellCoord, NeighborDirection), Asked> Rent()
        {
            var spare = t_spare;
            t_spare = null;
            return spare ?? [];
        }

        /// <summary>Gives the table back to the thread, emptied (the plan's result already counts what it needs).</summary>
        public void Dispose()
        {
            var asked = _asked;
            _asked = null;
            if (asked is null) return;
            var keep = asked.Count <= KeptSteps;
            asked.Clear();
            if (keep) t_spare = asked;
        }

        private Dictionary<(CellCoord, NeighborDirection), Asked> Table => _asked ?? throw new ObjectDisposedException(nameof(SourceMap));

        public CellCoord? Step(CellCoord from, int rotation)
        {
            var next = OriginalPathRequest.Neighbor(from, rotation);
            return source.Contains(next) ? next : null;
        }

        public bool TileBlocked(CellCoord cell) => false;

        public OriginalPathTraversal Traverse(CellCoord from, int rotation)
        {
            var direction = (NeighborDirection)rotation;
            if (avoid is { Count: > 0 } && avoid.Contains(OriginalPathRequest.Neighbor(from, rotation))) return new(true, false, null);
            if (Verdict(from, direction) != RouteStepVerdict.Open)
                return new(true, false, (rotation & 1) == 1 && source.StepRefusedByObject(from, direction) ? 2 : null);
            return new(false, Extra(from, direction) > 0, null);
        }

        // Read once: the walker's knowledge does not change within a plan.
        private readonly IReadOnlySet<CellCoord>? _traps = source.KnownTraps is { Count: > 0 } traps ? traps : null;

        private readonly IReadOnlySet<CellCoord>? _fires = fire && source.Fires is { Count: > 0 } fires ? fires : null;

        private readonly Func<CellCoord, int>? _light = source.Light;
        private Dictionary<CellCoord, int>? _levels;

        public bool KeepsToDark => _light is not null;

        public int Light(CellCoord cell)
        {
            if (_light is null) return 0;
            if (!(_levels ??= []).TryGetValue(cell, out var level)) _levels[cell] = level = _light(cell);
            return level;
        }

        internal bool HoldsTrap(CellCoord cell) => _traps?.Contains(cell) == true;

        public int EnterCost(CellCoord to) => (HoldsTrap(to) ? OriginalPathRequest.TrapCost : OriginalPathRequest.BaseCost)
            + (_fires?.Contains(to) == true ? OriginalPathRequest.FireCost : 0);

        public bool DestinationOpen(CellCoord to)
        {
            if (avoid?.Contains(to) == true || source.GoalHoldsCritter(to)) return false;
            foreach (var direction in Enum.GetValues<NeighborDirection>())
            {
                var (dx, dy) = MovementGeometry.Delta(direction);
                if ((long)to.X - dx is < int.MinValue or > int.MaxValue || (long)to.Y - dy is < int.MinValue or > int.MaxValue) continue;
                var neighbor = new CellCoord(to.X - dx, to.Y - dy);
                if (source.Contains(neighbor) && Verdict(neighbor, direction) == RouteStepVerdict.Open) return true;
            }
            return false;
        }

        private RouteStepVerdict Verdict(CellCoord cell, NeighborDirection direction)
        {
            var table = Table;
            if (table.TryGetValue((cell, direction), out var known)) return known.Verdict;
            var verdict = source.Assess(cell, direction);
            if (!Enum.IsDefined(verdict)) throw new InvalidOperationException("ROUTE_VERDICT_INVALID");
            table.Add((cell, direction), new(verdict, -1));
            _assessed++;
            if (verdict == RouteStepVerdict.Blocked) _blocked++;
            else if (verdict == RouteStepVerdict.Unknown) _unknown++;
            else if (verdict == RouteStepVerdict.Unsupported) _unsupported++;
            return verdict;
        }

        // Extra cost of an Open step (asked only after its verdict), asked once per step and bounded.
        private int Extra(CellCoord cell, NeighborDirection direction)
        {
            var table = Table;
            var known = table[(cell, direction)];
            if (known.Extra >= 0) return known.Extra;
            var extra = source.ExtraCost(cell, direction);
            if (extra is < 0 or > MaximumExtraCost) throw new InvalidOperationException("ROUTE_EXTRA_COST_INVALID");
            table[(cell, direction)] = known with { Extra = extra };
            return extra;
        }

        internal RoutePlan Done(CellCoord from, RouteLimits limits, RouteOutcome outcome, RouteMethod? method, NeighborDirection[] steps, string reason, int expansions,
            CellCoord? end = null) =>
            new(from, end ?? target, outcome, method, reason, steps, limits.SegmentSteps, _assessed, expansions, _blocked, _unknown, _unsupported);
    }
}
