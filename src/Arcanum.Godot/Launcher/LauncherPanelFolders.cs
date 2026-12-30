using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

// Which window asks for a folder or a file: with the gamepad the launcher's own list, else the system's. What was picked goes the dialog's way in both cases.
public partial class LauncherPanel
{
    internal LauncherFolderPage _folderPage = null!;
    // The device of the last press: the pad in hand is known only a moment after its first press, which may be the one on the button.
    private LauncherHand? _pressedWith;
    private bool _askedInList;
    private Control? _askedFrom;
    private string? _knownFolder, _knownTarget;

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

    public override void _Input(InputEvent input)
    {
        if (!IsOpen) return;
        // The engine gives a finger to the buttons as a mouse of its own number.
        var hand = input switch
        {
            InputEventJoypadButton { Pressed: true } => LauncherHand.Pad,
            InputEventKey { Pressed: true } => LauncherHand.Keys,
            InputEventScreenTouch { Pressed: true } or InputEventMouseButton { Pressed: true, Device: (int)InputEvent.DeviceIdEmulation } => LauncherHand.Touch,
            InputEventMouseButton { Pressed: true } => LauncherHand.Mouse,
            _ => (LauncherHand?)null,
        };
        if (hand is null) return;
        _pressedWith = hand;
        if (_question.Takes(input)) GetViewport().SetInputAsHandled();
    }

    private void MakeFolderPage(StyleBox paper) => AddChild(_folderPage = new LauncherFolderPage(paper));

    /// <param name="start">The best folder known for the launcher's own list.</param>
    /// <param name="newFolder">The name of a folder to be made by who gets the path.</param>
    /// <param name="inList">The second question of a pair is asked where the first was, whatever answered that.</param>
    /// <param name="fits">Whether a folder is what the dialog asks for.</param>
    private void OpenDialog(FileDialog dialog, string? start = null, string? newFolder = null, bool? inList = null, Func<string, bool>? fits = null)
    {
        _askedInList = inList ?? PadPicks;
        if (!_askedInList) { DialogOpen = true; OpenSystemWindow(dialog); return; }
        // A filter reads "*.exe;GOG offline installer".
        var extension = dialog.FileMode == FileDialog.FileModeEnum.OpenFile ? dialog.Filters[0].Split(';')[0].Trim().TrimStart('*') : null;
        PickFromList(new(dialog.Title, extension, newFolder, fits), start, path =>
        {
            if (path is null) dialog.EmitSignal(AcceptDialog.SignalName.Canceled);
            else dialog.EmitSignal(extension is null ? FileDialog.SignalName.DirSelected : FileDialog.SignalName.FileSelected, path);
        });
    }

    /// <summary>The launcher's own list in place of its lines; the answer is the path, or null when the player left it.</summary>
    internal void PickFromList(LauncherPick pick, string? start, Action<string?> done)
    {
        DialogOpen = true;
        _askedFrom = GetViewport().GuiGetFocusOwner();
        _panel.Hide();
        _folderPage.Open(new LauncherFolderList(pick, Places(), start), path =>
        {
            _panel.Show();
            if (_askedFrom is { } from && IsInstanceValid(from) && from.IsVisibleInTree()) from.GrabFocus();
            _askedFrom = null;
            done(path);
        });
        ResizePanel();
    }

    private void DropFolderPage()
    {
        if (_folderPage.List is null) return;
        _folderPage.Drop();
        _panel.Show();
        DialogOpen = false;
    }
}
