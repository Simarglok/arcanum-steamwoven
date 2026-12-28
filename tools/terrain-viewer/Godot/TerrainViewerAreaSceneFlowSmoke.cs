using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (ARC_AREA_MAP_SMOKE_ONLY=scene, map mode on a map that is not the start map, with --main-menu true), on a
    // temporary save folder: the menu over that map offers a new game; Start loads the start map (the map list's runtime map 1)
    // through the ordinary load path and begins the game there as the first pre-made hero. In play, Escape opens the in-play
    // window with the game's texts; Save Game saves and ends it; Quit asks, and Y loads the start map again with a fresh session
    // without a hero and the main menu reopened over it (the save kept), whose root Escape exits (counted here, not quit).
    private async Task RunAreaSceneFlowSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            // The scene's failure line names only the exception's type: the reason is printed first.
            GD.Print("ARC-UI-012 scene flow smoke FAILED: " + why);
            throw new InvalidOperationException("ARC-UI-012 scene flow smoke: " + why);
        }
        var directory = ViewerAutomatedStorage.TempFolder("arc-ui-012-");
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        _saveLibraryForSelfTest = new(directory);
        var exits = 0;
        _mainMenuExitForSelfTest = () => exits++;
        try
        {
            void Key(Key key, char unicode = '\0')
            {
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = unicode, Pressed = true });
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = unicode, Pressed = false });
            }
            void Choose(int message)
            {
                var button = _mainMenu!.Shown.FirstOrDefault(shown => shown.Message == message) ?? throw new InvalidOperationException("ARC-UI-012 scene flow smoke: no button " + message);
                var letter = _mainMenu.Texts.Hotkey(button) ?? throw new InvalidOperationException("ARC-UI-012 scene flow smoke: no letter for " + message);
                Key(letter is >= 'A' and <= 'Z' ? (Key)letter : Godot.Key.None, char.ToLowerInvariant(letter));
            }
            async Task Frames(int count)
            {
                for (var i = 0; i < count; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
            }
            async Task SceneLoaded() { await (_lastLoad ?? Task.CompletedTask); await Frames(3); }

            var launched = _readyMapName;
            Require(_arguments?.MainMenu == true && MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.Main && !_mainMenu.Reopened,
                "the menu is open over the map (run with --main-menu true)");
            Require(CurrentAreaMap != 1 && StartSceneRefusal() is not null && _mainMenu!.NewGameRefusal is null,
                $"the launch map {launched} is not the start map, and a new game is offered there");
            var texts = _mainMenu!.Texts;
            Require(texts.FromGame && texts.Text(30).Length > 0 && texts.Text(33).Length > 0 && texts.Text(AreaMainMenuTexts.QuitQuestion).Length > 0,
                "the in-play texts come from the game: " + texts.Detail);
            var placeholder = _areaSession;
            Choose(10); Choose(50); Choose(420);
            Require(_mainMenu!.Window == AreaMenuWindow.PickCharacter, "the pre-made browser opened");
            var first = MainMenuHero(0);
            Require(first.Status == AreaHeroStatus.Ready && first.Definition is not null, "the first real hero reads: " + first.Detail);
            MainMenuCommand(() => _mainMenu!.Start());
            await SceneLoaded();
            var start = _readyMapName;
            Require(CurrentAreaMap == 1 && start != launched && !MainMenuOpen && !ReferenceEquals(placeholder, _areaSession)
                && _areaSession!.QueryHero()?.Prototype == first.Definition!.Prototype, $"the start map {start} loaded and the game began there: {_quickSaveStatus}");
            var game = _areaSession;

            // In play: Escape opens the in-play window; Save Game saves and ends it.
            Key(Godot.Key.Escape);
            Require(MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.InPlay && _mainMenu.Shown.Select(button => button.Message).SequenceEqual([30, 31, 32, 33, 34]),
                "Escape opened the in-play window");
            Choose(30);
            // frames: the save list opens after one drawn frame
            for (var frame = 0; frame < 30 && !SaveListOpen; frame++) await Frames(1);
            Require(SaveListOpen && _saveList!.Mode == AreaSaveListMode.Save, "Save Game opened the save window");
            await SaveListArtForSmoke(Require);
            Key(Godot.Key.Enter);
            Require(!SaveListOpen && !MainMenuOpen && _mainMenu is null && _saveLibraryForSelfTest.List().Entries.Count == 1, "the save ended the menu: " + _quickSaveStatus);

            // Quit: the box asks; Y loads the start map again with a fresh session and the main menu reopened.
            for (long until = 0; AdoptFateContent() is null && SmokeWaiting(ref until);) await Frames(1);
            ToggleFate("smoke");
            Require(FateOpen, "the Fate Point window opened before the quit: " + _gameBarNotice);
            Key(Godot.Key.Escape); Choose(33);
            Require(_mainMenu!.QuitPending, "the quit box asks");
            // ARC-DEV-334: with the dialog box's art read the question is the original's dialog box (DB1–DB4) over the in-play window;
            // a release over No answers no (the window stays, the quit question gone), and the question comes back by its letter.
            await Frames(2);
            Require(_dialogBoxContent is { ArtReady: true } && _mainMenuPanel!.QuitInArt && _mainMenuPanel._dialog.LinesForSelfTest() >= 1
                && _mainMenuPanel._dialog.TextForSelfTest() == texts.Text(AreaMainMenuTexts.QuitQuestion),
                $"the quit question is drawn in the original's dialog box ({_dialogBoxContent?.Detail})");
            // ARC-UI-2489 (M11): ARC_AREA_QUIT_CAPTURE=PATH.png saves a readback of the quit box (the menu's dialog box over the in-play window).
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_QUIT_CAPTURE") is { Length: > 0 } quitCapture)
            {
                using var quitShot = GetViewport().GetTexture().GetImage();
                Require(quitShot.SavePng(quitCapture) == Error.Ok, "the quit box capture saved to " + quitCapture);
            }
            // ARC-UI-1819: with ARC_AREA_WINDOW_ART the box's background and the frames of its two buttons are checked in the window-art mode under test (the pack's frames or the Legacy art) at the box's own device scale.
            if (WindowArtSmokeRequested)
            {
                var found = _mainMenuPanel!._dialog.TexturesForSelfTest();
                await WindowArtSmokeAsync("dialog-box", () => found.Select(pair => pair.Texture).ToArray(), found.Select(pair => pair.Art).ToArray(),
                    () => _mainMenuPanel.QuitInArt);
            }
            var no = _mainMenuPanel!.QuitButtonCentreForSelfTest(false) ?? throw new InvalidOperationException("ARC-UI-012 scene flow smoke: no quit box button");
            // ARC-UI-3902: no press is left held across a frame, where the engine's hover drop can take it away (see BarSmokePointer).
            foreach (var pressed in new[] { true, false })
                GetViewport().PushInput(new InputEventMouseButton
                {
                    ButtonIndex = MouseButton.Left, Pressed = pressed, Position = no, GlobalPosition = no, ButtonMask = pressed ? MouseButtonMask.Left : 0,
                });
            await Frames(1);
            Require(MainMenuOpen && !_mainMenu!.QuitPending && !_mainMenuPanel!.QuitInArt && _mainMenu.Window == AreaMenuWindow.InPlay,
                "a release over No answered no: the dialog box closed and the in-play window stays");
            Choose(33);
            Require(_mainMenu!.QuitPending && _mainMenuPanel!.QuitInArt, "the quit box asks again");
            Key(Godot.Key.Y, 'y');
            await SceneLoaded();
            Require(_readyMapName == start && MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.Main && _mainMenu.Reopened
                && !ReferenceEquals(game, _areaSession) && _areaSession!.QueryHero() is null && _saveLibraryForSelfTest.List().Entries.Count == 1,
                "Quit loaded the start map with a fresh session and reopened the main menu, the save kept");
            Require(!FateOpen, "the quit to the main menu closed the Fate Point window");
            Key(Godot.Key.Escape);
            Require(exits == 1, "Escape on the reopened root exits the game");
            GD.Print("ARC-UI-012 native-smoke scene flow PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Texts = texts.Detail, Launched = launched, Start = start, Hero = first.Hero.Name, first.Definition!.Prototype, Saves = 1,
                Revision = _areaSession!.Version.Revision }));
        }
        finally
        {
            if (SaveListOpen) EndSaveList();
            if (_mainMenu is not null) EndMainMenu("smoke end");
            _saveLibraryForSelfTest = null; _quickKeys.Reset(); _mainMenuExitForSelfTest = null;
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            System.IO.Directory.Delete(directory, recursive: true);
        }
    }
}
