using Arcanum.Data.Traversal;
using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaQuickSave.cs; the game names none of them.
public partial class ViewerToolsApp
{
    // Native observation (ARC-WORLD-011), run after the transition smoke with the exterior published: F7 through the
    // production key route saves next to the entrance; the entrance takes the actor into the cave; F8 brings the actor
    // back to the saved cell on the exterior under a new session. F7 under the palette writes nothing; a damaged slot
    // makes F8 fail and keeps the running session and map. Uses a temporary slot, never the player's quick save.
    private async Task RunAreaQuickSaveSmokeAsync()
    {
        var directory = System.IO.Directory.CreateTempSubdirectory("arc-world-011-").FullName;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        var messageShift = _messageClockShiftForSelfTest;
        _worldFocusSimulationForSelfTest = true;
        _saveLibraryForSelfTest = new(directory);
        try
        {
            static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-WORLD-011 quick save smoke: " + why); }
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            var (_, trigger) = _areaTransitions!.Triggers().Single();
            var exterior = _areaTransitions.Current;
            Require(exterior.RuntimeMap == 1, "the exterior is published first");
            var savedCell = UseCell(exterior, new(trigger.WorldX!.Value, trigger.WorldY!.Value));
            AreaSmokePlace(exterior, savedCell);
            // ARC-DEV-168 (B34): the message window starts empty and quiet, so F7's notes can be drawn.
            var messages = SaveMessageTexts();
            ClearLevelMessages(); _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
            // ARC-UI-1542 (ledger GB13): the top strip's lit buttons and the Map button's face are part of the save. A quest accepted lights the Logbook
            // button (the production route: the stamp of the session's logbook), the Map face is turned to the other one, then F7 saves.
            var lightQuest = Enumerable.Range(1000, 40).First(number => _areaSession!.QueryQuest(number) is null);
            var faceBefore = _gameBar.Lights.MapMode; var litBefore = _gameBar.Lights.LitMask;
            var savedFace = faceBefore == AreaLightSlot.TownMap ? AreaLightSlot.WorldMap : AreaLightSlot.TownMap;
            _gameBar.Lights.SetMapMode(savedFace);
            var lightSession = _areaSession!; RecordBarLights(lightSession);
            Require(lightSession.SetQuestState(lightSession.Version, lightQuest, SessionQuestState.Accepted).Disposition == GameSessionDisposition.Changed, "a quest was accepted");
            for (var frame = 0; frame < 3; frame++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            // Earlier steps of the smoke may have lit other buttons: the save holds whatever is lit, with the Logbook added.
            var savedMask = _gameBar.Lights.LitMask;
            Require(_gameBar.Lights.IsLit(AreaLightSlot.Logbook) && _gameBar.Lights.MapMode == savedFace && savedMask == (litBefore | 1 << (int)AreaLightSlot.Logbook),
                $"the quest lit the Logbook button: before {litBefore}, now {savedMask}");
            Require(_areaSession!.QueryBarLights() == new SessionBarLightsState(savedMask, (int)savedFace), "the session holds the lit state for the save: " + _areaSession.QueryBarLights());
            // ARC-MAGIC-5785: the spell pane's chosen college is part of the save; another is chosen before the load.
            var collegeBefore = _spellCollege; const int savedCollege = 5, otherCollege = 9;
            _spellCollege = savedCollege;
            QuickKey(Key.F7);
            Require(_areaSession!.QuerySpellCollege() == savedCollege, "the session holds the chosen college for the save: " + _areaSession.QuerySpellCollege());
            _spellCollege = otherCollege;
            var slot = _saveLibraryForSelfTest.AutoSlot;
            Require(slot.Exists && _quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) == true, "F7 saved: " + _quickSaveStatus);
            Require(_messageLog.Count == 0 && _messageLog.Shown is { Kind: AreaMessageKind.Hover } saved && saved.Title == messages.Text(AreaSaveMessages.SaveCompleted),
                "F7 ends with the completion note, which is not stored: " + _messageLog.Shown?.Title);
            // ARC-UI-010: the auto-save carries its details (the original's "Auto-Save" description, the place) for the save list.
            Require(_saveLibraryForSelfTest.List().Entries is [{ IsAuto: true, Details: GameSaveDetails.Present, Summary.Location: "Crash Site" } auto]
                && auto.DisplayDescription == GameSaveLibrary.AutoDescription, "the auto-save has its details");
            var savedWorld = exterior.Chart.ToWorld(savedCell);
            Require(_areaSession!.QueryActor() is { } placed && placed.Map.RuntimeMap == 1 && placed.Cell == new CellCoord((int)savedWorld.X, (int)savedWorld.Y), "the session holds the saved cell");
            var savedBytes = System.IO.File.ReadAllBytes(slot.Path);
            // ARC-UI-004: the items the PC took before the save come back with it (the seeds are attached again).
            var savedItems = _areaSession.QueryPcInventory().ToArray();

            // Under the palette F7 is ignored and the slot is unchanged.
            ToggleWorldSettings();
            Require(WorldModal, "palette opened");
            QuickKey(Key.F7);
            ToggleWorldSettings();
            Require(!WorldModal && _quickSaveStatus?.Contains("ignored", StringComparison.Ordinal) == true, "F7 ignored under the palette: " + _quickSaveStatus);
            Require(System.IO.File.ReadAllBytes(slot.Path).AsSpan().SequenceEqual(savedBytes), "the palette F7 wrote nothing");

            await UseNextToTriggerAsync(79);
            Require(_areaTransitions.CurrentMap == 79 && InCave, "the entrance took the actor into the cave");
            RequireViewRests("the cave entrance");
            var caveSession = _areaSession;
            for (var i = 0; i < 3; i++) AreaSmokeFrame();
            Require(_spellCollege == otherCollege, "a map change keeps the chosen college: " + _spellCollege);
            // ARC-UI-1504: the load of the shown map (a cave to its exterior is one map's load) shows the screen first and runs on a later frame.
            var retired = SceneBefore("quick-load", map: false, session: true); // for the leak guard below; the cave and its exterior are one loaded map, which stays
            DeferredQuickLoadForSelfTest(Require, "F8 from the cave");
            Require(_quickSaveStatus?.StartsWith("F8 quick loaded", StringComparison.Ordinal) == true, "F8 loaded: " + _quickSaveStatus);
            Require(!ReferenceEquals(caveSession, _areaSession) && _areaTransitions.CurrentMap == 1 && !InCave && ReferenceEquals(_readyArea, _exteriorArea),
                "F8 restored the exterior under a new session");
            RequireViewRests("a quick load");
            // ARC-DEV-168 (B35): the load's result is the window's one stored entry (the replaced session's went with it); the completion note
            // that follows it is held back by the 3 s rule.
            Require(_messageLog.Count == 1 && _messageLog.Shown is { Kind: AreaMessageKind.Message } loaded && loaded.Title == messages.Text(AreaSaveMessages.LoadDone),
                "F8 says the game loaded: " + _messageLog.Shown?.Title);
            var grid = (AreaGridSession)_worldActor.Session!;
            Require(grid.State.CommittedCell == savedCell && grid.State.Phase == MovementPhase.Settled, "the actor stands settled on the saved cell");
            Require(_areaSession!.QueryPcInventory().SequenceEqual(savedItems) && (_inventoryHost is null || _areaSession.QueryMapInventory(new(1)) is not null),
                "F8 restored the PC's items and re-attached the inventory seeds");
            for (var frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            }

            RequireRetired(retired);
            // ARC-UI-1542: the loaded session shows the Logbook button lit again and the saved Map face; the sector's answer holds no sway until it changes.
            Require(!ReferenceEquals(caveSession, _areaSession) && _areaSession!.QueryBarLights() is { } restoredLights && restoredLights.LitMask == savedMask && restoredLights.MapMode == (int)savedFace,
                "the loaded session holds the saved lights: " + _areaSession.QueryBarLights());
            Require(_gameBar.Lights.LitMask == savedMask && _gameBar.Lights.ArtOf(AreaBarButton.Logbook) == 560 && _gameBar.Lights.MapMode == savedFace,
                $"F8 brought back the lit buttons {savedMask} (the Logbook among them) and the Map face {savedFace}: lit {_gameBar.Lights.LitMask}, face {_gameBar.Lights.MapMode}");
            Require(_spellCollege == savedCollege && _areaSession!.QuerySpellCollege() == savedCollege, $"F8 chose the saved college {savedCollege} again: {_spellCollege}, session {_areaSession!.QuerySpellCollege()}");
            // The same load once more, at once: the frame that ends a deferred load is a world frame already, and the check is about what the first one finds.
            for (var i = 0; i < 3; i++) AreaSmokeFrame();
            var loadedOnce = _areaSession;
            QuickKey(Key.F8);
            Require(!ReferenceEquals(loadedOnce, _areaSession) && ReferenceEquals(_readyArea, _exteriorArea), "F8 loaded the shown map again: " + _quickSaveStatus);
            RequireShownCastRows("quick-load");
            _spellCollege = collegeBefore;
            _gameBar.Lights.Light(AreaLightSlot.Logbook, false, true); _gameBar.Lights.SetMapMode(faceBefore); RecordBarLights(_areaSession!); _gameBarPanel?.Render();

            // A damaged slot: F8 fails, the running session and map stay.
            System.IO.File.WriteAllText(slot.Path, "{\"format\":\"arcanum-steamwoven-session\",");
            var running = _areaSession; var revision = _areaSession!.Version.Revision;
            for (var i = 0; i < 3; i++) AreaSmokeFrame();
            DeferredQuickLoadForSelfTest(Require, "F8 with a damaged slot"); // ARC-UI-1504: the refusal clears the screen and keeps the game
            Require(_quickSaveStatus?.StartsWith("F8 quick load FAILED: the save file is damaged", StringComparison.Ordinal) == true, "damaged slot reported: " + _quickSaveStatus);
            // ARC-UI-4870: a save that does not read empties the history first, so only the failure line stays.
            Require(_messageLog.Count == 1 && _messageLog.Shown is { Kind: AreaMessageKind.Message } failedLoad && failedLoad.Title == messages.Text(AreaSaveMessages.LoadFailed),
                "F8 says the load failed: " + _messageLog.Shown?.Title);
            Require(ReferenceEquals(running, _areaSession) && _areaSession.Version.Revision == revision && _areaTransitions.CurrentMap == 1
                && ((AreaGridSession)_worldActor.Session!).State.CommittedCell == savedCell, "a failed load changed nothing");
            // ARC-DEV-168: with no save listed F8 stores no result (the original returns before its load function; only the notes are posted).
            System.IO.File.Delete(slot.Path);
            var lastEntry = _messageLog.Shown; var lastCount = _messageLog.Count; // ARC-UI-4870: a missing file keeps the log (the failed load above left one line)
            for (var i = 0; i < 3; i++) AreaSmokeFrame();
            QuickKey(Key.F8);
            Require(lastCount == 1 && _messageLog.Count == lastCount && ReferenceEquals(_messageLog.Shown, lastEntry), "F8 with no save stored no result: " + _messageLog.Shown?.Title + " " + _messageLog.Count);
            GD.Print("ARC-WORLD-011 native-smoke quicksave PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Saved = new { Map = 1, Cell = savedWorld }, SavedBytes = savedBytes.Length, PcItems = savedItems.Length, PaletteIgnored = true, LoadedFromCave = true,
                DamagedRefused = true, Messages = new { Saved = true, Loaded = true, Failed = true }, Session = _areaSession.Version.Revision }));
        }
        finally
        {
            if (WorldModal) ToggleWorldSettings();
            _saveLibraryForSelfTest = null; _quickKeys.Reset();
            ClearLevelMessages(); _messageClockShiftForSelfTest = messageShift;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            System.IO.Directory.Delete(directory, recursive: true);
        }
    }

    // ARC-UI-1504: F8 with the load screen on (an automated run loads at once otherwise). The key raises the screen over the game that still runs, one frame
    // draws it, the next runs the load and ends it; a refused load ends it too.
    private void DeferredQuickLoadForSelfTest(Action<bool, string> require, string what)
    {
        var before = _areaSession; var screens = _transitionLoads;
        _loadScreenDeferForSelfTest = true;
        try
        {
            QuickKey(Key.F8);
            require(_pendingLoad is not null && ReferenceEquals(before, _areaSession) && _transitionScreen.Loading && _transitionScreen.Alpha >= 1
                && _transitionScreen.Picture == AreaLoadPicture.FrozenWindow && _transitionLoads == screens + 1 && _transitionPanel is { Visible: true }, $"{what}: the load screen shows from the key, before the load runs: pending={_pendingLoad is not null} loads={_transitionLoads - screens}");
            AreaSmokeFrame();
            require(_pendingLoad is not null && ReferenceEquals(before, _areaSession) && _transitionScreen.Loading && _transitionPanel is { Visible: true },
                $"{what}: a frame was drawn with the screen before the session was adopted");
            AreaSmokeFrame();
            require(_pendingLoad is null && !_transitionScreen.Covering && _transitionPanel is { Visible: false } && _mapHandoff is null,
                $"{what}: the load ran and the screen went: shade={_transitionScreen.Shade} loading={_transitionScreen.Loading}");
            GD.Print($"ARC-UI-1504 {what}: load screen shown for {_transitionLoads - screens} load, ended with the load, session replaced={!ReferenceEquals(before, _areaSession)}");
        }
        finally { _loadScreenDeferForSelfTest = false; }
    }

    // One key press and release through the production keyboard route. ARC-DEV-1913: each event is disposed here, so no
    // garbage wrapper waits for the finalizer thread while the engine shuts down.
    private void QuickKey(Key key, bool ctrl = false)
    {
        using (var press = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true, CtrlPressed = ctrl }) InputWorld(press);
        using (var release = new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false, CtrlPressed = ctrl }) InputWorld(release);
    }
}
