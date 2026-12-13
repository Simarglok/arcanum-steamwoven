using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Travel;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-WORLD-1159 (E2-c) windowed stub (stage "encounters", only when named, with --hero, start map, a sector in no named area and with no town map: the wilderness 1384,239). ARC-DEV-4448: the game-state
    // half (the four forced rolls, the ring spots, the made critters in the session and the AI host, the re-arm, the rest window, the journey's roll at the marker and its landing) is the headless
    // QuestScenarioEncountersRealDataTests over the world's AreaEncounterSites / AreaEncounterAftermath; what stays here is the world map panel's own half: a forced roll with the panel open closes it and its opener
    // is refused (0x560720, message 602); the 4,000 ms the refusal lasts is the aftermath record's, headless. A synthetic table set (a 100 per cent chance everywhere, one table with one row of three of a module critter) makes the draw sure.
    private async Task RunAreaEncountersSmokeAsync()
    {
        const string Tag = "ARC-WORLD-1159";
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print(Tag + " encounters smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_ENCOUNTERS_SMOKE_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || _createdPrototypeRead is not { } read || _inventoryHost is null)
        { GD.Print(Tag + " native-smoke encounters NONE map=" + _readyMapName + " (needs --hero, an area session, the inventory and the created-prototype reader)"); return; }
        for (long until = 0; _worldMapData is null && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptWorldMapData(); }
        if (_worldMapData is not { Status: AreaWorldMapDataStatus.Ready, Data: { } data }) { GD.Print($"{Tag} native-smoke encounters NONE (world-map data {_worldMapData?.Status} {_worldMapData?.Detail})"); return; }
        if (area.Snapshot.RuntimeMap != data.StartRuntime) { GD.Print($"{Tag} native-smoke encounters SKIP (map {_readyMapName} is not the start map)"); return; }
        if (data.Encounters.Status != EncounterTablesStatus.Loaded) { GD.Print($"{Tag} native-smoke encounters NONE (the module's tables: {data.Encounters.Detail})"); return; }
        if (EncounterSiteNow() is null) { GD.Print($"{Tag} native-smoke encounters NONE (the hero stands in a named area)"); return; }
        var hero = PcCell();
        var map = new SessionMapId(CurrentAreaMap);
        // Probe the file ID, then feed the original basic number to the synthetic table.
        var slot = data.Encounters.Tables.SelectMany(rows => rows).SelectMany(row => row.Groups)
            .FirstOrDefault(group => CreatedObjectRows.Critter(read, group.Prototype, SessionCreatedObject.CritterPrefix + "1", CurrentAreaMap, 0, 0).Row is not null);
        var prototype = slot.Prototype;
        if (prototype == 0) { GD.Print($"{Tag} native-smoke encounters NONE (no row of the module's tables names a critter prototype that reads)"); return; }
        // The synthetic tables: every chart is one circle round the hero that covers the whole map window; table 0 holds one row.
        var circle = $"{hero.X}, {hero.Y}, 4000, ";
        var tables = EncounterTables.Parse([(EncounterTables.FrequencyBase, circle + "100"), (EncounterTables.PowerBase, circle + "easy"), (EncounterTables.OverrideBase, circle + "0"),
            (EncounterTables.TableCountLine, "0"), (EncounterTables.TableBase, $"100, First:{slot.BasicNumber}, 3-3")]);
        Require(tables.Status == EncounterTablesStatus.Loaded, "the synthetic tables read: " + tables.Detail);
        var aiBefore = _aiForSmoke; var encounterHostBefore = _encounterHost; var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        // As the world-map stage has it: an automated run has no window focus, so the keys of the windows would be ignored.
        _aiForSmoke = true; _worldFocusSimulationForSelfTest = true; _worldFocused = true; _encountersForSmoke = true;
        // ARC-DEV-1919: the frame's view touch (ProcessAreaAi) may ask the chart over the loaded sectors for more; the pass waits for that read, as every smoke frame does (ARC-DEV-1748), so a route into a sector outside the window never depends on machine load.
        async Task Pass(int frames = 1)
        {
            for (var i = 0; i < frames; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); TickAreaClock((long)Time.GetTicksMsec()); ProcessAreaAi(); Require(SettleSectorChartForSmoke(), "the sector chart's background read did not finish: " + SectorChartState()); SyncAreaInventory(); }
        }
        long Now() => session.QueryClockSnapshot().GameTimestampMs;
        // The next Random Encounters deadline; the clock is jumped to it less `lead` (the event comes due in the frame pass that follows).
        long Deadline()
        {
            var deadlines = session.QueryRandomEncounterDeadlines();
            Require(deadlines.Count == 1, "one Random Encounters event is pending: " + string.Join(",", deadlines));
            return deadlines[0];
        }
        void JumpToDeadline(long leadMs)
        {
            var jump = Deadline() - leadMs - Now();
            if (jump <= 0) return;
            Require(session.JumpClocks(session.QueryClockSnapshot().Token, jump).Disposition != Arcanum.Simulation.Clock.ClockMutationDisposition.Rejected, "the clock jumped to the deadline");
        }
        var firedBefore = 0;
        async Task<SessionEncounterNotice> Fire(string label, long leadMs = 0)
        {
            firedBefore = EncountersFiredForSelfTest;
            JumpToDeadline(leadMs);
            // frames: each iteration steps the synthetic world clock
            for (var i = 0; i < 60 && EncountersFiredForSelfTest == firedBefore; i++) await Pass();
            Require(EncountersFiredForSelfTest == firedBefore + 1 && LastEncounterNoticeForSelfTest is { Outcome: SessionEncounterOutcome.Fired } fired, $"{label}: a forced roll fired (outcome {LastEncounterNoticeForSelfTest?.Outcome} roll {LastEncounterNoticeForSelfTest?.Roll})");
            return LastEncounterNoticeForSelfTest!;
        }
        async Task Settle(int frames = 6) => await Pass(frames);
        var made = new List<SessionCreatedObject>();
        async Task DestroyMade()
        {
            foreach (var critter in made) if (session.QueryCreatedObject(critter.Entity) is not null) Require(session.DestroyCreatedObject(session.Version, critter.Entity).Disposition == GameSessionDisposition.Changed, "a made critter is destroyed");
            made.Clear();
            await Settle(2);
        }
        try
        {
            _encounterHost = (data, new AreaEncounterHost(tables, EncounterSiteNow));
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(AreaAiHostNow() is not null, "the AI host is built");
            await Pass(2);
            Require(session.QueryRandomEncounterDeadlines().Count == 1, "the first event pass armed the event");
            await Pass(2);

            // ---- (3) the world map open: it closes and refuses to open for 4 s ----
            InventoryKey(Key.W);
            Require(WorldMapOpen && _worldMap is { Travelling: false }, "W opened the world map: " + _worldMapStatus);
            var third = await Fire("map");
            Require(!WorldMapOpen && !WorldModal, "the world map closed with the roll");
            Require(WorldMapLockedUntilForSelfTest > 0, "the opener is locked");
            Require(third.Made.All(m => m.Prototype == prototype), "the roll made the resolved prototype");
            made.AddRange(third.Made);
            // RK16: the made critters' goods are generated from the frame once the restock host is ready (the viewer's own queue; the headless twin records it only).
            await Settle();
            for (long until = 0; _createdInventoryPending.Count > 0 && SmokeWaiting(ref until);) await Settle(1);
            Require(_createdInventoryPending.Count == 0, "the made critters' goods were taken (the restock host is ready)");
            // The made critters are gone before the wait (they would fight the hero, and a downed hero's window opener refuses).
            await DestroyMade();
            InventoryKey(Key.W);
            Require(!WorldMapOpen && (_worldMapStatus ?? "").Contains("602", StringComparison.Ordinal), "W was refused with message 602: " + _worldMapStatus);
            GD.Print($"{Tag} encounters map made={third.Made.Count} lock-ms={WorldMapEncounterLockMs}");

            GD.Print("ARC-WORLD-1159 native-smoke encounters PASS " + System.Text.Json.JsonSerializer.Serialize(new { Prototype = prototype, Map = third.Made.Count, LockMs = WorldMapEncounterLockMs }));
        }
        catch (Exception exception) when (exception.Message != "AREA_ENCOUNTERS_SMOKE_FAILED")
        {
            GD.Print(Tag + " encounters smoke FAIL: unexpected " + exception.GetType().Name + " at " + (exception.StackTrace ?? "").Split('\n').FirstOrDefault()?.Trim());
            throw;
        }
        finally
        {
            if (WorldMapOpen) EndWorldMap();
            if (SleepOpenForSelfTest) EndSleep();
            _encounterHost = encounterHostBefore; _aiForSmoke = aiBefore; _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; _encountersForSmoke = false;
        }
    }
}
