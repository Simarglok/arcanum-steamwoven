using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>): the hero's Shift click on a container behind an installed window (ledger R6303). Ids and cells only.</summary>
[TestClass]
public sealed class QuestScenarioShiftWindowRealDataTests
{
    private static readonly AreaSectorCoordinate Town = new(1096, 1438);

    // The hero stands at a window's outer tile. In reach: the way is the window and one tile, and the container is beside that tile. Out of reach: the way goes on.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, 70213, 92076, 70214, 92073, "70214,92074 70214,92075", true)]
    [DataRow(RuleMode.Steamwoven, 70213, 92076, 70214, 92073, "70214,92074 70214,92075", true)]
    [DataRow(RuleMode.Original, 70220, 92074, 70224, 92074, "70224,92073 70223,92073", false)]
    public void A_shift_click_on_a_container_behind_a_window_opens_it_when_it_is_in_reach_there(RuleMode rules, int x, int y, int standX, int standY, string way, bool opens)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: Town);
        world.UseRules(rules);
        world.StartAi();
        world.Frames(10);
        var container = world.Containers().Single(c => c.Row.WorldX == x && c.Row.WorldY == y);
        var stand = new CellCoord(standX, standY);
        Assert.IsTrue(world.Actions.Place(stand), "the hero's cell");
        world.Frames(2);
        Assert.IsTrue(AiExecutorRules.Distance(stand, new(x, y)) > AiExecutorRules.HeroContainerUseRange, "out of reach before the jump");
        world.ClickContainer(container, shift: true);
        var trail = new List<string>();
        var last = stand;
        for (var i = 0; i < 400; i++)
        {
            world.Frames(1);
            if (world.HeroCell == last) continue;
            last = world.HeroCell;
            trail.Add($"{last.X},{last.Y}");
        }
        Assert.AreEqual(way, string.Join(" ", trail), "the window and one tile");
        Assert.AreEqual(opens ? 1 : 0, world.Log.Of("container-open").Count(e => e.Subject == container.Entity), "the container opened");
        Assert.AreEqual(!opens, world.Actions.NoWalkEnds.Contains(container.Entity), "the refusal is told");
    }

    // The clear first step (0x425840) of the two-tile reach over the installed walls: a container seen from two tiles away on a straight line.
    [TestMethod, TestCategory("RealData")]
    public void The_step_toward_a_target_two_tiles_away_is_not_clear_through_a_wall()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: Town);
        world.StartAi();
        world.Frames(10);
        int clear = 0, blocked = 0;
        foreach (var container in world.Containers())
        {
            world.ClickContainer(container); // names the target; the placement below ends its order
            for (var i = 0; i < 25; i++)
            {
                var (dx, dy) = (i % 5 - 2, i / 5 - 2);
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != 2 || dx % 2 != 0 || dy % 2 != 0) continue; // on a straight line
                var at = new CellCoord((int)container.Row.WorldX!.Value + dx, (int)container.Row.WorldY!.Value + dy);
                if (!world.Actions.Place(at) || world.HeroCell != at) continue;
                var middle = new CellCoord(at.X - dx / 2, at.Y - dy / 2);
                var open = world.Actions.Adapter.StepOpen(at, middle);
                var toward = world.Actions.Adapter.StepTowardClear(container.Entity);
                if (open) Assert.IsTrue(toward, $"{container.Entity} from {at.X},{at.Y}"); // a critter alone keeps the step from being open and is not counted
                if (toward) clear++; else blocked++;
            }
        }
        Assert.IsTrue(clear > 0 && blocked > 0, $"clear {clear}, blocked {blocked}");
    }
}
