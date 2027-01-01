using System.Text;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World.Tests;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-048 world-map journey over an invented 40 × 40 start map (no original data): waypoints by pixel and area,
/// the route, the steps with game time and discovery in the session, the landing, a refused route and the picture.</summary>
[TestClass]
public sealed class AreaWorldMapTests
{
    private const long Width = 40;

    // Grass everywhere; a water wall at sector x = 20 for y 0..30, so the far side is reached only around its end.
    private static AreaWorldMapData Data()
    {
        var types = TerrainTypeTable.Create(MesFile.Parse(Encoding.ASCII.GetBytes("{0}{grass}\n{1}{water /b}")).File!, _ => true).Table!;
        var words = new ushort[Width * Width];
        for (var y = 0; y <= 30; y++) words[20 + y * Width] = 1 << 11 | 1 << 6;
        var grid = new WorldTerrainGrid(new(1.2f, false, Width, Width, 0), words);
        var map = new WorldMap("start", new(0, 0, Width * 64, Width * 64), grid.Header, null, null, [], [], [], null, []);
        var sectors = new WorldTravelSectors(map, grid, types);
        // Area 1 near (10, 10); area 2 at (30, 35), past the wall's end.
        var areas = WorldAreaTable.Create(["0, 0, 0, 0 /Unknown/none", $"{10 * 64 + 32}, {10 * 64 + 32}, 0, 0 /West/w", $"{30 * 64 + 32}, {35 * 64 + 32}, 0, 0 /East/e"]);
        var size = (int)(Width / AreaWorldMap.PictureScale);
        return new("start", 1, areas, sectors, Width, size, AreaWorldMap.Draw(Width, size, grid, types, sectors));
    }

    private static TravelLocation Sector(long x, long y) => WorldTravelGeometry.Centre(new(x, y));

    [TestMethod]
    public void A_journey_takes_the_hours_discovers_the_area_and_lands_on_it()
    {
        using var session = ConversationSessionFixture.Create();
        var data = Data();
        var map = new AreaWorldMap(data, session, Sector(5, 10));
        Assert.AreEqual(AreaWorldMapRefusal.NoWaypoints, map.Start());
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(1));
        Assert.AreEqual((5, 5L), map.Estimate());
        Assert.AreEqual(6, map.RoutePixels().Count); // the position, four sector centres and the area
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
        Assert.AreEqual(AreaWorldMapRefusal.Travelling, map.AddArea(2));
        long advanced = 0; var discovered = new List<int>();
        void Step() { var step = map.Step(ms => advanced += ms); if (step.Discovered > 0) discovered.Add(step.Discovered); }
        // Mid-journey the route drawn starts where the journey stands: after two steps, two centres and the area remain.
        Step(); Step();
        var ahead = map.RoutePixels();
        Assert.AreEqual(map.Position, ahead[0]);
        CollectionAssert.AreEqual(new[] { 8L, 9L, 10L }, ahead.Skip(1).Take(3).Select(p => WorldTravelGeometry.Sector(WorldTravelGeometry.Location(p, Width)).X).ToArray());
        Assert.AreEqual(4, ahead.Count);
        while (map.Travelling) Step();
        Assert.AreEqual(5 * WorldJourney.MsPerSector, advanced);
        Assert.AreEqual(5, map.Steps);
        CollectionAssert.AreEqual(new[] { 1 }, discovered);
        Assert.IsTrue(session.IsAreaKnown(1));
        // The record does not keep the area the step found (ledger WT3).
        Assert.AreEqual(0, session.QueryLastDiscoveredArea());
        Assert.AreEqual(data.TravelAreas[1].Location, map.Landing);
        Assert.AreEqual(WorldTravelGeometry.Pixel(data.TravelAreas[1].Location, Width), map.Position);
    }

    [TestMethod]
    public void The_mark_of_the_area_told_of_last_outlives_a_journey_through_a_known_area_and_a_save()
    {
        using var session = ConversationSessionFixture.Create();
        session.DiscoverArea(session.Version, 1); session.DiscoverArea(session.Version, 2);
        var map = Journey(session, Sector(5, 10), 1);
        while (map.Travelling)
        {
            Assert.AreEqual(0, map.Step(_ => { }).Discovered);
            Assert.AreEqual(2, session.QueryLastDiscoveredArea(), $"step {map.Steps} is in the radius of area 1, which was known");
        }
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        Assert.AreEqual(2, loaded.QueryLastDiscoveredArea());
    }

    [TestMethod]
    public void The_mark_of_the_area_told_of_last_goes_when_a_journey_comes_to_it()
    {
        using var session = ConversationSessionFixture.Create();
        session.DiscoverArea(session.Version, 2);
        var map = Journey(session, Sector(22, 35), 2); // eight sectors: the radius of five begins at the fourth step
        for (var step = 1; step <= 3; step++) { map.Step(_ => { }); Assert.AreEqual(2, session.QueryLastDiscoveredArea(), $"step {step}"); }
        Assert.AreEqual(0, map.Step(_ => { }).Discovered, "known since the talk");
        Assert.AreEqual(0, session.QueryLastDiscoveredArea());
    }

    [TestMethod]
    public void An_area_a_journey_finds_takes_the_mark_of_the_one_told_of_last()
    {
        // 0x4CAFD0 overwrites the record with the area found, and the discovery then clears it.
        using var session = ConversationSessionFixture.Create();
        session.DiscoverArea(session.Version, 2);
        var map = Journey(session, Sector(2, 10), 1);
        for (var step = 1; step <= 3; step++) { Assert.AreEqual(0, map.Step(_ => { }).Discovered); Assert.AreEqual(2, session.QueryLastDiscoveredArea(), $"step {step}"); }
        Assert.AreEqual(1, map.Step(_ => { }).Discovered);
        Assert.AreEqual(0, session.QueryLastDiscoveredArea());
    }

    private static AreaWorldMap Journey(GameSessionOwner session, TravelLocation from, int area)
    {
        var map = new AreaWorldMap(Data(), session, from);
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(area));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
        return map;
    }

    [TestMethod]
    public void A_debug_teleport_names_any_located_area_and_changes_nothing_in_the_session()
    {
        // ARC-DEV-050: an unknown area across the wall (no route there) is still a teleport target; area 0's slot has no location.
        using var session = ConversationSessionFixture.Create();
        var data = Data();
        var map = new AreaWorldMap(data, session, Sector(5, 10));
        var known = session.QueryKnownAreas().Count; var revision = session.Version.Revision;
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Teleport(2, out var landing));
        Assert.AreEqual(data.TravelAreas[2].Location, landing);
        Assert.AreEqual((known, revision, false), (session.QueryKnownAreas().Count, session.Version.Revision, session.IsAreaKnown(2)), "no discovery, no session write");
        Assert.Throws<ArgumentOutOfRangeException>(() => map.Teleport(0, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => map.Teleport(3, out _));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(1));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
        Assert.AreEqual(AreaWorldMapRefusal.Travelling, map.Teleport(2, out _), "not during a journey");

        var unplaced = new AreaWorldMapData("start", 1, WorldAreaTable.Create(["0, 0, 0, 0 /Unknown/none", "0, 0, 0, 0 /Nowhere/n"]), data.Sectors, Width, data.PictureSize, data.Picture);
        Assert.AreEqual(AreaWorldMapRefusal.NoLocation, new AreaWorldMap(unplaced, session, Sector(5, 10)).Teleport(1, out _));
    }

    [TestMethod]
    public void A_view_without_a_position_only_teleports()
    {
        // ARC-DEV-050: debug mode opens the view on a map without an area without a position: no waypoint, no journey, teleport only.
        using var session = ConversationSessionFixture.Create();
        var map = new AreaWorldMap(Data(), session, null);
        Assert.IsFalse(map.Walkable);
        Assert.AreEqual(AreaWorldMapRefusal.NotWalkable, map.AddArea(1));
        Assert.AreEqual(AreaWorldMapRefusal.NotWalkable, map.AddWaypoint(AreaWorldMap.PixelOf(1, 1)));
        Assert.AreEqual(AreaWorldMapRefusal.NotWalkable, map.Start());
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Teleport(1, out _));
        Assert.IsTrue(new AreaWorldMap(Data(), session, Sector(5, 10)).Walkable);
    }

    [TestMethod]
    public void Off_the_start_map_the_party_stands_at_the_map_s_area_and_nothing_but_looking_is_possible()
    {
        using var session = ConversationSessionFixture.Create();
        var data = DataWithMaps(new() { [1] = 0, [7] = 2 });
        var hero = new TravelLocation(5, 9);
        var stand = WorldMapStand.At(data, 7, hero, townSector: false, TravelRuleProfile.Steamwoven);
        Assert.AreEqual(new WorldMapStand(data.TravelAreas[2].Location, false), stand);
        Assert.AreEqual(stand, WorldMapStand.At(data, 7, hero, townSector: true, TravelRuleProfile.Original));
        var map = new AreaWorldMap(data, session, stand!.Value.Location, stand.Value.Walkable);
        Assert.AreEqual((true, false, WorldTravelGeometry.Pixel(data.TravelAreas[2].Location, Width)), (map.HasPosition, map.Walkable, map.Position));
        Assert.AreEqual(AreaWorldMapRefusal.NotWalkable, map.AddArea(1));
        Assert.AreEqual(AreaWorldMapRefusal.NotWalkable, map.AddWaypoint(AreaWorldMap.PixelOf(1, 1)));
        Assert.AreEqual((AreaWorldMapRefusal.NotWalkable, 0, false), (map.Start(), map.Waypoints.Count, map.Travelling));
        // The start map: the hero's own place, walkable outside a town map's sector.
        Assert.AreEqual(new WorldMapStand(hero, true), WorldMapStand.At(data, 1, hero, townSector: false, TravelRuleProfile.Steamwoven));
        Assert.AreEqual(new WorldMapStand(hero, false), WorldMapStand.At(data, 1, hero, townSector: true, TravelRuleProfile.Steamwoven));
    }

    [TestMethod]
    public void A_map_without_an_area_has_no_stand_and_only_Original_opens_one_of_area_0_at_the_east_edge()
    {
        using var session = ConversationSessionFixture.Create();
        var data = DataWithMaps(new() { [1] = 0, [7] = 0, [8] = -1 });
        foreach (var rules in TravelRuleProfile.All)
        {
            Assert.IsNull(WorldMapStand.At(data, 9, default, false, rules), "no row in the map list");
            Assert.IsNull(WorldMapStand.At(data, 8, default, false, rules), "area -1");
        }
        Assert.IsNull(WorldMapStand.At(data, 7, default, false, TravelRuleProfile.Steamwoven));
        var edge = WorldMapStand.At(data, 7, default, false, TravelRuleProfile.Original);
        Assert.AreEqual(new WorldMapStand(new(0, 0), false), edge);
        // The empty location is the picture's last column, and its row 0 counts as 180.
        Assert.AreEqual(new WorldMapPixel(Width, 180), new AreaWorldMap(data, session, edge!.Value.Location, false).Position);
        Assert.AreEqual(new WorldMapPixel(200, 180), WorldMapStand.PartyPixel(new(Width * 64, 0), Width));
        Assert.AreEqual(new WorldMapPixel(200, 3), WorldMapStand.PartyPixel(new(0, 3 * 64), 100_000));
    }

    private static AreaWorldMapData DataWithMaps(Dictionary<int, int> mapAreas)
    {
        var data = Data();
        return new("start", 1, data.Areas, data.Sectors, Width, data.PictureSize, data.Picture, mapAreas: mapAreas);
    }

    [TestMethod]
    public void The_debug_flag_is_taken_from_the_arguments_and_marks_save_locations()
    {
        var args = new List<string> { "--native-smoke", ViewerDebugMode.Flag, "--mode", "crash-site-area", ViewerDebugMode.Flag };
        Assert.IsTrue(ViewerDebugMode.Take(args));
        CollectionAssert.AreEqual(new[] { "--native-smoke", "--mode", "crash-site-area" }, args);
        Assert.IsFalse(ViewerDebugMode.Take(args));
        var none = new List<string>();
        Assert.IsFalse(ViewerDebugMode.Take(none));
        Assert.AreEqual("[DEBUG] Arcanum1-024-fixed", ViewerDebugMode.MarkLocation("Arcanum1-024-fixed", true));
        Assert.AreEqual("[DEBUG] Arcanum1-024-fixed", ViewerDebugMode.MarkLocation("[DEBUG] Arcanum1-024-fixed", true), "marked once");
        Assert.AreEqual("Arcanum1-024-fixed", ViewerDebugMode.MarkLocation("Arcanum1-024-fixed", false));
    }

    [TestMethod]
    public void A_route_through_the_wall_is_refused_and_one_around_it_plans()
    {
        using var session = ConversationSessionFixture.Create();
        var map = new AreaWorldMap(Data(), session, Sector(10, 10));
        // Straight east the wall is 31 sectors long: no detour of under 8 sectors joins it (message 601).
        Assert.AreEqual(AreaWorldMapRefusal.NoRoute, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(30, 10), Width)));
        Assert.AreEqual(0, map.Waypoints.Count);
        // Down the west side, then around the wall's end.
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(18, 34), Width)));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(2));
        Assert.AreEqual(2, map.Waypoints.Count);
        var data = Data();
        Assert.IsTrue(map.RoutePixels().All(p => data.Passes(WorldTravelGeometry.Sector(WorldTravelGeometry.Location(p, Width)))));
        Assert.AreEqual(AreaWorldMapRefusal.OffMap, map.AddWaypoint(new(0, 5)));
        Assert.IsTrue(map.Clear());
        Assert.AreEqual(0, map.Waypoints.Count);
    }

    [TestMethod]
    public void A_sector_a_script_blocked_is_left_out_of_the_route_and_a_blocked_destination_is_refused()
    {
        // ARC-SCRIPT-1164 (WO5): the start map's blocked-sector list in the session (script action 106) is the route's own rule beside the terrain's.
        using var session = ConversationSessionFixture.Create();
        var data = Data();
        var open = new AreaWorldMap(data, session, Sector(5, 10));
        Assert.AreEqual(AreaWorldMapRefusal.None, open.AddArea(1));
        Assert.IsTrue(open.RoutePixels().Any(p => WorldTravelGeometry.Sector(WorldTravelGeometry.Location(p, Width)).X == 7), "the straight route crosses sector 7");
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetSectorBlocked(session.Version, new(1), 7, 10, true).Disposition);
        var around = new AreaWorldMap(data, session, Sector(5, 10));
        Assert.IsTrue(around.Passes(new(6, 10)) && !around.Passes(new(7, 10)));
        Assert.AreEqual(AreaWorldMapRefusal.None, around.AddArea(1), "the detour is found");
        Assert.IsFalse(around.RoutePixels().Any(p => WorldTravelGeometry.Sector(WorldTravelGeometry.Location(p, Width)) is { X: 7, Y: 10 }), "no step enters the blocked sector");
        // A blocked destination refuses the route (the original's detour never ends on it).
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetSectorBlocked(session.Version, new(1), 10, 10, true).Disposition);
        Assert.AreEqual(AreaWorldMapRefusal.NoRoute, new AreaWorldMap(data, session, Sector(5, 10)).AddArea(1));
        // Another map's list is not this map's.
        using var other = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, other.SetSectorBlocked(other.Version, new(2), 7, 10, true).Disposition);
        Assert.IsTrue(new AreaWorldMap(data, other, Sector(5, 10)).Passes(new(7, 10)));
    }

    [TestMethod]
    public void A_cancel_stops_where_the_journey_stands_and_the_picture_marks_blocked_sectors()
    {
        using var session = ConversationSessionFixture.Create();
        var data = Data();
        var map = new AreaWorldMap(data, session, Sector(5, 30));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(15, 30), Width)));
        map.Start(); map.Step(_ => { }); map.Step(_ => { });
        var landing = map.Cancel();
        Assert.IsFalse(map.Travelling);
        Assert.AreEqual(Sector(7, 30), landing);
        // Picture pixel (x, y) shows map pixel (4x + 2, 4y + 2), that is sector (W − px, py): (4, 2) is sector (22, 10), grass.
        Assert.AreEqual(data.PictureSize * data.PictureSize * 4, data.Picture.Length);
        Assert.AreEqual(new WorldMapPixel(18, 10), AreaWorldMap.PixelOf(4, 2));
        var at = (2 * data.PictureSize + 4) * 4;
        CollectionAssert.AreEqual(new byte[] { 110, 150, 80, 255 }, data.Picture[at..(at + 4)]);
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void The_travel_button_stops_a_journey_in_both_modes_and_the_view_buttons_under_original_only(RuleMode mode)
    {
        using var session = ConversationSessionFixture.Create();
        session.SelectRules(mode);
        foreach (var travelButton in new[] { true, false })
        {
            TravelLocation? Press(AreaWorldMap on) => travelButton ? on.StopByTravelButton() : on.StopByViewButton();
            AreaWorldMap Journey()
            {
                var map = new AreaWorldMap(Data(), session, Sector(5, 30));
                Assert.IsNull(Press(map), "no point, no journey");
                Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(15, 30), Width)));
                Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(15, 25), Width)));
                Assert.IsNull(Press(map), "a planned journey does not run yet");
                Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
                map.Step(_ => { }); map.Step(_ => { });
                return map;
            }
            var (map, cancelled) = (Journey(), Journey());
            var landing = Press(map);
            if (!travelButton && mode == RuleMode.Steamwoven)
            {
                Assert.IsNull(landing);
                Assert.IsTrue(map.Travelling, "the journey goes on");
                continue;
            }
            Assert.AreEqual(cancelled.Cancel(), landing, "the landing of a cancel");
            Assert.AreEqual(Sector(7, 30), landing);
            Assert.IsFalse(map.Travelling);
            Assert.AreEqual(landing, map.Landing);
            Assert.AreEqual(2, map.Waypoints.Count, "the points ahead stay");
            Assert.IsNull(Press(map), "a second press stops nothing");
        }
    }

    private sealed class NoEvents : ISessionEventWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    [TestMethod]
    public void A_journey_runs_as_real_time_events_of_the_frame_step_behind_the_pause_with_a_jump_per_step()
    {
        // MIG12 S8 (ARC-DEV-127): the travel step is the session's real-time event (50 ms after the start, then 62 ms after each step, TL28), run by the
        // frame step through the viewer's host; the open map holds the Menu pause and the steps still fall due, only their jumps move game time.
        using var session = ConversationSessionFixture.Create();
        var data = Data();
        var map = new AreaWorldMap(data, session, Sector(5, 10));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(1));
        var realAt = new List<long>(); var jumps = new List<long>(); var turnBased = 0;
        var host = new AreaRealStepHost(() =>
        {
            realAt.Add(session.QueryFrameClocks().RealMs);
            map.Step(ms => { jumps.Add(ms); Assert.AreEqual(ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, ms).Disposition); });
            return map.Travelling ? WorldJourney.StepRealMs : null;
        }, () => { turnBased++; return null; });
        var step = new FrameStep(session, new NoEvents()) { RealSteps = host };
        step.Run(0);
        Assert.AreEqual(ClockMutationDisposition.Changed, session.SetPaused(session.QueryClockSnapshot().Token, new(true, PauseReason.Menu)).Disposition);
        var game = session.QueryClockSnapshot().GameTimestampMs;
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
        Assert.AreEqual(GameSessionDisposition.Changed, session.ScheduleRealStep(SessionRealStep.WorldMapStep, WorldJourney.FirstStepRealMs));
        var host2 = 0L;
        for (var i = 0; i < 8 && map.Travelling; i++) step.Run(host2 += 100);
        Assert.IsFalse(map.Travelling);
        CollectionAssert.AreEqual(new[] { 51L, 113, 175, 237, 299 }, realAt, "50 ms after the start, then every 62 ms of real time");
        Assert.AreEqual(5, map.Steps);
        CollectionAssert.AreEqual(new[] { WorldJourney.MsPerSector, WorldJourney.MsPerSector, WorldJourney.MsPerSector, WorldJourney.MsPerSector, WorldJourney.MsPerSector }, jumps);
        Assert.AreEqual(game + 5 * WorldJourney.MsPerSector, session.QueryClockSnapshot().GameTimestampMs, "behind the pause only the jumps moved game time");
        Assert.AreEqual(map.Landing, data.TravelAreas[1].Location);
        Assert.IsTrue(session.IsAreaKnown(1));
        Assert.IsNull(session.QueryRealStep(SessionRealStep.WorldMapStep), "the chain ended with the landing");
        Assert.AreEqual(0, turnBased);
        // The host answers the other event too, and refuses a step it does not know.
        Assert.IsNull(host.RunRealStep(SessionRealStep.TurnBasedStep, session.QueryFrameClocks()));
        Assert.AreEqual(1, turnBased);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => host.RunRealStep((SessionRealStep)7, session.QueryFrameClocks()));
    }

    // A host of the Random Encounters event whose roll always passes, at the marker the journey stands on.
    private sealed class RollingWorld(Func<SessionEncounterSite?> site) : ISessionEncounterWorld
    {
        public EncounterTables? EncounterTables { get; } = Arcanum.Simulation.Travel.EncounterTables.Parse(
            [(10000, "0, 0, 100000, 100%"), (20000, "0, 0, 1, Average"), (30000, "0, 0, 1, 0"), (49999, "0"), (50200, "100%, First: 4001, 1"), (50300, "100%, First: 4001, 1")]);
        public SessionEncounterSite? EncounterSite() => site();
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    [TestMethod]
    public void A_fired_roll_holds_the_journey_where_it_fell_until_the_host_takes_it_even_in_a_long_frame()
    {
        // ARC-DEV-3736: a frame of 250 ms (the clocks' cut) holds four travel steps; a roll that fires after the first must not let the others move the party,
        // as the original's hook (0x5595B0) closes the world map inside the event, before the next step's time comes.
        using var session = ConversationSessionFixture.CreateWithHero();
        var data = Data();
        var map = new AreaWorldMap(data, session, Sector(5, 10));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(1));
        var places = new List<TravelLocation>();
        var world = new RollingWorld(() =>
        {
            var at = WorldTravelGeometry.Location(map.Position, Width);
            places.Add(at);
            return new(session.QueryActor().Map, new(at, 0, 0, false, false), session.QueryActor().Cell);
        });
        var host = new AreaRealStepHost(() =>
        {
            map.Step(ms => Assert.AreEqual(ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, ms).Disposition));
            return map.Travelling ? WorldJourney.StepRealMs : null;
        }, () => null);
        var step = new FrameStep(session, world) { RealSteps = host };
        step.Run(0); // the first pass arms the event
        var lead = session.QueryRandomEncounterDeadlines().Single() - session.QueryClockSnapshot().GameTimestampMs - WorldJourney.MsPerSector / 2;
        Assert.AreEqual(ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, lead).Disposition);
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
        Assert.AreEqual(GameSessionDisposition.Changed, session.ScheduleRealStep(SessionRealStep.WorldMapStep, WorldJourney.FirstStepRealMs));
        step.Run(1000); // one long frame
        Assert.AreEqual(1, places.Count, "the roll fired once");
        Assert.AreEqual(1, map.Steps, "no step follows the roll in its frame");
        Assert.AreEqual(places[0], WorldTravelGeometry.Location(map.Position, Width), "the party stands where the roll fell");
        step.Run(1250);
        Assert.AreEqual(1, map.Steps, "nor in a later frame while the roll waits for the host");
        Assert.AreEqual(places[0], WorldTravelGeometry.Location(map.Position, Width), "the party still stands there");
        Assert.AreEqual(SessionEncounterOutcome.Fired, session.TakeEncounterNotices().Single().Outcome);
        step.Run(1500);
        Assert.IsTrue(map.Steps > 1, "a taken notice releases the steps");
    }

    // The windows of a host whose world map is open: what the aftermath of a fired roll does to them.
    private sealed class MapWindows(AreaWorldMap map) : IEncounterAftermathLive
    {
        public TravelLocation? Landed { get; private set; }
        public bool Closed { get; private set; }
        public bool WorldMapOpen => !Closed;
        public bool OnTheWay => map.PartyOnTheWay is not null;
        public bool RestWindowOpen => false;
        public void QueueCreatedInventory(string entity) { }
        public void LandJourneyAtMarker() { Landed = map.StopForEncounter(); Closed = true; }
        public void CloseWorldMap() => Closed = true;
        public void CloseRestWindow() { }
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, 2, false)]
    [DataRow(RuleMode.Original, 2, false)]
    [DataRow(RuleMode.Steamwoven, 5, true)] // the last step: a Steamwoven arrival takes its hour, so the roll can fall in it
    public void A_roll_inside_an_areas_radius_lands_the_party_where_the_creatures_are(RuleMode mode, int fallsInStep, bool arrives)
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        session.SelectRules(mode);
        // Area 1 covers the whole way from (5, 10) to it.
        var plain = Data();
        var data = new AreaWorldMapData("start", 1, WorldAreaTable.Create(["0, 0, 0, 0 /Unknown/none", $"{10 * 64 + 32}, {10 * 64 + 32}, 0, 0 /West/w /Radius:10"]), plain.Sectors, Width, plain.PictureSize, plain.Picture);
        Assert.AreEqual(640, data.TravelAreas[1].Radius);
        var map = new AreaWorldMap(data, session, Sector(5, 10));
        Assert.IsNull(map.PartyOnTheWay, "before the journey the party is where the hero stands");
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(1));
        var places = new List<TravelLocation>();
        var world = new RollingWorld(() =>
        {
            if (map.PartyOnTheWay is not { } at) { Assert.Fail("the roll found no party on the way"); return null; }
            places.Add(at);
            return new(session.QueryActor().Map, new(at, 0, 0, false, false), session.QueryActor().Cell);
        });
        var step = new FrameStep(session, world)
        {
            RealSteps = new AreaRealStepHost(() =>
            {
                map.Step(ms => Assert.AreEqual(ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, ms).Disposition));
                return map.Travelling ? WorldJourney.StepRealMs : null;
            }, () => null),
        };
        step.Run(0);
        var lead = session.QueryRandomEncounterDeadlines().Single() - session.QueryClockSnapshot().GameTimestampMs - (fallsInStep - 1) * WorldJourney.MsPerSector - WorldJourney.MsPerSector / 2;
        Assert.AreEqual(ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, lead).Disposition);
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
        Assert.AreEqual(GameSessionDisposition.Changed, session.ScheduleRealStep(SessionRealStep.WorldMapStep, WorldJourney.FirstStepRealMs));
        for (var now = 50; places.Count == 0 && now < 2000; now += 50) step.Run(now);
        Assert.AreEqual((1, fallsInStep, !arrives), (places.Count, map.Steps, map.Travelling));

        var windows = new MapWindows(map);
        new AreaEncounterAftermath().Handle(session.TakeEncounterNotices(), 0, windows);
        Assert.AreEqual(places[0], windows.Landed, "the party lands where the roll was made");
        Assert.AreEqual(arrives ? data.TravelAreas[1].Location : Sector(5 + fallsInStep, 10), places[0]);
        Assert.AreEqual((true, false, windows.Landed), (windows.Closed, map.Travelling, map.Landing));
    }

    [TestMethod]
    public void Stopping_for_an_encounter_needs_a_journey()
    {
        using var session = ConversationSessionFixture.Create();
        Assert.ThrowsExactly<InvalidOperationException>(() => new AreaWorldMap(Data(), session, Sector(5, 10)).StopForEncounter());
    }

    // ARC-DEV-178 (B19, ledger GA3): the area at a tile of the start map from the shown sectors' town maps and the area table's.
    private static Arcanum.Data.Area.AreaSectorRecord Shown(long x, long y, int? townMap, bool present = true) =>
        new(new(new string('a', 64), 1, new Arcanum.Data.Area.AreaSectorCoordinate(x, y).Packed), new(x, y), Arcanum.Data.Area.AreaScope.Core, present, 0, townMap, 0, 1, 0, 0, [], [], null, null);

    [TestMethod]
    public void A_waypoint_is_selected_when_added_and_a_removal_clamps_the_selection()
    {
        // ARC-UI-085, WM98/WM101/WM103: an added waypoint is selected; Select picks another; the removal takes the selected one and keeps the selection in range.
        using var session = ConversationSessionFixture.Create();
        var map = new AreaWorldMap(Data(), session, Sector(10, 10));
        Assert.AreEqual(-1, map.Selected);
        Assert.AreEqual(new AreaWorldMapRemoval(AreaWorldMapRemoved.Nothing, null), map.RemoveWaypoint());
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(18, 34), Width)));
        Assert.AreEqual(0, map.Selected);
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(2));
        Assert.AreEqual(1, map.Selected);
        Assert.IsTrue(map.Select(0));
        Assert.AreEqual(0, map.Selected);
        Assert.IsFalse(map.Select(2) || map.Select(-1));
        Assert.AreEqual(0, map.Selected);
        // ARC-UI-110: entering the note quill clears the selection and keeps the waypoints.
        map.Deselect();
        Assert.AreEqual((2, -1), (map.Waypoints.Count, map.Selected));
        Assert.IsTrue(map.Select(1));
        Assert.AreEqual(AreaWorldMapRemoved.Removed, map.RemoveWaypoint().Result);
        Assert.AreEqual((1, 0), (map.Waypoints.Count, map.Selected), "the selection is clamped to the new last");
        Assert.AreEqual(AreaWorldMapRemoved.Removed, map.RemoveWaypoint().Result);
        Assert.AreEqual((0, -1), (map.Waypoints.Count, map.Selected), "none left, none selected");
        // The next waypoint plans from the position again.
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(12, 10), Width)));
        Assert.AreEqual((1, 0), (map.Waypoints.Count, map.Selected));
        Assert.IsTrue(map.Clear());
        Assert.AreEqual(-1, map.Selected);
    }

    [TestMethod]
    public void The_estimate_counts_the_steps_from_the_position_to_the_last_waypoint()
    {
        using var session = ConversationSessionFixture.Create();
        var map = new AreaWorldMap(Data(), session, Sector(5, 10));
        Assert.AreEqual((0, 0L), map.Estimate());
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(8, 10), Width)));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(1));
        Assert.AreEqual((5, 5L), map.Estimate(), "three steps and two more");
        Assert.IsTrue(map.Select(0));
        Assert.AreEqual(AreaWorldMapRemoved.Removed, map.RemoveWaypoint().Result);
        Assert.AreEqual((5, 5L), map.Estimate(), "Steamwoven plans the single segment again, straight east");
    }

    [TestMethod]
    public void A_removal_during_a_journey_takes_the_last_waypoint_and_leaves_the_journey()
    {
        using var session = ConversationSessionFixture.Create();
        var map = new AreaWorldMap(Data(), session, Sector(5, 10));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(8, 10), Width)));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(1));
        Assert.IsTrue(map.Select(0));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
        Assert.AreEqual(-1, map.Selected, "Travel clears the selection (WM103)");
        Assert.IsFalse(map.Select(0), "nothing is selected during a journey");
        map.Step(_ => { });
        var removal = map.RemoveWaypoint();
        Assert.AreEqual(AreaWorldMapRemoved.RemovedAndLeftTravel, removal.Result);
        Assert.IsNotNull(removal.Landing);
        Assert.IsFalse(map.Travelling);
        Assert.AreEqual(removal.Landing, map.Landing);
        Assert.AreEqual(1, map.Waypoints.Count, "the one before stays for the next open (0x564840, 0x5615D0)");
        Assert.AreEqual(-1, map.Selected);
    }

    [TestMethod]
    [DataRow("arrival")]
    [DataRow("cancel")]
    [DataRow("encounter")]
    [DataRow("last waypoint removed")]
    [DataRow("next segment refused")]
    [DataRow("window closed")]
    public void The_followers_stop_their_attacks_at_the_start_and_every_end_of_the_journey_lifts_it(string end)
    {
        const string follower = "oid:follower";
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, follower).Disposition);
        bool NoAttack() => session.QueryDanger(follower).Flags.HasFlag(DangerFlags.NoAttack);
        var pass = false; var stops = 0;
        AreaWorldMap map = null!;
        map = new AreaWorldMap(Data(), session, Sector(5, 10))
        {
            TravelCheck = () => pass,
            StopPartyAttacks = () =>
            {
                stops++;
                Assert.IsTrue(map.Travelling, "the party is switched off before it stops (0x5615D0)");
                Assert.AreEqual(GameSessionDisposition.Changed, session.StopAttacking(session.Version, new() { Combatant = SessionCombatant.Hero }).Disposition);
            },
        };
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(8, 10), Width)));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(1));
        Assert.AreEqual(AreaWorldMapRefusal.ActionsRefused, map.Start());
        Assert.AreEqual((0, false), (stops, NoAttack()), "a refused start stops nobody");
        pass = true;
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
        map.Step(_ => { });
        Assert.AreEqual((1, true), (stops, NoAttack()), "on the way");
        switch (end)
        {
            case "arrival": while (map.Travelling) { Assert.IsTrue(NoAttack(), "through every waypoint"); map.Step(_ => { }); } break;
            case "cancel": map.Cancel(); break;
            case "encounter": map.StopForEncounter(); break;
            case "last waypoint removed": Assert.AreEqual(AreaWorldMapRemoved.RemovedAndLeftTravel, map.RemoveWaypoint().Result); break;
            case "next segment refused": pass = false; while (map.Travelling) map.Step(_ => { }); break;
            default: map.Close(); break;
        }
        Assert.IsFalse(map.Travelling);
        Assert.AreEqual((1, false), (stops, NoAttack()), end);
    }

    [TestMethod]
    [DataRow("cancel")]
    [DataRow("close")]
    [DataRow("one of two waypoints removed")]
    public void A_broken_off_route_is_there_at_the_next_open_and_travel_goes_on(string end)
    {
        foreach (var mode in new[] { RuleMode.Steamwoven, RuleMode.Original })
        {
            using var session = ConversationSessionFixture.Create();
            session.SelectRules(mode);
            var kept = new KeptWorldRoute();
            var map = Travelling(session, kept);
            if (end == "cancel") map.Cancel(); else if (end == "close") map.Close(); else map.RemoveWaypoint();
            var ahead = map.Waypoints.Count;
            Assert.IsTrue(ahead > 0);
            kept.Leave(map);

            // The hero has moved on before the map opens again.
            var next = new AreaWorldMap(Data(), session, Sector(8, 14));
            Assert.IsTrue(kept.TakeUp(next));
            CollectionAssert.AreEqual(map.Waypoints.Select(w => w.Pixel).ToArray(), next.Waypoints.Select(w => w.Pixel).ToArray(), $"{mode} {end}");
            Assert.AreEqual((false, -1, WorldTravelGeometry.Pixel(Sector(8, 14), Width)), (next.Travelling, next.Selected, next.Position), "it does not go on by itself");
            Assert.AreEqual(AreaWorldMapRefusal.None, next.Start());
            var last = next.Waypoints[^1].End;
            Assert.AreEqual(mode == RuleMode.Original ? 14L : 13L, WorldTravelGeometry.Sector(next.Step(_ => { }).Step.Location).Y, $"{mode}: the old steps, or the way from here");
            while (next.Travelling) next.Step(_ => { });
            Assert.AreEqual(last, next.Landing);
            kept.Leave(next);
            Assert.AreEqual(0, Reopened(session, kept).Waypoints.Count, "the arrival clears it");
        }
    }

    [TestMethod]
    [DataRow("next segment refused")]
    [DataRow("last waypoint removed")]
    [DataRow("teleport spell")]
    [DataRow("another session")]
    public void The_route_is_gone_after_the_cases_that_clear_it(string why)
    {
        using var session = ConversationSessionFixture.Create();
        using var other = ConversationSessionFixture.Create();
        var kept = new KeptWorldRoute();
        var map = Travelling(session, kept);
        // An earlier close kept the route; the map that opens with it goes on.
        map.Cancel(); kept.Leave(map);
        map = Reopened(session, kept);
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
        switch (why)
        {
            case "next segment refused": map.TravelCheck = () => false; while (map.Travelling) map.Step(_ => { }); break;
            case "last waypoint removed": map.RemoveWaypoint(); map.RemoveWaypoint(); break;
            default: map.Cancel(); break;
        }
        kept.Leave(map);
        if (why == "teleport spell") kept.Clear();
        Assert.AreEqual(0, Reopened(why == "another session" ? other : session, kept).Waypoints.Count);
    }

    [TestMethod]
    public void A_map_that_only_shows_the_party_keeps_the_route_and_one_without_a_way_drops_it()
    {
        using var session = ConversationSessionFixture.Create();
        var kept = new KeptWorldRoute();
        var map = Travelling(session, kept);
        map.Cancel(); kept.Leave(map);
        var steps = map.Waypoints.ToArray();
        var elsewhere = new AreaWorldMap(Data(), session, Sector(35, 2), walkable: false);
        Assert.IsTrue(kept.TakeUp(elsewhere));
        CollectionAssert.AreEqual(steps, elsewhere.Waypoints.ToArray());
        Assert.AreEqual(AreaWorldMapRefusal.NotWalkable, elsewhere.Start());
        kept.Leave(elsewhere);
        kept.Leave(new AreaWorldMap(Data(), session, null)); // debug mode on a map without an area
        Assert.AreEqual(2, Reopened(session, kept).Waypoints.Count);

        session.SetSectorBlocked(session.Version, new(1), 10, 10, true);
        var blocked = new AreaWorldMap(Data(), session, Sector(5, 10));
        Assert.IsFalse(kept.TakeUp(blocked));
        Assert.AreEqual(0, blocked.Waypoints.Count);
        session.SetSectorBlocked(session.Version, new(1), 10, 10, false);
        Assert.AreEqual(0, Reopened(session, kept).Waypoints.Count);
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_map_that_starts_no_journey_takes_points_back_and_the_next_open_plans_the_rest(RuleMode mode)
    {
        using var session = ConversationSessionFixture.Create();
        session.SelectRules(mode);
        var kept = new KeptWorldRoute();
        var map = Travelling(session, kept);
        Assert.AreEqual(AreaWorldMapRemoved.RemovedAndLeftTravel, map.RemoveWaypoint().Result);
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(17, 17), Width)));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(18, 25), Width)));
        kept.Leave(map);
        var left = map.Waypoints.ToArray();

        // No way leads out of the sector of this map's area: nothing may be planned from there.
        var town = new AreaWorldMap(Data(), session, Sector(35, 2), walkable: false);
        for (var x = 34; x <= 36; x++) for (var y = 1; y <= 3; y++) if ((x, y) != (35, 2)) session.SetSectorBlocked(session.Version, new(1), x, y, true);
        Assert.IsTrue(kept.TakeUp(town));
        Assert.AreEqual(AreaWorldMapRemoved.Removed, town.RemoveWaypoint().Result);
        CollectionAssert.AreEqual(left[..2], town.Waypoints.ToArray(), "none is selected: the last goes");
        Assert.IsTrue(town.Select(0));
        Assert.AreEqual(AreaWorldMapRemoved.Removed, town.RemoveWaypoint().Result);
        CollectionAssert.AreEqual(left[1..2], town.Waypoints.ToArray(), "the first goes, and the other keeps its steps");
        kept.Leave(town);

        var open = Reopened(session, kept);
        CollectionAssert.AreEqual(new[] { left[1].Pixel }, open.Waypoints.Select(w => w.Pixel).ToArray());
        Assert.AreEqual(mode == RuleMode.Original ? left[1].Start : 0, open.Waypoints[0].Start, "Steamwoven plans the way from the hero, Original keeps the old steps");
        kept.Leave(open);
        Assert.IsTrue(kept.TakeUp(town = new(Data(), session, Sector(35, 2), walkable: false)));
        Assert.AreEqual(AreaWorldMapRemoved.Removed, town.RemoveWaypoint().Result);
        Assert.AreEqual(AreaWorldMapRemoved.Nothing, town.RemoveWaypoint().Result, "an empty list does nothing");
        kept.Leave(town);
        Assert.AreEqual(0, Reopened(session, kept).Waypoints.Count);
    }

    // Two steps into a journey from (5, 10) to area 1 at (10, 10) and on to (17, 17).
    private static AreaWorldMap Travelling(GameSessionOwner session, KeptWorldRoute kept)
    {
        var map = Reopened(session, kept);
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(1));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(17, 17), Width)));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
        map.Step(_ => { }); map.Step(_ => { });
        return map;
    }

    private static AreaWorldMap Reopened(GameSessionOwner session, KeptWorldRoute kept)
    {
        var map = new AreaWorldMap(Data(), session, Sector(5, 10));
        Assert.IsTrue(kept.TakeUp(map));
        return map;
    }

    [TestMethod]
    public void Closing_the_map_without_a_journey_leaves_a_back_off_order_in_force()
    {
        const string follower = "oid:follower";
        using var session = ConversationSessionFixture.Create();
        session.ForceJoinParty(session.Version, follower);
        session.StopAttacking(session.Version, new() { Combatant = SessionCombatant.Critter(follower) });
        new AreaWorldMap(Data(), session, Sector(5, 10)).Close();
        Assert.IsTrue(session.QueryDanger(follower).Flags.HasFlag(DangerFlags.NoAttack));
    }

    [TestMethod]
    public void The_travel_start_check_runs_at_the_start_and_between_segments_and_a_refusal_drops_the_route()
    {
        // ARC-MAGIC-059 (0x565140): the journey is entered only when the check passes, and the check runs again where a segment ends and another follows.
        using var session = ConversationSessionFixture.Create();
        var checks = 0; var pass = false;
        var map = new AreaWorldMap(Data(), session, Sector(5, 10)) { TravelCheck = () => { checks++; return pass; } };
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(WorldTravelGeometry.Pixel(Sector(8, 10), Width)));
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddArea(1));
        Assert.AreEqual(AreaWorldMapRefusal.ActionsRefused, map.Start());
        Assert.IsFalse(map.Travelling);
        Assert.AreEqual(2, map.Waypoints.Count, "a refused start leaves the route as planned");
        Assert.AreEqual(1, checks);
        pass = true;
        Assert.AreEqual(AreaWorldMapRefusal.None, map.Start());
        Assert.AreEqual(2, checks);
        map.Step(_ => { }); map.Step(_ => { });
        Assert.AreEqual(2, checks, "no check inside a segment");
        pass = false;
        map.Step(_ => { }); // the first segment's last step, with a second segment to go
        Assert.AreEqual(3, checks);
        Assert.IsFalse(map.Travelling, "a refusal between segments drops every waypoint and lands");
        Assert.AreEqual(0, map.Waypoints.Count);
        Assert.IsNotNull(map.Landing);
    }

    [TestMethod]
    public void The_release_of_a_drag_snaps_the_selected_waypoint_to_a_known_area_and_never_before()
    {
        // WM99, WM100: the pixel stays the click until the release; then a known area within 320 tiles takes the location and the icon.
        using var session = ConversationSessionFixture.Create();
        var map = new AreaWorldMap(Data(), session, Sector(5, 10));
        var click = WorldTravelGeometry.Pixel(Sector(11, 11), Width);
        Assert.AreEqual(AreaWorldMapRefusal.None, map.AddWaypoint(click));
        Assert.AreEqual(click, map.Waypoints[0].Pixel);
        Assert.IsFalse(map.ReleaseSelected(), "area 1 is not known");
        session.DiscoverArea(session.Version, 1); session.ClearLastDiscoveredArea(session.Version);
        Assert.IsTrue(map.ReleaseSelected());
        Assert.AreEqual(Data().TravelAreas[1].Location, map.Waypoints[0].End);
        Assert.AreEqual(WorldTravelGeometry.Pixel(Data().TravelAreas[1].Location, Width), map.Waypoints[0].Pixel);
        Assert.IsFalse(map.ReleaseSelected(), "once");
    }

    [TestMethod]
    public void The_start_map_area_at_a_tile_uses_the_shown_sectors_and_the_area_tables_town_maps()
    {
        // Area 1 at sector (10, 10), area 2 at sector (30, 35); both in town map 9 / 4 as the table holds them.
        var baseData = Data();
        var townMaps = new Dictionary<TravelSector, int> { [new(10, 10)] = 9, [new(30, 35)] = 4, [new(0, 0)] = 0 };
        var data = new AreaWorldMapData("start", 1, WorldAreaTable.Create(["0, 0, 0, 0 /Unknown/none", $"{10 * 64 + 32}, {10 * 64 + 32}, 0, 0 /West/w", $"{30 * 64 + 32}, {35 * 64 + 32}, 0, 0 /East/e"]),
            baseData.Sectors, Width, baseData.PictureSize, baseData.Picture, townMaps, remoteTownSectors: new HashSet<TravelSector> { new(20, 20) });
        // The speaker stands in sector (11, 10), which the shown map loaded with town map 9: area 1 is nearest and shares it.
        var shown = new[] { Shown(11, 10, 9), Shown(12, 10, 5), Shown(13, 10, null), Shown(14, 10, 9, present: false) };
        Assert.AreEqual(1, AreaStartMapAreas.AreaAt(data, shown, new(11 * 64 + 5, 10 * 64 + 5)));
        Assert.AreEqual(0, AreaStartMapAreas.AreaAt(data, shown, new(12 * 64 + 5, 10 * 64 + 5)), "another town map than area 1's");
        Assert.AreEqual(0, AreaStartMapAreas.AreaAt(data, shown, new(13 * 64 + 5, 10 * 64 + 5)), "a sector without the metadata section has none");
        Assert.AreEqual(0, AreaStartMapAreas.AreaAt(data, shown, new(14 * 64 + 5, 10 * 64 + 5)), "a sector the shown map holds no file for has none");
        Assert.IsNull(AreaStartMapAreas.AreaAt(data, shown, new(20 * 64 + 5, 20 * 64 + 5)), "a sector the shown map did not load and the area table does not name");
        Assert.IsTrue(AreaStartMapAreas.InTownMapSector(data, shown, new(20 * 64 + 5, 20 * 64 + 5)), "the same remote tile blocks a marker roll");
        // The area's own sector may be the shown one.
        Assert.AreEqual(2, AreaStartMapAreas.AreaAt(data, [Shown(30, 35, 4)], new(30 * 64 + 1, 35 * 64 + 1)));
    }

    [TestMethod]
    public void A_location_is_in_a_town_map_sector_by_shown_state_then_anchors_then_remote_metadata()
    {
        var baseData = Data();
        var townMaps = new Dictionary<TravelSector, int> { [new(10, 10)] = 9, [new(30, 35)] = 0 };
        var data = new AreaWorldMapData("start", 1, WorldAreaTable.Create(["0, 0, 0, 0 /Unknown/none"]), baseData.Sectors, Width, baseData.PictureSize, baseData.Picture, townMaps,
            remoteTownSectors: new HashSet<TravelSector> { new(12, 10), new(13, 10), new(14, 10) });
        var shown = new[] { Shown(11, 10, 9), Shown(12, 10, null), Shown(13, 10, 3, present: false) };
        Assert.IsTrue(AreaStartMapAreas.InTownMapSector(data, shown, new(14 * 64 + 63, 10 * 64)), "remote non-anchor town");
        Assert.IsFalse(AreaStartMapAreas.InTownMapSector(data, [Shown(10, 10, 0)], new(10 * 64, 10 * 64)), "shown zero overrides anchor");
        Assert.IsTrue(AreaStartMapAreas.InTownMapSector(data, shown, new(11 * 64 + 5, 10 * 64 + 5)), "a shown sector with a town map");
        Assert.IsFalse(AreaStartMapAreas.InTownMapSector(data, shown, new(12 * 64 + 5, 10 * 64 + 5)), "a shown sector without the section");
        Assert.IsFalse(AreaStartMapAreas.InTownMapSector(data, shown, new(13 * 64 + 5, 10 * 64 + 5)), "a sector with no file");
        Assert.IsTrue(AreaStartMapAreas.InTownMapSector(data, [], new(10 * 64 + 5, 10 * 64 + 5)), "an area's own sector from the area table");
        Assert.IsFalse(AreaStartMapAreas.InTownMapSector(data, [], new(30 * 64 + 5, 35 * 64 + 5)));
        Assert.IsFalse(AreaStartMapAreas.InTownMapSector(data, [], new(15 * 64, 10 * 64)), "absent neighbour reads as none");
    }

    [TestMethod]
    public void The_world_map_data_holds_the_encounter_tables_and_the_terrain_word_of_a_sector()
    {
        var data = Data();
        Assert.AreEqual(Arcanum.Simulation.Travel.EncounterTablesStatus.Disabled, data.Encounters.Status, "no tables given: the encounters are off");
        var tables = Arcanum.Simulation.Travel.EncounterTables.Parse([(10000, "0, 0, 1, 5%"), (20000, "0, 0, 1, Easy"), (30000, "0, 0, 1, 0"), (49999, "0")]);
        var withTables = new AreaWorldMapData("start", 1, data.Areas, data.Sectors, Width, data.PictureSize, data.Picture, encounters: tables);
        Assert.AreSame(tables, withTables.Encounters);
        Assert.AreEqual(Arcanum.Data.Maps.TerrainWord.OutsideGrid, data.Sectors.TerrainWordAt(-1, 0));
        Assert.AreEqual(Arcanum.Data.Maps.TerrainWord.OutsideGrid, data.Sectors.TerrainWordAt(Width, 0));
    }
}
