using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-WORLD-6786 scenario (<c>DAT_ROOT</c>, the game folder): two creatures of the Crash Site walk two sectors to the east, one dies there, and the hero goes into the cave and comes back. The way out of the cave opens
/// the window around another sector than the start's, which does not hold the cells they went to; each is still where it was, there and after a window move and a save and a load. (The drawing is the smoke stage <c>fallen-place</c>.)
/// </summary>
[TestClass]
public sealed class QuestScenarioFallenPlaceRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private static readonly CellCoord CrashSite = new(92958, 82592);
    private const int Beyond = 93000;

    [TestMethod, TestCategory("RealData")]
    public void A_creature_lies_and_stands_where_it_was_left_after_the_cave_a_window_move_and_a_load()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, CrashSite);
        world.StartRound(); world.StartAi();
        var main = world.MapNumber;
        var walkers = world.Ai.Scene.Npcs.Where(n => n.Origin.X is > 92970 and < 92992 && !world.Session.QueryNpcDeadByLife(n.Entity)).OrderBy(n => n.Entity, StringComparer.Ordinal).Take(2).Select(n => n.Entity).ToArray();
        Assert.AreEqual(2, walkers.Length);
        foreach (var npc in walkers)
            while (world.Ai.Tile(npc) is { } at && at.X < Beyond) world.Ai.BeginCritterUntestedStep(npc, new(at.X + 1, at.Y), true);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, SessionLifeTarget.Critter(walkers[0], new LifeFacts(), LifeState.Unharmed)).Disposition);
        world.Frames(60);
        var left = walkers.ToDictionary(npc => npc, npc => (Cell: world.Ai.Tile(npc)!.Value, Facing: world.Ai.FacingOf(npc)));
        Assert.AreEqual(Beyond, left[walkers[0]].Cell.X);

        var there = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != main) ?? throw new AssertFailedException("the Crash Site has the way into the cave");
        there.StartRound(); there.StartAi(); there.Frames(20);
        var back = QuestScenarioMapChangeRealDataTests.UseExit(there, site => site.DestinationRuntime == main) ?? throw new AssertFailedException("the cave has the way out");
        back.StartRound(); back.StartAi();
        Assert.IsFalse(back.Ai.Scene.Steps.IsAdmitted(new(Beyond, left[walkers[0]].Cell.Y)), "the window of the way out does not hold the cell the creature died on");
        foreach (var (npc, place) in left) Assert.AreEqual(place, (back.Ai.Tile(npc)!.Value, back.Ai.FacingOf(npc)), $"after the cave: {back.Ai.TraceOf(npc)?.Step}");
        Dead(back, "after the cave");

        back.Frames(60);
        back.SaveAndLoad(); back.StartAi();
        Dead(back, "after a load");
        var moved = back.StreamWindow(Map, new(Beyond >> 6, left[walkers[0]].Cell.Y >> 6));
        Assert.IsTrue(moved.Ai.Scene.Steps.IsAdmitted(new(Beyond, left[walkers[0]].Cell.Y)), "the window now holds the cell");
        Dead(moved, "after the window move");

        void Dead(QuestWorld shown, string when)
        {
            var (npc, place) = (walkers[0], left[walkers[0]]);
            Assert.AreEqual(place, (shown.Ai.Tile(npc)!.Value, shown.Ai.FacingOf(npc)), when);
            Assert.AreEqual(place.Cell, shown.Session.QueryNpcPlace(npc)?.World, "the record, " + when);
            Assert.IsTrue(shown.Session.QueryNpcDeadByLife(npc), when);
            Assert.AreEqual(place.Cell, shown.CellOf(npc), "the cell it is searched and hovered on, " + when);
        }
    }
}
