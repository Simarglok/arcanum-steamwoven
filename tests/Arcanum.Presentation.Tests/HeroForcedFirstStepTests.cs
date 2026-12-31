using System.Collections.Immutable;
using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Arcanum.World.Tests;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-WORLD-5698 (0x426040 over 0x426560, ledger WO6): the walk of a hero that a cut push left off its tile's centre, over the shared hero adapter, the real grid actor and the goal table. The hero stands at (10, 10), faces +Y and is
/// sent to +X. Invented evidence, no original data.
/// </summary>
[TestClass]
public sealed class HeroForcedFirstStepTests
{
    private static readonly CellCoord Start = new(10, 10), Ahead = new(10, 11), Goal = new(16, 10);

    private static AreaStepSnapshot Steps(CellCoord? blocked)
    {
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 64; x++) for (var y = 0; y < 64; y++)
            terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, blocked == new CellCoord(x, y) ? CardinalTraversalDisposition.Blocked : CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        return new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain,
            new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
    }

    private sealed class Fixture : IDisposable, IAreaHeroPushLive
    {
        public GameSessionOwner Session { get; } = ConversationSessionFixture.CreateWithHero();
        public DiagnosticGridActor Actor { get; } = new();
        public QuestHeroLive Live { get; }
        public List<CellCoord> Trail { get; } = [];
        public CellCoord? Critter;
        public int Charged;
        private readonly FrameStep _step;
        private int _frame;

        public Fixture(RuleMode rules, (int X, int Y) offset, CellCoord? wall = null, CellCoord? critter = null, NeighborDirection facing = NeighborDirection.YPlus, CellCoord? start = null, GaitTiming? timing = null)
        {
            Session.SelectRules(rules);
            Critter = critter;
            Actor.AreaOccupancy = () => new AreaOccupancy([], Critter is { } at ? [at] : []);
            Actor.AreaCrittersPass = () => true;
            Actor.AreaStepCharge = (_, _) => { Charged++; return null; };
            Actor.AreaGaitTiming = timing;
            Actor.Configure(Steps(wall), SimulationTime.At(0), timing is null ? StepDuration.Of(1, 4) : null, chart: new AreaChart(0, 0, start ?? Start, "TEST"), start: start ?? Start, facing: facing);
            Live = new QuestHeroLive(Session, Actor, _ => null, _ => false, _ => { if (Trail.Count == 0 ? At != Start : Trail[^1] != At) Trail.Add(At); }) { Push = new AreaHeroPush(this) };
            _step = new FrameStep(Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null), null, null, null, null, null, () => Live.Runs) };
            if (offset != (0, 0)) Actor.LeaveOffCentre(offset);
        }

        public CellCoord At => ((AreaGridSession)Actor.Session!).State.CommittedCell;
        public AiHeroPlan Plan(CellCoord to, bool straight = false) => Live.Adapter.PlanOwnWalk(to, running: false, straight);
        public bool Walking => Session.QueryGoals().InUseCount > 0;
        public HeroWalkRunResult Click(CellCoord to) => Live.Runs.Walk(to, false);
        // Frames of the scenario kit: a twentieth of a second each.
        public void Run(int frames) { for (var i = 0; i < frames; i++) { _step.AdvanceHost(50); Live.Frame(++_frame); } }
        public void Dispose() => Session.Dispose();

        DiagnosticGridActor IAreaHeroPushLive.Actor => Actor;
        bool IAreaHeroPushLive.TransferPending => false;
        void IAreaHeroPushLive.WriteLocation(AreaGridSession grid, CellCoord chart) { }
        void IAreaHeroPushLive.Entered(MapEntry entry) { }
        void IAreaHeroPushLive.Moved() { }
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void OffTheCentreTheFirstStepIsForcedAlongTheFacingInBothModes(RuleMode rules)
    {
        using var f = new Fixture(rules, (20, -10));
        var plan = f.Plan(Goal);
        Assert.AreEqual((AiHeroPlanOutcome.Found, false), (plan.Outcome, plan.Straight));
        Assert.AreEqual(Ahead, plan.Steps[0]);
        Assert.AreNotEqual(Goal, plan.Steps[^1], "the last step falls off");
        Assert.AreEqual(1, AiExecutorRules.Distance(plan.Steps[^1], Goal));
        Assert.AreEqual(HeroWalkRunResult.Started, f.Click(Goal));
        f.Run(100);
        Assert.AreEqual((Ahead, Goal), (f.Trail[0], f.At), "it plans again one tile short and arrives");
        Assert.AreEqual((0, 0), f.Actor.Rest);
        Assert.IsFalse(f.Walking);
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void TheNextWalkAfterALoadIsTheOneBeforeTheSave(RuleMode rules)
    {
        // ARC-WORLD-5697: the loaded hero's first step is forced as the saved one's would be.
        using var before = new Fixture(rules, (20, -10));
        AreaHeroOffset.Record(before.Session, before.Actor, null);
        using var loaded = ConversationSessionFixture.SaveAndLoad(before.Session);
        using var after = new Fixture(rules, (0, 0));
        AreaHeroOffset.Restore(loaded, after.Actor);
        CollectionAssert.AreEqual(before.Plan(Goal).Steps.ToArray(), after.Plan(Goal).Steps.ToArray());
        Assert.AreEqual(HeroWalkRunResult.Started, after.Click(Goal));
        after.Run(100);
        Assert.AreEqual((Ahead, Goal, (0, 0)), (after.Trail[0], after.At, after.Actor.Rest));
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void OnTheCentreThePlanIsThePlainOne(RuleMode rules)
    {
        using var f = new Fixture(rules, (0, 0), critter: Ahead);
        CollectionAssert.AreEqual(Enumerable.Range(11, 6).Select(x => new CellCoord(x, 10)).ToArray(), f.Plan(Goal).Steps.ToArray());
        CollectionAssert.AreEqual(f.Live.Adapter.PlanWalk(Goal, false, false).Steps.ToArray(), f.Plan(Goal).Steps.ToArray());
    }

    // A walk ART whose ten frames each move the hero (x, y) pixels along +X (screen down and left); the other ways stand still, so their steps end on the centre.
    private static GaitTiming Timing(int x, int y)
    {
        var frames = new StrideFrames(Enumerable.Range(0, 80).Select(i => i / 10 == (int)NeighborDirection.XPlus ? (-x, y) : (0, 0)));
        var stride = new GaitStride(10, 17, 10 * x, 10 * y, 15 * x) { Frames = frames };
        return new(stride, stride, GaitTiming.BaseSpeed);
    }

    // The hero walks along +X and is sent elsewhere as it enters its second tile: the cells it enters from there.
    private static (Fixture Fixture, CellCoord[] After) Retargeted(RuleMode rules, int x, int y, CellCoord to, CellCoord? critter = null)
    {
        var f = new Fixture(rules, (0, 0), timing: Timing(x, y));
        f.Click(new(17, 10));
        for (var i = 0; i < 100 && f.Trail.Count < 2; i++) f.Run(1);
        Assert.AreEqual(new CellCoord(12, 10), f.Trail[^1]);
        f.Critter = critter;
        f.Click(to);
        f.Run(120);
        return (f, [.. f.Trail.Skip(2)]);
    }

    // Ledger R5747-1: frames of (12, 6) pass the centre 40, 20 by (8, 4), so the retarget plans off the centre; frames of (10, 5) meet it.
    [TestMethod]
    [DataRow(RuleMode.Original, 12, 6, true)]
    [DataRow(RuleMode.Original, 10, 5, false)]
    [DataRow(RuleMode.Steamwoven, 12, 6, false)]
    [DataRow(RuleMode.Steamwoven, 10, 5, false)]
    public void ARetargetedWalkGoesOneMoreTileStraightOnUnderOriginalWhenItsStridePassesTheCentre(RuleMode rules, int x, int y, bool straightOn)
    {
        var (f, after) = Retargeted(rules, x, y, new(12, 16));
        using (f)
        {
            Assert.AreEqual(straightOn ? new CellCoord(13, 10) : new(12, 11), after[0], string.Join(' ', after));
            Assert.IsTrue(after.Skip(1).All(cell => cell.Y > 10), "one tile, then the turn: " + string.Join(' ', after));
            Assert.AreEqual((new CellCoord(12, 16), (0, 0), false), (f.At, f.Actor.Rest, f.Walking));
        }
    }

    // The tile straight on is the clicked one itself, or a critter came onto it since the first plan.
    [TestMethod]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    public void ARetargetWhoseTileStraightOnRefusesTheStepLosesTheClickUnderOriginalAlone(RuleMode rules, bool critter)
    {
        var to = critter ? new CellCoord(12, 16) : new(13, 10);
        var (f, after) = Retargeted(rules, 12, 6, to, critter ? new(13, 10) : null);
        using (f)
        {
            Assert.AreEqual(rules == RuleMode.Original ? new CellCoord(12, 10) : to, f.At, string.Join(' ', after));
            Assert.IsFalse(f.Walking);
            f.Click(new(10, 14));
            f.Run(100);
            Assert.AreEqual(new CellCoord(10, 14), f.At, "the next click plans from the centre");
        }
    }

    // A refused forced step is free, a walked tile is paid once (0x4B7790 stores the cost and takes none, 0x433270 and the end step spare the local PC).
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void ARefusedForcedStepChargesNoStep(RuleMode rules)
    {
        foreach (var (wall, critter) in new (CellCoord?, CellCoord?)[] { (Ahead, null), (null, Ahead) })
        {
            using var f = new Fixture(rules, (20, -10), wall, critter);
            f.Click(Goal);
            f.Run(100);
            Assert.AreEqual(rules == RuleMode.Original ? 0 : 6, f.Trail.Count);
            Assert.AreEqual(f.Trail.Count, f.Charged);
        }
    }

    [TestMethod]
    public void AnApproachsWalkHasNoForcedStep()
    {
        using var f = new Fixture(RuleMode.Original, (20, -10));
        Assert.AreEqual(new CellCoord(11, 10), f.Live.Adapter.PlanWalk(Goal, false, false).Steps[0]);
    }

    [TestMethod]
    public void TheSecondTryIsTheStraightLineFromTheForcedTile()
    {
        // The goal's own tile refuses every step onto it: the search finds nothing, the straight line is not tested.
        using var f = new Fixture(RuleMode.Original, (20, -10), wall: Goal);
        var plan = f.Plan(Goal);
        Assert.AreEqual((AiHeroPlanOutcome.Found, true), (plan.Outcome, plan.Straight));
        Assert.AreEqual(Ahead, plan.Steps[0]);
        Assert.AreEqual(6, plan.Steps.Length, "six tiles from the forced one, the last fallen off, and the forced step");
        Assert.IsTrue(f.Plan(new(16, 14), straight: true).Straight, "a run that holds the straight line keeps it");
    }

    // The forced tile is terrain that refuses the step, or the clicked tile itself: both tries fail.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UnderOriginalARefusedForcedStepLosesTheClickForASecondAndTheNextClickWalks(bool wall)
    {
        using var f = new Fixture(RuleMode.Original, (20, -10), wall ? Ahead : null);
        var first = wall ? Goal : Ahead;
        Assert.AreEqual(AiHeroPlanOutcome.NoPath, f.Plan(first).Outcome);
        f.Click(first);
        f.Run(10);
        Assert.AreEqual((Start, true), (f.At, f.Walking), "it stands and waits");
        f.Click(new(14, 10));
        f.Run(20);
        Assert.AreEqual((0, false), (f.Trail.Count, f.Walking), "the click in the wait is lost with it");
        Assert.AreEqual((0, 0), f.Actor.Rest, "the run's end node centres the hero");
        Assert.AreEqual(HeroWalkRunResult.Started, f.Click(first));
        f.Run(100);
        Assert.AreEqual(first, f.At, "the next click walks plainly");
    }

    [TestMethod]
    public void UnderOriginalACritterOnTheForcedTileEndsTheWalkAtOnceAndTheNextClickWalks()
    {
        using var f = new Fixture(RuleMode.Original, (20, -10), critter: Ahead);
        Assert.AreEqual(AiHeroPlanOutcome.StepRefused, f.Plan(Goal).Outcome);
        Assert.AreEqual(AiHeroPlanOutcome.NoPath, f.Plan(Ahead).Outcome, "on the clicked tile both tries fail");
        f.Click(Goal);
        f.Run(2);
        Assert.AreEqual((false, (0, 0), 0), (f.Walking, f.Actor.Rest, f.Trail.Count), "no wait");
        f.Click(Goal);
        f.Run(100);
        Assert.AreEqual(Goal, f.At);
    }

    [TestMethod]
    public void InSteamwovenARefusedForcedStepTakesTheOrdinaryRoute()
    {
        foreach (var (wall, critter, goal) in new (CellCoord?, CellCoord?, CellCoord)[] { (Ahead, null, Goal), (null, Ahead, Goal), (null, null, Ahead) })
        {
            using var f = new Fixture(RuleMode.Steamwoven, (20, -10), wall, critter);
            CollectionAssert.AreEqual(f.Live.Adapter.PlanWalk(goal, false, false).Steps.ToArray(), f.Plan(goal).Steps.ToArray());
            f.Click(goal);
            f.Run(100);
            Assert.AreEqual((goal, (0, 0)), (f.At, f.Actor.Rest));
        }
    }

    // Ledger WO3, WO6: a retarget at every step (the held button) costs one tile straight on, then the hero turns to where it is sent; the offset is gone at the turn.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void AWalkRetargetedAtEveryStepTurnsAfterTheForcedOne(RuleMode rules)
    {
        using var f = new Fixture(rules, (20, -10));
        f.Click(new(24, 10));
        for (var i = 0; i < 12; i++) { f.Run(3); f.Click(new(24, 10 + i % 2)); }
        Assert.AreEqual(Ahead, f.Trail[0]);
        Assert.IsTrue(f.Trail.Count > 2 && f.Trail[1].X > Ahead.X && f.Trail.All(cell => cell.Y <= Ahead.Y), string.Join(' ', f.Trail));
        Assert.AreEqual((0, 0), f.Actor.Rest);
    }

    // A diagonal step also meets the critters on the two tiles beside it.
    [TestMethod]
    [DataRow(11, 10)]
    [DataRow(10, 11)]
    [DataRow(11, 11)]
    public void ACritterBesideADiagonalForcedStepRefusesItToo(int x, int y)
    {
        var goal = new CellCoord(10, 4);
        using var free = new Fixture(RuleMode.Original, (20, -10), facing: NeighborDirection.XPlusYPlus);
        Assert.AreEqual(new CellCoord(11, 11), free.Plan(goal).Steps[0]);
        using var original = new Fixture(RuleMode.Original, (20, -10), critter: new(x, y), facing: NeighborDirection.XPlusYPlus);
        Assert.AreEqual(AiHeroPlanOutcome.StepRefused, original.Plan(goal).Outcome);
        using var ours = new Fixture(RuleMode.Steamwoven, (20, -10), critter: new(x, y), facing: NeighborDirection.XPlusYPlus);
        CollectionAssert.AreEqual(ours.Live.Adapter.PlanWalk(goal, false, false).Steps.ToArray(), ours.Plan(goal).Steps.ToArray());
    }

    // The held stick turns aside from a retarget on the way, which the forced tile straight on would lead into the obstacle.
    [TestMethod]
    [DataRow(RuleMode.Original, 12, 6)]
    [DataRow(RuleMode.Original, 10, 5)]
    [DataRow(RuleMode.Steamwoven, 12, 6)]
    public void AHeldStickWalksUpToAnObstacleAndRoundItWithoutAStand(RuleMode rules, int x, int y)
    {
        foreach (var wall in Enumerable.Range(12, 6))
        {
            using var f = new Fixture(rules, (0, 0), wall: new(wall, 10), timing: Timing(x, y));
            var grid = (AreaGridSession)f.Actor.Session!;
            var stick = new HeldStickWalk(() => new(f.Live.RouteSource(grid), (_, _) => false));
            var requests = new HeroRequestHost(f.Live.Adapter);
            var (stands, longest, frames) = (0, 0, 0);
            for (; frames < 400 && f.At.X < wall + 4; frames++)
            {
                var answer = stick.Frame(new(NeighborDirection.XPlus, f.Live.StickHeld, false, f.Live.Adapter.HeroTile!.Value, f.Live.Runs.WalkRun is not null, false), 1000 + 50 * frames);
                if (answer is { Action: HeroInputRules.HeldStickAction.Ask, Target: { } to }) requests.Apply(new WalkRequest(to, Ctrl: false, Held: true, Runs: false));
                f.Live.StickHeld = true;
                f.Run(1);
                longest = Math.Max(longest, stands = grid.State.Phase == MovementPhase.Settled ? stands + 1 : 0);
            }
            Assert.IsTrue(f.At.X >= wall + 4, $"{rules}, wall at {wall}: {string.Join(" ", f.Trail)}");
            Assert.IsTrue(longest <= 6, $"{rules}, wall at {wall}: he stands {longest * 50} ms");
            Assert.AreEqual(f.Trail.Count, f.Trail.Distinct().Count(), "no cell twice");
        }
    }

    // The stick's walk is a straight one; a click that only sent it elsewhere would stay so and stand before the wall.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void AClickUnderAHeldStickIsAWalkOfItsOwnRoundAnObstacle(RuleMode rules)
    {
        using var f = new Fixture(rules, (0, 0), wall: new(14, 10), timing: Timing(12, 6));
        var requests = new HeroRequestHost(f.Live.Adapter);
        f.Live.Adapter.Stick.Heard(new(1, 0), 1);
        requests.Apply(new WalkRequest(new(18, 10), Ctrl: false, Held: true, Runs: true));
        f.Live.StickHeld = true;
        f.Run(4);
        var steered = f.Live.Runs.WalkRun;
        requests.Apply(new WalkRequest(new(18, 10), Ctrl: false));
        Assert.IsTrue(!f.Live.StickHeld && f.Live.Adapter.Stick.Silent, "the stick is silent");
        Assert.AreNotSame(steered, f.Live.Runs.WalkRun, "the same tile, another walk");
        Assert.IsFalse(f.Live.Runs.WalkRunning, "a click without the run keys walks");
        f.Run(400);
        Assert.AreEqual(new CellCoord(18, 10), f.At, string.Join(" ", f.Trail));

        f.Live.Adapter.Stick.Heard(default, 0); f.Live.Adapter.Stick.Heard(new(-1, 0), 1);
        requests.Apply(new WalkRequest(new(10, 10), Ctrl: false, Held: true, Runs: false));
        f.Live.StickHeld = true;
        requests.Apply(new WalkRequest(new(20, 10), Ctrl: false, Repeat: true));
        Assert.IsTrue(f.Live.StickHeld && !f.Live.Adapter.Stick.Silent, "a repeat of the held mouse button is no new order");
    }

    [TestMethod]
    public void AClickOfAStunnedHeroUnderAHeldStickEndsNeitherTheStunNorTheHold()
    {
        using var f = new Fixture(RuleMode.Steamwoven, (0, 0));
        f.Live.Adapter.Stick.Heard(new(1, 0), 1);
        f.Live.StickHeld = true;
        f.Session.ApplyDamage(f.Session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Stun });
        Assert.IsNotNull(f.Live.Runs.StunRun, "he is stunned");
        Assert.AreNotEqual(HeroRequestOutcome.Done, new HeroRequestHost(f.Live.Adapter).Apply(new WalkRequest(new(18, 10), Ctrl: false)).Outcome);
        Assert.IsTrue(f.Live.Runs.StunRun is not null && f.Live.StickHeld && !f.Live.Adapter.Stick.Silent, "the stun goes on, and the press gave no order");
    }

    // The button is held on a thing, so each repeat asks for it anew, while the stick turns slowly.
    [TestMethod]
    public void ARepeatOfTheMouseButtonDoesNotMoveTheAngleATurnOfTheSilentStickCountsFrom()
    {
        using var f = new Fixture(RuleMode.Steamwoven, (0, 0));
        var adapter = f.Live.Adapter;
        bool Hears(double degrees) => adapter.Stick.Heard(new(Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180)), 1) != default;
        Assert.IsTrue(Hears(0));
        f.Live.StickHeld = true;
        adapter.EndSteering();
        adapter.Ordered(repeat: true);
        for (var degrees = 10; degrees <= 40; degrees += 10) { Assert.IsFalse(Hears(degrees), $"{degrees}"); adapter.EndSteering(); }
        Assert.IsTrue(Hears(46));
    }

    [TestMethod]
    public void TheMapsEdgeRefusesTheForcedStep()
    {
        CellCoord edge = new(10, 63), goal = new(16, 63);
        using var original = new Fixture(RuleMode.Original, (20, -10), facing: NeighborDirection.YPlus, start: edge);
        Assert.AreEqual(AiHeroPlanOutcome.NoPath, original.Plan(goal).Outcome);
        using var ours = new Fixture(RuleMode.Steamwoven, (20, -10), facing: NeighborDirection.YPlus, start: edge);
        Assert.AreEqual(new CellCoord(11, 63), ours.Plan(goal).Steps[0]);
    }
}
