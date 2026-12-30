using System.Diagnostics;
using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The launcher's install of the HD from one archive at work: the file dialog, the unpacking on a worker, and after it HD On with the installed pack in force
/// for this very start. While it runs nothing that reads the HD, and no Play, is offered. (ARC-DEV-6658)
/// </summary>
internal sealed class LauncherHdArchive
{
    private static readonly TimeSpan LeaveAlone = TimeSpan.FromSeconds(5);
    private readonly LauncherPanel _panel;
    private readonly HdArchiveInstaller _installer;
    private readonly LauncherHdArchiveScreen _screen = new(OperatingSystem.IsWindows());
    private readonly Action _release;
    private readonly Func<HdArchiveDescription, IReadOnlyList<string>> _installed;
    private CancellationTokenSource? _work;
    private long _done, _all;
    private volatile bool _exchanging;

    /// <param name="release">Lets go of every picture and font of the HD the launcher holds.</param>
    /// <param name="installed">Turns HD on with the pack source Auto and tells what the player should know about what the game reads now.</param>
    public LauncherHdArchive(LauncherPanel panel, HdArchiveInstaller installer, HdArchiveRepair repair, Action release, Func<HdArchiveDescription, IReadOnlyList<string>> installed)
    {
        (_panel, _installer, _release, _installed) = (panel, installer, release, installed);
        panel.HdArchivePressed += Press;
        panel.HdArchiveChosen += path => _ = InstallAsync(path);
        panel.QuitRequested += Cancel;
        panel.TreeExiting += Cancel;
        _screen.Installed(null, null, repair);
        Show();
        _ = InspectAsync(repair);
    }

    private void Cancel() => _work?.Cancel();
    private void Show() { if (GodotObject.IsInstanceValid(_panel)) _panel.HdArchive = _screen; }

    private void Press()
    {
        if (!_screen.Working) { _panel.PickHdArchive(); return; }
        Cancel();
        _screen.Stop();
        Show();
    }

    /// <summary>Which HD is installed and whether this build reads it; the pack's manifest alone has megabytes. What a killed install left goes too.</summary>
    private async Task InspectAsync(HdArchiveRepair repair)
    {
        try
        {
            var task = Task.Run(() => { _installer.Sweep(); return _installer.Inspect(); });
            _ = ViewerEngineTeardown.Work.Track(task);
            var (installed, problem) = await task;
            if (_screen.Working || !GodotObject.IsInstanceValid(_panel)) return;
            GD.Print($"ARC-DEV-6658 installed HD created={installed?.Created.ToString("O") ?? "none"} problem={problem ?? "none"} repair={repair}");
            _screen.Installed(installed, problem, repair);
            Show();
        }
        catch (Exception error) { GD.PrintErr($"ARC-DEV-6658 installed HD FAILED: {error.GetType().Name}: {error.Message}"); }
    }

    internal async Task InstallAsync(string archive)
    {
        if (_panel._busy || !_screen.Begin()) return;
        using var work = _work = new CancellationTokenSource();
        (_done, _all, _exchanging) = (0, 0, false);
        _release();
        Show();
        var clock = Stopwatch.StartNew();
        HdArchiveResult? end;
        try
        {
            // Tracked, so a quit waits a moment for it.
            var task = Task.Run(() => HdFileProbe.IsOnlineOnly(archive) ? null : _installer.Install(archive, (done, all) => { Volatile.Write(ref _all, all); Volatile.Write(ref _done, done); }, () => _exchanging = true, work.Token));
            _ = ViewerEngineTeardown.Work.Track(task);
            // The worker only leaves its numbers; the screen is drawn from here, on the main thread.
            TimeSpan? stopped = null;
            while (await Task.WhenAny(task, Task.Delay(100)) != task)
            {
                // A read that waits for a cloud hears no cancel. The worker is left alone then: it begins no exchange any more, and clears up when the read ends.
                if (work.IsCancellationRequested && !_exchanging && clock.Elapsed - (stopped ??= clock.Elapsed) > LeaveAlone) break;
                if (!GodotObject.IsInstanceValid(_panel)) continue;
                _screen.Report(Volatile.Read(ref _done), Volatile.Read(ref _all), _exchanging, clock.Elapsed);
                Show();
            }
            end = task.IsCompleted ? await task : new(HdArchiveStatus.Cancelled, null, "the worker still waits for the file");
        }
        // Whatever escapes must still end the install on the screen.
        catch (Exception error) { end = new(HdArchiveStatus.CannotWrite, null, error.GetType().Name + ": " + error.Message); }
        finally { if (_work == work) _work = null; }
        // No path of the player is printed.
        GD.Print($"ARC-DEV-6658 HD install status={end?.Status.ToString() ?? "OnlineOnly"} created={end?.Archive?.Created.ToString("O") ?? "none"} files={end?.Archive?.Files ?? 0} bytes={end?.Archive?.Bytes ?? 0} ms={clock.ElapsedMilliseconds} detail={end?.Detail ?? "none"}");
        if (!GodotObject.IsInstanceValid(_panel)) return;
        if (end is null) _screen.OnlineOnly();
        else
        {
            IReadOnlyList<string> notes = [];
            try { if (end is { Status: HdArchiveStatus.Installed, Archive: { } archived }) notes = _installed(archived); }
            catch (Exception error)
            {
                GD.PrintErr($"ARC-DEV-6658 after the install FAILED: {error.GetType().Name}: {error.Message}");
                notes = ["The game's HD settings could not be changed: start the game again and look at the HD rows."];
            }
            _screen.Ended(end, notes);
        }
        Show();
    }
}

/// <summary>The HD in the game's user folder as every start reads it: after an exchange that was cut off, first the old folders come back; while that is not possible,
/// neither the pack nor the kit is read, never a mix of two. (ARC-DEV-6658)</summary>
internal static class InstalledHd
{
    private static HdArchiveRepair _repair;
    private static long _askAgain;
    private static HdArchiveInstaller? _installer;

    public static HdArchiveInstaller Installer => _installer ??= InstallerFor(OS.GetUserDataDir());
    /// <summary>What this start found of a half-done exchange.</summary>
    public static HdArchiveRepair Repaired { get { _ = Whole; return _repair; } }

    public static string PacksFolder => Folder("user://hd-packs");
    public static string KitFolder => Folder("user://steamwoven-ui/baked");

    internal static HdArchiveInstaller InstallerFor(string userFolder) => new(userFolder, GogInstallerUnpacker.DiskFreeSpace, SteamwovenKitCheck.Problem);

    private static string Folder(string path) => ProjectSettings.GlobalizePath(Whole ? path : path + ".not-whole");

    private static bool Whole
    {
        get
        {
            // Several readers ask in a row at a start, and each try waits for the folder's user.
            if (_repair == HdArchiveRepair.NotYet && System.Environment.TickCount64 < _askAgain) return false;
            var repair = Installer.Repair();
            if (repair == HdArchiveRepair.NotYet) _askAgain = System.Environment.TickCount64 + 5000;
            if (repair != HdArchiveRepair.Nothing) GD.Print($"ARC-DEV-6658 half-done HD exchange: {_repair = repair}");
            else if (_repair == HdArchiveRepair.NotYet) _repair = HdArchiveRepair.Nothing; // the other copy of the game has finished
            return repair != HdArchiveRepair.NotYet;
        }
    }
}
