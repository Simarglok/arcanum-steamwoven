using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>Stores the launcher's own settings (rules, monitor, show at start, movies, drawing thread, hold to quit, debug mode) as soon as they are chosen, so none is lost without Play. The game folder is not among them: Play
/// confirms it. (ARC-UI-6743)</summary>
internal static class LauncherKeptChoices
{
    /// <param name="file">Null for an automated run without a file: a choice then holds for the run.</param>
    /// <param name="run">Changes the settings this run goes by.</param>
    /// <param name="changed">Changes the screen and draws it.</param>
    public static void Attach(LauncherPanel panel, string? file, Action<Func<LauncherSettings, LauncherSettings>> run, Action<Action<LauncherScreen>> changed)
        => panel.ChoiceRequested += change => changed(launcher =>
        {
            launcher.Choose(change);
            run(change);
            var saved = file is null ? (LauncherSettingsSaveStatus?)null : LauncherSettingsFile.Change(file, change);
            if (saved is { } answer) launcher.Kept(answer);
            var now = launcher.Settings;
            GD.Print($"ARC-UI-6743 launcher choice rules={Session.RuleModeNames.Name(now.Rules)} monitor={now.Display.Monitor.Number} showAtStart={now.ShowAtStart} skipStartupMovies={now.SkipStartupMovies} "
                     + $"renderThread={now.SeparateRenderThread} holdToQuit={now.HoldToQuit} debugMode={now.DebugMode} save={saved?.ToString() ?? "skipped (automated run)"}");
        });
}
