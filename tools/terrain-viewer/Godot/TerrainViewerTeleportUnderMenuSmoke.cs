using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>ARC-SCRIPT-3630 (stage "talk-teleport", after the window teleports, the hero on the main map): a script's hero teleport under the Esc menu, the options screen and the save and
    /// load lists applies on the same map and to another map with the screen left up; it waits under the quit, overwrite and delete questions; a save made afterwards records the new map and place
    /// with a new preview, and a load drops a waiting teleport. The saves go to a temporary folder.</summary>
    private async Task<object> RunMenuTeleportsAsync(Action<bool, string> require)
    {
        require(_areaSession is { } && !AnyWindowOpen && !MainMenuOpen && !SaveListOpen, $"the main map is shown with no window and no menu: {StackText()}");
        var directory = System.IO.Directory.CreateTempSubdirectory("arc-script-3630-").FullName;
        var library = _saveLibraryForSelfTest;
        _saveLibraryForSelfTest = new(directory);
        try
        {
            var texts = MainMenuTexts(_arguments ?? _launchArguments!);
            var results = new List<string>();

            // ARC-COMBAT-3632 (ledger IV59): a same-map hero teleport keeps combat mode; only a change of map leaves it.
            require(!HeroInCombatMode, "the hero starts out of combat mode");
            InputWorld(new InputEventKey { Keycode = Key.R, PhysicalKeycode = Key.R, Pressed = true });
            InputWorld(new InputEventKey { Keycode = Key.R, PhysicalKeycode = Key.R, Pressed = false });
            require(HeroInCombatMode, "R entered combat mode");
            await ApplyScriptTeleportAsync(NearbyTeleport(), require);
            require(HeroInCombatMode, "a same-map teleport keeps combat mode");
            InputWorld(new InputEventKey { Keycode = Key.R, PhysicalKeycode = Key.R, Pressed = true });
            InputWorld(new InputEventKey { Keycode = Key.R, PhysicalKeycode = Key.R, Pressed = false });
            require(!HeroInCombatMode, "R left combat mode again");
            results.Add("same-map teleport keeps combat mode");

            // The Esc menu: the same map.
            OpenMainMenu(texts, AreaMenuWindow.InPlay);
            require(MainMenuOpen && WorldMenuPause, "the Esc menu is open");
            await ApplyScriptTeleportAsync(NearbyTeleport(), require);
            require(MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.InPlay, "the Esc menu stays open on the same map");
            results.Add("menu same map");

            await CaptureTeleportMenuAsync("1-menu-before-the-teleport");
            // The options screen: another map and back, the screen left open and usable (the one menu on another map; ARC-DEV-4447 cut the save window's other-map move).
            MainMenuCommand(() => _mainMenu!.Activate(2));
            require(_mainMenu!.Window == AreaMenuWindow.Options, "the options screen is open: " + _mainMenu.Window);
            await RunTalkTeleportAsync(_conversationHost!, TalkTeleportToKnaTha, require);
            require(MainMenuOpen && _mainMenu is { Window: AreaMenuWindow.Options }, "the options screen stays open over the new map: " + _mainMenu?.Window);
            await CaptureTeleportMenuAsync("2-options-over-the-new-map");
            await RunTalkTeleportAsync(_conversationHost!, TalkTeleportToMain, require);
            await SettleAfterTeleportAsync();
            MainMenuCommand(() => { _mainMenu!.Back(); return AreaMenuCommand.Nothing; });
            require(MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.InPlay, "the options screen is usable: Back goes to the menu");
            results.Add("options other map");

            // The quit question is the modal box: the teleport waits.
            MainMenuCommand(() => _mainMenu!.Activate(3));
            require(_mainMenu!.QuitPending, "the quit question is up");
            await RequireTeleportWaitsAsync("the quit question", require);
            MainMenuCommand(() => _mainMenu!.Answer(false));
            await RequireQueuedTeleportAppliesAsync(require);
            require(MainMenuOpen, "the menu stays after the answer");
            results.Add("quit question waits");

            // The save window opened from the menu: the same map (ARC-DEV-4447: its other-map move is the options screen's path in the table), then a save of the new place.
            await OpenSaveWindowFromMenuAsync(require);
            var rows = _saveList!.RowCount;
            await CaptureTeleportMenuAsync("0-save-window-before-the-teleport");
            await ApplyScriptTeleportAsync(NearbyTeleport(), require);
            require(SaveListOpen && _saveList is { Mode: AreaSaveListMode.Save } && _saveList.RowCount == rows && _saveListThumbnailStale, "the save window stays over the new place with its rows");
            // The load screen's fade-in ends and the new map is drawn, as before a player's click.
            await SettleAfterTeleportAsync();
            await CaptureTeleportMenuAsync("3-save-window-over-the-new-map");
            var grid = (AreaGridSession)_worldActor.Session!;
            var (savedMap, savedCell) = (CurrentAreaMap, grid.Chart.ToWorld(grid.State.CommittedCell));
            SaveListCommand(() => { _saveList!.Select(0); return _saveList.Confirm(); });
            require(!SaveListOpen && _mainMenu is null && SaveLibrary.Latest() is { }, "the save was made and closed the window: " + _quickSaveStatus);
            var first = SaveLibrary.Latest()!;
            require(DisplayServer.GetName() == "headless" || first.HasThumbnail, "the save has a preview");
            if (TeleportCaptureDirectory is { } shots && SaveLibrary.ReadThumbnail(first.Name) is { } preview) System.IO.File.WriteAllBytes(System.IO.Path.Combine(shots, "4-preview-of-the-save.png"), preview);
            results.Add("save window same map");

            // The load window: the same map.
            OpenMainMenu(texts, AreaMenuWindow.InPlay);
            MainMenuCommand(() => _mainMenu!.Activate(1));
            require(SaveListOpen && _saveList is { Mode: AreaSaveListMode.Load }, "the load window is open: " + _saveListStatus);
            await ApplyScriptTeleportAsync(NearbyTeleport(), require);
            require(SaveListOpen && _saveList is { Mode: AreaSaveListMode.Load }, "the load window stays open on the same map");
            // The delete question waits too.
            SaveListCommand(() => { _saveList!.Select(0); return _saveList.RequestDelete(); });
            require(_saveList!.Prompt == AreaSavePrompt.ConfirmDelete, "the delete question is up: " + _saveList.Notice);
            await RequireTeleportWaitsAsync("the delete question", require);
            SaveListCommand(() => _saveList!.Answer(false));
            await RequireQueuedTeleportAppliesAsync(require);
            // A load of the save just made: the hero is on the saved map and cell, and the load takes a waiting teleport with it.
            SaveListCommand(() => { _saveList!.Select(0); return _saveList.RequestDelete(); });
            var waiting = _mapTransfers!.QueueScriptTeleport(NearbyTeleport());
            require(_mapTransfers.Pending is { ByTalkScript: true }, $"a teleport waits under the question: {waiting.Outcome}");
            require(LoadGame(SaveLibrary.Slot(first.Name), "Smoke load ", null), "the load began with a teleport waiting: " + _quickSaveStatus);
            EndSaveList(finished: true);
            if (_mapHandoff is not null) await (_lastLoad ?? Task.CompletedTask);
            for (var i = 0; i < 10; i++) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            var loaded = (AreaGridSession)_worldActor.Session!;
            require(CurrentAreaMap == savedMap && loaded.Chart.ToWorld(loaded.State.CommittedCell) == savedCell && _mapTransfers is { Pending: null },
                $"the load put the hero on the saved place {savedMap} {savedCell} and dropped the teleport: {CurrentAreaMap} {loaded.Chart.ToWorld(loaded.State.CommittedCell)}");
            results.Add("load drops the waiting teleport");

            // The overwrite question waits; the preview of an overwrite after the teleport is a new one.
            OpenMainMenu(texts, AreaMenuWindow.InPlay);
            await OpenSaveWindowFromMenuAsync(require);
            SaveListCommand(() => { _saveList!.Select(1); return _saveList.Confirm(); });
            require(_saveList!.Prompt == AreaSavePrompt.ConfirmOverwrite, "the overwrite question is up: " + _saveList.Notice);
            await RequireTeleportWaitsAsync("the overwrite question", require);
            SaveListCommand(() => _saveList!.Answer(false));
            await RequireQueuedTeleportAppliesAsync(require);
            require(SaveListOpen && _saveListThumbnailStale, "the save window stays and its preview is out of date");
            SaveListCommand(() => { _saveList!.Select(1); return _saveList.Confirm(); });
            SaveListCommand(() => _saveList!.Answer(true));
            require(!SaveListOpen && !_saveListThumbnailStale, "the overwrite was saved with a new preview: " + _quickSaveStatus);
            results.Add("overwrite question waits");

            // Yes to the overwrite question with a teleport waiting: the save is made first, of the place the hero stands on, and the teleport applies after it.
            OpenMainMenu(texts, AreaMenuWindow.InPlay);
            await OpenSaveWindowFromMenuAsync(require);
            SaveListCommand(() => { _saveList!.Select(1); return _saveList.Confirm(); });
            await RequireTeleportWaitsAsync("the overwrite question before Yes", require);
            SaveListCommand(() => _saveList!.Answer(true));
            require(!SaveListOpen && _quickSaveStatus?.Contains("refused", StringComparison.Ordinal) != true && _mapTransfers!.Pending is not null, "the save went before the waiting teleport: " + _quickSaveStatus);
            await RequireQueuedTeleportAppliesAsync(require);
            results.Add("overwrite saves before the waiting teleport");

            // ARC-SCRIPT-3642: the viewer wiring only (the flag is set by hand, no publish fails here): the screens put aside stay while a transfer load runs with an empty
            // handoff, come back at a publication of the same session, and end once no load runs and no handoff is held. A real failed destination is not driven (#5232 holds the open part).
            OpenMainMenu(texts, AreaMenuWindow.InPlay);
            await OpenSaveWindowFromMenuAsync(require);
            var (hadMenu, hadList) = (MainMenuOpen, SaveListOpen);
            require(hadList && _mapHandoff is null, $"the save window is up for the carry check: menu={MainMenuOpen} handoff={_mapHandoff is not null}");
            CarryMenuSurfacesAcrossLoad();
            require(MenuSurfacesCarried && !MainMenuOpen && !SaveListOpen, "the screens were put aside");
            _transferLoadRunning = true;
            SyncMainMenu();
            require(MenuSurfacesCarried, "a running transfer load keeps the screens put aside while its handoff is empty");
            require(RestoreCarriedMenuSurfaces() && MainMenuOpen == hadMenu && SaveListOpen == hadList, "the fallback's publication brings the menu and the save window back over the origin map");
            _transferLoadRunning = false;
            CarryMenuSurfacesAcrossLoad();
            SyncMainMenu();
            require(!MenuSurfacesCarried && !MainMenuOpen && !SaveListOpen, "with no load running and no handoff the screens put aside end");
            results.Add("carried screens survive a failed publish");
            return results;
        }
        finally
        {
            EndSaveList(finished: true); EndMainMenu("talk-teleport smoke");
            _saveLibraryForSelfTest = library;
            try { System.IO.Directory.Delete(directory, recursive: true); } catch (System.IO.IOException) { }
        }

        Arcanum.Scripting.Scr.ScrTeleport NearbyTeleport()
        {
            var map = _mapTransfers!.Map;
            var here = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
            var target = AreaSmokeStandable(map, here, 4);
            if (target == here) target = AreaSmokeStandable(map, new(here.X + 3, here.Y), 4);
            var world = map.Chart.ToWorld(target);
            return new(new(map.RuntimeMap, SessionEventKinds.PlayerEntity), 4998, checked((int)world.X), checked((int)world.Y));
        }
    }

    private async Task OpenSaveWindowFromMenuAsync(Action<bool, string> require)
    {
        MainMenuCommand(() => _mainMenu!.Activate(0));
        // frames: the save list opens after one drawn frame
        for (var i = 0; i < 60 && !SaveListOpen; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        require(SaveListOpen && _saveList is { Mode: AreaSaveListMode.Save }, "the save window opened from the menu: " + _saveListStatus);
    }

    private async Task RequireTeleportWaitsAsync(string under, Action<bool, string> require)
    {
        var map = _mapTransfers!.Map;
        var grid = (AreaGridSession)_worldActor.Session!;
        var before = grid.State.CommittedCell;
        var target = AreaSmokeStandable(map, new(before.X + 3, before.Y), 4);
        var world = map.Chart.ToWorld(target);
        var queued = _mapTransfers.QueueScriptTeleport(new(new(map.RuntimeMap, SessionEventKinds.PlayerEntity), 4998, checked((int)world.X), checked((int)world.Y)));
        require(_mapTransfers.Pending is { ByTalkScript: true }, $"a script teleport queued under {under}: {queued.Outcome} {queued.Reason}");
        for (var i = 0; i < 10; i++) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        require(_mapTransfers.Pending is not null && ((AreaGridSession)_worldActor.Session!).State.CommittedCell == before, $"the teleport waits under {under}");
    }

    private async Task RequireQueuedTeleportAppliesAsync(Action<bool, string> require)
    {
        var arrival = _mapTransfers!.Pending!.Arrival;
        for (long until = 0; (_mapTransfers.Pending is not null || AreaTransferPending) && SmokeWaiting(ref until);) { AreaSmokeFrame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        var grid = (AreaGridSession)_worldActor.Session!;
        require(_mapTransfers.Pending is null && grid.Chart.ToWorld(grid.State.CommittedCell) == arrival, $"the waiting teleport applied: {_areaUseStatus}");
    }

    private static string? TeleportCaptureDirectory => System.Environment.GetEnvironmentVariable("ARC_AREA_TELEPORT_MENU_CAPTURE") is { Length: > 0 } directory ? directory : null;

    private async Task SettleAfterTeleportAsync()
    {
        // frames: each iteration steps the transition screen by 50 ms
        for (var i = 0; i < 600 && (_transitionScreen.Covering || i < 20); i++) { AreaSmokeFrame(); TickTransitionScreen(50); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    }

    /// <summary>One drawn frame to ARC_AREA_TELEPORT_MENU_CAPTURE, when set and the run has a window.</summary>
    private async Task CaptureTeleportMenuAsync(string name)
    {
        if (TeleportCaptureDirectory is not { } directory || DisplayServer.GetName() == "headless") return;
        await SettleAfterTeleportAsync();
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        GD.Print($"ARC-SCRIPT-3630 capture {name} {(image.SavePng(System.IO.Path.Combine(directory, name + ".png")) == Error.Ok ? "saved" : "FAILED")}");
    }
}
