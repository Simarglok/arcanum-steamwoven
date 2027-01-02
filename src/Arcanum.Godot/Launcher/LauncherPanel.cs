using Arcanum.Data.Content;
using Arcanum.Input;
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
public readonly record struct LauncherHdLines(bool Hd, HdPackSourceMode Pack, int WorldZoom = 0, int WorldZoomCap = SteamwovenWorldZoom.MaxStep, HdEffects? Effects = null, HdScreen Screen = HdScreen.Full, string Reads = "", string Problem = "", PadTheme Theme = PadTheme.Wood);

/// <summary>
/// The launcher before the original's main menu: the pages Play, Screen, HD, Game and Advanced as a list of lines with the details of the line in focus, and the screen of an installation. What it says and offers comes from
/// <see cref="LauncherModel"/>, <see cref="LauncherView"/> draws it; this class keeps the present state, turns presses into requests to the host, and holds the system's dialogs. The app owns the <see cref="LauncherScreen"/> and
/// renders it again after every change. (ARC-UI-014, ARC-UI-6744, ARC-UI-6745)
/// </summary>
public partial class LauncherPanel : CanvasLayer
{
    private ColorRect _backdrop = null!;
    internal LauncherView _view = null!;
    internal readonly LauncherHdFonts _fonts = new();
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

    /// <summary>The words and ways of SteamOS and other Linux systems.</summary>
    internal bool OnLinux { get; init; }

    public event Action<int>? CandidateRequested;
    /// <summary>The usual places are to be looked at again. (ARC-DEV-7040)</summary>
    internal event Action? LookAgainRequested;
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
    /// <summary>The line Theme asked for a theme; it is the game's own setting. (ARC-UI-7054)</summary>
    internal event Action<PadTheme>? ThemeRequested;
    /// <summary>A line of the page "HD effects", or its way back to the defaults. (ARC-UI-6538)</summary>
    internal event Action<HdEffects>? EffectsRequested;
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
    /// <summary>"Import now" pressed; the host finds the downloaded depot and copies it.</summary>
    public event Action? SteamImportRequested;
    /// <summary>The downloaded folder was picked ("It is elsewhere…").</summary>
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
        MakeSteamDialogs();
        _view = new LauncherView();
        _view.Pressed += Press;
        _view.Focused += FocusMoved;
        _view.LeavePressed += Leave;
        // The letters come from a worker: the game may be on its way out by then.
        _fonts.Changed += () => { if (IsInstanceValid(this) && IsInsideTree()) Draw(); };
        global::Godot.Input.JoyConnectionChanged += PadChanged;
        AddChild(_view);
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
            (_installerPath, DialogOpen) = (path, true); // the folder dialog follows
            // Deferred: the next native dialog opens after this one has closed.
            Callable.From(() => OpenDialog(_targetDialog, System.IO.Path.GetDirectoryName(path), "Arcanum", _askedInList, folder => GogInstallerUnpacker.CheckTarget(folder) is null)).CallDeferred();
        };
        _installerDialog.Canceled += () => DialogOpen = false;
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
        Draw();
    }

    public void CloseView()
    {
        DropFolders();
        (_held, _shownPage) = (null, null);
        _question.Close();
        Hide();
        _launcherScreen = null;
        Kit.Drop();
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
