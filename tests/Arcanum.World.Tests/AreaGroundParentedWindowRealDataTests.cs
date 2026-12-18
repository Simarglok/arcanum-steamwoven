using Arcanum.Data.Content;
using Arcanum.Data.Inventory;
using Arcanum.Data.Maps;
using Arcanum.Session;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-DATA-3761 opt-in (DAT_ROOT): every main-map window that holds mobile objects builds its inventory view (before: 31 refused GroundItemParented).
[TestClass]
public sealed class AreaGroundParentedWindowRealDataTests
{
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Every_main_map_window_with_mobile_objects_builds_its_inventory_view()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in window scan; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var map = catalog.Maps.Single(m => m.Name == "arcanum1-024-fixed");
        var sectors = catalog.ReadMobiles(map).Objects.Where(o => o.Location is not null).Select(o => WorldSectorCoordinate.Containing(o.Location!.Value)).Distinct().OrderBy(s => s.X).ThenBy(s => s.Y).ToArray();
        var refused = new List<string>(); var ready = 0; var parented = 0;
        foreach (var s in sectors)
        {
            var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area",
                "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
                "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", map.Name, "--area-map-sector", $"{s.X},{s.Y}"]), default);
            if (result.Area is null) { refused.Add($"{s.X},{s.Y} no area"); continue; }
            var read = AreaInventoryReader.Read(result.Area.Snapshot);
            if (read.Inventory is null) { refused.Add($"{s.X},{s.Y} {read.Failure} at {read.SourceIndex}"); continue; }
            ready++; parented += read.Inventory.GroundParented.Count;
        }
        Console.WriteLine($"SCAN3761 sectors={sectors.Length} ready={ready} refused={refused.Count} groundParented={parented}");
        foreach (var r in refused.Take(20)) Console.WriteLine("SCAN3761 refused " + r);
        Assert.AreEqual(0, refused.Count, string.Join("; ", refused.Take(5)));
    }
}
