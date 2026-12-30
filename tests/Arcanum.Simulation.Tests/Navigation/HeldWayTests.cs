using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Navigation;

/// <summary>The way of a hero a held stick walks: straight, round a small obstacle and back to the stick's direction, never back and never to and fro.</summary>
[TestClass]
public sealed class HeldWayTests
{
    // The cells he enters with the stick held toward one direction, until he stands or left the rows' middle part.
    private static List<CellCoord> Walk(GridSource ground, CellCoord from, NeighborDirection stick, int steps = 40, Func<CellCoord, NeighborDirection, bool>? shuns = null)
    {
        var (cells, at, side) = (new List<CellCoord>(), from, 0);
        for (var i = 0; i < steps && HeldWay.Next(ground, at, stick, side, shuns) is { } way; i++)
        {
            at = RoutePlanner.Neighbor(at, way); side = HeldWay.SideAfter(stick, way);
            Assert.IsFalse(cells.Contains(at) || at == from, $"he enters {at} a second time: {string.Join(" ", cells)}");
            cells.Add(at);
        }
        return cells;
    }

    private static bool Reaches(GridSource ground, CellCoord from, NeighborDirection stick, int x) => Walk(ground, from, stick).Any(cell => cell.X >= x);

    [TestMethod]
    public void On_free_ground_he_goes_straight()
    {
        var cells = Walk(GridSource.Open(12, 5), new(1, 2), NeighborDirection.XPlus);
        Assert.IsTrue(cells.All(cell => cell.Y == 2));
        Assert.AreEqual(11, cells[^1].X, "to the end of the ground, where he stands and does not slide along");
    }

    [TestMethod]
    public void He_goes_round_a_bush_and_on_in_the_direction_of_the_stick()
    {
        var ground = new GridSource("............", "............", "....#.......", "............", "............");
        var cells = Walk(ground, new(1, 2), NeighborDirection.XPlus);
        Assert.AreEqual(11, cells[^1].X);
        Assert.IsTrue(cells.Count <= 12, "one step aside: " + string.Join(" ", cells));
        Assert.AreEqual(1, cells.Zip(cells.Skip(1)).Count(pair => pair.First.X == pair.Second.X), "one step beside the stick, all others win ground");
    }

    [TestMethod]
    public void He_goes_round_on_the_side_that_leads_past()
    {
        foreach (var rows in new[]
        {
            new[] { "............", "#####.......", "....#.......", "....#.......", "............", "............" },
            ["............", "............", "....#.......", "....#.......", "#####.......", "............"],
        })
            Assert.IsTrue(Reaches(new GridSource(rows), new(2, rows[1][0] == '#' ? 2 : 3), NeighborDirection.XPlus, 11), string.Join("/", rows));
    }

    [TestMethod]
    public void A_diagonal_stick_goes_round_too()
    {
        var ground = new GridSource("............", "............", "............", "...##.......", "...##.......", "............", "............", "............", "............", "............");
        Assert.IsTrue(Reaches(ground, new(1, 1), NeighborDirection.XPlusYPlus, 8));
    }

    [TestMethod]
    public void At_a_long_wall_he_slides_by_a_slanted_stick_and_stands_by_a_square_one()
    {
        var wall = new GridSource("####################", "....................", "....................", "....................");
        var cells = Walk(wall, new(2, 1), NeighborDirection.XPlusYMinus);
        Assert.IsTrue(cells.All(cell => cell.Y == 1) && cells[^1].X == 19, "along the wall: " + string.Join(" ", cells));
        Assert.AreEqual(0, Walk(wall, new(9, 1), NeighborDirection.YMinus).Count, "straight into it he stands");
    }

    [TestMethod]
    public void In_a_corner_he_stands_and_does_not_turn_back()
    {
        var corner = new GridSource("##########", ".........#", ".........#", ".........#", ".........#", ".........#", ".........#", ".........#", ".........#", ".........#", ".........#", ".........#");
        Assert.AreEqual(0, Walk(corner, new(8, 1), NeighborDirection.XPlusYMinus).Count);
        Assert.AreEqual(0, Walk(corner, new(8, 1), NeighborDirection.XPlus).Count);
    }

    [TestMethod]
    public void After_a_step_beside_the_stick_he_does_not_go_back_when_the_way_shuts()
    {
        const NeighborDirection stick = NeighborDirection.XPlus;
        string[] open = ["............", "....#.......", "....#.......", "....#.......", "............", "............"], shut = ["####........", .. open[1..]];
        var from = new CellCoord(3, 3);
        var up = HeldWay.SideAfter(stick, NeighborDirection.YMinus);
        Assert.AreEqual(NeighborDirection.YPlus, HeldWay.Next(new GridSource(open), from, stick), "the shorter way first");
        Assert.AreEqual(NeighborDirection.YMinus, HeldWay.Next(new GridSource(open), from, stick, up), "once he went up he keeps to that side");
        Assert.IsNull(HeldWay.Next(new GridSource(shut), from, stick, up), "and stands when it shuts");
    }

    [TestMethod]
    public void A_way_round_crosses_no_window_no_known_trap_no_fire_and_no_door()
    {
        string[] rows = ["#####.......", "....#.......", "............", "#####......."];
        var from = new CellCoord(3, 1);
        Assert.AreEqual(NeighborDirection.YPlus, HeldWay.Next(new GridSource(rows), from, NeighborDirection.XPlus));
        Assert.IsNull(HeldWay.Next(new GridSource(rows) { Extra = (at, _) => at.X == 3 ? 50 : 0 }, from, NeighborDirection.XPlus), "a window");
        Assert.IsNull(HeldWay.Next(new GridSource(rows) { Traps = [new(3, 2)] }, from, NeighborDirection.XPlus), "a trap");
        Assert.IsNull(HeldWay.Next(new GridSource(rows) { Fires = new HashSet<CellCoord> { new(3, 2) } }, from, NeighborDirection.XPlus), "a fire");
        Assert.IsNull(HeldWay.Next(new GridSource(rows), from, NeighborDirection.XPlus, shuns: (at, step) => at.Y == 1 && step != NeighborDirection.XPlus), "a door");
        Assert.AreEqual(NeighborDirection.XPlus, HeldWay.Next(new GridSource(rows) { Traps = [new(3, 1)] }, new(2, 1), NeighborDirection.XPlus), "where the stick itself points he goes");
    }
}
