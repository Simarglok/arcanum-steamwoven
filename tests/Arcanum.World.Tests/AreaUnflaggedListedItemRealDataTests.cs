using Arcanum.Data.Inventory;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-DATA-4019 opt-in (DAT_ROOT): the window of tile (62208, 65661) of arcanum1-024-fixed holds an armour (prototype 6052) that an NPC (prototype 17230) lists,
// whose parent names that NPC and whose object flags (0x4) lack OF_INVENTORY. The original's map load never tests the flag (exe 0x40F4E0), so the view builds.
[TestClass]
public sealed class AreaUnflaggedListedItemRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void The_installed_window_with_an_unflagged_listed_armour_builds_its_inventory_view()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area",
            "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
            "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "arcanum1-024-fixed", "--area-map-sector", $"{62208L >> 6},{65661L >> 6}"]), default);
        var build = AreaInventoryMap.Build(result.Area!.Snapshot, result.AreaStepSnapshot!);
        Assert.AreEqual(AreaInventoryMapStatus.Ready, build.Status, build.Detail);
        var read = AreaInventoryReader.Read(result.Area.Snapshot);
        Assert.IsTrue(read.Inventory!.UnflaggedListed.Contains(588));
        Assert.IsTrue(read.Inventory.Items.Any(i => i.SourceIndex == 588 && i.Prototype == 6052));
    }
}
