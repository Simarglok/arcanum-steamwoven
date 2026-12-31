using System.Collections.Immutable;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Ai;

/// <summary>ARC-DEV-169 (MIG13 S11a, goal-table.md S11a): the nodes of the hero's talk goal 21 and its approach goal 8 over a fake world.</summary>
[TestClass]
public sealed class HeroTalkGoalsTests
{
    private const string Npc = "npc:1";

    private sealed class World : IAiHeroWalkWorld
    {
        public CellCoord At = new(10, 10), Npc = new(12, 10);
        public bool Down, InRound, Gone, Refused, NoApproach, Dead;
        public int DiesAfterSteps;
        private int _steps;
        public CellCoord? Approach;
        public readonly List<string> Log = [];

        public CellCoord? Tile() => At;
        int IAiHeroWalkWorld.Encumbrance => 0;
        bool IAiHeroWalkWorld.Down => Down;
        bool IAiHeroWalkWorld.InRound => InRound;

        public bool FarPlan, TurnNeeded;
        public int FollowRoutes, Turns;

        public AiHeroPlan PlanWalk(CellCoord destination, bool running, bool straight)
        {
            if (FarPlan) return new(AiHeroPlanOutcome.Far, default);
            var cells = new List<CellCoord>();
            for (var at = At; at != destination;) cells.Add(at = new(at.X + Math.Sign(destination.X - at.X), at.Y + Math.Sign(destination.Y - at.Y)));
            return new(AiHeroPlanOutcome.Found, [.. cells]);
        }

        public AiStepBlock Block = AiStepBlock.Clear;
        public AiStepBlock StepBlocked(CellCoord from, CellCoord next, bool lastOfSegment) => Block;
        public bool StepsHeld => Block == AiStepBlock.Held;
        public bool Refuses, Unpaid;
        bool IAiHeroWalkWorld.StepUnpaid => Unpaid;
        public CellCoord? RefusedCell;
        public bool Walled;
        public HashSet<CellCoord> WalledFrom = [];
        public bool StepTowardClear(string target) => !Walled && !WalledFrom.Contains(At);
        public HashSet<CellCoord> Windows = [];
        public bool WindowOn(CellCoord from, CellCoord next) => Windows.Contains(next);
        public bool WindowJumpEndsOrder { get; set; }
        public List<int> ApproachRanges = [];
        public int BeginStep(CellCoord from, CellCoord next, bool running) { Log.Add("step " + next.X + "," + next.Y); if (Refuses || next == RefusedCell) return 100; At = next; if (DiesAfterSteps > 0 && ++_steps == DiesAfterSteps) Dead = true; return 100; }
        public bool StepPending(CellCoord from, CellCoord to) => false;
        public int Untested;
        public int BeginCritterUntestedStep(CellCoord from, CellCoord next, bool running) { Untested++; return BeginStep(from, next, running); }
        /// <summary>ARC-WORLD-3992: how many cells the follower walks (toward its destination) before it stops; 0 stops at once.</summary>
        public int FollowerCells;
        public bool FollowRoute(CellCoord destination)
        {
            FollowRoutes++;
            for (var i = 0; i < FollowerCells && At != destination; i++) At = new(At.X + Math.Sign(destination.X - At.X), At.Y + Math.Sign(destination.Y - At.Y));
            return true;
        }
        public CellCoord? ItemTileApproach(CellCoord tile, int range) => new(tile.X - 1, tile.Y);
        public bool RouteFollowing(CellCoord destination) => false;
        public bool NeedsTurn(int rotation) => TurnNeeded;
        public int TurnStep(int rotation) { Turns++; return 0; }

        public AiHeroTarget? ObjectTarget(string target) => Gone ? null : new(Npc, Refused, Range, Portal: DoorFake is not null);
        public FakeDoors? DoorFake;
        public bool Settled = true;
        IAiDoorWorld? IAiHeroWalkWorld.Doors => DoorFake;
        bool IAiHeroWalkWorld.HeroSettled => Settled;
        public CellCoord? ApproachTile(string target, int range) { ApproachRanges.Add(range); return NoApproach || range == NoApproachWithin ? null : Approach ?? new(Npc.X - (ApproachesAtRange ? Math.Max(range, 1) : 1), Npc.Y); }
        public int? NoApproachWithin;
        public bool ApproachesAtRange;
        public void OpenDialog(string target) => Log.Add("dialog " + target);
        public int Range = 2;
        public void UseObject(string target) => Log.Add("use " + target);
        public void PickUpObject(string target) => Log.Add("pickup " + target);
        public int GuardEnds;
        public void NoWalkApproachRefused() => GuardEnds++;
    }

    private sealed class FakeDoors(List<string> log) : IAiDoorWorld
    {
        public bool Open, Busy, Refuses, UseAnswer = true;
        public bool DoorValid(string door) => true;
        public bool DoorOpen(string door) => Open;
        public bool DoorBusy(string door) => Busy;
        public bool DoorRefusesOpen(string opener, string door) => Refuses;
        public bool UseDoor(string opener, string door) { log.Add("use-door " + opener); return UseAnswer; }
        public bool DoorHeld(string door) => false;
        public bool DoorStaysOpen(string door) => false;
        public bool DoorRound => false;
        public bool DoorwayOccupied(string door) => false;
        public bool StartDoorRun(string door, GoalType goal, string opener) { log.Add($"door-run {goal} by {opener}"); return true; }
        public bool DoorStep(string door, bool opening) => true;
        public int DoorStepMs(string door) => 100;
        public void PlayDoorSound(string door, DoorSound sound) { }
        public void SnapDoorClosed(string door) { }
    }

    private static GoalRun Run(bool running = true) => new("pc", default, new GoalFrame(GoalType.Talk, Npc)) { Flags = running ? GoalRunFlags.Running : GoalRunFlags.None };

    private static (AiGoalStepResult Last, int Steps) Drive(GoalRun run, World world, int limit = 100)
    {
        for (var i = 0; i < limit; i++)
        {
            var step = AiExecutorRules.StepHeroWalk(run, world);
            if (step.Ended) return (step, i + 1);
            run = step.Run!;
        }
        throw new InvalidOperationException("the talk did not end");
    }

    [TestMethod]
    public void TheHeroTalksFromAtMostFourCellsAway()
    {
        // 0x4AFBB0 answers 5 for a player character and the distance must be strictly below it: 4 talks, 5 walks (the next test).
        foreach (var distance in new[] { 1, 2, 4 })
        {
            var w = new World { Npc = new(10 + distance, 10) };
            var (last, _) = Drive(Run(), w);
            CollectionAssert.AreEqual(new[] { "dialog " + Npc }, w.Log, $"distance {distance}");
            Assert.AreEqual(AiRunEnd.EndStep, last.End, "the act takes the end step (0x42AF00 answers 0)");
        }
    }

    [TestMethod]
    public void AHeroFiveCellsAwayWalksNextToTheNpcThenTalksFromThere()
    {
        var w = new World { Npc = new(15, 10) };
        var (last, _) = Drive(Run(), w);
        CollectionAssert.AreEqual(new[] { "step 11,10", "step 12,10", "step 13,10", "step 14,10", "dialog " + Npc }, w.Log);
        Assert.AreEqual(new CellCoord(14, 10), w.At, "the approach ends adjacent to the NPC (goal 8's range 1)");
        Assert.AreEqual(AiRunEnd.EndStep, last.End);
    }

    [TestMethod]
    public void TheTalksApproachGivesItsMiddleStepsAsCritterUntested()
    {
        // ARC-WORLD-3899 (ledger LR12, LR13): goal 61 holds goal 5's nodes, so only the segment's last step is tested.
        var w = new World { Npc = new(15, 10) };
        Drive(Run(), w);
        Assert.AreEqual((new CellCoord(14, 10), 3), (w.At, w.Untested));
    }

    // ---- ARC-WORLD-3899 (ledger LR13): a refused step of goal 8's approach plans again ----

    private static readonly GoalType[] ReplanningParents = [GoalType.UseObject, GoalType.UseContainer, GoalType.PickupItem, GoalType.Talk, GoalType.UseItem];

    private static GoalRun Approaching(GoalType parent) => new("pc", default, parent == GoalType.UseItem
        ? new GoalFrame(parent, Npc) { Item = "item:1" } : new GoalFrame(parent, Npc));

    [TestMethod]
    public void ARefusedStepPlansTheApproachAgainAndTheRunGoesOnWhenTheWayClears()
    {
        foreach (var parent in ReplanningParents)
            foreach (var refusal in new[] { AiStepBlock.Occupied, AiStepBlock.CannotStart })
            {
                var w = new World { Npc = new(20, 10), Block = refusal };
                var run = Approaching(parent);
                var replans = 0;
                for (var i = 0; i < 20 && replans < 2; i++)
                {
                    var step = AiExecutorRules.StepHeroWalk(run, w);
                    Assert.IsFalse(step.Ended, $"{parent} {refusal}");
                    run = step.Run!;
                    if (step.Reason != AiExecutorReason.StepBlocked) continue;
                    replans++;
                    Assert.AreEqual((GoalType.MoveNear, 1, replans, AiExecutorRules.HeroApproachReplanWaitMs), (run.Top.Goal, run.Top.Node, run.Top.Count, step.DelayMs), $"{parent}");
                }
                Assert.AreEqual(2, replans, $"{parent} {refusal}");
                w.Block = AiStepBlock.Clear;
                var taken = w.Log.Count;
                for (var i = 0; i < 3 && w.Log.Count == taken; i++) run = AiExecutorRules.StepHeroWalk(run, w).Run!;
                Assert.AreEqual("step 11,10", w.Log[^1], $"{parent}");
                run = AiExecutorRules.StepHeroWalk(run, w).Run!;
                Assert.AreEqual(0, run.Frames.Single(f => f.Goal == GoalType.MoveNear).Count, $"{parent}: an entered step starts the count over");
            }
    }

    [TestMethod]
    public void ARefusalThatStaysEndsTheApproachAfterItsBound()
    {
        foreach (var parent in ReplanningParents)
        {
            var w = new World { Npc = new(20, 10), Block = AiStepBlock.Occupied };
            var run = Approaching(parent);
            var refusals = 0;
            AiGoalStepResult last;
            do
            {
                last = AiExecutorRules.StepHeroWalk(run, w);
                if (last.Reason == AiExecutorReason.StepBlocked) refusals++;
                run = last.Run!;
            }
            while (!last.Ended && refusals < 100);
            Assert.AreEqual((AiRunEnd.EndStep, AiExecutorRules.HeroApproachReplanMax + 1), (last.End, refusals), $"{parent}");
            Assert.AreEqual(0, w.Log.Count, $"{parent}: no step, no act");
        }
    }

    [TestMethod]
    public void AnUnpaidStepEndsTheApproachAtOnceAndSoDoesASavedCountOutOfRange()
    {
        var unpaid = new World { Npc = new(20, 10), Refuses = true, Unpaid = true };
        var (last, _) = Drive(Approaching(GoalType.Talk), unpaid);
        Assert.AreEqual((AiRunEnd.EndStep, AiExecutorReason.StepBlocked), (last.End, last.Reason));
        Assert.AreEqual(1, unpaid.Log.Count, "one step asked, no second plan");

        var w = new World { Npc = new(20, 10), Block = AiStepBlock.Occupied };
        var run = AiExecutorRules.StepHeroWalk(Approaching(GoalType.Talk), w).Run!;
        while (run.Frames.Length < 2 || run.Frames[1].Count == 0) run = AiExecutorRules.StepHeroWalk(run, w).Run!;
        run = run.WithFrames([.. run.Frames.Select(f => f.Goal == GoalType.MoveNear ? f with { Count = -1 } : f)]);
        Assert.AreEqual(AiRunEnd.EndStep, Drive(run, w).Last.End);
    }

    // ---- ARC-WORLD-3992: a far approach whose route follower stops without arriving ----

    private static GoalRun[] FarApproaches() =>
    [
        .. ReplanningParents.Select(Approaching),
        new("pc", default, new GoalFrame(GoalType.UseSkill, Npc) { Item = "item:1", Skill = AiExecutorRules.PickpocketSkill }),
        new("pc", default, new GoalFrame(GoalType.UseItemOnTile) { Item = "item:1", Tile = new(60, 10) }),
    ];

    [TestMethod]
    public void AFollowerThatStopsAtOnceEndsTheFarApproachAfterItsBound()
    {
        foreach (var start in FarApproaches())
        {
            var w = new World { Npc = new(60, 10), FarPlan = true };
            var run = start;
            var waits = 0;
            AiGoalStepResult last;
            var steps = 0;
            do
            {
                last = AiExecutorRules.StepHeroWalk(run, w);
                if (last.DelayMs == AiExecutorRules.HeroApproachReplanWaitMs) waits++;
                run = last.Run!;
            }
            while (!last.Ended && ++steps < 200);
            var parent = start.Bottom.Goal;
            Assert.AreEqual((AiRunEnd.EndStep, AiExecutorReason.StepBlocked), (last.End, last.Reason), $"{parent}");
            Assert.AreEqual((AiExecutorRules.HeroApproachReplanMax + 1, AiExecutorRules.HeroApproachReplanMax), (w.FollowRoutes, waits), $"{parent}");
            Assert.AreEqual(0, w.Log.Count, $"{parent}: no step, no act");
        }
    }

    [TestMethod]
    public void AFollowerThatMakesProgressBetweenItsStopsIsNotCutOffAndStartsTheCountOver()
    {
        foreach (var start in FarApproaches())
        {
            var w = new World { Npc = new(60, 10), FarPlan = true };
            var run = start;
            // Each round: the bound's worth of stops with no progress, then one stop after a cell walked.
            for (var round = 0; round < 3; round++)
            {
                var asked = w.FollowRoutes;
                for (var i = 0; i < 100 && w.FollowRoutes < asked + AiExecutorRules.HeroApproachReplanMax; i++) run = Alive(run, w);
                w.FollowerCells = 1;
                var at = w.At;
                for (var i = 0; i < 100 && w.At == at; i++) run = Alive(run, w);
                w.FollowerCells = 0;
            }
            // A follower that walks every time is followed far past the bound, until the approach arrives.
            w.FollowerCells = 2;
            var before = w.FollowRoutes;
            var (last, _) = Drive(run, w, 400);
            Assert.IsTrue(last.Ended, $"{start.Bottom.Goal}");
            Assert.AreNotEqual(AiExecutorReason.StepBlocked, last.Reason, $"{start.Bottom.Goal}");
            Assert.IsTrue(w.FollowRoutes - before > AiExecutorRules.HeroApproachReplanMax, $"{start.Bottom.Goal}");
        }

        static GoalRun Alive(GoalRun run, World w)
        {
            var step = AiExecutorRules.StepHeroWalk(run, w);
            Assert.IsFalse(step.Ended, $"{run.Bottom.Goal} {step.Reason}");
            return step.Run!;
        }
    }

    [TestMethod]
    public void AFollowedRouteThatArrivesShortOfTheTargetStartsTheCountOver()
    {
        var w = new World { Npc = new(60, 10), FarPlan = true };
        var run = Approaching(GoalType.Talk);
        while (w.FollowRoutes < AiExecutorRules.HeroApproachReplanMax) run = AiExecutorRules.StepHeroWalk(run, w).Run!;
        // The next route arrives at an approach cell the target has left behind; the stops after it have the whole bound again.
        w.Approach = new(20, 10);
        w.FollowerCells = 100;
        while (w.At != w.Approach) run = AiExecutorRules.StepHeroWalk(run, w).Run!;
        w.Approach = null;
        w.FollowerCells = 0;
        var before = w.FollowRoutes;
        var (last, _) = Drive(run, w, 200);
        Assert.AreEqual((AiRunEnd.EndStep, AiExecutorRules.HeroApproachReplanMax + 1), (last.End, w.FollowRoutes - before));
    }

    [TestMethod]
    public void ARefusedStepOfTheSkillsApproachEndsTheRunAsGoalThirtyThreePushesTheOrdinaryWalk()
    {
        var w = new World { Npc = new(20, 10), Block = AiStepBlock.Occupied };
        var run = new GoalRun("pc", default, new GoalFrame(GoalType.UseSkill, Npc) { Item = "item:1", Skill = AiExecutorRules.PickpocketSkill });
        var (last, _) = Drive(run, w);
        Assert.AreEqual((AiRunEnd.EndStep, AiExecutorReason.StepBlocked), (last.End, last.Reason));
    }

    [TestMethod]
    public void TheApproachIsGoalEightWithRangeOneOverTheTalk()
    {
        var w = new World { Npc = new(20, 10) };
        var step = AiExecutorRules.StepHeroWalk(Run(), w);
        // The first step runs nodes 1 to 6 of the talk, the plan of goal 8 and the walk's own nodes until the first wait.
        Assert.AreEqual(GoalType.Talk, step.Run!.Bottom.Goal);
        Assert.IsTrue(step.Run.Frames.Any(f => f.Goal == GoalType.MoveNear && f.Range == AiExecutorRules.HeroTalkApproachRange && f.Target == Npc));
    }

    // ARC-AI-1320 (GT122): goal 21 itself holds no death test (node 1 refuses only what ObjectTarget reports as Refused or gone). These tests pin that contract of the executor: a world that keeps reporting the body (Dead only records
    // that it died) sees the walk go on and the dialog asked. The viewer port that stopped reporting a dead speaker is covered by QuestScenarioTalkRealDataTests (the spirit scenario, ARC-DEV-4422).
    [TestMethod]
    public void ATargetThatDiesDuringTheApproachStaysTheTargetAndTheDialogAsksAtTheBody()
    {
        var w = new World { Npc = new(15, 10), DiesAfterSteps = 2 };
        var (last, _) = Drive(Run(), w);
        Assert.IsTrue(w.Dead, "the target died on the way");
        CollectionAssert.AreEqual(new[] { "step 11,10", "step 12,10", "step 13,10", "step 14,10", "dialog " + Npc }, w.Log, "no refusal at node 1: the hero walks on and asks the dialog");
        Assert.AreEqual(new CellCoord(14, 10), w.At, "the approach still ends adjacent (goal 8, range 1)");
        Assert.AreEqual(AiRunEnd.EndStep, last.End);
    }

    [TestMethod]
    public void ATargetThatDiedBeforeTheStandIsTalkedToFromWithinFourCells()
    {
        var w = new World { Npc = new(12, 10), Dead = true };
        var (last, _) = Drive(Run(), w);
        CollectionAssert.AreEqual(new[] { "dialog " + Npc }, w.Log);
        Assert.AreEqual(AiRunEnd.EndStep, last.End);
    }

    // ARC-AI-1137 (GT122, second read): a talk with Shift carries the no-walk flag 0x100; the walk step answers 0, so the approach never takes a step and the guard kills the run.

    private static GoalRun NoWalkRun() => Run() with { Flags = GoalRunFlags.NoWalk };

    [TestMethod]
    public void AShiftTalkFromFiveCellsAwayWalksNowhereAndEndsSilently()
    {
        var w = new World { Npc = new(15, 10) };
        var (last, steps) = Drive(NoWalkRun(), w);
        Assert.AreEqual(0, w.Log.Count, "no step and no dialog");
        Assert.AreEqual(new CellCoord(10, 10), w.At);
        Assert.AreEqual(AiRunEnd.EndStep, last.End);
        Assert.AreEqual(AiExecutorReason.NoWalkOutOfRange, last.Reason);
        Assert.IsTrue(steps <= 2, "the run does not plan or wait");
    }

    [TestMethod]
    public void AShiftTalkFromWithinFourCellsTalksAsAlways()
    {
        foreach (var distance in new[] { 1, 4 })
        {
            var w = new World { Npc = new(10 + distance, 10) };
            var (last, _) = Drive(NoWalkRun(), w);
            CollectionAssert.AreEqual(new[] { "dialog " + Npc }, w.Log, $"distance {distance}");
            Assert.AreEqual(AiRunEnd.EndStep, last.End);
        }
    }

    [TestMethod]
    public void AnNpcThatIsGoneOrRefusedEndsTheRunWithoutADialog()
    {
        var gone = new World { Gone = true };
        Assert.AreEqual(AiRunEnd.Finished, Drive(Run(), gone).Last.End, "node 1 pops the bottom goal: the run finishes, silently");
        Assert.AreEqual(0, gone.Log.Count);
        var refused = new World { Refused = true };
        Assert.AreEqual(AiRunEnd.Finished, Drive(Run(), refused).Last.End);
        Assert.AreEqual(0, refused.Log.Count);
    }

    [TestMethod]
    public void AHeroThatIsDownEndsTheRun()
    {
        var w = new World { Down = true };
        Assert.AreEqual(AiRunEnd.EndStep, Drive(Run(), w).Last.End);
        Assert.AreEqual(0, w.Log.Count);
    }

    [TestMethod]
    public void NoApproachCellEndsTheRunAfterThePauseOutsideARoundAtOnceInOne()
    {
        var far = new World { Npc = new(30, 10), NoApproach = true };
        var outside = Drive(Run(), far);
        Assert.AreEqual(0, far.Log.Count);
        Assert.IsTrue(outside.Steps >= 2, "the pause goal 6 waits a second first");
        var inRound = new World { Npc = new(30, 10), NoApproach = true, InRound = true };
        Assert.AreEqual(1, Drive(Run(), inRound).Steps, "in a round the run ends at once");
    }

    [TestMethod]
    public void AnApproachCellTheHeroStandsOnIsNoWay()
    {
        var w = new World { Npc = new(30, 10), Approach = new(10, 10) };
        var (_, steps) = Drive(Run(), w);
        Assert.AreEqual(0, w.Log.Count, "no walk and no endless planning");
        Assert.IsTrue(steps < 10);
    }

    // ARC-DEV-174 (MIG13 S11b): the use goals 38 and 81.

    private static GoalRun UseRun(GoalType goal = GoalType.UseObject) => new("pc", default, new GoalFrame(goal, Npc)) { Flags = GoalRunFlags.Running };

    [TestMethod]
    public void TheUseGoalsAreSteppedByTheHeroStepper()
    {
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.UseObject));
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.UseContainer));
    }

    [TestMethod]
    public void AUseWithinTwoCellsActsAtOnceAndEndsTheRun()
    {
        foreach (var distance in new[] { 1, 2 })
        {
            var w = new World { Npc = new(10 + distance, 10) };
            var (last, _) = Drive(UseRun(), w);
            CollectionAssert.AreEqual(new[] { "use " + Npc }, w.Log, $"distance {distance}");
            Assert.AreEqual(AiRunEnd.EndStep, last.End);
        }
    }

    [TestMethod]
    public void AUseFromFartherWalksWithinTheRangeThenActs()
    {
        var w = new World { Npc = new(16, 10) };
        Drive(UseRun(), w);
        Assert.AreEqual("use " + Npc, w.Log[^1]);
        Assert.IsTrue(w.Log.Take(w.Log.Count - 1).All(l => l.StartsWith("step")), "only steps before the use");
        Assert.IsTrue(Math.Max(Math.Abs(w.At.X - 16), Math.Abs(w.At.Y - 10)) <= 2, "the hero stands within the use range");
    }

    [TestMethod]
    public void AContainerIsUsedFromOneCellAndTheRangeComesFromTheTarget()
    {
        var w = new World { Npc = new(12, 10), Range = 1 };
        Drive(UseRun(GoalType.UseContainer), w);
        Assert.AreEqual(new CellCoord(11, 10), w.At, "range 1: the hero steps next to it first");
        Assert.AreEqual("use " + Npc, w.Log[^1]);
    }

    [TestMethod]
    public void AUseOfATargetThatIsGoneEndsWithoutAnAct()
    {
        var w = new World { Gone = true };
        Drive(UseRun(), w);
        Assert.AreEqual(0, w.Log.Count);
    }

    // ARC-DEV-175 (MIG13 S11c): the pickup goals 15 and 16.

    private static GoalRun PickupRun() => new("pc", default, new GoalFrame(GoalType.PickupItem, Npc)) { Flags = GoalRunFlags.Running };

    [TestMethod]
    public void ThePickupGoalsAreSteppedByTheHeroStepper()
    {
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.PickupItem));
        Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(GoalType.AttemptPickup));
    }

    [TestMethod]
    public void AHeroOnTheItemsTileTakesItAtOnceAndTheRunEnds()
    {
        var w = new World { At = new(12, 10), Npc = new(12, 10) };
        var (last, _) = Drive(PickupRun(), w);
        CollectionAssert.AreEqual(new[] { "pickup " + Npc }, w.Log);
        Assert.AreEqual(AiRunEnd.EndStep, last.End, "goal 16's end step ends the whole run, goal 15 included");
    }

    [TestMethod]
    public void AHeroAwayFromTheItemWalksOntoItsTileThenTakesIt()
    {
        // Goal 15 node 10 writes range 0 and pushes goal 8: the hero walks onto the tile, not next to it (the same as the NPC); no step is taken before the walk, none after the pickup.
        var w = new World { At = new(10, 10), Npc = new(13, 10), Approach = new(13, 10) };
        Drive(PickupRun(), w);
        CollectionAssert.AreEqual(new[] { "step 11,10", "step 12,10", "step 13,10", "pickup " + Npc }, w.Log);
        Assert.AreEqual(new CellCoord(13, 10), w.At);
    }

    [TestMethod]
    public void TheApproachOfThePickupIsGoalEightWithRangeZero()
    {
        var w = new World { At = new(10, 10), Npc = new(13, 10), Approach = new(13, 10) };
        var step = AiExecutorRules.StepHeroWalk(PickupRun(), w);
        Assert.IsFalse(step.Ended);
        var frames = step.Run!.Frames;
        Assert.AreEqual(GoalType.MoveNear, frames.First(f => f.Goal == GoalType.MoveNear).Goal);
        Assert.AreEqual(0, frames.First(f => f.Goal == GoalType.MoveNear).Range);
        Assert.AreEqual(GoalType.PickupItem, step.Run.Bottom.Goal);
    }

    [TestMethod]
    public void APickupOfAnItemThatIsGoneEndsWithoutATake()
    {
        var w = new World { Gone = true };
        Drive(PickupRun(), w);
        Assert.AreEqual(0, w.Log.Count);
    }

    [TestMethod]
    public void AnItemTakenDuringTheWalkEndsTheRun()
    {
        // (The original resolves the item's location to its holder's and tries on; the item is gone for Steamwoven, so the run ends.)
        var w = new World { At = new(10, 10), Npc = new(13, 10), Approach = new(13, 10) };
        var run = PickupRun();
        run = AiExecutorRules.StepHeroWalk(run, w).Run!;
        w.Gone = true;
        var (_, _) = Drive(run, w);
        Assert.IsFalse(w.Log.Any(l => l.StartsWith("pickup", StringComparison.Ordinal)));
    }

    // ARC-COMBAT-2736 (tail of ARC-COMBAT-1948, GT148/GT213): a Shift click carries the no-walk flag 0x100; out of reach the walk step answers false and the whole run ends with no step, no act and no message;
    // in reach the goal acts as always (goal 15's reach is the item's own tile, goals 38 and 81's the use range).

    private static GoalRun NoWalk(GoalRun run) => run with { Flags = GoalRunFlags.NoWalk };

    [TestMethod]
    public void AShiftUseOrLootOutOfReachTakesNoStepAndEndsTheRunWithoutAnAct()
    {
        foreach (var goal in new[] { GoalType.UseObject, GoalType.UseContainer })
        {
            var w = new World { Npc = new(16, 10), Range = 1 };
            var (last, _) = Drive(NoWalk(UseRun(goal)), w);
            Assert.AreEqual(0, w.Log.Count, $"{goal}: no step and no use");
            Assert.AreEqual(new CellCoord(10, 10), w.At, goal.ToString());
            Assert.AreEqual(AiRunEnd.EndStep, last.End, goal.ToString());
            Assert.AreEqual(AiExecutorReason.NoWalkStep, last.Reason, goal.ToString());
        }
    }

    // Ledger R6263: the refused approach of a use, a loot or a pickup reaches the original's node guard, which the host turns into the end of the hero's turn; an order in reach, one with no way and one on a far goal's
    // plain walk do not differ from what they were.
    [TestMethod]
    public void AShiftOrderOutOfReachTellsTheHostOnceThatTheGuardFired()
    {
        foreach (var run in new[] { UseRun(), UseRun(GoalType.UseContainer), PickupRun() })
        {
            var goal = run.Bottom.Goal.ToString();
            var w = new World { Npc = new(16, 10), Range = 1 };
            Drive(NoWalk(run), w);
            Assert.AreEqual(1, w.GuardEnds, goal);
            var far = new World { Npc = new(16, 10), Range = 1, FarPlan = true };
            Drive(NoWalk(run), far);
            Assert.AreEqual((1, 0), (far.GuardEnds, far.FollowRoutes), goal + ", a far goal");
            var held = new World { Npc = new(16, 10), Range = 1, Block = AiStepBlock.Held };
            Drive(NoWalk(run), held);
            Assert.AreEqual(1, held.GuardEnds, goal + ", held");
            var walked = new World { Npc = new(16, 10), Range = 1 };
            Drive(run, walked);
            Assert.AreEqual(0, walked.GuardEnds, goal + " without Shift");
            var blocked = new World { Npc = new(16, 10), Range = 1, NoApproach = true };
            Drive(NoWalk(run), blocked);
            Assert.AreEqual(0, blocked.GuardEnds, goal + ", no way there");
        }
        var near = new World { Npc = new(11, 10), Range = 1 };
        Drive(NoWalk(UseRun()), near);
        Assert.AreEqual(0, near.GuardEnds, "in reach");
    }

    [TestMethod]
    public void AHeldHerosWayToAThingEndsAndTheHostHearsOfTheGuard()
    {
        foreach (var run in new[] { UseRun(), UseRun(GoalType.UseContainer), PickupRun(), UseRun(GoalType.Talk) })
        {
            var w = new World { Npc = new(16, 10), Range = 1, Block = AiStepBlock.Held };
            var (last, _) = Drive(run, w);
            Assert.AreEqual((AiRunEnd.EndStep, AiExecutorReason.StepHeld, 1), (last.End, last.Reason, w.GuardEnds), run.Bottom.Goal.ToString());
            Assert.IsFalse(w.Log.Any(l => !l.StartsWith("plan", StringComparison.Ordinal)), string.Join(", ", w.Log));
        }
    }

    [TestMethod]
    public void AShiftUseOrLootWithinReachActsAsAlways()
    {
        foreach (var goal in new[] { GoalType.UseObject, GoalType.UseContainer })
        {
            var w = new World { Npc = new(11, 10), Range = 1 };
            var (last, _) = Drive(NoWalk(UseRun(goal)), w);
            CollectionAssert.AreEqual(new[] { "use " + Npc }, w.Log, goal.ToString());
            Assert.AreEqual(AiRunEnd.EndStep, last.End, goal.ToString());
        }
    }

    [TestMethod]
    public void AShiftUseOneCellBeyondTheTargetsRangeStillWalksNowhere()
    {
        var w = new World { Npc = new(13, 10), Range = 2 };
        var (last, _) = Drive(NoWalk(UseRun()), w);
        Assert.AreEqual(0, w.Log.Count);
        Assert.AreEqual(AiExecutorReason.NoWalkStep, last.Reason);
    }

    [TestMethod]
    public void AShiftUseExactlyAtTheTargetsRangeActsAsAlways()
    {
        var w = new World { Npc = new(12, 10), Range = 2 };
        var (last, _) = Drive(NoWalk(UseRun()), w);
        CollectionAssert.AreEqual(new[] { "use " + Npc }, w.Log);
        Assert.AreEqual(AiRunEnd.EndStep, last.End);
    }

    [TestMethod]
    public void AShiftUseOutOfReachWithAHeldOrBlockedFirstStepStillEndsWithTheNoWalkReason()
    {
        foreach (var block in new[] { AiStepBlock.Held, AiStepBlock.Occupied })
        {
            var w = new World { Npc = new(16, 10), Range = 1, Block = block };
            var (last, _) = Drive(NoWalk(UseRun()), w);
            Assert.AreEqual(0, w.Log.Count, block.ToString());
            Assert.AreEqual(AiExecutorReason.NoWalkStep, last.Reason, block.ToString());
        }
    }

    [TestMethod]
    public void AShiftPickupOutOfReachTakesNoStepAndEndsTheRunWithoutATake()
    {
        var w = new World { At = new(10, 10), Npc = new(13, 10), Approach = new(13, 10) };
        var (last, _) = Drive(NoWalk(PickupRun()), w);
        Assert.AreEqual(0, w.Log.Count, "no step and no pickup");
        Assert.AreEqual(new CellCoord(10, 10), w.At);
        Assert.AreEqual(AiRunEnd.EndStep, last.End);
        Assert.AreEqual(AiExecutorReason.NoWalkStep, last.Reason);
    }

    [TestMethod]
    public void AShiftPickupOnTheItemsOwnTileTakesItAsAlways()
    {
        var w = new World { At = new(12, 10), Npc = new(12, 10) };
        var (last, _) = Drive(NoWalk(PickupRun()), w);
        CollectionAssert.AreEqual(new[] { "pickup " + Npc }, w.Log);
        Assert.AreEqual(AiRunEnd.EndStep, last.End);
    }

    [TestMethod]
    public void AShiftUseOrPickupOutOfReachTurnsTheHeroNowhere()
    {
        // 0x42E9B0 answers false for 0x100 before it writes the facing: no turn before the run ends.
        foreach (var run in new[] { UseRun(), UseRun(GoalType.UseContainer), PickupRun() })
        {
            var w = new World { Npc = new(16, 10), Range = 1, TurnNeeded = true, Approach = new(16, 10) };
            var (last, _) = Drive(NoWalk(run), w);
            Assert.AreEqual(0, w.Turns, run.Bottom.Goal.ToString());
            Assert.AreEqual(AiExecutorReason.NoWalkStep, last.Reason, run.Bottom.Goal.ToString());
        }
        var plain = new World { Npc = new(16, 10), Range = 1, TurnNeeded = true };
        Drive(UseRun(), plain);
        Assert.IsTrue(plain.Turns > 0, "without Shift the same walk turns the hero first");
    }

    [TestMethod]
    public void AShiftUseOrPickupOnAFarTargetHandsNothingToTheRouteFollower()
    {
        foreach (var run in new[] { UseRun(), UseRun(GoalType.UseContainer), PickupRun() })
        {
            var w = new World { Npc = new(16, 10), Range = 1, FarPlan = true, Approach = new(16, 10) };
            var (last, _) = Drive(NoWalk(run), w);
            Assert.AreEqual(0, w.FollowRoutes, run.Bottom.Goal.ToString());
            Assert.AreEqual(0, w.Log.Count, run.Bottom.Goal.ToString());
            Assert.AreEqual(AiExecutorReason.NoWalkStep, last.Reason, run.Bottom.Goal.ToString());
        }
        var plain = new World { Npc = new(16, 10), Range = 1, FarPlan = true };
        var again = UseRun();
        for (var i = 0; i < 3 && AiExecutorRules.StepHeroWalk(again, plain) is { Ended: false } step; i++) again = step.Run!;
        Assert.IsTrue(plain.FollowRoutes > 0, "without Shift the far goal goes to the route follower");
    }

    private static GoalFrame HeroWalkFrame(CellCoord destination, bool run) => new(run ? GoalType.RunToTile : GoalType.MoveToTile, null, destination);

    [TestMethod]
    public void TheHeroOwnWalkWithTheNoWalkFlagKeepsItsTurnAndHandsNoFarGoalOver()
    {
        // Only the approach goals (61 in the original) refuse before the turn; the hero's own walk goal 3 pushes the turn goal 53 first. Its far goal is not handed to the route follower either (ARC-COMBAT-6305).
        var walk = new GoalRun("pc", default, HeroWalkFrame(new(16, 10), run: false)) { Flags = GoalRunFlags.NoWalk };
        var turning = new World { TurnNeeded = true };
        var (last, _) = Drive(walk, turning);
        Assert.IsTrue(turning.Turns > 0, "the own walk turns before its first step is refused");
        Assert.AreEqual(AiExecutorReason.NoWalkStep, last.Reason);
        var far = new World { FarPlan = true };
        var (refused, _) = Drive(walk, far);
        Assert.AreEqual((AiExecutorReason.NoWalkStep, 0, 0), (refused.Reason, far.FollowRoutes, far.GuardEnds));
    }

    // ARC-DEV-176 (MIG13 S11d): the use of a door or window: goal 38 turns into the door goals.

    [TestMethod]
    public void AUseOfAClosedDoorInRangeBecomesGoalElevenThenTwelveAndStartsTheOpening()
    {
        var w = new World { Npc = new(11, 10) }; w.DoorFake = new(w.Log);
        var (last, _) = Drive(UseRun(), w);
        CollectionAssert.AreEqual(new[] { "use-door pc", "door-run AnimateDoorOpen by pc" }, w.Log);
        Assert.AreEqual(AiRunEnd.Finished, last.End, "goal 12 starts the door's own run and pops: the hero's run is over");
    }

    [TestMethod]
    public void AUseOfAnOpenDoorBecomesGoalFortyNineThenFiftyAndStartsTheClosing()
    {
        var w = new World { Npc = new(11, 10) }; w.DoorFake = new(w.Log) { Open = true };
        Drive(UseRun(), w);
        CollectionAssert.AreEqual(new[] { "door-run AnimateDoorClosed by pc" }, w.Log, "closing charges nothing and tests nothing but the magic hold (GT41)");
    }

    [TestMethod]
    public void ADoorWithARunOfItsOwnIsClosedNotOpened()
    {
        var w = new World { Npc = new(11, 10) }; w.DoorFake = new(w.Log) { Busy = true };
        Drive(UseRun(), w);
        CollectionAssert.AreEqual(new[] { "door-run AnimateDoorClosed by pc" }, w.Log);
    }

    [TestMethod]
    public void ARefusedOpenEndsTheRunWithoutTheUseOrTheDoorRun()
    {
        var w = new World { Npc = new(11, 10) }; w.DoorFake = new(w.Log) { Refuses = true };
        var (last, _) = Drive(UseRun(), w);
        Assert.AreEqual(0, w.Log.Count);
        Assert.AreEqual(AiRunEnd.EndStep, last.End);
    }

    [TestMethod]
    public void ADoorUseThatTheUseNodeRefusesEndsTheRunBeforeTheDoorRun()
    {
        var w = new World { Npc = new(11, 10) }; w.DoorFake = new(w.Log) { UseAnswer = false };
        Drive(UseRun(), w);
        CollectionAssert.AreEqual(new[] { "use-door pc" }, w.Log, "the 2 action points could not be paid");
    }

    [TestMethod]
    public void ADoorFromFarIsApproachedWithinTwoCellsThenOpened()
    {
        var w = new World { Npc = new(16, 10) }; w.DoorFake = new(w.Log);
        Drive(UseRun(), w);
        Assert.AreEqual("door-run AnimateDoorOpen by pc", w.Log[^1]);
        Assert.IsTrue(Math.Max(Math.Abs(w.At.X - 16), Math.Abs(w.At.Y - 10)) <= 2);
    }

    [TestMethod]
    public void TheDoorWaitsUntilTheHeroStandsSettled()
    {
        var w = new World { Npc = new(11, 10), Settled = false }; w.DoorFake = new(w.Log);
        var step = AiExecutorRules.StepHeroWalk(UseRun(), w);
        Assert.IsFalse(step.Ended);
        Assert.IsTrue(step.DelayMs > 0, "the run waits");
        Assert.AreEqual(0, w.Log.Count);
        w.Settled = true;
        var (_, _) = Drive(step.Run!, w);
        Assert.AreEqual("door-run AnimateDoorOpen by pc", w.Log[^1]);
    }

    [TestMethod]
    public void TheDoorGoalsAreSteppedByTheHeroStepper()
    {
        foreach (var goal in new[] { GoalType.OpenDoor, GoalType.AttemptOpenDoor, GoalType.CloseDoor, GoalType.AttemptCloseDoor })
            Assert.IsTrue(AiExecutorRules.IsHeroWalkGoal(goal), goal.ToString());
    }

    // Ledger R6303: a Shift use whose first step is a window. The hero starts on 10,10; the window is the step to 11,10.
    private static (AiGoalStepResult Last, World World) UseThroughWindow(World w, GoalType goal = GoalType.UseObject)
    {
        w.Windows.Add(new(11, 10));
        w.ApproachesAtRange = true;
        return (Drive(new GoalRun("pc", default, new GoalFrame(goal, Npc)) { Flags = GoalRunFlags.NoWalk }, w).Last, w);
    }

    [TestMethod]
    [DataRow(14, 2, "step 11,10|step 12,10|use npc:1", 0, DisplayName = "in reach with a step left: the refusal tests the range")]
    [DataRow(13, 1, "step 11,10|step 12,10|use npc:1", 0, DisplayName = "the way ends on the armed tile: an arrival")]
    [DataRow(16, 2, "step 11,10|step 12,10", 1, DisplayName = "out of reach: refused as on any step")]
    public void AShiftUseThatJumpsAWindowTestsItsReachBehindTheArmedTile(int target, int range, string log, int guard)
    {
        foreach (var goal in new[] { GoalType.UseObject, GoalType.UseContainer })
        {
            var (last, w) = UseThroughWindow(new World { Npc = new(target, 10), Range = range, WindowJumpEndsOrder = true }, goal);
            Assert.AreEqual(log, string.Join("|", w.Log), $"{goal}");
            Assert.AreEqual((AiRunEnd.EndStep, guard), (last.End, w.GuardEnds), $"{goal}");
            Assert.AreEqual(guard > 0, last.Reason == AiExecutorReason.NoWalkStep, $"{goal}");
        }
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AWindowThatEndsTheWayEndsTheOrderUnderOriginalOnly(bool original)
    {
        var (last, w) = UseThroughWindow(new World { Npc = new(12, 10), Range = 1, WindowJumpEndsOrder = original });
        CollectionAssert.AreEqual(original ? new[] { "step 11,10" } : ["step 11,10", "use " + Npc], w.Log);
        Assert.AreEqual((AiRunEnd.EndStep, 0, original), (last.End, w.GuardEnds, last.Reason == AiExecutorReason.NoWalkStep), "the turn stays");
    }

    [TestMethod]
    public void AShiftUseWithAReachOfTwoTilesPlansItsWayNextToTheTarget()
    {
        // The window is two tiles from the target, so a way that ended in reach would end on it; the original's goes on to the tile beside the target.
        var (_, w) = UseThroughWindow(new World { Npc = new(13, 10), Range = 2, WindowJumpEndsOrder = true });
        CollectionAssert.AreEqual(new[] { "step 11,10", "step 12,10", "use " + Npc }, w.Log);
        var (_, none) = UseThroughWindow(new World { Npc = new(14, 10), Range = 2, NoApproachWithin = 1, WindowJumpEndsOrder = true });
        CollectionAssert.AreEqual(new[] { 1, 2 }, none.ApproachRanges, "no tile beside it: one within the reach");
        var plain = new World { Npc = new(14, 10), Range = 2 };
        _ = Drive(new GoalRun("pc", default, new GoalFrame(GoalType.UseObject, Npc)), plain);
        CollectionAssert.AreEqual(new[] { 2 }, plain.ApproachRanges, "without Shift nothing changes");
    }

    [TestMethod]
    public void ATargetBehindAWallIsNotInReachOfTheArmedTile()
    {
        var (last, w) = UseThroughWindow(new World { Npc = new(14, 10), Range = 2, Walled = true, WindowJumpEndsOrder = true });
        CollectionAssert.AreEqual(new[] { "step 11,10", "step 12,10" }, w.Log);
        Assert.AreEqual((AiExecutorReason.NoWalkStep, 1), (last.Reason, w.GuardEnds));
    }

    [TestMethod]
    public void ASecondWindowBehindTheArmedTileIsJumpedToo()
    {
        var w = new World { Npc = new(15, 10), Range = 1 };
        w.Windows.Add(new(13, 10));
        CollectionAssert.AreEqual(new[] { "step 11,10", "step 12,10", "step 13,10", "step 14,10", "use " + Npc }, UseThroughWindow(w).World.Log);
    }

    [TestMethod]
    [DataRow(13, false, true)]
    [DataRow(15, false, false)]
    [DataRow(13, true, false)]
    public void AnArmedTileThatIsRefusedTestsTheReachFromTheFarSideOfTheWindow(int target, bool unpaid, bool acts)
    {
        var (last, w) = UseThroughWindow(new World { Npc = new(target, 10), Range = 2, RefusedCell = new(12, 10), Unpaid = unpaid, WindowJumpEndsOrder = true });
        Assert.AreEqual((new CellCoord(11, 10), acts), (w.At, w.Log.Contains("use " + Npc)));
        Assert.AreEqual((AiRunEnd.EndStep, acts || unpaid ? 0 : 1), (last.End, w.GuardEnds), "an unpaid tile ends the run without a test");
    }

    [TestMethod]
    [DataRow(GoalType.UseObject, 2)]
    [DataRow(GoalType.UseContainer, 1)]
    public void AUseWithAWallBetweenWalksToAClearCellFirst(GoalType goal, int range)
    {
        // The target is in range at once, but a wall stands on the first step toward it (0x425130, ledger R6350).
        var w = new World { Npc = new(11, 10), Range = range, WalledFrom = { new(10, 10) }, Approach = new(11, 11) };
        Drive(UseRun(goal), w);
        CollectionAssert.AreEqual(new[] { "step 11,11", "use " + Npc }, w.Log);
    }

    [TestMethod]
    public void AUseWithAWallBetweenAndNoClearCellEndsWithoutTheUse()
    {
        var w = new World { Npc = new(11, 10), Range = 1, Walled = true, NoApproach = true };
        Drive(UseRun(GoalType.UseContainer), w);
        Assert.AreEqual(0, w.Log.Count, string.Join(" ", w.Log));
    }

    [TestMethod]
    public void AnOrderWithAWallAllRoundTheTargetEndsBesideItAndATalkBeginsOnTheNextClick()
    {
        var w = new World { Npc = new(15, 10), Range = 1, Walled = true };
        Drive(UseRun(GoalType.UseContainer), w);
        CollectionAssert.AreEqual(new[] { "step 11,10", "step 12,10", "step 13,10", "step 14,10" }, w.Log);
        w = new World { Npc = new(15, 10), Walled = true };
        Drive(Run(), w);
        Assert.AreEqual((new CellCoord(14, 10), false), (w.At, w.Log.Contains("dialog " + Npc)));
        Drive(Run(), w);
        Assert.AreEqual("dialog " + Npc, w.Log[^1]);
    }

    [TestMethod]
    public void AnApproachThatArrivesBehindAWallGoesOnToAClearCell()
    {
        var w = new World { Npc = new(13, 10), Range = 1, WalledFrom = { new(12, 10) } };
        var run = UseRun(GoalType.UseContainer);
        while (w.At != new CellCoord(12, 10)) run = AiExecutorRules.StepHeroWalk(run, w).Run!;
        w.Approach = new(12, 11);
        Drive(run, w);
        CollectionAssert.AreEqual(new[] { "step 11,10", "step 12,10", "step 12,11", "use " + Npc }, w.Log);
    }

    [TestMethod]
    public void TheOrderBehindAWindowWaitsForTheEndOfTheTile()
    {
        var w = new World { Npc = new(13, 10), Range = 1 };
        w.Windows.Add(new(11, 10));
        var run = new GoalRun("pc", default, new GoalFrame(GoalType.UseObject, Npc)) { Flags = GoalRunFlags.NoWalk };
        while (w.At != new CellCoord(12, 10)) run = AiExecutorRules.StepHeroWalk(run, w).Run!;
        w.Settled = false;
        for (var i = 0; i < 3; i++) run = AiExecutorRules.StepHeroWalk(run, w).Run!;
        Assert.IsFalse(w.Log.Contains("use " + Npc));
        w.Settled = true;
        _ = Drive(run, w);
        Assert.IsTrue(w.Log.Contains("use " + Npc));
    }
}
