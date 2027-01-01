using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

// Which window asks for a folder or a file: with the gamepad, and on Linux by touch and in Steam's gaming mode, the launcher's own list, else the system's. What was picked goes the dialog's way in both cases.
public partial class LauncherPanel
{
    // The launcher's own list while it is open, and who waits for its answer.
    private LauncherFolderList? _folders;
    private Action<string?>? _picked;
    // The device of the last press: the pad in hand is known only a moment after its first press, which may be the one on the button.
    private LauncherHand? _pressedWith;
    private bool _askedInList;
    private string? _knownFolder;

    /// <summary>Opens a window of the system; a test puts a note in its place.</summary>
    internal Action<FileDialog> OpenSystemWindow { get; set; } = dialog => dialog.PopupCentered(new Vector2I(720, 480));

    /// <summary>The top of the list; a test names folders of its own.</summary>
    internal Func<IReadOnlyList<LauncherPlace>> Places { get; set; } = () => LauncherFolderList.PlacesOf(OperatingSystem.IsWindows(), OperatingSystem.IsMacOS(),
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), OS.GetSystemDir(OS.SystemDir.Downloads), () => System.IO.DriveInfo.GetDrives().Select(drive => drive.Name));

    /// <summary>Where a downloaded installer lies.</summary>
    internal Func<string?> Downloads { get; set; } = () => OS.GetSystemDir(OS.SystemDir.Downloads);

    /// <summary>Where Steam puts its download, whether it is there or not.</summary>
    internal Func<string?> SteamDownload { get; set; } = () => null;

    /// <summary>Whether a folder is a whole download, by the import's own quick check.</summary>
    internal Func<string, bool> SteamDownloadFits { get; set; } = _ => false;

    /// <summary>A folder or a file is picked with the pad: it made the last press, or it is in hand when no press was seen.</summary>
    internal bool PadPicks => _pressedWith is { } hand ? hand == LauncherHand.Pad : Pad() is not null;

    /// <summary>Linux has no window of its own for a finger, and none at all in the gaming mode of SteamOS, where the trackpad counts as a mouse; there the list serves everyone. (ARC-DEV-7040)</summary>
    internal bool ListPicks => PadPicks || OnLinux && (_pressedWith == LauncherHand.Touch || GamingMode() || !DisplayServer.HasFeature(DisplayServer.Feature.NativeDialogFile));

    /// <summary>Steam's own full screen on SteamOS, which shows one window of a game.</summary>
    internal Func<bool> GamingMode { get; init; } = () => LauncherFolderList.GamingMode(System.Environment.GetEnvironmentVariable);

    /// <param name="start">The best folder known for the launcher's own list.</param>
    /// <param name="newFolder">The name of a folder to be made by who gets the path.</param>
    /// <param name="inList">The second question of a pair is asked where the first was, whatever answered that.</param>
    /// <param name="fits">Whether a folder is what the dialog asks for.</param>
    private void OpenDialog(FileDialog dialog, string? start = null, string? newFolder = null, bool? inList = null, Func<string, bool>? fits = null)
    {
        _askedInList = inList ?? ListPicks;
        if (!_askedInList) { DialogOpen = true; OpenSystemWindow(dialog); return; }
        // A filter reads "*.exe;GOG offline installer".
        var extension = dialog.FileMode == FileDialog.FileModeEnum.OpenFile ? dialog.Filters[0].Split(';')[0].Trim().TrimStart('*') : null;
        PickFromList(new(dialog.Title, extension, newFolder, fits), start, path =>
        {
            if (path is null) dialog.EmitSignal(AcceptDialog.SignalName.Canceled);
            else dialog.EmitSignal(extension is null ? FileDialog.SignalName.DirSelected : FileDialog.SignalName.FileSelected, path);
        });
    }

    /// <summary>The launcher's own list as a page below the line that asks; the answer is the path, or null when the player left it.</summary>
    internal void PickFromList(LauncherPick pick, string? start, Action<string?> done)
    {
        var from = _focus ?? default;
        TakeFolders()?.Invoke(null);
        DialogOpen = true;
        (_folders, _picked) = (new LauncherFolderList(pick, Places(), start), done);
        _way.Open(LauncherPage.Folders, from);
        ShowFolders();
    }

    /// <summary>The list as it is now, with the focus on the row it begins on.</summary>
    private void ShowFolders()
    {
        (_focus, _dropped) = (null, "");
        _view.ListFromTop();
        _view.DetailsFromTop();
        Draw();
    }

    private void ChooseFolderRow(int row)
    {
        if (_folders is not { } list) return;
        if (list.Choose(row) is { } path) EndFolders(path); else ShowFolders();
    }

    /// <summary>LB and RB: ten rows up or down.</summary>
    private void LeapFolders(int by)
    {
        if (_folders is not { Rows.Count: > 0 } list || _focus is not { } focus) return;
        MoveTo(new(LauncherSpot.Line, Line: new(LauncherLineId.FolderRow, focus.Spot == LauncherSpot.Tab ? 0 : Math.Clamp(focus.Line.Number + by * 10, 0, list.Rows.Count - 1))));
    }

    /// <summary>Back to the very line that asked, before the answer changes it.</summary>
    private void EndFolders(string? path)
    {
        var done = TakeFolders();
        _focus = _way.Return();
        _quiet.Turned();
        Draw();
        done?.Invoke(path);
    }

    /// <summary>The list is gone, and with it what was open; who waits for its answer is still to be told.</summary>
    private Action<string?>? TakeFolders()
    {
        var done = _picked;
        if (done is not null) DialogOpen = false;
        (_folders, _picked) = (null, null);
        return done;
    }

    /// <summary>The screen goes away: nobody is told.</summary>
    private void DropFolders() => TakeFolders();
}
