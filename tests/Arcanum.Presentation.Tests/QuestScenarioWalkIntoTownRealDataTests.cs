using Arcanum.Presentation.Scenario;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>, the game folder): a hero nobody told of Shrouded Hills walks over the border of its sector (1409, 1313) and knows the town; so does one loaded inside it.</summary>
[TestClass]
public sealed class QuestScenarioWalkIntoTownRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private const int ShroudedHills = 1;
    private static readonly CellCoord Outside = new(1409 * 64 - 2, 1313 * 64 + 37), Inside = new(1409 * 64 + 2, 1313 * 64 + 37);

    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : "";

    [TestMethod, TestCategory("RealData")]
    public void A_hero_who_walks_into_the_town_knows_it()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, Outside);
        world.StartAi(); world.Frames(3);
        Assert.AreEqual(Outside, world.HeroCell);
        Assert.AreEqual(0, world.Session.QueryKnownAreas().Count, "outside of the town map's sectors");
        Assert.IsTrue(world.WalkTo(Inside), $"the hero walked in, stands on {world.HeroCell}");
        CollectionAssert.AreEqual(new[] { ShroudedHills }, world.Session.QueryKnownAreas().ToArray());
        Assert.AreEqual(0, world.Session.QueryLastDiscoveredArea());
    }

    [TestMethod, TestCategory("RealData")]
    public void A_hero_loaded_inside_the_town_knows_it()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var saves = Directory.CreateTempSubdirectory("arc-world-6991-").FullName;
        try
        {
            var world = QuestWorld.Open(root, Map, Inside);
            var saved = world.QuickSave(saves); // before the first frame: the save does not know the town, as one of an older build
            Assert.AreEqual(0, world.Session.QueryKnownAreas().Count);
            var loaded = world.LoadInto(Map, Inside, saved);
            Assert.AreEqual(0, loaded.Session.QueryKnownAreas().Count);
            loaded.Frames(1);
            CollectionAssert.AreEqual(new[] { ShroudedHills }, loaded.Session.QueryKnownAreas().ToArray());
        }
        finally { try { Directory.Delete(saves, true); } catch (IOException) { } }
    }
}
