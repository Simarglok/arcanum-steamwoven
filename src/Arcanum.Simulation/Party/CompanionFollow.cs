using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.Simulation.Party;

/// <summary>What a follower does at one decision. <see cref="Walk"/> and <see cref="Run"/> both approach the leader;
/// <see cref="Run"/> is the source's run-near goal; the host chooses the step duration for it (the AREA viewer's run gait,
/// ARC-WORLD-020).</summary>
public enum FollowAction { Hold, Walk, Run, Jump, Separate }

/// <summary>Whether a spell holds the follower: <see cref="Entangled"/> plans no way (0x427990; under Steamwoven it is held), <see cref="Held"/> cannot act (paralysed, stoned, stunned, unconscious): it starts no run and takes no step.</summary>
public enum FollowHold { None, Entangled, Held }

/// <summary>What <see cref="CompanionFollower.Update"/> asks of the host at one frame.</summary>
/// <param name="Rules">The session's navigation switches.</param>
/// <param name="Pass">Whether the follower's AI pass is due at this frame (<see cref="NavigationRuleProfile.FollowWaitsForAiPass"/>).</param>
/// <param name="LeaderOutpaces">Whether the leader's step under way is one the follower's own walk does not keep up with; null while the leader stands. Asked only where a follower may walk.</param>
/// <param name="Hold">What holds the follower now. Asked where a run starts and before each of its steps.</param>
public readonly record struct FollowFacts(NavigationRuleProfile Rules, bool Pass = true, Func<bool?>? LeaderOutpaces = null, Func<FollowHold>? Hold = null);

/// <summary>
/// Follow distances of one companion (ARC-RES-024 C7–C10, docs/world/companion-follow-runtime.md; read in the executable by ARC-AI-5879, ledger R5879). Distances are Chebyshev cell distances.
/// A follower starts a run when the leader is more than <see cref="StartDistance"/> cells away (<see cref="SpreadOutStartDistance"/> when spread out), which ends by its <see cref="Range"/> (<see cref="SpreadOutRange"/>),
/// is moved onto the leader's cell beyond <see cref="JumpDistance"/> and steps off a cell it shares with the leader.
/// </summary>
public static class FollowDistanceRules
{
    public const int StartDistance = 4, SpreadOutStartDistance = 7, Range = 2, SpreadOutRange = 5, JumpDistance = 30;
    /// <summary>Steamwoven (<see cref="NavigationRuleProfile.FollowerAlwaysRuns"/>): how many cells beyond the start distance a walking follower may fall behind before it runs.</summary>
    public const int WalkSlack = 3;

    public static long Distance(CellCoord a, CellCoord b) => Math.Max(Math.Abs((long)a.X - b.X), Math.Abs((long)a.Y - b.Y));
    public static int StartOf(bool spreadOut) => spreadOut ? SpreadOutStartDistance : StartDistance;
    [OriginalFunction(0x42BF40, OriginalFunctionScope.Partial)]
    public static int RangeOf(bool spreadOut) => spreadOut ? SpreadOutRange : Range;

    /// <summary>The decision for a follower without a run at <paramref name="follower"/>.</summary>
    public static FollowAction Decide(CellCoord follower, CellCoord leader, bool spreadOut)
    {
        var distance = Distance(follower, leader);
        if (distance > JumpDistance) return FollowAction.Jump;
        if (distance == 0) return FollowAction.Separate;
        return distance <= StartOf(spreadOut) ? FollowAction.Hold : FollowAction.Run;
    }

    /// <summary>
    /// The gait of a run, asked at its start (<paramref name="gait"/> is Hold) and at each frame of it. The original's follower runs (0x425340: it walks only within range + 2, where no run starts). Steamwoven's walks
    /// after a leader its walk keeps up with while it is not too far behind; once it runs, it runs to the end.
    /// </summary>
    [OriginalFunction(0x425340, OriginalFunctionScope.Partial)]
    public static FollowAction GaitOf(FollowAction gait, long distance, bool spreadOut, FollowFacts facts) =>
        facts.Rules.FollowerAlwaysRuns || gait == FollowAction.Run || distance > StartOf(spreadOut) + WalkSlack || (facts.LeaderOutpaces?.Invoke() ?? gait == FollowAction.Hold) ? FollowAction.Run : FollowAction.Walk;
}

/// <summary>One decision: the action, and for <see cref="FollowAction.Jump"/> the cell the host moves the follower to.</summary>
public readonly record struct CompanionFollowUpdate(FollowAction Action, CellCoord? JumpTo);

/// <summary>
/// Follow movement of one companion (ARC-WORLD-016): the original's run near a leader (goals 24, 56 and 5, goal table GT231; ledger R5879) over the project's route planner, exact movement and step evidence, a started step never
/// cancelled. The host calls <see cref="Update"/> once per frame with the leader's committed cell, then <see cref="Drive"/> to the same frame boundary.
/// A run starts beyond the start distance and keeps its gait. It walks each planned segment (at most 8 steps) without a look at the leader and plans the next one to the tile the leader stands on then; near the leader it ends.
/// A step that is refused, a trap on the way and a living critter on a segment's last step (Original, <c>segmentEndCritterCheck</c>, ledger LR5) end the whole run, and only the start distance begins another one.
/// What Original does otherwise than Steamwoven: <see cref="NavigationRuleProfile.FollowWaitsForAiPass"/>, <see cref="NavigationRuleProfile.FollowRunEndsBesideLeader"/>, <see cref="NavigationRuleProfile.FollowerAlwaysRuns"/>.
/// A leader the planner cannot reach is not asked again until the follower or the leader stands on another cell or an AI pass is due. The jump itself is the host's: it stands the follower settled on <see cref="CompanionFollowUpdate.JumpTo"/>.
/// The gait's speed is the host's step duration. No combat, turn-based cost or loyalty check.
/// </summary>
public sealed class CompanionFollower
{
    public const string NotFollowingReason = "FOLLOW_NOT_FOLLOWING";
    /// <summary>The start of a turn-based round ended the follower's walk (0x424310, ledger TH6).</summary>
    public const string RoundReason = "FOLLOW_ENDED_BY_ROUND";
    /// <summary>A follower that cannot act ends its run at the next step (<see cref="FollowHold.Held"/>).</summary>
    public const string HeldReason = "FOLLOW_HELD";
    /// <summary>An entangled follower plans no way (Original: it walks the segment it has to the end; <see cref="FollowHold.Entangled"/>).</summary>
    public const string EntangledReason = "FOLLOW_ENTANGLED";
    /// <summary>The route's stop before a segment's last step onto a living critter (<see cref="RouteFollower"/>, ledger LR5).</summary>
    public const string SegmentEndCritterReason = "ROUTE_SEGMENT_END_CRITTER";
    /// <summary>ARC-WORLD-1582 (ledger TT17): the stop of a walk that ended on a trap object's tile (<see cref="EndWalkOnTrap"/>).</summary>
    public const string TrapEndedReason = "ROUTE_ENDED_BY_TRAP";
    private static readonly NeighborDirection[] Directions = Enum.GetValues<NeighborDirection>();
    private readonly IRouteStepSource _source;
    private (CellCoord Follower, CellCoord Leader)? _unreachable;
    private object? _unreachableObstacles;
    // ARC-WORLD-5470: the traps known then: one disarmed, fired or spotted since may open a way within the walk's budget.
    private IReadOnlySet<CellCoord>? _unreachableTraps, _unreachableFires;
    private bool _unreachableDark;
    private bool _trapSpotted;
    // The gait of the run under way (Walk or Run), Hold without one.
    private FollowAction _gait = FollowAction.Hold;

    /// <summary>ARC-MAGIC-5460: the set of created blocking scenery on the map now (one instance while none came or went): a leader found unreachable is tried again when it changed (a wall that is gone). Null: no such set.</summary>
    public Func<object?>? Obstacles { get; set; }
    private bool _stopSeen = true;
    private bool _ordered;

    public CompanionFollower(IRouteStepSource source, RouteLimits? limits = null, Func<bool>? segmentEndCritterCheck = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        Route = new RouteFollower(source, limits, segmentEndCritterEndsWalk: segmentEndCritterCheck) { EndsWalk = (_, plans) => HoldEnds(plans) };
    }

    // The facts of the last update: the route asks the hold of them at each step it is about to begin.
    private FollowFacts _facts;
    private string? HoldEnds(bool plans) => _facts.Hold?.Invoke() switch
    {
        FollowHold.Held => HeldReason,
        FollowHold.Entangled when plans || !_facts.Rules.EntangledPcKeepsMoving => EntangledReason,
        _ => null,
    };

    public RouteFollower Route { get; }
    public FollowAction LastAction { get; private set; } = FollowAction.Hold;
    /// <summary>The leader cell of the last update while following, else null.</summary>
    public CellCoord? Leader { get; private set; }
    /// <summary>The follower and leader cells at which the last goal ended without arriving (no route, step denied).</summary>
    public (CellCoord Follower, CellCoord Leader)? Unreachable => _unreachable;

    /// <summary>Whether an ordered goal (<see cref="WalkTo"/>) is running.</summary>
    public bool Ordered => _ordered;

    /// <summary>
    /// ARC-WORLD-046: an ordered goal to <paramref name="tile"/> (the walk-here order's run-to-tile goal, or the host's spread-out step):
    /// while it runs, the follow decisions do not replace it; once it arrives or stops, the follower follows again from where it
    /// stands (beyond the start distance it approaches, OL9). False when the target is not in the step source.
    /// </summary>
    public bool WalkTo(CellCoord tile, SimulationTime at)
    {
        if (!at.IsValid) throw new ArgumentException("FOLLOW_TIME_INVALID", nameof(at));
        if (!_source.Contains(tile)) return false;
        _ordered = true; _unreachable = null;
        Retarget(tile, at, 0);
        return true;
    }

    /// <summary>
    /// ARC-AI-3908 (ledger LR12): an ordered goal of exactly one step the AI host's walk gave, from <paramref name="from"/> (the cell the follower stands on or is stepping to)
    /// to the neighbouring <paramref name="to"/>, admitted past living critters (<see cref="RouteFollower.GiveStep"/>). False, and nothing changes, for a cell outside the
    /// step source or cells that are not neighbours.
    /// </summary>
    public bool GiveStep(CellCoord from, CellCoord to, SimulationTime at)
    {
        if (!at.IsValid) throw new ArgumentException("FOLLOW_TIME_INVALID", nameof(at));
        if (!_source.Contains(to) || !Route.GiveStep(from, to, at, passesCritters: true)) return false;
        _ordered = true; _unreachable = null; _stopSeen = false;
        return true;
    }

    /// <summary>
    /// Decides at <paramref name="observedAt"/> (the frame boundary the host drives to next). <paramref name="following"/>
    /// is the session standing: a waiting or free NPC drops its goal (a started step still ends at its cell centre).
    /// </summary>
    public CompanionFollowUpdate Update(MovementState state, CellCoord leader, bool spreadOut, bool following, SimulationTime observedAt, FollowFacts facts)
    {
        ArgumentNullException.ThrowIfNull(state); ArgumentNullException.ThrowIfNull(facts.Rules);
        if (!observedAt.IsValid) throw new ArgumentException("FOLLOW_TIME_INVALID", nameof(observedAt));
        if (!following)
        {
            Route.Stop(observedAt, NotFollowingReason);
            Leader = null; _unreachable = null; _stopSeen = true; _ordered = false; _gait = FollowAction.Hold;
            return Done(FollowAction.Hold);
        }
        Leader = leader;
        _facts = facts;
        if (_ordered)
        {
            // An ordered goal is not replaced by the follow decisions; when it ends the follower decides again from where it stands.
            if (Route.Status == RouteFollowStatus.Following) return Done(FollowAction.Run);
            _ordered = false; _stopSeen = true;
            if (state.Phase != MovementPhase.Settled) return Done(FollowAction.Hold);
        }
        var settled = state.Phase == MovementPhase.Settled;
        var cell = state.CommittedCell;
        var acts = facts.Pass || !facts.Rules.FollowWaitsForAiPass;
        if (Route.Status == RouteFollowStatus.Following)
        {
            // A step off the shared cell ends by itself.
            if (_gait == FollowAction.Hold) return Done(FollowAction.Separate);
            var distance = FollowDistanceRules.Distance(cell, leader);
            if (distance > FollowDistanceRules.JumpDistance && settled && acts && HoldEnds(plans: true) != HeldReason) return Jump(observedAt, leader);
            Route.Lead(leader);
            return Done(_gait = FollowDistanceRules.GaitOf(_gait, distance, spreadOut, facts));
        }
        if (!settled) return Done(_gait); // the last step of a run that ended keeps its gait
        if (!_stopSeen && Route.Status == RouteFollowStatus.Stopped)
        {
            // Remembered for the cells it ended at. A walk that ended on a trap's tile (TT17), before a trap the follower spotted (the new plan goes round it, ARC-WORLD-5470) or before a critter found a way.
            if (!_trapSpotted && Route.StopReason is not (SegmentEndCritterReason or TrapEndedReason or HeldReason or EntangledReason)) (_unreachable, _unreachableObstacles, _unreachableTraps, _unreachableFires, _unreachableDark) = ((cell, Route.Target ?? leader), Obstacles?.Invoke(), _source.KnownTraps, _source.Fires, _source.Light is not null);
        }
        _stopSeen = true; _trapSpotted = false; _gait = FollowAction.Hold;
        if (!acts) return Done(FollowAction.Hold);
        switch (FollowDistanceRules.Decide(cell, leader, spreadOut))
        {
            case FollowAction.Jump:
                // 0x4AD4D0 moves only a follower that can act (ledger R5879-6).
                return HoldEnds(plans: true) == HeldReason ? Done(FollowAction.Hold) : Jump(observedAt, leader);
            case FollowAction.Separate:
                foreach (var direction in Directions)
                {
                    var next = RoutePlanner.Neighbor(cell, direction);
                    // A neighbour holding a living critter is open to a mover that passes critters but refused as a goal (DC2).
                    if (!_source.Contains(next) || _source.Assess(cell, direction) != RouteStepVerdict.Open || _source.GoalHoldsCritter(next)) continue;
                    Retarget(next, observedAt, 0);
                    return Done(FollowAction.Separate);
                }
                return Done(FollowAction.Hold);
            case FollowAction.Run:
                // At an AI pass it is asked again all the same, as the original does: what refused a step may have gone.
                if (!facts.Pass && _unreachable == (cell, leader) && ReferenceEquals(_unreachableObstacles, Obstacles?.Invoke()) && ReferenceEquals(_unreachableTraps, _source.KnownTraps) && ReferenceEquals(_unreachableFires, _source.Fires) && _unreachableDark == _source.Light is not null) return Done(FollowAction.Hold);
                if (HoldEnds(plans: true) is not null) return Done(FollowAction.Hold);
                _unreachable = null;
                Retarget(leader, observedAt, FollowDistanceRules.RangeOf(spreadOut), facts.Rules.FollowRunEndsBesideLeader);
                return Done(_gait = FollowDistanceRules.GaitOf(FollowAction.Hold, FollowDistanceRules.Distance(cell, leader), spreadOut, facts));
            default:
                return Done(FollowAction.Hold);
        }
    }

    /// <summary>Runs the follow goal to <paramref name="target"/> through the host's advance (see <see cref="RouteFollower.Drive"/>).</summary>
    public RouteDrive Drive(MovementState state, SimulationTime target, Func<SimulationTime, IReadOnlyList<InputBatch>, MovementResult> advance)
        => Route.Drive(state, target, advance);

    private void Retarget(CellCoord target, SimulationTime observedAt, int range, bool beside = false)
    {
        if (Route.SetTarget(target, observedAt, range, beside)) { _stopSeen = false; _trapSpotted = false; }
    }

    /// <summary>ARC-WORLD-5470 (ledger TT10): the walk check refused the step the follower was about to take because it spotted a trap on the next tile: the stop that follows does not make the leader unreachable: the
    /// next run plans round it.</summary>
    public void TrapSpotted() => _trapSpotted = true;

    /// <summary>
    /// ARC-DEV-105: the AI host moves the follower itself (the catch-up 0x4AD4D0 interrupts its goals at priority 4 before the move 0x43E770):
    /// the route stops and an ordered goal ends, as after the follow decision's own jump.
    /// </summary>
    public void Interrupt(SimulationTime at, string reason = "FOLLOW_JUMPED")
    {
        if (!at.IsValid) throw new ArgumentException("FOLLOW_TIME_INVALID", nameof(at));
        Route.Stop(at, reason);
        _unreachable = null; _stopSeen = true; _ordered = false;
    }

    /// <summary>
    /// ARC-WORLD-1582 (ledger TT17): the step function ended the walk on a trap object's tile (path index := length, flag 0x8): a running goal stops, a
    /// started step still ends at its cell centre, and the start distance begins the next run; an ordered goal ends. False when no goal was running.
    /// </summary>
    public bool EndWalkOnTrap(SimulationTime at)
    {
        if (!at.IsValid) throw new ArgumentException("FOLLOW_TIME_INVALID", nameof(at));
        if (Route.Status != RouteFollowStatus.Following) return false;
        Route.Stop(at, TrapEndedReason);
        _stopSeen = false;
        return true;
    }

    private CompanionFollowUpdate Jump(SimulationTime observedAt, CellCoord leader)
    {
        Route.Stop(observedAt, "FOLLOW_JUMPED");
        _unreachable = null; _stopSeen = true;
        LastAction = FollowAction.Jump;
        return new(FollowAction.Jump, leader);
    }

    private CompanionFollowUpdate Done(FollowAction action)
    {
        LastAction = action;
        return new(action, null);
    }
}
