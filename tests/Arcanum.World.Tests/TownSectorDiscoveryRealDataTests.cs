using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Simulation.Travel;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in census (<c>DAT_ROOT</c> = the installed game folder): which sectors with a town map make an area known to a hero who enters them, on every installed map.</summary>
[TestClass]
public sealed class TownSectorDiscoveryRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Town_sectors_of_the_installed_maps_discover_their_areas()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the installed maps.");
        var loaded = AreaWorldMap.LoadData(Path.Combine(root, "modules", "Arcanum.dat"));
        var data = loaded.Data ?? throw new AssertFailedException(loaded.Detail);
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root, "Arcanum").Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        int[] Found(MapListEntry entry, TravelRuleProfile rules, out int towns)
        {
            var map = catalog.Find(entry.Name)!;
            var sectors = map.SectorFiles.Where(c => catalog.ReadSector(map, c).Sector?.MetadataAndSound is { Count: > 0 } words && words[0] > 0).ToArray();
            towns = sectors.Length;
            return sectors.Select(c => WorldTravelGeometry.AreaInRadius(data.TravelAreas, TownSectorDiscovery.FirstTile(new(c.X, c.Y)), false, rules)).Where(a => a > 0).ToArray();
        }
        var entries = MapList.Read(stack).Entries.Where(e => catalog.Find(e.Name) is not null).ToArray();
        foreach (var rules in TravelRuleProfile.All)
        {
            var start = Found(entries.Single(e => e.Runtime == data.StartRuntime), rules, out var towns);
            Assert.AreEqual((157, 152), (towns, start.Length), rules.Name);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 5, 8, 10, 11, 13, 17, 18, 19, 21, 22, 23, 26, 35, 43, 45, 54 }, start.Distinct().Order().ToArray(), rules.Name);
        }
        // The other maps count their own tiles from their corner, and there lies only the table's unused area 36, at (0, 0): what Original makes known inside and Steamwoven does not.
        var inside = entries.Where(e => e.Runtime != data.StartRuntime).Select(e => Found(e, TravelRuleProfile.Original, out _)).Where(f => f.Length > 0).ToArray();
        Assert.AreEqual(43, inside.Length);
        CollectionAssert.AreEqual(new[] { 36 }, inside.SelectMany(f => f).Distinct().ToArray());
        Assert.AreEqual(default, data.TravelAreas[36].Location);
    }
}
