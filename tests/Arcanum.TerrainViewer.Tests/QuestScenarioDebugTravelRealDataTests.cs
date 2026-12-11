using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Travel;
using Arcanum.TerrainViewer.Core.Scenario;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-DEV-4448 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S2e): the game-state half of the windowed smoke stage <c>debug-travel</c> (ARC-DEV-050, ARC-WORLD-120 D1), headless over the kit's world.
/// A save is made on the start map; the world map's Teleport (<see cref="AreaWorldMap.Teleport"/>, the model the viewer's panel drives) on the farthest placed area loads the start map around it with the session carried:
/// the hero stands within 64 tiles of the area, no area was discovered and no game hour passed; the earlier save lies beyond the window the teleport opened and its load moves the window back around the saved cell with
/// the actor there. What stays in the windowed stub: the panel's area list and Teleport button, its closing and the load's hand-off, the debug mark of a save's location and the Ctrl+Shift+F10 diagnostic toggle.
/// </summary>
[TestClass]
public sealed class QuestScenarioDebugTravelRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly Arcanum.Simulation.Movement.CellCoord CrashSite = new(92958, 82592);

    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : "";

    [TestMethod, TestCategory("RealData")]
    public void Teleport_to_the_farthest_area_lands_there_without_discovery_or_time_and_the_far_save_moves_the_window_back()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var saves = Directory.CreateTempSubdirectory("arc-world-120-").FullName;
        try
        {
            var world = QuestWorld.Open(root, Map, CrashSite);
            var session = world.Session;
            var data = world.WorldData;
            Assert.AreEqual(data.StartRuntime, world.MapNumber, "the stage's map is the start map");
            var savedCell = world.HeroCell;
            var saved = world.QuickSave(saves);
            var known = session.QueryKnownAreas().Count; var wasKnown = false;
            var map = world.OpenWorldMap();
            Assert.IsTrue(map.OnStartMap, "the view knows the start map");
            // The farthest placed area from the actor's sector.
            var here = WorldTravelGeometry.Location(map.Position, data.Width);
            var target = Enumerable.Range(1, data.TravelAreas.Count - 1).Where(a => data.TravelAreas[a].Location != default)
                .OrderBy(a => WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here)).Last();
            wasKnown = session.IsAreaKnown(target);
            var before = session.QueryClockSnapshot().GameTimestampMs;
            Assert.AreEqual(AreaWorldMapRefusal.None, map.Teleport(target, out var landing), "Teleport on the area");
            Assert.AreEqual(data.TravelAreas[target].Location, landing, "the landing is the area's location");
            world.CloseWorldMap();

            // The start map loads around the landing (no arrival tile: the load stands the hero on the walkable tile nearest the sector's middle), the session carried.
            var moved = world.MoveWindowToSector(Map, new AreaSectorCoordinate(landing.X >> 6, landing.Y >> 6));
            moved.Frames(40);
            Assert.AreSame(session, moved.Session, "the start map loaded with the session carried");
            var actor = session.QueryActor();
            Assert.AreEqual(data.StartRuntime, actor.Map.RuntimeMap, $"on the start map (map {actor.Map.RuntimeMap})");
            var off = Math.Max(Math.Abs(actor.Cell.X - landing.X), Math.Abs(actor.Cell.Y - landing.Y));
            Assert.IsTrue(off <= 64, $"the actor stands {off} tiles from area {target}");
            Assert.IsTrue(session.QueryKnownAreas().Count == known && session.IsAreaKnown(target) == wasKnown, "the teleport discovered nothing");
            var gained = session.QueryClockSnapshot().GameTimestampMs - before;
            Assert.IsTrue(gained < WorldJourney.MsPerSector, $"no travel time ({gained} game ms)");

            // ARC-WORLD-120 (D1): the save made on this map before the teleport lies beyond the shown window; its load opens the window around the saved cell with the loaded session and the actor on that cell.
            var window = moved.Area.Snapshot.Sectors.Where(s => s.Scope == AreaScope.Core && s.Present).Select(s => s.Coordinate).ToArray();
            Assert.IsFalse(AreaQuickSave.InShownSectors(window, savedCell), $"the saved cell {savedCell} lies beyond the window the teleport opened");
            var loaded = moved.LoadInto(Map, savedCell, saved);
            Assert.AreNotSame(session, loaded.Session, "the load published a new session");
            Assert.AreEqual(data.StartRuntime, loaded.MapNumber, "the far save's map is the start map");
            Assert.AreEqual(savedCell, loaded.HeroCell, "the actor stands on the saved cell");
            var around = loaded.Area.Snapshot.Sectors.Where(s => s.Scope == AreaScope.Core && s.Present).Select(s => s.Coordinate).ToArray();
            Assert.IsTrue(AreaQuickSave.InShownSectors(around, savedCell), "the window opened around the saved cell");
            Assert.IsTrue((around.Min(c => c.X) + around.Max(c => c.X)) / 2 == savedCell.X >> 6 && (around.Min(c => c.Y) + around.Max(c => c.Y)) / 2 == savedCell.Y >> 6, "the window is centred on the sector of the saved cell");
            Assert.AreEqual(savedCell, new Arcanum.Simulation.Movement.CellCoord(checked((int)loaded.Session.QueryActor().Cell.X), checked((int)loaded.Session.QueryActor().Cell.Y)), "the loaded session has the actor there");
        }
        finally { try { Directory.Delete(saves, true); } catch (IOException) { } }
    }
}
