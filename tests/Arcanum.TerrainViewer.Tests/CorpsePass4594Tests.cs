using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-WORLD-4594: a dead PC or NPC blocks no planned or admitted step, in both rule modes (the original's tile test 0x43FE00 skips a critter
/// its dead test 0x45D8D0 calls dead, ledger LR12). A death is a session write that the AI movers' version does not count, so the overlays that
/// keep a mover's cell held carry a life stamp. Invented rows only: the NPC of <see cref="AreaAiRouteTests"/>, walked off its cell and killed there.
/// </summary>
[TestClass]
public sealed class CorpsePass4594Tests
{
    private static readonly CellCoord Body = new(AreaAiRouteTests.HeroCell.X - 1, AreaAiRouteTests.HeroCell.Y);
    private static readonly AreaChart Chart = new(0, 0, new(0, 0), "TEST");

    private sealed class Live(AreaAiRouteTests.Scene scene, AreaGridSession grid) : IPcOccupancyLive
    {
        public GameSessionOwner? Session => scene.Session;
        public AreaGridSession? Grid => grid;
        public int Map => AreaAiRouteTests.Map;
        public AreaObjectTargets? ObjectTargets() => null;
        public AreaAiHost? Ai => scene.Host;
        public AreaCompanionGroup? Companions => null;
        public AreaCombatHost? Combat => scene.Combat;
    }

    private static AreaAiRouteTests.Scene Scene(RuleMode rules)
    {
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1)), hero: () => AreaAiRouteTests.HeroCell, rules: rules);
        var key = scene.Host.Scene.Npcs.Single(n => n.Entity == scene.Npc).Row.Key;
        scene.Host.Movers.Restore(scene.Npc, key, AreaAiRouteTests.NpcCell, Body, NeighborDirection.XPlus);
        return scene;
    }

    private static void Kill(AreaAiRouteTests.Scene scene)
    {
        var target = scene.Combat!.Build(scene.Session, scene.Npc).Combat?.Target ?? throw new AssertFailedException("the NPC has no combat build");
        Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.Kill(scene.Session.Version, target).Disposition);
    }

    // The hero's overlay keeps its movers' part while the movers' version stays; the death moves no mover, and the cell is let go all the same.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_heros_overlay_lets_go_of_the_cell_of_a_mover_that_died_there(RuleMode rules)
    {
        var scene = Scene(rules);
        using var session = scene.Session;
        var grid = new AreaGridSession(scene.Steps!, SimulationTime.At(0), StepDuration.Of(1), chart: Chart, start: AreaAiRouteTests.HeroCell);
        var overlay = new AreaPcOverlay(new Live(scene, grid));
        var alive = overlay.Pc();
        CollectionAssert.Contains(alive!.Occupied.ToArray(), Body, "a living mover holds its cell");
        Assert.AreSame(alive, overlay.Pc(), "kept while nothing changed");
        var version = scene.Host.Movers.Version;
        Kill(scene);
        Assert.AreEqual(version, scene.Host.Movers.Version, "a death moves no mover");
        var dead = overlay.Pc();
        CollectionAssert.DoesNotContain(dead!.Occupied.ToArray(), Body, "a dead mover holds no cell");
        Assert.AreSame(dead, overlay.Pc(), "kept again while the dead stay the same");
        CollectionAssert.DoesNotContain(overlay.ForCompanion(AreaOccupancy.None).Occupied.ToArray(), Body, "a companion's step lets it go too");
    }

    // The AI host's planner overlay is kept on the session's version, which a death moves: the hero's step onto the body is then clear.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_ai_hosts_overlay_lets_go_of_the_cell_of_a_mover_that_died_there(RuleMode rules)
    {
        var scene = Scene(rules);
        using var session = scene.Session;
        Assert.IsFalse(scene.Host.StepClear(AiSchedulerRules.Pc, Body), "a living mover holds its cell");
        var before = scene.Session.Version;
        Kill(scene);
        Assert.AreNotEqual(before, scene.Session.Version, "a death is a session write");
        Assert.IsTrue(scene.Host.MoverDead(scene.Npc));
        Assert.IsTrue(scene.Host.StepClear(AiSchedulerRules.Pc, Body), "a dead mover holds no cell");
    }
}
