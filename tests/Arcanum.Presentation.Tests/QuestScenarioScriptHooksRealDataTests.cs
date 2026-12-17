using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4751 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S4): the quest kit's AI scene runs the script hooks of ARC-DEV-4746 as the viewer does. A spell that clears a lock of a portal or container
/// near a guard of the town calls the guard witnesses (<see cref="AreaGuardWitnesses"/>); a witness that sees the hero runs its catching-thief script (point 11) through the scene's hook.
/// </summary>
[TestClass]
public sealed class QuestScenarioScriptHooksRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void A_guard_witness_of_a_lock_spell_runs_its_catching_thief_script_through_the_kits_scene()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: new AreaSectorCoordinate(1409, 1314));
        world.StartAi();
        var guards = world.Area.Snapshot.Objects.Where(o => o.Type == 16 && o.WorldX is not null
            && world.Use.Slot(new(world.MapNumber, AreaUseScriptHost.EntityId(o)), AreaUseScriptHost.CatchingThiefPoint) is { Script: > 0 }).ToArray();
        Assert.IsTrue(guards.Length > 0, "the town sector has an NPC with a catching-thief script");
        var objects = world.Area.Snapshot.Objects.Where(o => o.Type is 1 or 3 && o.WorldX is not null).ToArray();

        foreach (var guard in guards)
        {
            var at = new CellCoord(checked((int)guard.WorldX!.Value), checked((int)guard.WorldY!.Value));
            foreach (var target in objects.Where(o => Math.Max(Math.Abs(o.WorldX!.Value - at.X), Math.Abs(o.WorldY!.Value - at.Y)) <= 8).Take(12))
            {
                foreach (var start in new CellCoord[] { new(at.X + 2, at.Y), new(at.X - 2, at.Y), new(at.X, at.Y + 2), new(at.X, at.Y - 2) })
                {
                    if (!world.Chart.Contains(world.Chart.ToChart(new(start.X, start.Y))) || !world.Actions.Place(start)) continue;
                    world.Frames(1);
                    AreaGuardWitnesses.LockSpell(world.Ai, AreaUseScriptHost.EntityId(target), target, AiSchedulerRules.Pc);
                    if (world.HookTraces.Any(line => line.StartsWith("ARC-AI-2084 guard catching-thief witness=", StringComparison.Ordinal))) return;
                }
            }
        }
        Assert.Fail($"no guard witness ran its catching-thief script ({guards.Length} guards)");
    }
}
