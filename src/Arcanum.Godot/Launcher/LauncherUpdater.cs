using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The launcher's update at work: one look for a published build when the screen first opens, the download when the player presses the button, and
/// the restart that puts the new build in place. All of it runs beside the screen; a look that fails is only a line in the log. (ARC-DEV-6399)
/// </summary>
internal sealed class LauncherUpdater
{
    private readonly LauncherPanel _panel;
    private readonly LauncherUpdatePlace _place;
    private readonly LauncherUpdateScreen _screen;
    private readonly string _userFolder;
    private CancellationTokenSource? _work;
    private bool _looked;
    private long _bytes;
    private volatile bool _unpacking;

    /// <summary>Gives <paramref name="panel"/> its updater and starts the look when <paramref name="look"/> is on; the choice is stored in the settings file
    /// <paramref name="settings"/> as soon as it changes, and <paramref name="changed"/> gets it for the screen. Only a player's package gets one: a source run, an automated run, a candidate and a profiling
    /// package are never exchanged.</summary>
    public static void Attach(LauncherPanel panel, string? settings, bool look, Action<bool> changed)
    {
        // The file is read again, so only this choice changes in it.
        panel.LookForUpdatesRequested += on =>
        {
            changed(on);
            var saved = settings is null ? (LauncherSettingsSaveStatus?)null : LauncherSettingsFile.Save(settings, LauncherSettingsFile.Load(settings).Settings with { LookForUpdates = on });
            GD.Print($"ARC-DEV-6399 look for updates={on} save={saved?.ToString() ?? "skipped (automated run)"}");
        };
        var players = OS.HasFeature("steamwoven_package") && ViewerBuild.Current.IsPackage && !ViewerAutomatedStorage.Automated
                      && !ProjectSettings.GetSetting("arcanum/candidate", false).AsBool()
                      && ProjectSettings.GetSettingWithOverride("application/config/name").AsString() == LauncherUpdateExchange.Product;
        var place = LauncherUpdateExchange.Locate(players, OS.GetExecutablePath());
        if (place.Status == LauncherUpdatePlaceStatus.NoPackage) return;
        var updater = new LauncherUpdater(panel, place, OS.GetUserDataDir());
        panel.LookForUpdatesRequested += updater.Look;
        updater.Look(look);
    }

    private LauncherUpdater(LauncherPanel panel, LauncherUpdatePlace place, string userFolder)
    {
        (_panel, _place, _userFolder) = (panel, place, userFolder);
        _screen = new LauncherUpdateScreen(ViewerBuild.Current, place);
        if (LauncherUpdateExchange.TakeResult(userFolder) is { } result)
        {
            GD.Print("ARC-DEV-6399 last exchange " + result.Detail);
            _screen.LastExchange(result);
        }
        panel.UpdateActionRequested += Act;
        panel.UpdatePageRequested += () => OS.ShellOpen(LauncherUpdateSource.Page);
        panel.PlayRequested += Cancel; // the game would go on over a download nobody sees
        panel.TreeExiting += Cancel;
        Show();
    }

    /// <summary>Looks once, when the setting allows it; turned off, a look under way ends and the line goes.</summary>
    private void Look(bool on)
    {
        // An update the player began goes on, and keeps its own cancel.
        if (_screen.Working || _screen.State == LauncherUpdateState.Ready) return;
        if (!on)
        {
            Cancel();
            _looked = false;
            _screen.TurnedOff();
            Show();
        }
        else if (!_looked) { _looked = true; _ = LookAsync(); }
    }

    private void Cancel() => _work?.Cancel();

    private void Show() { if (GodotObject.IsInstanceValid(_panel)) _panel.Update = _screen; }

    private async Task LookAsync()
    {
        using var work = _work = new CancellationTokenSource();
        try
        {
            using var source = new LauncherUpdateSource();
            var look = await Task.Run(() => source.LookAsync(work.Token));
            if (work.IsCancellationRequested || !GodotObject.IsInstanceValid(_panel)) return;
            _screen.Looked(look);
            GD.Print($"ARC-DEV-6399 look status={look.Status} build={look.Build?.Tag ?? "none"} commit={look.Build?.Commit ?? "none"} shown={_screen.State} detail={look.Detail ?? "none"}");
            if (_screen.State == LauncherUpdateState.UpToDate) await Task.Run(() => LauncherUpdateExchange.Clean(_place)); // what an interrupted update left
        }
        catch (Exception error) { GD.PrintErr($"ARC-DEV-6399 look FAILED: {error.GetType().Name}: {error.Message}"); }
        finally { if (_work == work) _work = null; }
        Show();
    }

    private void Act()
    {
        if (_screen.State is LauncherUpdateState.Downloading or LauncherUpdateState.Unpacking) Cancel();
        else if (_screen.State == LauncherUpdateState.Ready) _ = RestartAsync();
        else if (_work is null && _screen.Begin()) _ = InstallAsync(_screen.Build!);
    }

    private async Task InstallAsync(LauncherUpdateManifest build)
    {
        using var work = _work = new CancellationTokenSource();
        (_bytes, _unpacking) = (0, false);
        Show();
        GD.Print($"ARC-DEV-6399 download build={build.Tag}");
        (LauncherUpdateStatus Status, string? Detail) end;
        try
        {
            using var source = new LauncherUpdateSource();
            // Tracked, so a quit waits a moment for it: the disk image is unmounted then.
            var task = Task.Run(() => LauncherUpdateExchange.PrepareAsync(source, build, _place, bytes => Volatile.Write(ref _bytes, bytes), () => _unpacking = true, work.Token));
            _ = ViewerEngineTeardown.Work.Track(task);
            // The worker only leaves its numbers; the screen is drawn from here, on the main thread.
            while (await Task.WhenAny(task, Task.Delay(100)) != task)
            {
                if (!GodotObject.IsInstanceValid(_panel)) continue;
                _screen.Downloaded(Volatile.Read(ref _bytes));
                if (_unpacking) _screen.Unpacking();
                Show();
            }
            end = await task;
        }
        // Whatever escapes must still end the download on the screen.
        catch (Exception error) { end = (LauncherUpdateStatus.CannotWrite, error.GetType().Name + ": " + error.Message); }
        finally { if (_work == work) _work = null; }
        GD.Print($"ARC-DEV-6399 install status={end.Status} detail={end.Detail ?? "none"}");
        _screen.Ended(end.Status);
        Show();
    }

    /// <summary>Hands over to the helper and quits; it puts the new build in place once this program has ended.</summary>
    private async Task RestartAsync()
    {
        _screen.Restarting();
        Show();
        var began = false;
        try { began = await LauncherUpdateExchange.StartHelperAsync(_place, _userFolder, System.Environment.ProcessId); }
        catch (Exception error) { GD.PrintErr($"ARC-DEV-6399 helper FAILED: {error.GetType().Name}: {error.Message}"); }
        GD.Print($"ARC-DEV-6399 helper began={began}");
        if (!GodotObject.IsInstanceValid(_panel)) return;
        if (began) { _panel.GetTree().Quit(); return; }
        _screen.RestartFailed();
        Show();
    }
}
