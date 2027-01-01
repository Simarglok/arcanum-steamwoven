using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World.Tests;

/// <summary>The line of a stick that points at any angle, kept by steps to the eight neighbours. Angles are those of the screen, clockwise from the right.</summary>
[TestClass]
public sealed class StickCourseTests
{
    private static readonly NeighborDirection[] Ways = Enum.GetValues<NeighborDirection>();

    private static (double X, double Y) Stick(double degrees) => (Math.Cos(degrees * Math.PI / 180), Math.Sin(degrees * Math.PI / 180));
    private static double Degrees((double X, double Y) way) => Math.Atan2(way.Y, way.X) * 180 / Math.PI;
    private static double Apart(double a, double b) => Math.Abs(Math.IEEERemainder(a - b, 360));
    private static (double X, double Y) Gone(CellCoord cell) => ((cell.Y - cell.X) * 40, (cell.X + cell.Y) * 20);
    private static double Nearest(double degrees) => Ways.Min(way => Apart(Degrees(StickCourse.OnScreen(way)), degrees));

    // '#' at the cells given; everything else is free and loaded, a step between two shut corners is open.
    private sealed class Ground(Func<CellCoord, bool> shut) : IRouteStepSource
    {
        public HashSet<CellCoord> Traps { get; } = [];
        public IReadOnlySet<CellCoord>? KnownTraps => Traps;
        public Func<CellCoord, NeighborDirection, bool> Door { get; init; } = (_, _) => false;
        public bool Contains(CellCoord cell) => true;
        public RouteStepVerdict Assess(CellCoord from, NeighborDirection direction) => shut(RoutePlanner.Neighbor(from, direction)) || Door(from, direction) ? RouteStepVerdict.Blocked : RouteStepVerdict.Open;
    }

    // The hero as the goal table walks him: a request's walk goes straight to its cell, a step in six frames of 50 ms.
    private sealed class Hero(IRouteStepSource ground, Func<CellCoord, NeighborDirection, bool>? door = null)
    {
        private readonly HeldStickWalk _stick = new(() => new(ground, door ?? ((_, _) => false)));
        private CellCoord? _target;
        private bool _held;
        private int _step;
        private double _now = 1000;
        public CellCoord At { get; private set; }
        public List<CellCoord> Cells { get; } = [default];
        public List<NeighborDirection?> Facings { get; } = [];

        public void Frames(Func<int, double> degrees, int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                _now += 50;
                var (x, y) = Stick(degrees(i));
                var answer = _stick.Frame(new(_stick.Course.Aim(x, y), _held, true, At, _target is not null, false, OnCourse: true), _now);
                _held = true;
                if (answer.Action == HeroInputRules.HeldStickAction.Ask) _target = answer.Target;
                if (_step > 0) { _step--; continue; }
                if (_target is not { } target || target == At) { _target = null; continue; }
                var way = RoutePlanner.Toward(At, target);
                if (ground.Assess(At, way) != RouteStepVerdict.Open) { _target = null; continue; }
                Cells.Add(At = RoutePlanner.Neighbor(At, way)); _step = 5;
                Facings.Add(_stick.Course.Facing);
            }
        }
    }

    [TestMethod]
    public void After_ten_tiles_the_way_lies_within_five_degrees_of_the_stick_at_every_angle()
    {
        var worst = 0.0;
        for (var angle = 0; angle < 360; angle += 5)
        {
            var hero = new Hero(new Ground(_ => false));
            hero.Frames(_ => angle, 6 * 40);
            for (var steps = 10; steps < hero.Cells.Count; steps++)
            {
                var off = Apart(Degrees(Gone(hero.Cells[steps])), angle);
                worst = Math.Max(worst, off);
                Assert.IsTrue(off <= 5, $"{angle} degrees, {steps} tiles: {off:F2}");
            }
            Assert.IsTrue(hero.Cells.Count >= 40, $"{angle}: he never stands: {hero.Cells.Count}");
        }
        Console.WriteLine($"worst {worst:F2}");
    }

    [TestMethod]
    public void Near_one_of_the_eight_directions_he_goes_straight_also_with_a_trembling_thumb()
    {
        foreach (var way in Ways)
            foreach (var off in new[] { -3.5, -2, 0, 2, 3.5 })
            {
                var dice = new Random(7025);
                var hero = new Hero(new Ground(_ => false));
                var middle = Degrees(StickCourse.OnScreen(way)) + off;
                hero.Frames(i => middle + (i == 0 ? 0 : dice.NextDouble() * 2 - 1) * Math.Min(1, StickCourse.StraightTo - Math.Abs(off)), 6 * 30);
                Assert.IsTrue(hero.Cells.Zip(hero.Cells.Skip(1)).All(step => RoutePlanner.Neighbor(step.First, way) == step.Second), $"{way} {off}: {string.Join(" ", hero.Cells)}");
            }
    }

    [TestMethod]
    public void A_thumb_that_trembles_by_three_degrees_keeps_the_line_and_the_facing()
    {
        for (var angle = 0; angle < 360; angle++)
        {
            var dice = new Random(angle);
            var hero = new Hero(new Ground(_ => false));
            hero.Frames(_ => angle + dice.NextDouble() * 6 - 3, 6 * 40);
            Assert.IsTrue(Apart(Degrees(Gone(hero.At)), angle) <= 5, $"{angle}: {Degrees(Gone(hero.At)):F1}");
            // A push that begins just beyond the middle of two directions may settle for the other one once.
            Assert.IsTrue(hero.Facings.Zip(hero.Facings.Skip(1)).Count(pair => pair.First != pair.Second) <= 1, $"{angle}: {string.Join(" ", hero.Facings)}");
            CollectionAssert.DoesNotContain(hero.Facings, null);
        }
    }

    [TestMethod]
    public void The_steps_are_the_two_directions_beside_the_line_and_he_faces_the_nearer()
    {
        for (var angle = 0; angle < 360; angle += 5)
        {
            var hero = new Hero(new Ground(_ => false));
            hero.Frames(_ => angle, 6 * 40);
            var steps = hero.Cells.Zip(hero.Cells.Skip(1)).Select(step => Ways.Single(way => RoutePlanner.Neighbor(step.First, way) == step.Second)).ToArray();
            var used = steps.Distinct().ToArray();
            Assert.AreEqual(Nearest(angle) <= StickCourse.StraightFrom ? 1 : 2, used.Length, $"{angle}: {string.Join(" ", steps)}");
            Assert.IsTrue(used.Length == 1 || Math.Abs(used[0] - used[1]) is 1 or 7);
            Assert.AreEqual(Nearest(angle), Apart(Degrees(StickCourse.OnScreen(hero.Facings[0]!.Value)), angle), 1e-9);
        }
    }

    [TestMethod]
    public void A_bush_on_the_line_is_passed_without_a_stand_and_without_a_cell_twice_and_the_line_goes_on()
    {
        for (var angle = 0; angle < 360; angle += 5)
            for (var at = 3; at < 8; at++)
            {
                var free = new Hero(new Ground(_ => false));
                free.Frames(_ => angle, 6 * 10);
                var bush = free.Cells[at];
                var hero = new Hero(new Ground(cell => cell == bush));
                hero.Frames(_ => angle, 6 * 40);
                var label = $"{angle}, bush {bush}: {string.Join(" ", hero.Cells)}";
                Assert.AreEqual(hero.Cells.Count, hero.Cells.Distinct().Count(), label);
                Assert.IsTrue(hero.Cells.Count >= 38, label);
                // What the bush put him aside is not made up for: from there on he goes along the stick.
                var (a, b) = (Gone(hero.Cells[15]), Gone(hero.Cells[^1]));
                Assert.IsTrue(Apart(Degrees((b.X - a.X, b.Y - a.Y)), angle) <= 5.5, label);
            }
    }

    [TestMethod]
    public void Along_a_wall_he_slides_and_soon_faces_the_way_he_goes_and_leaves_it_on_the_line()
    {
        // A wall along X below him that ends after 20 tiles; the stick points down, 65 degrees: YPlus slanted right (27) and XPlusYPlus straight down (90).
        var hero = new Hero(new Ground(cell => cell.X == 1 && cell.Y is >= -3 and <= 20));
        hero.Frames(_ => 65, 6 * 40);
        Assert.IsTrue(hero.Cells.Take(20).All(cell => cell.X == 0), "along the wall: " + string.Join(" ", hero.Cells));
        Assert.IsTrue(hero.Facings.Skip(4).Take(14).All(facing => facing is null), "he faces his steps: " + string.Join(" ", hero.Facings));
        var end = hero.Cells.FindIndex(cell => cell.X > 0);
        var (from, to) = (Gone(hero.Cells[end]), Gone(hero.Cells[^1]));
        Assert.IsTrue(Apart(Degrees((to.X - from.X, to.Y - from.Y)), 65) <= 5, "the wall pulls him nowhere: " + string.Join(" ", hero.Cells));
    }

    [TestMethod]
    public void Neither_step_of_the_line_enters_a_known_trap()
    {
        for (var angle = 0; angle < 360; angle += 5)
        {
            if (Nearest(angle) <= StickCourse.StraightFrom) continue;
            var free = new Hero(new Ground(_ => false));
            free.Frames(_ => angle, 6 * 10);
            var trap = free.Cells[5];
            var ground = new Ground(_ => false);
            ground.Traps.Add(trap);
            var hero = new Hero(ground);
            hero.Frames(_ => angle, 6 * 20);
            CollectionAssert.DoesNotContain(hero.Cells, trap, $"{angle}");
            Assert.IsTrue(hero.Cells.Count > 15);
        }
    }

    [TestMethod]
    public void Where_traps_shut_both_steps_of_the_line_he_goes_round_or_stands()
    {
        var (round, stood) = (0, 0);
        for (var angle = 0; angle < 360; angle += 5)
        {
            if (Nearest(angle) <= StickCourse.StraightFrom) continue;
            var (x, y) = Stick(angle);
            var main = new StickCourse().Aim(x, y);
            var middle = new CellCoord(RoutePlanner.Neighbor(default, main).X * 4, RoutePlanner.Neighbor(default, main).Y * 4);
            foreach (var wide in new[] { 2, 12 })
            {
                // A ring of traps round the start, or a field of a few tiles before him.
                bool Trap(CellCoord cell) => wide == 2 ? Math.Max(Math.Abs(cell.X - middle.X), Math.Abs(cell.Y - middle.Y)) <= 1 : Math.Max(Math.Abs(cell.X), Math.Abs(cell.Y)) == 4;
                var ground = new Ground(_ => false);
                for (var i = -8; i <= 8; i++) for (var j = -8; j <= 8; j++) if (Trap(new(i, j))) ground.Traps.Add(new(i, j));
                var hero = new Hero(ground);
                hero.Frames(_ => angle, 6 * 30);
                Assert.IsFalse(hero.Cells.Any(Trap), $"{angle}, {wide}: {string.Join(" ", hero.Cells)}");
                if (wide == 2 && hero.Cells.Count > 25) round++;
                if (wide == 12) { Assert.IsTrue(hero.Cells.Count < 12); stood++; }
            }
        }
        Assert.IsTrue(round > 0 && stood > 0, $"round {round}, stood {stood}");
    }

    [TestMethod]
    public void A_door_he_is_pushed_at_holds_him()
    {
        bool Door(CellCoord from, NeighborDirection way) => from.X == 4 && RoutePlanner.Neighbor(from, way).X == 5;
        var hero = new Hero(new Ground(_ => false) { Door = Door }, Door);
        // 15 degrees from XPlus: the line leans aside, but what he is pushed at is the door.
        hero.Frames(_ => Degrees(StickCourse.OnScreen(NeighborDirection.XPlus)) + 10, 6 * 20);
        Assert.AreEqual(4, hero.At.X);
    }

    [TestMethod]
    public void A_new_push_begins_a_new_line()
    {
        var course = new StickCourse();
        CellCoord[] Walk()
        {
            course.Forget();
            var cells = new List<CellCoord> { new(50, 50) };
            for (var i = 0; i < 9; i++) { var (x, y) = Stick(50); course.Aim(x, y); course.Moved(cells[^1]); cells.Add(RoutePlanner.Neighbor(cells[^1], course.Next().Way)); }
            return [.. cells];
        }
        var first = Walk();
        CollectionAssert.AreEqual(first, Walk());
        // A new map under him is no step.
        course.Moved(new(5, 5));
        Assert.IsNotNull(course.Facing);
    }

    [TestMethod]
    public void A_stick_without_a_direction_is_refused()
    {
        foreach (var (x, y) in new[] { (0.0, 0.0), (double.NaN, 1), (double.PositiveInfinity, 0) }) Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new StickCourse().Aim(x, y));
    }
}
