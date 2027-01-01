using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>A companion the AI host walks with its real body, driven after the goals and a frame behind them as the client does: it goes on to the next tile only from the centre of the last one. Invented map, no original data.</summary>
[TestClass]
public sealed class AreaCompanionStepEndTests
{
    // Frames of 8 to 50 ms in turn.
    private const int Uneven = 0;
    private static readonly CellCoord Start = new(10, 20), Hero = new(30, 20);
    private static readonly AreaChart Chart = new(0, 0, new(0, 0), "TEST");

    // What the host asks of the body, with how the body stood when a step was given.
    private sealed class Watched(Walk walk, IAreaAiFollowers body) : IAreaAiFollowers
    {
        public IReadOnlyList<AreaAiNpc> Npcs => body.Npcs;
        public bool Step(string entity, CellCoord next, bool running, bool sneaking = false, bool passesCritters = false)
        {
            walk.Given.Add((next, walk.Body.Grid.State.Phase == MovementPhase.Settled, walk.Body.Grid.State.CommittedCell, walk.Points()));
            walk.Begun = true;
            var began = body.Step(entity, next, running, sneaking, passesCritters);
            walk.Began.Add(began);
            return began;
        }
        public CellCoord? StepEnd(string entity) => body.StepEnd(entity);
        public int StepRest(string entity) => body.StepRest(entity);
        public bool EndStep(string entity) => body.EndStep(entity);
        public void Face(string entity, CellCoord toward) => body.Face(entity, toward);
        public bool Jump(string entity, CellCoord cell) => body.Jump(entity, cell);
        public void EndWalk(string entity) => body.EndWalk(entity);
        public void Centre(string entity) => body.Centre(entity);
    }

    private sealed class OpenGate : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    private sealed class Walk
    {
        private readonly int _frameMs;
        private int _frame;
        private readonly FrameStep _frames;
        private MovementState _pc;
        private long _ms;

        public Walk(int frameMs, bool round = false, bool corridor = true)
        {
            _frameMs = frameMs;
            Scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20)), hero: () => _hero, companion: true, led: true, corridor: corridor, adjust: (session, scene) =>
            {
                var row = scene.Shared.Followers!.Npcs.Single();
                var template = new AreaCompanionTemplate(new(0, row.Row, 0, Start.X, Start.Y), new(0, 0, new(0, 0, 0, 0), 1, 0, 0), new(1), Start, Start, [], new Dictionary<AreaVisualKey, AreaVisualRecord>());
                Group = AreaCompanionGroup.Create([template], scene.Steps, Chart, session, new(1), SimulationTime.At(0));
                return scene with
                {
                    Traps = () => { Touch("trap"); return null; },
                    Shared = scene.Shared with
                    {
                        Companions = () => [(Body.Entity, Body.Key, Body.Grid.State.CommittedCell)], Followers = new Watched(this, new AreaAiFollowers(Group, () => Group, Chart)),
                        DoorWorld = () => { Touch("door"); return null; },
                    },
                };
            });
            Group!.HeldByAi = Scene.Host.Holds;
            Group.StepSlips = (who, cell) => { Asked.Add(cell); return cell == IcyAt; };
            Group.Falls = Scene.Host.KnockDown;
            _pc = Standing(Hero);
            _frames = new FrameStep(Scene.Session, AreaAiTestSteps.NoAi).WithAi(Scene.Host);
            if (round) BeginTurn();
        }

        public AreaAiRouteTests.Scene Scene { get; }
        public AreaCompanionGroup Group { get; private set; } = null!;
        public AreaCompanion Body => Group.Companions.Single();
        public CellCoord? IcyAt { get; set; }
        public List<(CellCoord Next, bool Settled, CellCoord From, int Points)> Given { get; } = [];
        // What the walk asks of the next tile before its step begins.
        public List<(string What, bool Settled, CellCoord At)> Touched { get; } = [];
        // What the step given last did: asked after the host gave it, with the steps given by then.
        public List<(string What, int Step)> Did { get; } = [];
        public List<bool> Began { get; } = [];
        private CellCoord _hero = Hero;
        private void Touch(string what) { if (Begun) Did.Add((what, Given.Count)); if (!Begun) Touched.Add((what, Body.Grid.State.Phase == MovementPhase.Settled, Body.Grid.State.CommittedCell)); }
        public bool Begun { get; set; }
        public List<CellCoord> Asked { get; } = [];
        public List<MovementEvent> Events { get; } = [];
        public int StoodBetween { get; private set; }
        public int Points() => Scene.Session.QueryCombatRound()?.ActionPoints ?? 0;
        public bool Falls => Scene.Session.QueryGoals().RunsOf(Scene.Npc).Any(run => run.Bottom.Goal == GoalType.KnockDown);
        public bool Walks => Scene.Session.QueryGoals().RunsOf(Scene.Npc).Any(run => run.Bottom.Goal == GoalType.RunToTile);

        // The companion's own turn of a round.
        private void BeginTurn()
        {
            var world = new AreaCombatWorld(1, () => [new(SessionCombatant.Hero, Hero, 0, null), new(SessionCombatant.Critter(Scene.Npc), Start, 0, null)],
                _ => new SessionCombatantFacts { Speed = 20, Life = new LifeFacts() });
            Assert.AreEqual(GameSessionFailure.None, Scene.Session.StartCombatRound(Scene.Session.Version, world).Failure);
            for (var i = 0; i < 4 && Scene.Session.QueryCombatRound()!.Actor != SessionCombatant.Critter(Scene.Npc); i++)
                Scene.Session.EndCombatTurn(Scene.Session.Version, Scene.Session.QueryCombatRound()!.Actor, world);
            Assert.AreEqual(SessionCombatant.Critter(Scene.Npc), Scene.Session.QueryCombatRound()!.Actor);
            Scene.Host.ObserveRound();
            Assert.IsNotNull(Scene.Host.EnterCombatMode(Scene.Npc), "one out of combat mode takes its way at once");
        }

        public void Order(CellCoord goal, GoalRunFlags flags = GoalRunFlags.None) =>
            Assert.IsTrue(Scene.Session.StartGoal(new(Scene.Npc, GoalStarters.Generic, new GoalFrame(GoalType.RunToTile, tile: goal), flags), new OpenGate()).Started);

        public int RunSteps => Scene.Session.QueryGoals().RunsOf(Scene.Npc).Select(run => run.Top.RunSteps).DefaultIfEmpty().Max();

        // The hero stands on the cell, for the host as for the grid.
        public void HeroTo(CellCoord cell) => (_hero, _pc) = (cell, Standing(cell));

        // The hero begins a step: the host still sees it on the tile it leaves, the grid on both.
        public void HeroSteps(CellCoord from, CellCoord to)
        {
            var grid = new AreaGridSession(Body.Grid.Snapshot, SimulationTime.At(0), StepDuration.Of(1000), chart: Chart, start: from);
            grid.Advance(SimulationTime.At(1), [new(SimulationTime.At(0), [MovementInput.Set(0, ActorIntent.Toward(RoutePlanner.Toward(from, to)))])]);
            Assert.AreEqual(to, grid.State.Segment?.To);
            (_hero, _pc) = (from, grid.State);
        }

        private MovementState Standing(CellCoord cell) => new AreaGridSession(Body.Grid.Snapshot, SimulationTime.At(0), StepDuration.Of(1), chart: Chart, start: cell).State;

        // What comes between the goals of a frame and the drive of the bodies is the hero's own move.
        public void Frame(Action? heroMoves = null)
        {
            var before = _ms;
            Begun = false;
            var length = _frameMs == Uneven ? new[] { 16, 33, 8, 50, 21 }[_frame++ % 5] : _frameMs;
            _frames.AdvanceHost(length);
            _ms += length;
            heroMoves?.Invoke();
            foreach (var (_, advance) in Group.Drive(Scene.Session, _pc, SimulationTime.At(before, 1000), heldOnly: true)) Events.AddRange(advance.Movement.Events);
            if (Walks && Given.Count > 1 && Body.Grid.State.Phase == MovementPhase.Settled) StoodBetween++;
        }

        public void Frames(Func<bool> done)
        {
            for (var i = 0; i < 4000 && !done(); i++) Frame();
            Assert.IsTrue(done(), $"asked {string.Join(" ", Asked)} given {string.Join(" ", Given)} {Body.Grid.State.CommittedCell} {Scene.Host.TraceOf(Scene.Npc)?.Step}");
        }
    }

    [TestMethod]
    [DataRow(7), DataRow(16), DataRow(50), DataRow(90), DataRow(Uneven)]
    public void Each_tile_is_begun_from_the_centre_of_the_last_one_and_the_pace_stays(int frameMs)
    {
        var walk = new Walk(frameMs);
        walk.Order(new(18, 20));
        walk.Frames(() => walk.Given.Count > 0 && !walk.Walks);
        walk.Frames(() => walk.Body.Grid.State.Phase == MovementPhase.Settled);
        Assert.AreEqual(new CellCoord(18, 20), walk.Body.Grid.State.CommittedCell);
        Assert.AreEqual(8, walk.Given.Count);
        Assert.IsTrue(walk.Given.All(step => step.Settled && step.Next.X == step.From.X + 1), string.Join(" ", walk.Given));
        Assert.AreEqual(0, walk.StoodBetween, "no frame draws it standing between two steps");
        Assert.IsTrue(walk.Touched.Any(ask => ask.What == "door") && walk.Touched.Any(ask => ask.What == "trap") && walk.Touched.All(ask => ask.Settled), "no door or trap is asked about from the middle of a step");
        CollectionAssert.AreEqual(Enumerable.Range(11, 8).Select(x => new CellCoord(x, 20)).ToArray(), walk.Asked, "each tile asks once whether it slips");
        var (first, last) = (walk.Events.First(e => e.Kind == MovementEventKind.StepStarted), walk.Events.Last(e => e.Kind == MovementEventKind.CenterArrived));
        Assert.AreEqual(8, walk.Events.Count(e => e.Kind == MovementEventKind.CenterArrived), "every step's end is told");
        var took = Ms(last.Time) - Ms(first.Time);
        var steps = 8 * Ms(new(first.Assessment!.Duration!.Value.Value));
        Assert.IsTrue(Math.Abs(took - steps) <= (frameMs == Uneven ? 50 : frameMs), $"{took} ms for {steps} ms of steps");
    }

    private static double Ms(SimulationTime time) => (double)time.Value.Numerator * 1000 / (double)time.Value.Denominator;

    [TestMethod]
    [DataRow(7), DataRow(16), DataRow(50), DataRow(90), DataRow(Uneven)]
    public void One_that_slips_pays_only_the_tiles_it_walked(int frameMs)
    {
        var walk = new Walk(frameMs, round: true) { IcyAt = new(13, 20) };
        var points = walk.Points();
        walk.Order(new(18, 20));
        walk.Frames(() => walk.Falls);
        Assert.AreEqual(walk.IcyAt, walk.Body.Grid.State.CommittedCell, "it lies where it slipped");
        Assert.IsFalse(walk.Walks);
        Assert.AreEqual(3, walk.Given.Count, string.Join(" ", walk.Given));
        var cost = points - walk.Given[0].Points;
        Assert.IsTrue(cost > 0, "a tile costs points");
        Assert.AreEqual(points - 3 * cost, walk.Points(), "the tile after the ice is not paid");
        Assert.IsFalse(walk.Touched.Any(ask => ask.At == walk.IcyAt), "nor is its door or its trap asked about");
    }

    // The host takes the companion over in the middle of a step of another walk: the run waits for the rest of that step.
    [TestMethod]
    [DataRow(16), DataRow(50)]
    public void A_walk_begun_in_the_middle_of_a_step_waits_for_the_body_before_its_first_tile(int frameMs)
    {
        var walk = new Walk(frameMs);
        Assert.IsTrue(walk.Group.StepTo(walk.Scene.Npc, new(11, 20), running: false));
        walk.Group.HeldByAi = _ => true;
        walk.Frames(() => walk.Body.Grid.State.Phase == MovementPhase.OutboundAfterEntry);
        walk.Group.HeldByAi = walk.Scene.Host.Holds;
        walk.Order(new(16, 20));
        walk.Frames(() => walk.Given.Count > 0 && !walk.Walks);
        walk.Frames(() => walk.Body.Grid.State.Phase == MovementPhase.Settled);
        Assert.AreEqual(new CellCoord(16, 20), walk.Body.Grid.State.CommittedCell);
        Assert.IsTrue(walk.Given.All(step => step.Settled && step.Next.X == step.From.X + 1), string.Join(" ", walk.Given));
        var (first, last) = (walk.Events.First(e => e.Kind == MovementEventKind.StepStarted), walk.Events.Last(e => e.Kind == MovementEventKind.CenterArrived));
        var (took, steps) = (Ms(last.Time) - Ms(first.Time), 6 * Ms(new(first.Assessment!.Duration!.Value.Value)));
        Assert.IsTrue(Math.Abs(took - steps) <= frameMs, $"{took} ms for {steps} ms of steps");
    }

    // In the first half of its step the body still counts on the tile it leaves, so the run's first tile is the one it walks to already, or lies behind it.
    [TestMethod]
    [DataRow(7, 16), DataRow(16, 16), DataRow(50, 16), DataRow(7, 5), DataRow(16, 5), DataRow(50, 5)]
    public void A_walk_begun_in_the_first_half_of_a_step_neither_stands_still_nor_ends(int frameMs, int goal)
    {
        var walk = new Walk(frameMs);
        Assert.IsTrue(walk.Group.StepTo(walk.Scene.Npc, new(11, 20), running: false));
        walk.Group.HeldByAi = _ => true;
        walk.Frames(() => walk.Body.Grid.State.Phase == MovementPhase.OutboundBeforeEntry);
        walk.Group.HeldByAi = walk.Scene.Host.Holds;
        walk.Order(new(goal, 20));
        walk.Frames(() => walk.Given.Count > 0 && !walk.Walks);
        walk.Frames(() => walk.Body.Grid.State.Phase == MovementPhase.Settled);
        Assert.AreEqual(new CellCoord(goal, 20), walk.Body.Grid.State.CommittedCell, string.Join(" ", walk.Given));
        Assert.IsTrue(walk.Given.Skip(1).All(step => step.Settled && Math.Abs(step.Next.X - step.From.X) == 1), string.Join(" ", walk.Given));
        var (first, last) = (walk.Events.First(e => e.Kind == MovementEventKind.StepStarted), walk.Events.Last(e => e.Kind == MovementEventKind.CenterArrived));
        // There: six tiles. Back: to 11 first, then six tiles.
        var (took, steps) = (Ms(last.Time) - Ms(first.Time), (goal == 16 ? 6 : 7) * Ms(new(first.Assessment!.Duration!.Value.Value)));
        Assert.IsTrue(took >= steps - 1 && took <= steps + 3 * frameMs, $"{took} ms for {steps} ms of steps");
    }

    private static Walk Runner(int frameMs)
    {
        var walk = new Walk(frameMs, corridor: false);
        Assert.IsNotNull(walk.Scene.Host.EnterCombatMode(walk.Scene.Npc));
        Assert.IsTrue(walk.Scene.Session.QueryCombatMode(SessionCombatant.Critter(walk.Scene.Npc)));
        return walk;
    }

    // The step given last was refused: the body stands where it was, and nothing of the next tile was touched.
    private static void Refused(Walk walk, CellCoord stands, int runSteps)
    {
        var step = walk.Given.Count;
        Assert.IsFalse(walk.Began[^1], "the grid refused it");
        Assert.AreEqual(runSteps, walk.RunSteps, "no run step is counted");
        walk.Frames(() => walk.Body.Grid.State.Phase == MovementPhase.Settled);
        Assert.AreEqual(stands, walk.Body.Grid.State.CommittedCell);
        Assert.IsFalse(walk.Did.Any(did => did.Step == step), "no trap of the tile is met and no door of the step opened: " + string.Join(" ", walk.Did));
    }

    // The hero comes to the corner after the plan: the host's step check asks only for who stands on the next tile itself.
    [TestMethod]
    [DataRow(7), DataRow(16), DataRow(50), DataRow(90), DataRow(Uneven)]
    public void A_step_past_the_hero_on_its_corner_is_refused_and_touches_nothing(int frameMs)
    {
        var walk = Runner(frameMs);
        walk.Order(new(16, 26), GoalRunFlags.Running);
        walk.Frames(() => walk.Given.Count == 2);
        var counted = walk.RunSteps;
        Assert.AreEqual(2, counted);
        walk.HeroTo(new(13, 22));
        walk.Frames(() => walk.Given.Count == 3);
        Assert.AreEqual((new CellCoord(13, 23), new CellCoord(12, 22)), (walk.Given[2].Next, walk.Given[2].From));
        Refused(walk, new(12, 22), counted);
        // It does not stand there for good: the next walk goes round the hero.
        walk.Frames(() => !walk.Walks);
        walk.Order(new(16, 26), GoalRunFlags.Running);
        walk.Frames(() => !walk.Walks && walk.Body.Grid.State.Phase == MovementPhase.Settled);
        Assert.AreEqual(new CellCoord(16, 26), walk.Body.Grid.State.CommittedCell);
    }

    [TestMethod]
    [DataRow(7), DataRow(16), DataRow(50), DataRow(90), DataRow(Uneven)]
    public void So_is_the_first_step_of_a_walk(int frameMs)
    {
        var walk = Runner(frameMs);
        walk.HeroSteps(new(12, 20), new(11, 20));
        walk.Frame();
        walk.Order(new(14, 24), GoalRunFlags.Running);
        walk.Frames(() => walk.Given.Count == 1);
        Assert.AreEqual(new CellCoord(11, 21), walk.Given[0].Next);
        Refused(walk, Start, 0);
    }

    // The host takes the companion over in the second half of a step to (11, 20) and sends it past the corner (12, 20).
    private static Walk MidStep(int frameMs, CellCoord goal, Action<Walk>? before = null)
    {
        var walk = Runner(frameMs);
        before?.Invoke(walk);
        walk.Group.HeldByAi = _ => true;
        walk.Frame();
        Assert.IsTrue(walk.Group.StepTo(walk.Scene.Npc, new(11, 20), running: false));
        walk.Frames(() => walk.Body.Grid.State.Phase == MovementPhase.OutboundAfterEntry);
        walk.Order(goal, GoalRunFlags.Running);
        return walk;
    }

    // Another walk's step is still under way: the first step waits for its end.
    [TestMethod]
    [DataRow(7), DataRow(16), DataRow(50), DataRow(90), DataRow(Uneven)]
    public void So_is_a_first_step_given_in_the_middle_of_another(int frameMs)
    {
        var walk = MidStep(frameMs, new(15, 24), walk => walk.HeroSteps(new(13, 20), new(12, 20)));
        walk.Frames(() => walk.Given.Count == 1);
        Assert.AreEqual((new CellCoord(12, 21), true), (walk.Given[0].Next, walk.Given[0].Settled));
        Refused(walk, new(11, 20), 0);
    }

    [TestMethod]
    [DataRow(7), DataRow(16), DataRow(50), DataRow(90), DataRow(Uneven)]
    public void So_is_one_whose_corner_the_hero_takes_while_the_body_still_ends_another_step(int frameMs)
    {
        var walk = MidStep(frameMs, new(15, 24));
        walk.Frame(() => walk.HeroTo(new(12, 20)));
        Assert.IsTrue(walk.Walks && walk.Given.Count == 0 && walk.Body.Grid.State.Phase != MovementPhase.Settled, "the walk was planned before the hero came and waits for the body");
        walk.Frames(() => walk.Given.Count == 1);
        Assert.AreEqual((new CellCoord(12, 21), true), (walk.Given[0].Next, walk.Given[0].Settled));
        Refused(walk, new(11, 20), 0);
        // It does not stand there for good: the next walk goes round the hero.
        walk.Frames(() => !walk.Walks);
        walk.Order(new(15, 24), GoalRunFlags.Running);
        walk.Frames(() => !walk.Walks && walk.Body.Grid.State.Phase == MovementPhase.Settled);
        Assert.AreEqual(new CellCoord(15, 24), walk.Body.Grid.State.CommittedCell);
    }

    [TestMethod]
    [DataRow(7), DataRow(16), DataRow(50), DataRow(90), DataRow(Uneven)]
    public void A_walk_begun_in_the_middle_of_a_step_begins_at_its_end_and_meets_each_trap_once(int frameMs)
    {
        var walk = MidStep(frameMs, new(15, 24));
        walk.Frames(() => walk.Given.Count == 4);
        Assert.AreEqual(4, walk.RunSteps);
        walk.Frames(() => !walk.Walks && walk.Body.Grid.State.Phase == MovementPhase.Settled);
        Assert.AreEqual(new CellCoord(15, 24), walk.Body.Grid.State.CommittedCell);
        Assert.IsTrue(walk.Began.All(began => began) && walk.Given.All(step => step.Settled));
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, walk.Did.Where(did => did.What == "trap").Select(did => did.Step).ToArray());
        var ends = walk.Events.Where(e => e.Kind == MovementEventKind.CenterArrived).Select(e => e.Time).ToArray();
        var begins = walk.Events.Where(e => e.Kind == MovementEventKind.StepStarted).Select(e => e.Time).ToArray();
        Assert.AreEqual(ends[0], begins[1], "the body does not pause between the two walks");
    }

    [TestMethod]
    [DataRow(7), DataRow(16), DataRow(50), DataRow(90), DataRow(Uneven)]
    public void One_that_slips_at_the_end_of_that_step_begins_none(int frameMs)
    {
        var walk = MidStep(frameMs, new(15, 24), walk => walk.IcyAt = new(11, 20));
        walk.Frames(() => walk.Falls);
        Assert.AreEqual(walk.IcyAt, walk.Body.Grid.State.CommittedCell);
        Assert.IsTrue(!walk.Walks && walk.Given.Count == 0);
    }

    // The body still counts on the tile it leaves, so the way planned from there is planned again from the tile it comes to.
    [TestMethod]
    [DataRow(7), DataRow(16), DataRow(50), DataRow(Uneven)]
    public void A_way_planned_from_the_tile_the_body_leaves_begins_at_the_tile_it_comes_to(int frameMs)
    {
        var walk = Runner(frameMs);
        walk.Group.HeldByAi = _ => true;
        walk.Frame();
        Assert.IsTrue(walk.Group.StepTo(walk.Scene.Npc, new(11, 21), running: false));
        walk.Order(new(6, 16), GoalRunFlags.Running);
        walk.Frames(() => walk.Given.Count == 1);
        Assert.AreEqual((new CellCoord(10, 20), true, new CellCoord(11, 21)), (walk.Given[0].Next, walk.Given[0].Settled, walk.Given[0].From));
        walk.Frames(() => !walk.Walks && walk.Body.Grid.State.Phase == MovementPhase.Settled);
        Assert.AreEqual(new CellCoord(6, 16), walk.Body.Grid.State.CommittedCell);
        Assert.AreEqual(5, walk.Given.Count);
    }

    [TestMethod]
    [DataRow(7), DataRow(16), DataRow(50), DataRow(90), DataRow(Uneven)]
    public void Every_step_that_begins_meets_its_trap_once(int frameMs)
    {
        var walk = Runner(frameMs);
        walk.Order(new(14, 24), GoalRunFlags.Running);
        walk.Frames(() => walk.Given.Count == 4);
        Assert.AreEqual(4, walk.RunSteps);
        walk.Frames(() => !walk.Walks && walk.Body.Grid.State.Phase == MovementPhase.Settled);
        Assert.AreEqual(new CellCoord(14, 24), walk.Body.Grid.State.CommittedCell);
        Assert.IsTrue(walk.Began.All(began => began));
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, walk.Did.Where(did => did.What == "trap").Select(did => did.Step).ToArray());
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, walk.Did.Where(did => did.What == "door").Select(did => did.Step).Distinct().ToArray());
    }

    // Ledger CL7 and VB3-2 (0x4AD200, 0x4AD4D0): the pass of a follower more than 30 tiles away interrupts at level 4 before it stands him on his leader's tile. A cast not begun (goal 26, priority 3) ends, one that plays (goal 27, priority 4) goes on.
    [TestMethod]
    [DataRow(GoalType.CastSpell, false), DataRow(GoalType.AttemptSpell, true)]
    public void The_pass_of_a_far_follower_ends_a_cast_only_before_it_plays(GoalType goal, bool goesOn)
    {
        var walk = new Walk(16);
        Assert.IsTrue(walk.Scene.Session.StartGoal(new(walk.Scene.Npc, GoalStarters.Generic, new GoalFrame(goal, walk.Scene.Npc)), new OpenGate()).Started);
        walk.Scene.Host.InterruptAnimations(walk.Scene.Npc);
        Assert.AreEqual(goesOn, walk.Scene.Session.QueryGoals().RunsOf(walk.Scene.Npc).Any(run => run.Bottom.Goal == goal));
    }
}
