using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>The segments an NPC of the AI host walks near an object (ledgers R5879-1 and R6276-1 to R6276-4), over invented rows and cells.</summary>
[TestClass]
public sealed class AreaNearRoute6276Tests
{
    private static readonly CellCoord Start = AreaAiRouteTests.NpcCell;
    private static CellCoord At(int east, int south = 0) => new(Start.X + east, Start.Y + south);

    private static AiPath? Plan(AreaAiRouteTests.Scene scene, int range, string target = AiSchedulerRules.Pc, bool endsBeside = false) =>
        scene.Host.PlanPath(scene.Npc, new AiPathRequest(AiPathKind.Near, target, null, range, false, false) { NearOccupied = endsBeside });

    private static AreaAiRouteTests.Scene Open(CellCoord hero, RuleMode rules, bool blocked = false, Dictionary<AreaStepCell, AreaStepWallEdge[]>? walls = null,
        Func<GameSessionOwner, AreaAiScene, AreaAiScene>? adjust = null) =>
        AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)), hero: () => hero, rules: rules, walls: walls, wall: blocked ? cell => cell == hero : null, adjust: adjust);

    // Range 2 is the follower's, 5 the spread-out one's, 1 with the run's flag 0x4000 the item use's, the use of an item with a skill and the skill's.
    [TestMethod]
    [DataRow(3, 2, 2, 1)]
    [DataRow(8, 2, 7, 6)]
    [DataRow(9, 2, 7, 7)]
    [DataRow(12, 2, 7, 10)]
    [DataRow(6, 5, 5, 1)]
    [DataRow(9, 5, 7, 4)]
    [DataRow(2, 1, 1, 1)]
    [DataRow(8, 1, 7, 7)]
    [DataRow(9, 1, 7, 8)]
    public void Original_walks_to_the_tile_before_a_critter_in_segments_of_seven_and_Steamwoven_to_the_range(int distance, int range, int original, int steamwoven)
    {
        foreach (var (rules, steps) in new[] { (RuleMode.Original, original), (RuleMode.Steamwoven, steamwoven) })
        {
            var scene = Open(At(distance), rules);
            using var session = scene.Session;
            CollectionAssert.AreEqual(Enumerable.Range(1, steps).Select(n => At(n)).ToArray(), Plan(scene, range, endsBeside: range == 1)!.Steps.ToArray(), $"{rules}");
        }
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_way_goes_round_a_wall_the_target_stands_behind(RuleMode rules)
    {
        // The wall runs along the west edge of the target's column.
        var walls = Enumerable.Range(-2, 5).ToDictionary(n => new AreaStepCell(At(4).X, At(4, n).Y),
            n => new[] { new AreaStepWallEdge(AreaAiRouteTests.Key(500 + n), new(At(4).X, At(4, n).Y), 1, false, AreaStepEdgeRule.Block, "TEST", RawRotation: 0) });
        var scene = Open(At(4), rules, walls: walls);
        using var session = scene.Session;
        var way = Plan(scene, 1, endsBeside: true)!.Steps;
        Assert.AreNotEqual(At(3), way[^1], "not the tile on this side of the wall");
        Assert.IsTrue(way.Length > 3, "round the wall");
    }

    [TestMethod]
    [DataRow(4, 2, false, 2)]
    [DataRow(12, 2, false, 7)]
    [DataRow(8, 5, false, 3)]
    [DataRow(12, 5, false, 4)]
    [DataRow(5, 5, false, 0)]
    [DataRow(4, 1, true, 3)]
    [DataRow(12, 1, true, 8)]
    [DataRow(8, 5, true, 7)]
    public void On_a_blocked_tile_the_second_plan_ends_at_the_range_unless_the_run_ends_beside(int distance, int range, bool endsBeside, int steps)
    {
        var scene = Open(At(distance), RuleMode.Original, blocked: true);
        using var session = scene.Session;
        Assert.AreEqual(steps, Plan(scene, range, endsBeside: endsBeside)?.Steps.Length ?? 0);
    }

    // A portal, a wall and an item are not switched off for the search, so nothing is taken off their path; a container and a scenery are.
    [TestMethod]
    [DataRow(0, 8)]
    [DataRow(1, 8)]
    [DataRow(2, 7)]
    [DataRow(3, 7)]
    public void Only_a_container_and_a_scenery_lose_the_step_a_critter_does(int type, int steps)
    {
        const string Target = "object";
        var scene = Open(new(1, 1), RuleMode.Original, adjust: (_, s) => s with { ObjectFacts = id => id == Target ? new(type, At(10)) : null });
        using var session = scene.Session;
        Assert.AreEqual(steps, Plan(scene, 1, Target, endsBeside: true)!.Steps.Length);
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_walk_onto_the_tile_loses_no_step(RuleMode rules)
    {
        var scene = Open(At(3), rules);
        using var session = scene.Session;
        Assert.AreEqual(At(3), Plan(scene, 0, endsBeside: true)!.Steps[^1]);
    }
}
