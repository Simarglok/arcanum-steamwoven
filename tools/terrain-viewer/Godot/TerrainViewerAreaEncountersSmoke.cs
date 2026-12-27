using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-WORLD-1159 (E2-c) windowed stub (stage "encounters", only when named, with --hero, start map, a sector in no named area and with no town map: the wilderness 1384,239). ARC-DEV-4448: the game-state
    // half (the four forced rolls, the ring spots, the made critters in the session and the AI host, the re-arm, the rest window, the journey's roll at the marker and its landing) is the headless
    // QuestScenarioEncountersRealDataTests over the world's AreaEncounterSites / AreaEncounterAftermath; what stays here is the world map panel's own half: a forced roll with the panel open closes it and its opener
    // is refused (0x560720, message 602), and (ARC-DEV-4556) a journey's roll at the marker lands the party through the viewer's own LandWorldMap (the lock is run out on the area clock, not waited); the 4,000 ms the refusal lasts is the aftermath record's, headless. A synthetic table set (a 100 per cent chance everywhere, one table with one row of three of a module critter) makes the draw sure.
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
        // ARC-DEV-4556: the opener's 4,000 ms lock runs on the area clock, which the stage moves on instead of waiting it out.
        var skew = 0L;
        async Task Pass(int frames = 1)
        {
            for (var i = 0; i < frames; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); TickAreaClock((long)Time.GetTicksMsec() + skew); ProcessAreaAi(); Require(SettleSectorChartForSmoke(), "the sector chart's background read did not finish: " + SectorChartState()); SyncAreaInventory(); }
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
        // ARC_AREA_ENCOUNTERS_CAPTURE=PREFIX saves the view as the creatures stand after the roll (a windowed run).
        async Task Shot(string name, SessionEncounterNotice notice)
        {
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_ENCOUNTERS_CAPTURE") is not { Length: > 0 } capture) return;
            var hudWas = _hud?.Visible;
            if (_hud is not null) _hud.Visible = false;
            _camera!.ZoomWorld(0.5, WorldAnchor, WorldViewport);
            // Frames alone, no pass of the clock or the AI: the creatures stand as the roll left them.
            for (var i = 0; i < 2; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            _camera.ZoomWorld(2, WorldAnchor, WorldViewport);
            if (_hud is not null) _hud.Visible = hudWas == true;
            Require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
            GD.Print($"{Tag} encounters shot={name} hero=({hero.X},{hero.Y}) critters={string.Join(";", notice.Made.Select(o => $"{o.Cell.X},{o.Cell.Y}:{AreaAiHostNow()?.Tile(o.Entity)}:{AreaAiHostNow()?.FacingOf(o.Entity)}"))}");
        }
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
            await Shot("faced", third);
            // One of them follows the hero from here on, for the journey below.
            var follower = third.Made[0].Entity;
            Require(session.ForceJoinParty(session.Version, follower).Disposition == GameSessionDisposition.Changed, "a made critter follows the hero");
            bool StoppedAttacks() => session.QueryDanger(follower).Flags.HasFlag(Arcanum.Simulation.Ai.DangerFlags.NoAttack);
            made.AddRange(third.Made.Skip(1));
            // RK16: the made critters' goods are generated from the frame once the restock host is ready (the viewer's own queue; the headless twin records it only).
            await Settle();
            for (long until = 0; _createdInventoryPending.Count > 0 && SmokeWaiting(ref until);) await Settle(1);
            Require(_createdInventoryPending.Count == 0, "the made critters' goods were taken (the restock host is ready)");
            // The made critters are gone before the wait (they would fight the hero, and a downed hero's window opener refuses).
            await DestroyMade();
            await WorldMapRefusalAsync(602, () => InventoryKey(Key.W));
            Require(!WorldMapOpen && (_worldMapStatus ?? "").Contains("602", StringComparison.Ordinal), "W was refused with message 602: " + _worldMapStatus);
            GD.Print($"{Tag} encounters map made={third.Made.Count} lock-ms={WorldMapEncounterLockMs}");

            // ---- (4) ARC-DEV-4556 (#4535): a journey's roll falls at the first step, at the marker: the viewer's own landing (LandJourneyAtMarker into LandWorldMap) ends it where the marker stood ----
            skew += WorldMapEncounterLockMs + 1; await Pass();
            InventoryKey(Key.W);
            Require(WorldMapOpen, "W opens once the lock has run out on the area clock: " + _worldMapStatus);
            var worldMap = _worldMap!;
            var here = WorldTravelGeometry.Location(worldMap.Position, data.Width);
            var target = 0;
            foreach (var candidate in Enumerable.Range(1, data.TravelAreas.Count - 1).Where(a => data.TravelAreas[a].Radius > 0 && data.TravelAreas[a].Location != default
                && WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here) > data.TravelAreas[a].Radius).OrderBy(a => WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here)))
            {
                if (worldMap.AddArea(candidate) != AreaWorldMapRefusal.None) continue;
                target = candidate; break;
            }
            Require(target > 0, "an area plans from here");
            RenderWorldMap(null);
            var (steps, _) = worldMap.Estimate();
            Require(steps >= 2, $"the journey has at least two steps: {steps}");
            // The deadline falls inside the first step's hour.
            JumpToDeadline(WorldJourney.MsPerSector / 2);
            Require(!StoppedAttacks(), "the follower may attack before the journey");
            InventoryKey(Key.Enter);
            Require(worldMap.Travelling, "Enter started the journey");
            Require(StoppedAttacks(), "the start of the journey stopped the follower's attacks (0x4AA4A0)");
            RequireTravelMusicForSmoke("a journey an encounter will cut");
            var firedJourney = EncountersFiredForSelfTest;
            for (long until = 0; EncountersFiredForSelfTest == firedJourney && WorldMapOpen && SmokeWaiting(ref until);) await Pass();
            Require(EncountersFiredForSelfTest == firedJourney + 1 && LastEncounterNoticeForSelfTest is { Outcome: SessionEncounterOutcome.Fired }, $"the roll fell during the journey: {LastEncounterNoticeForSelfTest?.Outcome} {LastEncounterNoticeForSelfTest?.Roll}");
            var fourth = LastEncounterNoticeForSelfTest!;
            made.AddRange(fourth.Made);
            var marker = fourth.Place!.Value.Location;
            Require(marker.X != hero.X || marker.Y != hero.Y, $"the roll's place is the marker, not the hero's tile: {marker}");
            // The journey ends in a landing where the marker stood: the panel closes, the load hands off and the session is carried.
            for (long until = 0; (WorldMapOpen || _mapHandoff is not null) && SmokeWaiting(ref until, 300_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(!WorldMapOpen && _mapHandoff is null && ReferenceEquals(_areaSession, session), "the journey ended in a landing and the session is carried");
            RequireLandingSoundForSmoke("encounter");
            Require(!StoppedAttacks(), "the encounter's end of the journey lets the follower attack again (0x4AA580)");
            Require(session.QueryRealStep(SessionRealStep.WorldMapStep) is null, "no travel step is left pending");
            var actor = session.QueryActor();
            var off = Math.Max(Math.Abs(actor.Cell.X - marker.X), Math.Abs(actor.Cell.Y - marker.Y));
            Require(actor.Map.RuntimeMap == data.StartRuntime && off <= 64, $"the actor stands {off} tiles from the marker (landing where the marker stood)");
            Require(WorldMapLockedUntilForSelfTest > 0, "the opener is locked after the roll");
            Require(fourth.Made.All(o => Math.Abs(o.Cell.X - marker.X) <= 2 * EncounterRules.Ring && Math.Abs(o.Cell.Y - marker.Y) <= 2 * EncounterRules.Ring), $"the critters stand round the marker (marker {marker.X},{marker.Y})");
            // The window of the landing holds them: each is a created critter of the session and the AI host hosts it there.
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await Settle(12);
            var landed = AreaAiHostNow();
            Require(landed is not null && fourth.Made.All(o => session.QueryCreatedObject(o.Entity) is not null), "the made critters are still the session's");
            var hosted = fourth.Made.Count(o => landed!.Scene.Npcs.Any(n => n.Entity == o.Entity));
            Require(hosted == fourth.Made.Count, $"the AI host of the landing's window holds the made critters: {hosted} of {fourth.Made.Count}");
            // The host may have walked one that saw the hero already: only those still on their tile are asked.
            var faced = fourth.Made.Where(o => landed!.Tile(o.Entity) == o.Cell).ToArray();
            Require(faced.All(o => (int?)landed!.FacingOf(o.Entity) == Arcanum.Simulation.Combat.LineOfFireRules.Rotation(o.Cell, new(checked((int)marker.X), checked((int)marker.Y)))), $"the critters face the marker: {string.Join(";", fourth.Made.Select(o => $"{o.Cell.X},{o.Cell.Y} {landed!.FacingOf(o.Entity)}"))}");
            GD.Print($"{Tag} encounters journey made={fourth.Made.Count} marker=({marker.X},{marker.Y}) actor-off={off} hosted={hosted} target={target} steps={steps}");

            // The route outlives the encounter: once the lock has run out the map shows it from the hero's new place, and Travel goes on by the player's own press.
            await DestroyMade();
            skew += WorldMapEncounterLockMs + 1; await Pass();
            InventoryKey(Key.W);
            Require(WorldMapOpen, "W opens after the encounter: " + _worldMapStatus);
            Require(_worldMap is { Travelling: false } again && again.Waypoints.Select(w => w.End).SequenceEqual(worldMap.Waypoints.Select(w => w.End)) && again.Waypoints.Count == 1,
                $"the encounter kept the route: {_worldMap!.Waypoints.Count} waypoints");
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_ENCOUNTERS_CAPTURE") is { Length: > 0 } routeShot)
            {
                await Pass(3);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                GetViewport().GetTexture().GetImage().SavePng($"{routeShot}-route.png");
            }
            InventoryKey(Key.Enter);
            Require(_worldMap is { Travelling: true }, "Travel goes on with the kept route");
            GD.Print($"{Tag} encounters route kept waypoints={_worldMap!.Waypoints.Count} steps={_worldMap.Estimate().Steps}");
            EndWorldMap();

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
            _keptWorldRoute.Clear();
            _encounterHost = encounterHostBefore; _aiForSmoke = aiBefore; _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; _encountersForSmoke = false;
        }
    }
}
