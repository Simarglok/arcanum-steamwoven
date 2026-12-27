using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The look for a newer build at a start that goes straight to the game. It runs behind the game and only remembers what it found; the next start then
/// opens the launcher with the offer. (ARC-DEV-6423)
/// </summary>
/// <param name="updates">Null for a run that never looks.</param>
/// <param name="settings">The settings file; null for an automated run without one.</param>
internal sealed class LauncherStartUpdate(LauncherUpdateHost? updates, string? settings)
{
    public LauncherUpdateHost? Updates => updates;
    /// <summary>The build an offer is measured against; null for a run that never looks.</summary>
    public ViewerBuildInfo? Running => updates?.Running;
    /// <summary>The look behind the game, for the self-test to await; null while there was none.</summary>
    public Task? Behind { get; private set; }

    /// <summary>The settings as read, without a found build that is no longer newer than the running one: it was installed.</summary>
    public LauncherSettingsRead ForgetInstalled(LauncherSettingsRead read)
    {
        if (updates is null || read.Settings.FoundUpdate is not { } found || found.Build.NewerThan(updates.Running.Commit, updates.Running.Time)) return read;
        LauncherUpdateHost.Remember(settings, null);
        return read with { Settings = read.Settings with { FoundUpdate = null } };
    }

    /// <summary>Asks once, off the main thread, when the setting <paramref name="on"/> allows it; the look ends with <paramref name="game"/>.</summary>
    public void Look(Node game, bool on)
    {
        if (on && updates is not null && settings is not null) Behind = LookAsync(game, updates, settings);
    }

    private static async Task LookAsync(Node game, LauncherUpdateHost updates, string settings)
    {
        using var cancel = new CancellationTokenSource();
        void End() => cancel.Cancel();
        game.TreeExiting += End;
        try
        {
            var look = await Task.Run(() => updates.Look(cancel.Token));
            if (cancel.IsCancellationRequested) return;
            var found = updates.After(LauncherSettingsFile.Load(settings).Settings.FoundUpdate, look);
            GD.Print($"ARC-DEV-6423 look behind the game status={look.Status} build={look.Build?.Tag ?? "none"} newer={found is not null} detail={look.Detail ?? "none"}");
            LauncherUpdateHost.Remember(settings, found);
        }
        catch (Exception error) { GD.PrintErr($"ARC-DEV-6423 look behind the game FAILED: {error.GetType().Name}: {error.Message}"); }
        finally { if (GodotObject.IsInstanceValid(game)) game.TreeExiting -= End; }
    }
}
