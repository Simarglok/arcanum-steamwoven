using Arcanum.Data.Content;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-UI-143, ARC-UI-2174: the HD lines of the launcher screen: HD (Off or On: the HD interface art and fonts and the relit lighting together),
/// the HD pack source (where the interface pack is read from) and the world zoom of the Steamwoven interface (shown only with HD On), with the note
/// saying what the next start reads. ARC-UI-3142: HD On is the Steamwoven interface and HD Off the Original look; the generated-interface row is retired. The host keeps the settings, the screen only shows and asks.</summary>
public readonly record struct LauncherHdLines(bool Hd, HdPackSourceMode Pack, string Note, int WorldZoom = 0, int WorldZoomCap = SteamwovenWorldZoom.MaxStep, HdEffects? Effects = null, HdScreen Screen = HdScreen.Full, string Reads = "", string Problem = "");

/// <summary>
/// ARC-UI-014: the launcher screen before the original main menu (research ARC-RES-074 task 2): why it shows, the settings file's
/// state, the game folder with its check in words, the ready candidates, "Choose folder…" (the system's folder dialog), the rule mode
/// (Steamwoven, Original), "show this screen at every start", and Play, Reset settings and Quit. ARC-UI-3432: the lines scroll when
/// the viewport is lower or narrower than they are, so every control and the whole help text stay reachable. The app owns the
/// <see cref="LauncherScreen"/> and renders it again after every change. The project's own look; it is not part of the original's menu.
/// </summary>
public partial class LauncherPanel : CanvasLayer
{
    private ColorRect _backdrop = null!;
    internal PanelContainer _panel = null!;
    internal ScrollContainer _scroll = null!;
    internal VBoxContainer _contents = null!;
    internal Label _hint = null!;
    /// <summary>ARC-UI-3432: wide enough that the whole screen, the help text included, fits a 1280x800 viewport without scrolling.</summary>
    private const float MaxPanelWidth = 960;
    private const int PanelMarginY = 16, ScreenMargin = 24, HintFontSize = 14;
    internal Label _reason = null!;
    internal Label _file = null!;
    internal Label _folder = null!;
    private VBoxContainer _candidates = null!;
    internal HBoxContainer _rules = null!;
    internal HBoxContainer _window = null!;
    internal CheckBox _showAtStart = null!;
    internal CheckBox _debugMode = null!;
    private CheckBox _holdToQuit = null!;
    internal CheckBox _renderThread = null!;
    internal CheckBox _skipStartupMovies = null!;
    internal HBoxContainer _hd1 = null!;
    internal HBoxContainer _hdZoom = null!;
    internal LauncherPages _pages = null!;
    internal readonly LauncherHdEffectsPage _effects = new();
    internal readonly LauncherHdFontsPage _fonts = new();
    internal LauncherSettings _shown = LauncherSettings.Defaults;
    internal HBoxContainer _hdPack = null!;
    internal OptionButton _screen = null!;
    private HBoxContainer _screenPart = null!;
    internal OptionButton _monitor = null!;
    private Label _monitorLabel = null!;
    private Control _monitorGap = null!;
    private LauncherMonitorList _monitors = LauncherMonitorList.Empty;
    internal Label _hdNote = null!;
    private LauncherHdLines _hd = new(false, HdPackSourceMode.Auto, "");
    private Button _play = null!;
    private Button _choose = null!;
    internal Button _install = null!;
    internal Button _cancelInstall = null!;
    private Button _reset = null!;
    internal Label _notice = null!;
    private FileDialog _dialog = null!;
    private FileDialog _installerDialog = null!;
    private FileDialog _targetDialog = null!;
    private string? _installerPath;
    internal bool _busy;
    private bool _rendering;
    public event Action<int>? CandidateRequested;
    /// <summary>The screen was shown with its present state; the screen was closed.</summary>
    internal event Action? Rendered, Closed;
    public event Action<string>? FolderChosen;
    /// <summary>Another value of one of the launcher's own settings (rules, monitor, show at start, movies, drawing thread, hold to quit, debug mode); the host stores it at once. (ARC-UI-6743)</summary>
    internal event Action<Func<LauncherSettings, LauncherSettings>>? ChoiceRequested;
    /// <summary>ARC-UI-143, ARC-UI-2174: the HD line asked for Off or On (true), the HD pack line for a source. ARC-UI-3142: HD On is the Steamwoven interface; there is no generated-interface line.</summary>
    public event Action<bool>? HdRequested;
    public event Action<HdPackSourceMode>? HdPackRequested;
    /// <summary>The world zoom row asked for 0 (auto) or a whole step. (ARC-UI-3059)</summary>
    public event Action<int>? HdWorldZoomRequested;
    /// <summary>The list beside the monitor asked for a part of the window. (ARC-UI-6535)</summary>
    public event Action<HdScreen>? HdScreenRequested;
    /// <summary>The window line asked for fullscreen of a kind, or for a window (null); the host switches the window and stores the choice at once, as F11 does. (ARC-UI-6650)</summary>
    public event Action<LauncherFullscreenKind?>? WindowRequested;
    /// <summary>ARC-DEV-074: "Install from GOG installer…" pressed; the host checks the tool, then calls <see cref="PickInstaller"/>.</summary>
    public event Action? InstallRequested;
    /// <summary>The installer file and the empty folder to unpack into were picked.</summary>
    public event Action<string, string>? InstallChosen;
    public event Action? CancelInstallRequested;
    /// <summary>ARC-DEV-3515: "Install from Steam…" shows or hides its panel.</summary>
    public event Action? SteamGuideRequested;
    public event Action? SteamConsoleRequested;
    public event Action? SteamCopyRequested;
    /// <summary>"Import the download" pressed; the host finds the downloaded depot and copies it.</summary>
    public event Action? SteamImportRequested;
    /// <summary>The downloaded folder was picked ("My download is somewhere else…").</summary>
    public event Action<string>? SteamSourceChosen;
    /// <summary>ARC-DEV-3519: the new or empty folder to copy into was picked.</summary>
    public event Action<string>? SteamTargetChosen;
    public event Action? PlayRequested;
    public event Action? ResetRequested;
    public event Action? QuitRequested;
    public bool IsOpen => Visible;
    private void Choose(Func<LauncherSettings, LauncherSettings> change) { if (!_rendering) ChoiceRequested?.Invoke(change); }
    private void ChooseMonitor(int index) => Choose(settings => settings with { Display = settings.Display with { Monitor = _monitors.Lines[index].Choice } });
    internal void MonitorForSelfTest(int index) => ChooseMonitor(index);
    internal static string Chosen(HBoxContainer row) => row.GetChildren().OfType<Button>().FirstOrDefault(button => button is not CheckBox && button.ButtonPressed)?.Text ?? "none";
    internal void HdWorldZoomForSelfTest(int step) => HdWorldZoomRequested?.Invoke(step);
    internal void HdScreenForSelfTest(HdScreen screen) => HdScreenRequested?.Invoke(screen);
    internal void HdForSelfTest(bool on) => HdRequested?.Invoke(on);
    internal void HdPackForSelfTest(HdPackSourceMode mode) => HdPackRequested?.Invoke(mode);
    internal bool PlayEnabledForSelfTest => !_play.Disabled;
    internal void ChooseForSelfTest(string path) => FolderChosen?.Invoke(path);
    internal void RulesForSelfTest(RuleMode mode) => Choose(settings => settings with { Rules = mode });
    internal void ShowAtStartForSelfTest(bool show) => _showAtStart.ButtonPressed = show;
    internal void DebugModeForSelfTest(bool on) => _debugMode.ButtonPressed = on;
    internal void HoldToQuitForSelfTest(bool on) => _holdToQuit.ButtonPressed = on;
    internal void RenderThreadForSelfTest(bool on) => _renderThread.ButtonPressed = on;
    internal void SkipStartupMoviesForSelfTest(bool on) => _skipStartupMovies.ButtonPressed = on;
    internal void InstallRequestForSelfTest() => InstallRequested?.Invoke();
    internal void InstallForSelfTest(string installer, string target) => InstallChosen?.Invoke(installer, target);
    internal void CancelInstallForSelfTest() => CancelInstallRequested?.Invoke();
    internal void PlayForSelfTest() => PlayRequested?.Invoke();
    internal void ResetForSelfTest() => ResetRequested?.Invoke();

    public override void _Ready()
    {
        Layer = 5;
        _backdrop = new ColorRect { Name = "LauncherBackdrop", Color = new Color(.06f, .05f, .04f, 1f), MouseFilter = Control.MouseFilterEnum.Stop };
        AddChild(_backdrop);
        _backdrop.AddChild(ViewerBuild.MakeLabel()); // ARC-DEV-047: which build this is
        MakePadLine();
        _panel = new PanelContainer { Name = "Launcher", MouseFilter = Control.MouseFilterEnum.Stop };
        var paper = new StyleBoxFlat
        {
            BgColor = new Color(232 / 255f, 222 / 255f, 196 / 255f, .98f),
            ContentMarginLeft = 24, ContentMarginRight = 24, ContentMarginTop = PanelMarginY, ContentMarginBottom = PanelMarginY,
        };
        _panel.AddThemeStyleboxOverride("panel", paper);
        AddChild(_panel);
        MakeFolderPage(paper);
        // Both directions scroll (the default modes), so a row wider than a narrow viewport does not push the panel out of it.
        // Every control takes the focus (the engine's default), so Tab, the arrows and a gamepad's cross reach it and Enter, Space or the pad's lower
        // button presses it; the lines scroll along.
        _scroll = new ScrollContainer { Name = "Scroll", FollowFocus = true, Theme = FocusTheme(_focusFrame) };
        _panel.AddChild(_scroll);
        var contents = _contents = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; _scroll.AddChild(contents);
        var dark = new Color(.15f, .1f, .05f);
        Label Line(Color color) => new() { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = color };
        _pages = new LauncherPages(LauncherModel.Title, dark);
        _reason = Line(dark); _file = Line(new Color(.3f, .3f, .3f)); _folder = Line(new Color(.1f, .1f, .1f));
        _candidates = new VBoxContainer { Name = "Candidates" };
        _choose = MakeButton("ChooseFolder", "Choose folder…", () => OpenDialog(_dialog, _knownFolder, fits: folder => GameFolderLocator.Choose(folder).Ready));
        // ARC-DEV-074: the GOG offline installer, unpacked with innoextract into a folder the player picks; Cancel shows while it runs.
        _install = MakeButton("InstallFromInstaller", "Install from GOG installer…", () => InstallRequested?.Invoke());
        _install.CustomMinimumSize = new Vector2(220, 30);
        _cancelInstall = MakeButton("CancelInstall", "Cancel unpacking", () => AskStop(null, () => CancelInstallRequested?.Invoke()));
        _cancelInstall.Visible = false;
        var chooseRow = new HBoxContainer { Name = "ChooseRow" };
        chooseRow.AddChild(_choose); chooseRow.AddChild(_install); chooseRow.AddChild(MakeSteamButton()); chooseRow.AddChild(_cancelInstall);
        MakeSteamGuide(dark);
        _rules = new HBoxContainer { Name = "Rules" };
        _rules.AddChild(new Label { Text = "Rules:", Modulate = dark, CustomMinimumSize = new Vector2(120, 30), VerticalAlignment = VerticalAlignment.Center });
        foreach (var mode in Enum.GetValues<RuleMode>())
        {
            var button = MakeButton(mode.ToString(), mode.ToString(), () => Choose(settings => settings with { Rules = mode }));
            button.ToggleMode = true;
            _rules.AddChild(button);
        }
        // Beside the rules: a line of its own does not fit 1280x800 with HD On. (ARC-UI-6650)
        _window = MakeChoiceRow("Window", "Window:", dark, ["Fullscreen", "Fullscreen (Windowed)", "Windowed"],
            index => WindowRequested?.Invoke(index switch { 0 => LauncherFullscreenKind.Exclusive, 1 => LauncherFullscreenKind.Borderless, _ => null }), labelWidth: 64, width: 100);
        _window.GetChild<Button>(1).TooltipText = "The game alone on the screen; the system's bars stay away.";
        var borderless = _window.GetChild<Button>(2);
        borderless.CustomMinimumSize = new Vector2(190, 30);
        borderless.TooltipText = "A window without borders over the whole screen: the system's bars and overlays can come over the game.";
        var rulesRow = new HBoxContainer { Name = "RulesRow" };
        rulesRow.AddThemeConstantOverride("separation", 16);
        rulesRow.AddChild(_rules); rulesRow.AddChild(_window);
        _showAtStart = new CheckBox { Name = "ShowAtStart", Text = "Show this screen at every start", Modulate = dark };
        _showAtStart.Toggled += on => Choose(settings => settings with { ShowAtStart = on });
        // ARC-UI-3453 (owner request 2026-11-27): the original always plays them, so off by default.
        _skipStartupMovies = new CheckBox { Name = "SkipStartupMovies", Text = "Skip the three start-up movies before the main menu", Modulate = dark };
        _skipStartupMovies.Toggled += on => Choose(settings => settings with { SkipStartupMovies = on });
        // ARC-DEV-2270: a close request (Cmd+Q, Alt+F4, the window's close button) asks the original's quit question; holding the key quits at once.
        _holdToQuit = new CheckBox { Name = "HoldToQuit", Text = "Hold Cmd+Q (Alt+F4) to quit without the question", Modulate = dark };
        _holdToQuit.Toggled += on => Choose(settings => settings with { HoldToQuit = on });
        // ARC-RENDER-3420: the engine's separate rendering thread; Play restarts the game once to apply it.
        _renderThread = new CheckBox
        {
            // ARC-DEV-4696: the text says when the setting is not applied; the box still shows and changes the stored value.
            Name = "RenderThread",
            Text = RenderThreadRestart.Label(RenderThreadRestart.Ignored(OperatingSystem.IsMacOS(), RenderingServer.GetCurrentRenderingDriverName())),
            Modulate = dark,
        };
        _renderThread.Toggled += on => Choose(settings => settings with { SeparateRenderThread = on });
        // ARC-DEV-050: a development aid, never gameplay; stored, so it stays on until it is turned off here.
        _debugMode = new CheckBox
        {
            Name = "DebugMode", Text = "Debug mode: every world-map area open, teleport from the world map (W); not gameplay",
            Modulate = new Color(.45f, .1f, .05f),
        };
        _debugMode.Toggled += on => Choose(settings => settings with { DebugMode = on });
        // ARC-UI-143, ARC-UI-2174, ARC-UI-3142: the HD lines (HD, HD pack, world zoom: the saved settings, no longer in the options window since ARC-UI-146), before the game starts.
        _hd1 = MakeChoiceRow("Hd", "HD:", dark, ["Off", "On"], index => HdRequested?.Invoke(index == 1));
        _hdPack = MakeChoiceRow("HdPack", "HD pack:", dark, ["Auto", "Game", "Custom"], index => HdPackRequested?.Invoke((HdPackSourceMode)index));
        var hdArchiveMessage = MakeHdArchive(_hdPack, dark);
        _hdZoom = MakeChoiceRow("HdWorldZoom", "World zoom:", dark, ["Auto", "1x", "2x", "3x", "4x"], index => HdWorldZoomRequested?.Invoke(index));
        // ARC-UI-5789: the monitor, a drop-down at the end of the HD row (a row of its own does not fit 1280x800 with HD On); hidden with one monitor.
        _monitorLabel = new Label { Text = "Monitor:", Modulate = dark, CustomMinimumSize = new Vector2(80, 30), VerticalAlignment = VerticalAlignment.Center };
        _monitor = new OptionButton
        {
            Name = "Monitor", CustomMinimumSize = new Vector2(300, 30), ClipText = true, FitToLongestItem = false,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, TooltipText = "The monitor the game opens on.",
        };
        _monitor.ItemSelected += index => ChooseMonitor((int)index);
        _hd1.AddThemeConstantOverride("separation", 4);
        _screenPart = new HBoxContainer { Name = "ScreenPart" };
        _screenPart.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0) });
        _screenPart.AddChild(new Label { Text = "Screen:", Modulate = dark, CustomMinimumSize = new Vector2(56, 30), VerticalAlignment = VerticalAlignment.Center });
        _screen = new OptionButton { Name = "HdScreen", CustomMinimumSize = new Vector2(136, 30), TooltipText = "Full width: the world fills the window. Original 4:3: the original's screen with black bars. Holds for mouse and keyboard: with the gamepad interface (A Direct) the game always fills the window." };
        foreach (var text in new[] { "Full width", "Original 4:3" }) _screen.AddItem(text);
        _screen.ItemSelected += index => { if (!_rendering) HdScreenRequested?.Invoke((HdScreen)index); };
        _screenPart.AddChild(_screen);
        _hd1.AddChild(_screenPart);
        _hd1.AddChild(_monitorGap = new Control { Name = "MonitorGap" });
        _hd1.AddChild(_monitorLabel); _hd1.AddChild(_monitor);
        _hdNote = Line(new Color(.3f, .3f, .3f));
        // ARC-UI-3453: the two start options share one row, so the screen still fits 1280x800 with HD On (ARC-UI-3432).
        var startRow = new HBoxContainer { Name = "StartRow" };
        startRow.AddThemeConstantOverride("separation", 32);
        startRow.AddChild(_showAtStart); startRow.AddChild(_skipStartupMovies);
        var actions = new HBoxContainer();
        _play = MakeButton("Play", "Play", () => PlayRequested?.Invoke());
        actions.AddChild(_play);
        _reset = MakeButton("Reset", "Reset settings", () => ResetRequested?.Invoke());
        actions.AddChild(_reset);
        actions.AddChild(_quit = MakeButton("Quit", "Quit", () => QuitRequested?.Invoke()));
        AddUpdateLine(actions, dark);
        _notice = Line(new Color(.45f, .1f, .05f));
        _notice.Visible = false;
        var hint = _hint = Line(new Color(.3f, .3f, .3f));
        hint.AddThemeFontSizeOverride("font_size", HintFontSize);
        hint.Text = "Steamwoven is the original game with the recorded fixes; Original keeps the retail 1.0.7.4 rules, bugs included. The rules can also be switched in play in Options. "
                    + "HD On is the Steamwoven interface with HD art, fonts and light; H in the game then shows the Original look for that run only. HD Off is the pure Original look, and the game cannot switch HD on. "
                    + "Every choice is saved at once (the HD pack applies from the next start); Reset settings leaves the game folder, the monitor and HD alone. " + LauncherModel.HowToOpen(LauncherHand.Mouse) + " "
                    + "The game folder is only read, never written; if the original game never ran, the first Play prepares its prototype files (about half a minute). "
                    + "\"Install from GOG installer…\" unpacks setup_arcanum_….exe with the free innoextract tool into a new folder.";
        var settings = new VBoxContainer { Name = "SettingsPage" };
        foreach (var control in new Control[] { _reason, _file, _folder, _candidates, chooseRow, _steamGuide, rulesRow, _hd1, _hdPack, _hdFolder, hdArchiveMessage, _hdZoom, _hdNote, startRow, MakeQuitRow(dark), _renderThread, _debugMode }) settings.AddChild(control);
        _pages.Add("Settings", "Settings", settings, ofHd: false);
        _pages.Add("HdEffects", "HD effects", _effects, ofHd: true);
        _pages.Add("HdFonts", "HD fonts", _fonts, ofHd: true);
        foreach (var control in new Control[] { _pages, actions, _updateMessage, _notice, new Control { Name = "HintGap", CustomMinimumSize = new Vector2(0, 8) }, hint }) contents.AddChild(control);
        LinkRow([.. _rules.GetChildren().Concat(_window.GetChildren()).OfType<Button>()]); // the engine's own search leaves the row for a line above
        RenderUpdate();
        _dialog = new FileDialog
        {
            Name = "ChooseGameFolder", FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true,
            Title = "Choose the folder of the installed game",
        };
        _dialog.DirSelected += path => { DialogOpen = false; FolderChosen?.Invoke(path); };
        _dialog.Canceled += () => DialogOpen = false;
        AddChild(_dialog);
        _installerDialog = new FileDialog
        {
            Name = "ChooseInstaller", FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true,
            Title = "Choose the GOG offline installer of Arcanum (setup_arcanum_….exe)",
        };
        _installerDialog.AddFilter("*.exe", "GOG offline installer");
        _targetDialog = new FileDialog
        {
            Name = "ChooseUnpackFolder", FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true,
            Title = "Choose a new or empty folder to unpack the game into",
        };
        _installerDialog.FileSelected += path =>
        {
            _installerPath = path;
            // Deferred: the next native dialog opens after this one has closed.
            Callable.From(() => OpenDialog(_targetDialog, System.IO.Path.GetDirectoryName(path), "Arcanum", _askedInList, folder => GogInstallerUnpacker.CheckTarget(folder) is null)).CallDeferred();
        };
        _installerDialog.Canceled += () => DialogOpen = false; // a picked file leaves it set: the folder dialog follows
        _targetDialog.Canceled += () => DialogOpen = false;
        _targetDialog.DirSelected += path => { DialogOpen = false; if (_installerPath is { } installer) InstallChosen?.Invoke(installer, path); _installerPath = null; };
        AddChild(_installerDialog); AddChild(_targetDialog);
        AddChild(_question = new LauncherQuestionBox(paper, _scroll.Theme, Clock));
        GetViewport().SizeChanged += ResizePanel;
        VisibilityChanged += () => PadAccepts(Visible);
        ResizePanel(); Hide();
    }

    /// <summary>A file or folder dialog of the screen is open: no Steam import starts by itself behind it (ARC-DEV-3519).</summary>
    public bool DialogOpen { get; internal set; }

    /// <summary>Opens the installer file dialog, then the folder dialog; <see cref="InstallChosen"/> follows both choices.</summary>
    public void PickInstaller()
    {
        _installerPath = null;
        OpenDialog(_installerDialog, Downloads());
    }

    /// <summary>A label and one toggle button for each choice (like the Rules row); pressing one asks for its index.</summary>
    internal static HBoxContainer MakeChoiceRow(string name, string label, Color color, string[] choices, Action<int> chosen, int labelWidth = 120, int width = 120)
    {
        var row = new HBoxContainer { Name = name };
        row.AddChild(new Label { Text = label, Modulate = color, CustomMinimumSize = new Vector2(labelWidth, 30), VerticalAlignment = VerticalAlignment.Center });
        for (var i = 0; i < choices.Length; i++)
        {
            var index = i;
            var button = MakeButton(name + i, choices[i], () => chosen(index));
            button.ToggleMode = true;
            button.CustomMinimumSize = new Vector2(width, 30);
            row.AddChild(button);
        }
        return row;
    }

    /// <summary>Presses the chosen button of a choice row, and turns the row off or on; lists and boxes that share the row are left alone.</summary>
    internal static void MarkChoice(HBoxContainer row, int chosen, bool disabled)
    {
        var at = 0;
        foreach (var button in row.GetChildren().OfType<Button>().Where(button => button is { ToggleMode: true } and not (OptionButton or CheckBox)))
        {
            button.ButtonPressed = at++ == chosen;
            button.Disabled = disabled;
            // The chosen one is seen on a row that takes no choice too.
            if (button.ButtonPressed) button.AddThemeStyleboxOverride("disabled", ChosenOff); else button.RemoveThemeStyleboxOverride("disabled");
            if (button.ButtonPressed) button.AddThemeColorOverride("font_disabled_color", Colors.White); else button.RemoveThemeColorOverride("font_disabled_color");
        }
    }

    private static readonly StyleBoxFlat ChosenOff = new() { BgColor = new Color(.5f, .47f, .42f), CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3 };

    /// <summary>The HD lines to show; the next <see cref="Render"/> (or <see cref="RenderHd"/>) draws them.</summary>
    public LauncherHdLines Hd { get => _hd; set { _hd = value; RenderHd(); } }

    /// <summary>ARC-UI-5789: the monitor list to show; not touched while it stays the same, so an open drop-down keeps.</summary>
    public LauncherMonitorList Monitors
    {
        get => _monitors;
        set
        {
            var same = _monitors.Lines.SequenceEqual(value.Lines);
            _monitors = value;
            if (!same) { _monitor.Clear(); foreach (var line in value.Lines) _monitor.AddItem(line.Text); }
            if (value.Shown) _monitor.Select(value.Chosen);
            _monitor.Visible = _monitorLabel.Visible = value.Shown;
        }
    }

    private void RenderHd()
    {
        if (_hd1 is null) return;
        var was = _rendering; _rendering = true;
        var busy = _busy || HdArchiveWorks;
        try
        {
            MarkChoice(_hd1, _hd.Hd ? 1 : 0, busy);
            MarkChoice(_hdPack, (int)_hd.Pack, busy);
            RenderHdArchive();
            // ARC-UI-3059, ARC-UI-3142: the world zoom is read only with HD On (the Steamwoven interface), so its row shows only then; the steps above the window's cap are not offered (Auto is index 0, step n is index n).
            _hdZoom.Visible = _hd.Hd;
            MarkChoice(_hdZoom, Math.Clamp(_hd.WorldZoom, 0, SteamwovenWorldZoom.MaxStep), busy);
            var zoomIndex = 0;
            foreach (var button in _hdZoom.GetChildren().OfType<Button>().Where(button => button is not CheckBox)) { button.Disabled |= zoomIndex > _hd.WorldZoomCap; zoomIndex++; }
            _effects.Set(_hd.Effects ?? HdEffects.Defaults, busy);
            _pages.OfferHd(_hd.Hd && !HdArchiveWorks); // their samples would hold files of the old HD
            _screenPart.Visible = _hd.Hd;
            _screen.Select((int)_hd.Screen);
            _screen.Disabled = busy;
            // The list of the screen takes its room from the monitor's, so the row keeps the panel's width.
            _monitorGap.CustomMinimumSize = new Vector2(_hd.Hd ? 8 : 32, 0);
            _monitorLabel.CustomMinimumSize = new Vector2(_hd.Hd ? 64 : 80, 30);
            _monitor.CustomMinimumSize = new Vector2(_hd.Hd ? 204 : 300, 30);
            _hdNote.Text = _hd.Note;
            _hdNote.Visible = _hd.Note.Length > 0;
        }
        finally { _rendering = was; }
        ResizePanel();
    }

    internal static Button MakeButton(string name, string text, Action action)
    {
        var button = new Button { Name = name, Text = text, CustomMinimumSize = new Vector2(120, 30) };
        button.Pressed += action;
        return button;
    }

    public void Render(LauncherScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        _rendering = true;
        try
        {
            Show();
            _launcherScreen = screen;
            _reason.Text = screen.ReasonText;
            _file.Text = screen.FileText;
            _folder.Text = screen.FolderText;
            _knownFolder = screen.Folder?.Path ?? screen.Candidates.FirstOrDefault()?.Path;
            foreach (var child in _candidates.GetChildren()) { _candidates.RemoveChild(child); child.QueueFree(); }
            for (var i = 0; i < screen.Candidates.Count; i++)
            {
                var index = i;
                var candidate = screen.Candidates[i];
                if (candidate.Path == screen.Folder?.Path) continue;
                var button = MakeButton("Candidate" + i, $"Use {candidate.Path} ({LauncherScreen.Origin(candidate.Origin)})",
                    // Deferred: the render it causes frees this button.
                    () => Callable.From(() => CandidateRequested?.Invoke(index)).CallDeferred());
                button.AutowrapMode = TextServer.AutowrapMode.WordSmart; // ARC-UI-3432: a long path wraps, it never widens the screen
                _candidates.AddChild(button);
            }
            foreach (var button in _rules.GetChildren().OfType<Button>()) button.ButtonPressed = button.Name == screen.Settings.Rules.ToString();
            MarkChoice(_window, ViewerFullscreen.Line(screen.Settings.Display, OS.GetName()), screen.Busy);
            _showAtStart.ButtonPressed = screen.Settings.ShowAtStart;
            _holdToQuit.ButtonPressed = screen.Settings.HoldToQuit;
            _renderThread.ButtonPressed = screen.Settings.SeparateRenderThread;
            _skipStartupMovies.ButtonPressed = screen.Settings.SkipStartupMovies;
            _lookForUpdates.ButtonPressed = screen.Settings.LookForUpdates;
            _shown = screen.Settings; _monitor.Disabled = screen.Busy;
            _debugMode.ButtonPressed = screen.Settings.DebugMode;
            _busy = screen.Busy;
            _canPlay = screen.CanPlay;
            _choose.Disabled = _install.Disabled = _reset.Disabled = screen.Busy;
            _cancelInstall.Visible = screen.Busy;
            _cancelInstall.Text = screen.CancelText;
            foreach (var button in _candidates.GetChildren().OfType<Button>()) button.Disabled = screen.Busy;
            RenderSteam(screen); // the notice too
            RenderHd(); RenderUpdate();
        }
        finally { _rendering = false; }
        Rendered?.Invoke();
        FocusFirst();
        ResizePanel();
    }

    public void CloseView()
    {
        DropFolderPage();
        _question.Close();
        Hide();
        Closed?.Invoke();
        foreach (var child in _candidates.GetChildren()) { _candidates.RemoveChild(child); child.QueueFree(); }
    }

    private void ResizePanel()
    {
        if (_panel is null) return;
        var size = GetViewport().GetVisibleRect().Size;
        _backdrop.Position = Vector2.Zero; _backdrop.Size = size;
        var width = Math.Max(1, Math.Min(MaxPanelWidth, size.X - 2 * ScreenMargin));
        _pages.Level();
        // The scroll box asks for no height of its own: the panel takes the lines' height, at most the viewport's.
        var height = Math.Max(1, Math.Min(_contents.GetCombinedMinimumSize().Y + 2 * PanelMarginY, size.Y - 2 * ScreenMargin));
        _panel.Size = new(width, height);
        _panel.Position = new((size.X - width) / 2, Math.Max(ScreenMargin, (size.Y - height) / 2));
        _folderPage.Place(size, ScreenMargin);
    }

    public override void _Process(double delta) { if (IsOpen) { ResizePanel(); _question.Follow(); SyncPad(); } }
    public override void _ExitTree() { GetViewport().SizeChanged -= ResizePanel; PadAccepts(false); }
}
