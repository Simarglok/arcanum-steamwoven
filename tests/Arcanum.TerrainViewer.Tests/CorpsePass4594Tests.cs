using System.Diagnostics;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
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

    // The dead test of a step's T0 critter record (the planner's and the step test's): the NPC's record on its own cell refuses the step while it
    // lives and not once it is dead. A mover the session has no life for (no combat build) is alive: it holds its cell.
    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_dead_npcs_record_blocks_no_ai_step_and_a_critter_with_no_life_is_alive(RuleMode rules)
    {
        var npc = AreaAiRouteTests.NpcCell;
        var row = AreaAiRouteTests.Npc(0, [], 0, (1, 1), (1, 1));
        var objects = new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>
        {
            [new(npc.X, npc.Y)] = [new(row.Key, new(npc.X, npc.Y), AreaOccupancyRules.NpcType, CardinalTraversalCoverage.Supported,
                CardinalTraversalApplicability.Applicable, CardinalTraversalDisposition.Blocked, "TEST")],
        };
        var scene = AreaAiRouteTests.Open(row, hero: () => npc with { X = npc.X + 1 }, rules: rules, objects: objects);
        using var session = scene.Session;
        Assert.IsFalse(scene.Host.StepClear(AiSchedulerRules.Pc, npc), "a living NPC's record refuses the step");
        Kill(scene);
        Assert.IsTrue(scene.Host.StepClear(AiSchedulerRules.Pc, npc), "a dead NPC's record refuses none");

        // A critter the combat host cannot build (an entity its map does not list) has no life: it is alive and its cell is held.
        var stranger = "oid:" + new string('c', 64);
        var far = new CellCoord(npc.X + 1, npc.Y + 1);
        scene.Host.Movers.Restore(stranger, new AreaObjectKey("s", 1, AreaSourceKind.Mobile, 0, 0, 9, "stranger", 1), new(1, 1), far, NeighborDirection.XPlus);
        Assert.IsFalse(scene.Host.MoverDead(stranger));
        Assert.IsFalse(scene.Host.StepClear(AiSchedulerRules.Pc, far), "a mover with no life holds its cell");
    }

    // ARC-WORLD-4594 (perf): a session revision makes the hero's overlay read each mover's death mark again, which builds no combat record; the
    // overlay itself is kept while nobody died. 400 movers and 300 revisions; the time is printed, not asserted.
    [TestMethod]
    public void A_session_revision_with_many_movers_keeps_the_heros_overlay()
    {
        var scene = Scene(RuleMode.Original);
        using var session = scene.Session;
        for (var i = 0; i < 400; i++)
            scene.Host.Movers.Restore("oid:m" + i, new AreaObjectKey("s", 1, AreaSourceKind.Mobile, 0, 0, 100 + i, "m" + i, 1), new(1, 1), new(i % 20, 40 + i / 20), NeighborDirection.XPlus);
        var grid = new AreaGridSession(scene.Steps!, SimulationTime.At(0), StepDuration.Of(1), chart: Chart, start: AreaAiRouteTests.HeroCell);
        var overlay = new AreaPcOverlay(new Live(scene, grid));
        var first = overlay.Pc();
        var clock = Stopwatch.StartNew();
        for (var i = 0; i < 300; i++)
        {
            Assert.AreEqual(GameSessionDisposition.Changed, scene.Session.SetQuestState(scene.Session.Version, 1001 + i, SessionQuestState.Accepted).Disposition);
            Assert.AreSame(first, overlay.Pc(), "kept while nobody died");
        }
        Console.WriteLine($"ARC-WORLD-4594 overlay: 300 revisions x 400 movers in {clock.Elapsed.TotalMilliseconds:F1} ms");
    }
}
