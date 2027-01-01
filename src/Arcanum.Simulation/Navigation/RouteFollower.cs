using Arcanum.Simulation.Movement;

namespace Arcanum.Simulation.Navigation;

public enum RouteFollowStatus { Idle, Following, Arrived, Stopped }

/// <summary>
/// ARC-DEV-149: the first plan toward a walk's goal as the goal table's walk asks it (<see cref="RouteFollower.PlanWalk"/>): the plan, whether only a corridor reaches the goal (<see cref="Far"/>: the follower's own
/// walk takes the goal), and whether it is the PC's straight-line retry (<see cref="Straight"/>, ledger LR4: every later plan of the run is the straight line).
/// </summary>
public sealed record RouteWalkPlan(RoutePlan Plan, bool Far, bool Straight);

/// <summary>One bounded advance the host must run next: advance to <see cref="Until"/> with exactly these batches.</summary>
public sealed record RouteSubAdvance(SimulationTime Until, IReadOnlyList<InputBatch> Batches);

/// <summary>Every sub-advance one drive ran, in order; a failed drive stops at the first non-completed result.</summary>
public sealed record RouteDrive(MovementState State, IReadOnlyList<MovementResult> Advances, string? FailureCode)
{
    public bool Completed => FailureCode is null;
}

/// <summary>
/// Click-to-move goal follower over <see cref="MovementRuntime"/>. A click sets a goal cell; the follower turns
/// <see cref="RoutePlanner"/> segments into ordinary actor intents at exact step boundaries, plans again after each segment and
/// never cancels a step it started: a new goal or a stop takes effect at the next cell centre. It owns no clock, I/O or evidence;
/// the host runs every advance. ARC-WORLD-073, the original's walk (ledger LR2–LR4): each plan asks the request with the walk's
/// budget, <c>min(4 × distance + 5, 200)</c> from where the walker stands (a pop between two plans clears the budget, so every
/// plan is a first one), and the walker takes at most 8 rotations before it plans again; a host that walks the PC
/// (<c>straightRetry</c>) gets the straight-line retry when a plan finds no path (<see cref="RoutePlanner.StraightRetry"/>), and every
/// later plan toward that goal is the straight line again; the movement tests its steps as they are walked (a refused one stops
/// the walk, <c>ROUTE_STEP_DENIED</c>). With <c>segmentEndCritterEndsWalk</c> answering yes (the Original rule mode, ledger LR5) the
/// walk ends before a segment's last step into a cell holding a living critter (<c>ROUTE_SEGMENT_END_CRITTER</c>). A host that asks
/// for it (<c>replanOnDenial</c>, the viewer's click route until ARC-WORLD-074 lets the walker step through critters) gets, for a
/// refused step of a normal plan, a new plan that avoids the refused cell, at most <see cref="DenialReplanMaximum"/> times a goal,
/// unless <c>refusedStepEndsWalk</c> answers yes at the refusal (the Original rule mode, ARC-WORLD-3694: the walk ends there).
/// ARC-WORLD-042: with corridor limits given (a host opts in; the player's click route does, a companion follow does not),
/// a goal of the source the local planner cannot reach (beyond its 32-cell reach, or behind its window's edge or expansion
/// limit) is followed along a <see cref="RouteCorridor"/> over the whole source, from waypoint to waypoint with the local
/// planner; a leg that fails on the way (an occupant on a waypoint) builds the corridor again once from where the actor
/// stands; a corridor that only nears the goal (no route reaches it) stops at its end with <c>ROUTE_PARTIAL</c>, and one
/// that reaches nothing stops with its own reason. A goal outside the source stays refused; a host heads for one through
/// the end of its own partial corridor (a streamed window, ARC-RENDER-024). ARC-WORLD-072: a host may also say, per goal,
/// whether the goal may follow a corridor (<c>corridorAllowed</c>, asked when a goal is set: the Original rule mode has no
/// corridor, so its far click does not move, <see cref="NavigationRuleProfile.FarClickDoesNotMove"/>, and since ARC-WORLD-073 a
/// near goal the request cannot reach gets the original's straight-line retry instead). Without it, the corridor limits decide alone.
/// </summary>
public sealed class RouteFollower
{
    public const int SubAdvanceMaximum = 1024;
    private readonly IRouteStepSource _source;
    private readonly RouteLimits _limits;
    private NeighborDirection[] _segment = [];
    private int _segmentNext;
    private CellCoord? _segmentCell;
    private SimulationTime? _requestedAt;
    private InputKey? _issued;

    public const int DenialReplanMaximum = 8;

    public RouteFollower(IRouteStepSource source, RouteLimits? limits = null, RouteCorridorLimits? corridorLimits = null, Func<bool>? corridorAllowed = null,
        bool straightRetry = false, Func<bool>? segmentEndCritterEndsWalk = null, bool replanOnDenial = false, Func<bool>? refusedStepEndsWalk = null)
    {
        _refusedStepEndsWalk = refusedStepEndsWalk;
        _segmentEndCritter = segmentEndCritterEndsWalk;
        _replanOnDenial = replanOnDenial;
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _limits = limits ?? new RouteLimits();
        _corridorLimits = corridorLimits;
        _corridorAllowed = corridorAllowed;
        _straightRetry = straightRetry;
    }
    private readonly RouteCorridorLimits? _corridorLimits;
    private readonly Func<bool>? _corridorAllowed;

    /// <summary>ARC-DEV-302 (GT148, D8): the walker is held (a paralysis or stone, or an entangle under Steamwoven) when this answers true: the route stays following and asks for no
    /// step (a neutral intent at the step end), and goes on when the hold ends. Null: never held.</summary>
    public Func<bool>? Held { get; set; }

    /// <summary>ARC-MAGIC-5460: whether a created piece holds the refused step (from a cell in a direction): the walk of this follower's own goal is then planned again from there. Null: such a step is refused as any other.</summary>
    public Func<CellCoord, NeighborDirection, bool>? NewPieceOn { get; set; }
    /// <summary>What ends the walk before its next step, asked where the step is chosen, of the cell it begins from (true: it needs a new plan), a given step excepted: a stop reason, or null to walk on. Null: nothing does.</summary>
    public Func<CellCoord, bool, string?>? EndsWalk { get; set; }
    /// <summary>Whether a walker that keeps to the dark (<see cref="IRouteStepSource.Light"/>) gets no straight line now (<see cref="NavigationRuleProfile.HiddenWalkerHasNoStraightLine"/>), asked at each plan of one. Null: it gets one as any other.</summary>
    public Func<bool>? NoStraightWhenHidden { get; set; }
    /// <summary>Whether something has to be done before a step of this follower's own goal (from a cell in a direction): the actor stops on the cell, the route stays following and asks again (<see cref="WaitingStep"/>). A given step is
    /// never asked. Null: every step goes.</summary>
    public Func<CellCoord, NeighborDirection, bool>? WaitsBefore { get; set; }
    /// <summary>The step <see cref="WaitsBefore"/> holds back now; null when none.</summary>
    public (CellCoord From, CellCoord To)? WaitingStep { get; private set; }
    private readonly bool _straightRetry;
    // Whether the current goal may follow a corridor: the host's answer when the goal was set.
    private bool _farCorridorForGoal;
    // The straight-line retry entered for this goal (LR4, the run's flag 0x400): every later plan is the straight line.
    private bool _retried;
    private readonly Func<bool>? _segmentEndCritter;
    private readonly bool _replanOnDenial;
    private readonly Func<bool>? _refusedStepEndsWalk;
    // Cells where a step of this goal's walk was refused, which its later plans avoid.
    private readonly HashSet<CellCoord> _avoid = [];
    private int _waypointNext;
    private bool _corridorRebuilt;
    // ARC-WORLD-5470: the traps known when the corridor was built.
    private IReadOnlySet<CellCoord>? _corridorTraps, _corridorFires;
    private bool _corridorDark;
    /// <summary>The corridor followed toward the current goal (ARC-WORLD-042), null while the local planner reaches it.</summary>
    public RouteCorridor? Corridor { get; private set; }

    public RouteFollowStatus Status { get; private set; }
    public CellCoord? Target { get; private set; }
    /// <summary>Chebyshev distance from <see cref="Target"/> at which the goal counts as reached (0: on the goal cell).
    /// A companion follow goal (ARC-WORLD-016) stops within its range of the leader; a click goal uses 0.</summary>
    public int Range { get; private set; }
    /// <summary>Whether the goal is a run near a leader as the original's goal 56 (<see cref="SetTarget"/>): each segment ends one step before the planned path's own end and the range is asked only between two segments.</summary>
    public bool Beside { get; private set; }
    // Where the leader of a follow goal stands now (Lead); the target is the tile the segment under way was planned to.
    private CellCoord? _lead;
    public string? StopReason { get; private set; }
    /// <summary>The newest plan made for the current goal, including a failed one.</summary>
    public RoutePlan? LastPlan { get; private set; }
    public int PlannedSegments { get; private set; }
    public IReadOnlyList<NeighborDirection> RemainingSegment => Array.AsReadOnly(_segment[_segmentNext..]);

    /// <summary>Sets a goal observed at <paramref name="observedAt"/>, reached when the actor settles within
    /// <paramref name="range"/> cells of it. The goal already followed with the same range is kept (no replan, no duplicate).</summary>
    /// <param name="beside">The run near a leader of the original (<see cref="Beside"/>).</param>
    public bool SetTarget(CellCoord target, SimulationTime observedAt, int range = 0, bool beside = false)
    {
        if (!observedAt.IsValid) throw new ArgumentException("ROUTE_TIME_INVALID", nameof(observedAt));
        if (range is < 0 or > RouteLimits.AxisDistanceMaximum) throw new ArgumentOutOfRangeException(nameof(range));
        var farCorridor = _corridorAllowed?.Invoke() ?? true;
        // The goal followed is kept, unless the host's answer changed (a rule-mode switch since): then it is a new goal.
        if (Status == RouteFollowStatus.Following && Target == target && Range == range && Beside == beside && farCorridor == _farCorridorForGoal) return false;
        Target = target; Range = range; Beside = beside; _lead = null; Status = RouteFollowStatus.Following; StopReason = null; LastPlan = null; PlannedSegments = 0; Given = false;
        _requestedAt = observedAt; ResetSegment(); Corridor = null; _waypointNext = 0; _corridorRebuilt = false;
        _farCorridorForGoal = farCorridor; _retried = false; _avoid.Clear();
        return true;
    }

    /// <summary>
    /// The leader of the goal followed stands on <paramref name="leader"/> now: the segment under way is walked on as it was planned and the next one is planned to that tile, as the original's goal 5 walks its stored
    /// path without a look at the target (ledger R5879-3). The range is asked of that tile. No effect without a goal of the follower's own.
    /// </summary>
    public void Lead(CellCoord leader) { if (Status == RouteFollowStatus.Following && !Given) _lead = leader; }

    /// <summary>
    /// ARC-DEV-149 (MIG13 S10b-2b): the first plan of a walk toward <paramref name="goal"/> from <paramref name="from"/> the goal table's walk asks (the node 0x426040): the request with the walk's budget
    /// <c>min(4 × distance + 5, 200)</c> (LR2), or the straight line when <paramref name="straight"/> (the run's flag 0x400 was set by an earlier retry); a plan that found no path for a host that walks the PC
    /// (<c>straightRetry</c>) gets the straight-line retry (LR4). A goal only a corridor reaches (the corridor limits given and allowed for the goal, the planner's reach or budget refused it) answers
    /// <see cref="RouteWalkPlan.Far"/>: the follower's own walk takes it (<see cref="SetTarget"/>). The follower's goal and state are untouched.
    /// </summary>
    public RouteWalkPlan PlanWalk(CellCoord from, CellCoord goal, bool straight)
    {
        if (straight) return new(Straight(from, goal), false, true);
        var plan = Plan(from, goal);
        if (plan.Outcome == RouteOutcome.Found) return new(plan, false, false);
        if (_corridorLimits is not null && (_corridorAllowed?.Invoke() ?? true) && CorridorReasons.Contains(plan.ReasonCode)) return new(plan, true, false);
        if (_straightRetry && plan.Outcome == RouteOutcome.NoRoute && Straight(from, goal) is { Outcome: RouteOutcome.Found } retry) return new(retry, false, true);
        return new(plan, false, false);
    }

    /// <summary>
    /// ARC-DEV-149 (MIG13 S10b-2b): the goal is one step the goal table's walk gave (<see cref="GiveStep"/>), not a goal of the follower's own (<see cref="SetTarget"/>).
    /// </summary>
    public bool Given { get; private set; }

    /// <summary>
    /// ARC-DEV-149 (MIG13 S10b-2b, goal-table.md S10b-2b): the goal table's goal 5 takes one step: the follower becomes the walk's feet for exactly that step, from <paramref name="from"/>, the cell the
    /// actor stands on or is stepping to, to the adjacent cell <paramref name="to"/>. The follower plans nothing for it (the table planned the path) and issues the intent at the exact step end like any of its own;
    /// the step's refusal ends the goal (<c>ROUTE_STEP_DENIED</c>, no replan around it: the original's walk does not re-route a refused step of a PC), and reaching <paramref name="to"/> arrives. The critter test before a
    /// segment's last step (ledger LR5) is the table's, not asked here. False for cells that are not neighbours.
    /// </summary>
    /// <remarks>With <paramref name="passesCritters"/> (ARC-WORLD-3897) the host admits this one step past living critters (<see cref="GivenStepPassesCritters"/>).
    /// With <paramref name="tested"/> (ARC-MAGIC-5460) the step belongs to a straight-line run (flag 0x400), whose every step the original tests (<see cref="StepPlanned"/>).</remarks>
    public bool GiveStep(CellCoord from, CellCoord to, SimulationTime observedAt, bool passesCritters = false, bool tested = false)
    {
        if (!observedAt.IsValid) throw new ArgumentException("ROUTE_TIME_INVALID", nameof(observedAt));
        if (from == to || Math.Max(Math.Abs((long)to.X - from.X), Math.Abs((long)to.Y - from.Y)) != 1) return false;
        var direction = RoutePlanner.Toward(from, to);
        if (RoutePlanner.Neighbor(from, direction) != to) return false;
        Target = to; Range = 0; Beside = false; _lead = null; Status = RouteFollowStatus.Following; StopReason = null; LastPlan = null; PlannedSegments = 0;
        _requestedAt = observedAt; Corridor = null; _waypointNext = 0; _corridorRebuilt = false;
        _farCorridorForGoal = false; _retried = false; _avoid.Clear();
        _segment = [direction]; _segmentNext = 0; _segmentCell = from; Given = true; _givenPassesCritters = passesCritters; _givenTested = tested;
        return true;
    }

    /// <summary>
    /// ARC-DEV-163: the step <see cref="GiveStep"/> was given from <paramref name="from"/> to <paramref name="to"/> is queued and not begun yet: the follower still holds it and the actor has not taken it. The follower issues a given
    /// step at the exact end of the step under way, so a step given in the last stretch of the step before it begins only in the advance that crosses that end; the table's walk waits for it. False once the actor
    /// took the step, once the grid refused it (<c>ROUTE_STEP_DENIED</c>) or the actor was moved off <paramref name="from"/> (<c>ROUTE_GIVEN_STEP_LOST</c>): the follower no longer follows it.
    /// </summary>
    public bool GivenStepPending(CellCoord from, CellCoord to) =>
        Given && Status == RouteFollowStatus.Following && Target == to && _segmentCell == from && _segmentNext < _segment.Length;

    /// <summary>ARC-WORLD-3897: whether the step <paramref name="from"/> → <paramref name="to"/> is the given step still pending and was given to pass living critters: the movement
    /// asks it when it admits the step.</summary>
    public bool GivenStepPassesCritters(CellCoord from, CellCoord to) => _givenPassesCritters && GivenStepPending(from, to);
    private bool _givenPassesCritters;
    private bool _givenTested;

    /// <summary>ARC-MAGIC-5460 (0x427110): whether the step <paramref name="from"/> → <paramref name="to"/> is the next one of the segment planned before (its own or the given step) and the original tests no
    /// object on it: every such step but those of a straight-line retry (run flag 0x400).</summary>
    public bool StepPlanned(CellCoord from, CellCoord to) => Status == RouteFollowStatus.Following && _segmentCell == from && _segmentNext < _segment.Length
        && RoutePlanner.Neighbor(from, _segment[_segmentNext]) == to && !(Given ? _givenTested : _retried);

    /// <summary>ARC-WORLD-016: sets the goal of a walk that a refused step stopped (<c>ROUTE_STEP_DENIED</c>) again, so it is planned from where
    /// the actor stands. False for any other state, and when a refused step ends the walk (<c>refusedStepEndsWalk</c>, ARC-WORLD-3694).</summary>
    public bool RetryDeniedGoal(SimulationTime observedAt) =>
        this is { Status: RouteFollowStatus.Stopped, StopReason: "ROUTE_STEP_DENIED", Target: { } goal }
        && _refusedStepEndsWalk?.Invoke() != true && SetTarget(goal, observedAt, Range);

    /// <summary>Drops the goal; a started step still finishes at its cell centre.</summary>
    public void Stop(SimulationTime observedAt, string reason = "ROUTE_STOPPED_BY_HOST")
    {
        if (!observedAt.IsValid) throw new ArgumentException("ROUTE_TIME_INVALID", nameof(observedAt));
        ArgumentException.ThrowIfNullOrEmpty(reason);
        if (Status != RouteFollowStatus.Following) return;
        Finish(RouteFollowStatus.Stopped, reason); _requestedAt = observedAt;
    }

    /// <summary>
    /// The next advance toward <paramref name="target"/>. Decisions are made only at a settled cell or at the exact end
    /// of the current step, for the cell the actor will stand on, so no input lands inside a step. Planning happens
    /// here, so <see cref="LastPlan"/>, <see cref="PlannedSegments"/> and a plan failure are recorded even if the host
    /// does not run the returned advance. While following, the goal owns movement; otherwise the follower clears only an
    /// intent it issued itself. Observation times gate a settled actor only: a goal change made during a step applies at
    /// that step's end.
    /// </summary>
    public RouteSubAdvance Next(MovementState state, SimulationTime target)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!target.IsValid || target.Value < state.Time.Value) throw new ArgumentException("ROUTE_TARGET_TIME_INVALID", nameof(target));
        if (state.Segment is { } segment)
        {
            if (segment.EndTime.Value > target.Value) return new(target, []);
            // While following, the click owns movement; afterwards only an intent the follower issued is cleared.
            // With nothing of its own to decide, the follower never splits another source's advance at a step end.
            if (Status != RouteFollowStatus.Following && !Owned(state)) return new(target, []);
            var intent = Desired(state.Phase == MovementPhase.Returning ? segment.From : segment.To);
            if (intent == state.LatestIntent) return new(segment.EndTime, []);
            return new(segment.EndTime, [Issue(state, segment.EndTime, intent)]);
        }
        var owned = Status == RouteFollowStatus.Following || Owned(state);
        var desired = Desired(state.CommittedCell);
        if (!desired.Active && !(state.LatestIntent.Active && owned)) return new(target, []);
        // A settled actor takes the input when the goal was observed, or at the target if that time is already closed.
        var at = target;
        if (_requestedAt is { } requested && Admissible(state, requested))
        {
            if (requested.Value > target.Value) return new(target, []); // Not observed yet within this advance.
            at = requested;
        }
        if (!Admissible(state, at)) return new(target, []);
        // A settled actor with an active intent was denied its last step: clear it first so the new one is material.
        return new(at, [desired.Active && state.LatestIntent.Active ? Issue(state, at, ActorIntent.Neutral, desired) : Issue(state, at, desired)]);
    }

    /// <summary>Records one completed advance: consumed segment steps, denials and arrival.</summary>
    public void Observe(MovementResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Status != MovementStatus.Completed || result.State is null) throw new ArgumentException("ROUTE_RESULT_NOT_COMPLETED", nameof(result));
        foreach (var e in result.Events)
        {
            if (Status != RouteFollowStatus.Following) break;
            if (e.Kind == MovementEventKind.StepStarted)
            {
                if (_segmentCell == e.Key.From && _segmentNext < _segment.Length && _segment[_segmentNext] == e.Key.Direction)
                { _segmentNext++; _segmentCell = e.Key.To; }
                else ResetSegment(); // Someone else moved the actor: plan again from where it stands.
            }
            else if (e.Kind == MovementEventKind.StepRejected)
            {
                // Until the walker steps through critters (ARC-WORLD-074) a refused step of a normal plan plans again around its cell.
                var refused = RoutePlanner.Neighbor(e.Key.From, e.Key.Direction);
                // ARC-MAGIC-5460: a piece that came after the plan; the next plan sees it (and ends the goal when there is no way), so the cell needs no avoiding.
                if (!Given && !_retried && NewPieceOn?.Invoke(e.Key.From, e.Key.Direction) == true) { ResetSegment(); continue; }
                if (_replanOnDenial && _refusedStepEndsWalk?.Invoke() != true && !_retried && Target is { } goal && refused != goal && _avoid.Count < DenialReplanMaximum && _avoid.Add(refused)) ResetSegment();
                else Finish(RouteFollowStatus.Stopped, "ROUTE_STEP_DENIED");
            }
        }
        var state = result.State;
        if (Status == RouteFollowStatus.Following && state.Phase == MovementPhase.Settled && Reached(state.CommittedCell))
            Finish(RouteFollowStatus.Arrived, "ROUTE_ARRIVED");
        if (Status != RouteFollowStatus.Following && !state.LatestIntent.Active) _requestedAt = null;
    }

    /// <summary>Runs <see cref="Next"/>/<see cref="Observe"/> until <paramref name="target"/> through the host's advance.</summary>
    public RouteDrive Drive(MovementState state, SimulationTime target, Func<SimulationTime, IReadOnlyList<InputBatch>, MovementResult> advance)
    {
        ArgumentNullException.ThrowIfNull(advance);
        var results = new List<MovementResult>();
        for (var i = 0; i < SubAdvanceMaximum; i++)
        {
            var step = Next(state, target);
            var result = advance(step.Until, step.Batches);
            results.Add(result);
            if (result.Status != MovementStatus.Completed || result.State is null) return new(state, results.AsReadOnly(), "ROUTE_ADVANCE_REJECTED");
            Observe(result);
            state = result.State;
            if (step.Until == target) return new(state, results.AsReadOnly(), null);
        }
        return new(state, results.AsReadOnly(), "ROUTE_SUB_ADVANCE_LIMIT");
    }

    private ActorIntent Desired(CellCoord cell)
    {
        WaitingStep = null;
        if (Status == RouteFollowStatus.Following && _lead is { } led && SegmentOver(cell)) { Target = led; _lead = null; }
        if (Status != RouteFollowStatus.Following || Target is not { } goal || Reached(cell)) return ActorIntent.Neutral;
        if (Held?.Invoke() == true) return ActorIntent.Neutral;
        if (!Given && EndsWalk?.Invoke(cell, SegmentOver(cell)) is { } ended) { Finish(RouteFollowStatus.Stopped, ended); return ActorIntent.Neutral; }
        if (Given && SegmentOver(cell))
        {
            // The given step's cell is not where the actor stands (it was displaced) or the step is taken: nothing of the follower's own to plan; the table decides next.
            Finish(RouteFollowStatus.Stopped, "ROUTE_GIVEN_STEP_LOST");
            return ActorIntent.Neutral;
        }
        if (SegmentOver(cell))
        {
            // ARC-WORLD-5470: a waypoint chosen before a trap became known (or was gone), or before a fire began or ended or the walker began or ceased to keep to the dark, is chosen again from here; with no corridor from here the old one stands.
            if (Corridor is not null && _corridorLimits is { } known && !(ReferenceEquals(_corridorTraps, _source.KnownTraps) && ReferenceEquals(_corridorFires, _source.Fires) && _corridorDark == _source.Light is not null))
            {
                (_corridorTraps, _corridorFires, _corridorDark) = (_source.KnownTraps, _source.Fires, _source.Light is not null);
                if (RouteCorridor.Plan(_source, cell, goal, known) is { Outcome: RouteCorridorOutcome.Found or RouteCorridorOutcome.Partial } again) { Corridor = again; _waypointNext = 0; }
            }
            var local = LocalGoal(cell, goal);
            if (local is null) { Finish(RouteFollowStatus.Stopped, "ROUTE_PARTIAL"); return ActorIntent.Neutral; }
            var plan = _retried ? Straight(cell, local.Value) : Plan(cell, local.Value, Corridor is not null);
            string? corridorStop = null;
            // Beyond the request's reach: a corridor over the whole source, once per goal; a leg along it that fails (an occupant
            // on its waypoint) builds it once more from here.
            if (plan.Outcome != RouteOutcome.Found && !_retried && _corridorLimits is { } corridorLimits && _farCorridorForGoal
                && (Corridor is null ? CorridorReasons.Contains(plan.ReasonCode) : !_corridorRebuilt))
            {
                _corridorRebuilt = Corridor is not null;
                Corridor = RouteCorridor.Plan(_source, cell, goal, corridorLimits); _waypointNext = 0; (_corridorTraps, _corridorFires, _corridorDark) = (_source.KnownTraps, _source.Fires, _source.Light is not null);
                if (Corridor.Outcome is RouteCorridorOutcome.NoRoute or RouteCorridorOutcome.Refused) corridorStop = Corridor.ReasonCode;
                else if (LocalGoal(cell, goal) is not { } waypoint) { Finish(RouteFollowStatus.Stopped, "ROUTE_PARTIAL"); return ActorIntent.Neutral; }
                else { local = waypoint; plan = Plan(cell, waypoint, corridor: true); }
            }
            // ARC-DEV-2100: a leg of Steamwoven's corridor that the local request cannot find from here (its search is bounded, LR1-LR3; the
            // walker may stand off the corridor's cells, the local plans break ties their own way) is walked on the cells of a corridor to the
            // same cell built from here (which the shared search reaches, so an occupant on the cell still stops the walk): the PC's straight
            // line (LR4) would run into the wall the corridor goes around. A walk without a corridor (the Original rule mode never has one,
            // LR7) is unchanged.
            if (plan.Outcome == RouteOutcome.NoRoute && !_retried && corridorStop is null && Corridor is not null && _corridorLimits is { } ownLimits && _farCorridorForGoal
                && local is { } leg && RouteCorridor.Plan(_source, cell, leg, ownLimits).WalkPlan(_limits) is { } walk)
            { plan = walk; corridorStop = null; }
            // LR4: no path for the PC: a straight line toward the cell it heads for, tested as it is walked; from then on every plan.
            if (plan.Outcome != RouteOutcome.Found && _straightRetry && !_retried && plan.Outcome == RouteOutcome.NoRoute)
            {
                _retried = true;
                if (Straight(cell, local.Value) is { Outcome: RouteOutcome.Found } retry) { plan = retry; corridorStop = null; }
            }
            LastPlan = plan;
            if (plan.Outcome != RouteOutcome.Found) { Finish(RouteFollowStatus.Stopped, corridorStop ?? plan.ReasonCode); return ActorIntent.Neutral; }
            _segment = plan.Segment.ToArray(); _segmentNext = 0; _segmentCell = cell; PlannedSegments++;
            if (Beside) _segment = _segment[..NearRoute.SegmentSteps(_segment.Length)];
            if (_segment.Length == 0) { Finish(RouteFollowStatus.Stopped, "ROUTE_BESIDE"); return ActorIntent.Neutral; }
        }
        // LR5: before a segment's last step the cell it enters is checked for a living critter (Original ends the walk there).
        if (!Given && _segmentNext == _segment.Length - 1 && _segmentEndCritter?.Invoke() == true && _source.StepEntersCritter(cell, _segment[_segmentNext]))
        { Finish(RouteFollowStatus.Stopped, "ROUTE_SEGMENT_END_CRITTER"); return ActorIntent.Neutral; }
        if (!Given && WaitsBefore?.Invoke(cell, _segment[_segmentNext]) == true)
        {
            WaitingStep = (cell, RoutePlanner.Neighbor(cell, _segment[_segmentNext]));
            return ActorIntent.Neutral;
        }
        return ActorIntent.Toward(_segment[_segmentNext]);
    }

    // The request's refusals a longer corridor may get past (a route outside its reach, window or budget).
    private static readonly HashSet<string> CorridorReasons = new(StringComparer.Ordinal)
        { "ROUTE_TARGET_OUT_OF_RANGE", "ROUTE_SEARCH_OUT_OF_RANGE", "ROUTE_WINDOW_EXHAUSTED", "ROUTE_BUDGET_EXHAUSTED" };

    private RoutePlan Straight(CellCoord from, CellCoord goal) => _source.Light is not null && NoStraightWhenHidden?.Invoke() == true
        ? new(from, goal, RouteOutcome.NoRoute, null, "ROUTE_NOT_FOUND", [], 0, 0, 0, 0, 0, 0) : RoutePlanner.StraightRetry(_source, from, goal, _limits);

    // LR2: every plan asks min(4 × distance + 5, 200) from where the walker stands (and at most the host's own limit); a leg of
    // Steamwoven's corridor, which exists to pass the budget, asks the host's whole budget.
    private RoutePlan Plan(CellCoord cell, CellCoord local, bool corridor = false) =>
        RoutePlanner.Plan(_source, cell, local, corridor ? _limits : _limits.WithBudget(Math.Min(RouteLimits.WalkBudget(cell, local), _limits.Budget)), _avoid);

    /// <summary>The cell the local planner heads for: the goal, or along a corridor its next waypoint not yet reached; null
    /// at the end of a corridor that only nears the goal.</summary>
    private CellCoord? LocalGoal(CellCoord cell, CellCoord goal)
    {
        if (Corridor is not { } corridor) return goal;
        while (_waypointNext < corridor.Waypoints.Count && corridor.Waypoints[_waypointNext] == cell) _waypointNext++;
        if (_waypointNext < corridor.Waypoints.Count) return corridor.Waypoints[_waypointNext];
        return corridor.Outcome == RouteCorridorOutcome.Found ? goal : null;
    }

    private bool SegmentOver(CellCoord cell) => _segmentCell != cell || _segmentNext == _segment.Length;

    // The original's run near asks only between two segments, and also whether a wall stands on the first step toward the leader (0x425130, ledger R5879-2 and R6276-4).
    [OriginalFunction(0x425130, OriginalFunctionScope.Partial)]
    private bool Reached(CellCoord cell) => (_lead ?? Target) is { } goal &&
        Math.Max(Math.Abs((long)goal.X - cell.X), Math.Abs((long)goal.Y - cell.Y)) <= Range &&
        (!Beside || SegmentOver(cell) && _source.RangeStepClear(cell, goal, passesDoors: true));

    private void Finish(RouteFollowStatus status, string reason) { WaitingStep = null; Status = status; StopReason = reason; ResetSegment(); }
    private void ResetSegment() { _segment = []; _segmentNext = 0; _segmentCell = null; }

    private static bool Admissible(MovementState state, SimulationTime time) =>
        state.IsClosed ? time.Value > state.Time.Value : time.Value >= state.Time.Value;

    // Ownership is the receipt key, not the intent value: another source that sets the same direction owns it.
    private bool Owned(MovementState state) => _issued is { } issued && state.LatestInputKey == issued;

    private InputBatch Issue(MovementState state, SimulationTime time, params ActorIntent[] intents)
    {
        var batch = Batch(state, time, intents);
        _issued = new InputKey(time, batch.Entries[^1].Sequence);
        return batch;
    }

    private static InputBatch Batch(MovementState state, SimulationTime time, params ActorIntent[] intents)
    {
        // Keys stay strictly after the latest receipt even when it shares this timestamp.
        var sequence = state.LatestInputKey is { } latest ? checked(latest.Sequence + 1) : 0;
        var inputs = new MovementInput[intents.Length];
        for (var i = 0; i < intents.Length; i++) inputs[i] = MovementInput.Set(checked(sequence + i), intents[i]);
        return new(time, inputs);
    }
}
