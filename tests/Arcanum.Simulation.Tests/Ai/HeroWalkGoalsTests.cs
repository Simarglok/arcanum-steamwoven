using System.Collections.Immutable;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Ai;

/// <summary>ARC-DEV-149 (MIG13 S10b-2b, goal-table.md S10b-2b): the nodes of the hero's walk goals 3, 4, 5, 6 and 53 over a fake world. Time is the sum of the steps' delays.</summary>
[TestClass]
public sealed class HeroWalkGoalsTests
{
    private static readonly CellCoord Start = new(10, 10);

    // The door ports the test never steps (the goal is only pushed); the door goal's own nodes have their tests.
    private sealed class DoorStub : IAiDoorWorld
    {
        public bool DoorValid(string door) => true;
        public bool DoorOpen(string door) => false;
        public bool DoorBusy(string door) => false;
        public bool DoorRefusesOpen(string opener, string door) => false;
        public bool DoorHeld(string door) => false;
        public bool DoorStaysOpen(string door) => false;
        public bool DoorRound => false;
        public bool DoorwayOccupied(string door) => false;
        public bool StartDoorRun(string door, GoalType goal, string opener) => true;
        public bool DoorStep(string door, bool opening) => true;
        public int DoorStepMs(string door) => 100;
        public void PlayDoorSound(string door, DoorSound sound) { }
        public void SnapDoorClosed(string door) { }
    }

    private sealed class World : IAiHeroWalkWorld
    {
        public int GuardEnds;
        public void NoWalkApproachRefused() => GuardEnds++;
        public CellCoord At = Start;
        public int Encumbrance, Facing = 5, TurnMs = 30;
        public bool Down, InRound, Settled = true, RefuseStep, Blocked, Far, NoPath, StraightPlan, Following, Queue, Held, HeldOnly;
        public readonly List<string> Log = [];
        public (CellCoord From, CellCoord To)? Pending;
        public string? Door;
        public IAiDoorWorld? Doors => Door is null ? null : new DoorStub();
        public string? ClosedDoorOn(CellCoord from, CellCoord next) => Door;
        public string? ClosedDoorOnRoute(CellCoord destination) => Following ? Door : null;
        public bool HeldWalkerOpensDoor { get; set; }
        public CellCoord? WindowTo;
        public bool WindowJumpEndsOrder { get; set; } = true;
        public bool WindowOn(CellCoord from, CellCoord next) => WindowTo == next;
        public readonly List<(CellCoord Destination, bool Running, bool Straight)> Plans = [];

        public CellCoord? Tile() => At;
        public bool RefuseReplan;
        public readonly List<(CellCoord At, bool Running)> Replans = [];
        public bool ChargeReplanStep(CellCoord at, bool running) { Replans.Add((at, running)); if (running) RunSteps++; return !RefuseReplan; }
        // ARC-COMBAT-5395: the segments' starting counts, and the body's count (a test sets it as the steps are taken).
        public readonly List<int> RunSegments = [];
        public int RunSteps { get; set; }
        public void StartRunSegment(int count) { RunSegments.Add(count); RunSteps = count; }
        int IAiHeroWalkWorld.Encumbrance => Encumbrance;
        bool IAiHeroWalkWorld.Down => Down;
        bool IAiHeroWalkWorld.HeldOnly => HeldOnly;
        bool IAiHeroWalkWorld.StepsHeld => Held;
        bool IAiHeroWalkWorld.InRound => InRound;
        bool IAiHeroWalkWorld.HeroSettled => Settled;
        public int RouteStops;
        public void StopRoute(CellCoord destination) { RouteStops++; Following = false; }
        public CellCoord? Reach;
        public bool AttackWalkInReach(string target) => Reach == At;

        // ARC-WORLD-5698: the forced first step met a critter; the own walks' plans and the centrings (with their count at each own plan).
        public bool StepRefused;
        public int OwnPlans, Centres;
        public readonly List<int> CentresAtPlan = [];
        public void CentreOnTile() => Centres++;
        public AiHeroPlan PlanOwnWalk(CellCoord destination, bool running, bool straight) { OwnPlans++; CentresAtPlan.Add(Centres); return StepRefused ? new(AiHeroPlanOutcome.StepRefused) : PlanWalk(destination, running, straight); }

        public AiHeroPlan PlanWalk(CellCoord destination, bool running, bool straight)
        {
            Plans.Add((destination, running, straight));
            Log.Add("plan");
            Piece = null; // the new plan goes around it
            if (Far) return new(AiHeroPlanOutcome.Far);
            if (NoPath) return new(AiHeroPlanOutcome.NoPath);
            var cells = new List<CellCoord>();
            for (var at = At; at != destination;) cells.Add(at = new(at.X + Math.Sign(destination.X - at.X), at.Y + Math.Sign(destination.Y - at.Y)));
            return new(AiHeroPlanOutcome.Found, [.. cells], StraightPlan);
        }

        public AiStepBlock StepBlocked(CellCoord from, CellCoord next, bool lastOfSegment) => Piece == next ? AiStepBlock.Replan : Blocked && lastOfSegment ? AiStepBlock.Occupied : AiStepBlock.Clear;

        public readonly List<string> Gaits = [];
        public void WalkGait(bool running) => Gaits.Add(running ? "run" : "walk");

        public int BeginStep(CellCoord from, CellCoord next, bool running)
        {
            if (RefuseStep) return 0;
            Log.Add(running ? $"run {next.X},{next.Y}" : $"walk {next.X},{next.Y}");
            // Queue: the body holds the step until the step under way ends (ARC-DEV-163); the test lets the body begin it by hand (At and Pending).
            if (Queue) Pending = (At, next); else At = next;
            return running ? 250 : 500;
        }

        // ARC-MAGIC-5460: a created piece on a cell, and the steps given as a straight-line run's.
        public CellCoord? Piece;
        public readonly List<CellCoord> Tested = [];
        public int BeginTestedStep(CellCoord from, CellCoord next, bool running) { Tested.Add(next); return BeginStep(from, next, running); }
        // ARC-WORLD-3897: the cells given as steps the original's check tests no living critter on.
        public readonly List<CellCoord> Untested = [];
        public int BeginCritterUntestedStep(CellCoord from, CellCoord next, bool running) { Untested.Add(next); return BeginStep(from, next, running); }

        public bool StepPending(CellCoord from, CellCoord to) => Pending is { } p && p.From == from && p.To == to;
        public bool FollowRoute(CellCoord destination) { Log.Add("route"); Following = true; return true; }
        public bool RouteFollowing(CellCoord destination) => Following;
        public bool NeedsTurn(int rotation) => Settled && Facing != rotation;

        public int TurnStep(int rotation)
        {
            if (!Settled || Facing == rotation) return 0;
            Facing = (Facing + Math.Sign(rotation - Facing) + 8) % 8;
            Log.Add("turn");
            return TurnMs;
        }
    }

    private static GoalFrame HeroWalkFrame(CellCoord destination, bool run) => new(run ? GoalType.RunToTile : GoalType.MoveToTile, null, destination);

    private static GoalRun Run(CellCoord destination, bool run = false) =>
        new("pc", default, HeroWalkFrame(destination, run)) { Flags = run ? GoalRunFlags.Running : GoalRunFlags.None };

    private static List<(AiGoalStepResult Step, long At)> Drive(GoalRun run, World world, int limit = 200)
    {
        var steps = new List<(AiGoalStepResult, long)>(); long at = 0;
        for (var i = 0; i < limit; i++)
        {
            var step = AiExecutorRules.StepHeroWalk(run, world);
            steps.Add((step, at));
            if (step.Ended) return steps;
            at += step.DelayMs; run = step.Run!;
        }
        throw new InvalidOperationException("the walk did not end");
    }

    // ARC-MAGIC-5460 (Steamwoven): a piece on the planned step has the walk planned again from the hero's cell, once; a straight-line run gives its step as a tested one and is not planned again.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APieceOnThePlannedStepPlansTheWalkAgain(bool straight)
    {
        var w = new World { StraightPlan = straight };
        var run = Run(new(14, 10));
        while (w.At == Start) run = AiExecutorRules.StepHeroWalk(run, w).Run!;
        w.Piece = new(w.At.X + 1, w.At.Y);
        var plans = w.Plans.Count;
        Drive(run, w);
        Assert.AreEqual(straight ? plans : plans + 1, w.Plans.Count);
        Assert.AreEqual(straight, w.Tested.Count > 0);
        Assert.AreEqual(new CellCoord(14, 10), w.At);
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(false, false)] // an entangled hero in Steamwoven: he can act and takes no step
    [DataRow(true, true)]
    [DataRow(true, false)]
    public void AHeldHerosWalkEndsAtItsNextStep(bool run, bool cannotAct)
    {
        var w = new World();
        var going = Run(new(14, 10), run);
        while (w.At == Start) going = AiExecutorRules.StepHeroWalk(going, w).Run!;
        var stood = w.At;
        (w.Held, w.Down, w.HeldOnly) = (true, cannotAct, cannotAct);
        var steps = Drive(going, w);
        Assert.AreEqual((AiRunEnd.EndStep, AiExecutorReason.StepHeld, stood, 0), (steps[^1].Step.End, steps[^1].Step.Reason, w.At, w.GuardEnds));
        Assert.AreEqual(1, w.Plans.Count, "no other way is looked for");
    }

    [TestMethod]
    public void AHoldIsAskedWhenTheTileUnderWayEnds()
    {
        foreach (var lasts in new[] { true, false })
        {
            var w = new World();
            var going = Run(new(14, 10));
            while (w.At == Start) going = AiExecutorRules.StepHeroWalk(going, w).Run!;
            (w.Settled, w.Held, w.Down, w.HeldOnly) = (false, true, true, true);
            var under = AiExecutorRules.StepHeroWalk(going, w);
            Assert.AreEqual((false, AiExecutorRules.HeroRoutePollMs), (under.Ended, under.DelayMs), "his tile is under way");
            (w.Settled, w.Held, w.Down, w.HeldOnly) = (true, lasts, lasts, lasts);
            Drive(under.Run!, w);
            Assert.AreEqual(new CellCoord(lasts ? 11 : 14, 10), w.At, "a hold that is over by then refuses nothing");
        }
    }

    [TestMethod]
    public void AStepAHeldBodyDoesNotBeginEndsTheWalk()
    {
        var w = new World { Queue = true };
        var going = Run(new(14, 10));
        while (w.Pending is null) going = AiExecutorRules.StepHeroWalk(going, w).Run!;
        w.Held = true;
        Assert.AreEqual((AiExecutorReason.StepHeld, 1), (AiExecutorRules.StepHeroWalk(going, w).Reason, w.RouteStops), "the given step is taken back");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AHeldHeroJumpsNoWindow(bool jumping)
    {
        var w = new World { Facing = 5, WindowTo = new(11, 10), Queue = true };
        var going = Run(new(12, 10)) with { Flags = GoalRunFlags.NoWalk };
        while (jumping && w.Pending is null) going = AiExecutorRules.StepHeroWalk(going, w).Run!;
        w.Held = true;
        var last = Drive(going, w)[^1].Step;
        Assert.AreEqual((jumping ? AiExecutorReason.StepHeld : AiExecutorReason.NoWalkStep, jumping ? 1 : 0, new CellCoord(10, 10)), (last.Reason, w.RouteStops, w.At));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AHeldHerosFarWalkEndsWithItsRouteOnceHeStands(bool lasts)
    {
        var w = new World { Far = true };
        var going = AiExecutorRules.StepHeroWalk(Run(new(90, 10)), w).Run!;
        (w.Settled, w.Held, w.Down, w.HeldOnly) = (false, true, true, true);
        going = AiExecutorRules.StepHeroWalk(going, w).Run!;
        Assert.AreEqual(0, w.RouteStops, "his tile is under way");
        (w.Settled, w.Held, w.Down, w.HeldOnly) = (true, lasts, lasts, lasts);
        var next = AiExecutorRules.StepHeroWalk(going, w);
        Assert.AreEqual((lasts, lasts ? 1 : 0), (next.Ended, w.RouteStops));
        if (lasts) Assert.AreEqual(AiExecutorReason.StepHeld, next.Reason);
    }

    [TestMethod]
    [DataRow(GoalType.UseObject, null, false, true)]
    [DataRow(GoalType.UseContainer, null, false, true)]
    [DataRow(GoalType.PickupItem, null, false, true)]
    [DataRow(GoalType.Talk, null, false, true)]
    [DataRow(GoalType.UseItem, null, false, true)]
    [DataRow(GoalType.UseSkill, null, false, false)]
    [DataRow(GoalType.Attack, "npc:1", false, true)]
    [DataRow(GoalType.Attack, "npc:1", true, false)]
    [DataRow(GoalType.RunToTile, null, false, false)]
    public void TheWaysThatAreGoal61InTheOriginal(GoalType bottom, string? walksTo, bool ranged, bool expected)
    {
        var run = new GoalRun("pc", default, new GoalFrame(bottom, "npc:1"));
        var walk = new GoalFrame(GoalType.MoveToTile, walksTo, new CellCoord(14, 10));
        Assert.IsFalse(AiExecutorRules.HeroWalksByGoal61(run, ranged), "he does not walk");
        Assert.AreEqual(expected, AiExecutorRules.HeroWalksByGoal61(run.WithFrames([run.Bottom, walk, walk with { Goal = GoalType.AttemptMove }]), ranged));
        Assert.AreEqual(expected, AiExecutorRules.HeroWalksByGoal61(run.WithFrames([run.Bottom, walk with { Flags = GoalFrameFlags.RouteFollow }]), ranged), "a far way");
    }

    [TestMethod]
    public void TheGoalSetIsTheWalkTheRunTheStepThePauseAndTheTurn()
    {
        foreach (var goal in new[] { GoalType.MoveToTile, GoalType.RunToTile, GoalType.AttemptMove, GoalType.MoveToPause, GoalType.Rotate })
            Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(goal), goal.ToString());
        // ARC-DEV-181: the attack goals 18 and 19 are stepped over the same ports; the NPC-only attack goals stay out.
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.Attack));
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.AttemptAttack));
        // ARC-DEV-182: the throw goal 37 is stepped over the same ports.
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.ThrowItem));
        // ARC-DEV-183: the casting goals 26 and 27 too.
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.CastSpell));
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.AttemptSpell));
        // ARC-DEV-184: the skill goal 33 and the pick pocket attempt 86 too.
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.UseSkill));
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.AttemptPickpocket));
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.AttemptPickLocks)); // ARC-DEV-185
        Assert.IsFalse(AiExecutorRules.IsHeroWalkGoal(GoalType.Kill));
        // ARC-DEV-169: the talk goal 21 and its approach 8 are stepped over the same ports.
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.Talk));
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.MoveNear));
        Assert.IsFalse(AiExecutorRules.IsHeroWalkGoal(GoalType.RunNear));
    }

    [TestMethod]
    public void AWalkPlansTurnsPushesGoalFiveAndTakesOneStepATimeThenPlansAgainAndArrives()
    {
        var w = new World { Facing = LineOfFireRules.Rotation(Start, new(11, 10)) };
        var steps = Drive(Run(new(13, 10)), w);
        CollectionAssert.AreEqual(new[] { "plan", "walk 11,10", "walk 12,10", "walk 13,10" }, w.Log);
        Assert.AreEqual(1, w.Plans.Count, "one plan covers the segment; the arrival test ends the run before another is made");
        Assert.AreEqual(new CellCoord(13, 10), w.At);
        // Each step waits its time (one frame after the end frame: the table's delay is the step's time).
        CollectionAssert.AreEqual(new long[] { 500, 500, 500 }, steps.Where(s => !s.Step.Ended).Select(s => (long)s.Step.DelayMs).Skip(0).Take(3).ToArray());
        Assert.AreEqual(AiRunEnd.Finished, steps[^1].Step.End);
    }

    [TestMethod]
    public void AHeroFacingAnotherWayGetsTheTurnGoalPushedBeforeTheFirstStepAndTheTurnPopsIntoTheWalk()
    {
        var w = new World { Facing = (LineOfFireRules.Rotation(Start, new(11, 10)) + 2) % 8 };
        var steps = Drive(Run(new(12, 10)), w);
        Assert.AreEqual("plan", w.Log[0]);
        Assert.AreEqual("turn", w.Log[1]);
        Assert.AreEqual("turn", w.Log[2], "two 45-degree steps");
        Assert.AreEqual("walk 11,10", w.Log[3], "the walk goes on when the turn pops (no new plan: node 4 pushes goal 5)");
        Assert.AreEqual(1, w.Plans.Count);
        Assert.AreEqual(w.At, new CellCoord(12, 10));
        Assert.AreEqual(AiRunEnd.Finished, steps[^1].Step.End);
    }

    [TestMethod]
    public void AHeroThatIsNotStandingDoesNotTurn()
    {
        var w = new World { Facing = 0, Settled = false };
        Drive(Run(new(12, 10)), w);
        CollectionAssert.DoesNotContain(w.Log, "turn");
        Assert.AreEqual(new CellCoord(12, 10), w.At);
    }

    [TestMethod]
    public void GoalFourSetsTheRunFlagBelowEncumbranceFourAndItsStepsRun()
    {
        var w = new World { Facing = 5, Encumbrance = 3 };
        var first = AiExecutorRules.StepHeroWalk(new GoalRun("pc", default, HeroWalkFrame(new(12, 10), run: true)), w);
        Assert.IsTrue(first.Run!.Flags.HasFlag(GoalRunFlags.Running), "the extra first node of goal 4");
        Assert.IsTrue(w.Plans[0].Running);
        Assert.IsTrue(w.Log.Any(l => l.StartsWith("run ", StringComparison.Ordinal)));

        var heavy = new World { Facing = 5, Encumbrance = 4 };
        var step = AiExecutorRules.StepHeroWalk(new GoalRun("pc", default, HeroWalkFrame(new(12, 10), run: true)), heavy);
        Assert.IsFalse(step.Run!.Flags.HasFlag(GoalRunFlags.Running), "a hero at encumbrance 4 does not get the run flag");
        Assert.IsTrue(heavy.Log.All(l => !l.StartsWith("run ", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ARunningGoalThreeKeepsRunningFromTheNextFrame()
    {
        var w = new World { Facing = 5 };
        var run = Run(new(14, 10), run: true).WithFrames([HeroWalkFrame(new(14, 10), run: false)]);
        Drive(run, w);
        Assert.IsTrue(w.Log.Where(l => l.StartsWith("run ", StringComparison.Ordinal) || l.StartsWith("walk ", StringComparison.Ordinal)).All(l => l.StartsWith("run ", StringComparison.Ordinal)), "the flag is the run's, the goal stays 3");
    }

    [TestMethod]
    public void ALongPathPlansAgainAfterEachSegmentOfEightSteps()
    {
        var w = new World { Facing = 5 };
        Drive(Run(new(30, 10)), w);
        Assert.AreEqual(new CellCoord(30, 10), w.At);
        Assert.AreEqual(3, w.Plans.Count, "20 steps: 8 + 8 + 4");
        Assert.AreEqual(20, w.Log.Count(l => l.StartsWith("walk ", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void TheReplanFlagOfARetargetPopsGoalFiveAtTheNextStepAndPlansTheNewDestination()
    {
        var w = new World { Facing = 5 };
        var run = Run(new(30, 10));
        var step = AiExecutorRules.StepHeroWalk(run, w);
        Assert.AreEqual(1, w.Log.Count(l => l.StartsWith("walk ", StringComparison.Ordinal)));
        var retargeted = step.Run!.WithFrames([step.Run.Frames[0] with { Tile = new(10, 16) }, step.Run.Frames[1]]) with { PathFlags = step.Run.PathFlags | GoalPathFlags.Replan };
        var after = AiExecutorRules.StepHeroWalk(retargeted, w);
        Assert.AreEqual(2, w.Plans.Count, "goal 3 planned again");
        Assert.AreEqual(new CellCoord(10, 16), w.Plans[1].Destination);
        Assert.IsFalse(after.Run!.PathFlags.HasFlag(GoalPathFlags.Replan), "the plan cleared the flag");
    }

    // ARC-WORLD-4965 (0x425430 node 5, 0x430FC0, ledger RW1): the hero's step node charges one step's cost on the replan flag before it pops, as the NPC walk does.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheReplanFlagChargesOneStepAtTheHeroCellBeforeThePop(bool running)
    {
        var w = new World { Facing = 5 };
        var step = AiExecutorRules.StepHeroWalk(Run(new(30, 10), running), w);
        var retargeted = step.Run!.WithFrames([step.Run.Frames[0] with { Tile = new(10, 16) }, step.Run.Frames[1]]) with { PathFlags = step.Run.PathFlags | GoalPathFlags.Replan };
        AiExecutorRules.StepHeroWalk(retargeted, w);
        Assert.AreEqual(1, w.Replans.Count, "one charge");
        Assert.AreEqual(running, w.Replans[0].Running);
        Assert.AreEqual(w.At, w.Replans[0].At);
        Assert.AreEqual(2, w.Plans.Count, "paid: the plan goal plans again");
    }

    // ARC-COMBAT-5395 (AC1, 0x425430): a click's retarget counts a step and hands the count to the new path; an ordinary segment and a new run start from the count of their walk goal, 0.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARetargetHandsTheRunCountOnAndANewRunStartsAtZero(bool far)
    {
        var w = new World { Facing = 5, Far = far };
        var step = AiExecutorRules.StepHeroWalk(Run(new(30, 10), true), w);
        CollectionAssert.AreEqual(new[] { 0 }, w.RunSegments);
        w.RunSteps = 3;
        var retargeted = step.Run!.WithFrames(step.Run.Frames.SetItem(0, step.Run.Frames[0] with { Tile = new(10, 16) })) with { PathFlags = step.Run.PathFlags | GoalPathFlags.Replan };
        step = AiExecutorRules.StepHeroWalk(retargeted, w);
        for (var i = 0; i < 8 && w.RunSegments.Count < 2; i++) step = AiExecutorRules.StepHeroWalk(step.Run!, w); // the turn toward the new path first
        CollectionAssert.AreEqual(new[] { 0, 4 }, w.RunSegments);
        Assert.AreEqual(4, step.Run!.Bottom.RunSteps);
        var fresh = Run(new(5, 10), true);
        for (var i = 0; i < 8 && w.RunSegments.Count < 3; i++) fresh = AiExecutorRules.StepHeroWalk(fresh, w).Run!;
        CollectionAssert.AreEqual(new[] { 0, 4, 0 }, w.RunSegments, "a new run");
    }

    [TestMethod]
    public void ASegmentsEndStartsTheRunCountAgain()
    {
        var w = new World { Facing = 5 };
        var run = Run(new(30, 10), true);
        for (var i = 0; i < 40 && w.RunSegments.Count < 2; i++) { run = AiExecutorRules.StepHeroWalk(run, w).Run!; if (w.RunSegments.Count == 1) w.RunSteps = 3; }
        CollectionAssert.AreEqual(new[] { 0, 0 }, w.RunSegments);
    }

    [TestMethod]
    public void ALoadsReplanFlagPopsGoalFiveWithoutAChargeEvenWhenTheRoundWouldRefuseIt()
    {
        var w = new World { Facing = 5, RefuseReplan = true };
        var step = AiExecutorRules.StepHeroWalk(Run(new(30, 10)), w);
        var loaded = step.Run! with { PathFlags = step.Run.PathFlags | GoalPathFlags.Replan | GoalPathFlags.LoadReplan };
        var after = AiExecutorRules.StepHeroWalk(loaded, w);
        Assert.AreEqual(0, w.Replans.Count, "a load charges nothing");
        Assert.AreEqual(2, w.Plans.Count, "the plan goal plans again");
        Assert.AreNotEqual(AiExecutorReason.Unpaid, after.Reason);
        Assert.AreEqual(GoalPathFlags.None, after.Run!.PathFlags & (GoalPathFlags.Replan | GoalPathFlags.LoadReplan), "the plan cleared both");
    }

    [TestMethod]
    public void ARefusedReplanChargeEndsTheRunAsAnUnpaidStepDoes()
    {
        var w = new World { Facing = 5, RefuseReplan = true };
        var step = AiExecutorRules.StepHeroWalk(Run(new(30, 10)), w);
        var retargeted = step.Run!.WithFrames([step.Run.Frames[0] with { Tile = new(10, 16) }, step.Run.Frames[1]]) with { PathFlags = step.Run.PathFlags | GoalPathFlags.Replan };
        var after = AiExecutorRules.StepHeroWalk(retargeted, w);
        Assert.AreEqual(AiExecutorReason.Unpaid, after.Reason);
        Assert.AreEqual(1, w.Plans.Count, "no new plan");
        Assert.AreEqual(1, w.Centres, "ARC-WORLD-5698: the stopped run leaves no offset");
    }

    [TestMethod]
    public void NoWalkFlagStopsTheWalkAtItsNextStepAndBeginsNoStep()
    {
        var w = new World { Facing = 5 };
        var steps = Drive(Run(new(14, 10)) with { Flags = GoalRunFlags.NoWalk }, w);
        Assert.AreEqual(AiRunEnd.EndStep, steps[^1].Step.End);
        Assert.AreEqual(AiExecutorReason.NoWalkStep, steps[^1].Step.Reason);
        Assert.IsFalse(w.Log.Any(l => l.StartsWith("walk") || l.StartsWith("run")), "no step began");

        Assert.AreEqual(0, w.GuardEnds, "goal 5 ends the run alone: no turn ends (ledger R6263)");

        // The flag arrives while the walk is under way (a Shift click in a round): the walk ends at its next step; the step already begun completes.
        var live = new World { Facing = 5 };
        var step = AiExecutorRules.StepHeroWalk(Run(new(14, 10)), live);
        Assert.IsFalse(step.Ended);
        Assert.AreEqual(new CellCoord(11, 10), live.At);
        var flagged = step.Run! with { Flags = step.Run.Flags | GoalRunFlags.NoWalk };
        var next = Drive(flagged, live);
        Assert.AreEqual(AiExecutorReason.NoWalkStep, next[^1].Step.Reason);
        Assert.AreEqual(new CellCoord(11, 10), live.At, "no further step");
    }

    // The frames of a walk until the door goal is on it, the run ends or enough time went by.
    private static (bool Pushed, GoalRun? Run, int Delay) UntilDoor(World w, GoalRun run)
    {
        for (var i = 0; i < 12; i++)
        {
            var step = AiExecutorRules.StepHeroWalk(run, w);
            if (step.Ended) return (false, null, 0);
            run = step.Run!;
            if (run.Top.Goal == GoalType.OpenDoor) return (true, run, (int)step.DelayMs);
        }
        return (false, run, 0);
    }

    [TestMethod]
    public void AWalkPushesTheDoorGoalAtAClosedDoorOnItsNextStep()
    {
        var w = new World { Door = "door:1" };
        var (pushed, run, delay) = UntilDoor(w, Run(new(14, 10)));
        Assert.AreEqual((true, "door:1", AiExecutorRules.DoorPushDelayMs, Start), (pushed, run!.Top.Target, delay, w.At));
        w.Door = null;
        Drive(run.WithFrames([.. run.Frames.Where(f => f.Goal != GoalType.OpenDoor)]), w);
        Assert.AreEqual(new CellCoord(14, 10), w.At, "the walk goes on when the goal pops");
    }

    [TestMethod]
    public void TheDoorWaitsForABodyStillOnItsWayAndForWhoeverStandsOnTheStep()
    {
        Assert.IsFalse(UntilDoor(new World { Door = "door:1", Settled = false }, Run(new(14, 10))).Pushed, "the hero does not stand yet");
        Assert.IsFalse(UntilDoor(new World { Door = "door:1", Blocked = true }, Run(new(11, 10))).Pushed, "node 2 (0x4270B0) comes before the door");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AHeldHeroOpensTheDoorOnlyInOriginal(bool original)
    {
        var w = new World { Door = "door:1", Held = true, HeldOnly = true, HeldWalkerOpensDoor = original };
        var (pushed, run, _) = UntilDoor(w, Run(new(14, 10)));
        Assert.AreEqual((original, original, Start), (pushed, run is not null, w.At), "without the door goal his walk is over");
    }

    [TestMethod]
    public void AFarWalkPushesTheDoorGoalWhereItsRouteWaits()
    {
        var w = new World { Far = true };
        var run = AiExecutorRules.StepHeroWalk(Run(new(90, 10)), w).Run!;
        w.Door = "door:1";
        var (pushed, waiting, _) = UntilDoor(w, run);
        Assert.IsTrue(pushed);
        Assert.IsTrue(waiting!.Bottom.Flags.HasFlag(GoalFrameFlags.RouteFollow), "the walk still belongs to the route");
        Assert.AreEqual(0, w.RouteStops);
    }

    [TestMethod]
    public void AFarWalkIsOverWhenItsRoutesLastStepIs()
    {
        var w = new World { Far = true };
        var run = AiExecutorRules.StepHeroWalk(Run(new(90, 10)), w).Run!;
        (w.At, w.Settled) = (new(90, 10), false);
        var waiting = AiExecutorRules.StepHeroWalk(run, w);
        Assert.AreEqual((false, AiExecutorRules.HeroRoutePollMs), (waiting.Ended, waiting.DelayMs), "the last step toward the tile is under way");
        (w.Settled, w.Following) = (true, false);
        Assert.IsTrue(AiExecutorRules.StepHeroWalk(waiting.Run!, w).Ended);
    }

    [TestMethod]
    public void NoWalkRunOpensTheClosedDoorOnItsFirstStepBeforeItEnds()
    {
        // ARC-COMBAT-5060 (0x42E9B0 nodes 7 and 8 run before the 0x100 test of node 9): goal 11 is pushed for the door, no step begins.
        var w = new World { Facing = 5, Door = "door:1" };
        var run = Run(new(14, 10)) with { Flags = GoalRunFlags.NoWalk };
        var pushed = false;
        for (var i = 0; i < 30 && !pushed; i++)
        {
            var step = AiExecutorRules.StepHeroWalk(run, w);
            Assert.IsFalse(step.Ended, "the run does not end before the door goal");
            pushed = step.Run!.Frames.Any(f => f.Goal == GoalType.OpenDoor && f.Target == "door:1");
            run = step.Run!;
        }
        Assert.IsTrue(pushed, "goal 11 pushed");
        Assert.IsFalse(w.Log.Any(l => l.StartsWith("walk") || l.StartsWith("run")), "no step began");

        // The door opened (the goal popped): the next step start refuses and the run ends.
        w.Door = null;
        run = run.WithFrames([.. run.Frames.Where(f => f.Goal != GoalType.OpenDoor)]);
        var after = Drive(run, w);
        Assert.AreEqual(AiExecutorReason.NoWalkStep, after[^1].Step.Reason);
    }

    [TestMethod]
    public void NoWalkRunJumpsTheWindowOnItsFirstStepThenEndsAtTheLastStep()
    {
        // ARC-COMBAT-5212 (0x427640 node 6, 0x4288A0 node 11 run before the 0x100 test of node 9): goal 14 is pushed and begins the window step; the window was the path's last step, so the run ends on the far tile.
        var w = new World { Facing = 5, WindowTo = new(11, 10) };
        var run = Run(new(11, 10)) with { Flags = GoalRunFlags.NoWalk };
        var steps = Drive(run, w);
        Assert.IsTrue(steps.Any(x => x.Step.Run?.Top.Goal == GoalType.JumpWindow), "goal 14 ran");
        CollectionAssert.AreEqual(new[] { "walk 11,10" }, w.Log.Where(l => l.StartsWith("walk") || l.StartsWith("run")).ToArray());
        Assert.AreEqual(new CellCoord(11, 10), w.At);
        Assert.AreEqual(AiExecutorReason.NoWalkStep, steps[^1].Step.Reason);
        Assert.AreEqual(AiRunEnd.EndStep, steps[^1].Step.End);
    }

    [TestMethod]
    public void NoWalkRunThatJumpsAWindowWalksTheOneArmedTileThenEnds()
    {
        // ARC-COMBAT-5212 (0x42F140 node 9, F1): with path left, the jump arms the next step and it passes no 0x100 test; the run ends at the step start after it.
        var w = new World { Facing = 5, WindowTo = new(11, 10) };
        var steps = Drive(Run(new(14, 10)) with { Flags = GoalRunFlags.NoWalk }, w);
        CollectionAssert.AreEqual(new[] { "walk 11,10", "walk 12,10" }, w.Log.Where(l => l.StartsWith("walk") || l.StartsWith("run")).ToArray());
        Assert.AreEqual(new CellCoord(12, 10), w.At);
        Assert.AreEqual(AiExecutorReason.NoWalkStep, steps[^1].Step.Reason);
    }

    // Ledger R6718-7: the jump and the step after it have the gait of the run, which the body is told before each.
    [TestMethod]
    [DataRow(GoalRunFlags.None, "walk")]
    [DataRow(GoalRunFlags.Running, "run")]
    public void AJumpThroughAWindowHasTheGaitOfItsRun(GoalRunFlags flag, string gait)
    {
        var w = new World { Facing = 5, WindowTo = new(11, 10) };
        Drive(Run(new(14, 10)) with { Flags = GoalRunFlags.NoWalk | flag }, w);
        CollectionAssert.AreEqual(new[] { $"{gait} 11,10", $"{gait} 12,10" }, w.Log.Where(l => l.StartsWith("walk") || l.StartsWith("run")).ToArray());
        CollectionAssert.AreEqual(new[] { gait, gait }, w.Gaits);
    }

    // Ledger R6303-2: a melee attack's walk that a Shift click stopped tests its range at the armed tile's centre.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnAttacksWalkThatJumpsAWindowStrikesInReachAndIsRefusedOutOfIt(bool inReach)
    {
        var w = new World { WindowTo = new(11, 10), Reach = inReach ? new(12, 10) : null };
        var last = Drive(new GoalRun("pc", default, new GoalFrame(GoalType.MoveToTile, "npc:1", new(14, 10))) { Flags = GoalRunFlags.NoWalk }, w)[^1].Step;
        Assert.AreEqual(new CellCoord(12, 10), w.At);
        Assert.AreEqual((inReach ? AiRunEnd.Finished : AiRunEnd.EndStep, inReach ? 0 : 1), (last.End, w.GuardEnds), "in reach the walk pops to its attack goal");
    }

    [TestMethod]
    public void NoWalkJumpWaitsForTheQueuedStepAndAnUnbeginnableJumpEndsTheRun()
    {
        var queued = new World { Facing = 5, WindowTo = new(11, 10), Queue = true };
        var run = Run(new(11, 10)) with { Flags = GoalRunFlags.NoWalk };
        var step = AiExecutorRules.StepHeroWalk(run, queued);
        for (var i = 0; i < 5 && !step.Ended && queued.Pending is null; i++) step = AiExecutorRules.StepHeroWalk(step.Run!, queued);
        Assert.IsNotNull(queued.Pending, "the jump was queued");
        for (var i = 0; i < 3; i++) { step = AiExecutorRules.StepHeroWalk(step.Run!, queued); Assert.IsFalse(step.Ended, "the run waits while the body has not entered the tile"); }
        queued.At = new(11, 10); queued.Pending = null;
        Assert.AreEqual(AiExecutorReason.NoWalkStep, Drive(step.Run!, queued)[^1].Step.Reason);

        // A step the body queued and then dropped (no tile entered, nothing pending) ends the run, as the walk's own step node does.
        var dropped = new World { Facing = 5, WindowTo = new(11, 10), Queue = true };
        var drop = AiExecutorRules.StepHeroWalk(run, dropped);
        for (var i = 0; i < 5 && !drop.Ended && dropped.Pending is null; i++) drop = AiExecutorRules.StepHeroWalk(drop.Run!, dropped);
        dropped.Pending = null;
        Assert.AreEqual(AiExecutorReason.StepBlocked, Drive(drop.Run!, dropped)[^1].Step.Reason);

        var refused = new World { Facing = 5, WindowTo = new(11, 10), RefuseStep = true };
        Assert.AreEqual(AiExecutorReason.StepBlocked, Drive(run, refused)[^1].Step.Reason);
        Assert.AreEqual(new CellCoord(10, 10), refused.At);
    }

    [TestMethod]
    public void NoWalkJumpOpensTheWindowsClosedPortalFirstThenJumps()
    {
        // ARC-COMBAT-5212 (0x4288A0 node 11, 0x4284F0): a closed idle portal on the window is opened by goal 11 (delay 50) before the jump begins.
        var w = new World { Facing = 5, WindowTo = new(11, 10), Door = "door:2" };
        var run = Run(new(11, 10)) with { Flags = GoalRunFlags.NoWalk };
        var pushed = false;
        for (var i = 0; i < 30 && !pushed; i++)
        {
            var step = AiExecutorRules.StepHeroWalk(run, w);
            Assert.IsFalse(step.Ended);
            pushed = step.Run!.Frames.Any(f => f.Goal == GoalType.OpenDoor && f.Target == "door:2");
            run = step.Run!;
        }
        Assert.IsTrue(pushed, "goal 11 pushed over goal 14");
        Assert.AreEqual(GoalType.JumpWindow, run.Frames[^2].Goal);
        Assert.IsFalse(w.Log.Any(l => l.StartsWith("walk")), "no step began before the portal opened");
        w.Door = null;
        run = run.WithFrames([.. run.Frames.Where(f => f.Goal != GoalType.OpenDoor)]);
        var after = Drive(run, w);
        Assert.AreEqual(new CellCoord(11, 10), w.At);
        Assert.AreEqual(AiExecutorReason.NoWalkStep, after[^1].Step.Reason);
    }

    [TestMethod]
    public void AWalkWithoutTheNoWalkFlagIgnoresTheWindowPort()
    {
        var w = new World { Facing = 5, WindowTo = new(11, 10) };
        var steps = Drive(Run(new(12, 10)), w);
        Assert.IsFalse(steps.Any(x => x.Step.Run?.Frames.Any(f => f.Goal == GoalType.JumpWindow) == true));
        Assert.AreEqual(new CellCoord(12, 10), w.At);
    }

    // Ledger R6352-3 (0x42F140): a window that is the last step of the stored path (8 tiles at most) ends the whole run in Original; one before it does not, and Steamwoven walks on.
    [TestMethod]
    [DataRow(true, 18, 24, 18)]
    [DataRow(true, 17, 24, 24)]
    [DataRow(true, 19, 24, 24)]
    [DataRow(false, 18, 24, 24)]
    public void AWindowThatEndsTheStoredPathEndsTheWholeWalkUnderOriginalOnly(bool original, int window, int goal, int end)
    {
        var w = new World { WindowTo = new(window, 10), WindowJumpEndsOrder = original };
        var last = Drive(Run(new(goal, 10)), w)[^1].Step;
        Assert.AreEqual((new CellCoord(end, 10), end == goal ? AiRunEnd.Finished : AiRunEnd.EndStep), (w.At, last.End));
        if (end != goal) Assert.AreEqual(AiExecutorReason.WindowEndsRun, last.Reason);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AnAttacksWalkThatEndsWithAWindowLosesTheAttackUnderOriginalOnly(bool original)
    {
        var w = new World { WindowTo = new(11, 10), WindowJumpEndsOrder = original };
        var last = Drive(new GoalRun("pc", default, new GoalFrame(GoalType.MoveToTile, "npc:1", new(11, 10))), w)[^1].Step;
        Assert.AreEqual((new CellCoord(11, 10), original ? AiRunEnd.EndStep : AiRunEnd.Finished), (w.At, last.End), "a finished walk pops to its attack goal");
    }

    [TestMethod]
    public void NoWalkFlagOnAHeldHeroEndsTheRunAtOnceInsteadOfWaiting()
    {
        // ARC-COMBAT-2633 (0x42E9B0, one reader): run flag 0x100 is tested before the held test.
        var w = new World { Facing = 5, Held = true };
        var steps = Drive(Run(new(14, 10)) with { Flags = GoalRunFlags.NoWalk }, w);
        Assert.AreEqual(AiExecutorReason.NoWalkStep, steps[^1].Step.Reason);
        Assert.AreEqual(AiRunEnd.EndStep, steps[^1].Step.End);
    }

    [TestMethod]
    public void ARefusedStepEndsTheRunAndAHeroLeftBehindEndsItAtTheNextStep()
    {
        var w = new World { Facing = 5, RefuseStep = true };
        var steps = Drive(Run(new(14, 10)), w);
        Assert.AreEqual(AiRunEnd.EndStep, steps[^1].Step.End);
        Assert.AreEqual(1, w.Plans.Count);
        Assert.AreEqual(AiExecutorReason.StepBlocked, steps[^1].Step.Reason);

        var left = new World { Facing = 5 };
        var step = AiExecutorRules.StepHeroWalk(Run(new(14, 10)), left);
        left.At = Start; // the grid refused the step: the body stayed
        var next = AiExecutorRules.StepHeroWalk(step.Run!, left);
        Assert.AreEqual(AiRunEnd.EndStep, next.End, "no re-route of a refused step");
        Assert.AreEqual(1, left.Plans.Count);
    }

    [TestMethod]
    public void AStepTheBodyOnlyQueuedIsNoRefusalTheGoalLooksAgainInAFrameAndGoesOnWhenItBegins()
    {
        // ARC-DEV-163: the step is given in the last stretch of the step under way, so it begins after the table's next call; waiting the whole step is not enough (the table's wait is the step's time cut to a millisecond).
        var w = new World { Facing = 5, Queue = true };
        var first = AiExecutorRules.StepHeroWalk(Run(new(14, 10)), w);
        Assert.AreEqual(AiRunEnd.Running, first.End);
        Assert.IsTrue(w.Pending is { } queued && queued.From == Start && queued.To == new CellCoord(11, 10), "the step is queued on the body");
        var waiting = AiExecutorRules.StepHeroWalk(first.Run!, w);
        Assert.AreEqual(AiRunEnd.Running, waiting.End, "the step is queued, not refused");
        Assert.AreEqual(AiExecutorRules.HeroRoutePollMs, waiting.DelayMs, "looks again in a frame");
        Assert.AreEqual(1, w.Log.Count(l => l.StartsWith("walk ", StringComparison.Ordinal)), "nothing new is given while the step waits");
        Assert.AreEqual(1, w.Plans.Count);
        var again = AiExecutorRules.StepHeroWalk(waiting.Run!, w);
        Assert.AreEqual(AiRunEnd.Running, again.End);
        Assert.AreEqual(AiExecutorRules.HeroRoutePollMs, again.DelayMs);
        // The body begins the step: the goal gives the next one.
        w.At = new(11, 10); w.Pending = null;
        var gone = AiExecutorRules.StepHeroWalk(again.Run!, w);
        Assert.AreEqual(AiRunEnd.Running, gone.End);
        Assert.AreEqual(2, w.Log.Count(l => l.StartsWith("walk ", StringComparison.Ordinal)), "the next step is given once the body began the last");
    }

    [TestMethod]
    public void AQueuedStepDoesNotHoldBackARetargetOrAHeroThatWentDown()
    {
        // The replan flag of a retarget is read before the wait: goal 5 pops and goal 3 plans the new destination from where the hero is.
        var w = new World { Facing = 5, Queue = true };
        var first = AiExecutorRules.StepHeroWalk(Run(new(14, 10)), w);
        var waiting = AiExecutorRules.StepHeroWalk(first.Run!, w);
        Assert.AreEqual(AiExecutorRules.HeroRoutePollMs, waiting.DelayMs);
        var retargeted = waiting.Run!.WithFrames([waiting.Run.Frames[0] with { Tile = new(10, 16) }, waiting.Run.Frames[1]]) with { PathFlags = waiting.Run.PathFlags | GoalPathFlags.Replan };
        var after = AiExecutorRules.StepHeroWalk(retargeted, w);
        Assert.AreEqual(AiRunEnd.Running, after.End);
        Assert.AreEqual(2, w.Plans.Count, "goal 3 planned the new destination");
        Assert.AreEqual(new CellCoord(10, 16), w.Plans[1].Destination);

        // A hero that went down while its step waits takes no step: the run ends.
        var d = new World { Facing = 5, Queue = true };
        var begun = AiExecutorRules.StepHeroWalk(Run(new(14, 10)), d);
        d.Down = true;
        var ended = AiExecutorRules.StepHeroWalk(begun.Run!, d);
        Assert.AreEqual(AiRunEnd.EndStep, ended.End);
        Assert.AreEqual(AiExecutorReason.ObjectGone, ended.Reason);
    }

    [TestMethod]
    public void AQueuedStepThatTheBodyRefusedOrLostEndsTheRun()
    {
        var w = new World { Facing = 5, Queue = true };
        var first = AiExecutorRules.StepHeroWalk(Run(new(14, 10)), w);
        var waiting = AiExecutorRules.StepHeroWalk(first.Run!, w);
        Assert.AreEqual(AiRunEnd.Running, waiting.End);
        w.Pending = null; // the grid refused it (or the hero was moved off its cell): the body stayed
        var ended = AiExecutorRules.StepHeroWalk(waiting.Run!, w);
        Assert.AreEqual(AiRunEnd.EndStep, ended.End);
        Assert.AreEqual(AiExecutorReason.StepBlocked, ended.Reason);
        Assert.AreEqual(1, w.Plans.Count, "no re-route");
    }

    [TestMethod]
    public void TheOriginalSettingsCritterTestEndsTheWalkBeforeASegmentsLastStep()
    {
        var w = new World { Facing = 5, Blocked = true };
        var steps = Drive(Run(new(13, 10)), w);
        Assert.AreEqual(AiRunEnd.EndStep, steps[^1].Step.End);
        Assert.AreEqual(2, w.Log.Count(l => l.StartsWith("walk ", StringComparison.Ordinal)));
        Assert.AreEqual(new CellCoord(12, 10), w.At);
    }

    [TestMethod]
    public void OnlyTheStepsBeforeASegmentsLastOneAreGivenAsCritterUntestedAndAStraightRunGivesNone()
    {
        // ARC-WORLD-3897 (ledger LR12): a path of ten cells is a segment of eight and one of two.
        var w = new World { Facing = 5 };
        Drive(Run(new(20, 10)), w);
        CollectionAssert.AreEqual(new[] { 11, 12, 13, 14, 15, 16, 17, 19 }, w.Untested.Select(c => c.X).ToArray(), "not 18 and 20, the segments' last steps");
        var straight = new World { Facing = 5, StraightPlan = true };
        Drive(Run(new(13, 10)), straight);
        Assert.AreEqual(0, straight.Untested.Count, "the straight-line retry tests every step (LR4)");
        Assert.AreEqual(new CellCoord(13, 10), straight.At);
    }

    [TestMethod]
    public void NoPathPushesThePauseGoalForASecondInRealTimeAndEndsAtOnceInARound()
    {
        var w = new World { NoPath = true };
        var steps = Drive(Run(new(13, 10)), w);
        Assert.AreEqual(AiRunEnd.EndStep, steps[^1].Step.End);
        Assert.AreEqual(AiExecutorRules.NoPathPauseMs, steps[^1].At, "a second after the plan");
        Assert.AreEqual(0, w.Log.Count(l => l.StartsWith("walk ", StringComparison.Ordinal)));

        var round = new World { NoPath = true, InRound = true };
        var ended = Drive(Run(new(13, 10)), round);
        Assert.AreEqual(1, ended.Count, "in a round it ends in the planning step");
        Assert.AreEqual(AiRunEnd.EndStep, ended[0].Step.End);
    }

    // ARC-WORLD-5698 (ledger WO3, WO6): a refused forced step ends the run in the planning step, in a round and outside it, and pays nothing; so does a round's refused plan.
    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, true)]
    [DataRow(true, false)]
    public void ARefusedForcedStepEndsTheRunAtOnceCentresTheHeroAndPaysNothing(bool inRound, bool critter)
    {
        var w = new World { StepRefused = critter, NoPath = !critter, InRound = inRound };
        var steps = Drive(Run(new(13, 10)), w);
        Assert.AreEqual((1, AiRunEnd.EndStep, 0L), (steps.Count, steps[0].Step.End, steps[0].At));
        Assert.AreEqual((Start, 0, 1, 1), (w.At, w.Replans.Count, w.Centres, w.OwnPlans));
        Assert.IsFalse(w.Log.Any(l => l.StartsWith("walk ", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void TheEndOfAPathCentresTheHeroBeforeTheNextPlan()
    {
        var w = new World { Facing = 5 };
        Drive(Run(new(30, 10)), w);
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, w.CentresAtPlan, "20 tiles in segments of 8");
    }

    [TestMethod]
    public void AHeroThatIsDownOrAlreadyOnTheDestinationWalksNowhere()
    {
        var down = new World { Down = true };
        Assert.AreEqual(AiRunEnd.EndStep, AiExecutorRules.StepHeroWalk(Run(new(13, 10)), down).End);
        Assert.AreEqual(0, down.Plans.Count);

        var there = new World();
        var step = AiExecutorRules.StepHeroWalk(Run(Start), there);
        Assert.AreEqual(AiRunEnd.Finished, step.End, "the exact arrival test pops the bottom goal");
        Assert.AreEqual(0, there.Plans.Count);
    }

    // GT148 under Steamwoven: a Shift click on a far walk stops the route; the tile under way is walked to its centre, then the run ends as a near walk's refused step ends it.
    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(true, 1)]
    public void TheNoWalkFlagStopsAFarWalkAtTheEndOfItsTile(bool attack, int guard)
    {
        var w = new World { Far = true, Settled = false };
        var run = attack ? new GoalRun("pc", default, new GoalFrame(GoalType.MoveToTile, "npc:1", new(70, 10))) : Run(new(70, 10));
        run = AiExecutorRules.StepHeroWalk(run, w).Run!;
        w.At = new(11, 10); // the tile the step under way enters
        run = run with { Flags = run.Flags | GoalRunFlags.NoWalk };
        for (var i = 0; i < 3; i++)
        {
            var waiting = AiExecutorRules.StepHeroWalk(run, w);
            Assert.AreEqual((AiRunEnd.Running, AiExecutorRules.HeroRoutePollMs), (waiting.End, waiting.DelayMs), "the tile under way ends first");
            run = waiting.Run!;
        }
        Assert.AreEqual((1, false, 0), (w.RouteStops, w.Following, w.GuardEnds), "the route stopped once");
        w.Settled = true;
        var last = AiExecutorRules.StepHeroWalk(run, w);
        Assert.AreEqual((AiRunEnd.EndStep, AiExecutorReason.NoWalkStep, guard), (last.End, last.Reason, w.GuardEnds), "as a near walk ends");
        Assert.AreEqual(1, w.Plans.Count, "no new plan");
    }

    // Ledger R6263-3: an attack's walk ends its tile and tests the range again; a walk whose last tile is under way arrives.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFarWalkWithTheNoWalkFlagThatEndsInReachOrOnItsDestinationIsNotRefused(bool attack)
    {
        var w = new World { Far = true };
        var run = AiExecutorRules.StepHeroWalk(attack ? new GoalRun("pc", default, new GoalFrame(GoalType.MoveToTile, "npc:1", new(70, 10))) : Run(new(70, 10)), w).Run!;
        w.At = attack ? new(12, 10) : new(70, 10); w.Reach = attack ? w.At : null;
        var last = AiExecutorRules.StepHeroWalk(run with { Flags = run.Flags | GoalRunFlags.NoWalk }, w);
        Assert.AreEqual((AiRunEnd.Finished, 0), (last.End, w.GuardEnds));
    }

    [TestMethod]
    public void AFarGoalIsHandedToTheRouteAndTheRunWaitsWhileItFollowsThenEnds()
    {
        var w = new World { Far = true };
        var first = AiExecutorRules.StepHeroWalk(Run(new(70, 10)), w);
        Assert.AreEqual(AiRunEnd.Running, first.End);
        Assert.IsTrue(first.Run!.Bottom.Flags.HasFlag(GoalFrameFlags.RouteFollow));
        Assert.AreEqual(AiExecutorRules.HeroRoutePollMs, first.DelayMs);
        CollectionAssert.AreEqual(new[] { "plan", "route" }, w.Log);
        var waiting = AiExecutorRules.StepHeroWalk(first.Run, w);
        Assert.AreEqual(AiRunEnd.Running, waiting.End, "the route follows: the goal waits");
        Assert.AreEqual(1, w.Plans.Count);
        w.Following = false;
        Assert.AreEqual(AiRunEnd.Finished, AiExecutorRules.StepHeroWalk(waiting.Run!, w).End, "the route arrived or stopped");

        // A retarget while the route follows plans the new goal again.
        var again = new World { Far = true };
        var farRun = AiExecutorRules.StepHeroWalk(Run(new(70, 10)), again).Run!;
        var retargeted = farRun.WithFrames([farRun.Frames[0] with { Tile = new(13, 10) }]) with { PathFlags = farRun.PathFlags | GoalPathFlags.Replan };
        again.Far = false;
        var replanned = Drive(retargeted, again);
        Assert.AreEqual(2, again.Plans.Count);
        Assert.AreEqual(new CellCoord(13, 10), again.At);
        Assert.AreEqual(AiRunEnd.Finished, replanned[^1].Step.End);
    }

    // ARC-WORLD-5041: a far walk (a route follower, no goal 5 on the stack) pays the retarget's one step cost the planned walk pays (0x425430 node 5).
    private static (World World, GoalRun Retargeted) FarRetarget(bool running, bool load = false, bool refuse = false)
    {
        var w = new World { Far = true, RefuseReplan = refuse };
        var farRun = AiExecutorRules.StepHeroWalk(Run(new(70, 10), running), w).Run!;
        var flags = farRun.PathFlags | GoalPathFlags.Replan | (load ? GoalPathFlags.LoadReplan : GoalPathFlags.None);
        return (w, farRun.WithFrames([farRun.Frames[0] with { Tile = new(13, 10) }]) with { PathFlags = flags });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARetargetedFarWalkChargesOneStepCostAtTheHeroCell(bool running)
    {
        var (w, retargeted) = FarRetarget(running);
        w.Far = false;
        var after = AiExecutorRules.StepHeroWalk(retargeted, w);
        Assert.AreEqual(1, w.Replans.Count, "one charge");
        Assert.AreEqual(running, w.Replans[0].Running);
        Assert.AreEqual(Start, w.Replans[0].At);
        Assert.AreEqual(2, w.Plans.Count, "paid: the walk plans again");
        Assert.IsFalse(after.Run!.PathFlags.HasFlag(GoalPathFlags.Replan));
    }

    [TestMethod]
    public void ALoadsReplanOfAFarWalkChargesNothingAndARefusedChargeEndsItUnpaid()
    {
        var (loadW, loaded) = FarRetarget(false, load: true, refuse: true);
        loadW.Far = false;
        var after = AiExecutorRules.StepHeroWalk(loaded, loadW);
        Assert.AreEqual(0, loadW.Replans.Count, "a load charges nothing");
        Assert.AreNotEqual(AiExecutorReason.Unpaid, after.Reason);

        var (w, retargeted) = FarRetarget(false, refuse: true);
        var refused = AiExecutorRules.StepHeroWalk(retargeted, w);
        Assert.AreEqual(AiExecutorReason.Unpaid, refused.Reason);
        Assert.AreEqual(1, w.Plans.Count, "no new plan");
    }

    [TestMethod]
    public void AStraightRetryPlanSetsTheRunsFlagAndEveryLaterPlanAsksTheStraightLine()
    {
        var w = new World { Facing = 5, StraightPlan = true };
        Drive(Run(new(30, 10)), w);
        Assert.IsFalse(w.Plans[0].Straight);
        Assert.IsTrue(w.Plans.Skip(1).All(p => p.Straight), "flag 0x400: every later plan is the straight line");
    }

    [TestMethod]
    public void ARetargetThatDroppedAStepBeforeItBeganIsNoRefusalAndTheNewDestinationIsWalked()
    {
        var w = new World { Facing = 5 };
        var step = AiExecutorRules.StepHeroWalk(Run(new(30, 10)), w);
        var second = AiExecutorRules.StepHeroWalk(step.Run!, w); // the second step is given
        Assert.AreEqual(2, w.Log.Count(l => l.StartsWith("walk ", StringComparison.Ordinal)));
        // The click retargets and the route stop dropped the step that was queued: the body stays on the cell the first step entered.
        w.At = new(11, 10);
        var retargeted = second.Run!.WithFrames([second.Run.Frames[0] with { Tile = new(11, 16) }, second.Run.Frames[1]]) with { PathFlags = second.Run.PathFlags | GoalPathFlags.Replan };
        var walked = Drive(retargeted, w);
        Assert.AreEqual(AiRunEnd.Finished, walked[^1].Step.End, "the replan flag wins over the left-behind test");
        Assert.AreEqual(new CellCoord(11, 16), w.At);
        Assert.AreEqual(new CellCoord(11, 16), w.Plans[^1].Destination);
    }

    [TestMethod]
    public void ARunKeepsItsFramesAtMostEightGoalsDeepAndStaysInsideTheNodeLimit()
    {
        var w = new World { Facing = 0 };
        var run = Run(new(40, 10));
        for (var i = 0; i < 60; i++)
        {
            var step = AiExecutorRules.StepHeroWalk(run, w);
            Assert.IsTrue(step.Nodes < AiExecutorRules.MaxNodes);
            if (step.Ended) break;
            Assert.IsTrue(step.Run!.Frames.Length <= GoalRun.MaxFrames);
            run = step.Run;
        }
        Assert.AreEqual(new CellCoord(40, 10), w.At);
    }
}
