using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World.Tests;

/// <summary>The stick that is pushed once and held: when it asks for a walk, and where to.</summary>
[TestClass]
public sealed class HeldStickWalkTests
{
    private const int FrameMs = 50, StepFrames = 6;

    // '.' free, '#' shut, 'D' a door that is shut (its cell cannot be entered); off the rows no ground is loaded.
    private sealed class Ground(params string[] rows) : IRouteStepSource
    {
        public HashSet<CellCoord> Bodies { get; } = [];
        private char At(CellCoord c) => c.Y >= 0 && c.Y < rows.Length && c.X >= 0 && c.X < rows[c.Y].Length ? rows[c.Y][c.X] : ' ';
        public bool Contains(CellCoord cell) => At(cell) != ' ';
        private bool Free(CellCoord cell) => At(cell) == '.' && !Bodies.Contains(cell);
        public RouteStepVerdict Assess(CellCoord from, NeighborDirection direction)
        {
            var to = RoutePlanner.Neighbor(from, direction);
            if (!Contains(to)) return RouteStepVerdict.Unsupported;
            var beside = ((int)direction & 1) == 1 || Free(RoutePlanner.Neighbor(from, (NeighborDirection)(((int)direction + 7) % 8))) && Free(RoutePlanner.Neighbor(from, (NeighborDirection)(((int)direction + 1) % 8)));
            return beside && Free(to) ? RouteStepVerdict.Open : RouteStepVerdict.Blocked;
        }
        public bool Door(CellCoord from, NeighborDirection direction) => At(RoutePlanner.Neighbor(from, direction)) == 'D';
    }

    // The hero as the goal table walks him: a request's walk goes straight to its cell, a step at a time; a shut step ends it.
    private sealed class Hero(Ground ground, CellCoord at)
    {
        private readonly HeldStickWalk _stick = new(() => new(ground, ground.Door));
        private CellCoord? _target;
        private int _step;
        private double _now = 1000;
        public CellCoord At { get; private set; } = at;
        public List<CellCoord> Cells { get; } = [at];
        public List<(double At, CellCoord? Target)> Asks { get; } = [];
        public bool InRound { get; set; }
        public bool Walks => _target is not null;
        public bool Held { get; private set; }

        public void Interrupt() => _target = null;

        public void Frames(NeighborDirection? stick, int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                _now += FrameMs;
                var answer = _stick.Frame(new(stick, Held, true, At, Walks, InRound), _now);
                Held = stick is not null;
                if (answer.Action == HeroInputRules.HeldStickAction.Ask) { Asks.Add((_now, answer.Target)); if (answer.Target is { } to) _target = to; }
                if (answer.Action == HeroInputRules.HeldStickAction.Release) _target = null;
                if (_step > 0) { _step--; continue; }
                if (_target is not { } target) continue;
                if (target == At) { _target = null; continue; }
                var way = RoutePlanner.Toward(At, target);
                if (ground.Assess(At, way) != RouteStepVerdict.Open) { _target = null; continue; }
                Cells.Add(At = RoutePlanner.Neighbor(At, way)); _step = StepFrames - 1;
            }
        }
    }

    [TestMethod]
    public void Before_a_shut_door_he_asks_for_nothing_and_for_a_walk_at_once_when_it_is_open()
    {
        var ground = new Ground(Bush);
        var stick = new HeldStickWalk(() => new(ground, ground.Door));
        Assert.AreEqual(HeroInputRules.HeldStickAction.Ask, stick.Frame(new(NeighborDirection.XPlus, false, true, new(2, 1), false, false), 1000).Action);
        var stands = stick.Stand(NeighborDirection.XPlus, held: true);
        Assert.AreEqual((HeroInputRules.HeldStickAction.None, false), (stands.Action, stands.Turned), "the same push");
        Assert.IsTrue(stick.Stand(NeighborDirection.YPlus, held: true).Turned);
        var goes = stick.Frame(new(NeighborDirection.YPlus, true, true, new(2, 1), false, false), 1010);
        Assert.AreEqual((HeroInputRules.HeldStickAction.Ask, false), (goes.Action, goes.Turned), "still the same push, 10 ms after the last ask");
    }

    [TestMethod]
    public void Through_an_open_door_he_goes_one_step_and_then_the_way_of_the_stick()
    {
        var ground = new Ground(Bush);
        var stick = new HeldStickWalk(() => new(ground, ground.Door));
        var step = stick.Frame(new(NeighborDirection.XPlusYPlus, false, true, new(2, 1), false, false, NeighborDirection.XPlus), 1000);
        Assert.AreEqual((new CellCoord(3, 1), true), (step.Target, step.Turned));
        Assert.AreEqual(HeroInputRules.HeldStickAction.None, stick.Frame(new(NeighborDirection.XPlusYPlus, true, true, new(2, 1), true, false, NeighborDirection.XPlus), 1050).Action);
        var on = stick.Frame(new(NeighborDirection.XPlusYPlus, true, true, new(3, 1), true, false), 1100);
        Assert.AreEqual((HeroInputRules.HeldStickAction.Ask, NeighborDirection.XPlusYPlus, false), (on.Action, RoutePlanner.Toward(new(3, 1), on.Target!.Value), on.Turned));
    }

    [TestMethod]
    public void A_walk_is_asked_for_no_cell_beyond_the_reach()
    {
        var ground = new Ground(Bush);
        var stick = new HeldStickWalk(() => new(ground, ground.Door, way => cell => ground.Contains(cell) && cell.X <= 4));
        Assert.AreEqual(new CellCoord(4, 1), stick.Frame(new(NeighborDirection.XPlus, false, true, new(2, 1), false, false), 1000).Target);
        var none = stick.Frame(new(NeighborDirection.XPlus, true, true, new(4, 1), true, false), 1300);
        Assert.AreEqual((HeroInputRules.HeldStickAction.Ask, (CellCoord?)null), (none.Action, none.Target));
    }

    private static readonly string[] Bush = ["....................", "....................", "......#.............", "....................", "...................."];

    [TestMethod]
    public void He_goes_round_a_bush_with_one_push_and_enters_no_cell_twice()
    {
        var hero = new Hero(new(Bush), new(2, 2));
        hero.Frames(NeighborDirection.XPlus, 14 * StepFrames);
        Assert.IsTrue(hero.At.X >= 12, string.Join(" ", hero.Cells));
        Assert.AreEqual(hero.Cells.Count, hero.Cells.Distinct().Count());
        Assert.IsTrue(hero.Cells.Skip(8).All(cell => cell.Y == hero.At.Y), "past it he goes straight again");
    }

    [TestMethod]
    public void On_free_ground_only_the_clock_repeats_the_request()
    {
        var hero = new Hero(new(Bush), new(1, 0));
        hero.Frames(NeighborDirection.XPlus, 40);
        Assert.IsTrue(hero.Asks.Count is >= 6 and <= 8, $"2 s: {hero.Asks.Count} requests");
        Assert.IsTrue(hero.Cells.All(cell => cell.Y == 0));
    }

    [TestMethod]
    public void A_walk_something_else_ended_starts_again_within_a_quarter_of_a_second()
    {
        foreach (var after in Enumerable.Range(3, 12))
        {
            var hero = new Hero(new(Bush), new(1, 0));
            hero.Frames(NeighborDirection.XPlus, after);
            hero.Interrupt();
            var asks = hero.Asks.Count;
            hero.Frames(NeighborDirection.XPlus, 3);
            Assert.IsTrue(hero.Walks && hero.Asks.Count > asks, $"interrupted after {after} frames");
        }
    }

    [TestMethod]
    public void When_a_body_leaves_the_way_he_goes_on_by_himself()
    {
        var ground = new Ground("##########", "..........", "##########") { Bodies = { new(4, 1) } };
        var hero = new Hero(ground, new(1, 1));
        hero.Frames(NeighborDirection.XPlus, 60);
        Assert.AreEqual(new CellCoord(3, 1), hero.At, "he waits behind it");
        ground.Bodies.Clear();
        hero.Frames(NeighborDirection.XPlus, 4);
        Assert.AreEqual(new CellCoord(4, 1), hero.At);
    }

    [TestMethod]
    public void A_diagonal_push_at_a_door_does_not_slide_along_the_wall()
    {
        var door = new Hero(new("####D#####", "..........", ".........."), new(4, 1));
        door.Frames(NeighborDirection.XPlusYMinus, 30);
        Assert.AreEqual(new CellCoord(4, 1), door.At, "the door is his aim");
        var wall = new Hero(new("##########", "..........", ".........."), new(4, 1));
        wall.Frames(NeighborDirection.XPlusYMinus, 30);
        Assert.AreEqual(1, wall.At.Y);
        Assert.IsTrue(wall.At.X >= 8, "without one he slides");
    }

    [TestMethod]
    public void A_slide_along_a_wall_ends_at_a_door()
    {
        // The clock has just asked when he comes to the door, so only the door itself can stop him in time.
        var ground = new Ground("######D#######", "..............", "..............");
        var stick = new HeldStickWalk(() => new(ground, ground.Door));
        CellCoord? Ask(int x, double now) => stick.Frame(new(NeighborDirection.XPlusYMinus, x > 2, true, new(x, 1), x > 2, false), now) is { Action: HeroInputRules.HeldStickAction.Ask } asks ? asks.Target : null;
        Assert.AreEqual(1, Ask(2, 1000)?.Y, "he slides");
        for (var x = 3; x < 6; x++) Assert.AreEqual(1, Ask(x, 1000 + 40 * x)?.Y);
        var door = stick.Frame(new(NeighborDirection.XPlusYMinus, true, true, new(6, 1), true, false), 1240);
        Assert.AreEqual(HeroInputRules.HeldStickAction.Ask, door.Action, "the slide ends at the door");
        Assert.AreEqual(new CellCoord(7, 0), door.Target, "he heads for what the stick points at, whose step is shut");
        Assert.IsNull(Ask(6, 1250), "and only once");
    }

    [TestMethod]
    public void In_a_round_he_goes_round_nothing_and_only_the_clock_asks()
    {
        var hero = new Hero(new(Bush), new(2, 2)) { InRound = true };
        hero.Frames(NeighborDirection.XPlus, 100);
        Assert.AreEqual(new CellCoord(5, 2), hero.At);
        Assert.IsTrue(hero.Asks.Zip(hero.Asks.Skip(1)).All(pair => pair.Second.At - pair.First.At > HeroInputRules.HeldRepeatMs));
    }

    [TestMethod]
    public void Letting_go_ends_the_walk_and_a_new_push_asks_at_once()
    {
        var hero = new Hero(new(Bush), new(1, 0));
        hero.Frames(NeighborDirection.XPlus, 10);
        hero.Frames(null, 1);
        Assert.IsFalse(hero.Walks);
        var asks = hero.Asks.Count;
        hero.Frames(null, 20);
        Assert.AreEqual(asks, hero.Asks.Count);
        hero.Frames(NeighborDirection.XPlus, 1);
        Assert.AreEqual(asks + 1, hero.Asks.Count);
    }
}
