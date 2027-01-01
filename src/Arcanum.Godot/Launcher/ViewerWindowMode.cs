using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-UI-2771: the viewer's fullscreen switch for its window. Fullscreen is of the chosen kind, else of the
/// platform's own (<see cref="Arcanum.Presentation.ViewerFullscreen"/>); either kind counts as fullscreen when asked.</summary>
public static class ViewerWindowMode
{
    public static bool IsFullscreen(Window window) => window.Mode is Window.ModeEnum.Fullscreen or Window.ModeEnum.ExclusiveFullscreen;

    /// <summary>Fullscreen of a kind, or a window (null); a window already in the wanted state is left alone. A run of
    /// an agent through the launch queue stays in its window, whoever asks. (ARC-DEV-7082)</summary>
    public static void Set(Window window, LauncherFullscreenKind? fullscreen)
    {
        if (Allowed(fullscreen) is not { } kind) { if (IsFullscreen(window)) window.Mode = Window.ModeEnum.Windowed; return; }
        var mode = kind == LauncherFullscreenKind.Exclusive ? Window.ModeEnum.ExclusiveFullscreen : Window.ModeEnum.Fullscreen;
        if (window.Mode != mode) window.Mode = mode;
    }

    /// <summary>What <see cref="Set"/> makes of a wanted kind in this process. (ARC-DEV-7082)</summary>
    public static LauncherFullscreenKind? Allowed(LauncherFullscreenKind? wanted)
        => ViewerFullscreen.Allowed(wanted, System.Environment.GetEnvironmentVariable(ViewerFullscreen.WindowedRunVariable));

    /// <summary>The window as the system has it, for the log: what a player's log must say about a title bar or a taskbar in sight. (ARC-UI-6650)</summary>
    public static string Describe(Window window)
    {
        var id = window.GetWindowId();
        var screen = DisplayServer.WindowGetCurrentScreen(id);
        var usable = DisplayServer.ScreenGetUsableRect(screen);
        return $"os={OS.GetName()} mode={DisplayServer.WindowGetMode(id)} position={DisplayServer.WindowGetPosition(id)} size={DisplayServer.WindowGetSize(id)} "
               + $"frame={DisplayServer.WindowGetPositionWithDecorations(id)}+{DisplayServer.WindowGetSizeWithDecorations(id)} focused={DisplayServer.WindowIsFocused(id)} "
               + $"screen={screen + 1}/{DisplayServer.GetScreenCount()} at={DisplayServer.ScreenGetPosition(screen)}+{DisplayServer.ScreenGetSize(screen)} "
               + $"usable={usable.Position}+{usable.Size} scale={DisplayServer.ScreenGetScale(screen).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} dpi={DisplayServer.ScreenGetDpi(screen)}";
    }
}
