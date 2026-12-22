using Arcanum.Data.Area;
using Arcanum.Simulation.Movement;
using Arcanum.Presentation.Scenario;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-COMBAT-5212 pin (<c>DAT_ROOT</c>): the installed main map has steps over a window wall piece (with its portal, which the open attempt does not refuse) that the hero's no-walk run jumps (<see cref="AreaAiHost.WindowBetween"/>, goal 14), and
/// every such step is a cardinal neighbour step. Counts only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioHeroWindowRealDataTests
{
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    [TestMethod, TestCategory("RealData")]
    public void The_installed_town_has_window_steps_a_no_walk_hero_run_jumps()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: Town);
        world.StartAi();
        world.Frames(10);
        var host = world.Ai;
        var steps = new List<(CellCoord From, CellCoord To)>();
        for (var x = (Town.X - 2) * 64; x < (Town.X + 3) * 64; x++)
            for (var y = (Town.Y - 2) * 64; y < (Town.Y + 3) * 64; y++)
                foreach (var direction in Enum.GetValues<NeighborDirection>())
                {
                    var from = new CellCoord((int)x, (int)y);
                    var to = RoutePlanner.Neighbor(from, direction);
                    if (host.WindowBetween(from, to)) steps.Add((from, to));
                }
        Assert.IsTrue(steps.Count > 0, "a window step in the town sector");
        Assert.IsTrue(steps.All(s => AiExecutorRules.Distance(s.From, s.To) == 1 && (s.From.X == s.To.X || s.From.Y == s.To.Y)), "a window is jumped on a cardinal step");
        // The installed windows hold a portal: the jump opens it first (goal 11), so the window goal and the door goal meet on every one of them.
        var closed = steps.Count(s => host.ClosedDoorBetween(AiSchedulerRules.Pc, s.From, s.To) is not null);
        Assert.AreEqual(steps.Count, closed, "every installed window step near the town lies over a closed, idle portal");
    }
}
