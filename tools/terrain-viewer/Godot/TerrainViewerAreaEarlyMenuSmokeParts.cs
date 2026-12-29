using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaEarlyMenu.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>The smoke's check of the early menu (the <c>menu</c> stage, on the menu that opened over the start map's lazy load): it opened
    /// before the scene was published, the load began on the smoke's own press of the New Game window (ARC-DEV-387) and the menu attached to the
    /// scene; then the waiting is played again on the published scene, as it was while the scene loaded: Last Save with no save needs no scene
    /// (it is not held), a choice that needs the scene is held and the menu takes no other input, Escape takes it back, and the scene's attach
    /// runs a held choice (here the New Character window's Accept, which opens the character editor on the scene's draft). ARC-UI-2282: the New
    /// Character window itself opens at once, with no scene.</summary>
    private void EarlyMenuForSmoke(Action<bool, string> require, Action<int> choose)
    {
        require(_earlyMenuRecord is { Attached: true } record && record.OpenedMsec < record.AttachedMsec && !_menuAwaitsScene && record.Held is null,
            $"the menu opened before the scene was published and attached to it: {_earlyMenuRecord}");
        require(!_startLoadPending && _startLoadLazy, $"the lazy start's load began (pending {_startLoadPending}, lazy {_startLoadLazy})");
        var menu = _mainMenu!;
        var placeholder = _areaSession;
        // The waiting again: the scene stands, but the menu behaves as it did while the scene loaded.
        _menuAwaitsScene = true;
        choose(10); choose(52);
        require(_menuDeferred is null && !_menuLoadingSave && _sceneFlow is null && menu.Window == AreaMenuWindow.SinglePlayer && menu.Notice == "no save to continue from",
            $"Last Save with no save is not held (a save's load needs no start map): {_menuDeferred} {menu.Notice}");
        // ARC-UI-2282: New Character opens its window at once (it needs only the generic hero of the module); its Accept, which opens the editor on the scene's draft, is held.
        choose(50); choose(421);
        require(_menuDeferred is null && menu.Window == AreaMenuWindow.NewCharacter && menu.Creation is not null && string.IsNullOrEmpty(menu.Notice),
            $"New Character pressed while the scene loads opens its window at once: {_menuDeferred} {menu.Window} {menu.Notice}");
        MainMenuCommand(() => new(AreaMenuCommandKind.OpenCharacterEditor));
        require(_menuDeferred is { Kind: AreaMenuCommandKind.OpenCharacterEditor } && menu.Window == AreaMenuWindow.NewCharacter && menu.Notice?.Contains("still loading", StringComparison.Ordinal) == true,
            $"Accept pressed while the scene loads is held, with a note: {_menuDeferred} {menu.Notice}");
        MainMenuCommand(() => { menu.Back(); return AreaMenuCommand.Nothing; });
        require(menu.Window == AreaMenuWindow.NewCharacter && _menuDeferred is not null, "a held choice takes no other input (Back is ignored)");
        HandleMainMenuKey(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
        require(_menuDeferred is null && menu.Window == AreaMenuWindow.NewCharacter && menu.Notice is null, $"Escape took the held choice back: {_menuDeferred} {menu.Notice}");
        MainMenuCommand(() => { menu.Back(); return AreaMenuCommand.Nothing; });
        require(menu.Window == AreaMenuWindow.NewGame, "Back left the New Character window");
        // A held start of a new game: the browser works while the scene loads, its Start waits.
        choose(420);
        require(menu.Window == AreaMenuWindow.PickCharacter, "the pre-made browser opens while the scene loads");
        MainMenuCommand(() => menu.Start());
        require(_menuDeferred is { Kind: AreaMenuCommandKind.StartNewGame, Hero: 0 } && ReferenceEquals(placeholder, _areaSession) && MainMenuOpen,
            $"Start in the browser is held and starts nothing yet: {_menuDeferred}");
        HandleMainMenuKey(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
        require(_menuDeferred is null && menu.Window == AreaMenuWindow.PickCharacter, "Escape took the held start back and stayed in the browser");
        for (var back = 0; back < 3; back++) MainMenuCommand(() => { menu.Back(); return AreaMenuCommand.Nothing; });
        require(menu.Window == AreaMenuWindow.Main, "back at the main window");
        // The scene's attach runs a held choice: the New Character window's Accept opens the character editor on the scene's draft.
        choose(10); choose(50); choose(421);
        MainMenuCommand(() => new(AreaMenuCommandKind.OpenCharacterEditor));
        require(_menuDeferred is { Kind: AreaMenuCommandKind.OpenCharacterEditor } && menu.Window == AreaMenuWindow.NewCharacter, "Accept is held again");
        AttachEarlyMenuToScene();
        require(!_menuAwaitsScene && _menuDeferred is null && MainMenuOpen && ReferenceEquals(placeholder, _areaSession) && menu.Window == AreaMenuWindow.CharacterEditor,
            $"the attach ran the held Accept: {menu.Window} {menu.Notice}");
        for (var back = 0; back < 4; back++) MainMenuCommand(() => { menu.Back(); return AreaMenuCommand.Nothing; });
        require(menu.Window == AreaMenuWindow.Main, "back at the main window for the rest of the stage");
        GD.Print("ARC-DEV-381 native-smoke early-menu PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            OpenedMsec = _earlyMenuRecord!.OpenedMsec, AttachedMsec = _earlyMenuRecord.AttachedMsec }));
    }

    /// <summary>ARC-UI-3503: the load screen shows the saved game's loading line with its font.</summary>
    private bool SaveLoadingTextShown() => _transitionScreen.Picture == AreaLoadPicture.SavedGameText && _transitionPanel is { Visible: true, LoadingText: { Visible: true, HasFont: true } line }
        && line.Text == MainMenuTexts((_arguments ?? _launchArguments)!).Text(AreaMainMenuTexts.LoadingSaveGame);

    /// <summary>ARC-UI-3503 (the <c>menu</c> stage): a save chosen in the load window of the main menu, with a scene standing, loads while the window's
    /// frame stands on screen with the clock and no loading line; the frame goes with the screen once the save is in.</summary>
    private async Task ListLoadFromMenuForSmoke(Action<bool, string> require, Action<int> choose, AreaMainMenuTexts texts)
    {
        OpenMainMenu(texts);
        var before = _areaSession;
        _loadScreenDeferForSelfTest = true;
        try
        {
            choose(10); choose(51);
            require(SaveListOpen, "the load window opened over the main menu: " + _saveListStatus);
            InventoryKey(Key.Down);
            async Task Frames()
            {
                for (var i = 0; i < 2; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
            }
            await Frames();
            // The pointer rests on the confirm button, as a press leaves it: its hint stays on the frame that stands.
            var (_, confirmX, confirmY) = AreaSaveListArtLayout.Button(AreaSaveListArtButton.Confirm);
            var over = _saveListPanel!._art.ScreenPointForSelfTest(confirmX + 30, confirmY + 30);
            // ARC-UI-3888: the engine can take the view's hover, and with it the hint, away at any frame (see BarSmokePointer), so the entry from off the buttons, the hint
            // and the Enter key have no frame between them.
            var away = _saveListPanel._art.ScreenPointForSelfTest(400, 20);
            void ComeOntoConfirm()
            {
                GetViewport().PushInput(new InputEventMouseMotion { Position = away, GlobalPosition = away });
                GetViewport().PushInput(new InputEventMouseMotion { Position = over, GlobalPosition = over });
            }
            // The frame that stands is the last drawn one: for its capture a frame is drawn with the hint first.
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_LOAD_SCREEN_CAPTURE") is { Length: > 0 })
            {
                ComeOntoConfirm();
                await Frames();
            }
            ComeOntoConfirm();
            var hint = _saveListPanel.HintForSelfTest();
            require(hint.Length > 0, "ARC-UI-3503: the load button's hint shows before the load");
            InventoryKey(Key.Enter);
            require(_saveListPanel.HintForSelfTest() == hint, "ARC-UI-3503: the hint stays while the save loads (LS6)");
            require(_pendingLoad is not null && ReferenceEquals(before, _areaSession) && _transitionScreen is { Loading: true, Picture: AreaLoadPicture.FrozenWindow }
                && _transitionPanel is { Visible: true, StillShown: true, LoadingText.Visible: false },
                $"the load window's frame stands while its save loads: pending {_pendingLoad is not null} picture {_transitionScreen.Picture} still {_transitionPanel?.StillShown} status {_quickSaveStatus}");
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_LOAD_SCREEN_CAPTURE") is { Length: > 0 } capture)
            {
                // One drawn frame leaves the load waiting (it runs on the second tick).
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = GetViewport().GetTexture().GetImage();
                var path = System.IO.Path.ChangeExtension(capture, null) + "-list" + System.IO.Path.GetExtension(capture);
                GD.Print($"ARC-UI-3503 list load capture {(image.SavePng(path) == Error.Ok ? "saved" : "FAILED")} loading={_transitionScreen.Loading}");
            }
            TickTransitionScreen(100); TickTransitionScreen(100);
            require(_pendingLoad is null && !SaveListOpen && !MainMenuOpen && !ReferenceEquals(before, _areaSession) && !_transitionScreen.Covering
                && _transitionPanel is { Visible: false, StillShown: false }, "the save is in and the frame went with the screen: " + _quickSaveStatus);
        }
        finally { _loadScreenDeferForSelfTest = false; }
        GD.Print("ARC-UI-3503 native-smoke menu-list-load PASS");
    }

    /// <summary>A load that fails before any scene stands (the <c>menu</c> stage, on the smoke's own save folder): the load window stays with its row and says 5001 with
    /// its icon and sound, for a damaged save and for a save whose map does not load, and takes no input while the map loads; "Last Save" gives the menu back with the same
    /// message, before a scene and over one. The good save then loads from the same window with no scene behind it. (ARC-UI-6158)</summary>
    private async Task FailedLoadBeforeSceneForSmoke(Action<bool, string> require, Action<int> choose, AreaMainMenuTexts texts)
    {
        const string damaged = "slot0777";
        var good = _saveLibraryForSelfTest!.AutoSlot;
        var bad = _saveLibraryForSelfTest.Slot(damaged);
        var told = AreaSaveMessages.LoadResult(SaveMessageTexts(), false);
        async Task Settled()
        {
            for (long until = 0; (_menuLoadingSave || _sceneFlow is not null) && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        void Pick(bool auto)
        {
            var row = _saveList!.Rows().ToList().FindIndex(shown => shown.Entry is { } entry && (auto ? entry.IsAuto : entry.Name == damaged));
            require(row >= 0, $"the load window lists the save (auto {auto})");
            SaveListCommand(() => { _saveList.Select(row); return AreaSaveCommand.Nothing; });
        }
        async Task Failed(string what, int row, int sounds)
        {
            await Settled();
            var panel = _saveListPanel!;
            require(SaveListOpen && !MainMenuOpen && _mainMenu is not null && _saveList!.Selected == row && !_transitionScreen.Covering, $"{what}: the load window stays with its row");
            require(panel.FailureForSelfTest() == told.Title && AreaMessageLayout.Draw(told).Icon == 442 && panel._messageView._icon.IsVisibleInTree(),
                $"{what} is told by the original's message: {panel.FailureForSelfTest()}");
            require(_interfaceSoundsPlayed == sounds + 1, $"{what}: the message sounds once: {_interfaceSoundsPlayed - sounds}; {_cueNotice}{BusyVoices()}");
        }
        async Task Capture(string name)
        {
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_SAVE_CAPTURE") is not { Length: > 0 } capture) return;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            SaveSmokeReadback(System.IO.Path.ChangeExtension(capture, null) + "-" + name + ".png", require);
        }

        System.IO.File.WriteAllText(bad.Path, System.IO.File.ReadAllText(good.Path)[..200]);
        System.IO.File.SetLastWriteTimeUtc(bad.Path, DateTime.UtcNow.AddMinutes(1)); // the newest, so "Last Save" takes it
        // "Last Save" over a scene, then with none: the menu comes back with the message.
        foreach (var awaits in new[] { false, true })
        {
            await FreeVoicesAsync(4);
            OpenMainMenu(texts);
            _menuAwaitsScene = awaits;
            choose(10);
            var before = _interfaceSoundsPlayed;
            choose(52);
            var pressed = _interfaceSoundsPlayed;
            await Settled();
            require(MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.SinglePlayer && _mainMenu.Notice == told.Title && !_transitionScreen.Covering,
                $"a failed Last Save gives the menu back with the original's message (no scene {awaits}): {_mainMenu?.Notice}");
            require(_interfaceSoundsPlayed > before + 1, $"a failed Last Save sounds besides its letter (no scene {awaits}): before {before} pressed {pressed} after {_interfaceSoundsPlayed}; {_cueNotice}{BusyVoices()}");
            await Capture(awaits ? "last-save-failed-before-scene" : "last-save-failed");
            _menuAwaitsScene = false;
            EndMainMenu("smoke: failed last save");
        }

        // The load window with no scene: the damaged save.
        await FreeVoicesAsync(4);
        OpenMainMenu(texts);
        _menuAwaitsScene = true;
        choose(10); choose(51);
        require(SaveListOpen, "the load window opened before a scene: " + _saveListStatus);
        Pick(auto: false);
        var chosen = _saveList!.Selected; var played = _interfaceSoundsPlayed;
        // The stage holds the read until it has looked: a worker may refuse this small file before the press returns (ARC-DEV-6674).
        var looked = new TaskCompletionSource();
        _saveReadForSelfTest = read => Task.Run(async () => { await looked.Task; return read(); });
        try
        {
            InventoryKey(Key.Enter);
            require(SaveListOpen && _menuLoadingSave && _transitionScreen is { Loading: true, Picture: AreaLoadPicture.FrozenWindow }, "the load window stands while the save is read");
            InventoryKey(Key.Escape); InventoryKey(Key.Up);
            require(SaveListOpen && _saveList.Selected == chosen, "the loading window takes no input");
        }
        finally { _saveReadForSelfTest = null; looked.SetResult(); }
        await Failed("a damaged save", chosen, played);

        // The other order a player can meet: the refusal is there before the press returns.
        await FreeVoicesAsync(4);
        played = _interfaceSoundsPlayed;
        _saveReadForSelfTest = read => Task.FromResult(read());
        try { InventoryKey(Key.Enter); }
        finally { _saveReadForSelfTest = null; }
        require(!_menuLoadingSave && _sceneFlow is null, "a refusal inside the press ends the load in the press");
        await Failed("a damaged save refused inside the press", chosen, played);
        await Capture("load-failed-before-scene");

        // The good save's map does not load: the scene is really gone afterwards.
        await FreeVoicesAsync(2);
        Pick(auto: true);
        chosen = _saveList.Selected; played = _interfaceSoundsPlayed;
        _sceneLoadForSelfTest = _ =>
        {
            PublishFailure(TerrainViewerMode.Area, new(TerrainViewerErrorCode.RenderFailure, Stage: TerrainViewerFailureStage.Upload, Progress: TerrainViewerProgress.Empty));
            return Task.CompletedTask;
        };
        try { InventoryKey(Key.Enter); await Failed("a save whose map does not load", chosen, played); }
        finally { _sceneLoadForSelfTest = null; }
        require(_areaSession is null && _menuAwaitsScene && _startLoadPending && ReferenceEquals(_arguments, _launchArguments), "no scene stands and the start map is owed to a new game again");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(SaveListOpen, "the load window outlives the frames after the failure");
        await Capture("map-failed-before-scene");

        // The same save again, and its map loads: the window and the menu go with the save.
        InventoryKey(Key.Enter);
        require(SaveListOpen && _menuLoadingSave, "the save is chosen again in the same window");
        await Settled();
        require(!SaveListOpen && !MainMenuOpen && _mainMenu is null && !_menuAwaitsScene && !_transitionScreen.Covering && QuickKeysActive && _areaSession?.QueryHero() is not null,
            "the save loaded from the window with no scene behind it: " + _quickSaveStatus);
        System.IO.File.Delete(bad.Path);
        GD.Print("ARC-UI-6158 native-smoke failed-load-before-scene PASS");
    }

    /// <summary>ARC-DEV-387 (the <c>menu</c> stage, after a game was saved on the start map): Last Save pressed while no scene stands loads the
    /// save's own map and the save into it: the menu stays saying so and takes no input, the map is found by the save's runtime number, the scene
    /// is published and the save's session is the running one, with the menu gone. The "no scene" is the real one: the load clears the shown scene.</summary>
    private async Task LastSaveBeforeSceneForSmoke(Action<bool, string> require, Action<int> choose, AreaMainMenuTexts texts)
    {
        OpenMainMenu(texts);
        require(MainMenuOpen && _mainMenu is not null, "the menu opened for the save's load");
        var before = _areaSession;
        var hero = before!.QueryHero()!.Prototype;
        var map = CurrentAreaMap;
        _menuAwaitsScene = true; // the menu stands as it did before any scene (the scene itself goes when the load begins)
        var loadScreens = _transitionLoads;
        choose(10); choose(52);
        // ARC-UI-1362: the screen is black with the clock from the choice (no wait note on the menu).
        require(_menuLoadingSave && _sceneFlow is { Kind: SceneFlowKind.LoadSave } && MainMenuOpen && _transitionScreen.Loading && _transitionScreen.Alpha >= 1 && string.IsNullOrEmpty(_mainMenu!.Notice),
            $"Last Save is loading the save's own map under the load screen: loading {_menuLoadingSave} flow {_sceneFlow?.Kind} screen {_transitionScreen.Loading} {_transitionScreen.Alpha} note {_mainMenu?.Notice}");
        // ARC-UI-3503: the black screen says a save is loading, in the default font.
        require(SaveLoadingTextShown(), $"the load screen says a save is loading: {_transitionScreen.Picture} font {_transitionPanel?.LoadingText.HasFont} text {_transitionPanel?.LoadingText.Text}");
        await CaptureLoadScreenAsync();
        choose(50);
        require(_menuLoadingSave && _mainMenu!.Window == AreaMenuWindow.SinglePlayer, "the loading menu takes no other input");
        for (long until = 0; (_menuLoadingSave || _sceneFlow is not null || MainMenuOpen) && SmokeWaiting(ref until, 180_000);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(!MainMenuOpen && _mainMenu is null && !_menuLoadingSave && !_menuAwaitsScene && _sceneFlow is null,
            $"the save's load ended and the menu went: open {MainMenuOpen} loading {_menuLoadingSave} flow {_sceneFlow?.Kind} status {_quickSaveStatus}");
        require(_transitionLoads == loadScreens + 1 && !_transitionScreen.Covering && _transitionPanel is { Visible: false },
            $"the load screen showed once and went with the save's load: loads {_transitionLoads - loadScreens} covering {_transitionScreen.Covering}");
        require(_transitionScreen.Picture == AreaLoadPicture.Black && _transitionPanel is { LoadingText: { Visible: false, DrawnLines: 1 } },
            $"the loading line was drawn and went with the screen: {_transitionScreen.Picture} lines {_transitionPanel?.LoadingText.DrawnLines}");
        require(_areaSession is { } loaded && !ReferenceEquals(loaded, before) && loaded.QueryHero()?.Prototype == hero && CurrentAreaMap == map && QuickKeysActive,
            $"the save's session is the running one on its own map: {_quickSaveStatus} map {CurrentAreaMap} (was {map})");
        GD.Print("ARC-DEV-387 native-smoke last-save-before-scene PASS " + System.Text.Json.JsonSerializer.Serialize(new { Map = map, Status = _quickSaveStatus }));
    }
}
