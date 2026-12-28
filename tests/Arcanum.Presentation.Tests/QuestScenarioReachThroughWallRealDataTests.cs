using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>): the hero's ordinary click on a container beside it with a wall between (0x425840, ledger R6350). Ids and cells only.</summary>
[TestClass]
public sealed class QuestScenarioReachThroughWallRealDataTests
{
    // The way round leads through a window whose far tile is beside the container: in Original that jump ends the order (ledger R6303-4), so the hero opens it at the second click.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, 2)]
    [DataRow(RuleMode.Steamwoven, 1)]
    public void A_click_on_a_container_behind_a_wall_leads_the_hero_round_to_it(RuleMode rules, int clicks)
    {
        if (Open(rules, new(1179, 1464), new(75482, 93726), new(75481, 93725)) is not { } opened) return;
        using var world = opened.World;
        for (var click = 1; click <= clicks; click++)
        {
            Assert.AreEqual(0, Opened(opened), $"before click {click}");
            world.ClickContainer(opened.Container);
            world.Frames(300);
            Assert.AreEqual(new CellCoord(75482, 93727), world.HeroCell, "the cell behind the window");
        }
        Assert.AreEqual(1, Opened(opened), "the container opened");
        Assert.IsTrue(world.Actions.Adapter.StepTowardClear(opened.Container.Entity));
    }

    // The container stands in a locked house and the hero outside, beside its wall or some tiles off: he walks up to the wall and the order ends (ledger R6276-2).
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, 102701, 116853)]
    [DataRow(RuleMode.Steamwoven, 102701, 116853)]
    [DataRow(RuleMode.Original, 102701, 116847)]
    [DataRow(RuleMode.Steamwoven, 102701, 116847)]
    public void A_click_from_outside_a_locked_house_does_not_open_a_container_in_it(RuleMode rules, int x, int y)
    {
        if (Open(rules, new(1604, 1824), new(102700, 116854), new(x, y)) is not { } opened) return;
        using var world = opened.World;
        world.ClickContainer(opened.Container);
        world.Frames(300);
        Assert.AreEqual((0, 1), (Opened(opened), AiExecutorRules.Distance(world.HeroCell, new(102700, 116854))), $"{world.HeroCell}");
        Assert.IsNull(world.Actions.Runs.UseRun, "the order ended");
    }

    private static int Opened((QuestWorld World, AreaInventoryTarget Container) opened) => opened.World.Log.Of("container-open").Count(e => e.Subject == opened.Container.Entity);

    private static (QuestWorld World, AreaInventoryTarget Container)? Open(RuleMode rules, AreaSectorCoordinate sector, CellCoord at, CellCoord stand)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: sector);
        world.UseRules(rules);
        world.StartAi();
        world.Frames(10);
        var container = world.Containers().Single(c => c.Row.WorldX == at.X && c.Row.WorldY == at.Y);
        Assert.IsTrue(world.Actions.Place(stand), "the hero's cell");
        world.Frames(2);
        return (world, container);
    }
}
