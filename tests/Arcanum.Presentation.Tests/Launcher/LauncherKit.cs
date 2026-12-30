using Arcanum.Data.Content;
using Arcanum.Data.Hd;
using Arcanum.Input;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;

namespace Arcanum.Presentation.Tests.Launcher;

/// <summary>States of the launcher for the tests of its pages, made by the same calls the client makes. (ARC-UI-6743)</summary>
internal sealed class LauncherKit
{
    public static readonly GameFolderCheck Folder = Ready("Arcanum");
    public static readonly LauncherSettings Stored = LauncherSettings.Defaults.WithGameFolder(Folder);
    private static readonly LauncherUpdatePlace Place = new(LauncherUpdatePlaceStatus.Ready, LauncherUpdateSystem.WindowsX64, "games", "Arcanum Steamwoven.exe");
    public static readonly LauncherUpdateManifest Build = new("nightly-2026-12-29", new string('a', 40), "2026-12-29", new(2026, 12, 29, 1, 2, 3, TimeSpan.Zero),
        [new(LauncherUpdateSystem.WindowsX64, "a.zip", 214_000_000, new string('0', 64))]);
    private static readonly ViewerBuildInfo Running = new(new string('b', 40), "2026-12-20") { Time = Build.Time.AddDays(-9) };

    public static GameFolderCheck Ready(string name) => new(GameFolderStatus.Ready, At(name), GameFolderOrigin.DefaultFolder, Identity: new("1.0.7.4", 13, new string('a', 64), true, []));
    public static GameFolderCheck Broken(string name) => new(GameFolderStatus.MissingFolder, At(name), GameFolderOrigin.Chosen);
    public static string At(string name) => Path.Combine(Path.GetTempPath(), "arc-kit", name);
    public static HdArchiveDescription HdOf(int day) => new(new(2026, 12, day, 12, 0, 0, TimeSpan.Zero), "p", new('0', 64), null, new('0', 64), 10, 3_410_000_000);

    /// <summary>A screen of a start with the folder <paramref name="now"/>, null for none.</summary>
    public static LauncherScreen Screen(LauncherShowReason reason = LauncherShowReason.Requested, LauncherSettings? settings = null, GameFolderCheck? now = null, bool none = false,
        LauncherSettingsReadStatus file = LauncherSettingsReadStatus.Read, params GameFolderCheck[] found)
    {
        var used = settings ?? Stored;
        var folder = none ? null : now ?? Folder;
        return new(new(file, used, [], []), new(folder is { Ready: true } ? GameFolderStartupStatus.Ready : GameFolderStartupStatus.NotFound, folder is { Ready: true } ? folder : null, null, folder,
            new(found), reason == LauncherShowReason.InstallationChanged, true, used, false), reason);
    }

    public static LauncherState State(LauncherScreen? screen = null, bool hd = true) => new(screen ?? Screen(), AreaGameSettings.Defaults with { HdInterface = hd }) { Build = Running };

    /// <param name="installed">The day of the installed HD; null for none.</param>
    /// <param name="offer">The day of a newer one in the folder; null for none.</param>
    public static LauncherHdArchiveScreen Archive(int? installed = 20, int? offer = null, string? problem = null, HdArchiveRepair repair = HdArchiveRepair.Nothing)
    {
        var archive = new LauncherHdArchiveScreen(windows: true);
        archive.Installed(installed is { } day ? HdOf(day) : null, problem, repair);
        if (offer is not { } newer) return archive;
        archive.Look(At("Downloads"));
        archive.Looked(new(HdArchiveLookStatus.Newer, At("steamwoven-hd.zip"), HdOf(newer)));
        return archive;
    }

    public static LauncherUpdateScreen Update(LauncherUpdateState state, LauncherUpdatePlaceStatus place = LauncherUpdatePlaceStatus.Ready)
    {
        var update = new LauncherUpdateScreen(state == LauncherUpdateState.UpToDate ? Running with { Time = Build.Time.AddDays(1) } : Running, Place with { Status = place });
        update.Looked(new(LauncherUpdateStatus.Done, Build));
        if (state is LauncherUpdateState.UpToDate or LauncherUpdateState.Offered or LauncherUpdateState.Blocked) return update;
        update.Begin();
        update.Downloaded(82_000_000);
        if (state == LauncherUpdateState.Unpacking) update.Unpacking();
        if (state == LauncherUpdateState.Failed) update.Ended(LauncherUpdateStatus.NoAnswer);
        if (state is LauncherUpdateState.Ready or LauncherUpdateState.Restarting) update.Ended(LauncherUpdateStatus.Done);
        if (state == LauncherUpdateState.Restarting) update.Restarting();
        return update;
    }

    public static LauncherLine Line(LauncherPage page, LauncherState state, LauncherLineId id, int number = 0)
        => LauncherModel.Page(page, state).Line(new(id, number)) ?? throw new InvalidOperationException($"no line {id} on {page}");
}
