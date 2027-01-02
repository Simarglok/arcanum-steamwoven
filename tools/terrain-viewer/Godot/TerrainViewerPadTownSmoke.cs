using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The native stage "pad-town" (only when named, with a hero, in a sector of the start map with a town map): the map of the town and the notes with a simulated pad, in both rule modes with HD on and off. The list holds the hero
    /// and the notes, the cursor sets a point where a click of the mouse sets the same, a point without a way is refused in the game's words, a note is written, read, changed and removed on both maps and kept by the session, and Y
    /// walks the way. ARC_PAD_TOWN_CAPTURE=PREFIX (with a window) saves the pictures at 1920 x 1080 and 1280 x 800.
    /// </summary>
    private async Task RunPadTownStageAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("pad-town smoke FAIL: " + why);
            throw new InvalidOperationException("PAD_TOWN_SMOKE_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null) { GD.Print($"native-smoke pad-town NONE map={_readyMapName} (needs --hero)"); return; }
        for (long until = 0; (_worldMapData is null || _worldMapArtTask is { IsCompleted: false } || AdoptTownMapSource() is null) && SmokeWaiting(ref until);) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); AdoptWorldMapData(); }
        if (PcTownMapNumber() is not (> 0 and var number) || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid) { GD.Print($"native-smoke pad-town NONE map={_readyMapName} (needs a sector with a town map)"); return; }

        var (settings, focused, simulated, bars, rules, start) = (_gameSettings, _worldFocused, _worldFocusSimulationForSelfTest, _gameBarForSelfTest, session.Rules.Mode, PcCell());
        var clock = 9000.0;
        const int pad = SimulatedPadId;
        async Task Frames(int count) { for (var i = 0; i < count; i++) { clock += .02; await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); } }
        async Task Send(InputEvent input) { GetViewport().PushInput(input); clock += .3; await Frames(2); }
        async Task Press(JoyButton button)
        {
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = true, Device = pad });
            await Send(new InputEventJoypadButton { ButtonIndex = button, Pressed = false, Device = pad });
        }
        async Task Part()
        {
            await Send(new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = 1, Device = pad });
            await Send(new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = 0, Device = pad });
        }
        Task Mouse() { clock += 2.5; return Send(new InputEventMouseMotion { Position = new(400, 300), GlobalPosition = new(400, 300), Relative = new(40, 0) }); }
        bool OnTown() => _pad.Layers.Layers[0] is PadTownMapPage && WorldMapOpen;
        string Told() => _pad.Layers.Notice!() ?? string.Empty;
        AreaWorldMapArtView View() => _worldMapPanel!.ArtView;
        async Task OpenTown()
        {
            if (PadPageShown() is null) await Press(JoyButton.Back);
            // frames: one press for each page at most, not a wait
            for (var i = 0; i < PadTabs.Length && !WorldMapOpen; i++) await Press(JoyButton.RightShoulder);
            Require(OnTown() && _pad.Canvas is { Visible: true }, $"the map of the town is the pad's own page: {StackText()} '{Told()}' {_worldMapStatus}");
        }
        async Task Focus(string id) { _pad.Layers.SetFocus(id); await Frames(2); Require(_pad.Layers.Focus == id, $"the focus is on {id}: {_pad.Layers.Focus}"); }
        async Task Type(string text)
        {
            Require(_pad.Layers.Top is PadTypingPage && View().EditingNote, "the letters ask for the note: " + _pad.Layers.Top.Layer.Id + " " + Told());
            foreach (var letter in text)
            {
                var key = _pad.Layers.Top.Elements().FirstOrDefault(element => string.Equals(element.Text, letter.ToString(), StringComparison.OrdinalIgnoreCase));
                Require(key is not null, $"there is a key for '{letter}'");
                await Focus(key!.Id); await Press(JoyButton.A);
            }
            await Focus(PadTypingPage.Done); await Press(JoyButton.A);
            Require(_pad.Layers.Top is PadMapCursor && !View().EditingNote && !View().QuillActive, "Done leads back to the cursor, and the quill is gone: " + _pad.Layers.Top.Layer.Id);
        }
        // From the hero by steps of the D-pad, five pixels of the town each.
        async Task Step(int x, int y)
        {
            for (var i = 0; i < Math.Abs(x); i++) await Press(x < 0 ? JoyButton.DpadLeft : JoyButton.DpadRight);
            for (var i = 0; i < Math.Abs(y); i++) await Press(y < 0 ? JoyButton.DpadUp : JoyButton.DpadDown);
        }
        async Task NoteRound(string look, Func<IReadOnlyList<string>> kept)
        {
            var before = kept().Count;
            if (session.Rules.Interface.MapQuillUnreachable)
            {
                await Press(JoyButton.RightStick);
                Require(kept().Count == before && _pad.Layers.Top is PadMapCursor && !View().EditingNote && !View().QuillActive && !_pad.Layers.Top.Can("note", null), $"{look}: R3 writes no note: {_pad.Layers.Top.Layer.Id}");
                return;
            }
            await Press(JoyButton.RightStick); await Type("mill");
            Require(kept().Count == before + 1 && kept()[^1] == "Mill", $"{look}: the session keeps the note: {string.Join(", ", kept())}");
            Require(_pad.Canvas!.Marks.Any(mark => mark.Text == "Mill"), $"{look}: the note under the cursor is read");
            await Press(JoyButton.RightStick); await Press(JoyButton.A); await Type("s");
            Require(kept().Count == before + 1 && kept()[^1] == "Mills", $"{look}: the text is changed: {kept()[^1]}");
            await Press(JoyButton.RightStick); await Press(JoyButton.DpadDown); await Press(JoyButton.A);
            Require(kept().Count == before && _pad.Layers.Top is PadMapCursor, $"{look}: the note is removed: {string.Join(", ", kept())}");
        }
        try
        {
            ResetControllersForSelfTest();
            (_controllerClockForSelfTest, _worldFocusSimulationForSelfTest, _worldFocused, _gameBarForSelfTest) = (() => clock, true, true, true);
            SelectSimulatedPadForSelfTest();
            _gameSettings = settings with { Control = ControlChoice.Gamepad, PadPreferences = PadLookForCaptures(PadPreferences.Default) }; ConfigureControllers();
            for (long until = 0; _gameBarPanel is not { Visible: true } && SmokeWaiting(ref until);) await Frames(1);
            // Standing where he stands, the hero is on the stage's own clock.
            AreaSmokePlace(new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart), grid.State.CommittedCell);
            await Press(JoyButton.LeftStick);

            // A thing of the town far from the hero, as its hover would mark it: no way leads so far in one stretch.
            var plan = AdoptTownMapSource()!.Prepare(number)!;
            var notes = new AreaTownNotes();
            var (far, found) = ((X: start.X, Y: start.Y), false);
            foreach (var by in new[] { 40, -40, 60, -60 })
                if (!found && notes.AddForObject(plan.Info, start.X + by, start.Y, "Far Sign")) (far, found) = ((start.X + by, start.Y), true);
            Require(found && RecordTownNotes(session, number, notes), "a far thing marked the map");

            var walked = 0;
            foreach (var (mode, hd) in new[] { (RuleMode.Steamwoven, true), (RuleMode.Original, false), (RuleMode.Steamwoven, false), (RuleMode.Original, true) })
            {
                var look = $"{mode}, {(hd ? "HD" : "Original look")}";
                Require(session.SelectRules(mode) != GameSessionDisposition.Rejected, look + " chosen");
                _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd(); await Frames(3);
                _townWaypoints.Clear();
                await OpenTown();
                var texts = _pad.Layers.Top.Elements().Where(element => element.List == "town").Select(element => element.Text).ToArray();
                Require(texts.SequenceEqual(["Where you stand", "Far Sign"]), $"{look}: the list holds the hero and the note: {string.Join(", ", texts)}");
                Require(_pad.Canvas!.Marks.Any(mark => mark.Kind == PadMarkKind.Land && mark.Source.Width == PadLandMapPage.Picture.Width / PadTownMapPage.Scale) && View() is { StandsBack: true } && View().TownTextureList().Count > 0, $"{look}: the town is drawn by the pad's page");

                await Focus("note 200"); await Press(JoyButton.A);
                Require(_townWaypoints.Count == 0 && _worldMapArtTask!.Result.Refusal(AreaWorldMapMessages.Of(AreaTownWaypointRefusal.Blocked)) is { } words && Told() == words.Title, $"{look}: no way leads so far, in the game's words: '{Told()}'");
                await Press(JoyButton.RightStick);
                Require(Told() == "This note cannot be edited." == (mode == RuleMode.Steamwoven) && !View().EditingNote && !View().QuillActive, $"{look}: the game keeps the note of a thing, and says so where there is a quill: '{Told()}'");

                // A place near the hero that a way leads to; the picture of a tile is twenty pixels wide and ten high.
                var (hero, here) = (View().TownParty, PcCell());
                var near = (from x in Enumerable.Range(-14, 29) from y in Enumerable.Range(-10, 21) where Math.Abs(x) + Math.Abs(y) is > 7 and < 16
                    let tile = AreaTownMapLayout.ToLocation(plan.Info, hero.X + 5 * x, hero.Y + 5 * y) where TownPathExists((here.X, here.Y), tile) orderby Math.Abs(x) + Math.Abs(y) select (X: x, Y: y, Tile: tile)).FirstOrDefault();
                Require(near.Tile != default, $"{look}: a way leads to a place near the hero");
                await Focus(PadTownMapPage.Here); await Press(JoyButton.X); await Step(near.X, near.Y); await Press(JoyButton.A);
                Require(_townWaypoints.Count == 1 && _townWaypoints.Items[0].Location == near.Tile && _pad.Canvas!.Marks.Any(mark => mark.Text.StartsWith("1 of 6", StringComparison.Ordinal)), $"{look}: the cursor set the point: {_townWaypoints.Count} '{Told()}'");
                var byPad = _townWaypoints.Items[0];
                await NoteRound(look + ", town", () => [.. session.QueryTownNotes(number)?.Notes.Select(note => note.Text) ?? []]);

                // The same click of the mouse, which finds the same way and can press at once.
                await Mouse();
                Require(_pad.Canvas is not { Visible: true } && WorldMapOpen && !View().StandsBack && View().Kind == AreaWorldMapKind.Town && _townWaypoints.Count == 1, $"{look}: with the mouse the original's window stands there with the same way");
                View().RemoveTownPoint(0); View().Centre();
                var at = new Vector2(AreaWorldMapArtLayout.View.X + byPad.Pixel.X - View().TownOffset.X, AreaWorldMapArtLayout.View.Y + byPad.Pixel.Y - View().TownOffset.Y);
                foreach (var pressed in new[] { true, false }) View().LeftForSelfTest(at, pressed);
                Require(_townWaypoints.Count == 1 && _townWaypoints.Items[0] == byPad, $"{look}: a click there gives the same point: {string.Join(", ", _townWaypoints.Items)} for {byPad}");
                await Press(JoyButton.LeftStick);
                Require(_pad.Canvas is { Visible: true } && View().StandsBack && _pad.Layers.Top is PadTownMapPage or PadMapCursor, $"{look}: with the pad its page is back");
                if (_pad.Layers.Top is PadMapCursor) await Press(JoyButton.B);

                // The land is the other part, with notes of its own; no journey starts from a town.
                await Part();
                Require(_pad.Layers.Top is PadLandMapPage && View().Kind == AreaWorldMapKind.Map, $"{look}: RT leads to the land: {_pad.Layers.Top.Layer.Id}");
                await Press(JoyButton.X); await Press(JoyButton.DpadUp);
                await NoteRound(look + ", land", () => [.. session.QueryMapNotes(SessionStoryLimits.MapNoteView)?.Notes.Select(note => note.Text) ?? []]);
                await Press(JoyButton.B); await Part();
                Require(OnTown() && _townWaypoints.Count == 1, $"{look}: and back to the town with its way");

                await Press(JoyButton.Y);
                Require(!WorldMapOpen && View() is { PictureChanged: null, _town: null }, $"{look}: Y closes the map, which then holds no town: '{Told()}'");
                // frames: each is a twentieth of a second on the stage's own clock, and a way of a few tiles needs far fewer
                for (var i = 0; i < 400 && ((PcCell().X, PcCell().Y) != near.Tile || HeroWalking); i++) { TickAreaClock(_talkSmokeHostMs += 100); AreaSmokeFrame(); }
                await Frames(3);
                Require((PcCell().X, PcCell().Y) == near.Tile, $"{look}: the hero walked the way: {PcCell()} for {near.Tile}, walking {HeroWalking}, gate {_worldGate.IsOpen}, {AreaSmokeGateWhy()}");
                walked++;
                Require(PadWorldShown(), $"{look}: the pad is in the world: {StackText()}");
            }
            Require(session.SelectRules(RuleMode.Steamwoven) != GameSessionDisposition.Rejected, "Steamwoven chosen");

            if (System.Environment.GetEnvironmentVariable("ARC_PAD_TOWN_CAPTURE") is { Length: > 0 } prefix) await PadTownCapturesAsync(prefix, number, Require, Frames, Press, Part, Mouse, OpenTown, Focus);
            GD.Print($"native-smoke pad-town PASS town={number} \"{plan.Entry.Name}\" picture={plan.PictureWidth}x{plan.PictureHeight} walked={walked}");
        }
        finally
        {
            if (WorldMapOpen) EndWorldMap();
            _townWaypoints.Clear();
            (_gameSettings, _worldFocused, _worldFocusSimulationForSelfTest, _gameBarForSelfTest) = (settings, focused, simulated, bars);
            session.SelectRules(rules); SyncInterfaceHd();
            ReleaseSimulatedPadForSelfTest(); ResetControllersForSelfTest();
            await Frames(1);
        }
    }

    // The page at the sizes of the handhelds: the list, a way with notes, the cursor over a note, its menu, the land, and the original's window for comparison.
    private async Task PadTownCapturesAsync(string prefix, int number, Action<bool, string> require, Func<int, Task> frames, Func<JoyButton, Task> press, Func<Task> part, Func<Task> mouse, Func<Task> open, Func<string, Task> focus)
    {
        var (panel, settings, suspended, window, hud) = (_gameBarPanel!, _gameSettings, SteamwovenHud.Suspended, GetWindow(), _hud?.Visible ?? false);
        var (mode, aspect, content, factor) = (window.ContentScaleMode, window.ContentScaleAspect, window.ContentScaleSize, window.ContentScaleFactor);
        if (_hud is not null) _hud.Visible = false;
        try
        {
            var plan = AdoptTownMapSource()!.Prepare(number)!;
            var (x, y) = AreaTownMapLayout.ToPixel(plan.Info, PcCell().X, PcCell().Y);
            var notes = new AreaTownNotes();
            notes.AddByQuill(x - 90, y + 50, "The smith owes me forty coins, ask him in the evening", 0);
            notes.AddForObject(plan.Info, PcCell().X + 14, PcCell().Y - 3, "General Store");
            notes.AddForObject(plan.Info, PcCell().X - 16, PcCell().Y - 6, "Inn");
            require(RecordTownNotes(_areaSession!, number, notes), "the notes of the pictures");
            foreach (var size in new[] { new Vector2I(1920, 1080), new Vector2I(1280, 800) })
                foreach (var hd in new[] { true, false })
                {
                    await HdScreenAsync(panel, frames, require, size, HdScreen.Full);
                    if (!hd) { _gameSettings = _gameSettings with { HdInterface = false }; SyncInterfaceHd(); await frames(3); }
                    async Task Save(string name)
                    {
                        await frames(4);
                        for (long until = 0; InterfaceHd.DirectPending > 0 && SmokeWaiting(ref until);) await frames(1);
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        var path = System.IO.Path.GetFullPath($"{prefix}-{size.X}x{size.Y}-{(hd ? "hd" : "original")}-{name}.png");
                        require(image.SavePng(path) == Error.Ok, "saved " + path);
                        GD.Print("pad-town capture " + path);
                    }
                    _townWaypoints.Clear();
                    await press(JoyButton.LeftStick);
                    await open();
                    await Save("open");
                    // Points the game takes without asking for a way, for the picture alone.
                    foreach (var (dx, dy) in new[] { (-60, 40), (10, 90), (120, 60) }) _townWaypoints.Add((x + dx, y + dy), (x + dx, y + dy), (0, 0), (_, _) => true);
                    await focus("note 200"); await Save("way");
                    await press(JoyButton.X); await Save("cursor");
                    require(_areaSession!.SelectRules(RuleMode.Original) != GameSessionDisposition.Rejected, "Original chosen"); await Save("cursor-original-rules");
                    require(_areaSession.SelectRules(RuleMode.Steamwoven) != GameSessionDisposition.Rejected, "Steamwoven chosen");
                    await press(JoyButton.RightStick); await Save("menu");
                    await press(JoyButton.B); await press(JoyButton.B);
                    await mouse(); await Save("mouse");
                    await press(JoyButton.LeftStick); await part(); await Save("land");
                    await press(JoyButton.B);
                }
        }
        finally
        {
            _townWaypoints.Clear();
            if (_hud is not null) _hud.Visible = hud;
            await RestoreHdScreenAsync(panel, frames, settings, suspended, mode, aspect, content, factor);
        }
    }
}
