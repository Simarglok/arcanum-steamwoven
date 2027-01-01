using Arcanum.Session.Launcher;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-2771 (FR-UI-003): which Godot window mode "fullscreen" means on a platform. On macOS Godot's plain <c>Fullscreen</c> is the system's
/// full-screen space, where the Dock and the menu bar slide in when the pointer touches the screen edge; the exclusive mode sets the
/// application's presentation options to hide both for good. Elsewhere the plain mode is kept (exclusive fullscreen on Windows takes the
/// display over, which alt-tab and overlays do not like). The launcher's window line chooses either kind on every system (ARC-UI-6650). Godot-free, so the choice is checked as plain values.
/// </summary>
public static class ViewerFullscreen
{
    /// <summary>The name Godot's <c>OS.GetName()</c> gives macOS.</summary>
    public const string MacOsName = "macOS";

    /// <summary>True where fullscreen must be the exclusive mode so that the Dock and the menu bar stay hidden.</summary>
    public static bool UsesExclusiveMode(string? osName) => string.Equals(osName, MacOsName, StringComparison.Ordinal);

    /// <summary>The kind to open: the chosen one, else the system's own. (ARC-UI-6650)</summary>
    public static LauncherFullscreenKind Kind(LauncherFullscreenKind? chosen, string? osName)
        => chosen ?? (UsesExclusiveMode(osName) ? LauncherFullscreenKind.Exclusive : LauncherFullscreenKind.Borderless);

    /// <summary>The mark the launch queue gives the run of an agent (<c>tools/local_dev/run_queue.py</c>). (ARC-DEV-7082)</summary>
    public const string WindowedRunVariable = "ARCANUM_WINDOWED_RUN";

    /// <summary>The fullscreen kind the window may take: the wanted one, or none (a window) in a run with the queue's mark. (ARC-DEV-7082)</summary>
    public static LauncherFullscreenKind? Allowed(LauncherFullscreenKind? wanted, string? windowedRun) => windowedRun == "1" ? null : wanted;

    /// <summary>The place of a choice in the launcher's window line: Fullscreen, Fullscreen (Windowed), Windowed. (ARC-UI-6650)</summary>
    public static int Line(LauncherDisplay display, string? osName)
        => display.WindowMode == LauncherWindowMode.Windowed ? 2 : Kind(display.Kind, osName) == LauncherFullscreenKind.Exclusive ? 0 : 1;
}
