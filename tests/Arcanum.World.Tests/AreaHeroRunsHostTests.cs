using Arcanum.Data.Magic;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-DEV-146 (MIG13 S10b, goal-table.md §3.5, GT14): the hero's walk as a run of the goal table (goal 3, or 4 for a runner; owner pc) over a session and a fake body. The walk starter's gate, the
/// retarget in place, the level-3 interrupt and its end node (which stops the route). ARC-DEV-149 (S10b-2b): the table's walk nodes over the hero ports: the plan, the turn before the first step, the steps one
/// at a time and the plan again after each segment, a refused step, the no-path wait, a far goal the route follower takes. No original data.
/// </summary>
[TestClass]
public sealed class AreaHeroRunsHostTests
{
    private static readonly CellCoord Goal = new(110, 100), Other = new(120, 90);

    internal sealed class Feet : IAreaHeroRunsViewer
    {
        public bool May = true;
        public CellCoord? Following;
        public readonly List<(CellCoord Destination, string Why)> Stops = [];
        public bool MayStart() => May;
        public int StunEnds, Centres;
        public void HeroCentres() => Centres++;
        public void HeroStunEnds() => StunEnds++;
        // ARC-COMBAT-1741: how many more steps the stun nodes play before the stun ends (0: no stunned ART, the stun ends at its first step).
        public int StunPlays, StunSteps;
        public SessionGoalStepAnswer? StepHeroStun(GoalRun run) { StunSteps++; return StunPlays-- > 0 ? SessionGoalStepAnswer.After(100) : null; }
        public bool LosesStun;
        public bool HeroLosesStun() => LosesStun;
        public bool Forced, FellDown, StandsUp;
        public void HeroFalls(bool on) => Forced = on;
        public bool HeroFellDown => FellDown;
        public bool HeroStandsUp => StandsUp;
        public bool MayWait = true;
        public bool HeroStateMayWait(bool getUp) => MayWait;
        public HeroOrderRise Rises;
        public HeroOrderRise HeroRisesForOrder() => Rises;
        public int DyingEnds;
        public void HeroDyingEnded() => DyingEnds++;
        public bool Walking(CellCoord destination) => Following == destination;
        public void StopWalking(CellCoord destination, string why) { if (Following == destination) { Following = null; Stops.Add((destination, why)); } }
        public int Facing = 5;
        public bool Holds = true;
        public readonly List<int> Shown = [];
        public readonly List<int> Snaps = [];
        public int HeroFacing => Facing;
        public bool TurnHolds => Holds;
        public bool Fast;
        public bool FastTurnBased => Fast;
        public void ShowFacing(int rotation) { Facing = rotation; Shown.Add(rotation); }
        public void SnapFacing(int rotation) { Facing = rotation; Snaps.Add(rotation); }

        // ARC-DEV-149: the fake body walks the table's steps at once (its tile is the cell its step enters) and costs StepMs for each.
        public CellCoord Tile = new(100, 100);
        public int Encumbrance = 0, StepMs = 100;
        public bool Down, Settled = true, Round, Far, NoPath, Refuse, LastBlocked, StraightFirst;
        public readonly List<(CellCoord From, CellCoord Next)> Steps = [];
        public readonly List<(CellCoord Destination, bool Straight)> Plans = [];
        public bool RouteRefuses;
        public bool? RanAtRoute;
        public int IdleRestarts;
        public void IdleRestart(GoalHandle ending) => IdleRestarts++;
        public CellCoord? HeroTile => Tile;
        public int HeroEncumbrance => Encumbrance;
        // ARC-WORLD-5393: the gait of the body as the walk gives it, and of each step it took.
        public bool Tired;
        public bool? BodyRuns;
        public readonly List<bool> Ran = [];
        public bool HeroOutOfFatigue => Tired;
        public void WalkGait(bool running) => BodyRuns = running;
        public bool HeroDown => Down;
        public bool HeroSettled => Settled;
        public bool InRound => Round;

        public AiHeroPlan PlanWalk(CellCoord destination, bool running, bool straight)
        {
            Plans.Add((destination, straight));
            if (Far) return new(AiHeroPlanOutcome.Far);
            if (NoPath) return new(AiHeroPlanOutcome.NoPath);
            var cells = new List<CellCoord>();
            for (var at = Tile; at != destination;) cells.Add(at = new(at.X + Math.Sign(destination.X - at.X), at.Y + Math.Sign(destination.Y - at.Y)));
            return new(AiHeroPlanOutcome.Found, [.. cells], straight || StraightFirst);
        }

        public AiStepBlock StepBlocked(CellCoord from, CellCoord next, bool lastOfSegment) => LastBlocked && lastOfSegment ? AiStepBlock.Occupied : AiStepBlock.Clear;

        public int BeginStep(CellCoord from, CellCoord next, bool running)
        {
            if (Refuse) return 0;
            Steps.Add((from, next)); Ran.Add(running);
            if (Queue) Pending = (Tile, next); else Tile = next;
            return StepMs;
        }

        // ARC-COMBAT-5524: a step taken at once is a step of the fake body too.
        public bool StepAtOnce(CellCoord from, CellCoord next, bool untested, bool straight) => BeginStep(from, next, running: false) > 0;

        // ARC-DEV-163: Queue holds a given step until the test begins it (the body takes it at the end of the step under way).
        public bool Queue;
        public (CellCoord From, CellCoord To)? Pending;
        public bool StepPending(CellCoord from, CellCoord to) => Pending is { } p && p.From == from && p.To == to;

        public bool FollowRoute(CellCoord destination)
        {
            if (RouteRefuses) return false;
            Following = destination; RanAtRoute = BodyRuns;
            return true;
        }

        // ARC-DEV-169: the talk target "npc:1" stands at Npc; the dialog is asked for through OpenDialog.
        public CellCoord Npc = new(130, 100);
        public bool NpcGone;
        public readonly List<string> Dialogs = [];
        public AiHeroTarget? ObjectTarget(string target) => NpcGone ? null : new(Npc, UseRange: 2);
        public bool ApproachOnTarget;
        public CellCoord? ItemTileApproach(CellCoord tile, int range) => new(tile.X - 1, tile.Y);
        public CellCoord? ApproachTile(string target, int range) => ApproachOnTarget && range == 0 ? Npc : new(Npc.X - 1, Npc.Y);
        public void OpenDialog(string target) => Dialogs.Add(target);
        public readonly List<string> Uses = [];
        public bool UsePaid = true;
        public readonly List<string> UseCharges = [];
        public bool ChargeUse(string target) { UseCharges.Add(target); return UsePaid; }
        public void UseObject(string target) => Uses.Add(target);
        public readonly List<string> Pickups = [];
        public void PickUpObject(string target) => Pickups.Add(target);

        // ARC-DEV-181: the attack target "atk:npc:1" stands at Npc; in reach when the hero is within AttackReach of it.
        public int AttackReach = 1;
        public readonly List<string> Attacks = [];
        public AiHeroAttackTarget? AttackTarget(string target) => NpcGone ? null : new(Npc);
        public bool AttackPossible(string target) => true;
        public bool InAttackReach(string target) => AiExecutorRules.Distance(Tile, Npc) <= AttackReach;
        public CellCoord? AttackApproachTile(string target) => new(Npc.X - 1, Npc.Y);
        public AiAttackSwing? HeroBeginAttack(string target) { Attacks.Add("swing"); return new(300, 200); }
        public void HeroAttackHit(string target) => Attacks.Add("hit");
        public void AttackEnds(string target, AiExecutorReason reason) => Attacks.Add("ends " + reason);
        // ARC-COMBAT-2736: the Shift use, loot or pickup out of reach ended at its first step.
        public readonly List<(GoalType Goal, string Target)> NoWalkEnds = [];
        public int TurnEnds;
        public void EndHeroTurn() => TurnEnds++;
        public void HeroClickNoWalkEnds(GoalType goal, string target) => NoWalkEnds.Add((goal, target));
        // ARC-DEV-182: the throw goal 37 (animation: begin at once, action frame 300 ms, rest 200 ms).
        public readonly List<string> Throws = [];
        public AiAttackSwing? HeroBeginThrow(string item, CellCoord tile) { Throws.Add($"begin {item} {tile.X},{tile.Y}"); return new(300, 200); }
        public bool HeroThrowItem(string item, CellCoord tile) { Throws.Add("throw"); return true; }
        public void HeroThrowEnds(string item, AiExecutorReason reason) => Throws.Add("ends " + reason);
        // ARC-DEV-183: the casting goals (a play with the action frame at 300 ms and 200 ms of rest).
        public readonly List<string> Casts = [];
        public AiCastGoalStart HeroStartCast(int run) { Casts.Add("start " + run); return AiCastGoalStart.Started; }
        public AiCastSwing HeroBeginCast(int run) { Casts.Add("begin"); return new(true, 300, 200) { EyeCandy = CastEyeCandy }; }
        public GoalEyeCandy? CastEyeCandy;
        public bool HeroCastActionFrame(int run) { Casts.Add("release"); return true; }
        public void HeroCastEnds(int run, HeroCastEnd how) => Casts.Add("ends " + how);
        public void HeroCastInterrupted(int run, string why) => Casts.Add("interrupted " + why);
        // ARC-DEV-184: the pick pocket goals (the victim "pp:npc:1" stands at Npc).
        public readonly List<string> Skills = [];
        public bool HeroFaceSkill(string target) { Skills.Add("face"); return true; }
        public void HeroPickPocket(string target, string item, bool plant) => Skills.Add($"attempt {item} plant={plant}");
        public void HeroPickLock(string target, string item) => Skills.Add($"pick {item}");
    }

    private sealed class Fixture : IDisposable
    {
        public GameSessionOwner Session { get; }
        public Feet Feet { get; } = new();
        public AreaHeroRunsHost Host { get; }
        public FrameStep Step { get; }

        // ARC-DEV-290: a fixture over a given session (a loaded one, or one with a hero, which a save of the hero's runs needs).
        public Fixture(GameSessionOwner? session = null)
        {
            Session = session ?? ConversationSessionFixture.Create();
            Host = new AreaHeroRunsHost(Session, Feet);
            Step = new FrameStep(Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null), null, null, null, null, null, () => Host) };
        }

        public void Run(long ms) { for (long t = 0; t < ms; t += 20) Step.AdvanceHost(20); }
        public GoalRun Walk => Session.QueryGoals().RunsOf(AreaHeroRunsHost.Hero).Single();
        public void Dispose() => Session.Dispose();
    }

    [TestMethod]
    public void AHeroWhoSlipsFallsWithHisWalkOverAlsoWhenItIsNotHisTurn()
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        f.Host.Walk(new CellCoord(105, 100), false);
        f.Feet.May = false;
        Assert.IsTrue(f.Host.FallFromSlip());
        Assert.AreEqual(GoalType.KnockDown, f.Walk.Bottom.Goal, "the walk's run is over");
        Assert.IsFalse(f.Host.FallFromSlip(), "one who falls does not fall again");
    }

    // ARC-WORLD-4875 (run flag 0x80000 of 0x4305D0): the town travel's follow is a flag of the hero's walk run: set by the town route, absent on an ordinary walk, kept by a save, gone with the run.
    [TestMethod]
    public void TheTownTravelFollowIsAFlagOfTheWalkRunAndGoesWithIt()
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        Assert.IsFalse(f.Host.MarkTravelFollow(), "no walk run, nothing to mark");
        f.Host.Walk(new CellCoord(105, 100), false);
        Assert.IsFalse(f.Host.TravelFollowing, "an ordinary walk does not follow");
        Assert.IsTrue(f.Host.MarkTravelFollow());
        Assert.IsTrue(f.Host.TravelFollowing && AreaHeroRunsHost.TravelFollows(f.Session));
        using var g = new Fixture(ConversationSessionFixture.SaveAndLoad(f.Session));
        Assert.IsTrue(g.Host.TravelFollowing, "the loaded walk run keeps the follow");
        Assert.IsTrue(g.Host.EndHeldWalk("test"));
        Assert.IsFalse(g.Host.TravelFollowing, "the follow ends with the run");
        f.Host.Walk(new CellCoord(105, 101), true);
        Assert.IsTrue(f.Host.TravelFollowing, "a click that retargets the walk run in place keeps the run and its flag (the original reuses the run)");
        f.Host.EndHeldWalk("test");
        Assert.IsFalse(f.Host.TravelFollowing, "the follow ends with the run");
        f.Host.Walk(new CellCoord(105, 102), false);
        Assert.IsFalse(f.Host.TravelFollowing, "a new walk after the ended one starts without the flag");
    }

    // ARC-DEV-290 (MIG14 S9a): the hero's walk saved in its step. The save writes it with its replan flag; the body's step under way is not saved, and the loaded walk plans again from wherever the loaded
    // hero stands. Here the hero stands on the cell the step left (the hard case: the step goal alone would find the hero behind its last step and end the walk); the cell the session wrote at the step's start
    // (its target) plans from there the same way.
    [TestMethod]
    public void AWalkSavedInItsStepPlansAgainFromTheSavedCellAfterTheLoadAndArrives()
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        var destination = new CellCoord(105, 100);
        f.Host.Walk(destination, false);
        f.Run(150);
        Assert.IsTrue(f.Feet.Steps.Count is >= 1 and < 5, "the walk is under way: " + f.Feet.Steps.Count);
        var left = f.Feet.Steps[^1].From;
        using var g = new Fixture(ConversationSessionFixture.SaveAndLoad(f.Session));
        g.Feet.Tile = left;
        Assert.IsTrue(g.Walk.PathFlags.HasFlag(GoalPathFlags.Replan));
        g.Run(3000);
        Assert.AreEqual(0, g.Session.QueryGoals().InUseCount, "the loaded walk arrived");
        Assert.AreEqual(destination, g.Feet.Tile);
        Assert.AreEqual(left, g.Feet.Steps[0].From, "it walked on from the cell the hero was saved on");
        Assert.AreEqual(1, g.Feet.Plans.Count, "one plan from there");
        Assert.AreEqual(0, g.Host.RouteEnds);
    }

    // ARC-RENDER-5593 (ledger WO4, WO7): the end nodes that write the hero's pixel offset 0, 0.
    [TestMethod]
    public void AWalkThatArrivesOrIsInterruptedCentresTheHero()
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        f.Host.Walk(new CellCoord(102, 100), false);
        f.Run(3000);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount, "it arrived");
        Assert.IsTrue(f.Feet.Centres > 0);
        f.Host.Walk(new CellCoord(110, 100), false);
        f.Run(150);
        var before = f.Feet.Centres;
        f.Host.EndHeldWalk("test");
        Assert.AreEqual(before + 1, f.Feet.Centres);
    }

    [TestMethod]
    public void AStunAndAGetUpCentreTheHeroAtTheirEndAndAKnockDownAndATurnDoNot()
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        int Ended(GoalType goal)
        {
            var before = f.Feet.Centres;
            Assert.IsTrue(f.Session.StartGoal(new GoalStartRequest(AreaHeroRunsHost.Hero, GoalStarters.GenericStartsAnyway, new GoalFrame(goal) { Rotation = f.Feet.Facing }), new HeroPorts()).Started);
            f.Run(1000);
            Assert.AreEqual(0, f.Session.QueryGoals().InUseCount, goal + " ended");
            return f.Feet.Centres - before;
        }
        f.Feet.StunPlays = 2;
        Assert.AreEqual(1, Ended(GoalType.AnimateStunned));
        f.Feet.FellDown = true;
        Assert.AreEqual(0, Ended(GoalType.KnockDown));
        f.Feet.StandsUp = true;
        Assert.AreEqual(1, Ended(GoalType.GetUp));
        Assert.AreEqual(0, Ended(GoalType.Rotate));
    }

    [TestMethod]
    public void AKnockDownSavedBeforeTheHeroLiesForcesTheFallAgainAfterTheLoadAndEndsWhenItLies()
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        Assert.IsTrue(f.Session.StartGoal(new GoalStartRequest(AreaHeroRunsHost.Hero, GoalStarters.GenericStartsAnyway, new GoalFrame(GoalType.KnockDown)), new HeroPorts()).Started);
        f.Run(60);
        Assert.IsTrue(f.Feet.Forced, "the fall plays");
        using var g = new Fixture(ConversationSessionFixture.SaveAndLoad(f.Session));
        Assert.IsNotNull(g.Host.DownRun);
        g.Run(60);
        Assert.IsTrue(g.Feet.Forced, "the loaded knock-down forces the fall on the loaded hero");
        g.Feet.FellDown = true;
        g.Run(120);
        Assert.IsNull(g.Host.DownRun, "it ends when the hero lies");
        Assert.IsFalse(g.Feet.Forced);
    }

    private sealed class HeroPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    [TestMethod]
    public void AFarWalkSavedWhileTheRouteFollowsItHandsItsGoalToTheRouteAgainAfterTheLoad()
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        f.Feet.Far = true;
        var far = new CellCoord(180, 100);
        f.Host.Walk(far, false);
        f.Run(200);
        Assert.AreEqual(far, f.Feet.Following);
        using var g = new Fixture(ConversationSessionFixture.SaveAndLoad(f.Session));
        g.Feet.Far = true;
        g.Run(200);
        Assert.AreEqual(far, g.Feet.Following, "the loaded walk handed its goal to the new route");
        Assert.AreEqual(1, g.Session.QueryGoals().InUseCount, "and lives while it follows");
    }

    [TestMethod]
    public void ATurnSavedHalfwayTurnsOnToItsTargetAfterTheLoad()
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        f.Feet.Facing = 5;
        Assert.IsTrue(f.Host.Turn(1));
        f.Run(40);
        Assert.IsTrue(f.Feet.Shown.Count >= 1 && f.Feet.Facing != 1, "the turn is halfway: " + f.Feet.Facing);
        using var g = new Fixture(ConversationSessionFixture.SaveAndLoad(f.Session));
        g.Feet.Facing = f.Feet.Facing;
        g.Run(500);
        Assert.AreEqual(1, g.Feet.Facing);
        Assert.AreEqual(0, g.Session.QueryGoals().InUseCount);
    }

    // ---- ARC-DEV-311 (WM108, WM124, GS14): the town route is one run of goal-3 walks, bottom = the last waypoint ----

    private static readonly CellCoord Wp0 = new(103, 100), Wp1 = new(103, 103), Wp2 = new(106, 103);

    // The walk goals of the run, bottom first (a segment under way has its goal 5 or a turn above them).
    private static CellCoord[] Waypoints(GoalRun run) => [.. run.Frames.Where(x => x.Goal == GoalType.MoveToTile).Select(x => x.Tile!.Value)];

    private static void Route(Fixture f, bool run = false, params CellCoord[] rest)
    {
        Assert.AreEqual(HeroWalkRunResult.Started, f.Host.Walk(Wp0, run));
        foreach (var tile in rest) Assert.AreEqual(HeroWalkAppendResult.Appended, f.Host.AppendWalk(tile));
    }

    [TestMethod]
    public void AppendedWaypointsStackInOneRunBottomFirstAndTheSameBottomTileOrNoRunAppendsNothing()
    {
        using var f = new Fixture();
        Assert.AreEqual(HeroWalkAppendResult.NoRun, f.Host.AppendWalk(Wp1), "no walk run to append to");
        Route(f, false, Wp1, Wp2);
        var run = f.Walk;
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount, "one run for the whole route");
        CollectionAssert.AreEqual(new[] { Wp2, Wp1, Wp0 }, run.Frames.Select(x => x.Tile!.Value).ToArray(), "bottom first: the last waypoint; the top plays now");
        Assert.AreEqual(Wp2, f.Host.WalkDestination, "the run's destination is the last waypoint");
        Assert.AreEqual(HeroWalkAppendResult.Same, f.Host.AppendWalk(Wp2), "the bottom already goes there: nothing");
        Assert.AreEqual(3, f.Walk.Depth);
        f.Feet.May = false;
        Assert.AreEqual(HeroWalkAppendResult.Refused, f.Host.AppendWalk(Wp1), "the movement gate stands before the append");
    }

    [TestMethod]
    public void ARouteRunWalksTheWaypointsInOrderEachPlannedFromWhereTheHeroStandsAndEndsOnTheLast()
    {
        using var f = new Fixture();
        Route(f, false, Wp1, Wp2);
        f.Run(30_000);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
        Assert.AreEqual(Wp2, f.Feet.Tile);
        CollectionAssert.AreEqual(new[] { Wp0, Wp1, Wp2 }, f.Feet.Plans.Select(x => x.Destination).ToArray(), "a plan per leg, each to the leg's own tile");
        var visited = f.Feet.Steps.Select(x => x.Next).ToList();
        Assert.IsTrue(visited.Contains(Wp0) && visited.Contains(Wp1) && visited.IndexOf(Wp0) < visited.IndexOf(Wp1), "the first waypoint is reached before the second");
        Assert.AreEqual(0, f.Feet.Stops.Count, "a run that ended itself asks nothing of the route");
    }

    [TestMethod]
    public void AGroundClickDuringTheRouteOverwritesOnlyTheLastWaypointSoTheRouteGoesOnAndEndsOnTheClick()
    {
        using var f = new Fixture();
        Route(f, false, Wp1, Wp2);
        f.Run(150);
        var handle = f.Walk.Handle;
        var click = new CellCoord(100, 106);
        Assert.AreEqual(HeroWalkRunResult.Retargeted, f.Host.Walk(click, false));
        Assert.AreEqual(handle, f.Walk.Handle, "the same run");
        CollectionAssert.AreEqual(new[] { click, Wp1, Wp0 }, Waypoints(f.Walk), "only the bottom walk changed; the waypoints above it stay");
        Assert.IsTrue(f.Walk.PathFlags.HasFlag(GoalPathFlags.Replan));
        f.Run(30_000);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
        Assert.AreEqual(click, f.Feet.Tile, "the hero ended on the clicked tile");
        Assert.IsTrue(f.Feet.Plans.Any(x => x.Destination == Wp1), "and walked to the second waypoint on the way");
    }

    [TestMethod]
    public void ASecondTravelOverwritesTheBottomWithItsFirstWaypointAndAppendsTheRestSoTheRouteDoubles()
    {
        using var f = new Fixture();
        Route(f, false, Wp1, Wp2);
        f.Run(150);
        Assert.AreEqual(HeroWalkRunResult.Retargeted, f.Host.Walk(Wp0, false), "the bottom (the last waypoint) becomes waypoint 0");
        Assert.AreEqual(HeroWalkAppendResult.Same, f.Host.AppendWalk(Wp0));
        Assert.AreEqual(HeroWalkAppendResult.Appended, f.Host.AppendWalk(Wp1));
        Assert.AreEqual(HeroWalkAppendResult.Appended, f.Host.AppendWalk(Wp2));
        CollectionAssert.AreEqual(new[] { Wp2, Wp1, Wp0, Wp1, Wp0 }, Waypoints(f.Walk));
    }

    [TestMethod]
    public void AFailedLegEndsTheWholeRouteAndTheQueuedWaypointsAreDropped()
    {
        using var f = new Fixture();
        f.Feet.Refuse = true;
        Route(f, false, Wp1, Wp2);
        f.Run(200);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount, "the refused step ends the run, all three waypoints with it");
        Assert.AreEqual(new CellCoord(100, 100), f.Feet.Tile);

        using var g = new Fixture();
        g.Feet.NoPath = true;
        g.Feet.Round = true;
        Route(g, false, Wp1);
        g.Run(200);
        Assert.AreEqual(0, g.Session.QueryGoals().InUseCount, "no path in a round ends the run at once");
        Assert.AreEqual(1, g.Feet.Plans.Count, "the next waypoint does not get its own try");
    }

    [TestMethod]
    public void ALevelThreeInterruptEndsTheWholeRouteRun()
    {
        using var f = new Fixture();
        Route(f, false, Wp1, Wp2);
        f.Run(150);
        Assert.IsTrue(f.Host.Interrupt(GoalInterruptRules.OrdinaryActions, "ROUTE_STOPPED_BY_RIGHT_RELEASE"));
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
        var at = f.Feet.Tile;
        f.Run(5000);
        Assert.AreEqual(at, f.Feet.Tile, "no waypoint is walked after the interrupt");
    }

    [TestMethod]
    public void TheEndOfARouteRunStopsTheRouteFollowerOnTheLegItHoldsNotOnTheLastWaypoint()
    {
        using var f = new Fixture();
        f.Feet.Far = true;
        var far = new CellCoord(180, 100);
        Route(f, false, far);
        f.Run(200);
        Assert.AreEqual(Wp0, f.Feet.Following, "the route follower took the first leg, the top walk");
        Assert.IsTrue(f.Host.Interrupt(GoalInterruptRules.OrdinaryActions, "ROUTE_STOPPED_BY_RIGHT_RELEASE"));
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
        Assert.AreEqual((Wp0, "ROUTE_STOPPED_BY_RIGHT_RELEASE"), f.Feet.Stops.Single(), "the leg under way, not the bottom waypoint");
        Assert.IsNull(f.Feet.Following);
    }

    [TestMethod]
    public void ARunnersFirstWaypointKeepsItsGaitForTheQueuedWalksAndTheEighthWaypointIsRefused()
    {
        using var f = new Fixture();
        Assert.AreEqual(HeroWalkRunResult.Started, f.Host.Walk(Wp0, true));
        Assert.AreEqual(HeroWalkAppendResult.Appended, f.Host.AppendWalk(Wp1), "the finder takes a run of goal 4 for goal 3 (aliases)");
        Assert.IsTrue(f.Walk.Flags.HasFlag(GoalRunFlags.Running), "the gait is the run's");
        Assert.AreEqual(GoalType.MoveToTile, f.Walk.Bottom.Goal);
        for (var i = 0; i < 5; i++) Assert.AreEqual(HeroWalkAppendResult.Appended, f.Host.AppendWalk(new CellCoord(110 + i, 100)));
        Assert.AreEqual(7, f.Walk.Depth);
        Assert.AreEqual(HeroWalkAppendResult.StackFull, f.Host.AppendWalk(new CellCoord(120, 100)), "one place stays free for the step or a door");
        Assert.AreEqual(7, f.Walk.Depth);
        f.Run(500);
        Assert.IsTrue(f.Feet.Steps.Count > 0, "the full route walks");
    }

    [TestMethod]
    public void ARouteRunSavedOnItsFirstLegWalksTheRestOfTheWaypointsAfterTheLoad()
    {
        // ARC-DEV-290 with ARC-DEV-311: the town route is one walk run of stacked goal-3 frames; the loaded run plans its current leg again from where the hero stands and goes on to the last waypoint.
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        Route(f, false, Wp1, Wp2);
        f.Run(150);
        Assert.IsTrue(f.Feet.Steps.Count >= 1);
        using var g = new Fixture(ConversationSessionFixture.SaveAndLoad(f.Session));
        g.Feet.Tile = f.Feet.Tile;
        CollectionAssert.AreEqual(Waypoints(f.Walk), Waypoints(g.Walk), "the saved route keeps its waypoints");
        g.Run(30_000);
        Assert.AreEqual(0, g.Session.QueryGoals().InUseCount);
        Assert.AreEqual(Wp2, g.Feet.Tile);
        Assert.IsTrue(g.Feet.Plans.Any(x => x.Destination == Wp1), "the loaded route walked to the second waypoint on the way");
    }

    [TestMethod]
    public void AWalkStartsAGoalThreeRunOfThePcAtPriorityTwoAndARunnerStartsGoalFour()
    {
        using var f = new Fixture();
        Assert.AreEqual(HeroWalkRunResult.Started, f.Host.Walk(Goal, run: false));
        Assert.AreEqual(GoalType.MoveToTile, f.Walk.Bottom.Goal);
        Assert.AreEqual(Goal, f.Walk.Bottom.Tile);
        Assert.AreEqual("pc", f.Walk.Owner);
        Assert.AreEqual(2, f.Host.HighestPriority, "the table walks: the run is a priority-2 goal while it is on the table");
        Assert.IsFalse(f.Walk.Flags.HasFlag(GoalRunFlags.Running));

        using var g = new Fixture();
        Assert.AreEqual(HeroWalkRunResult.Started, g.Host.Walk(Goal, run: true));
        Assert.AreEqual(GoalType.RunToTile, g.Walk.Bottom.Goal);
        Assert.IsTrue(g.Walk.Flags.HasFlag(GoalRunFlags.Running));
    }

    [TestMethod]
    public void ASecondClickRetargetsTheSameRunInPlaceAndTheSameTileChangesNothing()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        var handle = f.Walk.Handle;
        Assert.AreEqual(HeroWalkRunResult.Unchanged, f.Host.Walk(Goal, false));
        Assert.AreEqual(HeroWalkRunResult.Retargeted, f.Host.Walk(Other, false));
        Assert.AreEqual(handle, f.Walk.Handle, "the same run");
        Assert.AreEqual(Other, f.Walk.Bottom.Tile);
        Assert.IsTrue(f.Walk.PathFlags.HasFlag(GoalPathFlags.Replan));
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount);
        // A click with the other gait finds the same activity (goal 3 and 4 are aliases, GT3): retargeted too.
        Assert.AreEqual(HeroWalkRunResult.Retargeted, f.Host.Walk(Goal, true));
        Assert.AreEqual(handle, f.Walk.Handle);
    }

    // ARC-WORLD-5393 (0x433C80, VG6): a run click on a walk in progress turns the run flag on, on another tile and on the run's own.
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public void ARunClickOnAWalkingHeroTurnsItsRunFlagOnAlsoOnTheSameTile(bool sameTile, bool held)
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        f.Run(150);
        Assert.IsFalse(f.Host.WalkRunning);
        Assert.IsTrue(f.Feet.Ran.Count > 0 && f.Feet.Ran.All(r => !r));
        Assert.AreEqual(sameTile ? HeroWalkRunResult.Unchanged : HeroWalkRunResult.Retargeted, f.Host.Walk(sameTile ? Goal : Other, true, held));
        Assert.IsTrue(f.Walk.Flags.HasFlag(GoalRunFlags.Running));
        Assert.IsTrue(f.Host.WalkRunning);
        f.Feet.Ran.Clear();
        f.Run(300);
        Assert.IsTrue(f.Feet.Ran.Count > 0 && f.Feet.Ran.All(r => r), "every step after the click runs");
        Assert.AreEqual(true, f.Feet.BodyRuns, "the body follows the flag");
    }

    // 0x42EDC0 reads the run's own flag, whatever its goal: the way to a target takes nothing over from the hero's last walk. The use on a tile starts without the flag in the original (0x4355F0).
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheWayToATargetTakesTheGaitOfItsOwnRunNotOfTheLastWalk(bool runs)
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
            foreach (var (name, start, walksInOriginal) in new (string, Func<AreaHeroRunsHost, bool>, bool)[]
            {
                ("use", h => h.UseItem("item:1", "npc:1", runs, noWalk: false), false), ("use on a tile", h => h.UseItemOnTile("item:1", new(130, 100), runs), true), ("theft", h => h.PickPocket("npc:1", "item:1", false, runs), false),
                ("lock", h => h.PickLock("npc:1", "item:1", runs), false), ("body", h => h.Use("npc:1", container: true, runs), false),
            })
            {
                using var f = new Fixture();
                f.Session.SelectRules(mode);
                f.Host.Walk(Goal, !runs);
                f.Run(250);
                Assert.AreEqual(!runs, f.Feet.BodyRuns, "the last walk");
                f.Feet.Ran.Clear();
                Assert.IsTrue(start(f.Host), name);
                f.Run(400);
                var expected = runs && !(walksInOriginal && mode == RuleMode.Original);
                Assert.IsTrue(f.Feet.Ran.Count > 1 && f.Feet.Ran.All(r => r == expected), $"{name}, {mode}: {string.Join(",", f.Feet.Ran)}");
                Assert.AreEqual(expected, f.Feet.BodyRuns, $"the body, {name}, {mode}");
            }
    }

    // The route follower may take its first step before the goal is asked again.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheBodyHasTheGaitOfAFarWayBeforeTheRouteIsFollowed(bool runs)
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, !runs);
        f.Run(250);
        f.Feet.Far = true;
        Assert.IsTrue(f.Host.PickPocket("npc:1", "item:1", false, runs));
        f.Run(300);
        Assert.IsNotNull(f.Feet.Following, "the far way is followed");
        Assert.AreEqual(runs, f.Feet.RanAtRoute);
    }

    // ARC-WORLD-5393 (0x433640, VG4): a walk click on a running hero leaves the flag and the gait.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AWalkClickOnARunningHeroKeepsTheRunFlagAndTheGait(bool held)
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, true);
        f.Run(150);
        Assert.AreEqual(HeroWalkRunResult.Retargeted, f.Host.Walk(Other, false, held));
        Assert.IsTrue(f.Host.WalkRunning);
        f.Run(300);
        Assert.IsTrue(f.Feet.Ran.Count > 1 && f.Feet.Ran.All(r => r));
        Assert.AreEqual(true, f.Feet.BodyRuns);
    }

    // The stick of the gamepad changes the gait both ways within one run: the same handle, no end, and the steps after it have the new gait.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AStickThatWalksSlowsTheRunUnderWayWithoutAStop(bool sameTile)
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, true, held: true);
        f.Run(150);
        Assert.IsTrue(f.Host.WalkRunning);
        var handle = f.Walk.Handle;
        var tile = sameTile ? Goal : Other;
        f.Host.Walk(tile, false, held: true, slows: true);
        Assert.IsFalse(f.Host.WalkRunning);
        f.Feet.Ran.Clear();
        f.Run(300);
        Assert.IsTrue(f.Feet.Ran.Count > 1 && f.Feet.Ran.All(r => !r), "every step after it walks: " + string.Join(",", f.Feet.Ran));
        Assert.AreEqual(false, f.Feet.BodyRuns);
        f.Host.Walk(tile, true, held: true);
        f.Feet.Ran.Clear();
        f.Run(200);
        Assert.IsTrue(f.Feet.Ran.Count > 0 && f.Feet.Ran.All(r => r), "and runs again");
        Assert.AreEqual(handle, f.Walk.Handle);
        Assert.AreEqual(0, f.Feet.Stops.Count);
    }

    // Goal 4 has one node more than goal 3, its first.
    [TestMethod]
    [DataRow(GoalType.RunToTile, 1, 1)]
    [DataRow(GoalType.RunToTile, 6, 5)]
    [DataRow(GoalType.MoveToTile, 5, 5)]
    public void ASlowedRunIsAWalkAtTheSameNode(GoalType goal, int node, int then)
    {
        var run = new GoalRun("pc", default, new GoalFrame(goal, tile: Goal) { Node = node }, GoalRunFlags.Running | GoalRunFlags.Flight);
        var slowed = run.Slowed();
        Assert.AreEqual((GoalType.MoveToTile, then, GoalRunFlags.Flight), (slowed.Bottom.Goal, slowed.Bottom.Node, slowed.Flags));
        Assert.AreEqual(run.Bottom.Tile, slowed.Bottom.Tile);
        Assert.AreSame(slowed, slowed.Slowed());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AStickThatRunsObeysTheLoadAndTheFatigue(bool tired)
    {
        using var f = new Fixture();
        if (tired) f.Feet.Tired = true; else f.Feet.Encumbrance = 4;
        f.Host.Walk(Goal, true, held: true);
        f.Run(150);
        f.Host.Walk(Other, true, held: true);
        f.Run(300);
        Assert.IsTrue(f.Feet.Ran.Count > 1 && f.Feet.Ran.All(r => !r));
    }

    // ARC-WORLD-5393 (VG5, VG6, WM122): the three overloaded cases; the owner's rule for bugs of the original (2026-10-28) keeps them under Original and tests the load in Steamwoven.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    public void AnOverloadedHeroRunsAfterARetargetAFurtherWaypointAndALoadGainedOnTheWayUnderOriginalOnly(RuleMode mode, bool runs)
    {
        // A fresh run click of an overloaded hero walks in both settings (goal 4's first node).
        using var f = new Fixture();
        f.Session.SelectRules(mode);
        f.Feet.Encumbrance = 4;
        f.Host.Walk(Goal, true);
        Assert.IsFalse(f.Host.WalkRunning);
        f.Run(150);
        Assert.IsTrue(f.Feet.Ran.Count > 0 && f.Feet.Ran.All(r => !r));
        // The retarget by a run click.
        f.Host.Walk(Other, true);
        Assert.AreEqual(runs, f.Host.WalkRunning);
        f.Feet.Ran.Clear(); f.Run(300);
        Assert.IsTrue(f.Feet.Ran.Count > 0 && f.Feet.Ran.All(r => r == runs));

        // A further waypoint of an always-run hero.
        using var g = new Fixture();
        g.Session.SelectRules(mode);
        g.Feet.Encumbrance = 4;
        g.Host.Walk(Goal, true);
        Assert.AreEqual(HeroWalkAppendResult.Appended, g.Host.AppendWalk(Other, run: true));
        Assert.AreEqual(runs, g.Host.WalkRunning);

        // A load gained during a run, and dropped again.
        using var h = new Fixture();
        h.Session.SelectRules(mode);
        h.Host.Walk(Goal, true);
        h.Run(150);
        h.Feet.Ran.Clear(); h.Feet.Encumbrance = 4;
        Assert.AreEqual(runs, h.Host.WalkRunning);
        h.Run(300);
        Assert.IsTrue(h.Feet.Ran.Count > 0 && h.Feet.Ran.All(r => r == runs));
        Assert.AreEqual(runs, h.Feet.BodyRuns);
        h.Feet.Ran.Clear(); h.Feet.Encumbrance = 3; h.Run(200);
        Assert.IsTrue(h.Feet.Ran.Count > 0 && h.Feet.Ran.All(r => r), "the flag was never taken off by the load");
    }

    // ARC-WORLD-5393 (0x436AB0): an object run that starts overloaded has no run flag, so the body tests the load again, also after an earlier run under Original.
    [TestMethod]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    public void TheBodySkipsTheLoadTestOnlyForARunThatHasTheRunFlagUnderOriginal(RuleMode mode, bool skips)
    {
        using var f = new Fixture();
        f.Session.SelectRules(mode);
        Assert.IsFalse(f.Host.OverloadedRunRunsOn, "no run");
        f.Host.Walk(Goal, true);
        f.Feet.Encumbrance = 4;
        Assert.AreEqual(skips, f.Host.OverloadedRunRunsOn, "a load gained during the run");
        f.Host.UseItem("item:1", "npc:1", run: true, noWalk: false);
        Assert.IsNotNull(f.Host.ItemUseRun);
        Assert.IsFalse(f.Host.MainRunFlagged);
        Assert.IsFalse(f.Host.OverloadedRunRunsOn, "the item use started overloaded");
    }

    // ARC-WORLD-5393 (0x434030): a further waypoint turns the flag of a walking route on, on the bottom's own tile too; without the always-run rule it leaves the flag.
    [TestMethod]
    public void AFurtherWaypointOfARunnerTurnsTheRunFlagOnAlsoOnTheSameTile()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        Assert.AreEqual(HeroWalkAppendResult.Appended, f.Host.AppendWalk(Other));
        Assert.IsFalse(f.Host.WalkRunning);
        Assert.AreEqual(HeroWalkAppendResult.Same, f.Host.AppendWalk(Other, run: true));
        Assert.IsTrue(f.Host.WalkRunning);
    }

    // ARC-WORLD-5393 (0x42EDC0): a step that starts out of fatigue walks and takes the flag off, so a later walk click does not run again.
    [TestMethod]
    public void AStepOutOfFatigueTakesTheRunFlagOff()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        f.Host.Walk(Goal, true);
        f.Feet.Tired = true;
        f.Run(150);
        Assert.IsTrue(f.Feet.Ran.Count > 0 && f.Feet.Ran.All(r => !r));
        Assert.IsFalse(f.Host.WalkRunning);
        f.Feet.Tired = false;
        f.Host.Walk(Other, false);
        Assert.IsFalse(f.Host.WalkRunning);
        Assert.AreEqual(false, f.Feet.BodyRuns);
    }

    [TestMethod]
    public void TheMovementGateRefusesTheWalkAndLeavesNoRun()
    {
        using var f = new Fixture();
        f.Feet.May = false;
        Assert.AreEqual(HeroWalkRunResult.Refused, f.Host.Walk(Goal, false));
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
        f.Feet.May = true;
        f.Host.Walk(Goal, false);
        f.Feet.May = false;
        Assert.AreEqual(HeroWalkRunResult.Refused, f.Host.Walk(Other, false), "a running walk is not retargeted through the gate either");
        Assert.AreEqual(Goal, f.Walk.Bottom.Tile);
    }

    [TestMethod]
    public void TheTableWalksTheHeroOneStepAtATimeAndTheArrivalEndsTheRun()
    {
        using var f = new Fixture();
        f.Feet.Tile = new(100, 100);
        f.Host.Walk(new CellCoord(103, 100), false);
        f.Run(2000);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount, "the hero stands on the destination: the run is over");
        CollectionAssert.AreEqual(new[] { new CellCoord(101, 100), new CellCoord(102, 100), new CellCoord(103, 100) }, f.Feet.Steps.Select(x => x.Next).ToArray());
        CollectionAssert.AreEqual(new[] { new CellCoord(100, 100), new CellCoord(101, 100), new CellCoord(102, 100) }, f.Feet.Steps.Select(x => x.From).ToArray());
        Assert.AreEqual(3, f.Host.WalkSteps);
        Assert.AreEqual(1, f.Feet.Plans.Count, "one plan covers the segment");
        Assert.AreEqual(0, f.Feet.Stops.Count, "a run that ended itself asks nothing of the route");
        Assert.AreEqual(0, f.Host.RouteEnds);
    }

    [TestMethod]
    public void EachStepWaitsItsTimeAndALongPathPlansAgainAfterEverySegmentOfEightSteps()
    {
        using var f = new Fixture();
        f.Feet.StepMs = 200;
        f.Host.Walk(new CellCoord(120, 100), true);
        f.Run(600);
        Assert.IsTrue(f.Feet.Steps.Count is >= 2 and <= 4, "a step every 200 ms: " + f.Feet.Steps.Count);
        f.Run(30_000);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
        Assert.AreEqual(new CellCoord(120, 100), f.Feet.Tile);
        Assert.AreEqual(20, f.Feet.Steps.Count);
        Assert.AreEqual(3, f.Feet.Plans.Count, "20 steps are three segments of at most eight, each planned when the last one ended");
    }

    [TestMethod]
    public void AHeroFacingAnotherWayTurnsBeforeTheFirstStepAndAStandingFacingDoesNot()
    {
        using var f = new Fixture();
        f.Feet.Facing = 1;
        f.Host.Walk(new CellCoord(103, 100), false);
        f.Run(400);
        Assert.IsTrue(f.Feet.Shown.Count > 0, "the pushed goal 53 turned the art");
        Assert.AreEqual(Arcanum.Simulation.Combat.LineOfFireRules.Rotation(new(100, 100), new(101, 100)), f.Feet.Facing);
        Assert.IsTrue(f.Feet.Steps.Count > 0, "the walk went on after the turn");

        using var g = new Fixture();
        g.Feet.Facing = Arcanum.Simulation.Combat.LineOfFireRules.Rotation(new(100, 100), new(101, 100));
        g.Host.Walk(new CellCoord(103, 100), false);
        g.Run(200);
        Assert.AreEqual(0, g.Feet.Shown.Count, "already facing the way: no turn");

        using var h = new Fixture();
        h.Feet.Facing = 1; h.Feet.Settled = false;
        h.Host.Walk(new CellCoord(103, 100), false);
        h.Run(200);
        Assert.AreEqual(0, h.Feet.Shown.Count, "a hero that is not standing shows the step's own facing");
        Assert.IsTrue(h.Feet.Steps.Count > 0);
    }

    [TestMethod]
    public void ARefusedStepOrADownedHeroEndsTheWalkWithoutReroutingAndABlockedLastStepToo()
    {
        using var f = new Fixture();
        f.Feet.Refuse = true;
        f.Host.Walk(new CellCoord(105, 100), false);
        f.Run(100);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount, "the body cannot take the step: the run ends");
        Assert.AreEqual(1, f.Feet.Plans.Count, "and nothing plans again");

        using var g = new Fixture();
        g.Feet.Down = true;
        g.Host.Walk(new CellCoord(105, 100), false);
        g.Run(100);
        Assert.AreEqual(0, g.Session.QueryGoals().InUseCount);
        Assert.AreEqual(0, g.Feet.Steps.Count);

        using var h = new Fixture();
        h.Feet.LastBlocked = true;
        h.Host.Walk(new CellCoord(103, 100), false);
        h.Run(2000);
        Assert.AreEqual(0, h.Session.QueryGoals().InUseCount);
        Assert.AreEqual(2, h.Feet.Steps.Count, "the step onto the segment's last cell was blocked");
    }

    [TestMethod]
    public void AStepThatLeftTheHeroBehindEndsTheWalkAtTheNextStep()
    {
        using var f = new Fixture();
        f.Host.Walk(new CellCoord(105, 100), false);
        f.Run(30);
        Assert.AreEqual(1, f.Feet.Steps.Count);
        f.Feet.Tile = new(100, 100); // the grid refused the step: the body stayed
        f.Run(400);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount, "no re-route of a refused step");
        Assert.AreEqual(1, f.Feet.Steps.Count);
        Assert.AreEqual(1, f.Feet.Plans.Count);
    }

    [TestMethod]
    public void AStepTheBodyOnlyQueuedKeepsTheWalkWaitingUntilItBeginsAndARefusedOneEndsIt()
    {
        // ARC-DEV-163: a step given in the last stretch of the step under way begins after the table's next call; that is no refusal.
        using var f = new Fixture();
        f.Feet.Queue = true;
        f.Host.Walk(new CellCoord(105, 100), false);
        f.Run(30);
        Assert.AreEqual(1, f.Feet.Steps.Count);
        f.Run(600); // the step's wait (100 ms) passes several times over
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount, "the run waits for the queued step");
        Assert.AreEqual(1, f.Feet.Steps.Count, "nothing new is given while it waits");
        f.Feet.Tile = new(101, 100); f.Feet.Pending = null; // the body began it
        f.Run(300);
        Assert.AreEqual(2, f.Feet.Steps.Count, "the next step is given once the body began the last");
        Assert.AreEqual(1, f.Feet.Plans.Count);

        using var g = new Fixture();
        g.Feet.Queue = true;
        g.Host.Walk(new CellCoord(105, 100), false);
        g.Run(30);
        g.Feet.Pending = null; // the grid refused it: the body stayed
        g.Run(400);
        Assert.AreEqual(0, g.Session.QueryGoals().InUseCount, "a refused step ends the run");
        Assert.AreEqual(1, g.Feet.Plans.Count, "no re-route");
    }

    [TestMethod]
    public void ARetargetStopsTheSegmentAtTheNextStepAndPlansTheNewDestination()
    {
        using var f = new Fixture();
        f.Host.Walk(new CellCoord(110, 100), false);
        f.Run(250);
        var before = f.Feet.Steps.Count;
        Assert.AreEqual(HeroWalkRunResult.Retargeted, f.Host.Walk(new CellCoord(100, 106), false));
        f.Run(30_000);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
        Assert.AreEqual(new CellCoord(100, 106), f.Feet.Tile, "the walk ended at the new destination");
        Assert.AreEqual(new CellCoord(100, 106), f.Feet.Plans[^1].Destination);
        Assert.IsTrue(f.Feet.Steps.Count > before);
    }

    [TestMethod]
    public void NoPathWaitsASecondInRealTimeAndEndsAtOnceInARound()
    {
        using var f = new Fixture();
        f.Feet.NoPath = true;
        f.Host.Walk(new CellCoord(105, 100), false);
        f.Run(600);
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount, "the pause goal 6 holds the run for a second");
        f.Run(700);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount, "then the run ends");
        Assert.AreEqual(0, f.Feet.Steps.Count);

        using var g = new Fixture();
        g.Feet.NoPath = true; g.Feet.Round = true;
        g.Host.Walk(new CellCoord(105, 100), false);
        g.Run(100);
        Assert.AreEqual(0, g.Session.QueryGoals().InUseCount, "in a round the run ends at once");
    }

    [TestMethod]
    public void AFarGoalIsHandedToTheRouteAndTheRunLivesWhileTheRouteFollowsIt()
    {
        using var f = new Fixture();
        f.Feet.Far = true;
        var far = new CellCoord(180, 100);
        f.Host.Walk(far, false);
        f.Run(200);
        Assert.AreEqual(far, f.Feet.Following, "the route follower took the whole goal");
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount);
        Assert.AreEqual(2, f.Host.HighestPriority);
        Assert.IsTrue(f.Walk.Bottom.Flags.HasFlag(GoalFrameFlags.RouteFollow));
        f.Run(500);
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount, "the route walks: the run lives");
        Assert.AreEqual(0, f.Feet.Steps.Count, "the table gave no step");
        f.Feet.Following = null;
        f.Run(100);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount, "the route arrived or stopped: the run ends");
        Assert.AreEqual(0, f.Feet.Stops.Count);

        f.Host.Walk(far, false);
        f.Run(100);
        Assert.AreEqual(far, f.Feet.Following);
        f.Feet.Following = Other;
        f.Run(100);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount, "the route follows another goal now (an approach): the run is not its walk");
        Assert.AreEqual(Other, f.Feet.Following, "and the route is left alone");
    }

    [TestMethod]
    public void AFarGoalTheRouteRefusesIsNoPathAndARetargetOfAFarWalkPlansAgain()
    {
        using var f = new Fixture();
        f.Feet.Far = true; f.Feet.RouteRefuses = true;
        f.Host.Walk(new CellCoord(180, 100), false);
        f.Run(600);
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount, "the no-path wait");
        f.Run(1200);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);

        using var g = new Fixture();
        g.Feet.Far = true;
        g.Host.Walk(new CellCoord(180, 100), false);
        g.Run(100);
        g.Feet.Far = false;
        Assert.AreEqual(HeroWalkRunResult.Retargeted, g.Host.Walk(new CellCoord(103, 100), false));
        g.Run(2000);
        Assert.AreEqual(0, g.Session.QueryGoals().InUseCount);
        Assert.AreEqual(new CellCoord(103, 100), g.Feet.Tile, "the new near goal is walked by the table");
    }

    [TestMethod]
    public void AStraightRetryOfThePlanKeepsEveryLaterPlanStraight()
    {
        using var f = new Fixture();
        f.Host.Walk(new CellCoord(120, 100), false);
        f.Run(30_000);
        Assert.IsTrue(f.Feet.Plans.All(plan => !plan.Straight), "no retry happened: no straight flag");

        using var g = new Fixture();
        g.Feet.StraightFirst = true; // the first plan was the PC's straight-line retry (LR4): the run's flag 0x400
        g.Host.Walk(new CellCoord(120, 100), false);
        g.Run(30_000);
        Assert.IsFalse(g.Feet.Plans[0].Straight);
        Assert.IsTrue(g.Feet.Plans.Skip(1).All(plan => plan.Straight), "every later plan toward the goal is the straight line");
        Assert.AreEqual(new CellCoord(120, 100), g.Feet.Tile);
    }

    [TestMethod]
    public void TheLevelThreeInterruptEndsTheWalkAndItsEndNodeStopsTheRoute()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        f.Feet.Following = Goal;
        Assert.IsTrue(f.Host.Interrupt(GoalInterruptRules.OrdinaryActions, "ROUTE_STOPPED_BY_RIGHT_RELEASE"));
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
        Assert.AreEqual((Goal, "ROUTE_STOPPED_BY_RIGHT_RELEASE"), f.Feet.Stops.Single());
        Assert.IsNull(f.Feet.Following);
        Assert.IsTrue(f.Host.Interrupt(GoalInterruptRules.OrdinaryActions, "again"), "nothing to interrupt: it succeeds");
    }

    [TestMethod]
    public void ASpellAttemptRefusesTheInterruptAndKeepsTheWalk()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        f.Feet.Following = Goal;
        // A casting hero: a run of priority 4 on the table beside the walk, first in slot order (GS17: the first refusal stops the walk of the owner's runs).
        f.Session.KillGoals("pc");
        var cast = f.Session.StartGoal(new GoalStartRequest("pc", GoalStarters.GenericStartsAnyway, new GoalFrame(GoalType.AttemptSpell)), new OpenPorts());
        Assert.IsTrue(cast.Started);
        Assert.AreEqual(4, f.Host.HighestPriority);
        Assert.IsFalse(f.Host.Interrupt(GoalInterruptRules.OrdinaryActions, "right release"), "a run of priority 4 refuses level 3");
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount);
        Assert.AreEqual(0, f.Feet.Stops.Count);
    }

    [TestMethod]
    public void ANewStartsOwnInterruptOfTheOldRunDoesNotStopTheRoute()
    {
        using var f = new Fixture();
        // A goal 53 turn of the hero is interrupted by the walk starter's level-3 interrupt (priority 2): no route stop, no leftover.
        f.Session.StartGoal(new GoalStartRequest("pc", GoalStarters.Generic, new GoalFrame(GoalType.Rotate)), new OpenPorts());
        f.Feet.Following = Goal;
        Assert.AreEqual(HeroWalkRunResult.Started, f.Host.Walk(Goal, false));
        Assert.AreEqual(1, f.Session.QueryGoals().InUseCount, "the turn ended, the walk runs");
        Assert.AreEqual(1, f.Feet.Snaps.Count, "the turn's end node snapped the facing");
        Assert.AreEqual(0, f.Feet.Stops.Count);
        Assert.AreEqual(Goal, f.Feet.Following);
    }

    [TestMethod]
    public void ATurnIsAGoalFiftyThreeRunOfThePcTheTableStepsItThirtyMillisecondsAnOctantAndItsEndNodeSnapsTheFacing()
    {
        using var f = new Fixture();
        f.Feet.Facing = 5;
        Assert.IsTrue(f.Host.Turn(3));
        Assert.AreEqual(GoalType.Rotate, f.Host.TurnRun!.Bottom.Goal);
        Assert.AreEqual(3, f.Host.TurnRun.Bottom.Rotation);
        Assert.AreEqual(2, f.Host.HighestPriority);
        f.Run(100);
        CollectionAssert.AreEqual(new[] { 4, 3 }, f.Feet.Shown, "two 45-degree steps the short way");
        Assert.AreEqual(2, f.Host.TurnSteps);
        f.Run(200);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount, "the step that finds the target reached ends the run");
        Assert.AreEqual(0, f.Feet.Snaps.Count, "a run that ended itself has nothing left to snap");

        f.Feet.Facing = 5;
        Assert.IsTrue(f.Host.Turn(2));
        f.Run(20);
        Assert.IsTrue(f.Host.Interrupt(GoalInterruptRules.OrdinaryActions, "right release"));
        CollectionAssert.AreEqual(new[] { 2 }, f.Feet.Snaps, "an interrupt runs the end node: the facing snaps to the target");
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
    }

    // ARC-COMBAT-5427 (0x4B8040 at the rotate node 0x42C440): the fast setting makes the hero's turn instant in its own turn of a round, and only there.
    [TestMethod]
    [DataRow(true, true, true, DisplayName = "fast, the hero's turn in a round: at once")]
    [DataRow(false, true, true, DisplayName = "no fast setting: step by step")]
    [DataRow(true, false, false, DisplayName = "fast, no round: step by step")]
    [DataRow(true, true, false, DisplayName = "fast, another's turn: nothing changes")]
    public void TheFastSettingTurnsTheHeroAtOnceInItsOwnTurnOfARoundOnly(bool fast, bool round, bool heroTurn)
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        if (round) BeginRound(f.Session, heroTurn);
        f.Feet.Fast = fast; f.Feet.Facing = 1; f.Feet.Round = round;
        Assert.IsTrue(f.Host.Turn(5));
        f.Run(200);
        int[] shown = round && !heroTurn ? [] : fast && round ? [5] : [2, 3, 4, 5];
        CollectionAssert.AreEqual(shown, f.Feet.Shown);

        if (round && !heroTurn) return;
        // The turn a walk pushes before its first step (goal 3 node 6) asks the same predicate.
        f.Feet.Facing = 1; f.Feet.Shown.Clear();
        Assert.AreEqual(HeroWalkRunResult.Started, f.Host.Walk(new CellCoord(103, 100), false));
        f.Run(600);
        var octants = Math.Min((f.Feet.Facing - 1) & 7, (1 - f.Feet.Facing) & 7);
        Assert.IsTrue(octants > 1, "the walk turns farther than one step");
        Assert.AreEqual(fast && round ? 1 : octants, f.Feet.Shown.Count);
        Assert.IsTrue(f.Feet.Steps.Count > 0, "the walk goes on after the turn");
    }

    // The hero and a wolf two cells away; the critter acts first, so the hero's turn begins when the wolf's ends.
    private static void BeginRound(GameSessionOwner session, bool heroTurn)
    {
        var wolf = SessionCombatant.Critter("oid:wolf");
        var hero = session.QueryActor().Cell;
        var world = new AreaCombatWorld(1, () => AreaCombatScan.Order([new(SessionCombatant.Hero, hero, 0, null),
            new(wolf, new(hero.X + 2, hero.Y), 0, new("src", 1, Arcanum.Data.Area.AreaSourceKind.Mobile, 0, 1, 16, "id1", 16))]),
            entity => entity == wolf.Entity ? new SessionCombatantFacts { Speed = 7, Life = new LifeFacts() } : null);
        Assert.AreEqual(GameSessionDisposition.Changed, session.StartCombatRound(session.Version, world).Disposition);
        if (heroTurn && !session.QueryCombatRound()!.Actor.IsHero) session.EndCombatTurn(session.Version, wolf, world);
        Assert.AreEqual(heroTurn, session.QueryCombatRound()!.Actor.IsHero, "the round stands at the wanted actor");
    }

    [TestMethod]
    public void AHalfTurnTakesFourStepsAndTheRunEndsOneTickAfterTheLastAndALateFrameRunsEveryDueStep()
    {
        using var f = new Fixture();
        f.Feet.Facing = 1;
        Assert.IsTrue(f.Host.Turn(5));
        f.Run(120);
        Assert.AreEqual(4, f.Feet.Shown.Count, "180 degrees are four steps");
        Assert.AreEqual(5, f.Feet.Facing);
        f.Run(100);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);

        // One long frame: the table's steps that came due inside it all run.
        f.Feet.Facing = 0; f.Feet.Shown.Clear();
        Assert.IsTrue(f.Host.Turn(3));
        f.Step.AdvanceHost(400);
        Assert.AreEqual(3, f.Feet.Shown.Count, "a late frame runs every due step");
        Assert.AreEqual(3, f.Feet.Facing);
    }

    [TestMethod]
    public void ATurnTheHeroNoLongerHoldsEndsWithoutStepsAndAFacingAlreadyAtTheTargetEndsAtOnce()
    {
        using var f = new Fixture();
        f.Feet.Facing = 5;
        Assert.IsTrue(f.Host.Turn(2));
        f.Feet.Holds = false;
        f.Run(100);
        Assert.AreEqual(0, f.Feet.Shown.Count, "the hero walked or fell: no step");
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
        Assert.AreEqual(1, f.Host.RouteEnds);

        f.Feet.Holds = true; f.Feet.Facing = 4;
        Assert.IsTrue(f.Host.Turn(4));
        f.Run(60);
        Assert.AreEqual(0, f.Feet.Shown.Count);
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount, "nothing to turn: the step ends the run");
    }

    [TestMethod]
    public void ATurnStartedOverAWalkEndsTheWalkAndStopsTheRoute()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        f.Feet.Following = Goal;
        Assert.IsTrue(f.Host.Turn(2));
        Assert.IsNull(f.Host.WalkRun, "the level-2 start ended the walk");
        Assert.AreEqual("ROUTE_STOPPED_BY_TURN", f.Feet.Stops.Single().Why);
    }

    [TestMethod]
    public void AKilledOrResetWalkRunStillStopsTheRoute()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        f.Feet.Following = Goal;
        f.Host.EndNodes(new GoalRunEnd(f.Walk, GoalEndKind.Killed, [GoalType.MoveToTile], 0), "KILLED");
        Assert.AreEqual("KILLED", f.Feet.Stops.Single().Why);
    }

    [TestMethod]
    public void TheEndNodeOfAWalkEndedFromOutsideStopsTheRouteAndAFinishedRunAsksNothing()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        f.Feet.Following = Goal;
        var run = f.Walk;
        f.Host.EndNodes(new GoalRunEnd(run, GoalEndKind.Finished, [], 0));
        Assert.AreEqual(Goal, f.Feet.Following, "a finished run: nothing left to stop");
        f.Host.EndNodes(new GoalRunEnd(run, GoalEndKind.Interrupted, [GoalType.MoveToTile], 0), "ROUND_START");
        Assert.AreEqual((Goal, "ROUND_START"), f.Feet.Stops.Single());
    }

    [TestMethod]
    public void LosingTheHostEndsTheRunAtLevelSixAndStopsTheRoute()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        f.Feet.Following = Goal;
        f.Host.LoseAll("the session changed");
        Assert.AreEqual(0, f.Session.QueryGoals().InUseCount);
        Assert.AreEqual("the session changed", f.Feet.Stops.Single().Why);
    }

    [TestMethod]
    public void ARunWithNoHeroHostEndsInTheRouterAndOnlyTheHeroesWalkIsTheHeroHosts()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        var router = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null));
        Assert.AreEqual(SessionGoalStepAnswer.End, router.StepGoal(f.Walk, default));
        Assert.AreEqual(1, router.HeroRunsLost);
        Assert.IsTrue(AreaHeroRunsHost.IsHeroWalk(f.Walk));
        Assert.IsFalse(AreaHeroRunsHost.IsHeroWalk(new GoalRun("npc:a", default, new GoalFrame(GoalType.MoveToTile, tile: Goal))), "an NPC's walk is the AI host's");
        Assert.IsFalse(AreaHeroRunsHost.IsHeroWalk(new GoalRun("pc", default, new GoalFrame(GoalType.Attack, "npc:a"))));
    }

    private sealed class OpenPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    // ---- ARC-DEV-147 (MIG13 S10c, GT105–GT113): the held walk ----

    [TestMethod]
    public void AHeldWalkStartsAFlightMarkedRunAndTheTablePlansItAsAStraightLine()
    {
        using var f = new Fixture();
        Assert.AreEqual(HeroWalkRunResult.Started, f.Host.Walk(new CellCoord(108, 100), run: false, held: true));
        Assert.IsTrue(f.Walk.Flags.HasFlag(GoalRunFlags.Flight), "the held walk is marked as the original marks its repeats (0x400)");
        f.Run(200);
        Assert.IsTrue(f.Feet.Plans.Count > 0 && f.Feet.Plans.All(p => p.Straight), "every plan of the run is the straight line");

        using var g = new Fixture();
        g.Host.Walk(new CellCoord(108, 100), run: false);
        Assert.IsFalse(g.Walk.Flags.HasFlag(GoalRunFlags.Flight), "a plain click leaves the run unmarked");
        g.Run(200);
        Assert.IsTrue(g.Feet.Plans.Count > 0 && g.Feet.Plans.All(p => !p.Straight));
    }

    [TestMethod]
    public void ARepeatMarksTheRunWhetherItRetargetsOrAsksTheSameTileAndAPlainClickKeepsTheMark()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        var handle = f.Walk.Handle;
        Assert.IsFalse(f.Walk.Flags.HasFlag(GoalRunFlags.Flight), "the first press marks nothing");
        Assert.AreEqual(HeroWalkRunResult.Unchanged, f.Host.Walk(Goal, false, held: true));
        Assert.IsTrue(f.Walk.Flags.HasFlag(GoalRunFlags.Flight), "a repeat on the run's own tile still marks it (GT111)");
        Assert.AreEqual(HeroWalkRunResult.Retargeted, f.Host.Walk(Other, false, held: true));
        Assert.AreEqual(handle, f.Walk.Handle, "retargeted in place, no restart");
        Assert.AreEqual(HeroWalkRunResult.Retargeted, f.Host.Walk(Goal, false));
        Assert.IsTrue(f.Walk.Flags.HasFlag(GoalRunFlags.Flight), "no starter, retarget or release clears the mark: a later plain click keeps it");
    }

    [TestMethod]
    public void AHeldRepeatThatTheGateRefusesMarksNothing()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        f.Feet.May = false;
        Assert.AreEqual(HeroWalkRunResult.Refused, f.Host.Walk(Other, false, held: true));
        Assert.IsFalse(f.Walk.Flags.HasFlag(GoalRunFlags.Flight));
    }

    [TestMethod]
    public void ReleasingTheStickEndsTheWalkRunAndStopsTheRouteWhereItStands()
    {
        using var f = new Fixture();
        f.Feet.StepMs = 400;
        f.Host.Walk(new CellCoord(120, 100), false, held: true);
        f.Run(500);
        Assert.IsNotNull(f.Host.WalkRun);
        f.Feet.Following = new CellCoord(120, 100);
        Assert.IsTrue(f.Host.EndHeldWalk("ROUTE_STOPPED_BY_STICK"));
        Assert.IsNull(f.Host.WalkRun, "the level-3 interrupt ended the run");
        Assert.AreEqual("ROUTE_STOPPED_BY_STICK", f.Feet.Stops.Single().Why, "its end node stops the route");
        var steps = f.Feet.Steps.Count;
        f.Run(2000);
        Assert.AreEqual(steps, f.Feet.Steps.Count, "no step after the release");
        Assert.IsFalse(f.Host.EndHeldWalk("again"), "no walk, nothing to end");
    }

    // ARC-DEV-169 (MIG13 S11a): the hero's talk as a run of the table.

    [TestMethod]
    public void ATalkStartsGoalTwentyOneOfThePcAtPriorityThreeRunning()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Talk("npc:1", run: true));
        var run = f.Host.TalkRun!;
        Assert.AreEqual(GoalType.Talk, run.Bottom.Goal);
        Assert.AreEqual("npc:1", run.Bottom.Target);
        Assert.AreEqual("npc:1", f.Host.TalkTarget);
        Assert.IsTrue((run.Flags & GoalRunFlags.Running) != 0);
        Assert.AreEqual(3, f.Host.HighestPriority);
        Assert.IsTrue(AreaHeroRunsHost.IsHeroRun(run));
    }

    [TestMethod]
    public void ATalkThatIsWithinFourCellsAsksForTheDialogAtItsFirstStepAndEnds()
    {
        using var f = new Fixture();
        f.Feet.Npc = new(103, 100);
        f.Host.Talk("npc:1", run: true);
        f.Run(100);
        CollectionAssert.AreEqual(new[] { "npc:1" }, f.Feet.Dialogs);
        Assert.IsNull(f.Host.TalkRun, "the act is the last node: the run ends");
        Assert.AreEqual(0, f.Feet.Steps.Count, "no walk");
    }

    [TestMethod]
    public void ATalkFromFarWalksNextToTheNpcOnTheTableThenAsksForTheDialog()
    {
        using var f = new Fixture();
        f.Host.Talk("npc:1", run: true);
        f.Run(5_000);
        Assert.AreEqual(new CellCoord(129, 100), f.Feet.Tile, "goal 8 walked the hero next to the NPC");
        CollectionAssert.AreEqual(new[] { "npc:1" }, f.Feet.Dialogs);
        Assert.IsNull(f.Host.TalkRun);
    }

    // ARC-DEV-319 (MIG14 S9d): a talk saved while its approach walks: the loaded walk plans again from the saved cell, reaches the NPC and the talk asks for the dialog once; a use and a lock pick the same way;
    // ARC-DEV-321 (S9e): and a pick pocket (a plant here), whose attempt keeps its item and its plant flag.
    [TestMethod]
    public void ATalkUseOrLockPickSavedOnItsApproachWalksOnAfterTheLoadAndActsOnce()
    {
        var starts = new Func<AreaHeroRunsHost, bool>[] { h => h.Talk("npc:1", run: false), h => h.Use("obj:1:2:3", container: false, run: false), h => h.PickLock("door:1", "item:picks"), h => h.PickPocket("pp:npc:1", "item:coin", plant: true) };
        foreach (var (start, pickPocket) in starts.Select((s, i) => (s, i == starts.Length - 1)))
        {
            using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
            Assert.IsTrue(start(f.Host));
            f.Run(400);
            var run = f.Session.QueryGoals().RunsOf(AreaHeroRunsHost.Hero).Single();
            Assert.IsTrue(run.Frames.Any(x => x.Goal == GoalType.MoveNear), "the approach walks");
            Assert.AreNotEqual(new CellCoord(129, 100), f.Feet.Tile);
            using var g = new Fixture(ConversationSessionFixture.SaveAndLoad(f.Session));
            g.Feet.Tile = f.Feet.Tile;
            g.Run(8_000);
            Assert.IsTrue(g.Feet.Tile.X > f.Feet.Tile.X, $"the loaded approach walked on toward the target ({f.Feet.Tile} -> {g.Feet.Tile})");
            Assert.AreEqual(1, g.Feet.Dialogs.Count + g.Feet.Uses.Count + g.Feet.Skills.Count(x => x.StartsWith("pick", StringComparison.Ordinal) || x.StartsWith("attempt", StringComparison.Ordinal)), "the action came once");
            if (pickPocket) CollectionAssert.AreEqual(new[] { "attempt item:coin plant=True" }, g.Feet.Skills.Where(x => x.StartsWith("attempt", StringComparison.Ordinal)).ToArray(), "the loaded pick pocket keeps its item and plant flag");
            Assert.AreEqual(0, g.Session.QueryGoals().RunsOf(AreaHeroRunsHost.Hero).Length);
        }
    }

    [TestMethod]
    public void ANewClickInterruptsATalkAndItsWalkStops()
    {
        using var f = new Fixture();
        f.Host.Talk("npc:1", run: true);
        f.Run(200);
        Assert.IsNotNull(f.Host.TalkRun);
        f.Feet.Following = new(129, 100);
        Assert.AreEqual(HeroWalkRunResult.Started, f.Host.Walk(Other, run: false), "the walk starter interrupts the talk at level 3");
        Assert.IsNull(f.Host.TalkRun);
        Assert.IsNotNull(f.Host.WalkRun, "the new walk runs");
        Assert.AreEqual(0, f.Feet.Dialogs.Count);
    }

    [TestMethod]
    public void ARepeatedTalkRestartsTheRunAndEndTalkKillsItAndStopsItsWalk()
    {
        using var f = new Fixture();
        f.Host.Talk("npc:1", run: true);
        var first = f.Host.TalkRun!.Handle;
        Assert.IsTrue(f.Host.Talk("npc:1", run: true));
        Assert.AreNotEqual(first, f.Host.TalkRun!.Handle, "a repeated order restarts (GS27)");
        f.Run(200);
        f.Feet.Following = new(129, 100);
        Assert.IsTrue(f.Host.EndTalk("test"));
        Assert.IsNull(f.Host.TalkRun);
        Assert.IsTrue(f.Feet.Stops.Any(s => s.Destination == new CellCoord(129, 100)), "the talk's walk stops with it");
        Assert.IsNull(f.Feet.Following);
        Assert.IsFalse(f.Host.EndTalk("again"));
    }

    [TestMethod]
    public void ATalkIsRefusedByTheMovementGate()
    {
        using var f = new Fixture();
        f.Feet.May = false;
        Assert.IsFalse(f.Host.Talk("npc:1", run: true));
        Assert.IsNull(f.Host.TalkRun);
    }

    [TestMethod]
    public void ATalkWhoseNpcIsGoneEndsWithoutADialog()
    {
        using var f = new Fixture();
        f.Host.Talk("npc:1", run: true);
        f.Feet.NpcGone = true;
        f.Run(200);
        Assert.IsNull(f.Host.TalkRun);
        Assert.AreEqual(0, f.Feet.Dialogs.Count);
    }

    // ARC-WORLD-3694: the approaches the original plans again after a refused step, the walk to a clicked tile not among them.
    [TestMethod]
    public void AUsePickupTalkOrAttackRunIsAnApproachAndAWalkIsNot()
    {
        foreach (var goal in new[] { GoalType.UseObject, GoalType.UseContainer, GoalType.OpenDoor, GoalType.PickupItem, GoalType.Talk, GoalType.Attack, GoalType.AttemptAttack })
            Assert.IsTrue(AreaHeroRunsHost.IsHeroApproach(new GoalRun("pc", default, new GoalFrame(goal, "obj:1"))), $"{goal}");
        Assert.IsFalse(AreaHeroRunsHost.IsHeroApproach(new GoalRun("pc", default, new GoalFrame(GoalType.MoveToTile, tile: Goal))));
        Assert.IsFalse(AreaHeroRunsHost.IsHeroApproach(new GoalRun("npc:a", default, new GoalFrame(GoalType.Attack, "pc"))));
        using var f = new Fixture();
        Assert.IsFalse(f.Host.Approaching);
        f.Host.Use("obj:1", container: false, run: true);
        Assert.IsTrue(f.Host.Approaching);
    }

    // ARC-WORLD-3899 (ledger LR13): goal 8 plans again after a refused step, in a run of the session's table.
    [TestMethod]
    public void AUsesRefusedStepPlansTheApproachAgainAndAStayingRefusalEndsItAtTheBound()
    {
        using var f = new Fixture();
        f.Host.Use("obj:1", container: false, run: false);
        f.Run(30);
        var first = f.Feet.Steps.Count;
        f.Feet.Tile = f.Feet.Steps[^1].From; // the grid refused the step: the body stayed
        f.Run(600);
        Assert.IsNotNull(f.Host.UseRun, "the use keeps its run");
        Assert.IsTrue(f.Feet.Steps.Count > first && f.Feet.Plans.Count > 1, "a new plan and a new step");
        f.Run(20_000);
        CollectionAssert.AreEqual(new[] { "obj:1" }, f.Feet.Uses);

        using var g = new Fixture();
        g.Feet.Refuse = true;
        g.Host.Use("obj:1", container: false, run: false);
        g.Run(10_000);
        Assert.IsNull(g.Host.UseRun);
        Assert.AreEqual(AiExecutorRules.HeroApproachReplanMax + 1, g.Feet.Plans.Count);
        Assert.AreEqual(0, g.Feet.Uses.Count);
    }

    // ARC-DEV-174 (MIG13 S11b): the hero's use as a run of the table.

    // ARC-WORLD-3987 (GT125): the use node pays its 2 action points first; a refusal ends the run with no use.
    [TestMethod]
    public void TheUseNodeChargesBeforeTheUseAndAnUnpaidUseEndsTheRunWithoutIt()
    {
        using var f = new Fixture();
        f.Host.Use("obj:1", container: false, run: true);
        f.Run(5_000);
        CollectionAssert.AreEqual(new[] { "obj:1" }, f.Feet.UseCharges, "paid: charged once");
        CollectionAssert.AreEqual(new[] { "obj:1" }, f.Feet.Uses, "paid: the use goes on");
        using var g = new Fixture();
        g.Feet.UsePaid = false;
        g.Host.Use("obj:1", container: false, run: true);
        g.Run(5_000);
        CollectionAssert.AreEqual(new[] { "obj:1" }, g.Feet.UseCharges);
        Assert.AreEqual(0, g.Feet.Uses.Count, "unpaid: no use");
        Assert.IsNull(g.Host.UseRun, "unpaid: the run ended");
    }

    [TestMethod]
    public void AUseStartsGoalThirtyEightOfThePcAtPriorityThree()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Use("obj:1", container: false, run: true));
        Assert.AreEqual(GoalType.UseObject, f.Host.UseRun!.Bottom.Goal);
        Assert.AreEqual("obj:1", f.Host.UseTarget);
        Assert.AreEqual(3, f.Host.HighestPriority);
        Assert.IsTrue(AreaHeroRunsHost.IsHeroRun(f.Host.UseRun));
        Assert.IsTrue(f.Host.Use("obj:1", container: true, run: true));
        Assert.AreEqual(GoalType.UseContainer, f.Host.UseRun!.Bottom.Goal, "a repeated order restarts the run (GS27)");
    }

    [TestMethod]
    public void AUseFromFarWalksWithinTwoCellsThenAsksForTheUse()
    {
        using var f = new Fixture();
        f.Host.Use("obj:1", container: false, run: true);
        f.Run(5_000);
        Assert.IsTrue(Math.Max(Math.Abs(f.Feet.Tile.X - f.Feet.Npc.X), Math.Abs(f.Feet.Tile.Y - f.Feet.Npc.Y)) <= 2);
        CollectionAssert.AreEqual(new[] { "obj:1" }, f.Feet.Uses);
        Assert.IsNull(f.Host.UseRun);
        Assert.AreEqual(0, f.Feet.Dialogs.Count);
    }

    [TestMethod]
    public void AUseWithinRangeActsAtItsFirstStepAndEndUseKillsARunAndStopsItsWalk()
    {
        using var f = new Fixture();
        f.Feet.Npc = new(101, 100);
        f.Host.Use("obj:1", container: false, run: true);
        f.Run(100);
        CollectionAssert.AreEqual(new[] { "obj:1" }, f.Feet.Uses);
        f.Feet.Uses.Clear(); f.Feet.Npc = new(130, 100);
        f.Host.Use("obj:1", container: false, run: true);
        f.Run(200);
        f.Feet.Following = new(129, 100);
        Assert.IsTrue(f.Host.EndUse("test"));
        Assert.IsNull(f.Host.UseRun);
        Assert.IsTrue(f.Feet.Stops.Any(s => s.Destination == new CellCoord(129, 100)), "the use's walk stops with it");
        Assert.IsFalse(f.Host.EndUse("again"));
    }

    // ARC-DEV-175 (MIG13 S11c): the hero's pickup as a run of the table.

    [TestMethod]
    public void APickupStartsGoalFifteenOfThePcAtPriorityThree()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Pickup("obj:1", run: true));
        Assert.AreEqual(GoalType.PickupItem, f.Host.PickupRun!.Bottom.Goal);
        Assert.AreEqual(3, f.Host.HighestPriority);
        Assert.IsTrue(AreaHeroRunsHost.IsHeroRun(f.Host.PickupRun));
        Assert.IsTrue(f.Host.Pickup("obj:1", run: true), "a repeated order restarts the run (GS27)");
        Assert.IsNotNull(f.Host.PickupRun);
    }

    [TestMethod]
    public void APickupFromFarWalksOntoTheTileThenAsksForTheTake()
    {
        using var f = new Fixture();
        // The fake's approach cell is next to the target; a pickup's range is 0, so the fake answers the target's own tile.
        f.Feet.ApproachOnTarget = true;
        f.Host.Pickup("obj:1", run: true);
        f.Run(5_000);
        Assert.AreEqual(f.Feet.Npc, f.Feet.Tile, "the hero stands on the item's tile");
        CollectionAssert.AreEqual(new[] { "obj:1" }, f.Feet.Pickups);
        Assert.IsNull(f.Host.PickupRun);
    }

    [TestMethod]
    public void EndPickupKillsARunAndStopsItsWalk()
    {
        using var f = new Fixture();
        f.Feet.ApproachOnTarget = true;
        f.Host.Pickup("obj:1", run: true);
        f.Run(200);
        f.Feet.Following = f.Feet.Npc;
        Assert.IsTrue(f.Host.EndPickup("test"));
        Assert.IsNull(f.Host.PickupRun);
        Assert.IsTrue(f.Feet.Stops.Any(s => s.Destination == f.Feet.Npc), "the pickup's walk stops with it");
        Assert.IsFalse(f.Host.EndPickup("again"));
        Assert.AreEqual(0, f.Feet.Pickups.Count);
    }

    // ARC-DEV-181 (MIG13 S12a): the hero's attack as a run of the table.

    [TestMethod]
    public void AnAttackStartsGoalEighteenOfThePcAtPriorityThree()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Attack("atk:npc:1", run: true));
        Assert.AreEqual(GoalType.Attack, f.Host.AttackRun!.Bottom.Goal);
        Assert.AreEqual(3, f.Host.HighestPriority);
        Assert.IsTrue(AreaHeroRunsHost.IsHeroRun(f.Host.AttackRun));
        Assert.AreEqual("atk:npc:1", f.Host.AttackTarget);
        Assert.IsTrue(f.Host.Attack("atk:npc:1", run: true), "a repeated order restarts the run (GS27)");
        Assert.IsNotNull(f.Host.AttackRun);
    }

    [TestMethod]
    public void AnAttackInReachSwingsAndHitsOnceAtTheActionFrameThenTheRunIsOver()
    {
        using var f = new Fixture();
        f.Feet.Npc = new(101, 100);
        f.Host.Attack("atk:npc:1", run: true);
        f.Run(200);
        CollectionAssert.AreEqual(new[] { "swing" }, f.Feet.Attacks, "the swing started, the action frame is 300 ms away");
        f.Run(200);
        CollectionAssert.AreEqual(new[] { "swing", "hit" }, f.Feet.Attacks);
        f.Run(500);
        Assert.IsNull(f.Host.AttackRun, "nothing repeats: the run is over");
    }

    // ARC-COMBAT-1949 (VC62): the start branch's reads and the repeated attack queued beneath the main run.
    [TestMethod]
    public void TheStartContextSeesAnEqualAttackAndItsAliasAndNothingOnAnotherTarget()
    {
        using var f = new Fixture();
        Assert.IsFalse(f.Host.StartContext(HeroClickGoal.Attack, "atk:npc:1").EqualGoalQueued, "no run");
        f.Host.Attack("atk:npc:1", run: true);
        var context = f.Host.StartContext(HeroClickGoal.Attack, "atk:npc:1");
        Assert.IsTrue(context.EqualGoalQueued);
        Assert.AreEqual(0, context.MainDepth);
        Assert.IsFalse(context.MainTopIdle);
        Assert.IsTrue(f.Host.StartContext(HeroClickGoal.AttemptAttack, "atk:npc:1").EqualGoalQueued, "goals 18 and 19 are the same activity (0x44E710)");
        Assert.IsFalse(f.Host.StartContext(HeroClickGoal.Attack, "atk:npc:2").EqualGoalQueued);
        Assert.IsFalse(f.Host.StartContext(HeroClickGoal.Talk, "atk:npc:1").EqualGoalQueued, "another goal type");
    }

    [TestMethod]
    public void ARepeatedAttackIsQueuedAtTheBottomOfTheRunningOnesStackAndNothingIsQueuedWithoutAMainRun()
    {
        using var f = new Fixture();
        Assert.IsFalse(f.Host.QueueGoal(HeroClickGoal.Attack, "atk:npc:1"), "no main run to queue under");
        f.Host.Attack("atk:npc:1", run: true);
        var handle = f.Host.AttackRun!.Handle;
        Assert.IsTrue(f.Host.QueueGoal(HeroClickGoal.Attack, "atk:npc:1"));
        var run = f.Host.AttackRun!;
        Assert.AreEqual(handle, run.Handle, "the run stays");
        Assert.AreEqual(2, run.Depth);
        Assert.AreEqual(GoalType.Attack, run.Bottom.Goal);
        Assert.AreEqual(1, f.Host.StartContext(HeroClickGoal.Attack, "atk:npc:1").MainDepth);
    }

    [TestMethod]
    public void AQueuedRepeatAttackSwingsAgainWhenTheFirstSwingIsOverAndThenTheRunEnds()
    {
        using var f = new Fixture();
        f.Feet.Npc = new(101, 100);
        f.Host.Attack("atk:npc:1", run: true);
        f.Run(200);
        Assert.IsTrue(f.Host.QueueGoal(HeroClickGoal.Attack, "atk:npc:1"));
        Assert.IsTrue(f.Host.AttackQueuedBeneath);
        f.Run(2500);
        CollectionAssert.AreEqual(new[] { "swing", "hit", "swing", "hit" }, f.Feet.Attacks, "the queued attack plays after the first one pops");
        Assert.IsNull(f.Host.AttackRun, "nothing repeats: the run is over");
        Assert.IsFalse(f.Host.AttackQueuedBeneath);
    }

    [TestMethod]
    public void TheClicksFlagsGoOntoTheExistingMainRunShiftAsNoWalkOtherwiseRunningAndUseAsNearOccupied()
    {
        using var f = new Fixture();
        f.Host.ApplyClickFlags(shift: true, nearOccupied: false); // no main run: nothing
        f.Host.Attack("atk:npc:1", run: false);
        Assert.AreEqual(GoalRunFlags.None, f.Host.AttackRun!.Flags & (GoalRunFlags.NoWalk | GoalRunFlags.Running | GoalRunFlags.NearOccupied));
        f.Host.ApplyClickFlags(shift: true, nearOccupied: false);
        Assert.AreEqual(GoalRunFlags.NoWalk, f.Host.AttackRun!.Flags & (GoalRunFlags.NoWalk | GoalRunFlags.Running));
        f.Host.ApplyClickFlags(shift: false, nearOccupied: true);
        Assert.AreEqual(GoalRunFlags.NoWalk | GoalRunFlags.Running | GoalRunFlags.NearOccupied, f.Host.AttackRun!.Flags & (GoalRunFlags.NoWalk | GoalRunFlags.Running | GoalRunFlags.NearOccupied));
    }

    [TestMethod]
    public void TheUseGoalsCarryRunFlag0x4000AndShiftAddsTheNoWalkFlagForUseAndPickup()
    {
        // ARC-COMBAT-1948 (0x436ED0, 0x436C50): use 38 and loot 81 always carry 0x4000; Shift gives 0x100 and no running; the pickup carries no 0x4000.
        const GoalRunFlags Mask = GoalRunFlags.NoWalk | GoalRunFlags.Running | GoalRunFlags.NearOccupied;
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Use("obj:1", container: false, run: true));
        Assert.AreEqual(GoalRunFlags.Running | GoalRunFlags.NearOccupied, f.Host.UseRun!.Flags & Mask);
        Assert.IsTrue(f.Host.Use("obj:1", container: true, run: false, noWalk: true));
        Assert.AreEqual(GoalType.UseContainer, f.Host.UseRun!.Bottom.Goal);
        Assert.AreEqual(GoalRunFlags.NoWalk | GoalRunFlags.NearOccupied, f.Host.UseRun.Flags & Mask);
        Assert.IsTrue(f.Host.Pickup("obj:2", run: false, noWalk: true));
        Assert.AreEqual(GoalRunFlags.NoWalk, f.Host.PickupRun!.Flags & Mask);
        Assert.IsTrue(f.Host.Pickup("obj:2", run: true));
        Assert.AreEqual(GoalRunFlags.Running, f.Host.PickupRun!.Flags & Mask);
    }

    [TestMethod]
    public void AShiftUseLootOrPickupOutOfReachEndsAtItsFirstStepAndTellsTheViewer()
    {
        // ARC-COMBAT-2736 (GT148): the target stands 30 cells away; the no-walk flag ends the run at once, with no step, and the viewer is told so (its status line stops saying the goal started).
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Use("obj:1", container: false, run: false, noWalk: true));
        f.Run(400);
        Assert.IsNull(f.Host.UseRun, "the run ended");
        Assert.IsTrue(f.Host.Use("obj:1", container: true, run: false, noWalk: true));
        f.Run(400);
        Assert.IsTrue(f.Host.Pickup("obj:2", run: false, noWalk: true));
        f.Run(400);
        Assert.IsTrue(f.Host.UseItem("item:1", "obj:1", run: false, noWalk: true));
        f.Run(400);
        Assert.IsNull(f.Host.ItemUseRun, "the item's run ended");
        CollectionAssert.AreEqual(new[] { (GoalType.UseObject, "obj:1"), (GoalType.UseContainer, "obj:1"), (GoalType.PickupItem, "obj:2"), (GoalType.UseItem, "obj:1") }, f.Feet.NoWalkEnds);
        Assert.AreEqual(0, f.Feet.Steps.Count);
        Assert.AreEqual(0, f.Feet.Uses.Count + f.Feet.Pickups.Count);
        // Without Shift the same click walks and acts, and the viewer is told nothing.
        f.Feet.NoWalkEnds.Clear();
        Assert.IsTrue(f.Host.Use("obj:1", container: false, run: false));
        f.Run(4000);
        Assert.AreEqual(1, f.Feet.Uses.Count);
        Assert.AreEqual(0, f.Feet.NoWalkEnds.Count);
    }

    // Ledger R6263 (0x423560, 0x4B7C90): out of reach with Shift the original ends the hero's turn, Steamwoven the order alone; a melee attack's walk that gets the flag under way counts too, a fresh Shift attack does not.
    [TestMethod]
    [DataRow(RuleMode.Original, 1)]
    [DataRow(RuleMode.Steamwoven, 0)]
    public void ARefusedShiftOrderEndsTheHerosTurnUnderOriginalOnly(RuleMode mode, int ends)
    {
        using var f = new Fixture();
        f.Session.SelectRules(mode);
        Assert.IsTrue(f.Host.Use("obj:1", container: false, run: false, noWalk: true));
        f.Run(400);
        Assert.IsNull(f.Host.UseRun, "the run ended");
        Assert.AreEqual(ends, f.Feet.TurnEnds, "use");

        f.Feet.Npc = new(130, 100); f.Feet.TurnEnds = 0;
        Assert.IsTrue(f.Host.AttemptAttack("atk:npc:1"));
        f.Run(500);
        Assert.IsNull(f.Host.AttackRun);
        Assert.AreEqual(0, f.Feet.TurnEnds, "a fresh Shift attack pushes no approach");

        Assert.IsTrue(f.Host.Attack("atk:npc:1", run: false));
        f.Run(60);
        f.Host.ApplyClickFlags(shift: true, nearOccupied: false);
        f.Run(1500);
        Assert.IsNull(f.Host.AttackRun, "the Shift flag ended the walk");
        Assert.AreEqual(ends, f.Feet.TurnEnds, "a melee attack's walk");

        // An item's walk (goal 39) goes by goals 8 and 61, a healing kit's, a skill in the original, by goal 5, which ends the order alone.
        foreach (var skill in new[] { false, true })
        {
            f.Feet.TurnEnds = 0;
            Assert.IsTrue(f.Host.UseItem("item:1", "obj:1", run: false, noWalk: false, skill));
            f.Run(60);
            f.Host.ApplyClickFlags(shift: true, nearOccupied: false);
            f.Run(1500);
            Assert.IsNull(f.Host.ItemUseRun, "the Shift flag ended the walk");
            Assert.AreEqual(skill ? 0 : ends, f.Feet.TurnEnds, skill ? "a healing kit's walk" : "an item's walk");
        }
    }

    // ARC-COMBAT-2560: a priority-4 run (the attempt spell 27) refuses the click's level-3 interrupt; the click's Shift then sets 0x100 on that run.
    [TestMethod]
    public void APriorityFourRunRefusesTheClicksInterruptAndTheClicksShiftSetsNoWalkOnIt()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Cast(7, "npc:1"));
        f.Run(100);
        Assert.AreEqual(GoalType.AttemptSpell, f.Host.CastRun!.Bottom.Goal);
        Assert.IsFalse(f.Host.Use("obj:1", container: false, run: false));
        Assert.IsTrue(f.Host.LastStartInterruptRefused);
        f.Host.ApplyClickFlags(shift: true, nearOccupied: true);
        Assert.AreEqual(GoalRunFlags.NoWalk | GoalRunFlags.NearOccupied, f.Host.CastRun!.Flags & (GoalRunFlags.NoWalk | GoalRunFlags.NearOccupied));
    }

    [TestMethod]
    public void TheClicksRunningFlagIsRefusedAtEncumbranceFour()
    {
        using var f = new Fixture();
        f.Host.Attack("atk:npc:1", run: false);
        f.Feet.Encumbrance = 4;
        f.Host.ApplyClickFlags(shift: false, nearOccupied: false);
        Assert.AreEqual(GoalRunFlags.None, f.Host.AttackRun!.Flags & GoalRunFlags.Running);
        f.Feet.Encumbrance = 3;
        f.Host.ApplyClickFlags(shift: false, nearOccupied: false);
        Assert.AreEqual(GoalRunFlags.Running, f.Host.AttackRun!.Flags & GoalRunFlags.Running);
    }

    // ARC-DEV-270: the Shift click's attempt attack 19 with run flag 0x100 (GS26, GS27).
    [TestMethod]
    public void AnAttemptAttackStartsGoalNineteenWithTheNoWalkFlagAndSwingsFromWhereTheHeroStands()
    {
        using var f = new Fixture();
        f.Feet.Npc = new(101, 100);
        Assert.IsTrue(f.Host.AttemptAttack("atk:npc:1"));
        Assert.AreEqual(GoalType.AttemptAttack, f.Host.AttackRun!.Bottom.Goal);
        Assert.AreEqual(GoalRunFlags.NoWalk, f.Host.AttackRun.Flags & (GoalRunFlags.NoWalk | GoalRunFlags.Running), "no walk and no running");
        Assert.AreEqual(3, f.Host.HighestPriority);
        f.Run(200);
        CollectionAssert.AreEqual(new[] { "swing" }, f.Feet.Attacks);
        f.Run(700);
        CollectionAssert.AreEqual(new[] { "swing", "hit" }, f.Feet.Attacks);
        Assert.IsNull(f.Host.AttackRun, "nothing repeats: the run is over");
    }

    [TestMethod]
    public void AShiftClickThatJoinsAnAttackWalkEndsItAtTheNextStepAndTellsTheViewer()
    {
        // ARC-COMBAT-2633 (GT148, GT213): the attack walk's step start refuses run flag 0x100, the run ends, and the viewer hears NoWalkStep (its Shift notice) instead of a bare cleared attack.
        using var f = new Fixture();
        f.Feet.Npc = new(130, 100);
        Assert.IsTrue(f.Host.Attack("atk:npc:1", run: false));
        f.Run(60);
        Assert.IsNotNull(f.Host.AttackRun, "the walk toward the target began");
        f.Host.ApplyClickFlags(shift: true, nearOccupied: false);
        f.Run(1500);
        Assert.IsNull(f.Host.AttackRun, "the Shift flag ended the walk");
        CollectionAssert.Contains(f.Feet.Attacks, "ends NoWalkStep");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AShiftClickThatJoinsAFarWalkStopsTheRouteAndEndsTheRunAtTheEndOfTheTile(bool attack)
    {
        // GT148, R6263: the route follower's walk, an attack's or the hero's own, ends as a near one does.
        using var f = new Fixture();
        f.Feet.Far = true; f.Feet.Npc = new(180, 100);
        if (attack) Assert.IsTrue(f.Host.Attack("atk:npc:1", run: false)); else f.Host.Walk(new CellCoord(179, 100), false);
        f.Run(100);
        Assert.AreEqual(new CellCoord(179, 100), f.Feet.Following);
        f.Feet.Settled = false;
        f.Host.ApplyClickFlags(shift: true, nearOccupied: false);
        f.Run(200);
        Assert.IsNull(f.Feet.Following, "the route stopped");
        Assert.AreEqual((1, 1), (f.Session.QueryGoals().InUseCount, f.Feet.Stops.Count), "the tile under way is walked to its end");
        Assert.IsTrue(f.Host.HighestPriority >= 2, "until then the run counts: a second click starts nothing beside it");
        f.Feet.Settled = true;
        f.Run(100);
        Assert.AreEqual((0, 0), (f.Session.QueryGoals().InUseCount, f.Feet.TurnEnds));
        CollectionAssert.AreEqual(attack ? new[] { "ends NoWalkStep" } : Array.Empty<string>(), f.Feet.Attacks);
    }

    [TestMethod]
    public void AnAttemptAttackFromOutOfReachWalksNowhereAndEndsBlocked()
    {
        using var f = new Fixture();
        f.Feet.Npc = new(130, 100);
        Assert.IsTrue(f.Host.AttemptAttack("atk:npc:1"));
        f.Run(500);
        Assert.IsFalse(f.Host.AttackWalking, "Shift walks no approach");
        Assert.IsNull(f.Host.AttackRun);
        Assert.AreEqual(new CellCoord(100, 100), f.Feet.Tile, "the hero did not move");
        CollectionAssert.AreEqual(new[] { "ends AttackBlocked" }, f.Feet.Attacks);
    }

    // ARC-DEV-272 (TH8): a hero run the stepper ends is followed by the idle restart; one cut from outside is not.
    [TestMethod]
    public void AHeroRunTheStepperEndsIsFollowedByTheIdleRestart()
    {
        using var f = new Fixture();
        f.Feet.Npc = new(101, 100);
        f.Host.Attack("atk:npc:1", run: true);
        f.Run(1200);
        Assert.IsNull(f.Host.AttackRun, "the run is over");
        Assert.AreEqual(1, f.Feet.IdleRestarts, "once, for the done run");
        using var g = new Fixture();
        g.Feet.Npc = new(101, 100);
        g.Host.Attack("atk:npc:1", run: true);
        g.Run(100);
        Assert.IsTrue(g.Host.EndAttack("test"));
        g.Run(1200);
        Assert.AreEqual(0, g.Feet.IdleRestarts, "an end from outside is no stepper end");
    }

    [TestMethod]
    public void AnAttackFromFarWalksNextToTheTargetThenSwingsAndEndAttackKillsARunAndStopsItsWalk()
    {
        using var f = new Fixture();
        f.Feet.Npc = new(130, 100);
        f.Host.Attack("atk:npc:1", run: true);
        f.Run(200);
        Assert.IsTrue(f.Host.AttackWalking, "the run holds the hero's walk goal above the attack");
        f.Feet.Following = new(129, 100);
        Assert.IsTrue(f.Host.EndAttack("test"));
        Assert.IsNull(f.Host.AttackRun);
        Assert.IsTrue(f.Feet.Stops.Any(s => s.Destination == new CellCoord(129, 100)), "the attack's walk stops with it");
        Assert.IsFalse(f.Host.EndAttack("again"));
        using var g = new Fixture();
        g.Feet.Npc = new(130, 100);
        g.Host.Attack("atk:npc:1", run: true);
        g.Run(5_000);
        Assert.AreEqual(new CellCoord(129, 100), g.Feet.Tile, "the hero stands next to the target");
        CollectionAssert.AreEqual(new[] { "swing", "hit" }, g.Feet.Attacks);
    }

    // ARC-DEV-182 (MIG13 S12b): the hero's held throw as a run of the table.

    [TestMethod]
    public void AThrowStartsGoalThirtySevenAtPriorityThreeAndThrowsAtTheActionFrame()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Throw("kit:7", new(104, 100)));
        Assert.AreEqual(GoalType.ThrowItem, f.Host.ThrowRun!.Bottom.Goal);
        Assert.IsTrue(AreaHeroRunsHost.IsHeroRun(f.Host.ThrowRun));
        Assert.AreEqual(3, f.Host.HighestPriority);
        f.Run(200);
        CollectionAssert.AreEqual(new[] { "begin kit:7 104,100" }, f.Feet.Throws, "the swing began, the action frame is 300 ms away");
        f.Run(200);
        CollectionAssert.AreEqual(new[] { "begin kit:7 104,100", "throw" }, f.Feet.Throws);
        f.Run(500);
        CollectionAssert.AreEqual(new[] { "begin kit:7 104,100", "throw", "ends Thrown" }, f.Feet.Throws);
        Assert.IsNull(f.Host.ThrowRun, "the run is over after the rest of the animation");
    }

    // ARC-DEV-317 (MIG14 S9b): an attack and a throw saved between their swing's start and its action frame: the loaded run's next step is the hit (or the throw) at the saved due time, with no second swing (the
    // swing was paid at its start; the viewer replays its animation and charges nothing), and the run ends as it would have.
    [TestMethod]
    public void AnAttackSavedInItsSwingHitsOnceAfterTheLoadWithoutASecondSwing()
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        f.Feet.Npc = new(101, 100);
        f.Host.Attack("atk:npc:1", run: true);
        f.Run(200);
        CollectionAssert.AreEqual(new[] { "swing" }, f.Feet.Attacks);
        using var g = new Fixture(ConversationSessionFixture.SaveAndLoad(f.Session));
        g.Feet.Npc = f.Feet.Npc;
        Assert.AreEqual(GoalType.AttemptAttack, g.Host.AttackRun!.Top.Goal);
        g.Run(200);
        CollectionAssert.AreEqual(new[] { "hit" }, g.Feet.Attacks, "the hit at the saved action frame, no new swing");
        g.Run(500);
        Assert.IsNull(g.Host.AttackRun);
    }

    [TestMethod]
    public void AThrowSavedInItsSwingThrowsAfterTheLoadAndEnds()
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        Assert.IsTrue(f.Host.Throw("kit:7", new(104, 100), count: 5));
        Assert.AreEqual(5, f.Host.ThrowRun!.Bottom.Count, "a partial lift's units ride in the frame");
        f.Run(200);
        CollectionAssert.AreEqual(new[] { "begin kit:7 104,100" }, f.Feet.Throws);
        using var g = new Fixture(ConversationSessionFixture.SaveAndLoad(f.Session));
        Assert.AreEqual(5, g.Host.ThrowRun!.Bottom.Count, "the loaded frame keeps the units");
        g.Run(700);
        CollectionAssert.AreEqual(new[] { "throw", "ends Thrown" }, g.Feet.Throws);
        Assert.IsNull(g.Host.ThrowRun);
    }

    [TestMethod]
    public void ACutThrowEndsItsRunAndClearsTheSwing()
    {
        using var f = new Fixture();
        f.Host.Throw("kit:7", new(104, 100));
        f.Run(100);
        Assert.IsTrue(f.Host.EndThrow("test"));
        Assert.IsNull(f.Host.ThrowRun);
        Assert.IsTrue(f.Feet.Throws.Contains("ends ActionRefused"), "an interrupted throw clears the pose and leaves the item in the pack");
        Assert.IsFalse(f.Host.EndThrow("again"));
    }

    // ARC-DEV-183 (MIG13 S12c): the hero's cast as a run of the table.

    [TestMethod]
    public void ACastStartsGoalTwentySixThatBecomesTwentySevenAndReleasesAtTheActionFrame()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Cast(7, "npc:1"));
        Assert.AreEqual(GoalType.CastSpell, f.Host.CastRun!.Bottom.Goal);
        Assert.IsTrue(AreaHeroRunsHost.IsHeroRun(f.Host.CastRun));
        f.Run(100);
        Assert.AreEqual(GoalType.AttemptSpell, f.Host.CastRun!.Bottom.Goal, "goal 26 replaced itself by goal 27 after the start");
        CollectionAssert.AreEqual(new[] { "start 7", "begin" }, f.Feet.Casts);
        f.Run(300);
        CollectionAssert.AreEqual(new[] { "start 7", "begin", "release" }, f.Feet.Casts);
        f.Run(500);
        CollectionAssert.AreEqual(new[] { "start 7", "begin", "release", "ends Popped" }, f.Feet.Casts);
        Assert.IsNull(f.Host.CastRun);
    }

    // Ledger R5760-1: the hero's cast eye candy is lit on the hero from the play's start until the goal pops, past the release, and a load in the middle goes on from the saved frame.
    [TestMethod]
    public void ACastLightsTheHeroWhileItPlaysAndALoadGoesOnFromTheSavedFrame()
    {
        const int Entry = 30; // the cast entry of spell 5
        // Ten frames of 50 ms, the action frame the seventh: the waits the ports above answer (300 ms, then 200 ms).
        AreaEyeCandyHost Overlay(GameSessionOwner session) => new(session, i => i == Entry ? new(0x1000, SpellEyeCandyFlags.Animates | SpellEyeCandyFlags.Foreground, -1, 5, (9, 8, 7), 0) : null, (art, parts) => new(10, 7, 50, 0, true, true));
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        f.Feet.CastEyeCandy = new(0x1000, Entry, -1);
        var overlay = Overlay(f.Session);
        Assert.IsTrue(f.Host.Cast(7, "npc:1"));
        Assert.AreEqual(0, overlay.Lights().Count(), "not before the play's start");
        f.Run(200);
        var light = overlay.Lights().Single();
        Assert.AreEqual((AreaHeroRunsHost.Hero, f.Host.CastRun!.Handle, 0, 5, ((byte)9, (byte)8, (byte)7)), (light.Owner, light.Handle, light.Slot, light.ArtNumber, light.Color));
        var saved = overlay.Shown().Single();
        Assert.IsTrue(saved.Eye.Frame is > 0 and < 7, $"the save is taken in the middle of the play, at frame {saved.Eye.Frame}");

        using var g = new Fixture(ConversationSessionFixture.SaveAndLoad(f.Session));
        var loaded = Overlay(g.Session);
        Assert.AreEqual((saved.Eye, light), (loaded.Shown().Single().Eye, loaded.Lights().Single()), "the frame and the light of the save");
        foreach (var (now, shown) in new[] { (f, overlay), (g, loaded) })
        {
            var last = saved.Eye.Frame;
            for (; now.Host.CastRun is not null; now.Run(20))
            {
                Assert.IsTrue(shown.Lights().Any(), $"lit after frame {last}");
                Assert.IsTrue(shown.Shown().Single().Eye.Frame >= last, "the frames go on");
                last = shown.Shown().Single().Eye.Frame;
            }
            Assert.IsTrue(last > 7, $"it played on past the release, to frame {last}");
            Assert.AreEqual((0, 0), (shown.Shown().Count(), shown.Lights().Count()), "both leave with the goal");
        }
        // A cut takes both at once.
        Assert.IsTrue(f.Host.Cast(8, "npc:1"));
        f.Run(200);
        Assert.AreEqual(1, overlay.Lights().Count());
        Assert.IsTrue(f.Host.EndCast("test"));
        Assert.AreEqual(0, overlay.Lights().Count());
    }

    // ARC-DEV-318 (MIG14 S9c): a cast queued beneath the playing one is a goal 26 at the bottom of the hero's casting run (0x44D9B0), played when the goals above it pop, first cast first; a save holds the queue with the run.
    [TestMethod]
    public void QueuedCastsGoBeneathThePlayingOneAndPlayInTheirOrderAlsoAfterALoad()
    {
        using var f = new Fixture(ConversationSessionFixture.CreateWithHero());
        Assert.AreEqual(SessionGoalFailure.NoRun, f.Host.QueueCast(8, "npc:1"), "no casting run to queue beneath");
        Assert.IsTrue(f.Host.Cast(7, "npc:1"));
        f.Run(100);
        Assert.AreEqual(SessionGoalFailure.None, f.Host.QueueCast(8, "npc:1"));
        Assert.AreEqual(SessionGoalFailure.None, f.Host.QueueCast(9, null));
        Assert.AreEqual(SessionGoalFailure.None, f.Host.QueueCast(8, "npc:2"), "a slot queued again replaces its frame");
        CollectionAssert.AreEqual(new int?[] { 8, 9, 7 }, f.Host.CastRun!.Frames.Select(x => x.SpellRun).ToArray());
        Assert.AreEqual("npc:2", f.Host.CastRun!.Bottom.Target);
        using var g = new Fixture(ConversationSessionFixture.SaveAndLoad(f.Session));
        CollectionAssert.AreEqual(new int?[] { 8, 9, 7 }, g.Host.CastRun!.Frames.Select(x => x.SpellRun).ToArray(), "the loaded run keeps its queue");
        g.Run(2000);
        CollectionAssert.AreEqual(new[] { "release", "ends Popped", "start 9", "begin", "release", "ends Popped", "start 8", "begin", "release", "ends Popped" }, g.Feet.Casts);
        Assert.IsNull(g.Host.CastRun);
        Assert.IsTrue(g.Host.Cast(10, null));
        g.Run(100);
        Assert.AreEqual(SessionGoalFailure.None, g.Host.QueueCast(11, null));
        Assert.IsTrue(g.Host.EndCast("test"));
        Assert.AreEqual("interrupted test", g.Feet.Casts[^1], "the playing cast at the top is the one cut");
    }

    [TestMethod]
    public void ACutCastEndsItsRunAndTellsTheCastHost()
    {
        using var f = new Fixture();
        f.Host.Cast(7, "npc:1");
        f.Run(100);
        Assert.IsTrue(f.Host.EndCast("test"));
        Assert.IsNull(f.Host.CastRun);
        Assert.IsTrue(f.Feet.Casts.Contains("interrupted test"));
        Assert.IsFalse(f.Host.EndCast("again"));
    }

    // ARC-DEV-184 (MIG13 S12d): the hero's pick pocket as a run of the table.

    [TestMethod]
    public void APickPocketStartsGoalThirtyThreeThatBecomesEightySixAndAsksForTheAttempt()
    {
        using var f = new Fixture();
        f.Feet.Npc = new(101, 100);
        Assert.IsTrue(f.Host.PickPocket("pp:npc:1", "item:1", plant: false));
        Assert.AreEqual(GoalType.UseSkill, f.Host.SkillRun!.Bottom.Goal);
        Assert.IsTrue(AreaHeroRunsHost.IsHeroRun(f.Host.SkillRun));
        f.Run(300);
        CollectionAssert.AreEqual(new[] { "face", "attempt item:1 plant=False" }, f.Feet.Skills);
        Assert.IsNull(f.Host.SkillRun, "the run is over once the attempt was asked for");
    }

    [TestMethod]
    public void APickLockStartsGoalThirtyThreeWithSkillFourteenAndAsksForThePick()
    {
        using var f = new Fixture();
        f.Feet.Npc = new(101, 100);
        Assert.IsTrue(f.Host.PickLock("door:1", "item:picks"));
        Assert.AreEqual(AiExecutorRules.PickLocksSkill, f.Host.SkillRun!.Bottom.Skill);
        f.Run(300);
        CollectionAssert.AreEqual(new[] { "face", "pick item:picks" }, f.Feet.Skills);
        Assert.IsNull(f.Host.SkillRun);
    }

    [TestMethod]
    public void ACutPickPocketEndsItsRun()
    {
        using var f = new Fixture();
        f.Feet.Npc = new(130, 100);
        f.Host.PickPocket("pp:npc:1", "item:1", plant: true);
        f.Run(100);
        Assert.IsNotNull(f.Host.SkillRun);
        Assert.IsTrue(f.Host.EndSkill("test"));
        Assert.IsNull(f.Host.SkillRun);
        Assert.IsFalse(f.Host.EndSkill("again"));
    }

    // ARC-DEV-187 (MIG13 S13a): the hero's stun is goal 57 of the owner pc; it interrupts the walk and its first step ends it and clears the bit.

    private sealed class StunPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    [TestMethod]
    public void AHeroStunInterruptsTheWalkAndItsFirstStepEndsItAndClearsTheBit()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        Assert.IsNotNull(f.Host.WalkRun);
        var started = f.Session.StartGoal(new("pc", GoalStarters.Stun, AiExecutorRules.StunFrame(8)), new StunPorts());
        Assert.IsTrue(started.Started);
        foreach (var end in started.Ended) f.Host.EndNodes(end, "stun");
        Assert.IsNull(f.Host.WalkRun, "the stun (level 4) interrupted the walk");
        Assert.IsNotNull(f.Host.StunRun);
        Assert.IsTrue(AreaHeroRunsHost.IsHeroRun(f.Host.StunRun!));
        f.Run(200);
        Assert.IsNull(f.Host.StunRun, "the stun's first step ended it (no stun animation is read)");
        Assert.AreEqual(1, f.Feet.StunEnds);
    }

    // ARC-COMBAT-1741: with a stunned ART the stun nodes keep the run alive; it ends, and clears the bit, when they say so.
    [TestMethod]
    public void AHeroStunWithAStunnedArtLastsAsLongAsTheNodesPlayItAndThenClearsTheBit()
    {
        using var f = new Fixture();
        f.Feet.StunPlays = 3;
        Assert.IsTrue(f.Session.StartGoal(new("pc", GoalStarters.Stun, AiExecutorRules.StunFrame(8)), new StunPorts()).Started);
        f.Run(120);
        Assert.IsNotNull(f.Host.StunRun, "the stun is still playing");
        Assert.AreEqual(0, f.Feet.StunEnds, "the bit stays set while the stun plays");
        f.Run(2000);
        Assert.IsNull(f.Host.StunRun, "the stun ended after its plays");
        Assert.AreEqual(4, f.Feet.StunSteps, "three playing steps and the step that ended it");
        Assert.AreEqual(1, f.Feet.StunEnds);
    }

    // Ledger R6881-1: a stun lost on a lying hero ends at its first step with its bit, and none of its nodes plays.
    [TestMethod]
    public void AStunLostOnALyingHeroEndsAtItsFirstStep()
    {
        using var f = new Fixture();
        (f.Feet.StunPlays, f.Feet.LosesStun) = (3, true);
        Assert.IsTrue(f.Session.StartGoal(new("pc", GoalStarters.Stun, AiExecutorRules.StunFrame(8)), new StunPorts()).Started);
        f.Run(120);
        Assert.IsNull(f.Host.StunRun);
        Assert.AreEqual((0, 1), (f.Feet.StunSteps, f.Feet.StunEnds));
    }

    [TestMethod]
    public void ACutStunStillRunsItsEndNode()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Session.StartGoal(new("pc", GoalStarters.Stun, AiExecutorRules.StunFrame(8)), new StunPorts()).Started);
        f.Host.LoseAll("view left");
        Assert.IsNull(f.Host.StunRun);
        Assert.AreEqual(1, f.Feet.StunEnds, "a stun cut short (a reset, a quick load) clears the bit through its end node");
    }

    // ARC-DEV-189 (MIG13 S13c): the hero's knock-down (62), get-up (63) and dying (31) runs: the viewer's fall and get-up animation are their feet.

    [TestMethod]
    public void AHeroKnockDownForcesTheFallInterruptsTheWalkAndEndsWhenItLies()
    {
        using var f = new Fixture();
        f.Host.Walk(Goal, false);
        var started = f.Session.StartGoal(new("pc", GoalStarters.KnockDown, AiExecutorRules.KnockDownFrame()), new StunPorts());
        Assert.IsTrue(started.Started);
        foreach (var end in started.Ended) f.Host.EndNodes(end, "knock-down");
        Assert.IsNull(f.Host.WalkRun, "the knock-down (level 5 then 3) interrupted the walk");
        Assert.IsTrue(AreaHeroRunsHost.IsHeroRun(f.Host.DownRun!));
        f.Run(200);
        Assert.IsNotNull(f.Host.DownRun, "the run waits while the fall plays");
        Assert.IsTrue(f.Feet.Forced, "the fall is forced (a knock-down result leaves the hero conscious)");
        Assert.IsTrue(AiExecutorRules.FallStarted(f.Host.DownRun!.Bottom), "a kill now finds the hero in its fall (R5781-1), as an NPC");
        f.Feet.FellDown = true;
        f.Run(200);
        Assert.IsNull(f.Host.DownRun, "the run ends when the hero lies");
        Assert.IsFalse(f.Feet.Forced, "the forced fall is released: an unconscious hero stays down by its life state, a conscious one gets up");
    }

    // Ledger R6875-1 (0x426F10): a walk ordered in a cut fall takes no step until the hero stands, then goes on.
    [TestMethod]
    public void AnOrderInACutFallWaitsForTheGetUp()
    {
        using var f = new Fixture();
        f.Feet.Rises = HeroOrderRise.Rising;
        f.Host.Walk(Goal, false);
        f.Run(400);
        Assert.IsNotNull(f.Host.WalkRun, "the order stays on the table");
        Assert.AreEqual(0, f.Feet.Steps.Count + f.Feet.Plans.Count);
        f.Feet.Rises = HeroOrderRise.Stands;
        f.Run(400);
        Assert.IsTrue(f.Feet.Steps.Count > 0, "the hero stands and walks");
    }

    [TestMethod]
    public void AnOrderWhoseGetUpIsRefusedEnds()
    {
        using var f = new Fixture();
        f.Feet.Rises = HeroOrderRise.Refused;
        f.Host.Walk(Goal, false);
        f.Run(400);
        Assert.IsNull(f.Host.WalkRun, "a run that waited on would hold the round for ever");
        Assert.AreEqual(0, f.Feet.Steps.Count);
    }

    [TestMethod]
    public void AHeroGetUpEndsWhenTheHeroStandsAndDyingEndsAtItsFirstStep()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Session.StartGoal(new("pc", GoalStarters.Generic, AiExecutorRules.GetUpFrame()), new StunPorts()).Started);
        f.Run(200);
        Assert.IsNotNull(f.Host.DownRun, "the get-up waits for the animation");
        f.Feet.StandsUp = true;
        f.Run(200);
        Assert.IsNull(f.Host.DownRun);
        Assert.IsTrue(f.Session.StartGoal(new("pc", GoalStarters.Generic, AiExecutorRules.DyingFrame(7)), new StunPorts()).Started);
        f.Feet.FellDown = true;
        f.Run(200);
        Assert.IsNull(f.Host.DownRun, "dying ends once the hero lies: the death flow reads the life state");
    }

    // ARC-COMBAT-1741: the dying goal lasts while the viewer plays the hero's fall, so the death cover counts from its end; a viewer that cannot play it ends the goal at once.
    [TestMethod]
    public void TheHeroDyingGoalWaitsForTheFallToEnd()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Session.StartGoal(new("pc", GoalStarters.Generic, AiExecutorRules.DyingFrame(7)), new StunPorts()).Started);
        f.Run(200);
        Assert.IsNotNull(f.Host.DownRun, "the dying animation is playing");
        f.Run(400);
        Assert.IsNotNull(f.Host.DownRun, "and keeps the goal on the table");
        Assert.AreEqual(0, f.Feet.DyingEnds, "ARC-MAGIC-3592: no end while the fall plays");
        f.Feet.FellDown = true;
        f.Run(200);
        Assert.IsNull(f.Host.DownRun, "the goal ends with the animation");
        Assert.AreEqual(1, f.Feet.DyingEnds, "ARC-MAGIC-3592: the end is told once (0x42FF40)");

        f.Feet.FellDown = false; f.Feet.MayWait = false;
        Assert.IsTrue(f.Session.StartGoal(new("pc", GoalStarters.Generic, AiExecutorRules.DyingFrame(7)), new StunPorts()).Started);
        f.Run(200);
        Assert.IsNull(f.Host.DownRun, "a hero the viewer cannot draw falling dies at once");
        Assert.AreEqual(2, f.Feet.DyingEnds, "ARC-MAGIC-3592: an unplayable fall reaches the end too");

        f.Feet.MayWait = true;
        Assert.IsTrue(f.Session.StartGoal(new("pc", GoalStarters.Generic, AiExecutorRules.DyingFrame(7)), new StunPorts()).Started);
        f.Run(100);
        f.Session.KillGoals("pc");
        f.Feet.FellDown = true;
        f.Run(200);
        Assert.AreEqual(2, f.Feet.DyingEnds, "ARC-MAGIC-3592: a run cut short never reaches the end");
    }

    [TestMethod]
    public void AKnockDownOrGetUpTheViewerCannotPlayEndsInsteadOfWaitingForever()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Session.StartGoal(new("pc", GoalStarters.KnockDown, AiExecutorRules.KnockDownFrame()), new StunPorts()).Started);
        f.Feet.MayWait = false;
        f.Run(200);
        Assert.IsNull(f.Host.DownRun);
        Assert.IsFalse(f.Feet.Forced);
        Assert.IsTrue(f.Session.StartGoal(new("pc", GoalStarters.Generic, AiExecutorRules.GetUpFrame()), new StunPorts()).Started);
        f.Run(200);
        Assert.IsNull(f.Host.DownRun, "a get-up the hero cannot make (held, short of action points) leaves the table at its step");
    }

    [TestMethod]
    public void ACutKnockDownReleasesTheForcedFall()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Session.StartGoal(new("pc", GoalStarters.KnockDown, AiExecutorRules.KnockDownFrame()), new StunPorts()).Started);
        f.Run(100);
        Assert.IsTrue(f.Feet.Forced);
        f.Host.LoseAll("view left");
        Assert.IsFalse(f.Feet.Forced);
    }

    // ARC-DEV-176 (MIG13 S11d): the door goals 38 turns into belong to the hero's use run.

    [TestMethod]
    public void TheDoorGoalsOfTheOpenerPcAreHeroUseRuns()
    {
        foreach (var goal in new[] { GoalType.OpenDoor, GoalType.AttemptOpenDoor, GoalType.CloseDoor, GoalType.AttemptCloseDoor })
        {
            var run = new GoalRun("pc", default, new GoalFrame(goal, "door"));
            Assert.IsTrue(AreaHeroRunsHost.IsHeroUse(run), goal.ToString());
            Assert.IsTrue(AreaHeroRunsHost.IsHeroRun(run));
            Assert.IsFalse(AreaHeroRunsHost.IsHeroUse(new GoalRun("npc:1", default, new GoalFrame(goal, "door"))), "an NPC opener's run is not the hero's");
        }
    }

    [TestMethod]
    [DataRow(0, 2, DisplayName = "a map exit whose target is the cell to stand on")]
    [DataRow(1, 1, DisplayName = "a Shift use: next to the object")]
    [DataRow(2, 2)]
    [DataRow(5, 2)]
    public void AUsesApproachLooksInTheRangeTheGoalAsksFor(int asked, int range) => Assert.AreEqual(range, AreaUseRule.ApproachRange(asked));
}
