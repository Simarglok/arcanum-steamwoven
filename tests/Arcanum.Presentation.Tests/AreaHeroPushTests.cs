using Arcanum.Data.Traversal;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World.Tests;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// ARC-DEV-287 (MIG13 tail T6, goal-table.md Tail T6): the hero pushed by a knockback. The grid session's relocation (a settled actor on another cell, facing and time kept, a step under way dropped) and the AI host's
/// hero ports (the scene's hero body slides the hero, the collision damage goes to the hero's own life) under the real knockback host. Invented rows, no original data.
/// </summary>
[TestClass]
public sealed class AreaHeroPushTests
{
    private const string Pc = AiSchedulerRules.Pc;

    // ---- the grid session's relocation ----

    private static AreaStepSnapshot OpenSteps(int size = 32)
    {
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < size; x++) for (var y = 0; y < size; y++)
            terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        return new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain,
            new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
    }

    private static AreaGridSession Grid(CellCoord start) =>
        new(OpenSteps(), SimulationTime.At(0), StepDuration.Of(1, 2), chart: new AreaChart(0, 0, start, "TEST"), start: start, facing: NeighborDirection.YPlus);

    [TestMethod]
    public void ARelocationPutsTheSettledActorOnTheCellWithItsFacingAndTimeKept()
    {
        var grid = Grid(new(5, 5));
        grid.Advance(SimulationTime.At(3), []);
        var time = grid.State.Time;
        Assert.IsTrue(grid.Relocate(new(9, 5)));
        Assert.AreEqual((new CellCoord(9, 5), MovementPhase.Settled, NeighborDirection.YPlus), (grid.State.CommittedCell, grid.State.Phase, grid.State.Facing));
        Assert.AreEqual(time, grid.State.Time);
        Assert.AreEqual(Grid(new(9, 5)).State.Anchor, grid.State.Anchor, "the cell's centre, as a session that starts there");
    }

    [TestMethod]
    public void AStepUnderWayIsDroppedAndTheNextStepStartsFromTheNewCell()
    {
        var grid = Grid(new(5, 5));
        var quarter = new SimulationTime(ExactScalar.Create(1, 4));
        grid.Advance(quarter, [new InputBatch(SimulationTime.At(0), [MovementInput.Set(0, ActorIntent.Toward(NeighborDirection.XPlus))])]);
        Assert.AreNotEqual(MovementPhase.Settled, grid.State.Phase, "a step is under way");
        Assert.IsTrue(grid.Relocate(new(5, 9)));
        Assert.IsNull(grid.State.Segment);
        Assert.AreEqual(MovementPhase.Settled, grid.State.Phase);
        Assert.AreEqual(ActorIntent.Neutral, grid.State.LatestIntent, "a held key does not walk the pushed actor on");
        var next = grid.Advance(SimulationTime.At(1), [new InputBatch(quarter, [MovementInput.Set(0, ActorIntent.Toward(NeighborDirection.XPlus))])]);
        var started = next.Movement.Events.First(e => e.Kind == MovementEventKind.StepStarted);
        Assert.AreEqual(new CellCoord(5, 9), started.Key.From, "the next step leaves the cell the actor was put on");
    }

    [TestMethod]
    public void ACellOutsideTheChartOrTheAdmittedSectorsRefusesTheRelocationAndChangesNothing()
    {
        var grid = Grid(new(5, 5));
        var before = grid.State;
        Assert.IsFalse(grid.Relocate(new(AreaGridSession.MaximumChartCell + 1, 5)), "off the chart");
        Assert.IsFalse(grid.Relocate(new(70, 5)), "a sector the evidence does not admit");
        Assert.AreSame(before, grid.State);
    }

    [TestMethod]
    public void TheActorRestartsItsDrawnActionOnIdleWhenAStepUnderWayIsDroppedByARelocation()
    {
        var actor = new DiagnosticGridActor { AreaGaitTiming = GaitTiming.HumanFixed, AreaGait = () => MovementGait.Walk };
        actor.Configure(OpenSteps(), SimulationTime.At(0), chart: new AreaChart(0, 0, new(5, 5), "TEST"), start: new(5, 5));
        actor.Advance(new SimulationTime(ExactScalar.Create(1, 2)), [new InputBatch(SimulationTime.At(0), [MovementInput.Set(0, ActorIntent.Toward(NeighborDirection.XPlus))])]);
        Assert.AreEqual(ActorDiagnosticAction.Walk, actor.State.Action, "walking, a walk clip playing");
        Assert.IsTrue(actor.Relocate(new(5, 9)));
        actor.Advance(new SimulationTime(ExactScalar.Create(3, 4)), []);
        Assert.AreEqual((ActorDiagnosticAction.Idle, 0), (actor.State.Action, actor.CurrentFrame), "idle from its first frame, not the walk clip's frame");
    }

    // ---- the AI host's hero ports under the knockback host ----

    private sealed class Body : IAreaHeroPush
    {
        public CellCoord At = AreaAiRouteTests.HeroCell;
        public int Facing = 4;
        public bool Refuse;
        public readonly List<CellCoord> Slides = [];
        public int Rotation => Facing;
        public (int X, int Y) Rest;
        public int Centres;
        public void LeaveOffCentre((int X, int Y) offset) => Rest = (Rest.X + offset.X, Rest.Y + offset.Y);
        public void Centre() { Rest = (0, 0); Centres++; }
        public bool Slide(CellCoord tile) { if (Refuse) return false; At = tile; Slides.Add(tile); return true; }
    }

    private sealed class Fixture : IDisposable
    {
        public Body Body { get; } = new();
        public AreaKnockbackHost Host { get; }
        public AreaAiRouteTests.Scene Scene { get; }
        public FrameStep Step { get; }
        public List<KnockbackFinished> Ends { get; } = [];
        public List<GoalRunEnd> OtherEnds { get; } = [];

        public Fixture(bool withBody = true)
        {
            Scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), () => Body.At, heroPush: withBody ? Body : null);
            Host = new AreaKnockbackHost(Scene.Session, new AreaAiKnockbackBodies(() => Scene.Host), (_, end) => Ends.Add(end), OtherEnds.Add);
            Step = new FrameStep(Scene.Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null), null, null, () => Host) };
        }

        public int HitPointDamage => Scene.Session.QueryHeroLife()!.Record.State.HitPointDamage;
        public int FatigueDamage => Scene.Session.QueryHeroLife()!.Record.State.FatigueDamage;
        public void Run(long ms) { for (long t = 0; t < ms; t += 20) Step.AdvanceHost(20); }
        public void Dispose() => Scene.Session.Dispose();
    }

    [TestMethod]
    public void TheHeroCanBePushedOnlyWhenTheSceneGivesItsBody()
    {
        using var with = new Fixture();
        using var without = new Fixture(withBody: false);
        Assert.IsTrue(with.Scene.Host.CanBePushed(Pc));
        Assert.IsFalse(without.Scene.Host.CanBePushed(Pc));
        Assert.IsFalse(without.Host.Start(Pc, new(13, 20)), "no body: the start is refused and leaves no run");
        Assert.AreEqual(0, without.Scene.Session.QueryGoals().InUseCount);
    }

    [TestMethod]
    public void AFreePushSlidesTheHeroFourTilesAwayFromTheSourceWithoutDamage()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Start(Pc, new(13, 20)));
        Assert.IsTrue(f.Host.Owns(Pc));
        f.Run(2000);
        CollectionAssert.AreEqual(new[] { new CellCoord(15, 20), new CellCoord(16, 20), new CellCoord(17, 20), new CellCoord(18, 20) }, f.Body.Slides);
        Assert.AreEqual(KnockbackOutcome.Exhausted, f.Ends.Single().Outcome);
        Assert.AreEqual(new CellCoord(18, 20), f.Scene.Host.Tile(Pc));
        Assert.AreEqual((0, 0), (f.HitPointDamage, f.FatigueDamage), "no collision");
        Assert.AreEqual(((0, 0), 0), (f.Body.Rest, f.Body.Centres), "a finished push leaves no offset");
        Assert.AreEqual(0, f.Scene.Session.QueryGoals().InUseCount, "no run is left");
    }

    [TestMethod]
    public void APushFromTheHeroOwnTileSendsItBackwardAlongItsRotation()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Start(Pc, AreaAiRouteTests.HeroCell));
        f.Run(2000);
        Assert.AreEqual(4, f.Body.Slides.Count);
        Assert.AreEqual(f.Body.Slides[^1], f.Scene.Host.Tile(Pc));
        Assert.IsTrue(AiExecutorRules.Distance(AreaAiRouteTests.HeroCell, f.Body.Slides[^1]) == 4, "four tiles away from where it stood");
    }

    [TestMethod]
    public void ALivingCritterOnTheLineBlocksTheHeroAndTheCollisionHurtsTheHero()
    {
        using var f = new Fixture();
        // The NPC stands at (10, 20): pushing the hero west from a source east of it meets it on the fourth tile.
        Assert.IsTrue(f.Host.Start(Pc, new(15, 20)));
        f.Run(2000);
        var end = f.Ends.Single();
        Assert.AreEqual(KnockbackOutcome.Blocked, end.Outcome);
        Assert.AreEqual(new CellCoord(11, 20), end.Tile, "the hero stands on the tile it left");
        Assert.AreEqual((0, 0), f.Body.Rest, "on its centre");
        Assert.IsTrue(f.HitPointDamage > 0 || f.FatigueDamage > 0, "the hero took the collision damage");
    }

    [TestMethod]
    public void ABodyThatRefusesTheTileEndsThePushWhereTheHeroStandsWithoutDamage()
    {
        using var f = new Fixture();
        f.Body.Refuse = true;
        Assert.IsTrue(f.Host.Start(Pc, new(13, 20)));
        f.Run(2000);
        Assert.AreEqual(KnockbackOutcome.Interrupted, f.Ends.Single().Outcome);
        Assert.AreEqual(AreaAiRouteTests.HeroCell, f.Scene.Host.Tile(Pc));
        Assert.AreEqual((0, 0), (f.HitPointDamage, f.FatigueDamage));
    }

    [TestMethod]
    public void ThePushEndsTheHeroWalkAtLevelFiveAndAWalkStartIsRefusedUntilTheSlideBeginsThenEndsThePush()
    {
        using var f = new Fixture();
        GoalStartRequest Walk() => new(Pc, GoalStarters.Walk, new GoalFrame(GoalType.MoveToTile, null, new CellCoord(20, 20)), GoalRunFlags.None, DueMs: 5, PaceMs: 100);
        Assert.IsTrue(f.Scene.Session.StartGoal(Walk(), new HeroStartPorts()).Started);
        Assert.IsTrue(f.Host.Start(Pc, new(13, 20)));
        Assert.AreEqual(GoalType.MoveToTile, f.OtherEnds.Single().Run.Bottom.Goal, "the walk's run was ended by the push's interrupt, its end nodes are the hero host's");
        Assert.IsFalse(f.Scene.Session.StartGoal(Walk(), new HeroStartPorts()).Started, "goal 43 is current (priority 5) until the slide begins: a walk (level 3) is refused");
        // GT62: during the slide the current goal is 64 (priority 3), so a level-3 walk start (a click, the held stick's repeat) ends the push mid-slide.
        f.Run(80);
        Assert.IsTrue(f.Body.Slides.Count is > 0 and < 4, "mid-slide: " + f.Body.Slides.Count);
        var again = f.Scene.Session.StartGoal(Walk(), new HeroStartPorts());
        Assert.IsTrue(again.Started);
        foreach (var end in again.Ended) f.Host.EndNodes(end);
        Assert.AreEqual(KnockbackOutcome.Interrupted, f.Ends.Single().Outcome);
        Assert.AreEqual(f.Body.Slides[^1], f.Scene.Host.Tile(Pc), "the hero stays where the slide had put it");
    }

    // ---- ARC-RENDER-5593 (0x42FA50, ledger WO9): the pixel offset an interrupted slide leaves ----

    [TestMethod]
    public void ASlideInterruptedHalfWayLeavesTheOffsetOfItsLastSampleOnTheHero()
    {
        using var f = new Fixture();
        Assert.IsTrue(f.Host.Start(Pc, new(13, 20)));
        (int X, int Y) sample = (0, 0);
        for (var i = 0; i < 100 && sample == (0, 0) && f.Host.Owns(Pc); i++)
        {
            f.Run(20);
            if (f.Host.Active.FirstOrDefault() is { Path.Count: > 0, Flight: { } flight }) sample = KnockbackRules.TileOffset(flight);
        }
        Assert.AreNotEqual((0, 0), sample, "the slide is between two tiles");
        var change = f.Scene.Session.InterruptGoals(Pc, GoalInterruptRules.OrdinaryActions);
        foreach (var step in change.Steps) if (step.Ended is { } end) f.Host.EndNodes(end);
        Assert.AreEqual(KnockbackOutcome.Interrupted, f.Ends.Single().Outcome);
        Assert.AreEqual(sample, f.Body.Rest);
        f.Scene.Host.CentreOnTile(Pc);
        Assert.AreEqual((0, 0), f.Body.Rest, "an action's end node writes 0, 0");
    }

    private static DiagnosticGridActor OffCentreActor((int X, int Y) offset)
    {
        var actor = new DiagnosticGridActor();
        actor.Configure(OpenSteps(), SimulationTime.At(0), StepDuration.Of(1, 2), chart: new AreaChart(0, 0, new(5, 5), "TEST"), start: new(5, 5));
        actor.LeaveOffCentre(offset);
        return actor;
    }

    [TestMethod]
    public void TheHeroIsDrawnAtItsOffsetAndTheCameraAnchorStaysOnTheTile()
    {
        var actor = OffCentreActor((20, -10));
        Assert.AreEqual((20, -10), (actor.Placement().InstanceOffsetX, actor.Placement().InstanceOffsetY));
        var anchor = actor.FootAnchor;
        actor.Centre();
        Assert.AreEqual((0, 0), (actor.Placement().InstanceOffsetX, actor.Placement().InstanceOffsetY));
        Assert.AreEqual(anchor, actor.FootAnchor, "the view is centred by the tile (0x4B8CE0)");
    }

    [TestMethod]
    public void AWalkCarriesTheOffsetStraightOnAndDropsItAtTheFirstTurn()
    {
        var actor = OffCentreActor((20, -10));
        void Walk(int from, NeighborDirection direction) =>
            actor.Advance(SimulationTime.At(from + 1), [new InputBatch(SimulationTime.At(from), [MovementInput.Set(from, ActorIntent.Toward(direction))])]);
        Walk(0, NeighborDirection.XPlus);
        Assert.AreNotEqual(new CellCoord(5, 5), ((AreaGridSession)actor.Session!).State.CommittedCell, "it walked");
        Assert.AreEqual((20, -10), actor.Rest, "straight on (WO2)");
        Walk(1, NeighborDirection.YPlus);
        Walk(2, NeighborDirection.YPlus);
        Assert.AreEqual((0, 0), actor.Rest, "a step in another direction starts from the centre (WO3)");
    }

    [TestMethod]
    public void AWindowMoveKeepsTheOffsetAndTheDirectionOfTheWalkThatCarriesIt()
    {
        var actor = OffCentreActor((20, -10));
        void Walk(int from, NeighborDirection direction) =>
            actor.Advance(SimulationTime.At(from + 1), [new InputBatch(SimulationTime.At(from), [MovementInput.Set(from, ActorIntent.Toward(direction))])]);
        Walk(0, NeighborDirection.XPlus);
        var stand = actor.OffCentreStand;
        actor.Configure(OpenSteps(), SimulationTime.At(0), StepDuration.Of(1, 2), chart: new AreaChart(0, 0, new(9, 9), "TEST"), start: new(9, 9));
        Assert.AreEqual((0, 0), actor.Rest, "a new grid starts on the centre");
        actor.OffCentreStand = stand;
        Assert.AreEqual((20, -10), actor.Rest);
        Walk(0, NeighborDirection.YPlus);
        Assert.AreEqual((0, 0), actor.Rest, "the first step after the move turns");
    }

    [TestMethod]
    public void APushKeepsTheOffsetAndAnyOtherRelocationWritesZero()
    {
        var actor = OffCentreActor((20, -10));
        Assert.IsTrue(actor.Relocate(new(6, 5), keepOffset: true));
        Assert.AreEqual((20, -10), actor.Rest);
        Assert.IsTrue(actor.Relocate(new(7, 5)));
        Assert.AreEqual((0, 0), actor.Rest);
    }

    // A save of the hero's place and offset and a load of it into a new grid, as the viewer's quick save and quick load do.
    private static DiagnosticGridActor SaveAndLoad(DiagnosticGridActor actor, Action<GameSessionOwner>? before = null, bool record = true)
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        before?.Invoke(session);
        var grid = (AreaGridSession)actor.Session!;
        session.PlaceActor(session.Version, new ActorPlacement(session.QueryActor().Map, grid.State.CommittedCell, grid.State.Facing));
        if (record) AreaHeroOffset.Record(session, actor, null);
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        var placed = loaded.QueryActor();
        Assert.AreEqual(grid.State.CommittedCell, placed.Cell, "the tile it had");
        // The running game's hero stands elsewhere, at another offset.
        var shown = OffCentreActor((-6, 3));
        shown.Configure(OpenSteps(), SimulationTime.At(0), StepDuration.Of(1, 2), chart: new AreaChart(0, 0, new(5, 5), "TEST"), start: placed.Cell, facing: placed.Facing);
        AreaHeroOffset.Restore(loaded, shown);
        return shown;
    }

    [TestMethod]
    public void ALoadAfterAnInterruptedSlideStandsTheHeroAtTheSameOffset()
    {
        var actor = OffCentreActor((20, -10));
        var loaded = SaveAndLoad(actor);
        Assert.AreEqual((20, -10), loaded.Rest);
        var (was, now) = (actor.Placement(), loaded.Placement());
        Assert.AreEqual((was.InstanceOffsetX, was.InstanceOffsetY), (now.InstanceOffsetX, now.InstanceOffsetY), "drawn where it was");
        Assert.AreEqual(actor.DrawnOffset(((AreaGridSession)actor.Session!).State), loaded.DrawnOffset(((AreaGridSession)loaded.Session!).State), "a text stands over the body");
        Assert.AreEqual(actor.FootAnchor, loaded.FootAnchor, "the view is centred by the tile");
        loaded.Centre();
        Assert.AreEqual((0, 0), SaveAndLoad(loaded).Rest, "the next save of a centred hero holds no offset");
        Assert.AreEqual((0, 0), SaveAndLoad(actor, record: false).Rest, "a save without the field (an older one)");
    }

    [TestMethod]
    public void ADeadHeroKeepsItsOffsetOverASave()
    {
        var loaded = SaveAndLoad(OffCentreActor((-20, 10)), session =>
        {
            session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = session.QueryHeroLife()!.Status.MaxHitPoints + 100 }, new SessionDamageParties(null, null));
            Assert.IsTrue(session.QueryHeroLife()!.Status.IsDead);
        });
        Assert.AreEqual((-20, 10), loaded.Rest);
    }

    [TestMethod]
    public void TwoCutPushesBeyondTheTileAreSavedAtItsEdge()
    {
        var actor = OffCentreActor((30, 0));
        actor.LeaveOffCentre((30, -5));
        Assert.AreEqual((60, -5), actor.Rest);
        Assert.AreEqual((40, -5), SaveAndLoad(actor).Rest);
    }

    [TestMethod]
    public void ASaveInTheMiddleOfASlideHoldsTheSampleTheBodyIsAt()
    {
        using var f = new Fixture();
        var actor = OffCentreActor((0, 0));
        Assert.AreEqual((0, 0), f.Host.SlideOffset(Pc), "no push");
        Assert.IsTrue(f.Host.Start(Pc, new(13, 20)));
        var sample = (X: 0, Y: 0);
        for (var i = 0; i < 100 && sample == (0, 0) && f.Host.Owns(Pc); i++)
        {
            f.Run(20);
            if (f.Host.Active.FirstOrDefault() is { Path.Count: > 0, Flight: { } flight }) sample = KnockbackRules.TileOffset(flight);
        }
        Assert.AreNotEqual((0, 0), sample, "the slide is between two tiles");
        AreaHeroOffset.Record(f.Scene.Session, actor, f.Host);
        Assert.AreEqual(sample, f.Scene.Session.QueryHeroOffset());
        Assert.IsTrue(f.Host.Owns(Pc), "the save does not end the push");
        f.Run(2000);
        AreaHeroOffset.Record(f.Scene.Session, actor, f.Host);
        Assert.IsNull(f.Scene.Session.QueryHeroOffset(), "the push is over");
    }

    private sealed class HeroStartPorts : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    [TestMethod]
    public void TheCollisionDamageIsRolledOnTheHeroOwnLifeAndADeadHeroTakesNothing()
    {
        using var f = new Fixture();
        f.Scene.Host.PushBump(Pc, 5);
        Assert.IsTrue(f.HitPointDamage is >= 1 and <= 5 && f.FatigueDamage is >= 1 and <= 5, $"normal and fatigue rolled 1 to the steps left: {f.HitPointDamage}, {f.FatigueDamage}");
        var life = f.Scene.Session.QueryHeroLife()!;
        f.Scene.Session.ApplyDamage(f.Scene.Session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = life.Status.MaxHitPoints + 100 }, new SessionDamageParties(null, null));
        Assert.IsTrue(f.Scene.Session.QueryHeroLife()!.Status.IsDead);
        var (hit, fatigue, version) = (f.HitPointDamage, f.FatigueDamage, f.Scene.Session.Version);
        f.Scene.Host.PushBump(Pc, 5);
        Assert.AreEqual((hit, fatigue), (f.HitPointDamage, f.FatigueDamage), "a dead critter takes nothing (0x4B4784)");
        Assert.AreEqual(version, f.Scene.Session.Version, "and the session is not touched");
    }

    [TestMethod]
    public void ADyingHeroRefusesThePush()
    {
        // GT59: the starter refuses an object that is dying (goal 31), the hero's run of it included.
        using var f = new Fixture();
        var life = f.Scene.Session.QueryHeroLife()!;
        f.Scene.Session.ApplyDamage(f.Scene.Session.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = life.Status.MaxHitPoints + 100 }, new SessionDamageParties(null, null));
        Assert.IsFalse(f.Host.Start(Pc, new(13, 20)));
        Assert.AreEqual(0, f.Body.Slides.Count);
    }
}
