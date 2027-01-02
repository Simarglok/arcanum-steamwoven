using Arcanum.Data.Traversal;
using Arcanum.Input;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Arcanum.World.Tests;
using GamepadLab.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>A pad's stick from its tilt to the hero's body: the gait it chooses holds within the tile. Invented ground, the real grid, goal table, held walk and gait rule.</summary>
[TestClass]
public sealed class StickPaceTests
{
    internal sealed record Shot(double Ms, double Way, MovementPhase Phase, string? Gait, ActorDiagnosticAction Action, int Frame, int Frames, CellCoord Cell);

    internal sealed class Hand : IDisposable
    {
        private const double Deadzone = .2;
        public GameSessionOwner Session { get; } = ConversationSessionFixture.CreateWithHero();
        public DiagnosticGridActor Actor { get; } = new();
        public QuestHeroLive Live { get; }
        public List<(CellCoord To, MovementGait Gait)> Charged { get; } = [];
        public List<CellCoord> Entered { get; } = [];
        public List<Shot> Shots { get; } = [];
        private readonly PadGait _gait = new();
        private readonly HeldStickWalk _walk;
        private readonly FrameStep _step;
        public NeighborDirection Way { get; set; }
        private readonly int _rate;
        private int _frame;

        public Hand(int rate, NeighborDirection way = NeighborDirection.XPlus, RuleMode rules = RuleMode.Steamwoven, CellCoord? start = null, IReadOnlySet<CellCoord>? walls = null)
        {
            (_rate, Way) = (rate, way);
            Session.SelectRules(rules);
            var ground = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
            for (var x = 0; x < 64; x++) for (var y = 0; y < 64; y++)
                ground[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, walls?.Contains(new(x, y)) == true ? CardinalTraversalDisposition.Blocked : CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
            Actor.AreaGaitTiming = GaitTiming.HumanFixed;
            Actor.AreaGait = () => Live!.StepGait;
            Actor.AreaStepCharge = (key, gait) => { Charged.Add((key.To, gait)); return null; };
            Actor.Configure(new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], ground,
                new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>()),
                SimulationTime.At(0), chart: new AreaChart(0, 0, new(10, 10), "TEST"), start: start ?? new CellCoord(10, 10), facing: way);
            Live = new QuestHeroLive(Session, Actor, _ => null, _ => false,
                advance => Entered.AddRange(advance.Movement.Events.Where(e => e.Kind == MovementEventKind.CellCommitted).Select(e => e.Key.To))) { GaitFollowsWalk = true };
            _step = new FrameStep(Session, AreaAiTestSteps.NoAi) { GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => null), null, null, null, null, null, () => Live.Runs) };
            _walk = new(() => new(Live.RouteSource(Grid), (_, _) => false));
        }

        public AreaGridSession Grid => (AreaGridSession)Actor.Session!;
        public double Ms => _frame * 1000d / _rate;
        public string? Gait => Grid.State.Segment?.Assessment.Provenance.Single(code => code.StartsWith("GAIT_", StringComparison.Ordinal));
        /// <summary>Where the stick points on the screen, in degrees clockwise from the right, when he keeps the line (the option "Any angle"); null: one of the eight directions.</summary>
        public double? Degrees { get; set; }
        public List<int> Faced { get; } = [];
        /// <summary>The option of the body that glides; he fights; the body's place in points of the screen and the time, frame by frame.</summary>
        public bool Glides { get; set; }
        public bool Fights { get; set; }
        /// <summary>The keyboard walks him, not the stick; and the cells whose entry runs something when the step begins.</summary>
        public bool Keyboard { get; set; }
        public Func<CellCoord, bool>? Acts { get; set; }
        public List<(Vec2 At, double Ms)> Bodies { get; } = [];
        public static double Tilt(double push) => Vec2.CircularDeadzone(new(push, 0), Deadzone).Length;

        /// <summary>One frame in the viewer's order: the table, the stick, the body.</summary>
        public Shot Push(double push)
        {
            var before = _frame * 1000 / _rate;
            _frame++;
            Live.At(_frame, _rate);
            _step.AdvanceHost(_frame * 1000 / _rate - before);
            var tilt = Tilt(push);
            var runs = _gait.Chosen(tilt, new ControlSchemeSettings(), 1d / _rate);
            var line = tilt > 0 ? Degrees * Math.PI / 180 : null;
            _walk.Course.Body = Glides && !Fights ? Actor.BodyFrom(StickDoorPush.StepCell(Grid)) : null;
            NeighborDirection? way = tilt <= 0 ? null : line is { } aim ? _walk.Course.Aim(Math.Cos(aim), Math.Sin(aim)) : Way;
            Actor.KeepFacing(line is null ? null : _walk.Course.Facing);
            var answer = _walk.Frame(new(way, Live.StickHeld, runs, StickDoorPush.StepCell(Grid), Live.Runs.WalkRun is not null, false, OnCourse: line is not null), Ms);
            Live.StickHeld = tilt > 0;
            if (answer.Action == HeroInputRules.HeldStickAction.Release)
            {
                Live.Requests.Apply(new ReleaseWalkRequest());
                if (Glides && !Fights) Actor.StopHere((from, to) => Acts?.Invoke(to) == true);
            }
            else if (answer.Target is { } target) Live.Requests.Apply(new WalkRequest(target, Ctrl: false, Held: true, Runs: runs));
            return Spend();
        }

        public Shot Spend()
        {
            Live.Frame(_frame, _rate);
            if (Actor.GlideFrame(Actor.Glide.LedBy(Glides, Fights, false, Live.StickHeld && !Keyboard, Live.Runs.WalkRun is not null), _walk.Course, SimulationTime.At(_frame, _rate))) Live.Adapter.StepPaced(true);
            Bodies.Add((Actor.FootAnchor, Ms));
            var state = Grid.State;
            var at = DiagnosticGridActor.RenderState(state);
            Faced.Add(Actor.State.Facing);
            Assert.AreEqual(Actor.State.Facing, Actor.StandingFacing, "the rules and the save read what is drawn, in every frame");
            var way = Math.Max(Math.Abs(at.Position.X - 10), Math.Abs(at.Position.Y - 10));
            Shots.Add(new(Ms, way, state.Phase, Gait, at.Action, Actor.CurrentFrame, Actor.Profile.Resource(at.Action).FramesPerGroup, state.CommittedCell));
            return Shots[^1];
        }

        /// <summary>A frame of a mouse walk: no stick.</summary>
        public Shot Mouse(WalkRequest? click = null)
        {
            var before = _frame * 1000 / _rate;
            _frame++;
            Live.At(_frame, _rate);
            _step.AdvanceHost(_frame * 1000 / _rate - before);
            if (click is not null) Live.Requests.Apply(click);
            return Spend();
        }

        public void Dispose() => Session.Dispose();
    }

    private sealed class Alone : ISessionCombatWorld
    {
        public IReadOnlyList<SessionCombatCandidate> ScanCombatants(SessionMapId map) => [new(SessionCombatant.Hero, new(0, 0))];
        public SessionCombatantFacts? CombatantFacts(SessionMapId map, string entity) => null;
    }

    private static double TileMs(MovementGait gait, NeighborDirection way) => DiagnosticGridActor.Seconds(GaitTiming.HumanFixed.For(gait, way).Value) * 1000;

    // The stick needs 1 to 6 frames from rest to the edge.
    [TestMethod]
    [DataRow(30, NeighborDirection.XPlus), DataRow(60, NeighborDirection.XPlus), DataRow(120, NeighborDirection.XPlus)]
    [DataRow(30, NeighborDirection.XPlusYPlus), DataRow(60, NeighborDirection.XPlusYPlus), DataRow(120, NeighborDirection.XPlusYPlus)]
    public void AStickPushedAllTheWayRunsWithinATenthOfASecondWithoutAWalkedTile(int rate, NeighborDirection way)
    {
        foreach (var rules in new[] { RuleMode.Original, RuleMode.Steamwoven })
            for (var frames = 1; frames <= 6; frames++)
            {
                using var hand = new Hand(rate, way, rules);
                for (var i = 0; i < 3; i++) hand.Push(0);
                double? pushed = null, runs = null;
                for (var i = 1; i <= rate; i++)
                {
                    var push = Math.Min(1, i / (double)frames);
                    var shot = hand.Push(push);
                    if (Hand.Tilt(push) > 0) pushed ??= shot.Ms;
                    var label = $"{rules} {rate}/s, {frames} frames, frame {i}: {shot}";
                    if (shot.Gait == GaitTiming.RunProvenance) runs ??= shot.Ms;
                    if (runs is null) { Assert.IsTrue(shot.Way < 1, "no walked tile: " + label); continue; }
                    Assert.AreEqual(GaitTiming.RunProvenance, shot.Gait, "he runs on, without a stand between the tiles: " + label);
                    Assert.AreEqual(ActorDiagnosticAction.Run, shot.Action, label);
                }
                Assert.IsTrue(runs - pushed <= 100 + 1e-6, $"{rules} {rate}/s, {frames} frames: runs {runs - pushed} ms after the push");
                // From the run's begin on he covers a run's way.
                var (first, last) = (hand.Shots.First(s => s.Ms == runs), hand.Shots[^1]);
                Assert.AreEqual((last.Ms - first.Ms) / TileMs(MovementGait.Run, way), last.Way - first.Way, .01);
            }
    }

    // The stick goes to the other side of the border at every part of a tile.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AGaitChosenWithinATileHoldsForItsRestWithoutAJump(bool slows)
    {
        const int Rate = 120;
        var (from, to) = slows ? (1d, .5) : (.5, 1d);
        var (before, after) = slows ? (MovementGait.Run, MovementGait.Walk) : (MovementGait.Walk, MovementGait.Run);
        for (var wait = 0; wait < TileMs(before, NeighborDirection.XPlus) * Rate / 1000 + 2; wait++)
        {
            using var hand = new Hand(Rate);
            while (hand.Push(from).Way < 1) { }
            for (var i = 0; i < wait; i++) hand.Push(from);
            var tile = hand.Shots[^1];
            for (var i = 0; i < 2 * Rate; i++) hand.Push(to);
            var shots = hand.Shots.SkipWhile(s => s != tile).ToArray();
            var change = Array.FindIndex(shots, s => s.Gait == GaitTiming.Provenance(after));
            // A quick move inward may be a stick let go: the walk begins when it rests, 25 ms later.
            Assert.IsTrue(slows ? change is > 1 and <= 5 : change == 1, $"wait {wait}: changed after {change} frames");
            var fastest = 1000d / Rate / TileMs(MovementGait.Run, NeighborDirection.XPlus);
            for (var i = 1; i < shots.Length; i++)
            {
                var moved = shots[i].Way - shots[i - 1].Way;
                Assert.IsTrue(moved > 0 && moved <= fastest + 1d / 4096, $"wait {wait}, frame {i}: moved {moved}");
                Assert.AreNotEqual(MovementPhase.Settled, shots[i].Phase, $"wait {wait}, frame {i}: he stands");
            }
            Assert.AreEqual((shots[^1].Ms - shots[change].Ms) / TileMs(after, NeighborDirection.XPlus), shots[^1].Way - shots[change].Way, slows ? .03 : .06, $"wait {wait}: the way at the new pace");
            // The stride goes on from the same part of its cycle.
            double Part(Shot s) => s.Frame / (double)s.Frames;
            var turn = Math.Abs(Part(shots[change]) - Part(shots[change - 1]));
            Assert.IsTrue(Math.Min(turn, 1 - turn) <= 1d / Math.Min(shots[change].Frames, shots[change - 1].Frames) + 1e-9, $"wait {wait}: {shots[change - 1]} then {shots[change]}");
        }
    }

    [TestMethod]
    public void AStickLetGoFromARunWalksNoLastTile()
    {
        foreach (var rate in new[] { 30, 60, 120 })
            for (var frames = 1; frames <= 6 * rate / 30; frames++)
            {
                using var hand = new Hand(rate);
                for (var i = 0; i < rate; i++) hand.Push(1);
                for (var i = 1; i <= rate; i++) Assert.AreNotEqual(GaitTiming.WalkProvenance, hand.Push(Math.Max(0, 1 - i / (double)frames)).Gait, $"{rate}/s, {frames} frames, frame {i}");
                Assert.AreEqual(MovementPhase.Settled, hand.Grid.State.Phase);
            }
    }

    // The pad reports 125 times a second and the game draws faster, so some frames see the same push again.
    [TestMethod]
    [DataRow(180), DataRow(240), DataRow(500)]
    public void AFrameThatSeesTheSamePushAgainIsNoRest(int rate)
    {
        const double Report = 8;
        for (var travel = 40; travel <= 200; travel += 8)
        {
            using var hand = new Hand(rate);
            for (var i = 0; i < rate; i++) hand.Push(1);
            for (var i = 1; i <= rate; i++)
            {
                var push = Math.Max(0, 1 - Math.Floor(i * 1000d / rate / Report) * Report / travel);
                Assert.AreNotEqual(GaitTiming.WalkProvenance, hand.Push(push).Gait, $"{rate}/s, let go in {travel} ms, frame {i}");
            }
        }
    }

    // However little of the tile is left, the run's frames keep their time.
    [TestMethod]
    public void AGaitChosenAtTheVeryEndOfATileIsDrawnAtItsOwnPace()
    {
        var walk = GaitTiming.HumanFixed.For(MovementGait.Walk, NeighborDirection.XPlus).Value;
        foreach (var left in new[] { 1, 2, 5, 100 })
        {
            using var hand = new Hand(60);
            Assert.AreEqual(HeroRequestOutcome.Done, hand.Live.Requests.Apply(new WalkRequest(new(20, 10), Ctrl: false)).Outcome);
            while (hand.Mouse().Way == 0) { }
            var start = hand.Grid.State.Segment!.StartTime.Value;
            var at = new SimulationTime(start + walk * ExactScalar.Create(2 * 4096 - 2 * left + 1, 2 * 4096));
            hand.Actor.Advance(at, []);
            Assert.IsTrue(hand.Actor.Repace(MovementGait.Run, new(at.Value + ExactScalar.Create(1, 4))), $"{left} parts left");
            var step = hand.Grid.State.Segment!;
            Assert.AreEqual(ActorDiagnosticAction.Run, hand.Actor.State.Action);
            Assert.AreEqual(GaitTiming.HumanFixed.FrameMs(MovementGait.Run), GaitTiming.HumanFixed.FrameMs(step.Assessment), 1e-9);
            Assert.AreEqual(new SimulationTime(at.Value + ExactScalar.Create(251, 1000)), step.EndTime);
        }
    }

    [TestMethod]
    public void ALightPushWalksAtOnceAndStaysAWalk()
    {
        foreach (var rate in new[] { 30, 60, 120 })
        {
            using var hand = new Hand(rate);
            var steps = 0;
            hand.Push(0);
            for (var i = 1; i <= rate; i++)
            {
                var shot = hand.Push(.5);
                if (steps == 0 && shot.Way > 0) steps = i;
                Assert.AreNotEqual(GaitTiming.RunProvenance, shot.Gait);
            }
            // The push, the plan, the step's start, its first part: the table's own frames, no wait for the stick to come to rest.
            Assert.AreEqual(4, steps, $"{rate}/s");
        }
    }

    // A hand that goes over the border and back every few frames: each tile is charged and entered once, in the same order as by a steady stick, and the walk of the table goes on.
    [TestMethod]
    public void TheCellsAreAskedOnceWhateverTheStickDoesToTheGait()
    {
        using var steady = new Hand(60);
        using var restless = new Hand(60);
        while (steady.Entered.Count < 20) steady.Push(1);
        for (var i = 0; restless.Entered.Count < 20; i++)
        {
            restless.Push(i % 14 < 7 ? 1 : .5);
            Assert.IsTrue(i < 3000 && (i < 4 || restless.Grid.State.Phase != MovementPhase.Settled), $"frame {i}: he walks on");
        }
        CollectionAssert.AreEqual(steady.Entered.Take(20).ToArray(), restless.Entered.Take(20).ToArray());
        CollectionAssert.AreEqual(steady.Charged.Take(20).Select(c => c.To).ToArray(), restless.Charged.Take(20).Select(c => c.To).ToArray());
        Assert.AreEqual(restless.Charged.Count, restless.Charged.Distinct().Count(), "no tile is charged twice");
    }

    // A click that changes the gait of the mouse's walk changes the next tile, as before.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheWalkOfTheMouseKeepsTheStepUnderWay(bool held)
    {
        using var hand = new Hand(60);
        CellCoord goal = new(20, 10);
        hand.Mouse(new WalkRequest(goal, Ctrl: false));
        while (hand.Shots[^1].Way == 0) hand.Mouse();
        for (var i = 0; i < 6; i++) hand.Mouse();
        var step = hand.Grid.State.Segment!.Assessment;
        hand.Mouse(new WalkRequest(goal, Ctrl: true, Held: held, Repeat: held));
        Assert.AreSame(step, hand.Grid.State.Segment!.Assessment, "the step under way is the one he began");
        while (hand.Shots[^1].Way < 1) { Assert.AreEqual(GaitTiming.WalkProvenance, hand.Gait); hand.Mouse(); }
        Assert.AreEqual(GaitTiming.RunProvenance, hand.Gait, "the next tile runs");
    }

    [TestMethod]
    public void InARoundTheStepUnderWayKeepsItsGait()
    {
        using var hand = new Hand(60);
        while (hand.Push(.5).Way < .2) { }
        var step = hand.Grid.State.Segment!.Assessment;
        Assert.AreEqual(GameSessionDisposition.Changed, hand.Session.StartCombatRound(hand.Session.Version, new Alone()).Disposition);
        hand.Live.Requests.Apply(new WalkRequest(new(16, 10), Ctrl: false, Held: true, Runs: true));
        Assert.AreSame(step, hand.Grid.State.Segment!.Assessment);
    }

    [TestMethod]
    [DataRow(30), DataRow(60), DataRow(120)]
    public void OnALineBetweenTwoDirectionsHeRunsWithoutAStandAndKeepsOneFacing(int rate)
    {
        foreach (var rules in new[] { RuleMode.Original, RuleMode.Steamwoven })
            foreach (var degrees in new[] { 10.0, 15, 45, 58, 60, 75 })
            {
                // From the corner of the ground to the right and down on the screen: both coordinates of the steps grow, or X falls by less than the ground has.
                using var hand = new Hand(rate, rules: rules) { Degrees = degrees };
                for (var i = 0; i < 2 * rate; i++) hand.Push(1);
                var label = $"{rules} {rate}/s {degrees}: {string.Join(" ", hand.Entered)}";
                var begun = hand.Shots.FindIndex(shot => shot.Phase != MovementPhase.Settled);
                Assert.IsTrue(hand.Shots.Skip(begun).All(shot => shot.Phase != MovementPhase.Settled && shot.Action == ActorDiagnosticAction.Run), label);
                Assert.IsTrue(hand.Entered.Count >= 6, label);
                Assert.IsTrue(hand.Entered.Prepend(new(10, 10)).Zip(hand.Entered).Select(step => RoutePlanner.Toward(step.First, step.Second)).Distinct().Count() == 2, "two directions: " + label);
                Assert.AreEqual(1, hand.Faced.Skip(begun).Distinct().Count(), "one facing: " + label + " faced " + string.Join(" ", hand.Faced));
                Assert.AreEqual(hand.Entered.Count, hand.Charged.Count, 1, "no step is asked twice: " + label);

                // Let go he ends his step and stands as he went; the walk of the mouse that follows faces its steps.
                var kept = hand.Faced[^1];
                for (var i = 0; i < rate; i++) hand.Push(0);
                Assert.AreEqual((MovementPhase.Settled, kept), (hand.Shots[^1].Phase, hand.Faced[^1]), label);
                Assert.AreEqual(kept, hand.Actor.StandingFacing, "the rules read what is drawn");
            }
    }

    [TestMethod]
    public void AStepThatIsNotTheSticksIsFaced()
    {
        using var hand = new Hand(60) { Degrees = 60 };
        for (var i = 0; i < 60; i++) hand.Push(1);
        var at = hand.Grid.State.CommittedCell;
        hand.Actor.KeepFacing(null);
        hand.Live.StickHeld = false;
        // A click on the tile beside the line while his last step is under way.
        hand.Mouse(new WalkRequest(new(at.X, at.Y + 8), Ctrl: false));
        for (var i = 0; i < 90; i++) hand.Mouse();
        Assert.AreEqual((int)hand.Grid.State.Facing, hand.Faced[^1], string.Join(" ", hand.Entered));
    }
}
