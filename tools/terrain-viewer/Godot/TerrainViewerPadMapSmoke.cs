using Arcanum.Data.Objects;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Travel;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The native stage "pad-map" (only when named, with a hero, in a sector of the start map in no named area and with no town map): the map of the land with a simulated pad, in both rule modes with HD on and off. The list names
    /// the known places, points are set and taken back, the cursor sets a free one, the same clicks of the mouse give the same way; an encounter cuts a journey and the map then refuses; B stops one, one arrives, and the map of a
    /// teleport spell takes the hero to a place. ARC_PAD_MAP_CAPTURE=PREFIX (with a window) saves the pictures at 1920 x 1080 and 1280 x 800.
    /// </summary>
    private async Task RunPadMapStageAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("pad-map smoke FAIL: " + why);
            throw new InvalidOperationException("PAD_MAP_SMOKE_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _createdPrototypeRead is not { } read) { GD.Print($"native-smoke pad-map NONE map={_readyMapName} (needs --hero)"); return; }
        for (long until = 0; (_worldMapData is null || _worldMapArtTask is { IsCompleted: false }) && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptWorldMapData(); }
        if (_worldMapData is not { Status: AreaWorldMapDataStatus.Ready, Data: { } data } loaded || CurrentAreaMap != data.StartRuntime || PcTownMapNumber() > 0 || EncounterSiteNow() is null)
        { GD.Print($"native-smoke pad-map NONE map={_readyMapName} (needs the open land of the start map)"); return; }

        var (settings, focused, simulated, bars, ai, encounters, rules) = (_gameSettings, _worldFocused, _worldFocusSimulationForSelfTest, _gameBarForSelfTest, _aiForSmoke, _encounterHost, session.Rules.Mode);
        // A stage before this one may have left the map locked after its encounter, on an area clock that ran ahead.
        var (clock, skew) = (7000.0, Math.Max(0, WorldMapLockedUntilForSelfTest + 1 - (long)Time.GetTicksMsec()));
        const int pad = SimulatedPadId;
        async Task Frames(int count) { for (var i = 0; i < count; i++) { clock += .02; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); } }
        async Task Send(InputEvent input) { GetViewport().PushInput(input); clock += .3; await Frames(2); }
        async Task Press(JoyButton button)
        {
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = true, Device = pad });
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = false, Device = pad });
        }
        Task Mouse() { clock += 2.5; return Send(new InputEventMouseMotion { Position = new(400, 300), GlobalPosition = new(400, 300), Relative = new(40, 0) }); }
        // The area clock goes `more` ms further than the frame: the journey's steps are due by it.
        // With `held` it stands where the last frame left it, however long this one took.
        async Task Pass(long more = 0, bool held = false)
        {
            skew += more; await Frames(1);
            var now = (long)Time.GetTicksMsec();
            if (held) skew = _clockHostMs - now;
            TickAreaClock(now + skew); ProcessAreaAi(); Require(SettleSectorChartForSmoke(), "the sector chart settles");
        }
        bool OnMap() => _pad.Layers.Layers[0] is PadLandMapPage && WorldMapOpen;
        string Told() => _pad.Layers.Notice!() ?? string.Empty;
        async Task OpenMap()
        {
            if (PadPageShown() is null) await Press(JoyButton.Back);
            // frames: one press for each page at most, not a wait
            for (var i = 0; i < PadTabs.Length && !OnMap(); i++) await Press(JoyButton.RightShoulder);
            Require(OnMap() && _pad.Canvas is { Visible: true }, $"the map is the pad's own page: {StackText()} '{Told()}' {_worldMapStatus}");
        }
        async Task Landed(string what)
        {
            for (long until = 0; (WorldMapOpen || _mapHandoff is not null) && SmokeWaiting(ref until, 300_000);)
            {
                // The clock stands while the land loads: the map's lock after an encounter would run out on a busy Mac, and who was met would begin the fight.
                var travels = _worldMap is { Travelling: true };
                await Pass(travels ? WorldJourney.StepRealMs : 0, held: !travels);
            }
            Require(!WorldMapOpen && _mapHandoff is null && ReferenceEquals(_areaSession, session), $"{what}: the hero landed and the session is carried");
            await Frames(3);
            Require(_pad.Layers.Top.Layer.Id == PadLayer.World, $"{what}: the pad is in the world: {_pad.Layers.Top.Layer.Id}");
        }
        async Task Focus(string id) { _pad.Layers.SetFocus(id); await Frames(2); Require(_pad.Layers.Focus == id, $"the focus is on {id}: {_pad.Layers.Focus}"); }
        bool LandDrawn() => _pad.Canvas!.Marks.Any(mark => mark.Kind == PadMarkKind.Land) && _worldMapPanel!.ArtView is { _look.Tiles.Count: 64, StandsBack: true };

        var made = new List<string>();
        void DestroyMade()
        {
            foreach (var critter in made.Where(critter => session.QueryCreatedObject(critter) is not null)) session.DestroyCreatedObject(session.Version, critter);
            made.Clear();
        }
        try
        {
            ResetControllersForSelfTest();
            (_controllerClockForSelfTest, _worldFocusSimulationForSelfTest, _worldFocused, _gameBarForSelfTest) = (() => clock, true, true, true);
            SelectSimulatedPadForSelfTest();
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadLookForCaptures(PadPreferences.Default) }; ConfigureControllers();
            await Press(JoyButton.Misc1); // does nothing in the world, where the left stick prowls
            await Pass();

            // Two places a way leads to from here, both far enough for a journey; a third stays unknown.
            var probe = new AreaWorldMap(data, session, new(PcCell().X, PcCell().Y));
            var here = WorldTravelGeometry.Location(probe.Position, data.Width);
            var near = new List<int>();
            foreach (var area in Enumerable.Range(1, data.TravelAreas.Count - 1).Where(a => data.TravelAreas[a].Location != default && data.TravelAreas[a].Radius > 0
                && WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here) > data.TravelAreas[a].Radius + 64 * 12).OrderBy(a => WorldTravelGeometry.Distance(data.TravelAreas[a].Location, here)))
            {
                if (probe.AddArea(area) == AreaWorldMapRefusal.None) near.Add(area);
                if (near.Count == 2) break;
            }
            Require(near.Count == 2, "two places can be reached from here");
            foreach (var area in near) session.DiscoverArea(session.Version, area);
            session.ClearLastDiscoveredArea(session.Version);

            // Every place of the installed land fits its row, beside its word and as a point.
            var room = 540 - 2 * PadPicture.Padding;
            foreach (var area in data.Areas.Areas.Skip(1))
                Require(_pad.EnsureCanvas().Measure(area.Name, PadList.TextSize, true) + 14 + _pad.EnsureCanvas().Measure("on the way", PadList.TextSize, true) <= room && _pad.EnsureCanvas().Measure("Point 30: " + area.Name, PadList.TextSize, true) <= room, $"a name of {area.Name.Length} letters fits its row");

            // The files of the map are still read: the press waits, says so, and the map opens by itself.
            var reading = new TaskCompletionSource<AreaWorldMapDataLoad>();
            (_worldMapData, _worldMapDataTask) = (null, reading.Task);
            // frames: one press for each page at most, not a wait
            for (var i = 0; i < PadTabs.Length && !Told().StartsWith("Map", StringComparison.Ordinal); i++) await Press(PadPageShown() is null ? JoyButton.Back : JoyButton.RightShoulder);
            Require(!WorldMapOpen && Told().Contains("still being read", StringComparison.Ordinal), $"the reading of the map is told: '{Told()}' {_worldMapStatus}");
            reading.SetResult(loaded);
            for (long until = 0; !WorldMapOpen && SmokeWaiting(ref until);) await Pass();
            await Frames(2);
            Require(OnMap(), "the map opened by itself: " + StackText());
            await Press(JoyButton.B);

            foreach (var (mode, hd) in new[] { (RuleMode.Steamwoven, true), (RuleMode.Original, false), (RuleMode.Steamwoven, false), (RuleMode.Original, true) })
            {
                var look = $"{mode}, {(hd ? "HD" : "Original look")}";
                Require(session.SelectRules(mode) != GameSessionDisposition.Rejected, look + " chosen");
                _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd(); await Frames(3);
                _keptWorldRoute.Clear();
                await OpenMap();
                var map = _worldMap!;
                string[] places = [.. _pad.Layers.Top.Elements().Where(element => element.List == "land").Select(element => element.Text)];
                Require(places.Order().SequenceEqual(session.QueryKnownAreas().Where(a => a > 0 && a < data.TravelAreas.Count && data.TravelAreas[a].Location != default).Select(a => data.Areas.Areas[a].Name).Order()), $"{look}: the list names the {session.QueryKnownAreas().Count} known places alone: {places.Length}");
                Require(LandDrawn(), $"{look}: the original's map is drawn by the pad's page");
                await Focus($"place {near[0]}"); await Press(JoyButton.A);
                await Focus($"place {near[1]}"); await Press(JoyButton.A);
                Require(map.Waypoints.Count == 2 && _pad.Canvas!.Marks.Any(mark => mark.Text.StartsWith("2 of 30", StringComparison.Ordinal)) && _pad.Canvas.Marks.Any(mark => mark.Text.Contains($" {map.Estimate().Hours} hour", StringComparison.Ordinal)),
                    $"{look}: two points and their hours stand there: {map.Waypoints.Count} '{Told()}'");
                // The same clicks of the mouse.
                var byPad = map.Waypoints.ToArray();
                await Mouse();
                Require(_pad.Canvas is not { Visible: true } && WorldMapOpen && !_worldMapPanel!.ArtView.StandsBack && map.Waypoints.SequenceEqual(byPad), $"{look}: with the mouse the original's window stands there with the same way");
                Require(map.Clear(), "the way is cleared");
                foreach (var area in near) WorldMapWaypoint(() => map.AddWaypoint(WorldTravelGeometry.Pixel(data.TravelAreas[area].Location, data.Width)), "smoke");
                Require(map.Waypoints.SequenceEqual(byPad), $"{look}: a click on each place gives the same points");
                await Press(JoyButton.LeftStick);
                Require(_pad.Canvas is { Visible: true } && LandDrawn(), $"{look}: with the pad its page is back");
                // The first point is taken back, then the cursor sets a free one and takes it back.
                await Focus("point 1"); await Press(JoyButton.A);
                Require(map.Waypoints.Count == 1 && map.Waypoints[0].Pixel == byPad[1].Pixel, $"{look}: the chosen point is gone");
                await Focus($"place {near[0]}"); await Press(JoyButton.X); await Press(JoyButton.DpadLeft);
                Require(_pad.Layers.Top is PadMapCursor { At: not null }, $"{look}: the cursor is free");
                var at = ((PadMapCursor)_pad.Layers.Top).At!.Value;
                await Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = -1, Device = pad }); await Frames(5);
                await Send(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = 0, Device = pad });
                Require(((PadMapCursor)_pad.Layers.Top).At!.Value.X < at.X, $"{look}: the stick moves the cursor");
                await Press(JoyButton.B);
                Require(_pad.Layers.Top is PadLandMapPage && WorldMapOpen, $"{look}: B leads from the cursor to the list");
                // Here is no town, and its part says so.
                foreach (var pulled in new[] { 1, 0 }) await Send(new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = pulled, Device = pad });
                Require(_pad.Canvas!.Marks.Any(mark => mark.Text == "There is no map of a town here") && _worldMapPanel!.ArtView.Kind == AreaWorldMapKind.Map, $"{look}: the part of the town says that there is none: '{Told()}'");
                await Press(JoyButton.B);
                Require(PadWorldShown(), $"{look}: and from the list to the world: {StackText()}");
            }
            Require(session.SelectRules(RuleMode.Steamwoven) != GameSessionDisposition.Rejected, "Steamwoven chosen");
            _keptWorldRoute.Clear();

            if (System.Environment.GetEnvironmentVariable("ARC_PAD_MAP_CAPTURE") is { Length: > 0 } prefix) await PadMapCapturesAsync(prefix, near, Require, Frames, Press, Mouse, OpenMap, Focus);

            // An encounter on the way: the first hour of the journey brings it.
            var slot = data.Encounters.Tables.SelectMany(rows => rows).SelectMany(row => row.Groups)
                .FirstOrDefault(group => CreatedObjectRows.Critter(read, group.Prototype, SessionCreatedObject.CritterPrefix + "1", CurrentAreaMap, 0, 0).Row is not null);
            Require(slot.Prototype != 0, "the module's tables name a critter that reads");
            var circle = $"{PcCell().X}, {PcCell().Y}, 4000, ";
            var tables = EncounterTables.Parse([(EncounterTables.FrequencyBase, circle + "100"), (EncounterTables.PowerBase, circle + "easy"), (EncounterTables.OverrideBase, circle + "0"),
                (EncounterTables.TableCountLine, "0"), (EncounterTables.TableBase, $"100, First:{slot.BasicNumber}, 1-1")]);
            Require(tables.Status == EncounterTablesStatus.Loaded, "the invented tables read: " + tables.Detail);
            (_aiForSmoke, _encountersForSmoke, _encounterHost) = (true, true, (data, new AreaEncounterHost(tables, EncounterSiteNow)));
            for (long until = 0; (AreaAiHostNow() is null || session.QueryRandomEncounterDeadlines().Count == 0) && SmokeWaiting(ref until);) await Pass();
            await OpenMap();
            await Focus($"place {near[1]}"); await Press(JoyButton.A);
            var jump = session.QueryRandomEncounterDeadlines().Single() - WorldJourney.MsPerSector / 2 - session.QueryClockSnapshot().GameTimestampMs;
            if (jump > 0) Require(session.JumpClocks(session.QueryClockSnapshot().Token, jump).Disposition != Arcanum.Simulation.Clock.ClockMutationDisposition.Rejected, "the clock stands before the encounter");
            var fired = EncountersFiredForSelfTest;
            await Press(JoyButton.Y);
            Require(_worldMap is { Travelling: true }, "Y travels: " + Told());
            for (long until = 0; EncountersFiredForSelfTest == fired && WorldMapOpen && SmokeWaiting(ref until);) await Pass(WorldJourney.StepRealMs);
            Require(EncountersFiredForSelfTest == fired + 1 && LastEncounterNoticeForSelfTest is { Outcome: SessionEncounterOutcome.Fired }, $"an encounter cut the journey: {LastEncounterNoticeForSelfTest?.Outcome}");
            made.AddRange(LastEncounterNoticeForSelfTest!.Made.Select(critter => critter.Entity));
            await Landed("encounter");
            // Now the game refuses the map, in its own words.
            // frames: one press for each page at most, not a wait
            for (var i = 0; i < PadTabs.Length && !Told().StartsWith("Map", StringComparison.Ordinal); i++) await Press(PadPageShown() is null ? JoyButton.Back : JoyButton.RightShoulder);
            Require(!WorldMapOpen && _worldMapArtTask!.Result.Refusal(AreaWorldMapMessages.AfterEncounter) is { } words && Told().StartsWith("Map: " + words.Title, StringComparison.Ordinal), $"after the encounter the map refuses: '{Told()}'");
            if (PadPageShown() is not null) await Press(JoyButton.Back);
            DestroyMade(); _encounterHost = null; _encountersForSmoke = false;
            await Pass(WorldMapEncounterLockMs + 1);

            // The way outlived the encounter. B stops the journey where the hero stands, and the next one arrives.
            await OpenMap();
            Require(_worldMap is { Travelling: false, Waypoints.Count: 1 }, $"the way outlived the encounter: {_worldMap!.Waypoints.Count}");
            await Press(JoyButton.Y);
            for (long until = 0; _worldMap is { Travelling: true, Steps: < 3 } && SmokeWaiting(ref until);) await Pass(WorldJourney.StepRealMs);
            Require(_worldMap is { Travelling: true } && _pad.Layers.Prompts(GlyphFamily.Xbox).Single() is { Sign: "B", Text: "Stop here" }, "on the way only the stop is offered");
            var stop = WorldTravelGeometry.Location(_worldMap.Position, data.Width);
            await Press(JoyButton.B);
            await Landed("stop");
            Require(Math.Max(Math.Abs(PcCell().X - stop.X), Math.Abs(PcCell().Y - stop.Y)) <= 64, $"B stopped the journey where the hero stood: {PcCell()} for {stop}");
            await OpenMap();
            _worldMap!.Clear();
            await Focus($"place {near[1]}"); await Press(JoyButton.A); await Press(JoyButton.Y);
            Require(_worldMap is { Travelling: true }, "the journey goes on: " + Told());
            await Landed("arrival");
            var goal = data.TravelAreas[near[1]].Location;
            Require(Math.Max(Math.Abs(PcCell().X - goal.X), Math.Abs(PcCell().Y - goal.Y)) <= 64, $"the hero arrived at the place: {PcCell()} for {goal}");

            // The map of a teleport spell.
            CastTeleportationForSmoke(Require);
            await Frames(3);
            Require(OnMap() && _pad.Layers.Prompts(GlyphFamily.Xbox).Select(prompt => prompt.Text).SequenceEqual(["Teleport here", "Back"]), "the map of the spell asks for a place: " + string.Join(",", _pad.Layers.Prompts(GlyphFamily.Xbox).Select(prompt => prompt.Line)));
            await Focus($"place {near[0]}"); await Press(JoyButton.A);
            Require(!WorldMapOpen, "the spell takes the hero there: " + Told());
            await Landed("teleport");
            goal = data.TravelAreas[near[0]].Location;
            Require(Math.Max(Math.Abs(PcCell().X - goal.X), Math.Abs(PcCell().Y - goal.Y)) <= 64, $"the hero stands at the place: {PcCell()} for {goal}");
            GD.Print($"native-smoke pad-map PASS places={session.QueryKnownAreas().Count} by={near[0]},{near[1]}");
        }
        finally
        {
            if (WorldMapOpen) EndWorldMap();
            DestroyMade(); _keptWorldRoute.Clear();
            (_worldMapData, _worldMapDataTask) = (loaded, null);
            (_gameSettings, _worldFocused, _worldFocusSimulationForSelfTest, _gameBarForSelfTest, _aiForSmoke, _encounterHost, _encountersForSmoke) = (settings, focused, simulated, bars, ai, encounters, false);
            session.SelectRules(rules); SyncInterfaceHd();
            ReleaseSimulatedPadForSelfTest(); ResetControllersForSelfTest();
            await Frames(1);
        }
    }

    // The page at the sizes of the handhelds, over the whole window: the list with a way, the cursor, the journey, and the original's window for comparison.
    private async Task PadMapCapturesAsync(string prefix, IReadOnlyList<int> near, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> mouse, Func<Task> open, Func<string, Task> focus)
    {
        var (panel, settings, suspended, window, hud) = (_gameBarPanel!, _gameSettings, SteamwovenHud.Suspended, GetWindow(), _hud?.Visible ?? false);
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        if (_hud is not null) _hud.Visible = false;
        try
        {
            foreach (var size in new[] { new Vector2I(1920, 1080), new Vector2I(1280, 800) })
                foreach (var hd in new[] { true, false })
                {
                    // With HD off the pad has the whole window too, not the 4:3 picture that call would ask for.
                    await HdScreenAsync(panel, frames, require, size, HdScreen.Full);
                    if (!hd) { _gameSettings = _gameSettings with { HdInterface = false }; SyncInterfaceHd(); await frames(3); }
                    async Task Save(string part)
                    {
                        await frames(4);
                        for (long until = 0; InterfaceHd.DirectPending > 0 && SmokeWaiting(ref until);) await frames(1);
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        var path = System.IO.Path.GetFullPath($"{prefix}-{size.X}x{size.Y}-{(hd ? "hd" : "original")}-{part}.png");
                        require(image.SavePng(path) == Error.Ok, "saved " + path);
                        GD.Print("pad-map capture " + path);
                    }
                    await press(JoyButton.Misc1);
                    await open();
                    await Save("open");
                    foreach (var area in near) { await focus($"place {area}"); await press(JoyButton.A); }
                    await Save("way");
                    await press(JoyButton.X); await press(JoyButton.DpadLeft); await press(JoyButton.DpadUp);
                    await Save("cursor");
                    await press(JoyButton.B);
                    await mouse(); await Save("mouse");
                    await press(JoyButton.LeftStick);
                    _worldMap!.Clear();
                    await press(JoyButton.B);
                }
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hud;
            await RestoreHdScreenAsync(panel, frames, settings, suspended, mode, aspect, content, factor);
        }
    }
}
