using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-RENDER-5144: how many installed NPCs stand off their tile's centre in their map data (object fields 3 and 4), the NPCs whose first walk drops an offset.</summary>
[TestClass]
public sealed class AreaNpcOffsetCensusRealDataTests
{
    /// <summary>Opt-in (DAT_ROOT = the game folder): every whole map but the main one (it loads by windows); counts only.</summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Installed_npcs_with_a_stored_pixel_offset()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        int maps = 0, npcs = 0, offset = 0, largest = 0;
        var first = new List<string>();
        foreach (var map in WorldCatalog.Open(stack).Maps.Where(m => m.Name != "arcanum1-024-fixed"))
        {
            AreaSnapshot snapshot;
            try { snapshot = InteriorLoads.Load(root, map.Name)!.Snapshot; }
            catch (Exception error) when (error is InvalidOperationException or AreaException) { continue; }
            maps++;
            foreach (var row in snapshot.Objects.Where(row => row.Type == 16))
            {
                npcs++;
                long Number(int slot) => row.EffectiveFields.FirstOrDefault(f => f.Slot == slot && f.Presence == AreaPresence.Value)?.Number ?? 0;
                var (x, y) = (unchecked((int)Number(2)), unchecked((int)Number(3)));
                if (x == 0 && y == 0) continue;
                offset++;
                largest = Math.Max(largest, Math.Max(Math.Abs(x), Math.Abs(y)));
                if (first.Count < 12) first.Add($"{map.Name}:{row.PrototypeNumber}@{row.WorldX},{row.WorldY}=({x},{y})");
            }
        }
        Console.WriteLine($"ARC-RENDER-5144 maps={maps} npcs={npcs} offset={offset} largest={largest}: {string.Join(' ', first)}");
        // First observation 2026-12-23 (installed 1.0.7.4 data): one NPC of the Bates mansion, three of the crematorium and three of the Tarant sewers.
        Assert.AreEqual((80, 2236, 7, 19), (maps, npcs, offset, largest), "the installed data's NPC offsets changed: update ledger section ARC-RENDER-5144");
    }
}
