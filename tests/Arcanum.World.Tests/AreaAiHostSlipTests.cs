using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>An NPC and a companion the AI host walks on ice: the roll at the centre of an icy tile and the fall. Invented map, no original data.</summary>
[TestClass]
public sealed class AreaAiHostSlipTests
{
    private static AreaAiRouteTests.Scene Open(Func<CellCoord, bool> ice, bool companion = false) =>
        AreaAiRouteTests.Open(Clumsy(AreaAiRouteTests.Npc(0, [], 0, (10, 20), (10, 20))), companion: companion, adjust: (_, scene) => scene with { Shared = scene.Shared with { Slippery = ice } });

    // The fixture's NPC has Dexterity 20 (the stat array's second number), with which nobody slips.
    private static Arcanum.Data.Area.AreaObjectRecord Clumsy(Arcanum.Data.Area.AreaObjectRecord npc) => npc with
    {
        EffectiveFields = [.. npc.EffectiveFields.Select(field => field.Slot != 38 ? field : field with { Elements = [.. field.Elements.Select(e => e.Key == 1 ? new Arcanum.Data.Area.AreaSparseElement(1, [8]) : e)] })],
    };

    private static bool Falls(AreaAiRouteTests.Scene scene) => scene.Session.QueryGoals().RunsOf(scene.Npc).Any(run => run.Bottom.Goal == GoalType.KnockDown);

    private static int Dexterity(AreaAiRouteTests.Scene scene)
    {
        var build = scene.Combat!.Build(scene.Session, scene.Npc).Combat!;
        return build.EffectiveStat(Arcanum.Simulation.Character.CharacterStat.Dexterity, scene.Session.QueryLife(build.Target).View!.Record.State);
    }

    // Walks back and forth until the NPC falls.
    private static CellCoord? WalkUntilTheFall(AreaAiRouteTests.Scene scene, int ways)
    {
        for (var way = 0; way < ways; way++)
        {
            var goal = new CellCoord(way % 2 == 0 ? 16 : 10, 20);
            Assert.AreEqual("started", scene.Host.OrderWalk(scene.Npc, goal));
            AreaAiRouteTests.Walk(scene, () => Falls(scene) || scene.Session.QueryGoals().MainRunOf(scene.Npc) is null);
            if (Falls(scene)) return scene.Host.Tile(scene.Npc);
        }
        return null;
    }

    [TestMethod]
    public void An_npc_falls_on_the_icy_tile_and_its_walk_ends_there()
    {
        var scene = Open(cell => cell.X == 13);
        Assert.IsTrue(Dexterity(scene) < 14, "the NPC of the fixture can slip");
        var fell = WalkUntilTheFall(scene, 80);
        Assert.AreEqual(13, fell?.X, "the one icy row of its way");
        Assert.IsTrue(scene.Session.QueryGoals().RunsOf(scene.Npc).All(run => run.Bottom.Goal == GoalType.KnockDown), "the walk's run is over");
        AreaAiRouteTests.Walk(scene, () => !Falls(scene));
        Assert.IsFalse(Falls(scene), "the fall ends");
        Assert.AreEqual(fell, scene.Host.Tile(scene.Npc));
    }

    [TestMethod]
    public void The_number_is_drawn_once_for_each_icy_tile_and_none_elsewhere()
    {
        foreach (var (ice, draws) in new[] { (false, 0L), (true, 1L) })
        {
            var scene = Open(cell => ice && cell.X == 13);
            var before = scene.Session.QueryRandom().Draws;
            Assert.AreEqual("started", scene.Host.OrderWalk(scene.Npc, new(16, 20)));
            AreaAiRouteTests.Walk(scene, () => scene.Host.Tile(scene.Npc) is { X: 15 } || Falls(scene));
            Assert.AreEqual(draws, scene.Session.QueryRandom().Draws - before, $"ice {ice}");
        }
    }

    [TestMethod]
    public void Nobody_who_floats_or_has_the_flag_slips()
    {
        foreach (var (field, bits) in new[] { (SessionObjectFlagField.Spell, 0x2), (SessionObjectFlagField.Spell, 0x4), (SessionObjectFlagField.Critter2, 0x1000) })
        {
            var scene = Open(_ => true);
            scene.Session.AssignObjectFlag(scene.Session.Version, scene.Npc, field, bits);
            var before = scene.Session.QueryRandom().Draws;
            for (var i = 0; i < 40; i++) Assert.IsFalse(scene.Host.SlipsOn(scene.Npc, new(10, 20)), $"{field} {bits:x}");
            Assert.AreEqual(before, scene.Session.QueryRandom().Draws, $"{field} {bits:x}");
        }
    }

    [TestMethod]
    public void A_companion_that_slips_falls()
    {
        var scene = Open(_ => true, companion: true);
        var asked = 0;
        while (asked++ < 200 && !scene.Host.SlipsOn(scene.Npc, new(10, 20))) { }
        Assert.IsTrue(asked < 200 && !Falls(scene), "the caller lets it fall");
        scene.Host.KnockDown(scene.Npc);
        Assert.IsTrue(Falls(scene));
        Assert.IsTrue(scene.Host.Holds(scene.Npc), "the host has it while it falls, so it follows nobody");
    }

    [TestMethod]
    public void The_hosts_walk_does_not_ask_for_a_companion_whose_own_grid_does()
    {
        var scene = Open(_ => true, companion: true);
        var before = scene.Session.QueryRandom().Draws;
        scene.Host.BeginStep(scene.Npc, new(11, 20), false);
        Assert.AreEqual((CellCoord?)new CellCoord(11, 20), scene.Host.Tile(scene.Npc));
        Assert.IsFalse(scene.Host.SlipsOnArrival(scene.Npc));
        Assert.AreEqual(before, scene.Session.QueryRandom().Draws);
    }
}
