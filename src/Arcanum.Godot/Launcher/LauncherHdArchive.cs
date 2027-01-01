using System.Diagnostics;
using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The launcher's install of the HD from one archive at work: the file dialog, the unpacking on a worker, and after it HD On with the installed pack in force
/// for this very start. While it runs nothing that reads the HD, and no Play, is offered. (ARC-DEV-6658)
/// </summary>
internal sealed class LauncherHdArchive
{
    private static readonly TimeSpan LeaveAlone = TimeSpan.FromSeconds(5), FolderPatience = TimeSpan.FromSeconds(10);
    private readonly LauncherPanel _panel;
    private readonly HdArchiveInstaller _installer;
    private readonly LauncherHdArchiveScreen _screen = new(OperatingSystem.IsWindows(), OperatingSystem.IsLinux());
    private readonly Action _release;
    private readonly Func<HdArchiveDescription, IReadOnlyList<string>> _installed;
    private readonly HdArchiveFolderPort _folder;
    private readonly LauncherSecondPress _secondPress;
    private HdArchiveDescription? _here;
    private bool _hereKnown;
    private CancellationTokenSource? _work, _look;
    private long _done, _all;
    private volatile bool _exchanging;

    /// <param name="release">Lets go of every picture and font of the HD the launcher holds.</param>
    /// <param name="installed">Turns HD on with the pack source Auto and tells what the player should know about what the game reads now.</param>
    public LauncherHdArchive(LauncherPanel panel, HdArchiveInstaller installer, HdArchiveRepair repair, Action release, Func<HdArchiveDescription, IReadOnlyList<string>> installed, HdArchiveFolderPort folder)
    {
        (_panel, _installer, _release, _installed, _folder) = (panel, installer, release, installed, folder);
        _secondPress = new(panel.Clock);
        panel.HdArchivePressed += Press;
        panel.HdArchiveChosen += path => _ = InstallAsync(path);
        panel.HdArchiveFolderChosen += Watch;
        panel.QuitRequested += Cancel;
        panel.TreeExiting += Cancel;
        panel.TreeExiting += () => _look?.Cancel();
        _screen.Installed(null, null, repair);
        _screen.Look(folder.Get());
        Show();
        Ready = StartAsync(repair);
    }

    /// <summary>The first look at the installed HD and then into the folder of the archives, for the self-test to await.</summary>
    internal Task Ready { get; }

    /// <summary>The self-test's stand-in for the installer: an install that runs until it is cancelled.</summary>
    internal Func<CancellationToken, HdArchiveResult>? InstallForSelfTest { get; init; }

    private async Task StartAsync(HdArchiveRepair repair)
    {
        await InspectAsync(repair);
        if (!_screen.Working) await LookAsync(); // else the end of the install looks
    }

    /// <summary>Another folder to look into, or null for none.</summary>
    private void Watch(string? folder)
    {
        if (_screen.Working) return;
        _folder.Set(folder);
        _ = LookAsync();
    }

    /// <summary>Looks for a newer archive on a worker, which no quit and no Play waits for: a cloud program's disk may hold it as long as it likes.</summary>
    internal async Task LookAsync()
    {
        _look?.Cancel();
        var folder = _folder.Get();
        _screen.Look(folder);
        Show();
        if (folder is null || !_hereKnown) return; // without the installed HD every archive would seem newer; the start looks when it knows it
        var own = _look = new CancellationTokenSource();
        var (installed, clock) = (_here, Stopwatch.StartNew());
        HdArchiveLookResult result;
        try
        {
            var task = Task.Run(() => HdArchiveLook.In(folder, installed, HdFileProbe.Place, cancel: own.Token));
            if (await Task.WhenAny(task, Task.Delay(FolderPatience)) != task && Mine()) { _screen.LookWaits(); Show(); }
            result = await task;
        }
        catch (OperationCanceledException) { return; }
        catch (Exception error)
        {
            GD.PrintErr($"ARC-DEV-6659 look for an HD archive FAILED: {error.GetType().Name}");
            result = new(HdArchiveLookStatus.NoFolder);
        }
        if (!Mine()) return;
        // No name of a folder or a file is printed: a cloud program puts the account into them.
        GD.Print($"ARC-DEV-6659 look for an HD archive status={result.Status} place={result.Place} created={result.Archive?.Created.ToString("O") ?? "none"} installed={installed?.Created.ToString("O") ?? "none"} ms={clock.ElapsedMilliseconds}");
        _screen.Looked(result);
        Show();
        bool Mine() => _look == own && !own.IsCancellationRequested && GodotObject.IsInstanceValid(_panel);
    }

    private void Cancel() => _work?.Cancel();
    private void Show() { if (GodotObject.IsInstanceValid(_panel)) _panel.HdArchive = _screen; }

    private void Press()
    {
        if (_secondPress.IsNow) return;
        if (!_screen.Working)
        {
            if (_screen.Offer?.File is { } found) _ = InstallAsync(found); else _panel.PickHdArchive();
            return;
        }
        _panel.AskStop(LauncherWorkKind.Hd, () => { Cancel(); _screen.Stop(); Show(); });
    }

    /// <summary>Which HD is installed and whether this build reads it; the pack's manifest alone has megabytes. What a killed install left goes too.</summary>
    private async Task InspectAsync(HdArchiveRepair repair)
    {
        try
        {
            var task = Task.Run(() => { _installer.Sweep(); return _installer.Inspect(); });
            _ = ViewerEngineTeardown.Work.Track(task);
            var (installed, problem) = await task;
            if (_hereKnown) return; // an install ended meanwhile and knows better
            _here = installed;
            if (_screen.Working || !GodotObject.IsInstanceValid(_panel)) return;
            GD.Print($"ARC-DEV-6658 installed HD created={installed?.Created.ToString("O") ?? "none"} problem={problem ?? "none"} repair={repair}");
            _screen.Installed(installed, problem, repair);
            Show();
        }
        catch (Exception error) { GD.PrintErr($"ARC-DEV-6658 installed HD FAILED: {error.GetType().Name}: {error.Message}"); }
        finally { _hereKnown = true; }
    }

    internal async Task InstallAsync(string archive)
    {
        if (_panel._busy || !_screen.Begin()) return;
        using var work = _work = new CancellationTokenSource();
        (_done, _all, _exchanging) = (0, 0, false);
        _release();
        Show();
        _secondPress.Turned();
        var clock = Stopwatch.StartNew();
        HdArchiveResult? end;
        try
        {
            // Tracked, so a quit waits a moment for it.
            var task = Task.Run(() => InstallForSelfTest is { } stand ? stand(work.Token) : HdFileProbe.IsOnlineOnly(archive) ? null : _installer.Install(archive, (done, all) => { Volatile.Write(ref _all, all); Volatile.Write(ref _done, done); }, () => _exchanging = true, work.Token));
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
        _secondPress.Turned();
        if (end is { Status: HdArchiveStatus.Installed, Archive: { } now })
        {
            (_here, _hereKnown) = (now, true);
            _folder.Set(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(archive)));
        }
        else if (!_screen.Looking) return;
        await LookAsync();
    }
}

/// <summary>Where the launcher keeps the folder of the archives.</summary>
/// <param name="Get">The folder, null for none.</param>
/// <param name="Set">Stores another one, or null to forget it.</param>
internal sealed record HdArchiveFolderPort(Func<string?> Get, Action<string?> Set);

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

    internal static HdArchiveInstaller InstallerFor(string userFolder) => new(userFolder, GogInstallerUnpacker.DiskFreeSpace, SteamwovenKitCheck.Problem) { PackOptions = GodotWebp.Pack };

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
