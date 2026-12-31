using System.Runtime.InteropServices;
using Arcanum.Session.Launcher;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-UI-5789: the attached monitors for <see cref="LauncherMonitors"/> and the move of the window onto one. The engine gives a monitor's
/// number, place and scale but no name; on macOS the name comes from AppKit's <c>NSScreen</c>, whose list the engine numbers its screens by, on
/// Windows from <see cref="LauncherWindowsCalls"/>. Elsewhere, and where the system does not answer, the name stays empty and the list says "Monitor N".</summary>
public static class ViewerScreens
{
    public static IReadOnlyList<LauncherScreenInfo> Attached()
    {
        var count = Math.Clamp(DisplayServer.GetScreenCount(), 0, LauncherMonitor.MaxNumber + 1);
        var scale = DisplayServer.ScreenGetMaxScale();
        var primary = DisplayServer.ScreenGetPosition(DisplayServer.GetPrimaryScreen());
        var names = DisplayServer.GetName() == "headless" ? [] : OperatingSystem.IsMacOS() ? MacNames() : OperatingSystem.IsWindows() ? WindowsNames(count, primary) : [];
        var screens = new LauncherScreenInfo[count];
        for (var i = 0; i < count; i++)
        {
            var place = DisplayServer.ScreenGetPosition(i) - primary;
            var usable = DisplayServer.ScreenGetUsableRect(i);
            screens[i] = LauncherScreenInfo.Create(i, names.Length == DisplayServer.GetScreenCount() ? names[i] : null, place.X, place.Y, scale,
                new(usable.Position.X, usable.Position.Y, usable.Size.X, usable.Size.Y));
        }
        return screens;
    }

    private static string?[] WindowsNames(int count, Vector2I primary) => LauncherWindowsCalls.Of([.. Enumerable.Range(0, count).Select(i =>
    {
        var (place, size) = (DisplayServer.ScreenGetPosition(i) - primary, DisplayServer.ScreenGetSize(i));
        return new ScreenArea(place.X, place.Y, size.X, size.Y);
    })]);

    /// <summary>A window goes to the middle of the monitor's usable area, made smaller where it does not fit. A fullscreen window
    /// must have left the mode first: macOS drops a move until its exit transition has ended.</summary>
    public static void MoveTo(Window window, LauncherScreenInfo screen)
    {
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

    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private delegate void Notified(IntPtr center, IntPtr observer, IntPtr name, IntPtr subject, IntPtr info);
    private static readonly Notified OnExit = (_, _, _, _, _) => _exited?.TrySetResult();
    private static TaskCompletionSource? _exited;

    /// <summary>Takes a fullscreen window out of the mode; the task ends when it is out. On macOS that is AppKit's
    /// <c>NSWindowDidExitFullScreenNotification</c>: the engine's own window mode says "windowed" as soon as it is asked, while the transition still
    /// runs. Elsewhere the mode changes at once. Main thread only, one window at a time.</summary>
    public static Task LeaveFullscreen(Window window)
    {
        if (!OperatingSystem.IsMacOS()) { ViewerWindowMode.Set(window, null); return Task.CompletedTask; }
        var exited = _exited = new TaskCompletionSource();
        // The local centre is the one NSNotificationCenter's default centre posts to.
        var center = CFNotificationCenterGetLocalCenter();
        var name = CFStringCreateWithCString(IntPtr.Zero, "NSWindowDidExitFullScreenNotification", Utf8);
        var native = (IntPtr)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle, window.GetWindowId());
        CFNotificationCenterAddObserver(center, ObserverId, Marshal.GetFunctionPointerForDelegate(OnExit), name, native, DeliverImmediately);
        CFRelease(name);
        ViewerWindowMode.Set(window, null);
        return exited.Task;
    }

    /// <summary>Ends the watch of <see cref="LeaveFullscreen"/>.</summary>
    public static void EndLeaveFullscreen()
    {
        if (_exited is null) return;
        CFNotificationCenterRemoveEveryObserver(CFNotificationCenterGetLocalCenter(), ObserverId);
        _exited = null;
    }

    private const uint Utf8 = 0x08000100;
    private const nint DeliverImmediately = 4;
    private const nint ObserverId = 5789; // any value that is ours: the centre only compares it

    [DllImport(CoreFoundation)] private static extern IntPtr CFNotificationCenterGetLocalCenter();
    [DllImport(CoreFoundation)] private static extern IntPtr CFStringCreateWithCString(IntPtr allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string text, uint encoding);
    [DllImport(CoreFoundation)] private static extern void CFNotificationCenterAddObserver(IntPtr center, IntPtr observer, IntPtr callback, IntPtr name, IntPtr subject, nint behavior);
    [DllImport(CoreFoundation)] private static extern void CFNotificationCenterRemoveEveryObserver(IntPtr center, IntPtr observer);
    [DllImport(CoreFoundation)] private static extern void CFRelease(IntPtr value);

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
