using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>A save of another map whose map does not load, chosen over a standing scene (the <c>menu</c> stage, on the smoke's own save folder; the map list sends the save's map
    /// to a name no content has): the load window, in play and in the main menu, stays with its row and says 5001; "Last Save" gives the menu back with the same message. The game that
    /// was running goes on whole (the hero, off its tile's centre, a follower, the clock, the log) and the good save then loads from the same window. (ARC-UI-6272)</summary>
    private async Task FailedLoadOverSceneForSmoke(Action<bool, string> require, Action<int> choose, AreaMainMenuTexts texts)
    {
        const string elsewhere = "slot0778";
        var library = _saveLibraryForSelfTest!;
        var told = AreaSaveMessages.LoadResult(SaveMessageTexts(), false);
        var lost = _mapTransfers!.Destinations.Values.Where(map => map.Runtime != CurrentAreaMap).MinBy(map => map.Runtime)!;
        // The save: this game with the hero on the other map.
        using (var copy = AreaQuickSave.Load(library.AutoSlot, _areaSession!, _ => null).Owner ?? throw new InvalidOperationException("ARC-UI-6272 smoke: the good save did not read"))
        {
            var actor = copy.QueryActor();
            var saved = AreaQuickSave.Save(copy, actor with { Map = new(lost.Runtime) }, library, elsewhere, session => AreaSaveList.Summary(session, "another map", lost.Name));
            require(saved.Saved, "the save of another map was written: " + saved.Status);
        }
        System.IO.File.SetLastWriteTimeUtc(library.Slot(elsewhere).Path, DateTime.UtcNow.AddMinutes(1)); // the newest, so "Last Save" takes it

        bool MenuSongStands() => (_menuMusic is not null) == (_mainMenu is { Root: AreaMenuWindow.Main });

        // Everything the running game must keep over the failed load.
        string Game()
        {
            var session = _areaSession!;
            var party = session.QueryParty();
            var actor = session.QueryActor();
            return System.Text.Json.JsonSerializer.Serialize(new {
                Map = CurrentAreaMap, actor.Cell, Facing = actor.Facing.ToString(), Live = ActorCell()?.ToString(), Offset = _worldActor.Rest.ToString(), Clock = session.QueryClockSnapshot().GameTimestampMs, Gold = session.QueryGold(),
                Followers = party.Followers.Select(follower => (follower.Entity + "@" + _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == follower.Entity)?.Grid.State.CommittedCell)).ToArray(),
                Hero = session.QueryHeroLife()?.Status.HitPoints });
        }
        async Task Frames(int count)
        {
            for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        async Task Capture(string name)
        {
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_SAVE_CAPTURE") is not { Length: > 0 } capture) return;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            SaveSmokeReadback(System.IO.Path.ChangeExtension(capture, null) + "-" + name + ".png", require);
        }
        // The choice, the failed load of the other map and the load of the shown one again. A smoke's load that fails ends the run, so the run is no smoke meanwhile.
        async Task FailLoad(Action pick, string name, int letters = 0)
        {
            await FreeVoicesAsync(letters + 1);
            var transfers = _mapTransfers!;
            _mapTransfers = new(transfers.Map, transfers.Transitions, transfers.Destinations.ToDictionary(row => row.Key,
                row => row.Key == lost.Runtime ? row.Value with { Name = "arc-ui-6272-no-such-map" } : row.Value));
            StandHeroOffCentreForSmoke(SavedHeroOffset);
            var (session, game, log, sounds) = (_areaSession, Game(), _messageLog.History, _interfaceSoundsPlayed);
            _nativeSmoke = false;
            try
            {
                pick();
                require(_mapHandoff is { Kind: MapHandoffKind.QuickLoad } || _transferLoadRunning, $"{name}: the load of the other map began: {_quickSaveStatus}");
                await (_lastLoad ?? Task.CompletedTask);
            }
            finally { _nativeSmoke = true; }
            await Frames(3);
            await Capture(name);
            require(_quickSaveStatus?.Contains("did not load", StringComparison.Ordinal) == true && _mapHandoff is null && ReferenceEquals(session, _areaSession) && Game() == game, $"{name}: the running game goes on whole: {game} -> {Game()}");
            RequireHeroOffset(name, SavedHeroOffset);
            // The log stores a message that repeats its last one no second time.
            require(_messageLog.History.Count(entry => entry.Title == told.Title) >= 1 && log.All(entry => _messageLog.History.Contains(entry)), $"{name}: the log keeps its entries and has the failure: {log.Count} -> {_messageLog.History.Count}");
            require(_interfaceSoundsPlayed == sounds + letters + 1, $"{name}: the message sounds once, after the press sounds of {letters} typed letters: {_interfaceSoundsPlayed - sounds}; {_cueNotice}{BusyVoices()}");
            GD.Print($"ARC-UI-6272 {name}: list={SaveListOpen} menu={MainMenuOpen} window={_mainMenu?.Window} notice={_mainMenu?.Notice} covering={_transitionScreen.Covering} sounds={_interfaceSoundsPlayed - sounds}");
            require(!_transitionScreen.Covering && !MenuSurfacesCarried && MenuSongStands(), $"{name}: the load screen is gone and the menu's song goes on");
        }
        int Pick(string entry)
        {
            var row = _saveList!.Rows().ToList().FindIndex(shown => shown.Entry?.Name == entry);
            require(row >= 0, "the load window lists " + entry);
            SaveListCommand(() => { _saveList.Select(row); return AreaSaveCommand.Nothing; });
            return row;
        }
        async Task FailFromWindow(string name)
        {
            var row = Pick(elsewhere);
            await FailLoad(() => InventoryKey(Key.Enter), name);
            var panel = _saveListPanel!;
            require(SaveListOpen && !MainMenuOpen && _mainMenu is not null && _saveList is { Mode: AreaSaveListMode.Load } && _saveList.Selected == row, $"{name}: the load window stays with its row");
            require(panel.FailureForSelfTest() == told.Title && AreaMessageLayout.Draw(told).Icon == 442 && panel._messageView._icon.IsVisibleInTree(), $"{name}: told by the original's message: {panel.FailureForSelfTest()}");
        }

        // In play, with a follower: the window over the Esc menu.
        await LoadFromList(GameSaveLibrary.AutoName);
        var here = ((AreaGridSession)_worldActor.Session!).State.CommittedCell;
        AreaSmokePlace(_mapTransfers.Map, here); // the smoke's frames start their own time
        JoinLedMapNpcForSmoke(_areaSession!, _readyArea!, _mapTransfers.Map, string.Empty, here);
        require(_areaSession!.QueryParty().Followers.Count > 0, "a follower goes with the hero");
        OpenMainMenu(texts, AreaMenuWindow.InPlay);
        MainMenuCommand(() => _mainMenu!.Activate(1));
        require(SaveListOpen, "the load window opened in play: " + _saveListStatus);
        await FailFromWindow("load-failed-in-play");
        // Closed unused, the window gives the Esc menu back.
        InventoryKey(Key.Escape);
        require(!SaveListOpen && MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.InPlay, "Escape goes back to the Esc menu");
        EndMainMenu("smoke: load over the scene");

        // The main menu over a scene: the window, whose lens stays black, then "Last Save".
        OpenMainMenu(texts);
        choose(10); choose(51);
        require(SaveListOpen, "the load window opened in the main menu: " + _saveListStatus);
        await FailFromWindow("load-failed-in-the-main-menu");
        require(_saveListPanel!._art.LensBlack, "the lens stays black in the main menu");
        InventoryKey(Key.Escape);
        require(MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.SinglePlayer, "Escape goes back to the single player window");
        await FailLoad(() => choose(52), "last-save-failed-over-the-scene", letters: 1);
        require(MainMenuOpen && !SaveListOpen && _mainMenu is { Window: AreaMenuWindow.SinglePlayer } && _mainMenu.Notice == told.Title, "the menu comes back with the message: " + _mainMenu?.Notice);

        // The good save loads from the window after the failures.
        choose(51);
        await LoadFromList(GameSaveLibrary.AutoName);
        require(!SaveListOpen && _mainMenu is null && _areaSession?.QueryHero() is not null, "the good save loads after the failures: " + _quickSaveStatus);

        // The other map loads: the menu ends with the load, and the newest save left brings the start map back.
        var home = CurrentAreaMap;
        OpenMainMenu(texts);
        choose(10); choose(52);
        await (_lastLoad ?? Task.CompletedTask);
        await Frames(3);
        require(CurrentAreaMap == lost.Runtime && _mainMenu is null && !MainMenuOpen && !SaveListOpen && !MenuSurfacesCarried && !_transitionScreen.Covering && _menuMusic is null,
            $"Last Save opened {lost.Name} and ended the menu: map {CurrentAreaMap} {_quickSaveStatus}");
        library.Delete(elsewhere);
        QuickKey(Key.F8);
        await (_lastLoad ?? Task.CompletedTask);
        await Frames(3);
        require(CurrentAreaMap == home, "back on the start map: " + _quickSaveStatus);
        GD.Print("ARC-UI-6272 native-smoke failed-load-over-scene PASS");

        async Task LoadFromList(string entry)
        {
            if (!SaveListOpen) OpenSaveList(AreaSaveListMode.Load);
            var before = _areaSession;
            Pick(entry);
            InventoryKey(Key.Enter);
            await Frames(3);
            require(!SaveListOpen && !ReferenceEquals(before, _areaSession), "the good save is in: " + _quickSaveStatus);
        }
    }
}
