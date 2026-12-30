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
/// the HD pack source (where the interface pack is read from) and the world zoom of the Steamwoven interface, with what the next start reads and why a choice was not stored. ARC-UI-3142: HD On is the Steamwoven interface and HD Off the Original look; the generated-interface row is retired. The host keeps the settings, the screen only shows and asks.</summary>
public readonly record struct LauncherHdLines(bool Hd, HdPackSourceMode Pack, int WorldZoom = 0, int WorldZoomCap = SteamwovenWorldZoom.MaxStep, HdEffects? Effects = null, HdScreen Screen = HdScreen.Full, string Reads = "", string Problem = "");

/// <summary>
/// The launcher before the original's main menu: the pages Play, Screen, HD, Game and Advanced as a list of lines with the details of the line in focus, and the screen of an installation. What it says and offers comes from
/// <see cref="LauncherModel"/>, <see cref="LauncherView"/> draws it; this class keeps the present state, turns presses into requests to the host, and holds the system's dialogs. The app owns the <see cref="LauncherScreen"/> and
/// renders it again after every change. HD effects, HD fonts, the steps for Steam and the list of folders still have controls of their own. (ARC-UI-014, ARC-UI-6744)
/// </summary>
public partial class LauncherPanel : CanvasLayer
{
    internal const int PanelMarginY = 16;
    private ColorRect _backdrop = null!;
    internal LauncherView _view = null!;
    internal readonly LauncherHdEffectsPage _effects = new();
    internal readonly LauncherHdFontsPage _fonts = new();
    private LauncherMonitorList _monitors = LauncherMonitorList.Empty;
    private LauncherHdLines _hd = new(false, HdPackSourceMode.Auto);
    private FileDialog _dialog = null!, _installerDialog = null!, _targetDialog = null!;
    private string? _installerPath;
    private LauncherUpdateScreen? _update;
    private LauncherHdArchiveScreen? _hdArchiveScreen;
    private Window? _stretched;
    private Window.ContentScaleAspectEnum _aspect;

    /// <summary>What the installs, the rest of the window line and the quiet after a press are measured by; a test sets one it moves by hand.</summary>
    internal TimeProvider Clock { get; init; } = TimeProvider.System;
    /// <summary>The build that runs.</summary>
    internal ViewerBuildInfo Build { get; init; } = ViewerBuild.Current;
    /// <summary>The launcher's settings as the screen holds them.</summary>
    internal LauncherSettings _shown => _launcherScreen?.Settings ?? LauncherSettings.Defaults;
    /// <summary>The unpacking, the copy or the game data is under way.</summary>
    internal bool _busy => _launcherScreen is { Busy: true };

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
    /// <summary>The update's press: what it means follows the state of <see cref="Update"/>.</summary>
    public event Action? UpdateActionRequested;
    public event Action? UpdatePageRequested;
    public event Action<bool>? LookForUpdatesRequested;
    /// <summary>The install from an archive was pressed: one to begin, or the one under way to cancel.</summary>
    internal event Action? HdArchivePressed;
    internal event Action<string>? HdArchiveChosen;
    /// <summary>The folder where archives are looked for from now on; null to forget it. (ARC-DEV-6659)</summary>
    internal event Action<string?>? HdArchiveFolderChosen;
    /// <summary>Another page is on the screen.</summary>
    internal event Action? PageTurned;

    public bool IsOpen => Visible;

    /// <summary>The HD's choices to show.</summary>
    public LauncherHdLines Hd { get => _hd; set { _hd = value; Draw(); } }
    /// <summary>The attached monitors to choose from.</summary>
    public LauncherMonitorList Monitors { get => _monitors; set { _monitors = value; Draw(); } }
    /// <summary>The update to show; set again after every change of it. Null for a run that looks for none.</summary>
    public LauncherUpdateScreen? Update { get => _update; set { _update = value; UpdatesDrawn++; Draw(); } }
    /// <summary>The install to show; set again after every change of it. Null for a run that installs nothing.</summary>
    internal LauncherHdArchiveScreen? HdArchive { get => _hdArchiveScreen; set { _hdArchiveScreen = value; Draw(); } }

    /// <summary>How often the update was shown, for a test that waits for the end of a look.</summary>
    internal int UpdatesDrawn { get; private set; }

    internal bool PlayEnabledForSelfTest => State is { } state && LauncherModel.Page(LauncherPage.Play, state).CanPlay;
    internal void PlayForSelfTest() => PlayRequested?.Invoke();
    internal void ResetForSelfTest() => ResetRequested?.Invoke();
    internal void HdForSelfTest(bool on) => HdRequested?.Invoke(on);
    internal void HdPackForSelfTest(HdPackSourceMode mode) => HdPackRequested?.Invoke(mode);
    internal void HdWorldZoomForSelfTest(int step) => HdWorldZoomRequested?.Invoke(step);
    internal void HdScreenForSelfTest(HdScreen screen) => HdScreenRequested?.Invoke(screen);
    internal void ChooseForSelfTest(string path) => FolderChosen?.Invoke(path);
    internal void InstallForSelfTest(string installer, string target) => InstallChosen?.Invoke(installer, target);
    internal void CancelInstallForSelfTest() => CancelInstallRequested?.Invoke();
    internal void ChooseHdFolderForSelfTest(string folder) => HdArchiveFolderChosen?.Invoke(folder);

    public override void _Ready()
    {
        Layer = 5;
        _backdrop = new ColorRect { Name = "LauncherBackdrop", Color = LauncherLook.Ground, MouseFilter = Control.MouseFilterEnum.Stop };
        AddChild(_backdrop);
        var paper = new StyleBoxFlat
        {
            BgColor = new Color(232 / 255f, 222 / 255f, 196 / 255f, .98f),
            ContentMarginLeft = 24, ContentMarginRight = 24, ContentMarginTop = PanelMarginY, ContentMarginBottom = PanelMarginY,
        };
        MakeSteamGuide(new Color(.15f, .1f, .05f));
        _view = new LauncherView(paper, [_effects, _fonts, _steamGuide]);
        _view._paper.Theme = FocusTheme(_focusFrame);
        _view.Pressed += Press;
        _view.Focused += FocusMoved;
        _view.BackPressed += Back;
        AddChild(_view);
        MakeFolderPage(paper);
        MakeHdDialogs();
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
        AddChild(_question = new LauncherQuestionBox(Clock));
        _quiet = new(Clock, LauncherQuestion.Quiet);
        VisibilityChanged += () => PadAccepts(Visible);
        Place(); Hide();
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

    internal static Button MakeButton(string name, string text, Action action)
    {
        var button = new Button { Name = name, Text = text, CustomMinimumSize = new Vector2(120, 30) };
        button.Pressed += action;
        return button;
    }

    public void Render(LauncherScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        if (!Visible || _launcherScreen is null)
        {
            _way = new();
            (_focus, _work, _windowWanted, _dropped) = (null, null, null, "");
            WidenWindow();
            Show();
        }
        TakeScreen(screen);
        Rendered?.Invoke();
    }

    private void TakeScreen(LauncherScreen screen)
    {
        _launcherScreen = screen;
        DropWindow();
        _knownFolder = screen.Folder?.Path ?? screen.Candidates.FirstOrDefault()?.Path;
        RenderSteamGuide(screen);
        Draw();
    }

    public void CloseView()
    {
        DropFolderPage();
        _question.Close();
        Hide();
        _launcherScreen = null;
        if (_stretched is { } window && IsInstanceValid(window)) window.ContentScaleAspect = _aspect;
        _stretched = null;
        Closed?.Invoke();
    }

    /// <summary>The launcher fills a wide window to its edges; without this the engine keeps the shape of 1280 x 800 with bars beside it.</summary>
    private void WidenWindow()
    {
        if (_stretched is not null || GetViewport() is not Window window || window.ContentScaleAspect != Window.ContentScaleAspectEnum.Keep) return;
        (_stretched, _aspect) = (window, window.ContentScaleAspect);
        window.ContentScaleAspect = Window.ContentScaleAspectEnum.Expand;
    }
}
