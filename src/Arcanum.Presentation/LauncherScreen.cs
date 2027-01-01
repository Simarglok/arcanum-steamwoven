using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.Session.Launcher;

namespace Arcanum.Presentation;

/// <summary>Why the launcher screen shows before the main menu (owner decision 2026-10-28, ARC-RES-074 question 2 A).</summary>
public enum LauncherShowReason { None, Requested, FirstRun, FolderGone, InstallationChanged, ShowAtStart, NewBuild }

/// <summary>What a notice of the launcher says went wrong, so that the screen can offer the way out of it. (ARC-UI-6743)</summary>
public enum LauncherTrouble { None, Folder, Installer, Steam, GameData, Settings }

/// <summary>ARC-DEV-3519: the stages of the installation from Steam, in order.</summary>
public enum SteamInstallStage { Waiting, Downloading, Found, Importing, Done }

/// <summary>
/// ARC-UI-014: the launcher screen of a start without command-line inputs (research ARC-RES-074 task 2), Godot-free. It shows on the
/// first run (no stored folder, or a settings file this build cannot use), when the stored folder is no longer a game folder, when the
/// installation changed, with "show at start", and on request (<c>--launcher</c> or Shift during the start). It holds the game folder
/// (the start's, a detected candidate or one the player chose, each with its check in words), the rule mode (the built-in Steamwoven and
/// Original; custom mixes after alpha) and "show at start". Play is offered only for a ready folder and gives the settings to store:
/// the start leaves a detected folder and a changed identity unwritten (ARC-DEV-046), so Play is where they are confirmed. Reset gives
/// the defaults, which the host writes over any file, a newer build's included.
/// </summary>
public sealed class LauncherScreen
{
    private List<GameFolderCheck> _candidates;

    public LauncherScreen(LauncherSettingsRead read, GameFolderStartup startup, LauncherShowReason reason)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(startup);
        if (!Enum.IsDefined(reason)) throw new ArgumentOutOfRangeException(nameof(reason));
        Reason = reason;
        FileStatus = read.Status;
        Settings = read.Settings;
        Folder = startup.Folder ?? startup.StoredCheck;
        _candidates = (startup.Detection?.Checked ?? []).Where(check => check.Ready).ToList();
    }

    public LauncherShowReason Reason { get; }
    /// <summary>How the settings file read; a file this build cannot use (<see cref="FileUsable"/> false) is replaced only by Reset.</summary>
    public LauncherSettingsReadStatus FileStatus { get; private set; }
    /// <summary>The settings as edited (the rule mode and "show at start"); the folder fields change only on Play.</summary>
    public LauncherSettings Settings { get; private set; }
    /// <summary>The folder Play opens, with its check; null when none was stored, found or chosen.</summary>
    public GameFolderCheck? Folder { get; private set; }
    /// <summary>The ready fixed candidates the start found (GOG registry, default folders, CrossOver bottles, Steam libraries).</summary>
    public IReadOnlyList<GameFolderCheck> Candidates => _candidates;
    public bool CanPlay => !Busy && Folder is { Ready: true, Identity: not null };
    /// <summary>ARC-DEV-074: a GOG installer is being unpacked, (ARC-DEV-3515) a Steam download is being copied, or (ARC-DEV-069) the game
    /// data is being prepared; the folder, Play and Reset are off until it ends (<see cref="InstallDone"/>, <see cref="SteamImportDone"/>,
    /// <see cref="PrototypesDone"/>).</summary>
    public bool Busy { get; private set; }
    /// <summary>ARC-DEV-069: the game data (the prototype files) is being prepared for the folder Play opened; the other busy states are the
    /// unpack and the copy.</summary>
    public bool Preparing { get; private set; }
    /// <summary>The text of the Cancel button while <see cref="Busy"/>.</summary>
    public string CancelText => Preparing ? "Cancel" : Import is null ? "Cancel unpacking" : "Cancel copying";
    /// <summary>The installer being unpacked and its target folder; null when none is.</summary>
    public (string Installer, string Target)? Install { get; private set; }
    /// <summary>ARC-DEV-3515: the Steam download being copied and its target folder; null when none is.</summary>
    public (string Source, string Target)? Import { get; private set; }
    /// <summary>ARC-DEV-3515: the panel of "Install from Steam…" is shown (instead of the help text).</summary>
    public bool SteamGuideOpen { get; private set; }
    public bool FileUsable => FileStatus is LauncherSettingsReadStatus.Missing or LauncherSettingsReadStatus.Read or LauncherSettingsReadStatus.Invalid;
    public string? Notice { get; private set; }
    /// <summary>What the notice says went wrong; none for a remark or a success. (ARC-UI-6743)</summary>
    public LauncherTrouble Trouble { get; private set; }
    /// <summary>How far the work under way is; null before its first word, and for the others.</summary>
    public GogInstallProgress? InstallAt { get; private set; }
    public SteamImportProgress? ImportAt { get; private set; }
    public PrototypeProvisionProgress? PreparingAt { get; private set; }
    /// <summary>The preparation has come to the maps. It saves twice, before them and after them.</summary>
    public bool PreparingMaps { get; private set; }

    private void Say(string? notice, LauncherTrouble trouble = LauncherTrouble.None) => (Notice, Trouble) = (notice, notice is null ? LauncherTrouble.None : trouble);

    /// <summary>The start's reason (Godot-free): requested first, then the first of a missing stored folder, a stored folder that is
    /// no longer a game folder, a changed installation, "show at start" and a newer build found by an earlier look (ARC-DEV-6423); none for a stored
    /// ready folder of the same installation without any of them.</summary>
    /// <param name="running">The running build when it may look for a newer one; null for a run that never does.</param>
    public static LauncherShowReason Decide(LauncherSettings settings, GameFolderStartup startup, bool requested, ViewerBuildInfo? running = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(startup);
        if (requested) return LauncherShowReason.Requested;
        if (settings.GameRoot is null) return LauncherShowReason.FirstRun;
        if (startup.StoredCheck is not { Ready: true }) return LauncherShowReason.FolderGone;
        if (startup.IdentityChanged) return LauncherShowReason.InstallationChanged;
        if (settings.ShowAtStart) return LauncherShowReason.ShowAtStart;
        return running is not null && settings is { LookForUpdates: true, FoundUpdate: { } found } && found.Opens(running.Commit, running.Time)
            ? LauncherShowReason.NewBuild : LauncherShowReason.None;
    }

    /// <summary>A folder the player chose (<see cref="GameFolderLocator.Choose"/>'s check): it becomes the folder Play opens even when
    /// it is not ready, so its refusal is shown in words and Play stays off.</summary>
    public void UseFolder(GameFolderCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);
        if (Busy) return;
        Folder = check;
        Say(check.Ready ? null : "Not a game folder the game can open: " + Describe(check), LauncherTrouble.Folder);
    }

    /// <summary>The <paramref name="index"/>-th ready candidate; false for an index out of range.</summary>
    public bool UseCandidate(int index)
    {
        if (Busy || index < 0 || index >= _candidates.Count) return false;
        UseFolder(_candidates[index]);
        return true;
    }

    /// <summary>The player chose another value of a setting. The host stores it at once and says with <see cref="Kept"/> what the file answered. (ARC-UI-6743)</summary>
    public void Choose(Func<LauncherSettings, LauncherSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Settings = change(Settings);
        Say(null);
    }

    /// <summary>The file took the last choice, or the screen says that it did not. The choice holds for this start in both cases.</summary>
    public void Kept(LauncherSettingsSaveStatus status)
    {
        if (status == LauncherSettingsSaveStatus.Saved) { FileStatus = LauncherSettingsReadStatus.Read; return; }
        Say(status switch
        {
            LauncherSettingsSaveStatus.RefusedOtherSchema => "This choice is for this start only: the settings file is a newer build's and is kept until Reset settings replaces it.",
            LauncherSettingsSaveStatus.RefusedUnreadable => "This choice is for this start only: the settings file cannot be read and is kept until Reset settings replaces it.",
            _ => "This choice is for this start only: the settings file could not be written.",
        }, LauncherTrouble.Settings);
    }

    /// <summary>Whether a start looks for a newer build. (ARC-DEV-6399)</summary>
    public void SetLookForUpdates(bool on) { Settings = Settings with { LookForUpdates = on }; Say(null); }

    /// <summary>The folder of the HD archives, null to forget it; stored by the host at once, and kept here so that Play does not write the older one. (ARC-DEV-6659)</summary>
    public void SetHdArchiveFolder(string? folder) => Settings = Settings with { HdArchiveFolder = folder };

    /// <summary>The newer build to remember; stored by the host at once, and kept here so that Play does not write an older memory. (ARC-DEV-6423)</summary>
    public void SetFoundUpdate(LauncherFoundUpdate? found) => Settings = Settings with { FoundUpdate = found };

    /// <summary>ARC-UI-4332: the font of the HD interface's text (Alegreya SemiBold by default), stored by the host at once.</summary>
    public void SetHdTextFont(HdTextFontChoice choice) { Settings = Settings with { HdTextFont = choice }; Say(null); }

    /// <summary>The HD font of one place of the interface (<see cref="AreaHdFontPlaces"/>); its default is stored as no choice. Stored by the host at once. (ARC-UI-6554)</summary>
    public void SetHdPlaceFont(int art, string variant)
    {
        var place = AreaHdFontPlaces.Standard.FirstOrDefault(place => place.Art == art) ?? throw new ArgumentOutOfRangeException(nameof(art));
        if (place.Variant(variant) is null) throw new ArgumentOutOfRangeException(nameof(variant));
        Settings = Settings with { HdPlaceFonts = Settings.HdPlaceFonts.With(art, variant == place.Default ? null : variant) };
        Say(null);
    }

    /// <summary>Every font of the HD interface back to its default; nothing else changes. (ARC-UI-6532)</summary>
    public void ResetHdFonts() { Settings = Settings with { HdTextFont = HdTextFontChoices.Default, HdPlaceFonts = LauncherPlaceFonts.Standard }; Say(null); }

    /// <summary>Fullscreen of either kind or a window, as the window line and F11 chose it; stored by the host at once. (ARC-UI-6650)</summary>
    public void SetWindowMode(LauncherWindowMode mode, LauncherFullscreenKind? kind)
        => Settings = Settings with { Display = Settings.Display with { WindowMode = mode, Kind = kind } };

    /// <summary>The settings to store and open: the ready folder with its source and identity, the rule mode, "show at start" and the debug mode;
    /// null (with the notice) when no ready folder is chosen.</summary>
    public LauncherSettings? Play()
    {
        if (Busy)
        {
            Say(Preparing ? "Wait for the game data to be prepared, or cancel it."
                : Import is null ? "Wait for the unpacking to finish, or cancel it." : "Wait for the copy to finish, or cancel it.");
            return null;
        }
        if (!CanPlay)
        {
            Say(Folder is null ? "Choose the game folder first." : "Not a game folder the game can open: " + Describe(Folder), LauncherTrouble.Folder);
            return null;
        }
        Say(null);
        return Settings.WithGameFolder(Folder!);
    }

    /// <summary>Every setting but the game folder, the monitor (ARC-UI-5789) and the choices of HD back to its default; the host writes the defaults over the file (<see cref="LauncherSettingsFile.Reset"/>)
    /// and reports with <see cref="ResetDone"/>. The shown folder stays too, for Play to store.</summary>
    public LauncherSettings Reset() => Settings = LauncherSettings.DefaultsKeeping(Settings);

    /// <summary>ARC-DEV-074: no <c>innoextract</c> on this machine; the install option cannot start (nothing was picked yet).</summary>
    /// <param name="on">The system whose way to the tool is named; this one when null.</param>
    public void InstallToolMissing(GameFolderPlatformKind? on = null)
    {
        const string needs = "Installing from the GOG installer needs the free innoextract tool, which was not found. ", then = " Then open this screen again, or unpack the installer by hand as the alpha instructions say.";
        Say((on ?? GameFolderPlatform.Current().Kind) switch
        {
            GameFolderPlatformKind.MacOS => needs + "Install it with: brew install innoextract" + then,
            GameFolderPlatformKind.Windows => needs + "Install innoextract and put it on PATH." + then,
            // SteamOS lets nobody install into the system.
            _ => "The free tool innoextract was not found. Easier without it: install your GOG copy with Heroic or Lutris and press \"Look again\". Or put innoextract (constexpr.org/innoextract) into .local/bin in your home folder and allow it to be run.",
        }, LauncherTrouble.Installer);
    }

    /// <summary>The usual places were looked at once more: the player has just installed the game there. A folder that can be played stays; without one the first found is taken. (ARC-DEV-7040)</summary>
    public void LookedAgain(GameFolderDetection detection)
    {
        ArgumentNullException.ThrowIfNull(detection);
        if (Busy) return;
        _candidates = [.. detection.Checked.Where(check => check.Ready)];
        if (!CanPlay && detection.Found is { } found) UseFolder(found);
        Say(_candidates.Count == 0 ? "Arcanum was not found in the libraries of Steam nor in the folders of Heroic and Lutris. If it is installed elsewhere, choose its folder."
            : _candidates.Any(check => check.Path != Folder?.Path) ? $"Arcanum was found. The game folder is {Folder!.Path}; the others are on the page Game." : $"Arcanum was found in {Folder!.Path}.");
    }

    /// <summary>ARC-DEV-074: the unpack of <paramref name="installer"/> into <paramref name="target"/> starts; false (and nothing changes)
    /// while another one runs.</summary>
    public bool BeginInstall(string installer, string target)
    {
        ArgumentNullException.ThrowIfNull(installer);
        ArgumentNullException.ThrowIfNull(target);
        if (Busy) return false;
        Busy = true;
        (Install, InstallAt) = ((installer, target), null);
        Say("Checking the installer…");
        return true;
    }

    public void InstallProgress(GogInstallProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (!Busy) return;
        InstallAt = progress;
        Say(Describe(progress));
    }

    /// <summary>The unpack ended: a verified folder becomes the folder Play opens (stored by Play like any chosen folder); anything else
    /// is named in words and leaves the folder as it was.</summary>
    public void InstallDone(GogInstallResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var target = Install?.Target;
        Busy = false;
        Install = null;
        if (result.Succeeded && result.Folder is { Ready: true } folder)
        {
            UseFolder(folder);
            Say($"Unpacked the GOG installer into {folder.Path}; the folder is chosen. Press Play to start.");
        }
        else Say(Describe(result, target), result.Status == GogInstallStatus.Cancelled ? LauncherTrouble.None : LauncherTrouble.Installer);
    }

    /// <summary>ARC-DEV-3519: where the installation from Steam is (the marked stage of the panel).</summary>
    public SteamInstallStage SteamStage { get; private set; }
    /// <summary>The status line of the Steam panel: the stage in words, or why an import was refused.</summary>
    public string SteamStatus { get; private set; } = "";
    /// <summary>The status line names a refusal or a failure.</summary>
    public bool SteamFailed { get; private set; }
    /// <summary>What the console and copy buttons did, shown under them; empty when there is nothing to say.</summary>
    public string SteamRemark { get; private set; } = "";
    /// <summary>The remark names a failure (Steam could not be opened).</summary>
    public bool SteamRemarkFailed { get; private set; }
    /// <summary>The folder a download is copied into; null when none could be named (the player is asked then).</summary>
    public string? SteamTarget { get; private set; }

    /// <summary>"Install from Steam…" shows the panel, or hides it.</summary>
    public void ToggleSteamGuide()
    {
        if (Busy) return;
        SteamGuideOpen = !SteamGuideOpen;
        Say(null);
        SteamRemark = "";
        SteamSay(SteamInstallStage.Waiting, SteamWaiting);
    }

    private const string SteamWaiting = "Waiting for the download to start in Steam.";

    /// <summary>The status line; true when it changed.</summary>
    private bool SteamSay(SteamInstallStage stage, string status, bool failed = false)
    {
        var changed = (SteamStage, SteamStatus, SteamFailed) != (stage, status, failed);
        (SteamStage, SteamStatus, SteamFailed) = (stage, status, failed);
        return changed;
    }

    public void SetSteamTarget(string? target) { if (!Busy) SteamTarget = target; }

    /// <summary>There is no folder to copy into: the player has to name one.</summary>
    public void SteamTargetMissing()
    {
        if (Busy) return;
        SteamSay(SteamInstallStage.Found, "Found the finished download.");
        Say("Press \"Change…\" and pick a new or empty folder to copy the game into, then \"Import now\".");
    }

    /// <summary>ARC-DEV-3519: a look at Steam's download folders in words; true when the screen changed.</summary>
    public bool SteamWatched(SteamWatchReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (Busy || !SteamGuideOpen) return false;
        var stage = SteamStage;
        var changed = report.State switch
        {
            SteamWatchState.Waiting => SteamSay(SteamInstallStage.Waiting, SteamWaiting),
            SteamWatchState.Earlier => SteamSay(SteamInstallStage.Found, $"A download from before is in {report.Depot}. Press \"Import now\" to use it."),
            SteamWatchState.Downloading => SteamSay(SteamInstallStage.Downloading,
                $"Steam is downloading: {report.Bytes / (1024 * 1024)} of about {SteamDepot.ManifestBytes / (1024 * 1024)} MB."
                + (report.Quiet ? " Nothing has changed for a while; look at the Steam console." : "")),
            SteamWatchState.Short => SteamSay(SteamInstallStage.Downloading,
                $"The download stopped at {report.Bytes / (1024 * 1024)} of about {SteamDepot.ManifestBytes / (1024 * 1024)} MB. "
                + "If the console says \"Depot download complete\", press \"Import now\"."),
            _ => SteamSay(SteamInstallStage.Found, "Found the finished download. Checking it…"),
        };
        if (stage != SteamStage)
        {
            // An older remark (a download not found, a copied command) is out of date.
            changed |= Notice is not null || SteamRemark.Length > 0;
            Say(null);
            SteamRemark = "";
        }
        return changed;
    }

    /// <summary>The watch ended by an error; the button still works.</summary>
    public void SteamWatchFailed()
    {
        if (!Busy) SteamSay(SteamInstallStage.Waiting, "The download cannot be watched. When the console says \"Depot download complete\", press \"Import now\".", failed: true);
    }

    public void SteamConsoleOpened(bool opened)
    {
        if (Busy) return;
        Say(null);
        SteamRemarkFailed = !opened;
        SteamRemark = opened ? "Asked Steam to open its console."
            : "Steam could not be opened from here. Start Steam with the -console option, or open " + SteamDepot.ConsoleUri + " in a browser.";
    }

    public void SteamCommandCopied()
    {
        if (Busy) return;
        Say(null);
        SteamRemarkFailed = false;
        SteamRemark = "Copied \"" + SteamDepot.ConsoleCommand + "\". Paste it into the Steam console and press Enter.";
    }

    /// <summary>No downloaded depot in the usual folders (<paramref name="looked"/>).</summary>
    public void SteamDownloadNotFound(IReadOnlyList<string> looked)
    {
        ArgumentNullException.ThrowIfNull(looked);
        if (Busy) return;
        Say("No downloaded depot was found" + (looked.Count > 0 ? " (looked in " + string.Join("; ", looked) + ")" : "")
                 + ". Finish the download first, or press \"It is elsewhere…\" and pick the folder the console names.", LauncherTrouble.Steam);
    }

    /// <summary>ARC-DEV-3515: the copy of the download <paramref name="source"/> into <paramref name="target"/> starts; false (and nothing
    /// changes) while something else runs.</summary>
    public bool BeginSteamImport(string source, string target)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        if (Busy) return false;
        Busy = true;
        (Import, ImportAt, SteamRemark) = ((source, target), null, "");
        Say(null);
        _steamBefore = (SteamStage, SteamStatus);
        SteamSay(SteamInstallStage.Importing, "Checking the download…");
        return true;
    }

    public void SteamImportProgress(SteamImportProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (!Busy || Import is null) return;
        ImportAt = progress;
        SteamSay(SteamInstallStage.Importing, Describe(progress));
    }

    private (SteamInstallStage Stage, string Status) _steamBefore;

    /// <summary>The refusal may pass when Steam goes on downloading, so the watch goes on too.</summary>
    public static bool Unfinished(SteamImportStatus status)
        => status is SteamImportStatus.Incomplete or SteamImportStatus.SourceMissing or SteamImportStatus.SourceChanged;

    /// <summary>The copy ended: a checked folder becomes the folder Play opens, and the status line names it and its executable; anything
    /// else is named in words and leaves the folder as it was.</summary>
    /// <param name="watching">The watch of Steam's folders goes on: the refusal stands beside its status line.</param>
    public void SteamImportDone(SteamImportResult result, bool watching = false)
    {
        ArgumentNullException.ThrowIfNull(result);
        var target = Import?.Target;
        Busy = false;
        Import = null;
        if (result.Succeeded && result.Folder is { Ready: true } folder)
        {
            UseFolder(folder);
            SteamSay(SteamInstallStage.Done, $"The game folder is now {folder.Path} ("
                + (folder.Identity is { VerifiedRelease: true } ? "the verified 1.0.7.4 executable" : "not the verified 1.0.7.4 executable; the game may differ")
                + "). Press Play to start.");
        }
        else if (watching)
        {
            SteamSay(_steamBefore.Stage, _steamBefore.Status);
            (SteamRemark, SteamRemarkFailed) = (Describe(result, target), true);
        }
        else SteamSay(SteamInstallStage.Importing, Describe(result, target)
            + (Unfinished(result.Status) || result.Status == SteamImportStatus.UnsupportedSource ? "" : " Press \"Import now\" to try again."), failed: true);
    }

    /// <summary>ARC-DEV-069: Play found no prototype files in the folder and the game data starts to be prepared from the player's own
    /// <c>Arcanum.exe</c> (the first start only); false (and nothing changes) while something else runs.</summary>
    public bool BeginPrototypes()
    {
        if (Busy) return false;
        Busy = Preparing = true;
        PreparingAt = null;
        PreparingMaps = false;
        Say(Describe(new PrototypeProvisionProgress(PrototypeProvisionStage.Checking)));
        return true;
    }

    public void PrototypesProgress(PrototypeProvisionProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (!Busy || !Preparing) return;
        PreparingAt = progress;
        PreparingMaps |= progress.Stage == PrototypeProvisionStage.BuildingMaps;
        Say(Describe(progress));
    }

    /// <summary>The preparation ended. A success leaves the notice empty (the host starts the game); anything else is named in words and
    /// leaves the screen open, with Play still offered to try again.</summary>
    public void PrototypesDone(PrototypeProvisionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        Busy = Preparing = false;
        Say(result.Succeeded ? null : Describe(result), result.Status == PrototypeProvisionStatus.Cancelled ? LauncherTrouble.None : LauncherTrouble.GameData);
    }

    public void ResetDone(bool written)
    {
        if (written) FileStatus = LauncherSettingsReadStatus.Read;
        Say(written ? "Settings reset to the defaults." : "The settings file could not be written; the defaults apply to this start only.", written ? LauncherTrouble.None : LauncherTrouble.Settings);
    }

    /// <summary>The reason line.</summary>
    public string ReasonText => Describe(Reason);

    public string FileText => FileStatus switch
    {
        LauncherSettingsReadStatus.Missing => "No settings stored yet.",
        LauncherSettingsReadStatus.Read => "Settings read.",
        LauncherSettingsReadStatus.Invalid => "The settings file was damaged; it is replaced when the settings are saved.",
        LauncherSettingsReadStatus.OtherSchema => "The settings file is a newer build's; it is kept until Reset settings replaces it.",
        _ => "The settings file cannot be read; it is kept until Reset settings replaces it.",
    };

    public string FolderText => Folder is null ? "Game folder: none found. Choose the folder of the installed game." : $"Game folder: {Folder.Path} ({Describe(Folder)})";

    public static string Describe(LauncherShowReason reason) => reason switch
    {
        LauncherShowReason.Requested => "Opened on request.",
        LauncherShowReason.FirstRun => "First start: confirm the game folder and the rules.",
        LauncherShowReason.FolderGone => "The stored game folder is no longer a game folder the game can open.",
        LauncherShowReason.InstallationChanged => "The installation in the game folder changed since it was stored.",
        LauncherShowReason.ShowAtStart => "Shown at every start.",
        LauncherShowReason.NewBuild => "A new build is published.",
        _ => "",
    };

    /// <summary>A folder check in words: ready with its installation, or what is missing (names only, no bytes).</summary>
    public static string Describe(GameFolderCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);
        var detail = check.Detail is { Length: > 0 } text ? $" ({text})" : "";
        return check.Status switch
        {
            GameFolderStatus.Ready => Installation(check.Identity),
            GameFolderStatus.MissingFolder => "the folder does not exist",
            GameFolderStatus.MissingTig => "no tig.dat here" + detail,
            GameFolderStatus.MissingModule => "no Arcanum module here" + detail,
            GameFolderStatus.AmbiguousName => "two names differ only in letter case" + detail,
            GameFolderStatus.UnsupportedLayout => "a layout the game cannot read" + detail,
            GameFolderStatus.Unreadable => "the folder cannot be read" + detail,
            GameFolderStatus.MissingModuleArchive => "no modules/Arcanum.dat here",
            GameFolderStatus.MissingActorArchive => "no arcanum1.dat here",
            GameFolderStatus.MissingTerrainArchive => "no arcanum2.dat here",
            _ => check.Status + detail,
        };
    }

    private static string Installation(GameFolderIdentity? identity)
    {
        if (identity is null) return "ready";
        var source = identity.GogMarker ? "GOG installation" : "installation";
        var version = identity.Version is { } v ? $", version {v}" : "";
        return $"ready: {source}{version}, " + (identity.VerifiedRelease ? "the verified 1.0.7.4 executable"
            : "not the verified 1.0.7.4 executable (only that release is checked; the game may differ)");
    }

    /// <summary>The unpack's progress line: the stage, the files and the megabytes of the listing.</summary>
    public static string Describe(GogInstallProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        var counts = progress.FilesTotal > 0 ? $" {progress.FilesDone}/{progress.FilesTotal} files, {progress.BytesDone / (1024 * 1024)}/{progress.BytesTotal / (1024 * 1024)} MB" : "";
        return progress.Stage switch
        {
            GogInstallStage.Checking => "Checking the installer…",
            GogInstallStage.Verifying => "Verifying the installer's checksums…" + counts,
            GogInstallStage.Unpacking => "Unpacking the game files…" + counts,
            _ => "Checking the unpacked game folder…",
        };
    }

    /// <summary>The preparation of the game data in words: the player is never told to run <c>Arcanum.exe</c>; Steamwoven builds the files itself.</summary>
    public static string Describe(PrototypeProvisionProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        return progress.Stage switch
        {
            PrototypeProvisionStage.Checking => "Checking the game data…",
            PrototypeProvisionStage.Building => "Preparing the game data from your Arcanum.exe (first start only, about half a minute)…"
                + (progress.Total > 0 ? $" {progress.Done}/{progress.Total}" : ""),
            PrototypeProvisionStage.BuildingMaps => "Preparing the maps from your game files (first start only)…"
                + (progress.Total > 0 ? $" {progress.Done}/{progress.Total}" : ""),
            _ => "Saving the prepared game data…",
        };
    }

    /// <summary>A failed or refused preparation in words (a name or reason, never bytes).</summary>
    public static string Describe(PrototypeProvisionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var detail = result.Detail is { Length: > 0 } text ? $" ({text})" : "";
        return result.Status switch
        {
            PrototypeProvisionStatus.UnverifiedExecutable => "This installation lacks files the original writes at its first start (prototypes, maps) and its Arcanum.exe is not the retail 1.0.7.4 one, the only executable "
                + "the game data can be prepared from" + detail + ". Use the GOG 1.0.7.4 installation.",
            PrototypeProvisionStatus.NoExecutable => "The game data is prepared from the folder's Arcanum.exe, which was not found" + detail + ".",
            PrototypeProvisionStatus.SourceFailed => "The game files could not be read to prepare the game data" + detail + ".",
            PrototypeProvisionStatus.BuildFailed => "The game data could not be prepared from Arcanum.exe" + detail + ".",
            PrototypeProvisionStatus.CacheWriteFailed => "The prepared game data could not be saved in the settings folder" + detail + ".",
            PrototypeProvisionStatus.Cancelled => "Preparing the game data was cancelled. Press Play to start again.",
            _ => result.Status + detail,
        };
    }

    /// <summary>A failed or refused unpack in words (<paramref name="target"/> names where partial files may remain).</summary>
    public static string Describe(GogInstallResult result, string? target = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        var detail = result.Detail is { Length: > 0 } text ? $" ({text})" : "";
        var partial = target is null ? "" : $" Files may be left in {target}; empty it or choose another folder before trying again.";
        return result.Status switch
        {
            GogInstallStatus.Unpacked => "Unpacked.",
            GogInstallStatus.InvalidPath => "That installer or folder cannot be used" + detail + ".",
            GogInstallStatus.InstallerMissing => "The installer file does not exist" + detail + ".",
            GogInstallStatus.ToolFailed => "innoextract could not be run" + detail + ".",
            GogInstallStatus.NotArcanumInstaller => "That is not the GOG offline installer of Arcanum" + detail + ".",
            GogInstallStatus.MissingParts => "The installer needs more files (.bin parts) next to it" + detail + ". Keep all the downloaded parts in one folder.",
            GogInstallStatus.TargetNotEmpty => "Choose a new or empty folder to unpack into; that one has files in it" + detail + ".",
            GogInstallStatus.NotEnoughSpace => "Not enough free disk space to unpack" + detail + ".",
            GogInstallStatus.VerifyFailed => "The installer failed its checksum test and was not unpacked" + detail + ". Download it again.",
            GogInstallStatus.ExtractFailed => "Unpacking failed" + detail + "." + partial,
            GogInstallStatus.NotAGameFolder => "The unpacked folder is not a game folder the game can open" + detail + "." + partial,
            GogInstallStatus.FingerprintMismatch => "The unpacked Arcanum.exe is not the verified 1.0.7.4 executable" + detail + "." + partial,
            GogInstallStatus.Cancelled => "Unpacking was cancelled." + partial,
            _ => result.Status + detail,
        };
    }

    /// <summary>The copy's progress line: the stage, the files and the megabytes.</summary>
    public static string Describe(SteamImportProgress progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        return progress.Stage switch
        {
            SteamImportStage.Checking => "Checking the download…",
            SteamImportStage.Verifying => "Checking the downloaded archives…"
                + (progress.BytesTotal >= 1024 * 1024 ? $" {progress.BytesDone / (1024 * 1024)}/{progress.BytesTotal / (1024 * 1024)} MB" : ""),
            SteamImportStage.Copying => $"Copying the game files… {progress.FilesDone}/{progress.FilesTotal} files, "
                + $"{progress.BytesDone / (1024 * 1024)}/{progress.BytesTotal / (1024 * 1024)} MB",
            _ => "Checking the copied game folder…",
        };
    }

    /// <summary>A failed or refused copy in words (<paramref name="target"/> names where partial files may remain).</summary>
    public static string Describe(SteamImportResult result, string? target = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        var detail = result.Detail is { Length: > 0 } text ? $" ({text})" : "";
        var partial = target is null || !result.Partial ? "" : $" Files may be left in {target}; empty it or choose another folder before trying again.";
        return result.Status switch
        {
            SteamImportStatus.Imported => "Copied.",
            SteamImportStatus.InvalidPath => "That folder cannot be used" + detail + ".",
            SteamImportStatus.SourceMissing => "The downloaded folder does not exist" + detail + ".",
            SteamImportStatus.Incomplete => "The download is not complete" + detail + ". Wait for \"Depot download complete\" in the Steam console, "
                + "or run the command again. A folder you choose can be depot_" + SteamDepot.DepotId + " or its "
                + GameFolderLocator.GameSubfolderName + " folder.",
            SteamImportStatus.UnsupportedSource => "That folder cannot be copied" + detail + "." + partial,
            SteamImportStatus.TargetNotEmpty => "Choose a new or empty folder to copy into; that one has files in it" + detail + ".",
            SteamImportStatus.NotEnoughSpace => "Not enough free disk space to copy" + detail + ".",
            SteamImportStatus.SourceChanged => "Steam seems to be still downloading" + detail + "." + partial,
            SteamImportStatus.CopyFailed => "Copying failed" + detail + "." + partial,
            SteamImportStatus.NotAGameFolder => "The copied folder is not a game folder the game can open" + detail + "." + partial,
            SteamImportStatus.Cancelled => "Copying was cancelled." + partial,
            _ => result.Status + detail,
        };
    }

    public static string Origin(GameFolderOrigin origin) => origin switch
    {
        GameFolderOrigin.Registry => "GOG registry",
        GameFolderOrigin.DefaultFolder => "default folder",
        GameFolderOrigin.CrossOverBottle => "CrossOver bottle",
        GameFolderOrigin.Wrapper => "Wine wrapper",
        _ => "chosen",
    };
}
