using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-3515, ARC-DEV-3519: "Install from Steam…": one panel with what the player does (open the console, copy the command), the stages
// from waiting to done with a status line, the folder the game is copied into, and the fallbacks. It takes the place of the help
// text and three options while it is shown, so the screen fits its window.
public partial class LauncherPanel
{
    private static readonly Color SteamDim = new(.55f, .5f, .42f), SteamMarked = new(.1f, .35f, .1f), SteamRefused = new(.45f, .1f, .05f);
    internal VBoxContainer _steamGuide = null!;
    internal Label _steamStatus = null!;
    internal Label _steamRemark = null!;
    internal Label _steamTargetLabel = null!;
    private readonly List<Label> _steamStages = [];
    private Button _steam = null!;
    private Button _steamImport = null!;
    private Button _steamChooseSource = null!;
    private Button _steamChooseTarget = null!;
    private HBoxContainer _steamTargetRow = null!;
    private FileDialog _steamSourceDialog = null!;
    private FileDialog _steamTargetDialog = null!;

    private Button MakeSteamButton()
    {
        _steam = MakeButton("InstallFromSteam", "Install from Steam…", () => SteamGuideRequested?.Invoke());
        _steam.CustomMinimumSize = new Vector2(180, 30);
        return _steam;
    }

    private void MakeSteamGuide(Color dark)
    {
        _steamGuide = new VBoxContainer { Name = "SteamGuide", Visible = false };
        _steamGuide.AddChild(new Label { Text = LauncherScreen.SteamGuideText, AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = dark });
        var console = new HBoxContainer { Name = "SteamConsoleRow" };
        console.AddChild(MakeButton("SteamConsole", "Open the Steam console", () => SteamConsoleRequested?.Invoke()));
        console.AddChild(new Label { Name = "SteamCommand", Text = SteamDepot.ConsoleCommand, Modulate = dark });
        console.AddChild(MakeButton("SteamCopy", "Copy command", () => SteamCopyRequested?.Invoke()));
        console.AddThemeConstantOverride("separation", 16);
        _steamGuide.AddChild(console);
        _steamRemark = new Label { Name = "SteamRemark", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _steamGuide.AddChild(_steamRemark);

        var stages = new HBoxContainer { Name = "SteamStages" };
        stages.AddThemeConstantOverride("separation", 12);
        foreach (var stage in Enum.GetValues<SteamInstallStage>())
        {
            if (stage != SteamInstallStage.Waiting) stages.AddChild(new Label { Text = ">", Modulate = SteamDim });
            var label = new Label { Name = "SteamStage" + stage, Text = stage.ToString() };
            _steamStages.Add(label);
            stages.AddChild(label);
        }
        _steamGuide.AddChild(stages);
        _steamStatus = new Label { Name = "SteamStatus", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _steamGuide.AddChild(_steamStatus);

        var target = _steamTargetRow = new HBoxContainer { Name = "SteamTargetRow" };
        _steamTargetLabel = new Label
        {
            Name = "SteamTarget", Modulate = dark, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, MouseFilter = Control.MouseFilterEnum.Pass,
        };
        _steamChooseTarget = MakeButton("SteamChooseTarget", "Change…", () => OpenDialog(_steamTargetDialog, System.IO.Path.GetDirectoryName(_knownTarget), "Arcanum", fits: folder => SteamDepotImporter.CheckTarget(folder) is null));
        target.AddChild(_steamTargetLabel); target.AddChild(_steamChooseTarget);
        _steamGuide.AddChild(target);
        var import = new HBoxContainer { Name = "SteamImportRow" };
        _steamImport = MakeButton("SteamImport", "Import the download", () => SteamImportRequested?.Invoke());
        _steamChooseSource = MakeButton("SteamChooseSource", "My download is somewhere else…", () => OpenDialog(_steamSourceDialog, SteamDownload(), fits: folder => SteamDownloadFits(folder)));
        import.AddChild(_steamImport); import.AddChild(_steamChooseSource);
        _steamGuide.AddChild(import);

        _steamSourceDialog = MakeSteamDialog("ChooseSteamDownload", "Choose the downloaded folder depot_" + SteamDepot.DepotId, path => SteamSourceChosen?.Invoke(path));
        _steamTargetDialog = MakeSteamDialog("ChooseSteamTarget", "Choose a new or empty folder to copy the game into", path => SteamTargetChosen?.Invoke(path));
    }

    private FileDialog MakeSteamDialog(string name, string title, Action<string> chosen)
    {
        var dialog = new FileDialog
        {
            Name = name, FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true, Title = title,
        };
        dialog.DirSelected += path => { DialogOpen = false; chosen(path); };
        dialog.Canceled += () => DialogOpen = false;
        AddChild(dialog);
        return dialog;
    }

    /// <summary>Draws the Steam panel alone: the other lines (the candidate buttons are made anew by <see cref="Render"/>) stay as they are.</summary>
    public void RenderSteam(LauncherScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        _steamGuide.Visible = screen.SteamGuideOpen;
        // The panel takes the place of the help text and of the three rarely changed options, so the screen still fits 1280x800 (ARC-UI-3432).
        _hint.Visible = _quitRow.Visible = _renderThread.Visible = _debugMode.Visible = !screen.SteamGuideOpen;
        _steam.Disabled = _steamImport.Disabled = _steamChooseSource.Disabled = _steamChooseTarget.Disabled = screen.Busy;
        for (var i = 0; i < _steamStages.Count; i++)
            _steamStages[i].Modulate = i != (int)screen.SteamStage ? SteamDim : screen.SteamFailed ? SteamRefused : SteamMarked;
        _notice.Text = screen.Notice ?? "";
        _notice.Visible = _notice.Text.Length > 0;
        _steamRemark.Text = screen.SteamRemark;
        _steamRemark.Visible = screen.SteamRemark.Length > 0;
        _steamRemark.Modulate = screen.SteamRemarkFailed ? SteamRefused : SteamMarked;
        _steamStatus.Text = screen.SteamStatus;
        _steamStatus.Modulate = screen.SteamFailed ? SteamRefused : SteamMarked;
        _steamTargetRow.Visible = screen.SteamStage != SteamInstallStage.Done; // the status line names the folder then
        _steamTargetLabel.Text = "Copy into: " + (screen.SteamTarget ?? "choose a new or empty folder");
        _knownTarget = screen.SteamTarget;
        _steamTargetLabel.TooltipText = screen.SteamTarget ?? "";
    }

    internal void SteamGuideForSelfTest() => SteamGuideRequested?.Invoke();
    internal void SteamConsoleForSelfTest() => SteamConsoleRequested?.Invoke();
    internal void SteamCopyForSelfTest() => SteamCopyRequested?.Invoke();
    internal void SteamImportRequestForSelfTest() => SteamImportRequested?.Invoke();
    internal void SteamSourceForSelfTest(string source) => SteamSourceChosen?.Invoke(source);
    internal void SteamTargetForSelfTest(string target) => SteamTargetChosen?.Invoke(target);
}
