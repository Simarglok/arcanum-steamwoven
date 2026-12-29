using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (ARC_AREA_MAP_SMOKE_ONLY=death, map mode on the start map with --main-menu true), on the frames' time: the windowed stub of the stage (ARC-DEV-4419).
    // After a new game as the first pre-made hero, the hero dies (killed through the session). Five seconds after the dying animation the screen fades to black, the installed
    // rules\slide.mes gives the default death slide, whose picture (slide\death.bmp, 800 × 600) fades in while the slides' music plays, then its voice. ARC-UI-028: the new game was
    // saved first (into a temporary save folder), so under the Steamwoven setting the original's dialog box (DialogueBox art, Lil_Accept and Lil_Cancel) asks over the faded-in slide
    // whether to load it (ARC-WORLD-120), its music going on; the pointer over Yes lights it, a left click on Yes loads the save while the slide fades out, and the loaded game, its
    // hero alive, fades in. What is game state moved to the headless QuestScenarioHeroDeathRealDataTests: the 5 s count, the picture's size and the voice from the installed data, the
    // box offering this hero's save although another hero's is newer, the Yes loading a living hero, the loaded hero dying again, and the Original setting's decision to reset without a box on Escape (the reset's own effects are the slides stage's, the Escape key's mapping the viewer's). The fall animation, the
    // drawing, the sound and the cover's frozen frame stay here. ARC_AREA_DEATH_CAPTURE=PATH.png saves the shown slide with the box (original art: keep it out of git).
    // ARC-DEV-6666: the waits are bounded by the frames' time, on which the death runs (FrameTimeWait). ARC_AREA_DEATH_PLANT=slow makes every frame of the stage take 300 ms more (it must
    // still pass), ARC_AREA_DEATH_PLANT=stop stops the viewer's own frame, and with it the death's tick, once the slide fades in (it must fail in SlideIn).
    private async Task RunAreaHeroDeathSmokeAsync()
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-UI-026 death smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-026 death smoke: " + why); } }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        var saves = ViewerAutomatedStorage.TempFolder("arc-ui-028-");
        _saveLibraryForSelfTest = new(saves);
        var savedInterfaceHd = _gameSettings.HdInterface;
        var plant = System.Environment.GetEnvironmentVariable("ARC_AREA_DEATH_PLANT") ?? "";
        try
        {
            Require(plant is "" or "slow" or "stop", "ARC_AREA_DEATH_PLANT is slow or stop: " + plant);
            // ARC-UI-144: ARC_AREA_DEATH_HD_VERIFY=1 shows the box with the HD interface art of ARC_HD_PACK (the bar and sheet smokes' switch), for a native look at
            // the round buttons (a straight-alpha texture on the box's premultiplied canvas drew a square behind each); the setting is restored below.
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_DEATH_HD_VERIFY") == "1")
            {
                Require(_canvas?.HdSource?.Pack is not null, "HD verification needs ARC_HD_PACK");
                _gameSettings = _gameSettings with { HdInterface = true };
                SyncInterfaceHd();
                Require(InterfaceHd.Enabled, "HD interface switch enabled for this isolated smoke");
            }
            async Task Frames(int count)
            {
                for (var i = 0; i < count; i++)
                {
                    if (plant == "slow") System.Threading.Thread.Sleep(300);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                }
            }
            // The frame time (ms) until `done`: the death's timers run on it, and GetProcessDeltaTime is what the frame just drawn gave them.
            async Task<double> Until(Func<bool> done, int seconds, string what)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew(); var wait = new FrameTimeWait(seconds * 1000d);
                string Passed() => wait.Passed(clock.Elapsed.TotalMilliseconds);
                while (!done())
                {
                    Require(wait.MayGoOn(clock.Elapsed.TotalMilliseconds), $"{what} within {seconds} s of frame time (stage {_heroDeath.Stage}, {_heroDeathStatus}; {Passed()})");
                    await Frames(1);
                    wait.Frame(GetProcessDeltaTime() * 1000);
                }
                GD.Print($"ARC-DEV-6666 death smoke wait: {what}: {Passed()}");
                return wait.FrameMs;
            }
            void Click(Vector2 at)
            {
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at, ButtonMask = MouseButtonMask.Left });
                GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at });
            }
            void Key(Key key, char unicode = '\0')
            {
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = unicode, Pressed = true });
                InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = unicode, Pressed = false });
            }
            void Choose(int message)
            {
                var button = _mainMenu!.Shown.FirstOrDefault(shown => shown.Message == message) ?? throw new InvalidOperationException("ARC-UI-026 death smoke: no button " + message);
                var letter = _mainMenu.Texts.Hotkey(button) ?? throw new InvalidOperationException("ARC-UI-026 death smoke: no letter for " + message);
                Key(letter is >= 'A' and <= 'Z' ? (Key)letter : Godot.Key.None, char.ToLowerInvariant(letter));
            }

            Require(_arguments?.MainMenu == true && MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.Main && CurrentAreaMap == 1,
                "the menu is open over the start map (run with --main-menu true)");
            var start = _readyMapName;
            Choose(10); Choose(50); Choose(420);
            MainMenuCommand(() => _mainMenu!.Start());
            await Frames(3);
            Require(!MainMenuOpen && _areaSession?.QueryHero() is not null, "a new game began with a hero: " + _quickSaveStatus);
            var game = _areaSession!;
            // The box is the Steamwoven setting's, whatever the stored rule preference is.
            Require(game.SelectRules(RuleMode.Steamwoven) != GameSessionDisposition.Rejected, "Steamwoven selected");
            var saved = SaveGame(GameSaveLibrary.AutoName, GameSaveLibrary.AutoDescription, null, "smoke ");
            Require(saved is not null && SaveLibrary.Latest()?.Name == saved && DeadHeroSave() == saved, "the new game saved and is the hero's own save: " + _quickSaveStatus);
            _heroDeathForSelfTest = true; HeroDeathFadeSnap = null;
            await Frames(2);
            Require(_heroDeath.Stage == AreaDeathStage.Watching, "a living hero starts nothing");
            Require(game.Kill(game.Version, SessionLifeTarget.Hero).Disposition == GameSessionDisposition.Changed, "kill the hero");
            // ARC-COMBAT-1741: the 5 s count from the end of the dying animation (the dying goal 31 plays the hero's fall); the death does not wait before it.
            // The smoke runs no world frames: the animation clock and the hero's fall are moved by hand while the dying goal plays.
            var dyingMs = await Until(() => { _areaAmbient?.AdvanceMilliseconds(50, AmbientSector()); ProcessHeroKnockdown(); return _heroDeath.Stage == AreaDeathStage.Waiting; }, 30, "the death waits (after the dying animation)");
            Require(_heroDeathHost is not { HeroDying: true } && !(ShownHeroRunsHost?.DownRun is { Bottom.Goal: Arcanum.Simulation.Goals.GoalType.Dying }), $"the death waits only once the dying goal is over ({dyingMs:0} ms of dying)");
            GD.Print($"ARC-COMBAT-1741 hero dying animation lasted {dyingMs:0} ms before the death's 5 s began");
            var waited = await Until(() => _heroDeath.Stage != AreaDeathStage.Waiting, 8, "the death came");
            Require(waited >= AreaHeroDeath.DeathDelay - 200 && _heroDeath.Stage == AreaDeathStage.FadeOut && WorldModal, $"after 5 s the screen fades to black ({waited:0} ms of frame time)");
            // ARC-DEV-126 (MIG12 S7, TL25): the cover and its slide show are frozen frames, not a pause: the production tick at literal stamps observes none,
            // so no clock of the session moves, and the session holds no pause for it.
            var coverGame = game.QueryClockSnapshot().GameTimestampMs; var coverReal = game.QueryFrameClocks().RealMs;
            for (var i = 0; i < 6; i++) TickAreaClock(40_000_000L + i * 250);
            Require(HeroDeathCovering && !game.QueryClockSnapshot().PauseDisposition.Paused && game.QueryClockSnapshot().GameTimestampMs == coverGame
                && game.QueryFrameClocks().RealMs == coverReal && _frameTap is { Flags.Frozen: true },
                $"the cover is a frozen frame: no clock moved and no pause was raised (game {game.QueryClockSnapshot().GameTimestampMs - coverGame} ms, real {game.QueryFrameClocks().RealMs - coverReal} ms)");
            var slides = DeathSlides();
            Require(slides.Loaded && _heroDeath.Queue.SequenceEqual([AreaHeroDeath.DefaultSlide]), "the installed slide table queues the default slide: " + slides.Detail);
            await Until(() => _heroDeath.Stage == AreaDeathStage.SlideIn, 4, "the slide's picture");
            var slide = _heroDeath.Slide;
            Require(_heroDeathPanel!.PictureSizeForSelfTest() == new Vector2I(800, 600) && _deathMusic is not null && slide is { Id: AreaHeroDeath.DefaultSlide },
                $"the 800 × 600 death picture shows with the slides' music ({_heroDeathPanel!.PictureSizeForSelfTest()})");
            if (plant == "stop") SetProcess(false);
            await Until(() => _heroDeath.Stage == AreaDeathStage.Asking, 4, "the slide faded in and the box asks");
            Require(HeroDeathFadeSnap is null, "the screen's fade and the death's timer agree: " + HeroDeathFadeSnap);
            Require(_heroDeathPanel!.Veil == 0, $"clear after the fade in (veil {_heroDeathPanel!.Veil:R}, stage {_heroDeath.Stage})");
            var voice = _deathVoice is { } handle && _audio?.Volume(handle) is not null;
            // ARC-WORLD-120: the original's dialog box asks over the shown slide at once, with the hero's own save.
            Require(_heroDeath.Stage == AreaDeathStage.Asking && _heroDeathPanel.AsksInArt && _heroDeathPanel.PictureShown && _deathMusic is not null
                && _heroDeath.OfferedSave == saved && _heroDeathPanel._dialog.TextForSelfTest().StartsWith(AreaHeroDeath.LoadQuestion + "\n", StringComparison.Ordinal)
                && _heroDeathPanel._dialog.LinesForSelfTest() >= 2, $"the dialog box asks over the slide ({_heroDeath.Stage}, art {_dialogBoxContent?.Detail})");
            await Frames(2);
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_DEATH_CAPTURE") is { Length: > 0 } capture)
                GetViewport().GetTexture().GetImage().SavePng(capture);
            // ARC-UI-4919: H over the death screen (the box asking over the slide) toggles HD and back; the screen stays at its stage.
            await AssertHBothWaysOverAsync("death screen", () => _heroDeath.Stage == AreaDeathStage.Asking && _heroDeathPanel!.IsOpen,
                () => $"{_heroDeath.Stage}|{_heroDeathPanel!.Veil}|{_heroDeathPanel.PictureShown}|{_heroDeath.OfferedSave}");
            var yes = _heroDeathPanel.ButtonCentreForSelfTest(true)!.Value;
            Require(_heroDeathPanel._dialog.ButtonFrameForSelfTest(true) == 0, "Yes idle");
            // ARC-UI-3902: no frame between the motion and what it lights (see BarSmokePointer).
            GetViewport().PushInput(new InputEventMouseMotion { Position = yes, GlobalPosition = yes });
            Require(_heroDeathPanel._dialog.ButtonFrameForSelfTest(true) == 2 && _heroDeathPanel._dialog.ButtonFrameForSelfTest(false) == 0,
                "the pointer over Yes lights it (frame 2)");
            Click(yes);
            await Frames(1);
            Require(_heroDeath.Stage is AreaDeathStage.Loading or AreaDeathStage.MenuFadeIn && _heroDeath.Loaded, "the click on Yes loads: " + _heroDeathStatus);
            await Until(() => _heroDeath.Stage == AreaDeathStage.Watching, 30, "the loaded game faded in");
            var loaded = _areaSession!;
            Require(!ReferenceEquals(game, loaded) && loaded.QueryHeroLife()?.Status.IsDead == false && !MainMenuOpen && !_heroDeathPanel.IsOpen && !WorldModal
                && _readyMapName == start, "the save loaded with its living hero and play goes on: " + _quickSaveStatus);

            Require(HeroDeathFadeSnap is null, "the screen's fade and the death's timer agreed to the end: " + HeroDeathFadeSnap);
            GD.Print("ARC-UI-026 native-smoke death PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Start = start, Waited = Math.Round(waited), Slides = slides.Detail, Slide = slide!.Image, slide.Voice, VoiceStarted = voice, Box = _dialogBoxContent?.Detail,
                LoadedSave = saved, Revision = _areaSession!.Version.Revision }));
            GD.Print("ARC-UI-028 native-smoke death load PASS " + System.Text.Json.JsonSerializer.Serialize(new { Saved = saved,
                Rules = "steamwoven asks in the original's dialog box over the slide, this hero's save only (the Original reset: QuestScenarioHeroDeathRealDataTests)" }));
        }
        finally
        {
            if (plant == "stop") SetProcess(true);
            // A smoke that failed part-way must not leave a covering death for a later stage.
            if (HeroDeathCovering) { GD.Print($"ARC-UI-026 death smoke: dropped a death at stage {_heroDeath.Stage}"); StopHeroDeath(); }
            _heroDeathForSelfTest = false;
            if (_gameSettings.HdInterface != savedInterfaceHd) { _gameSettings = _gameSettings with { HdInterface = savedInterfaceHd }; SyncInterfaceHd(); }
            if (_mainMenu is not null) EndMainMenu("smoke end");
            _quickKeys.Reset();
            _saveLibraryForSelfTest = null;
            try { System.IO.Directory.Delete(saves, recursive: true); }
            catch (Exception exception) when (exception is System.IO.IOException or UnauthorizedAccessException) { GD.Print("ARC-UI-028 death smoke: temporary saves not removed: " + exception.GetType().Name); }
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }
    }
}
