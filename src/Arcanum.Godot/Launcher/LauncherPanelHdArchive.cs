using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

// The archive part of the HD pack row: the button, the date of the installed HD or the progress at the end of the row, so the screen stays as high as it
// was, and the sentence on how an install ended under it only when there is one. (ARC-DEV-6658)
public partial class LauncherPanel
{
    internal Button _hdArchive = null!;
    internal ProgressBar _hdArchiveProgress = null!;
    internal Label _hdArchiveLine = null!;
    internal Label _hdArchiveMessage = null!;
    internal HBoxContainer _hdFolder = null!;
    internal Label _hdFolderLine = null!;
    internal Button _hdFolderChoose = null!;
    internal Button _hdFolderForget = null!;
    private FileDialog _hdArchiveDialog = null!, _hdFolderDialog = null!;
    private LauncherHdArchiveScreen? _hdArchiveScreen;

    /// <summary>The button was pressed: an install to begin, or the one under way to cancel.</summary>
    internal event Action? HdArchivePressed;
    internal event Action<string>? HdArchiveChosen;
    /// <summary>The folder where archives are looked for from now on; null to forget it. (ARC-DEV-6659)</summary>
    internal event Action<string?>? HdArchiveFolderChosen;

    /// <summary>The install to show; set again after every change of it. Without one (a run that installs nothing) the row has no such button.</summary>
    internal LauncherHdArchiveScreen? HdArchive { get => _hdArchiveScreen; set { _hdArchiveScreen = value; RenderHd(); RenderUpdate(); } }
    private bool HdArchiveWorks => _hdArchiveScreen is { Working: true };

    private Label MakeHdArchive(HBoxContainer row, Color dark)
    {
        row.AddChild(new Control { CustomMinimumSize = new Vector2(8, 0) });
        _hdArchive = MakeButton("HdArchive", "", () => HdArchivePressed?.Invoke());
        _hdArchive.CustomMinimumSize = new Vector2(208, 30); // the date's text has the margins of its neighbours
        _hdArchiveProgress = MakeProgress("HdArchiveProgress", 54);
        _hdArchiveLine = new Label { Name = "HdArchiveLine", Modulate = dark, VerticalAlignment = VerticalAlignment.Center, CustomMinimumSize = new Vector2(0, 30), ClipText = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (var control in new Control[] { _hdArchive, _hdArchiveProgress, _hdArchiveLine }) row.AddChild(control);
        _hdArchiveDialog = new FileDialog
        {
            Name = "ChooseHdArchive", FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true,
            Title = "Choose the archive of the HD (steamwoven-hd.zip)", CurrentDir = OS.GetSystemDir(OS.SystemDir.Downloads),
        };
        _hdArchiveDialog.AddFilter("*.zip", "HD archive");
        _hdArchiveDialog.FileSelected += path => { DialogOpen = false; HdArchiveChosen?.Invoke(path); };
        _hdArchiveDialog.Canceled += () => DialogOpen = false;
        AddChild(_hdArchiveDialog);
        MakeHdFolder(dark);
        return _hdArchiveMessage = new Label { Name = "HdArchiveMessage", AutowrapMode = TextServer.AutowrapMode.WordSmart };
    }

    /// <summary>The row of the folder where the launcher looks for a newer archive: what it found there, and the buttons that change and forget it. (ARC-DEV-6659)</summary>
    private void MakeHdFolder(Color dark)
    {
        _hdFolder = new HBoxContainer { Name = "HdArchiveFolder" };
        _hdFolder.AddChild(new Label { Text = "HD archives:", Modulate = dark, CustomMinimumSize = new Vector2(120, 30), VerticalAlignment = VerticalAlignment.Center });
        _hdFolderLine = new Label { Name = "HdArchiveFolderLine", Modulate = dark, VerticalAlignment = VerticalAlignment.Center, CustomMinimumSize = new Vector2(0, 30), ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _hdFolderChoose = MakeButton("HdArchiveFolderChoose", "", () => OpenDialog(_hdFolderDialog, _hdArchiveScreen?.Watched ?? _hdFolderDialog.CurrentDir));
        _hdFolderForget = MakeButton("HdArchiveFolderForget", "Forget", () => HdArchiveFolderChosen?.Invoke(null));
        _hdFolderChoose.CustomMinimumSize = _hdFolderForget.CustomMinimumSize = new Vector2(92, 30);
        foreach (var control in new Control[] { _hdFolderLine, _hdFolderChoose, _hdFolderForget }) _hdFolder.AddChild(control);
        _hdFolderDialog = new FileDialog
        {
            Name = "ChooseHdArchiveFolder", FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true,
            Title = "Choose the folder where the archives of the HD arrive", CurrentDir = OS.GetSystemDir(OS.SystemDir.Downloads),
        };
        _hdFolderDialog.DirSelected += path => { DialogOpen = false; HdArchiveFolderChosen?.Invoke(path); };
        _hdFolderDialog.Canceled += () => DialogOpen = false;
        AddChild(_hdFolderDialog);
    }

    internal void ChooseHdFolderForSelfTest(string folder) => HdArchiveFolderChosen?.Invoke(folder);

    private void RenderHdFolder()
    {
        var shown = _hdArchiveScreen;
        _hdFolder.Visible = shown is not null;
        _hdFolderLine.Text = shown?.FolderLine ?? "";
        _hdFolderLine.Modulate = shown is { Offer: not null } ? SteamMarked : new Color(.15f, .1f, .05f);
        _hdFolderChoose.Text = shown is { HasFolder: true } ? "Change…" : "Choose folder…";
        _hdFolderChoose.Disabled = _hdFolderForget.Disabled = _busy || HdArchiveWorks;
        var focused = _hdFolderForget.HasFocus();
        _hdFolderForget.Visible = shown is { HasFolder: true };
        LinkRow([.. _hdFolder.GetChildren().OfType<Button>().Where(button => button.Visible)]);
        if (focused && !_hdFolderForget.Visible) _hdFolderChoose.GrabFocus();
    }

    internal static ProgressBar MakeProgress(string name, float width)
    {
        var bar = new ProgressBar { Name = name, MaxValue = 1, Step = .001, ShowPercentage = false, CustomMinimumSize = new Vector2(width, 12), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        bar.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new Color(.3f, .26f, .18f), CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3 });
        return bar;
    }

    internal void PickHdArchive() => OpenDialog(_hdArchiveDialog, _hdArchiveDialog.CurrentDir);

    private void RenderHdArchive()
    {
        var shown = _hdArchiveScreen;
        _hdArchive.Visible = _hdArchiveLine.Visible = shown is not null;
        _hdArchive.Text = shown?.Button ?? "";
        _hdArchive.Disabled = shown is not { ButtonEnabled: true } || _busy && !shown.Working;
        LinkRow([.. _hdPack.GetChildren().OfType<Button>().Where(button => button.Visible)]);
        _hdArchiveProgress.Visible = shown?.Progress is not null;
        _hdArchiveProgress.Value = shown?.Progress ?? 0;
        _hdArchiveLine.Text = shown?.Line ?? "";
        _hdArchiveMessage.Text = shown?.Message ?? "";
        _hdArchiveMessage.Visible = _hdArchiveMessage.Text.Length > 0;
        _hdArchiveMessage.Modulate = shown is { MessageIsProblem: true } ? SteamRefused : SteamMarked;
        RenderHdFolder();
    }
}
