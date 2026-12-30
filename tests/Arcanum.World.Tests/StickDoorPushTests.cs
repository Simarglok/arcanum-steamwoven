using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The gamepad's stick at a door: what a push opens, when, and how often it tries. A wall runs along the YPlus edges of the row y = 10, with the door on the edge of (10, 10).</summary>
[TestClass]
public sealed class StickDoorPushTests
{
    private const string Door = "oid:door";
    private const NeighborDirection Ahead = NeighborDirection.YPlus;
    private static readonly CellCoord Before = new(10, 10);
    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Static, null, index, index * 100L, new string('b', 64), 1);

    private sealed class Body(Func<AreaDoorHost> doors) : IAreaHeroRunsViewer
    {
        public bool May = true;
        public int Facing = (int)Ahead;
        public IAiDoorWorld Doors => doors();
        public bool MayStart() => May;
        public int HeroFacing => Facing;
        public bool TurnHolds => true;
        public void ShowFacing(int rotation) => Facing = rotation;
        public void SnapFacing(int rotation) => Facing = rotation;
        public CellCoord? HeroTile => Before;
        public bool HeroSettled => true;
        public bool HeroDown => false;
        public bool InRound => false;
        public int HeroEncumbrance => 0;
        public bool Walking(CellCoord destination) => false;
        public void StopWalking(CellCoord destination, string why) { }
        public void HeroStunEnds() { }
        public void HeroFalls(bool on) { }
        public bool HeroStateMayWait(bool getUp) => false;
        public void HeroDyingEnded() { }
        public bool HeroFellDown => false;
        public bool HeroStandsUp => true;
        public AiHeroPlan PlanWalk(CellCoord destination, bool running, bool straight) => new(AiHeroPlanOutcome.NoPath);
        public AiStepBlock StepBlocked(CellCoord from, CellCoord next, bool lastOfSegment) => AiStepBlock.Clear;
        public int BeginStep(CellCoord from, CellCoord next, bool running) => 0;
        public bool StepPending(CellCoord from, CellCoord to) => false;
        public bool FollowRoute(CellCoord destination) => false;
    }

    private sealed class Actions(Body body, AreaHeroRunsHost host) : IHeroActions
    {
        public HeroFacts Facts() => new(Before, body.Facing, true, host.HighestPriority, host.HasMainRun, false, false);
        public HeroInputOptions Options() => default;
        public bool SetWalkTarget(CellCoord tile, bool run, bool held, bool slows) => false;
        public void InterruptOrdinary(string why) { }
        public void StartTurn(int rotation) => host.Turn(rotation);
        public bool EndHeldWalk() => host.EndHeldWalk("test");
        public bool StartOpenDoor(string door) => host.OpenDoor(door);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly GameSessionOwner _session = ConversationSessionFixture.Create();
        private readonly FrameStep _step;
        private readonly HeroRequestHost _requests;
        private readonly AreaStepSnapshot _steps;
        private long _ms;

        public StickDoorPush Push { get; } = new();
        public AreaPortals Portals { get; }
        public AreaDoorHost Doors { get; }
        public Body Body { get; }
        public AreaHeroRunsHost Hero { get; }
        public List<AreaPortalUse> Told { get; } = [];
        public int Uses { get; private set; }
        public bool Stops { get; set; }
        public bool Trap { get; set; }
        public AreaGridSession Grid { get; private set; }

        public Fixture(int flags = 0, bool door = true, bool wall = true, bool wide = false)
        {
            AreaPortal Portal(int index, string entity, int x) => new(Key(index), entity, new(x, 10), new(OpenableKind.Portal, flags, 0, 0), new(door, 3, 7), 10, false, []);
            Portals = AreaPortals.Of(new(1), wide ? [Portal(1, Door, 10), Portal(2, "oid:other", 11)] : [Portal(1, Door, 10)]);
            Doors = new AreaDoorHost(_session, Portals, () => [], (_, _) => { })
            {
                HeroUse = _ => { Uses++; return true; }, HeroScript = _ => Stops, HeroNotice = (_, use) => Told.Add(use), HeroKnowsTrap = _ => Trap,
            };
            Body = new(() => Doors);
            Hero = new(_session, Body);
            _requests = new(new Actions(Body, Hero));
            _step = new FrameStep(_session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => Doors, new AreaAiGoalSteps(() => null), null, null, null, null, null, () => Hero) };
            var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
            for (var x = 0; x < 32; x++) for (var y = 0; y < 32; y++)
                terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
            var walls = new Dictionary<AreaStepCell, AreaStepWallEdge[]>();
            for (var x = 0; x < 32; x++)
                if (x == 10 || wide && x == 11) walls[new(x, 10)] = [new(Key(x - 9), new(x, 10), (int)Ahead, false, flags == 0 ? AreaStepEdgeRule.Pass : AreaStepEdgeRule.Block, "TEST", (int)Ahead)];
                else if (wall) walls[new(x, 10)] = [new(Key(100 + x), new(x, 10), (int)Ahead, false, AreaStepEdgeRule.Block, "TEST")];
            _steps = new(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain, new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), walls);
            Grid = At(Before);
        }

        private AreaGridSession At(CellCoord cell) => new(_steps, SimulationTime.At(0), StepDuration.Of(1, 4), chart: new AreaChart(0, 0, cell, "TEST"), start: cell);
        public void Stand(CellCoord cell) => Grid = At(cell);
        public bool Open => Doors.DoorOpen(Door);

        public StickDoorStep Hold(NeighborDirection direction, long ms = 20)
        {
            StickDoorStep step = default;
            for (long t = 0; t < ms; t += 20)
            {
                _step.AdvanceHost(20); _ms += 20;
                step = Push.Follow(Grid, Doors, Hero, _requests, direction, SimulationTime.At(_ms, 1000));
            }
            return step;
        }

        /// <summary>One frame in which no goal takes a step.</summary>
        public StickDoorStep Look(NeighborDirection direction) => Push.Follow(Grid, Doors, Hero, _requests, direction, SimulationTime.At(++_ms, 1000));

        public void LetGo(long ms = 20) { Push.Release(); for (long t = 0; t < ms; t += 20) { _step.AdvanceHost(20); _ms += 20; } }
        public CellCoord? Target(NeighborDirection direction) => HeroInputRules.HeldWalkTarget(StickDoorPush.StepCell(Grid), direction, Push.Before(Grid, Doors, direction, _ => true));
        public void Dispose() => _session.Dispose();
    }

    [TestMethod]
    public void AHeldPushOpensTheDoorOnceByTheDoorGoalAndThenTheStickWalksOn()
    {
        using var f = new Fixture();
        Assert.AreEqual(StickDoorMove.Stands, f.Hold(Ahead, 240).Move);
        Assert.IsFalse(f.Open || f.Uses > 0, "not before the push has lasted");
        for (var i = 0; i < 20 && !f.Open; i++) f.Hold(Ahead);
        Assert.IsTrue(f.Open);
        Assert.AreEqual(1, f.Uses, "the use node of the door goal charged and ran the scripts once");
        CollectionAssert.AreEqual(new[] { AreaPortalUse.Opened }, f.Told);
        Assert.AreEqual(StickDoorMove.Walks, f.Hold(Ahead).Move);
        Assert.AreEqual(1, f.Uses, "an open door is not used again");
    }

    [TestMethod]
    public void ATapOpensNothingAndTwoTapsAreNoPush()
    {
        using var f = new Fixture();
        for (var i = 0; i < 4; i++) { f.Hold(Ahead, 200); f.LetGo(100); }
        Assert.AreEqual((false, 0), (f.Open, f.Uses));
    }

    [TestMethod]
    public void AlongTheWallNothingOpens()
    {
        using var f = new Fixture();
        foreach (var way in new[] { NeighborDirection.XPlus, NeighborDirection.XMinus, NeighborDirection.YMinus, NeighborDirection.XPlusYMinus, NeighborDirection.XMinusYMinus })
            Assert.AreEqual(StickDoorMove.Walks, f.Hold(way, 600).Move, way.ToString());
        f.Stand(new(9, 10));
        foreach (var way in new[] { Ahead, NeighborDirection.XPlusYPlus, NeighborDirection.XPlus })
            Assert.AreEqual(StickDoorMove.Walks, f.Hold(way, 600).Move, $"one tile beside the door, {way}");
        Assert.AreEqual((false, 0), (f.Open, f.Uses));
    }

    [TestMethod]
    [DataRow(NeighborDirection.XPlusYPlus)]
    [DataRow(NeighborDirection.XMinusYPlus)]
    public void ASlantingPushBeforeTheDoorTurnsToItOpensItAndLeadsThrough(NeighborDirection aslant)
    {
        using var f = new Fixture();
        f.Body.Facing = (int)aslant;
        var step = f.Hold(aslant, 200);
        Assert.AreEqual((StickDoorMove.Stands, Ahead), (step.Move, step.Way));
        for (var i = 0; i < 30 && !f.Open; i++) step = f.Hold(aslant);
        Assert.AreEqual((int)Ahead, f.Body.Facing);
        step = f.Hold(aslant);
        Assert.AreEqual((true, 1, StickDoorMove.Through, Ahead), (f.Open, f.Uses, step.Move, step.Way));
    }

    [TestMethod]
    public void ASlantingPushThatComesFromElsewhereWaitsAtTheDoor()
    {
        using var f = new Fixture();
        f.Stand(new(9, 9));
        Assert.AreEqual(StickDoorMove.Walks, f.Hold(NeighborDirection.XPlusYPlus, 1000).Move);
        f.Stand(Before);
        f.Hold(NeighborDirection.XPlusYPlus, 200);
        Assert.AreEqual(0, f.Uses, "the time counts from the door on");
        f.LetGo();
        f.Stand(new(10, 9));
        f.Hold(Ahead, 1000);
        f.Stand(Before);
        f.Hold(Ahead, 60);
        Assert.AreEqual(1, f.Uses, "a straight walk into the door does not wait there");
    }

    [TestMethod]
    [DataRow(LockRules.LockedBit, AreaPortalUse.Locked)]
    [DataRow(LockRules.MagicallyHeldBit, AreaPortalUse.MagicallyHeld)]
    public void ADoorThatStaysShutTellsItOnceForEachPush(int flags, AreaPortalUse told)
    {
        using var f = new Fixture(flags);
        Assert.AreEqual(StickDoorMove.Stands, f.Hold(Ahead, 3000).Move);
        CollectionAssert.AreEqual(new[] { told }, f.Told);
        f.Hold(NeighborDirection.XPlusYPlus, 1000);
        Assert.AreEqual(1, f.Told.Count, "the stick slipped, the push is the same");
        f.LetGo();
        f.Hold(Ahead, 1000);
        Assert.AreEqual(2, f.Told.Count, "a new push asks again");
        Assert.IsFalse(f.Open);
    }

    [TestMethod]
    public void AKnownTrapIsLeftAloneAndOneNoticedNowIsNotTriedAgain()
    {
        using var f = new Fixture { Trap = true };
        Assert.AreEqual(StickDoorMove.Stands, f.Hold(Ahead, 1500).Move);
        Assert.AreEqual((false, 0), (f.Open, f.Uses));
        Assert.IsTrue(f.Hero.OpenDoor(Door), "the button still opens it");
        for (var i = 0; i < 20 && !f.Open; i++) f.Hold(Ahead);
        Assert.IsTrue(f.Open, "the held stick does not take the use from the hero");

        using var g = new Fixture { Stops = true };
        g.Hold(Ahead, 2000);
        Assert.AreEqual((false, 1), (g.Open, g.Uses));
    }

    [TestMethod]
    public void AWindowIsNoDoor()
    {
        using var f = new Fixture(door: false);
        Assert.AreEqual(StickDoorMove.Walks, f.Hold(Ahead, 1000).Move);
        Assert.AreEqual(0, f.Uses);
    }

    [TestMethod]
    public void ADoorThatClosedAgainOpensAgain()
    {
        using var f = new Fixture();
        f.Hold(Ahead, 600);
        Assert.AreEqual((true, 1), (f.Open, f.Uses));
        f.LetGo(8000);
        Assert.IsFalse(f.Open);
        f.Hold(Ahead, 600);
        Assert.AreEqual((true, 2), (f.Open, f.Uses));
        f.Hold(Ahead, 8000);
        Assert.IsTrue(f.Uses > 2, "also under a push that never ended");
    }

    [TestMethod]
    public void TheWalkAheadEndsBeforeAShutDoorAndGoesThroughAnOpenOne()
    {
        using var f = new Fixture();
        f.Stand(new(10, 7));
        Assert.AreEqual(Before, f.Target(Ahead));
        f.Stand(Before);
        Assert.IsNull(f.Target(Ahead));
        f.Hold(Ahead, 600);
        Assert.IsTrue(f.Target(Ahead) is { Y: > 11 });
    }

    [TestMethod]
    public void AWalkAskedForWhileTheDoorStoodOpenEndsWhenItShutsAndTheOneToTheDoorGoesOn()
    {
        using var f = new Fixture { Trap = true };
        f.Hero.Walk(Before, run: false, held: true);
        Assert.AreEqual(StickDoorMove.Stands, f.Look(Ahead).Move);
        Assert.IsNotNull(f.Hero.WalkRun, "the walk that ends before the door");
        f.Hero.Walk(new(10, 15), run: false, held: true);
        f.Look(Ahead);
        Assert.IsNull(f.Hero.WalkRun, "one that leads through the shut door");
    }

    [TestMethod]
    public void AHeroWhoMayNotActTriesNothingUntilHeMay()
    {
        using var f = new Fixture();
        f.Body.May = false;
        f.Hold(Ahead, 1000);
        Assert.AreEqual(0, f.Uses);
        f.Body.May = true;
        f.Hold(Ahead, 100);
        Assert.AreEqual(1, f.Uses);
    }

    [TestMethod]
    public void AcrossTwoDoorsSideBySideTheHeroTakesTheOneBeforeHim()
    {
        using var f = new Fixture(wide: true);
        StickDoorStep step = default;
        for (var i = 0; i < 40 && step.Move != StickDoorMove.Through; i++) step = f.Hold(NeighborDirection.XPlusYPlus);
        Assert.AreEqual((StickDoorMove.Through, Ahead, true, false), (step.Move, step.Way, f.Open, f.Doors.DoorOpen("oid:other")));
    }
}
