using Arcanum.Data.Audio;
using Arcanum.Presentation;
using Arcanum.Presentation.Audio;
using Arcanum.Session;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-026: the hero's death in the AREA viewer (exterior, cave and map mode), as the original does it (AreaHeroDeath, ledger
// PD1–PD9). Five seconds after the session's hero dies the windows over play close (an open main-menu window closes and the death
// comes again 0.3 s later), the screen fades to black and the death slide of the installed rules\slide.mes shows with its voice
// and the slides' music; then the game ends as a quit does: the start scene loads from the launch arguments with a fresh session
// and the main menu reopens, fading in. There is no screen with a choice in the original: a load is the main menu's. Automated runs
// (self-tests, native smokes) keep it off unless their own check turns it on, as many of them kill or wound the hero for other checks.
// ARC-UI-028 (Steamwoven addition, Original keeps the reset): a box asks whether to load a save; Yes (Y, Return, the button or the
// controller's confirm) loads it as F8 does and the loaded game fades in, No (N, Escape, the button or cancel) resets to the main menu
// as the original. ARC-WORLD-120 (owner decision): the box is the original's dialog box (DialogueBox, Lil_Accept, Lil_Cancel; DB1–DB4)
// over the death slide once it has faded in, it offers only the dead hero's newest save, and without one the original's show and reset
// follow; the load of a save beyond the shown window of the main map moves the window to it (D1).
public partial class TerrainViewerApp
{
    /// <summary>The music the original plays under the slides (PD6).</summary>
    internal const string DeathSlidesMusic = "sound/music/DwarvenMusic.mp3";
    /// <summary>A slide's picture larger than this is not read (the original's are 800 × 600 at 8 bits, about 470 KiB).</summary>
    private const int MaxSlidePictureBytes = 8 << 20;
    private protected readonly AreaHeroDeath _heroDeath = new();
    private protected AreaDeathPanel? _heroDeathPanel;
    private protected DeathHost? _heroDeathHost;
    private ObjectMark? _heroDeathSession;
    private (string Module, AreaSlideTable Table)? _deathSlides;
    private protected ViewerAudioHandle? _deathVoice, _deathMusic;
    private protected bool _heroDeathForSelfTest;
    private protected Func<AreaSlidePair, Image?>? _deathPictureForSelfTest;
    private protected Func<AreaSlidePair, bool>? _deathVoiceForSelfTest;
    private protected Func<bool>? _deathVoicePlayingForSelfTest;
    private protected AreaSlideTable? _deathSlidesForSelfTest;
    // ARC-RENDER-1171: the script content the slide scripts (997–999) are read from, borrowed from the module's content stack, once a module; a check's synthetic queue stands in for it.
    private (string Module, Arcanum.Data.Content.ContentStack Stack, Arcanum.Data.Scripts.ScriptContent Content)? _slideScripts;
    private protected Func<AreaSlideKind, IReadOnlyList<int>>? _slideQueueForSelfTest;
    // ARC-RENDER-1171: a script asked for the end of the game; it starts once nothing else covers the game.
    private protected bool _endGameAsked;
    private protected string? _heroDeathStatus;
    private protected AreaDialogBoxContent? _dialogBoxContent;
    private AreaDialogBoxArt? _dialogBoxArt;
    private string? _dialogBoxModule;

    /// <summary>ARC-UI-4793: the last time the screen's fade was still running when its stage ended (null: never); the death smoke fails on it.</summary>
    private protected string? HeroDeathFadeSnap;

    /// <summary>The death screen covers the game: it owns the input and the world stands still under it.</summary>
    private protected bool HeroDeathCovering => _heroDeath.Covering;

    /// <summary>Per frame: follows the session's hero and moves the death on by the frame's real time.</summary>
    private void SyncHeroDeath(double delta)
    {
        // A death covering the game always runs on (a failed start scene leaves the AREA mode, and the screen must still clear).
        if (!_heroDeathForSelfTest && !HeroDeathCovering && (AutomatedVisualRun || _readyMode != TerrainViewerMode.Area)) return;
        TickHeroDeath(delta * 1000);
    }

    private protected void TickHeroDeath(double milliseconds)
    {
        _heroDeathHost ??= new(this);
        // A new session sets what counts as a death: its hero dead already starts nothing (PD1).
        if (!ReferenceEquals(ObjectMark.Of(_areaSession), _heroDeathSession))
        {
            _heroDeathSession = ObjectMark.Of(_areaSession);
            _heroDeath.Rebase(_heroDeathHost.HeroDead);
        }
        // The panel's fade moves first: a fade the death starts in this tick begins at its end, as the death's own time does.
        _heroDeathPanel?.Advance(milliseconds);
        var before = _heroDeath.Stage;
        // ARC-UI-4793: the screen's fade and the death's timer share one clock, so the fade is over when the stage that waits for it ends. Made so
        // by construction: a fade left over at that moment is finished here, and logged, because it would be a real divergence of the two clocks.
        if (before is AreaDeathStage.FadeOut or AreaDeathStage.SlideIn or AreaDeathStage.SlideOut or AreaDeathStage.MenuFadeIn
            && _heroDeath.Remaining - milliseconds <= 0 && _heroDeathPanel?.Finish() is { } left)
        {
            HeroDeathFadeSnap = $"stage {before}: {left}";
            GD.Print("ARC-UI-4793 death fade snapped " + HeroDeathFadeSnap);
        }
        _heroDeath.Tick(milliseconds, _heroDeathHost);
        if (_heroDeath.Stage != before)
        {
            _heroDeathStatus = $"{_heroDeath.Stage}{(_heroDeath.ResetRefusal is { } refused ? " (reset refused: " + refused + ")" : "")}{(_heroDeath.ResetAbandoned ? " (reset abandoned)" : "")}";
            GD.Print($"ARC-UI-026 hero death stage={_heroDeath.Stage} slide={_heroDeath.Slide?.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-"}"
                + $" shown={_heroDeath.Shown}{(_heroDeath.ResetRefusal is { } why ? " refused=" + why : "")}");
        }
        if (!_heroDeath.Covering && _heroDeathPanel is { IsOpen: true } panel) panel.Close();
        // ARC-RENDER-1171: the credits end over the menu they were opened from: its song, which the show stopped, starts again.
        if (before != AreaDeathStage.Watching && _heroDeath.Stage == AreaDeathStage.Watching && _heroDeath.Kind == AreaSlideKind.Credits && _mainMenu is { Root: AreaMenuWindow.Main }) StartMenuMusic();
    }

    /// <summary>ARC-RENDER-1171 (0x544640): the main menu's Credits button: the screen fades to black over the menu and the slides of script 999 show; the menu is there again after
    /// them. False, with the reason, when it did not start.</summary>
    private bool StartCredits(out string refusal)
    {
        refusal = "";
        if (CreditsRefusal() is { } why) { refusal = why; return false; }
        _heroDeathHost ??= new(this);
        // The original stops the music before the slides (PD6); the menu's own song is the viewer's (ARC-UI-139) and starts again when the credits end.
        StopMenuMusic();
        if (_heroDeath.StartCredits(_heroDeathHost))
        {
            GD.Print($"ARC-RENDER-1171 credits start queue={string.Join(",", _heroDeath.Queue)}");
            _heroDeathStatus = _heroDeath.Stage.ToString();
            return true;
        }
        StartMenuMusic();
        refusal = "another slide show is under way";
        return false;
    }

    /// <summary>ARC-RENDER-1171: why the credits cannot show (null: they can): no slide table of the shown game. A show under way is no reason to hide the button (the menu that follows a
    /// death's or an end game's reset opens while that show is still ending); <see cref="StartCredits"/> refuses it when the button is pressed.</summary>
    private string? CreditsRefusal()
    {
        var table = DeathSlides();
        return table.Loaded ? null : AreaMainMenu.NoCredits + ": " + table.Detail;
    }

    /// <summary>The script content of the shown module for the slide scripts (null without a game folder or a content stack).</summary>
    private protected Arcanum.Data.Scripts.ScriptContent? SlideScriptContent()
    {
        if (_arguments?.ModulePath is not { } module || SelfTestBootstrap) return null;
        if (AreaSoundCatalog() is null || _soundContent?.Stack is not { } stack) return null;
        if (_slideScripts is { } cached && cached.Module == module && ReferenceEquals(cached.Stack, stack)) return cached.Content;
        var content = Arcanum.Data.Scripts.ScriptContent.Over(stack);
        _slideScripts = (module, stack, content);
        return content;
    }

    /// <summary>ARC-RENDER-1171 (SS5, 0x57CDE0): a script's end game and play slides: the end-game show comes 50 ms later. False when a show is under way already.</summary>
    internal bool RequestEndGame()
    {
        if (!_heroDeath.RequestEndGame()) return false;
        GD.Print("ARC-RENDER-1171 end game requested");
        return true;
    }

    /// <summary>Any input while the death screen covers the game; true when it took it (it takes all).</summary>
    private bool HandleHeroDeathInput(InputEvent input)
    {
        if (!HeroDeathCovering) return false;
        // ARC-UI-028: the box's buttons take the mouse (a click elsewhere reaches no world under the modal screen); its keys act
        // on their press, as the quit box's (SF3).
        if (_heroDeath.Stage == AreaDeathStage.Asking)
        {
            if (input is InputEventMouse) return false;
            if (input is InputEventKey { Pressed: true, Echo: false } asked)
            {
                var routed = asked.Keycode != Key.None ? asked.Keycode : asked.PhysicalKeycode;
                var typed = asked.Unicode is > 0 and < 0x10000 ? char.ToUpperInvariant((char)asked.Unicode) : '\0';
                bool? yes = routed is Key.Enter or Key.KpEnter || typed == AreaMainMenu.YesLetter ? true
                    : routed == Key.Escape || typed == AreaMainMenu.NoLetter ? false : null;
                if (yes is { } answer) AnswerHeroDeath(answer, "key");
            }
            return true;
        }
        // The original ends a slide on a key's release and on the left, right and middle button releases (its mouse events 1, 3
        // and 5); presses do nothing (PD7). A press is taken all the same, so the world never sees it.
        var acted = input switch
        {
            InputEventKey { Pressed: false } key => _heroDeath.Input((key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode) == Key.Escape, _heroDeathHost!),
            InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left or MouseButton.Right or MouseButton.Middle } => _heroDeath.Input(false, _heroDeathHost!),
            _ => false,
        };
        if (acted) GD.Print($"ARC-UI-026 hero death input stage={_heroDeath.Stage}");
        return true;
    }

    /// <summary>Controller: confirm ends the slide, cancel the show (as a key and Escape).</summary>
    private void HandleHeroDeathPulse(IntentFrame intent)
    {
        if (_heroDeath.Stage == AreaDeathStage.Asking)
        {
            if (intent.Cancel) AnswerHeroDeath(false, "controller");
            else if (intent.Confirm) AnswerHeroDeath(true, "controller");
            return;
        }
        if (intent.Cancel) _heroDeath.Input(true, _heroDeathHost!);
        else if (intent.Confirm) _heroDeath.Input(false, _heroDeathHost!);
    }

    /// <summary>ARC-UI-028: the load box's answer.</summary>
    private void AnswerHeroDeath(bool yes, string by)
    {
        if (_heroDeathHost is null || !_heroDeath.Answer(yes, _heroDeathHost)) return;
        _heroDeathStatus = $"{_heroDeath.Stage}{(_heroDeath.Stage == AreaDeathStage.Asking && _heroDeath.LoadRefusal is { } refused ? " (load refused: " + refused + ")" : "")}";
        GD.Print($"ARC-UI-028 hero death answer={(yes ? "yes" : "no")} by={by} stage={_heroDeath.Stage}"
            + (_heroDeath.Stage == AreaDeathStage.Asking && _heroDeath.LoadRefusal is { } why ? " refused=" + why : ""));
    }

    /// <summary>The scene flow's start scene is there (the main menu opened, or the scene failed and shows why): the death's
    /// black screen fades in over it.</summary>
    private void HeroDeathSceneReady()
    {
        if (_heroDeathHost is null || _heroDeath.Stage != AreaDeathStage.Reset) return;
        _heroDeath.MenuReady(_heroDeathHost);
    }

    /// <summary>The slide table of the shown module, read once a module (none in the self-test or without a game folder).</summary>
    private protected AreaSlideTable DeathSlides()
    {
        if (_deathSlidesForSelfTest is { } synthetic) return synthetic;
        if (_arguments?.ModulePath is not { } module || SelfTestBootstrap) return AreaSlideTable.None("no game folder");
        if (_deathSlides is { } cached && cached.Module == module) return cached.Table;
        var table = AreaSoundCatalog() is not null && _soundContent?.Stack is { } stack ? AreaSlideTable.Load(stack)
            : AreaSlideTable.None("no content stack: " + (_soundContent?.Detail ?? "not opened"));
        GD.Print("ARC-UI-026 slide table " + table.Detail);
        _deathSlides = (module, table);
        return table;
    }

    private AreaDeathPanel DeathPanel()
    {
        if (_heroDeathPanel is null)
        {
            _heroDeathPanel = new AreaDeathPanel();
            AddChild(_heroDeathPanel);
            _heroDeathPanel.AnswerRequested += yes => WorldObservation(() => AnswerHeroDeath(yes, "button"));
        }
        return _heroDeathPanel;
    }

    /// <summary>ARC-WORLD-120: gives the death panel the dialog box's art of the shown module, read once a module; nothing without a
    /// game folder (the self-test) or when it did not read (the diagnostic box then asks).</summary>
    private void AttachDeathDialogArt(AreaDeathPanel panel)
    {
        if (DialogBoxArt() is { } art) panel.SetDialogArt(art);
    }

    /// <summary>ARC-DEV-334: gives the main and in-play menu panel the same dialog box art for its quit question.</summary>
    private void AttachMenuDialogArt(AreaMainMenuPanel panel)
    {
        if (DialogBoxArt() is { } art) panel.SetDialogArt(art);
    }

    /// <summary>ARC-WORLD-120: the original's dialog box art of the shown module, read once a module and shared by the death load
    /// question and the menu's quit question (ARC-DEV-334); null without a game folder (the self-test) or when it did not read.</summary>
    private protected AreaDialogBoxArt? DialogBoxArt()
    {
        var module = _arguments?.ModulePath;
        if (SelfTestBootstrap || module is null) return null;
        if (_dialogBoxContent is null || module != _dialogBoxModule)
        {
            _dialogBoxModule = module; _dialogBoxArt = null;
            _dialogBoxContent = AreaDialogBoxContent.Load(module);
            GD.Print("ARC-WORLD-120 dialog box art " + _dialogBoxContent.Detail);
        }
        if (_dialogBoxArt is { } built) return built;
        if (_dialogBoxContent.Font is null) return null;
        var art = _dialogBoxContent.Art;
        IReadOnlyList<Texture2D> Frames(int number) => [.. art[number].Frames.Select(frame => (Texture2D)PremultipliedTexture(frame))];
        return _dialogBoxArt = new AreaDialogBoxArt(Frames(AreaDialogBoxLayout.BackgroundArt)[0],
            new Dictionary<int, IReadOnlyList<Texture2D>> { [AreaDialogBoxLayout.AcceptArt] = Frames(AreaDialogBoxLayout.AcceptArt), [AreaDialogBoxLayout.CancelArt] = Frames(AreaDialogBoxLayout.CancelArt) },
            new AreaArtFontFace(art[AreaDialogBoxLayout.FontArt].Frames), _dialogBoxContent.LineHeight);
    }

    /// <summary>ARC-WORLD-120: the newest save of the session's hero (the details a save of it would record), null without a session or
    /// such a save.</summary>
    private protected string? DeadHeroSave()
    {
        if (_areaSession is not { } session) return null;
        var found = AreaSaveList.DeadHeroSave(session, SaveLibrary, out var listed, out var failure, out var hero);
        GD.Print($"ARC-WORLD-120 hero death save hero={hero?.HeroName} portrait={hero?.Portrait} listed={listed} list={failure} found={found?.Name ?? "-"}");
        return found?.Name;
    }

    private protected void StopDeathSound(ref ViewerAudioHandle? handle)
    {
        if (handle is { } playing) _audio?.Stop(playing);
        handle = null;
    }

    /// <summary>The viewer as the death's host.</summary>
    private protected sealed class DeathHost(TerrainViewerApp app) : IAreaDeathHost
    {
        public bool HeroDead => app._areaSession?.QueryHeroLife()?.Status.IsDead == true;
        // ARC-COMBAT-1741: the hero's dying goal on the table (it waits for the fall animation to play out).
        public bool HeroDying => app.ShownHeroRunsHost?.DownRun is { Bottom.Goal: Arcanum.Simulation.Goals.GoalType.Dying };
        public bool MenuOpen => app.MainMenuOpen || app.SaveListOpen || app._mainMenu is not null;
        public AreaSlideTable Slides => app.DeathSlides();
        public IReadOnlyList<int> SlideQueue(AreaSlideKind kind)
        {
            if (app._slideQueueForSelfTest is { } synthetic) return synthetic(kind);
            // ARC-SCRIPT-3645: with a shown map its use host runs and applies the script; the awards, float lines, creations and printed lines are then a use run's.
            var effects = app._readyArea is { } area ? app.UseScriptHost(area.Snapshot) : null;
            var result = AreaSlideScripts.Run(kind, app.SlideScriptContent(), app._areaSession, effects);
            if (effects is not null && result.Effects is { } used)
            {
                app.Awarded(effects, used);
                foreach (var entry in app.ScriptLineEntries(used.Printed)) app.PostMessage(entry, "script line");
            }
            GD.Print($"ARC-RENDER-1171 slide script {kind}: {result.Detail} queued={string.Join(",", result.Slides)}");
            return result.Slides;
        }
        public bool VoicePlaying => app._deathVoicePlayingForSelfTest is { } synthetic ? synthetic()
            : app._deathVoice is { } voice && app._audio?.IsPlaying(voice) == true;

        public void CloseWindows()
        {
            // The original closes its inventory window (with the loot and barter modes) before the slides (PD3); the rest closes
            // with the reset.
            app.EndInventory(); app.EndBarter();
        }

        public void CloseMenu()
        {
            app.EndSaveList(finished: true);
            app.EndMainMenu("the hero died");
        }

        public void Fade(bool toBlack, int milliseconds)
        {
            var panel = app.DeathPanel();
            if (toBlack && !panel.IsOpen)
            {
                panel.Open();
                // The world stands still under the screen: no walk, no held key, no world sound (the original's slide loop is modal).
                app.QuarantineWorld(); app._quickKeys.Reset(); app.StopWorldRoute("HERO_DEATH");
            }
            panel.Fade(toBlack, milliseconds);
        }

        public void BeginSlides()
        {
            // The original stops the music and loops the slides' music (PD6); the viewer stops every sound of the scene, whose
            // players stand still under the screen.
            app.StopSceneSound();
            if (app._audio is not { } audio || app.AreaSoundCatalog() is not { } catalog) return;
            var result = audio.Play(catalog.OpenPayload(catalog.ResolveFile(DeathSlidesMusic)), AudioChannel.Music,
                AudioVolumeRules.ChannelVolume(app._audioVolumes, AudioChannel.Music), loop: true);
            app._deathMusic = result.Handle;
            GD.Print($"ARC-UI-026 slides music {DeathSlidesMusic}: {result.Status}");
        }

        public bool ShowSlide(AreaSlidePair slide)
        {
            Image? image;
            if (app._deathPictureForSelfTest is { } synthetic) image = synthetic(slide);
            else
            {
                image = null;
                var bytes = app._soundContent?.Stack is { } stack ? AreaSlideTable.ReadFile(stack, slide.Image, MaxSlidePictureBytes, out var detail) : null;
                if (bytes is not null)
                {
                    image = new Image();
                    if (image.LoadBmpFromBuffer(bytes) != Error.Ok || image.IsEmpty()) image = null;
                }
                else GD.Print($"ARC-UI-026 slide {slide.Id} picture {slide.Image}: not read");
            }
            if (image is null) return false;
            app.DeathPanel().ShowPicture(ImageTexture.CreateFromImage(image));
            GD.Print($"ARC-UI-026 slide {slide.Id} picture {slide.Image} {image.GetWidth()}x{image.GetHeight()}");
            return true;
        }

        public bool StartVoice(AreaSlidePair slide)
        {
            app.StopDeathSound(ref app._deathVoice);
            if (app._deathVoiceForSelfTest is { } synthetic) return synthetic(slide);
            if (app._audio is not { } audio || app.AreaSoundCatalog() is not { } catalog) return false;
            var result = audio.Play(catalog.OpenPayload(catalog.ResolveFile(slide.Voice)), AudioChannel.Voice,
                AudioVolumeRules.ChannelVolume(app._audioVolumes, AudioChannel.Voice));
            app._deathVoice = result.Handle;
            GD.Print($"ARC-UI-026 slide {slide.Id} voice {slide.Voice}: {result.Status}");
            return result.Started;
        }

        public void EndSlide() => app.StopDeathSound(ref app._deathVoice);

        public void EndSlides()
        {
            app.StopDeathSound(ref app._deathVoice);
            app.StopDeathSound(ref app._deathMusic);
            app.DeathPanel().ShowPicture(null);
        }

        public LifecycleRuleProfile Rules => (app._areaSession?.Rules ?? GameRules.For(app._ruleMode)).Lifecycle;
        public string? HeroSave => app.DeadHeroSave();
        public bool LoadSettled => app._mapHandoff is null;

        public void Ask(string save, string? notice)
        {
            var details = app.SaveLibrary.List().Entries.FirstOrDefault(entry => string.Equals(entry.Name, save, StringComparison.Ordinal));
            var panel = app.DeathPanel();
            app.AttachDeathDialogArt(panel);
            // ARC-WORLD-120: the original's dialog box: the question, then the save's description, or a refused load's reason in its
            // place (the box holds four lines).
            if (panel.ShowDialog(AreaHeroDeath.LoadQuestion + "\n" + (notice ?? details?.DisplayDescription ?? save)))
            {
                GD.Print($"ARC-WORLD-120 hero death asks in the dialog box save={save}" + (notice is null ? "" : " notice=" + notice));
                return;
            }
            panel.ShowChoice(AreaHeroDeath.LoadQuestion, details is { } shown ? $"{shown.DisplayDescription} ({shown.Name})" : save,
                $"Yes  ({AreaMainMenu.YesLetter})", $"No  ({AreaMainMenu.NoLetter})", notice ?? "",
                "Y, Return or Yes loads this hero's last save; N, No or Escape ends the game to the main menu | diagnostic box (no game art; "
                + "Steamwoven setting, the original resets to the main menu)");
            GD.Print($"ARC-UI-028 hero death asks to load save={save}" + (notice is null ? "" : " notice=" + notice));
        }

        public void EndAsk() => app.DeathPanel().HideChoice();

        public string? LoadLastSave(string save)
        {
            // A window stream held under the death screen (it waits while a modal screen is up) would refuse the load for ever;
            // the load replaces the scene anyway.
            if (app._mapHandoff is { Kind: MapHandoffKind.Stream } stream)
            {
                app._loadCancellation?.Cancel();
                app.EndMapStream(stream);
                GD.Print("ARC-UI-028 hero death load dropped the window stream");
            }
            return app.LoadGame(app.SaveLibrary.Slot(save), "Death: last save ") ? null : app._quickSaveStatus ?? "the save was not loaded";
        }

        public string? Reset(out bool lasting)
        {
            // The original prints "DEATH: Resetting game!", resets the game and the interface and starts the main menu (PD8).
            GD.Print("ARC-UI-026 hero death: resetting the game");
            // No start scene known (no launch arguments, a start map the shown map does not know) never comes right by waiting;
            // a load or reset in progress does.
            lasting = app.StartSceneArguments(out _) is null;
            return app.BeginSceneFlow(SceneFlowKind.Menu, -1, "the hero died");
        }
    }
}
