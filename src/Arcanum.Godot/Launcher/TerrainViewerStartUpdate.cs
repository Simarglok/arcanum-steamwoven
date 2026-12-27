using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

// The look for a newer build at a start that goes straight to the game. It runs behind the game and only remembers what it found; the next start then
// opens the launcher with the offer. (ARC-DEV-6423)
public partial class TerrainViewerApp
{
    /// <summary>The self-test's build, place and answers instead of a player's package.</summary>
    private protected LauncherUpdateHost? _launcherUpdatesForSelfTest;
    /// <summary>The look behind the game, for the self-test to await.</summary>
    private protected Task? _startLook;

    private LauncherUpdateHost? LauncherUpdates() => _launcherUpdatesForSelfTest ?? LauncherUpdateHost.Player();

    /// <summary>The settings of this start without a found build that is no longer newer than the running one: it was installed.</summary>
    private LauncherSettings ForgetInstalledUpdate(LauncherSettings settings, LauncherUpdateHost? updates)
    {
        if (updates is null || settings.FoundUpdate is not { } found || found.Build.NewerThan(updates.Running.Commit, updates.Running.Time)) return settings;
        LauncherUpdateHost.Remember(LauncherSettingsPath(), null);
        return _launcherSettings = settings with { FoundUpdate = null };
    }

    /// <summary>Asks once, off the main thread, when the setting allows it.</summary>
    private void LookForUpdateBehindGame()
    {
        if (!_launcherSettings.LookForUpdates || LauncherSettingsPath() is not { } path || LauncherUpdates() is not { } updates) return;
        _startLook = LookBehindGameAsync(updates, path);
    }

    private async Task LookBehindGameAsync(LauncherUpdateHost updates, string path)
    {
        using var cancel = new CancellationTokenSource();
        void End() => cancel.Cancel();
        TreeExiting += End;
        try
        {
            var look = await Task.Run(() => updates.Look(cancel.Token));
            if (cancel.IsCancellationRequested) return;
            var found = updates.After(LauncherSettingsFile.Load(path).Settings.FoundUpdate, look);
            GD.Print($"ARC-DEV-6423 look behind the game status={look.Status} build={look.Build?.Tag ?? "none"} newer={found is not null} detail={look.Detail ?? "none"}");
            LauncherUpdateHost.Remember(path, found);
            _launcherSettings = _launcherSettings with { FoundUpdate = found };
        }
        catch (Exception error) { GD.PrintErr($"ARC-DEV-6423 look behind the game FAILED: {error.GetType().Name}: {error.Message}"); }
        finally { if (IsInstanceValid(this)) TreeExiting -= End; }
    }
}
