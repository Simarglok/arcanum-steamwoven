using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The step half of the original's range test (0x425840, ledger R6276-4 and R6350): what counts on the first step toward a target.</summary>
[TestClass]
public sealed class AreaRangeStepTests
{
    // The walker at (10,10), the target two tiles along +Y or diagonally away.
    internal static readonly CellCoord Walker = new(10, 10);
    internal static readonly NeighborDirection Straight = NeighborDirection.YPlus;
    internal static CellCoord Ahead(int steps) { var at = Walker; for (var i = 0; i < steps; i++) at = RoutePlanner.Neighbor(at, Straight); return at; }

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string('b', 64), 100);
    private static AreaStepCell At(CellCoord cell) => new(cell.X, cell.Y);

    internal static AreaRouteSource Source(IEnumerable<(CellCoord Cell, int Edge, AreaStepEdgeRule Rule, bool Portal)>? edges = null, IEnumerable<(CellCoord Cell, int Type)>? objects = null,
        CellCoord? blockedTile = null, AreaOccupancy? live = null, bool dead = false, AreaPortalPassage? passage = null, bool unread = false)
    {
        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 32; x++) for (var y = 0; y < 32; y++)
            terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported,
                blockedTile == new CellCoord(x, y) ? CardinalTraversalDisposition.Blocked : CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        var walls = (edges ?? []).Select((e, i) => new AreaStepWallEdge(Key(100 + i), At(e.Cell), e.Edge, false, e.Rule, "TEST", e.Portal ? e.Edge : -1))
            .GroupBy(w => w.Cell).ToDictionary(g => g.Key, g => g.ToArray());
        var things = (objects ?? []).Select((o, i) => new AreaStepObjectEvaluation(Key(i), At(o.Cell), o.Type, unread ? CardinalTraversalCoverage.Unknown : CardinalTraversalCoverage.Supported,
            CardinalTraversalApplicability.Applicable, unread ? null : CardinalTraversalDisposition.Blocked, "TEST")).GroupBy(o => o.Cell).ToDictionary(g => g.Key, g => g.ToArray());
        var steps = new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], terrain, things, walls);
        return new(steps, new AreaChart(0, 0, new(0, 0), "TEST"), () => live, passage is { } p ? () => new Dictionary<AreaObjectKey, AreaPortalPassage> { [Key(100)] = p } : null, dead: _ => dead);
    }

    private static (bool Original, bool Steamwoven) Clear(AreaRouteSource source, CellCoord? target = null) =>
        (source.RangeStepClear(Walker, target ?? Ahead(2), passesDoors: true), source.RangeStepClear(Walker, target ?? Ahead(2), passesDoors: false));

    [TestMethod]
    public void A_wall_on_the_first_step_counts_on_either_tile_of_the_edge_and_a_wall_farther_on_does_not()
    {
        var edge = (int)Straight;
        Assert.AreEqual((true, true), Clear(Source()));
        Assert.AreEqual((false, false), Clear(Source([(Walker, edge, AreaStepEdgeRule.Block, false)])));
        Assert.AreEqual((false, false), Clear(Source([(Ahead(1), (edge + 4) % 8, AreaStepEdgeRule.Block, false)])));
        Assert.AreEqual((true, true), Clear(Source([(Ahead(1), edge, AreaStepEdgeRule.Block, false)])), "the second step is not asked");
    }

    [TestMethod]
    public void A_door_the_walker_cannot_open_counts_in_Steamwoven_only_and_one_it_opens_in_neither()
    {
        var door = new[] { (Walker, (int)Straight, AreaStepEdgeRule.Block, true) };
        Assert.AreEqual((true, false), Clear(Source(door)));
        Assert.AreEqual((true, false), Clear(Source(door, passage: AreaPortalPassage.Blocked)));
        Assert.AreEqual((true, true), Clear(Source(door, passage: AreaPortalPassage.Open)));
    }

    [TestMethod]
    public void A_wall_or_a_door_whose_record_cannot_be_read_counts()
    {
        Assert.AreEqual((false, false), Clear(Source(objects: [(Walker, 0)], unread: true)));
        Assert.AreEqual((false, false), Clear(Source(objects: [(Ahead(1), 0)], unread: true)));
        Assert.AreEqual((true, false), Clear(Source(objects: [(Ahead(1), 1)], unread: true)));
        Assert.AreEqual((true, true), Clear(Source(objects: [(Ahead(1), 5)], unread: true)), "a thing never does");
    }

    [TestMethod]
    public void An_object_a_critter_a_live_actor_and_a_created_piece_on_the_first_step_do_not_count()
    {
        Assert.AreEqual((true, true), Clear(Source(objects: [(Ahead(1), 5)])), "a barrel");
        Assert.AreEqual((true, true), Clear(Source(objects: [(Ahead(1), AreaOccupancyRules.NpcType)])), "a critter");
        Assert.AreEqual((true, true), Clear(Source(live: new([], [Ahead(1)]))), "a live actor");
        Assert.AreEqual((true, true), Clear(Source(live: AreaOccupancy.None.WithPieces(new HashSet<CellCoord> { Ahead(1) }))), "a piece of a wall spell");
        // The planner still refuses the same steps.
        Assert.AreEqual(RouteStepVerdict.Blocked, Source(objects: [(Ahead(1), 5)]).Assess(Walker, Straight));
    }

    [TestMethod]
    public void The_terrain_of_the_targets_tile_counts_and_that_of_the_first_step_does_not()
    {
        Assert.AreEqual((false, false), Clear(Source(blockedTile: Ahead(2))));
        Assert.AreEqual((true, true), Clear(Source(blockedTile: Ahead(1))));
        Assert.AreEqual((true, true), Clear(Source(blockedTile: Walker), Walker), "on the target's own tile there is no step");
    }

    [TestMethod]
    public void A_window_is_a_wall_to_a_diagonal_step_and_to_a_walker_that_jumps_none()
    {
        var window = new[] { (Walker, (int)Straight, AreaStepEdgeRule.WindowJump, false) };
        Assert.AreEqual((true, true), Clear(Source(window)));
        Assert.AreEqual((false, false), Clear(Source(window, live: AreaOccupancy.None.WithWindowsBlocked())));
        Assert.AreEqual((false, false), Clear(Source(window), RoutePlanner.Neighbor(Walker, (NeighborDirection)(((int)Straight + 1) % 8))));
    }

    [TestMethod]
    public void On_a_diagonal_step_the_first_blocker_decides_so_an_object_on_the_first_corner_hides_a_wall_behind_it()
    {
        var diagonal = (NeighborDirection)(((int)Straight + 1) % 8);
        var target = RoutePlanner.Neighbor(RoutePlanner.Neighbor(Walker, diagonal), diagonal);
        var corner = Ahead(1);
        // The last leg's wall, met from the clockwise corner.
        var other = RoutePlanner.Neighbor(Walker, (NeighborDirection)(((int)diagonal + 1) % 8));
        var wall = new[] { (other, (int)Straight, AreaStepEdgeRule.Block, false) };
        Assert.AreEqual((false, false), Clear(Source(wall), target));
        Assert.AreEqual((true, true), Clear(Source(wall, [(corner, 5)]), target));
        Assert.AreEqual((false, false), Clear(Source(wall, [(corner, AreaOccupancyRules.NpcType)], dead: true), target), "a dead critter hides nothing");
        Assert.AreEqual((false, false), Clear(Source(wall, [(corner, 5)], live: new([Key(0)], [])), target), "nor does an object that is gone");
        // The target beside the walker hides nothing itself.
        var beside = RoutePlanner.Neighbor(Walker, diagonal);
        Assert.AreEqual((false, false), Clear(Source(wall, [(beside, 5)], live: new([], [beside])), beside));
    }
}
