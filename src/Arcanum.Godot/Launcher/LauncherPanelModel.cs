using Arcanum.Data.Content;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Pad;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// From the state to the screen and from a press to the host: which page shows, where the focus is, and what a press asks for. The words, the lines and the way between the pages are the model's.
public partial class LauncherPanel
{
    /// <summary>How long a value of the line Window rests before the window changes, so passing one over does not switch it.</summary>
    internal static readonly TimeSpan WindowRest = TimeSpan.FromMilliseconds(800);

    internal LauncherQuestionBox _question = null!;
    private LauncherScreen? _launcherScreen;
    private LauncherWay _way = new();
    private LauncherFocus? _focus;
    // The sentence in focus by its words: others may come before it.
    private string? _sentence;
    private LauncherWork? _work;
    private (LauncherFocus? Focus, string? Sentence, string? Target) _beforeWork;
    private LauncherSecondPress _quiet = null!;
    private int? _windowWanted;
    private (LauncherWindowMode, LauncherFullscreenKind?)? _windowStood;
    private long _windowSince;
    private string _dropped = "", _saidNow = "";
    private bool _drawing, _again, _grabbing;
    private Control? _keptShown;

    /// <summary>The device in hand: the pad while its signs are shown, else what made the last press.</summary>
    private LauncherHand Hand => Pad() is not null ? LauncherHand.Pad : _pressedWith is { } hand && hand != LauncherHand.Pad ? hand : LauncherHand.Mouse;

    /// <summary>The size of the text and the free edge of the game's options "Pad Text" and "Pad Margin"; they hold here for every device.</summary>
    internal PadLook Look { get; set { if (field == value) return; field = value; Draw(); } } = PadLook.Usual;

    /// <summary>Everything the pages are made from, as it is now; null before the screen was shown.</summary>
    internal LauncherState? State => _launcherScreen is not { } screen ? null : new(screen, AreaGameSettings.Defaults with
    {
        HdInterface = _hd.Hd, HdPackSource = _hd.Pack, WorldZoomStep = _hd.WorldZoom, HdScreen = _hd.Screen, HdEffects = _hd.Effects ?? HdEffects.Defaults,
    })
    {
        Hand = Hand, Pad = Pad() ?? Arcanum.Input.GlyphFamily.Xbox, Monitors = _monitors, Window = _windowWanted ?? ViewerFullscreen.Line(screen.Settings.Display, OS.GetName()), WorldZoomCap = _hd.WorldZoomCap,
        HdReads = _hd.Reads, HdProblem = _hd.Problem, Archive = _hdArchiveScreen, Update = _update, Build = Build, Fonts = _fonts.Choices, Folders = _folderPage.List,
        ThreadIgnored = RenderThreadRestart.Ignored(OperatingSystem.IsMacOS(), RenderingServer.GetCurrentRenderingDriverName()),
    };

    internal LauncherPage PageShown => _way.Page;
    internal IReadOnlyList<LauncherPrompt> PromptsNow { get; private set; } = [];
    internal LauncherFocus FocusNow => _focus ?? default;

    /// <summary>The page as it is now, the focus where it belongs and the prompts for it.</summary>
    private void Draw()
    {
        if (_launcherScreen is null || !Visible) return;
        if (_drawing) { _again = true; return; }
        _drawing = true;
        try { do { _again = false; DrawOnce(); } while (_again); }
        finally { _drawing = false; }
    }

    private void DrawOnce()
    {
        var state = State!;
        var work = LauncherModel.Work(state);
        FollowWork(work, state.Screen);
        var page = LauncherModel.Page(_way.Page, state);
        var focus = Settle(page, work);
        var kept = work is not null ? null : _way.Page switch { LauncherPage.HdEffects => _effects, LauncherPage.HdFonts => _fonts, LauncherPage.Steam => _steamGuide, _ => (Control?)null };
        if (kept is not null && focus.Spot != LauncherSpot.Tab) focus = InKept;
        (_focus, _sentence) = (focus, focus.Spot == LauncherSpot.Sentence ? page.Sentences[focus.At].Text : null);
        _saidNow = work is null ? page.Said : "";
        if (_saidNow.Length == 0) _dropped = "";
        Place(); // the sizes first: what is drawn takes them
        _effects.Set(_hd.Effects ?? HdEffects.Defaults, _busy);
        PromptsNow = Prompts(page, state, focus);
        _view.Show(new(page, state, _way.Tab, work, focus, _saidNow == _dropped ? "" : _saidNow, PromptsNow, kept, _way.Back(state, focus).Text));
        Place();
        _view.Cover(_folderPage.List is not null && _way.Page == LauncherPage.Folders);
        if (kept != _keptShown)
        {
            _keptShown = kept;
            _view._keptScroll.ScrollVertical = 0;
            if (kept is not null) FocusKept();
            PageTurned?.Invoke();
        }
        if (kept is null) TakeFocus();
        KeepGuide();
    }

    /// <summary>An installation has the screen to itself: the focus is on its Cancel, and afterwards where it was. A game that was unpacked or copied is chosen by itself, so Play is next.</summary>
    private void FollowWork(LauncherWork? work, LauncherScreen screen)
    {
        if (work?.Kind != _work?.Kind)
        {
            _quiet.Turned();
            if (_work is null) (_beforeWork.Focus, _beforeWork.Sentence) = (_focus, _sentence);
            if (work is not null) _focus = work.First;
            else
            {
                (_focus, _sentence) = (_beforeWork.Focus, _beforeWork.Sentence);
                if (_work is { Kind: LauncherWorkKind.Unpack or LauncherWorkKind.Copy } && screen.CanPlay && screen.Folder?.Path == _beforeWork.Target) { _way.Open(LauncherPage.Play); _focus = null; }
            }
        }
        if (work is not null) _beforeWork.Target = screen.Install?.Target ?? screen.Import?.Target;
        _work = work;
    }

    /// <summary>The focus on something that is there: what had it, else what stands in its place, else where the page begins.</summary>
    private LauncherFocus Settle(LauncherPageView page, LauncherWork? work)
    {
        if (work is not null) return _focus is { Spot: LauncherSpot.Play } && work.PlayStays && _launcherScreen!.CanPlay ? _focus.Value : work.First;
        if (_focus is not { } focus) return page.First;
        switch (focus.Spot)
        {
            case LauncherSpot.Tab: return focus;
            case LauncherSpot.Quit when page.Page == LauncherPage.Play: return focus;
            case LauncherSpot.Play when page.CanPlay: return focus;
            case LauncherSpot.Sentence when page.Page == LauncherPage.Play:
                for (var at = 0; at < page.Sentences.Count; at++) if (page.Sentences[at].Text == _sentence) return new(LauncherSpot.Sentence, at);
                return page.First;
            case LauncherSpot.Line or LauncherSpot.Choice or LauncherSpot.Action when page.Line(focus.Line) is { } line:
                var many = line.Refused.Length > 0 ? 0 : focus.Spot == LauncherSpot.Choice ? line.Choices.Count : line.Actions.Count;
                return focus.Spot == LauncherSpot.Line ? focus : many == 0 ? new(LauncherSpot.Line, Line: focus.Line) : focus with { At = Math.Min(focus.At, many - 1) };
            case LauncherSpot.Line or LauncherSpot.Choice or LauncherSpot.Action when page.Lines.Count > 0 && page.Page is LauncherPage.Game:
                // A folder that was chosen left the list of the others.
                return new(LauncherSpot.Line, Line: page.Lines[0].Key);
            default: return page.First;
        }
    }

    private void TakeFocus()
    {
        if (_question.Asked is not null || _view.Covered || _focus is not { } focus || _view.Row(focus) is not { Focused: false } row) return;
        _grabbing = true;
        try { row._button.GrabFocus(); }
        finally { _grabbing = false; }
    }

    /// <summary>The player moved the focus. While the mouse or a finger is down nothing is drawn, so what lies under it does not move away before it is lifted.</summary>
    private void FocusMoved(LauncherFocus to)
    {
        if (_grabbing) return;
        if (_focus is not { } from || from.Spot != to.Spot || from.Line != to.Line || from.At != to.At)
        {
            if (_focus?.Line != to.Line || to.Spot is not (LauncherSpot.Line or LauncherSpot.Choice or LauncherSpot.Action)) _dropped = _saidNow;
            if (_focus?.Line != to.Line) _view.DetailsFromTop();
        }
        _focus = to;
        if (to.Spot == LauncherSpot.Sentence && State is { } state) _sentence = LauncherModel.Page(_way.Page, state).Sentences.ElementAtOrDefault(to.At)?.Text;
        if (_pointerDown) _stale = true; else Draw();
    }

    /// <summary>Moves the focus for a press; what is on the screen follows with the next drawing.</summary>
    private void MoveTo(LauncherFocus to)
    {
        _focus = to;
        Draw();
    }

    /// <summary>Another page, with the focus on <paramref name="focus"/> or where the page begins.</summary>
    private void Go(Action turn, LauncherFocus? focus = null)
    {
        var was = _way.Page;
        turn();
        if (_way.Page == was && focus is null && _focus?.Spot != LauncherSpot.Tab) return;
        (_focus, _dropped) = (focus, _saidNow);
        _view.DetailsFromTop();
        Draw();
    }

    internal void Open(LauncherPage page) => Go(() => _way.Open(page, _focus ?? default));

    private void Turn(int by) => Go(() => _way.Turn(by));

    /// <summary>B, Esc and the button under a page: one step back, which ends nothing by itself. False when there is none.</summary>
    private bool StepBack()
    {
        if (State is not { } state) return false;
        switch (_way.Back(state, _focus ?? default).Kind)
        {
            case LauncherBackKind.ToCancel: MoveTo(new(LauncherSpot.Cancel)); return true;
            case LauncherBackKind.ToLine: MoveTo(new(LauncherSpot.Line, Line: _focus!.Value.Line)); return true;
            case LauncherBackKind.ToOpener:
                LauncherFocus? opener = null;
                Go(() => opener = _way.Return());
                if (opener is { } line) MoveTo(line);
                return true;
            case LauncherBackKind.ToPlay: Go(() => _way.Open(LauncherPage.Play)); return true;
            case LauncherBackKind.ToQuit: MoveTo(new(LauncherSpot.Quit)); return true;
            default: return false;
        }
    }

    private void Back() => StepBack();

    /// <summary>A press of a row, by whatever is in hand.</summary>
    private void Press(LauncherFocus at)
    {
        if (State is not { } state) return;
        _focus = at;
        var (page, was) = (LauncherModel.Page(_way.Page, state), _way.Page);
        switch (at.Spot)
        {
            case LauncherSpot.Tab: Go(() => _way.Open((LauncherPage)at.At)); break;
            case LauncherSpot.Play: StoreWindow(); PlayRequested?.Invoke(); break;
            case LauncherSpot.Quit: StoreWindow(); QuitRequested?.Invoke(); break;
            case LauncherSpot.Cancel: CancelWork(); break;
            case LauncherSpot.Sentence: if (page.Sentences.ElementAtOrDefault(at.At)?.Action is { } deals) Do(deals.Command); else Draw(); break;
            default:
                if (page.Line(at.Line) is { Refused.Length: 0 } line) PressLine(line, at); else Draw();
                break;
        }
        if (_way.Page != was) _quiet.Turned();
    }

    private void PressLine(LauncherLine line, LauncherFocus at)
    {
        if (at.Spot == LauncherSpot.Action) Do(line.Actions[at.At].Command);
        else if (at.Spot == LauncherSpot.Choice) Choose(line, at.At, rests: false);
        else if (line.Choices.Count > 0) MoveTo(new(LauncherSpot.Choice, Math.Max(0, line.Chosen), line.Key));
        else if (line.Opens is { } page) Open(page);
        else if (line.Actions.Count == 1) Do(line.Actions[0].Command);
        else if (line.Actions.Count > 1) MoveTo(new(LauncherSpot.Action, 0, line.Key));
        else Draw();
    }

    /// <summary>Takes a value of a line; the focus goes back to the line.</summary>
    /// <param name="rests">It was reached with left or right, so the next one may follow at once.</param>
    private void Choose(LauncherLine line, int at, bool rests)
    {
        if (line.Refused.Length > 0 || line.Choices[at] is not { Refused.Length: 0 } choice || at == line.Chosen && !choice.Asks) { Draw(); return; }
        Hear();
        _focus = new(LauncherSpot.Line, Line: line.Key);
        switch (line.Key.Id)
        {
            case LauncherLineId.Window:
                (_windowWanted, _windowSince, _windowStood) = (at, Clock.GetTimestamp(), WindowStored);
                if (!rests) StoreWindow();
                break;
            case LauncherLineId.WorldZoom: HdWorldZoomRequested?.Invoke(at); break;
            case LauncherLineId.PictureShape: HdScreenRequested?.Invoke((HdScreen)at); break;
            case LauncherLineId.Hd: HdRequested?.Invoke(at == 1); break;
            case LauncherLineId.HdSource: HdPackRequested?.Invoke((HdPackSourceMode)at); break;
            case LauncherLineId.LookForBuilds: LookForUpdatesRequested?.Invoke(at == 1); break;
            default: if (choice.Stores is { } stores) ChoiceRequested?.Invoke(stores); break;
        }
        Draw();
    }

    private (LauncherWindowMode, LauncherFullscreenKind?)? WindowStored => _launcherScreen is { Settings.Display: var display } ? (display.WindowMode, display.Kind) : null;

    /// <summary>F11 changed the window while a value rested: the later press counts.</summary>
    private void DropWindow() { if (_windowWanted is not null && _windowStood != WindowStored) _windowWanted = null; }

    /// <summary>The window takes the value that rested in its line.</summary>
    private void StoreWindow()
    {
        if (_windowWanted is not { } wanted) return;
        _windowWanted = null;
        WindowRequested?.Invoke(wanted switch { 0 => LauncherFullscreenKind.Exclusive, 1 => LauncherFullscreenKind.Borderless, _ => null });
    }

    private void Do(LauncherCommand command)
    {
        Hear();
        switch (command.Ask)
        {
            case LauncherAsk.Play: StoreWindow(); PlayRequested?.Invoke(); break;
            case LauncherAsk.Open: Open(command.Page); break;
            case LauncherAsk.ToLine: Go(() => _way.Open(command.Page), new(LauncherSpot.Line, Line: new(command.Line))); break;
            case LauncherAsk.ChooseFolder: OpenDialog(_dialog, _knownFolder, fits: folder => GameFolderLocator.Choose(folder).Ready); break;
            case LauncherAsk.UseCandidate: CandidateRequested?.Invoke(command.Number); break;
            case LauncherAsk.UnpackInstaller: InstallRequested?.Invoke(); break;
            case LauncherAsk.InstallHd: HdArchivePressed?.Invoke(); break;
            case LauncherAsk.ChooseHdArchives: OpenDialog(_hdFolderDialog, _hdArchiveScreen?.Watched ?? _hdFolderDialog.CurrentDir); break;
            case LauncherAsk.ForgetHdArchives: HdArchiveFolderChosen?.Invoke(null); break;
            case LauncherAsk.DownloadBuild or LauncherAsk.RestartBuild: UpdateActionRequested?.Invoke(); break;
            case LauncherAsk.OpenBuildPage: UpdatePageRequested?.Invoke(); break;
            case LauncherAsk.Reset:
                if (_launcherScreen is { } screen) _question.Ask(LauncherModel.ResetQuestionOf(screen), () => { _windowWanted = null; ResetRequested?.Invoke(); }, () => _work is null);
                break;
            default: throw new NotSupportedException($"{command.Ask} belongs to a page with controls of its own.");
        }
        Draw();
    }

    /// <summary>What a press says now is heard, also the same failure again.</summary>
    private void Hear() { if (_hd.Problem.Length > 0 || _launcherScreen?.Trouble != LauncherTrouble.None) _dropped = ""; }

    private void CancelWork()
    {
        switch (_work)
        {
            case { CanStop: false } or null: return;
            case { Kind: LauncherWorkKind.Hd }: HdArchivePressed?.Invoke(); break;
            case { Kind: LauncherWorkKind.Build }: UpdateActionRequested?.Invoke(); break;
            default: AskStop(null, () => CancelInstallRequested?.Invoke()); break;
        }
    }

    /// <summary>Asks before the work under way is stopped; the box goes by itself when the work ends or comes to the part that is not cut off.</summary>
    /// <param name="kind">Null for whatever holds the whole screen: the unpacking, the copy or the game data.</param>
    internal void AskStop(LauncherWorkKind? kind, Action stop)
    {
        if (Running() is not { CanStop: true } work) return;
        _question.Ask(work.Question, stop, () => Running() is { CanStop: true } now && now.Kind == work.Kind);

        LauncherWork? Running() => _launcherScreen is not { } screen ? null
            : LauncherWork.UnderWay(screen, _hdArchiveScreen, _update).FirstOrDefault(work => kind is null ? screen.Busy : work.Kind == kind);
    }

    private IReadOnlyList<LauncherPrompt> Prompts(LauncherPageView page, LauncherState state, LauncherFocus focus)
    {
        var prompts = LauncherPrompts.Of(page, state, _way, focus, _question.Asked);
        if (prompts.Count == 0 || _question.Asked is not null) return prompts;
        // A page with controls of its own: what they do stands on them.
        var (accept, back) = state.Hand == LauncherHand.Pad ? (Arcanum.Input.ControllerGlyphs.Label(state.Pad, Arcanum.Input.ControllerButtons.A), Arcanum.Input.ControllerGlyphs.Label(state.Pad, Arcanum.Input.ControllerButtons.B)) : ("Enter", "Esc");
        if (_openList is not null) return [new([accept], "Choose"), new([back], "Close")];
        var own = focus == InKept || state.Folders is not null && _folderPage.OnCancel;
        return own ? [new([accept], state.Folders is null ? "Choose" : "Cancel"), .. prompts.Where(prompt => prompt.Signs[0] != accept)] : prompts;
    }
}
