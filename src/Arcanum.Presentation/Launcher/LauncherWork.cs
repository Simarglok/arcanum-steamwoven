using System.Globalization;
using Arcanum.Session.Launcher;

namespace Arcanum.Presentation.Launcher;

public enum LauncherWorkKind { GameData, Unpack, Copy, Hd, Build }

/// <summary>An installation under way, which has the screen to itself: what is done, how far it is, what becomes of the game, and the question before it is stopped.</summary>
/// <param name="At">The step under way.</param>
/// <param name="Share">0 to 1; null while nothing can be counted.</param>
/// <param name="Count">The numbers beside the bar.</param>
/// <param name="Word">What becomes of the game meanwhile and after it.</param>
/// <param name="CanStop">False for the moments that are not cut off.</param>
public sealed record LauncherWork(LauncherWorkKind Kind, string Title, IReadOnlyList<string> Steps, int At, double? Share, string Count, string Word, bool CanStop, LauncherQuestion Question)
{
    /// <summary>Something the player should know now, such as a file that gives no data; empty without it.</summary>
    public string Remark { get; init; } = "";
    /// <summary>Play stays offered; it stops this work.</summary>
    public bool PlayStays { get; init; }
    public LauncherFocus First => new(LauncherSpot.Cancel);

    /// <summary>The work under way; null when there is none.</summary>
    public static LauncherWork? Of(LauncherScreen screen, LauncherHdArchiveScreen? archive, LauncherUpdateScreen? update)
    {
        ArgumentNullException.ThrowIfNull(screen);
        return UnderWay(screen, archive, update).FirstOrDefault();
    }

    /// <summary>Everything under way. The screen of today lets a build download beside an installation; the first is the one the player waits for.</summary>
    public static IEnumerable<LauncherWork> UnderWay(LauncherScreen screen, LauncherHdArchiveScreen? archive, LauncherUpdateScreen? update)
    {
        if (screen.Busy) yield return screen.Preparing ? GameData(screen.PreparingAt) : screen.Import is { } import ? Copy(screen.ImportAt, import.Target) : Unpack(screen.InstallAt, screen.Install?.Target ?? "");
        if (archive is { Working: true }) yield return Hd(archive);
        if (update is { Working: true }) yield return Build(update);
    }

    private static LauncherWork GameData(PrototypeProvisionProgress? at) => new(LauncherWorkKind.GameData, "Preparing the game data",
        ["Check the game data", "Prepare it from your Arcanum.exe", "Prepare the maps", "Save it"],
        at?.Stage switch { null or PrototypeProvisionStage.Checking => 0, PrototypeProvisionStage.Building => 1, PrototypeProvisionStage.BuildingMaps => 2, _ => 3 },
        Of(at?.Done, at?.Total), at is { Total: > 0 } ? $"{at.Done} of {at.Total}" : "",
        "Only at the first start, about half a minute. The game starts by itself after it; your folder is not changed.", true,
        Stop("Stop the preparation?", "The next Play begins it again."));

    private static LauncherWork Unpack(GogInstallProgress? at, string target) => new(LauncherWorkKind.Unpack, "Unpacking the GOG installer",
        ["Check the installer", "Verify its checksums", "Unpack the files", "Check the game folder"], (int)(at?.Stage ?? GogInstallStage.Checking),
        Of(at?.BytesDone, at?.BytesTotal), at is { FilesTotal: > 0 } ? Files(at.FilesDone, at.FilesTotal, at.BytesDone, at.BytesTotal) : "",
        $"The game goes into {target} and is chosen by itself. The installer is not changed.", true, Stop("Stop the unpacking?", $"The files written so far stay in {target}."));

    private static LauncherWork Copy(SteamImportProgress? at, string target) => new(LauncherWorkKind.Copy, "Copying the game from Steam",
        ["Check the download", "Verify its archives", "Copy the files", "Check the game folder"], (int)(at?.Stage ?? SteamImportStage.Checking),
        Of(at?.BytesDone, at?.BytesTotal), at is { FilesTotal: > 0 } ? Files(at.FilesDone, at.FilesTotal, at.BytesDone, at.BytesTotal) : "",
        $"The game goes into {target} and is chosen by itself. Steam's own copy stays.", true, Stop("Stop the copying?", $"The files written so far stay in {target}."));

    private static LauncherWork Hd(LauncherHdArchiveScreen archive)
    {
        var kept = archive.InstalledDate is null ? "" : "The HD you have stays";
        return new(LauncherWorkKind.Hd, "Installing the HD", ["Check the archive", "Unpack", "Put in place"],
            archive.State switch { LauncherHdArchiveState.Checking => 0, LauncherHdArchiveState.Exchanging => 2, _ => archive.Progress > 0 ? 1 : 0 },
            archive.Progress, archive.Line, (kept.Length == 0 ? "" : kept + " until the new one is whole. ") + "Play comes back when this ends.", archive.ButtonEnabled,
            Stop("Stop the installation?", kept.Length == 0 ? "No HD is installed then." : kept + ".")) { Remark = archive.Message };
    }

    private static LauncherWork Build(LauncherUpdateScreen update) => new(LauncherWorkKind.Build, $"Downloading the build of {update.Build?.Date}",
        ["Download", "Check and unpack", "Restart when you say so"],
        update.State switch { LauncherUpdateState.Downloading => 0, LauncherUpdateState.Unpacking => 1, _ => 2 }, update.Progress, update.Line,
        update.State == LauncherUpdateState.Restarting ? "The launcher comes back as the new build." : "The game you have stays as it is. You can play now, which stops the download.",
        update.State != LauncherUpdateState.Restarting, Stop("Stop the download?", "The build you have stays.")) { PlayStays = update.State != LauncherUpdateState.Restarting };

    private static LauncherQuestion Stop(string title, string left) => new(title, left, "Go on", "Stop");
    private static double? Of(long? done, long? all) => all > 0 ? Math.Clamp((double)(done ?? 0) / all.Value, 0, 1) : null;
    private static string Files(int done, int all, long bytes, long allBytes)
        => string.Create(CultureInfo.InvariantCulture, $"{done} of {all} files, {bytes / (1024 * 1024)} of {allBytes / (1024 * 1024)} MB");
}
