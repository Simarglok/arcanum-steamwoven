using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-3515, ARC-DEV-3519: the page "Install from Steam": the folders it asks for, and the watch of Steam's downloads, which runs while the page is open.
public partial class LauncherPanel
{
    private FileDialog _steamSourceDialog = null!, _steamTargetDialog = null!;
    private bool _guideShown;

    private void MakeSteamDialogs()
    {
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

    /// <summary>The watch of Steam's folders saw something new.</summary>
    public void RenderSteam(LauncherScreen screen)
    {
        ArgumentNullException.ThrowIfNull(screen);
        TakeScreen(screen);
    }

    /// <summary>Steam's download folders are watched while its page is open. A failure keeps its words until the page is opened again.</summary>
    private void KeepGuide()
    {
        if (_launcherScreen is not { Busy: false } screen || _way.Page == LauncherPage.Folders) return;
        var (wanted, opened) = (_way.Page == LauncherPage.Steam, _way.Page == LauncherPage.Steam && !_guideShown);
        _guideShown = wanted;
        // Still open from a failure: closed first, so its words go and the watch starts anew.
        if (opened && screen.SteamGuideOpen) SteamGuideRequested?.Invoke();
        if (screen.SteamGuideOpen != wanted && (wanted || !screen.SteamFailed && screen.Trouble != LauncherTrouble.Steam)) SteamGuideRequested?.Invoke();
    }

    internal void SteamConsoleForSelfTest() => SteamConsoleRequested?.Invoke();
    internal void SteamCopyForSelfTest() => SteamCopyRequested?.Invoke();
    internal void SteamImportRequestForSelfTest() => SteamImportRequested?.Invoke();
    internal void SteamSourceForSelfTest(string source) => SteamSourceChosen?.Invoke(source);
    internal void SteamTargetForSelfTest(string target) => SteamTargetChosen?.Invoke(target);
}
