using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in ARC-DEV-5579 check (<c>DAT_ROOT</c>, the game folder): on the area of the NPC throw scenario the kit's kept body lookup gives each NPC the visual a scan of the area gives.</summary>
[TestClass]
public sealed class QuestScenarioBodyVisualRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Every_NPC_of_the_town_sector_has_the_body_visual_a_scan_of_the_area_finds()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: QuestScenarioNpcThrowRealDataTests.Town);
        int found = 0, without = 0;
        foreach (var holder in world.Map.Seed.Holders.Where(h => h.Kind == SessionHolderKind.Npc))
        {
            if (!world.Map.TryGetRow(holder.Entity, out var row)) continue;
            var command = world.Area.Plan.Commands.FirstOrDefault(c => c.Identity == row.Key && c.Visual.Layer == AreaLayerKind.Body);
            var scanned = command is null ? null : world.Area.Snapshot.Visuals.FirstOrDefault(v => v.Key == command.Visual);
            Assert.AreSame(scanned, world.BodyVisualOf(holder.Entity), holder.Entity);
            if (scanned is null) without++; else found++;
        }
        Assert.IsTrue(found > 0, $"NPCs with a body: {found}, without one: {without}");
        Console.WriteLine($"body-visuals found={found} without={without}");
    }
}
