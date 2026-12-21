using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-AI-1351 (TS9, C10, WS14): the step apart (0x4364D0) after the leaderless routine's two walk steps answered 0.</summary>
[TestClass]
public sealed class AreaAiStepApartCallersTests
{
    [TestMethod]
    public void The_routine_of_a_leaderless_npc_with_no_route_asks_the_step_apart_and_leaves_the_heros_tile()
    {
        // No waypoints and the NPC at its standpoint (not a wanderer): both steps answer 0. The hero stands on the NPC's tile and stays (a PC first); the NPC is asked to step away.
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (AreaAiRouteTests.NpcCell.X, AreaAiRouteTests.NpcCell.Y), (AreaAiRouteTests.NpcCell.X, AreaAiRouteTests.NpcCell.Y)), hero: () => AreaAiRouteTests.NpcCell);
        Assert.IsNull(scene.Host.RunOf(scene.Npc));

        scene.Host.RunRoutine(scene.Npc);

        var run = scene.Host.RunOf(scene.Npc);
        Assert.AreEqual(GoalType.PleaseMove, run?.Bottom.Goal, scene.Host.TraceOf(scene.Npc)?.Route);
        Assert.AreEqual(AiSchedulerRules.Pc, run!.Bottom.Target);
    }

    [TestMethod]
    public void The_same_routine_with_the_hero_elsewhere_asks_nobody()
    {
        var scene = AreaAiRouteTests.Open(AreaAiRouteTests.Npc(0, [], 0, (AreaAiRouteTests.NpcCell.X, AreaAiRouteTests.NpcCell.Y), (AreaAiRouteTests.NpcCell.X, AreaAiRouteTests.NpcCell.Y)));
        scene.Host.RunRoutine(scene.Npc);
        Assert.AreNotEqual(GoalType.PleaseMove, scene.Host.RunOf(scene.Npc)?.Bottom.Goal);
    }
}
