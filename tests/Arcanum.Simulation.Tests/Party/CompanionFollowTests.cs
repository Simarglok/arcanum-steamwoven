using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Tests.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Party;

[TestClass]
public sealed class CompanionFollowTests
{
    private static readonly StepDuration Step = StepDuration.Of(1);

    [TestMethod]
    public void DistancesStartRangeRunAndJumpFollowTheSourceNumbers()
    {
        CellCoord At(int x) => new(x, 0);
        var leader = At(0);
        Assert.AreEqual(FollowAction.Separate, FollowDistanceRules.Decide(leader, leader, false));
        foreach (var d in new[] { 1, 2, 3, 4 }) Assert.AreEqual(FollowAction.Hold, FollowDistanceRules.Decide(At(d), leader, false), $"no run within 4: {d}");
        Assert.AreEqual(FollowAction.Run, FollowDistanceRules.Decide(At(5), leader, false), "a run starts beyond 4");
        Assert.AreEqual(FollowAction.Hold, FollowDistanceRules.Decide(At(7), leader, true), "spread out: beyond 7");
        Assert.AreEqual(FollowAction.Run, FollowDistanceRules.Decide(At(8), leader, true));
        // The 30-cell move is strict and uses the Chebyshev distance.
        Assert.AreEqual(FollowAction.Run, FollowDistanceRules.Decide(new(30, -30), leader, false));
        Assert.AreEqual(FollowAction.Jump, FollowDistanceRules.Decide(new(-31, 5), leader, false));
        Assert.AreEqual(4294967295L, FollowDistanceRules.Distance(new(int.MinValue, 0), new(int.MaxValue, 0)), "no overflow");
    }

    [TestMethod]
    public void AFarLeaderIsApproachedThroughTheRouteAndTheFollowerStopsWithinTwo()
    {
        var source = GridSource.Open(24, 3);
        var host = new RouteHost(source, new(1, 1), Step);
        var follow = new CompanionFollower(source);
        var actions = Frames(host, follow, () => new(12, 1), 4 * 14);
        Assert.AreEqual(new CellCoord(10, 1), host.State.CommittedCell, "stops at distance 2, not on the leader");
        Assert.AreEqual(MovementPhase.Settled, host.State.Phase);
        Assert.AreEqual(RouteFollowStatus.Arrived, follow.Route.Status);
        Assert.AreEqual(FollowAction.Run, actions[0], "11 cells away: the source's run-near goal (walking speed here)");
        Assert.AreEqual(FollowAction.Hold, actions[^1]);
        CollectionAssert.AreEqual(Enumerable.Range(2, 9).Select(x => new CellCoord(x, 1)).ToArray(), host.Committed());
        Assert.IsFalse(host.Events.Any(e => e.Kind is MovementEventKind.StepRejected or MovementEventKind.StepCancelled));

        // Within the start distance nothing starts again.
        var steps = host.Committed().Length;
        Frames(host, follow, () => new(14, 1), 4 * 4);
        Assert.AreEqual(steps, host.Committed().Length, "the leader 4 cells away starts no goal");
        Frames(host, follow, () => new(15, 1), 4 * 6);
        Assert.AreEqual(new CellCoord(13, 1), host.State.CommittedCell, "5 cells away: it closes to 2 again");
    }

    [TestMethod]
    public void AMovingLeaderIsFollowedToItsNewCellWithoutCancellingAStep()
    {
        var source = GridSource.Open(30, 12);
        var host = new RouteHost(source, new(1, 1), Step);
        var follow = new CompanionFollower(source);
        var leader = new CellCoord(10, 1);
        var frame = 0;
        // The leader walks one cell down every unit while the follower approaches.
        Frames(host, follow, () => frame++ % 4 == 0 && leader.Y < 9 ? leader = leader with { Y = leader.Y + 1 } : leader, 4 * 20);
        Assert.AreEqual(new CellCoord(10, 9), leader);
        // It closes to range 2 of the moving leader, then holds once the leader's last steps leave it within 4.
        Assert.IsTrue(FollowDistanceRules.Distance(host.State.CommittedCell, leader) <= FollowDistanceRules.StartDistance, $"ends within 4 of the leader: {host.State.CommittedCell}");
        Assert.IsTrue(host.State.CommittedCell.Y >= 6, $"it followed the leader down, not to the leader's first cell: {host.State.CommittedCell}");
        Assert.AreEqual(MovementPhase.Settled, host.State.Phase);
        Assert.IsFalse(host.Events.Any(e => e.Kind is MovementEventKind.StepRejected or MovementEventKind.StepCancelled));
        Assert.IsTrue(follow.Route.PlannedSegments >= 1);
    }

    [TestMethod]
    public void AnUnreachableLeaderIsAskedOnceUntilACellChanges()
    {
        // The leader stands in a closed pocket at (6,2).
        var source = new GridSource("#########", "#....###.", "#....#.#.", "#....###.", "#########");
        var host = new RouteHost(source, new(1, 2), Step);
        var follow = new CompanionFollower(source);
        var leader = new CellCoord(6, 2);
        Frames(host, follow, () => leader, 1);
        Frames(host, follow, () => leader, 7, pass: false);
        Assert.AreEqual(RouteFollowStatus.Stopped, follow.Route.Status);
        Assert.AreEqual("ROUTE_NOT_FOUND", follow.Route.StopReason);
        Assert.AreEqual((new CellCoord(1, 2), leader), follow.Unreachable);
        var asked = source.Asked.Values.Sum();
        Frames(host, follow, () => leader, 40, pass: false);
        Assert.AreEqual(asked, source.Asked.Values.Sum(), "no new plan while neither cell changed");
        Frames(host, follow, () => leader, 1);
        Assert.IsTrue(source.Asked.Values.Sum() > asked, "an AI pass asks again");
        asked = source.Asked.Values.Sum();
        Assert.AreEqual(new CellCoord(1, 2), host.State.CommittedCell);
        // The leader steps out of the pocket: the follower plans again and closes in.
        leader = new(8, 2);
        Frames(host, follow, () => leader, 4 * 2);
        Assert.IsTrue(source.Asked.Values.Sum() > asked, "a new leader cell is planned again");
    }

    [TestMethod]
    public void BeyondThirtyCellsTheHostIsAskedToJumpThenTheSharedCellIsLeft()
    {
        var source = GridSource.Open(48, 5);
        var host = new RouteHost(source, new(1, 2), Step);
        var follow = new CompanionFollower(source);
        var update = follow.Update(host.State, new(40, 2), false, true, Fixtures.T(1, 4), new(NavigationRuleProfile.Steamwoven));
        Assert.AreEqual(new CompanionFollowUpdate(FollowAction.Jump, new CellCoord(40, 2)), update);
        Assert.AreNotEqual(RouteFollowStatus.Following, follow.Route.Status, "a jump starts no walk");

        // The host stands the follower on the leader's cell; the next decision steps off it.
        var jumped = new RouteHost(source, new(40, 2), Step);
        var actions = Frames(jumped, follow, () => new(40, 2), 4 * 2);
        Assert.AreEqual(FollowAction.Separate, actions[0]);
        Assert.AreEqual(new CellCoord(39, 1), jumped.State.CommittedCell, "the first Open neighbour in direction order");
        Assert.AreEqual(MovementPhase.Settled, jumped.State.Phase);
        Assert.AreEqual(FollowAction.Hold, actions[^1]);
    }

    [TestMethod]
    public void AWaitingCompanionDropsItsGoalButFinishesTheStartedStep()
    {
        var source = GridSource.Open(24, 3);
        var host = new RouteHost(source, new(1, 1), Step);
        var follow = new CompanionFollower(source);
        Frames(host, follow, () => new(14, 1), 7); // 1.75 units: the second step has just entered (3,1).
        Assert.AreEqual(MovementPhase.OutboundAfterEntry, host.State.Phase);
        Frames(host, follow, () => new(14, 1), 4 * 4, following: false);
        Assert.AreEqual((RouteFollowStatus.Stopped, CompanionFollower.NotFollowingReason), (follow.Route.Status, follow.Route.StopReason));
        Assert.AreEqual(new CellCoord(3, 1), host.State.CommittedCell, "the started step ends at its cell centre");
        Assert.AreEqual(MovementPhase.Settled, host.State.Phase);
        Assert.IsFalse(host.Events.Any(e => e.Kind == MovementEventKind.StepCancelled));
        Assert.IsNull(follow.Unreachable, "a deliberate stop is not an unreachable goal");
        // Following again: it approaches from where it stands.
        Frames(host, follow, () => new(14, 1), 4 * 12);
        Assert.AreEqual(new CellCoord(12, 1), host.State.CommittedCell);
    }

    [TestMethod]
    public void A_walk_ended_on_a_trap_tile_finishes_the_step_and_only_the_start_distance_begins_another_run()
    {
        // ARC-WORLD-1582 (TT17): the step function ends the walk on the trap's tile; a runner's whole run ends with it (ARC-AI-5879).
        var source = GridSource.Open(24, 3);
        var host = new RouteHost(source, new(1, 1), Step);
        var follow = new CompanionFollower(source);
        Assert.IsFalse(follow.EndWalkOnTrap(host.State.Time), "no goal running: nothing to end");
        Frames(host, follow, () => new(12, 1), 7); // the second step has just entered (3,1)
        Assert.AreEqual(MovementPhase.OutboundAfterEntry, host.State.Phase);
        Assert.IsTrue(follow.EndWalkOnTrap(host.State.Time));
        Assert.AreEqual((RouteFollowStatus.Stopped, CompanionFollower.TrapEndedReason), (follow.Route.Status, follow.Route.StopReason));
        Frames(host, follow, () => new(6, 1), 4 * 6);
        Assert.IsFalse(host.Events.Any(e => e.Kind == MovementEventKind.StepCancelled), "the started step ends at its cell centre");
        Assert.IsNull(follow.Unreachable, "a walk ended on a trap is not an unreachable goal");
        Assert.AreEqual(new CellCoord(3, 1), host.State.CommittedCell, "the leader 3 cells away starts nothing");
        Frames(host, follow, () => new(8, 1), 4 * 6);
        Assert.AreEqual(new CellCoord(6, 1), host.State.CommittedCell, "5 cells away it runs on from the trap's tile");
    }

    [TestMethod]
    public void A_walk_ended_on_a_trap_tile_ends_an_ordered_goal()
    {
        var source = GridSource.Open(24, 3);
        var host = new RouteHost(source, new(3, 1), Step);
        var follow = new CompanionFollower(source);
        Assert.IsTrue(follow.WalkTo(new(12, 1), host.State.Time));
        Frames(host, follow, () => new(2, 1), 7);
        Assert.IsTrue(follow.EndWalkOnTrap(host.State.Time));
        Frames(host, follow, () => new(2, 1), 4);
        Assert.IsFalse(follow.Ordered, "the ordered goal ended on the tile");
        Assert.AreEqual(new CellCoord(5, 1), host.State.CommittedCell, "the started step ends at its centre and the walk goes no further (the leader is within 4)");
    }

    [TestMethod]
    public void SpreadOutKeepsTheWiderDistances()
    {
        var source = GridSource.Open(24, 3);
        var host = new RouteHost(source, new(1, 1), Step);
        var follow = new CompanionFollower(source);
        Frames(host, follow, () => new(8, 1), 4 * 4, spreadOut: true);
        Assert.AreEqual(new CellCoord(1, 1), host.State.CommittedCell, "7 cells away: no goal when spread out");
        Frames(host, follow, () => new(9, 1), 4 * 6, spreadOut: true);
        Assert.AreEqual(new CellCoord(4, 1), host.State.CommittedCell, "8 cells away: closes to range 5");
    }

    [TestMethod]
    public void RouteRangeIsPartOfTheGoal()
    {
        var source = GridSource.Open(12, 3);
        var host = new RouteHost(source, new(1, 1), Step);
        var route = new RouteFollower(source);
        Assert.IsTrue(route.SetTarget(new(9, 1), host.State.Time, 3));
        Assert.IsFalse(route.SetTarget(new(9, 1), host.State.Time, 3), "the same goal and range is kept");
        Assert.IsTrue(route.SetTarget(new(9, 1), host.State.Time, 2), "another range is another goal");
        host.Frames(route, 4 * 8);
        Assert.AreEqual((RouteFollowStatus.Arrived, new CellCoord(7, 1)), (route.Status, host.State.CommittedCell));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => route.SetTarget(new(9, 1), host.State.Time, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => route.SetTarget(new(9, 1), host.State.Time, RouteLimits.AxisDistanceMaximum + 1));
    }

    [TestMethod]
    public void An_ordered_walk_is_not_replaced_by_following_and_following_resumes_after_it()
    {
        // ARC-WORLD-046 (OL9): walk here to (12,1) while the leader stands at (2,1); then the leader 10 cells away is followed again.
        var source = GridSource.Open(24, 3);
        var host = new RouteHost(source, new(3, 1), Step);
        var follow = new CompanionFollower(source);
        Assert.IsFalse(follow.WalkTo(new(40, 1), host.State.Time), "outside the step source");
        Assert.IsTrue(follow.WalkTo(new(12, 1), host.State.Time));
        Assert.IsTrue(follow.Ordered);
        var actions = Frames(host, follow, () => new(2, 1), 4 * 12);
        Assert.AreEqual(FollowAction.Run, actions[0], "the ordered goal runs although the leader is within 4");
        Assert.IsTrue(host.Committed().Contains(new CellCoord(12, 1)), "it reaches the tile");
        Assert.IsTrue(host.Committed().Last().X <= 12, "and then turns back to its leader");
        Assert.IsFalse(follow.Ordered);
        Frames(host, follow, () => new(2, 1), 4 * 12);
        Assert.AreEqual(new CellCoord(4, 1), host.State.CommittedCell, "then it follows the leader 10 cells away to range 2");
        // Stopping to follow ends an ordered goal.
        Assert.IsTrue(follow.WalkTo(new(20, 1), host.State.Time));
        Frames(host, follow, () => new(2, 1), 1, following: false);
        Assert.IsFalse(follow.Ordered);
    }

    // ---- the original's run near (goals 24, 56 and 5; ledger R5879) ----

    private static readonly NavigationRuleProfile Original = NavigationRuleProfile.Original;

    [TestMethod]
    [DataRow(false, 5, 1), DataRow(false, 6, 1), DataRow(false, 8, 1), DataRow(false, 9, 2), DataRow(false, 10, 1), DataRow(false, 12, 1), DataRow(false, 16, 2), DataRow(false, 20, 1)]
    [DataRow(true, 8, 1), DataRow(true, 9, 2), DataRow(true, 11, 4), DataRow(true, 12, 5), DataRow(true, 13, 1)]
    public void Original_runs_whole_segments_to_the_tile_before_a_leader_who_stands(bool spreadOut, int distance, int stopsAt)
    {
        var source = GridSource.Open(28, 3);
        var host = new RouteHost(source, new(1, 1), Step);
        var follow = new CompanionFollower(source);
        var actions = Frames(host, follow, () => new(1 + distance, 1), 4 * 26, spreadOut, rules: Original);
        Assert.AreEqual(stopsAt, FollowDistanceRules.Distance(host.State.CommittedCell, new(1 + distance, 1)));
        Assert.IsFalse(actions.Contains(FollowAction.Walk), "a follower that starts beyond the start distance runs to the end");
        // Steamwoven stops at the range itself, so a spread out companion stays away.
        var other = new RouteHost(source, new(1, 1), Step);
        Frames(other, new CompanionFollower(source), () => new(1 + distance, 1), 4 * 26, spreadOut);
        Assert.AreEqual(FollowDistanceRules.RangeOf(spreadOut), FollowDistanceRules.Distance(other.State.CommittedCell, new(1 + distance, 1)));
    }

    [TestMethod]
    [DataRow(true), DataRow(false)]
    public void A_runner_ends_its_segment_before_it_turns_to_a_leader_who_moved(bool original)
    {
        var source = GridSource.Open(24, 24);
        var host = new RouteHost(source, new(1, 1), Step);
        var follow = new CompanionFollower(source);
        var leader = new CellCoord(16, 1);
        Frames(host, follow, () => leader, 4 * 2, rules: original ? Original : null);
        leader = new(16, 16);
        Frames(host, follow, () => leader, 4 * 24, rules: original ? Original : null);
        var straight = original ? 7 : 8;
        CollectionAssert.AreEqual(Enumerable.Range(2, straight).Select(x => new CellCoord(x, 1)).ToArray(), host.Committed().Take(straight).ToArray(), "the segment planned to the leader's old tile is walked to its end");
        Assert.AreNotEqual(1, host.Committed()[straight].Y, "the next segment heads for the leader's new tile");
        Assert.IsTrue(FollowDistanceRules.Distance(host.State.CommittedCell, leader) <= 2, host.State.CommittedCell.ToString());
        Assert.IsFalse(host.Events.Any(e => e.Kind == MovementEventKind.StepCancelled));
    }

    [TestMethod]
    public void Original_starts_steps_apart_and_jumps_only_at_an_AI_pass_and_a_run_under_way_needs_none()
    {
        var source = GridSource.Open(48, 3);
        var host = new RouteHost(source, new(1, 1), Step);
        var follow = new CompanionFollower(source);
        CollectionAssert.AreEqual(new[] { FollowAction.Hold }, Frames(host, follow, () => new(14, 1), 8, rules: Original, pass: false).Distinct().ToArray());
        Frames(host, follow, () => new(1, 1), 8, rules: Original, pass: false);
        Assert.IsNull(follow.Update(host.State, new(40, 1), false, true, new(host.State.Time.Value + ExactScalar.Create(1, 4)), new(Original, Pass: false)).JumpTo);
        Assert.AreEqual(0, host.Committed().Length);
        Frames(host, follow, () => new(14, 1), 1, rules: Original);
        Frames(host, follow, () => new(14, 1), 4 * 14, rules: Original, pass: false);
        Assert.AreEqual(new CellCoord(13, 1), host.State.CommittedCell, "two segments of one run (7 and 5 steps) without another pass");
        // Steamwoven does not wait.
        var other = new RouteHost(source, new(1, 1), Step);
        Assert.AreEqual(FollowAction.Run, Frames(other, new CompanionFollower(source), () => new(14, 1), 1, pass: false)[0]);
    }

    [TestMethod]
    public void Original_ends_the_whole_run_before_a_critter_on_the_last_step_and_the_next_pass_starts_another()
    {
        var source = GridSource.Open(24, 3);
        var critter = true;
        var held = new CrittersAt(source, () => critter ? new(8, 1) : null);
        var host = new RouteHost(source, new(1, 1), Step);
        var follow = new CompanionFollower(held, segmentEndCritterCheck: () => true);
        Frames(host, follow, () => new(16, 1), 1, rules: Original);
        Frames(host, follow, () => new(16, 1), 4 * 12, rules: Original, pass: false);
        Assert.AreEqual((RouteFollowStatus.Stopped, CompanionFollower.SegmentEndCritterReason, new CellCoord(7, 1)), (follow.Route.Status, follow.Route.StopReason, host.State.CommittedCell));
        Assert.IsNull(follow.Unreachable);
        Frames(host, follow, () => new(16, 1), 1, rules: Original);
        Frames(host, follow, () => new(16, 1), 4 * 12, rules: Original, pass: false);
        Assert.AreEqual(new CellCoord(14, 1), host.State.CommittedCell, "the new plan passes the critter on its first step");
        critter = false;
    }

    [TestMethod]
    public void Steamwoven_walks_after_a_leader_who_walks_and_runs_once_it_falls_behind()
    {
        var source = GridSource.Open(48, 3);
        var host = new RouteHost(source, new(1, 1), Step);
        var follow = new CompanionFollower(source);
        bool? outpaces = false;
        var leader = 6;
        FollowAction Next(int moved) { leader += moved; return Frames(host, follow, () => new(leader, 1), 4, outpaces: () => outpaces)[^1]; }
        for (var i = 0; i < 10; i++) Assert.AreEqual(FollowAction.Walk, Next(1), $"step {i}: the walk keeps up");
        Assert.AreEqual(FollowAction.Run, Next(4), "more than 3 beyond the start distance behind");
        for (var i = 0; i < 4; i++) Assert.AreEqual(FollowAction.Run, Next(0), "the run keeps its gait near the leader");
        var after = new CompanionFollower(source);
        outpaces = true;
        Assert.AreEqual(FollowAction.Run, Frames(new(source, new(1, 1), Step), after, () => new(6, 1), 1, outpaces: () => outpaces)[0], "a leader who runs");
        outpaces = null;
        Assert.AreEqual(FollowAction.Run, Frames(new(source, new(1, 1), Step), new(source), () => new(6, 1), 1, outpaces: () => outpaces)[0], "a leader who stands");
        outpaces = false;
        Assert.AreEqual(FollowAction.Run, Frames(new(source, new(1, 1), Step), new(source), () => new(6, 1), 1, outpaces: () => outpaces, rules: Original)[0], "the original's follower never walks");
    }

    [TestMethod]
    [DataRow(FollowHold.Held, false, 3), DataRow(FollowHold.Held, true, 3), DataRow(FollowHold.Entangled, false, 3), DataRow(FollowHold.Entangled, true, 8)]
    public void A_held_follower_ends_its_run_and_starts_again_after_the_hold(FollowHold hold, bool original, int standsAt)
    {
        var source = GridSource.Open(28, 3);
        var host = new RouteHost(source, new(1, 1), Step);
        var follow = new CompanionFollower(source);
        var rules = original ? Original : null;
        Frames(host, follow, () => new(24, 1), 7, rules: rules); // the second step has just entered (3,1)
        var actions = Frames(host, follow, () => new(24, 1), 4 * 12, rules: rules, hold: hold);
        Assert.AreEqual(new CellCoord(standsAt, 1), host.State.CommittedCell, "an entangled runner of the original ends its segment, any other its step");
        Assert.AreEqual(FollowAction.Hold, actions[^1]);
        Assert.AreEqual(hold == FollowHold.Held, follow.Update(host.State, new(27 + 24, 1), false, true, new(host.State.Time.Value + ExactScalar.Create(1, 4)), new(rules ?? NavigationRuleProfile.Steamwoven, Hold: () => hold)).JumpTo is null, "one that cannot act is not stood beside its leader either");
        Frames(host, follow, () => new(24, 1), 4 * 26, rules: rules);
        Assert.IsTrue(FollowDistanceRules.Distance(host.State.CommittedCell, new(24, 1)) <= 2, "the leader is followed again when the hold ends");
    }

    // The grid with a living critter on one cell, which a walk passes but the segment's end check stops before.
    private sealed class CrittersAt(IRouteStepSource source, Func<CellCoord?> critter) : IRouteStepSource
    {
        public bool Contains(CellCoord cell) => source.Contains(cell);
        public RouteStepVerdict Assess(CellCoord from, NeighborDirection direction) => source.Assess(from, direction);
        public bool StepEntersCritter(CellCoord from, NeighborDirection direction) => critter() == RoutePlanner.Neighbor(from, direction);
    }

    // One host frame per quarter unit: the leader's cell, an update at the frame boundary, then the drive to it.
    private static List<FollowAction> Frames(RouteHost host, CompanionFollower follow, Func<CellCoord> leader, int frames,
        bool spreadOut = false, bool following = true, NavigationRuleProfile? rules = null, bool pass = true, Func<bool?>? outpaces = null, FollowHold hold = FollowHold.None)
    {
        var actions = new List<FollowAction>();
        for (var i = 0; i < frames; i++)
        {
            var target = new SimulationTime(host.State.Time.Value + ExactScalar.Create(1, 4));
            actions.Add(follow.Update(host.State, leader(), spreadOut, following, target, new(rules ?? NavigationRuleProfile.Steamwoven, pass, outpaces, () => hold)).Action);
            var drive = follow.Drive(host.State, target, host.Advance);
            Assert.IsTrue(drive.Completed, drive.FailureCode);
        }
        return actions;
    }
}
