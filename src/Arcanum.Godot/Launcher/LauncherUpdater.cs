using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The launcher's update at work: the build an earlier start found, one look for a published build when the screen first opens, the download when the player presses the button, and
/// the restart that puts the new build in place. All of it runs beside the screen; a look that fails is only a line in the log. What the look found is remembered
/// for the next start, and Play or Quit answers the offer the player saw. (ARC-DEV-6399, ARC-DEV-6423)
/// </summary>
internal sealed class LauncherUpdater
{
    private readonly LauncherPanel _panel;
    private readonly LauncherUpdateHost _updates;
    private readonly LauncherUpdatePlace _place;
    private readonly Action<LauncherFoundUpdate?> _remember;
    private LauncherFoundUpdate? _found;
    private readonly LauncherUpdateScreen _screen;
    private readonly string _userFolder;
    private readonly LauncherSecondPress _secondPress;
    private CancellationTokenSource? _work;
    private bool _looked;
    private long _bytes;
    private volatile bool _unpacking;

    /// <summary>Gives <paramref name="panel"/> its updater and starts the look when <paramref name="shown"/> has it on; the choice and the found build are stored
    /// in the settings file <paramref name="settings"/> as soon as they change, and <paramref name="changed"/> gets them for the screen. A run without
    /// <paramref name="updates"/> has no update line.</summary>
    public static void Attach(LauncherPanel panel, string? settings, LauncherSettings shown, LauncherUpdateHost? updates, Action<Action<LauncherScreen>> changed)
    {
        // The file is read again, so only this choice changes in it.
        panel.LookForUpdatesRequested += on =>
        {
            var saved = settings is null ? (LauncherSettingsSaveStatus?)null : LauncherSettingsFile.Change(settings, stored => stored with { LookForUpdates = on });
            changed(launcher => { launcher.SetLookForUpdates(on); if (saved is { } answer) launcher.Kept(answer); });
            GD.Print($"ARC-DEV-6399 look for updates={on} save={saved?.ToString() ?? "skipped (automated run)"}");
        };
        if (updates is null) return;
        var updater = new LauncherUpdater(panel, updates, shown.FoundUpdate, found =>
        {
            LauncherUpdateHost.Remember(settings, found);
            changed(launcher => launcher.SetFoundUpdate(found));
        });
        panel.LookForUpdatesRequested += updater.Look;
        updater.Look(shown.LookForUpdates);
    }

    private LauncherUpdater(LauncherPanel panel, LauncherUpdateHost updates, LauncherFoundUpdate? found, Action<LauncherFoundUpdate?> remember)
    {
        (_panel, _updates, _place, _userFolder, _found, _remember) = (panel, updates, updates.Place, updates.UserFolder, found, remember);
        _screen = new LauncherUpdateScreen(updates.Running, _place);
        if (LauncherUpdateExchange.TakeResult(_userFolder) is { } result)
        {
            GD.Print("ARC-DEV-6399 last exchange " + result.Detail);
            _screen.LastExchange(result);
        }
        _secondPress = new(panel.Clock);
        panel.UpdateActionRequested += Act;
        panel.UpdatePageRequested += () => OS.ShellOpen(LauncherUpdateSource.Page);
        panel.PlayRequested += Cancel; // the game would go on over a download nobody sees
        panel.PlayRequested += Answer;
        panel.QuitRequested += Answer;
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
        else if (!_looked)
        {
            _looked = true;
            // Shown at once, with or without a network; the look then confirms or replaces it.
            if (_found is { } found) { _screen.Looked(new(LauncherUpdateStatus.Done, found.Build)); Show(); }
            _ = LookAsync();
        }
    }

    /// <summary>The player saw the offer and went on: this build opens the launcher no more. Written again when it was answered before, because Reset settings
    /// may have cleared it.</summary>
    private void Answer()
    {
        if (_screen.Build is not null && _found is { } found) Remember(found with { Answered = true });
    }

    private void Remember(LauncherFoundUpdate? found) => _remember(_found = found);

    private void Cancel() => _work?.Cancel();

    private void Show() { if (GodotObject.IsInstanceValid(_panel)) _panel.Update = _screen; }

    private async Task LookAsync()
    {
        using var work = _work = new CancellationTokenSource();
        try
        {
            var look = await Task.Run(() => _updates.Look(work.Token));
            if (work.IsCancellationRequested || !GodotObject.IsInstanceValid(_panel)) return;
            _screen.Looked(look);
            if (_updates.After(_found, look) is var found && found != _found) Remember(found);
            GD.Print($"ARC-DEV-6399 look status={look.Status} build={look.Build?.Tag ?? "none"} commit={look.Build?.Commit ?? "none"} shown={_screen.State} detail={look.Detail ?? "none"}");
            if (_screen.State == LauncherUpdateState.UpToDate) await Task.Run(() => LauncherUpdateExchange.Clean(_place)); // what an interrupted update left
        }
        catch (Exception error) { GD.PrintErr($"ARC-DEV-6399 look FAILED: {error.GetType().Name}: {error.Message}"); }
        finally { if (_work == work) _work = null; }
        Show();
    }

    private void Act()
    {
        if (_secondPress.IsNow) return;
        if (_screen.State is LauncherUpdateState.Downloading or LauncherUpdateState.Unpacking) _panel.AskStop(LauncherWorkKind.Build, Cancel);
        else if (_screen.State == LauncherUpdateState.Ready) _ = RestartAsync();
        else if (_screen.Begin())
        {
            Cancel(); // a look still under way: its answer would come over the download
            _ = InstallAsync(_screen.Build!);
        }
    }

    private async Task InstallAsync(LauncherUpdateManifest build)
    {
        using var work = _work = new CancellationTokenSource();
        (_bytes, _unpacking) = (0, false);
        Show();
        _secondPress.Turned();
        GD.Print($"ARC-DEV-6399 download build={build.Tag}");
        (LauncherUpdateStatus Status, string? Detail) end;
        try
        {
            using var source = new LauncherUpdateSource();
            // Tracked, so a quit waits a moment for it: the disk image is unmounted then.
            var task = Task.Run(() => _updates.PrepareForSelfTest is { } stand ? stand(work.Token) : LauncherUpdateExchange.PrepareAsync(source, build, _place, bytes => Volatile.Write(ref _bytes, bytes), () => _unpacking = true, work.Token));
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
        _secondPress.Turned();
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
