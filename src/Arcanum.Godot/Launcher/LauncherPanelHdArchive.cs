using Godot;

namespace Arcanum.TerrainViewer;

// The dialogs of the HD: its archive, and the folder where the launcher looks for a newer one. (ARC-DEV-6658, ARC-DEV-6659)
public partial class LauncherPanel
{
    private FileDialog _hdArchiveDialog = null!, _hdFolderDialog = null!;

    private void MakeHdDialogs()
    {
        _hdArchiveDialog = new FileDialog
        {
            Name = "ChooseHdArchive", FileMode = FileDialog.FileModeEnum.OpenFile, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true,
            Title = "Choose the archive of the HD (steamwoven-hd.zip)", CurrentDir = OS.GetSystemDir(OS.SystemDir.Downloads),
        };
        _hdArchiveDialog.AddFilter("*.zip", "HD archive");
        _hdArchiveDialog.FileSelected += path => { DialogOpen = false; HdArchiveChosen?.Invoke(path); };
        _hdArchiveDialog.Canceled += () => DialogOpen = false;
        AddChild(_hdArchiveDialog);
        _hdFolderDialog = new FileDialog
        {
            Name = "ChooseHdArchiveFolder", FileMode = FileDialog.FileModeEnum.OpenDir, Access = FileDialog.AccessEnum.Filesystem, UseNativeDialog = true,
            Title = "Choose the folder where the archives of the HD arrive", CurrentDir = OS.GetSystemDir(OS.SystemDir.Downloads),
        };
        _hdFolderDialog.DirSelected += path => { DialogOpen = false; HdArchiveFolderChosen?.Invoke(path); };
        _hdFolderDialog.Canceled += () => DialogOpen = false;
        AddChild(_hdFolderDialog);
    }

    internal void PickHdArchive() => OpenDialog(_hdArchiveDialog, _hdArchiveDialog.CurrentDir);
}
