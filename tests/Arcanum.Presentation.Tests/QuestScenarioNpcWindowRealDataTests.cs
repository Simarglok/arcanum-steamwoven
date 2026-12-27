using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>): NPCs of two installed places of the main map at the windows on their way (ledger R5777). Ids, cells and counts only.</summary>
[TestClass]
public sealed class QuestScenarioNpcWindowRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    // A place whose windows are empty frames, and a town where a unique body's daily way passes a window that others jump.
    private static readonly Arcanum.Data.Area.AreaSectorCoordinate OpenWindows = new(635, 1202), UniqueWay = new(1096, 1438);

    private static QuestWorld? Open(Arcanum.Data.Area.AreaSectorCoordinate sector, RuleMode rules)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, Map, default, sector: sector);
        world.UseRules(rules);
        world.StartAi();
        world.Frames(20);
        return world;
    }

    // The window steps an NPC can start now, both ways, near the first cell first.
    private static IEnumerable<(CellCoord From, CellCoord To)> Windows(QuestWorld world)
    {
        foreach (var wall in world.Area.Snapshot.Objects.Where(o => o.Type == 0))
        {
            if (wall.EffectiveFields.FirstOrDefault(f => f.Slot == 0)?.Number is not { } art || AreaWallPieces.Kind(AreaWallPieces.Piece((uint)art)) != AreaWallPieceKind.Window || wall.WorldX is not { } x || wall.WorldY is not { } y) continue;
            var near = new CellCoord((int)x, (int)y);
            var far = RoutePlanner.Neighbor(near, (NeighborDirection)AreaWallPieces.Edge((uint)art));
            if (world.Ai.WindowBetween(near, far)) yield return (near, far);
            if (world.Ai.WindowBetween(far, near)) yield return (far, near);
        }
    }

    private static uint Art(AreaAiNpc npc) => (uint)npc.Row.EffectiveFields.First(f => f.Slot == 0).Number!.Value;

    [TestMethod, TestCategory("RealData")]
    public void A_townsman_jumps_an_installed_window_with_its_own_clip()
    {
        using var world = Open(OpenWindows, RuleMode.Original);
        if (world is null) return;
        var host = world.Ai;
        foreach (var npc in host.Scene.Npcs.Where(n => host.JumpsWindows(n.Entity) && host.Tile(n.Entity) is not null).ToArray())
            foreach (var (from, to) in Windows(world).OrderBy(w => AiExecutorRules.Distance(w.From, host.Tile(npc.Entity)!.Value)).Take(4))
            {
                if (host.OrderWalk(npc.Entity, from) is not ("started" or "retargeted")) continue;
                for (var frame = 0; frame < 900 && (host.Tile(npc.Entity) != from || host.RunOf(npc.Entity) is not null); frame++) world.Frames(1);
                if (host.Tile(npc.Entity) != from || host.PlanPath(npc.Entity, new(AiPathKind.ToTile, null, to, 0, false, false))?.Steps is not [var only] || only != to) continue;
                if (host.OrderWalk(npc.Entity, to) is not "started") continue;
                AreaAiMover? jump = null;
                for (var frame = 0; frame < 300 && host.Tile(npc.Entity) != to; frame++) world.Frames(1);
                jump = host.Movers.Of(npc.Entity);
                Console.WriteLine($"npc-window npc={npc.Entity} from={from.X},{from.Y} to={to.X},{to.Y} ms={jump?.StepMs} shift={jump?.ShiftMs}");
                Assert.IsTrue(jump is { Jumping: true }, "the step is the jump");
                Assert.AreEqual((9 * 125, 125), (jump.StepMs, jump.ShiftMs), "the body's own vault: 9 frames of 125 ms, action frame 2");
                Assert.AreEqual((from, to), (jump.CellAt(jump.StepStartMs + 124), jump.CellAt(jump.StepStartMs + 125)));
                return;
            }
        Assert.Fail("no townsman reached a window it jumps");
    }

    [TestMethod, TestCategory("RealData")]
    public void No_unique_body_plans_a_window_and_calm_townsmen_plan_more_of_them_in_Original()
    {
        if (Jumps(RuleMode.Original) is not { } original || Jumps(RuleMode.Steamwoven) is not { } steamwoven) return;
        Assert.IsTrue(original > steamwoven, $"calm ways through a window: Original {original}, Steamwoven {steamwoven}");
    }

    // The calm townsmen's ways through a window under these rules, null without the installed data.
    private static int? Jumps(RuleMode rules)
    {
        using var world = Open(UniqueWay, rules);
        if (world is null) return null;
        var host = world.Ai;
        var windows = Windows(world).ToHashSet();
        Assert.IsTrue(windows.Count > 0);
        int uniques = 0, uniqueWays = 0, jumpers = 0, jumps = 0;
        foreach (var npc in host.Scene.Npcs.Where(n => host.Tile(n.Entity) is not null && !host.RunCompanions.Contains(n.Entity)))
        {
            var jumpsWindows = WindowJumpRules.MayJump(Art(npc));
            Assert.AreEqual(jumpsWindows, host.JumpsWindows(npc.Entity), npc.Entity);
            var at = host.Tile(npc.Entity)!.Value;
            foreach (var (_, to) in windows.Where(w => AiExecutorRules.Distance(at, w.To) <= 12))
            {
                if (host.PlanPath(npc.Entity, new(AiPathKind.ToTile, null, to, 0, false, false)) is not { } path) continue;
                var steps = path.Steps.Insert(0, at);
                var through = Enumerable.Range(1, steps.Length - 1).Any(i => windows.Contains((steps[i - 1], steps[i])));
                if (jumpsWindows) { jumpers++; if (through) jumps++; }
                else { uniques++; if (through) uniqueWays++; }
            }
        }
        Console.WriteLine($"npc-window rules={rules} windows={windows.Count} unique-plans={uniques} through={uniqueWays} jumper-plans={jumpers} through={jumps}");
        Assert.IsTrue(uniques > 0 && jumpers > 0, "both kinds plan here");
        Assert.AreEqual(0, uniqueWays, "a body that jumps none");
        return jumps;
    }
}
