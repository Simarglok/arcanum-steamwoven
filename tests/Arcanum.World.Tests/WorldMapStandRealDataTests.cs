using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Simulation.Travel;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in census (<c>DAT_ROOT</c> = the installed game folder): where the world map shows the party on each installed map (ledger WM7).</summary>
[TestClass]
public sealed class WorldMapStandRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_map_but_the_start_map_and_seven_belongs_to_a_placed_area()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the installed map list.");
        var loaded = AreaWorldMap.LoadData(Path.Combine(root, "modules", "Arcanum.dat"));
        var data = loaded.Data ?? throw new AssertFailedException(loaded.Detail);
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root, "Arcanum").Plan!).Stack!;
        var hero = new TravelLocation(64, 64);
        var refused = new List<int>();
        var entries = MapList.Read(stack).Entries;
        foreach (var entry in entries)
        {
            var stand = WorldMapStand.At(data, entry.Runtime, hero, false, TravelRuleProfile.Steamwoven);
            var original = WorldMapStand.At(data, entry.Runtime, hero, false, TravelRuleProfile.Original);
            Assert.IsNotNull(original, $"map {entry.Runtime}: the original opens on every installed map");
            if (stand is null) { refused.Add(entry.Runtime); Assert.AreEqual(new WorldMapPixel(2000, 180), WorldMapStand.PartyPixel(original.Value.Location, data.Width)); continue; }
            Assert.AreEqual(original, stand);
            Assert.AreEqual(entry.Runtime == data.StartRuntime, stand.Value.Walkable);
            Assert.IsTrue(stand.Value.Location is { X: > 0, Y: > 0 } at && at.X < data.Width * 64 && at.Y < data.Width * 64, $"map {entry.Runtime}: {stand.Value.Location}");
        }
        // The Void's four maps, the shop map of the character editor and two test maps have area 0.
        CollectionAssert.AreEqual(new[] { 8, 14, 22, 26, 72, 73, 75 }, refused);
        Assert.AreEqual(81, entries.Count);
        // The maps none of whose sectors has a town map (there W shows this map and never the town map): the Pit, the shop map, the trials of Tulla and Fal'kin's Maze.
        var catalog = WorldCatalog.Open(stack);
        var townless = entries.Where(e => catalog.Find(e.Name) is { } map && !map.SectorFiles.Any(c => catalog.ReadSector(map, c).Sector?.MetadataAndSound is { Count: > 0 } words && words[0] != 0));
        CollectionAssert.AreEqual(new[] { 11, 14 }.Concat(Enumerable.Range(43, 16)).Append(70).ToArray(), townless.Select(e => e.Runtime).ToArray());
    }
}
