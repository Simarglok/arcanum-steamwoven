using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>How long a way round the AI host's walks take (ledger R7005-1): the walk's budget under Original, the request's whole budget under Steamwoven. Invented cells and walls.</summary>
[TestClass]
public sealed class AreaWalkBudget7005Tests
{
    private static readonly CellCoord Start = AreaAiRouteTests.NpcCell;
    private static readonly CellCoord Goal = new(Start.X + 2, Start.Y);

    // A wall of blocked ground between the two, so many tiles to each side.
    private static Func<CellCoord, bool> Wall(int up, int down) => cell => cell.X == Start.X + 1 && cell.Y >= Start.Y - up && cell.Y <= Start.Y + down;

    private static IEnumerable<(string Name, AiPathRequest Request)> Walks()
    {
        yield return ("to a tile", new(AiPathKind.ToTile, null, Goal, 0, false, false));
        yield return ("a script's", new(AiPathKind.ToTile, null, Goal, 0, false, false) { Scripted = true });
        yield return ("onto an object", new(AiPathKind.Near, null, Goal, 0, false, false));
        yield return ("an escape", new(AiPathKind.Escape, null, Goal, 1, false, false));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_way_round_longer_than_the_walks_budget_is_no_way_under_Original_only(bool companion)
    {
        foreach (var (rules, half, found) in new[] { (RuleMode.Original, 2, true), (RuleMode.Original, 8, false), (RuleMode.Steamwoven, 2, true), (RuleMode.Steamwoven, 8, true) })
        {
            var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)), rules: rules, companion: companion, led: companion, wall: Wall(half, half));
            using var session = scene.Session;
            foreach (var (name, request) in Walks())
                Assert.AreEqual(found, scene.Host.PlanPath(scene.Npc, request) is not null, $"{rules}, {name}, a wall {half} tiles to each side");
        }
    }

    // The original plans such a walk from the tile ahead, or puts a step before it, and takes one from the budget; the budget itself counts from the tile the walker is on.
    [TestMethod]
    [DataRow(AiPathKind.Escape, false)]
    [DataRow(AiPathKind.ToTile, true)]
    public void A_walker_off_its_tiles_centre_has_one_less(AiPathKind kind, bool facingFirst)
    {
        var told = 0;
        for (var east = 2; east <= 4; east++) for (var south = -2; south <= 2; south++) for (var half = 2; half <= 8; half++)
        {
            var goal = new CellCoord(Start.X + east, Start.Y + south);
            var request = new AiPathRequest(kind, null, goal, 1, false, false) { FacingFirst = facingFirst };
            var budget = RouteLimits.WalkBudget(Start, goal);
            var row = AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1));
            row = row with { EffectiveFields = [.. row.EffectiveFields.Where(f => f.Slot != 0), AreaAiRouteTests.Field(0, 0x20000000 | 3 << 11), AreaAiRouteTests.Field(2, 8), AreaAiRouteTests.Field(3, -5)] };
            var scene = AreaAiRouteTests.Open(row, hero: () => null, rules: RuleMode.Original, wall: Wall(half, half));
            using var session = scene.Session;
            // Rotation 3 faces along +Y.
            var from = facingFirst ? new CellCoord(Start.X, Start.Y + 1) : Start;
            bool Way(int most) => RoutePlanner.Plan(new AreaRouteSource(scene.Steps!, new AreaChart(0, 0, new(0, 0), "TEST")), from, goal, new RouteLimits().WithBudget(most)).Outcome == RouteOutcome.Found;
            Assert.AreEqual(Way(budget - 1), scene.Host.PlanPath(scene.Npc, request) is not null, $"{goal}, a wall {half} tiles to each side");
            if (Way(budget) != Way(budget - 1)) told++;
        }
        Assert.IsTrue(told > 0, "some wall tells the two budgets apart");
    }
}
