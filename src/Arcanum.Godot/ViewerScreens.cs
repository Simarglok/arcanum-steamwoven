using System.Runtime.InteropServices;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-UI-5789: the attached monitors for <see cref="LauncherMonitors"/> and the move of the window onto one. The engine gives a monitor's
/// number, place and scale but no name; on macOS the name comes from AppKit's <c>NSScreen</c>, whose list the engine numbers its screens by. Elsewhere
/// the name stays empty and the list says "Monitor N".</summary>
public static class ViewerScreens
{
    public static IReadOnlyList<LauncherScreenInfo> Attached()
    {
        var count = Math.Clamp(DisplayServer.GetScreenCount(), 0, LauncherMonitor.MaxNumber + 1);
        var names = OperatingSystem.IsMacOS() && DisplayServer.GetName() != "headless" ? MacNames() : [];
        var scale = DisplayServer.ScreenGetMaxScale();
        var screens = new LauncherScreenInfo[count];
        for (var i = 0; i < count; i++)
        {
            var place = DisplayServer.ScreenGetPosition(i);
            var usable = DisplayServer.ScreenGetUsableRect(i);
            screens[i] = LauncherScreenInfo.Create(i, names.Length == DisplayServer.GetScreenCount() ? names[i] : null, place.X, place.Y, scale,
                new(usable.Position.X, usable.Position.Y, usable.Size.X, usable.Size.Y));
        }
        return screens;
    }

    /// <summary>A window goes to the middle of the monitor's usable area, made smaller where it does not fit; a fullscreen window changes its
    /// monitor and stays fullscreen (the engine leaves and enters the mode itself).</summary>
    public static void MoveTo(Window window, LauncherScreenInfo screen)
    {
        if (ViewerWindowMode.IsFullscreen(window))
        {
            if (window.CurrentScreen != screen.Number) window.CurrentScreen = screen.Number;
            return;
        }
        // A maximised window cannot be placed.
        if (window.Mode != Window.ModeEnum.Windowed) window.Mode = Window.ModeEnum.Windowed;
        var frame = window.GetPositionWithDecorations();
        var outer = window.GetSizeWithDecorations();
        int left = Math.Max(0, window.Position.X - frame.X), top = Math.Max(0, window.Position.Y - frame.Y);
        var place = LauncherMonitors.Place(screen.Usable, window.Size.X, window.Size.Y, left, top,
            Math.Max(0, outer.X - window.Size.X - left), Math.Max(0, outer.Y - window.Size.Y - top));
        if (window.Size != new Vector2I(place.Width, place.Height)) window.Size = new(place.Width, place.Height);
        window.Position = new(place.X, place.Y);
    }

    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    [DllImport(ObjC, EntryPoint = "objc_getClass")]
    private static extern IntPtr Class([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC, EntryPoint = "sel_registerName")]
    private static extern IntPtr Selector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr Send(IntPtr target, IntPtr selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern IntPtr SendIndex(IntPtr target, IntPtr selector, nuint index);

    /// <summary>The names of <c>[NSScreen screens]</c> in its order; none when anything is missing. Main thread only, like the engine's own calls.</summary>
    private static string?[] MacNames()
    {
        try
        {
            var type = Class("NSScreen");
            if (type == IntPtr.Zero) return [];
            var list = Send(type, Selector("screens"));
            if (list == IntPtr.Zero) return [];
            var names = new string?[(int)Math.Min(Send(list, Selector("count")), LauncherMonitor.MaxNumber + 1)];
            for (var i = 0; i < names.Length; i++)
            {
                // localizedName is in every macOS the engine runs on (10.15 and later).
                var name = Send(SendIndex(list, Selector("objectAtIndex:"), (nuint)i), Selector("localizedName"));
                names[i] = name == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(Send(name, Selector("UTF8String")));
            }
            return names;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { return []; }
    }
}
