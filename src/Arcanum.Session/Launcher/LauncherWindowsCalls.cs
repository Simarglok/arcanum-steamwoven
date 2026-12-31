using System.Runtime.InteropServices;

namespace Arcanum.Session.Launcher;

/// <summary>The system calls behind <see cref="LauncherWindowsMonitors"/>. Every buffer is a byte array of ours that lives for the call only,
/// nothing is kept or has to be freed. A call that fails leaves out what it would have given, and a missing library or function (any system but Windows) gives nothing.</summary>
public static class LauncherWindowsCalls
{
    /// <summary>The names of the engine's screens, given by their rectangles from the primary monitor's corner; none when anything is missing.</summary>
    public static string?[] Of(IReadOnlyList<ScreenArea> screens) => LauncherWindowsMonitors.Names(screens, Monitors(), Displays());

    /// <summary>The desktop's monitors as this process sees them.</summary>
    public static IReadOnlyList<WindowsDesktopMonitor> Monitors()
    {
        try
        {
            var found = new List<(IntPtr Handle, int[] Sides)>();
            EachMonitor add = (monitor, _, area, _) =>
            {
                var sides = new int[4];
                Marshal.Copy(area, sides, 0, sides.Length);
                found.Add((monitor, sides));
                return 1;
            };
            var listed = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, add, IntPtr.Zero);
            GC.KeepAlive(add);
            if (listed == 0) return [];
            var monitors = new List<WindowsDesktopMonitor>();
            foreach (var (handle, sides) in found)
            {
                var info = LauncherWindowsMonitors.MonitorRequest();
                if (GetMonitorInfoW(handle, info) != 0) monitors.Add(new(LauncherWindowsMonitors.MonitorDevice(info), LauncherWindowsMonitors.Area(sides)));
            }
            return monitors;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { return []; }
    }

    /// <summary>The names of the screens in use, each with the desktop device it shows.</summary>
    public static IReadOnlyList<WindowsDisplayName> Displays()
    {
        try
        {
            var names = new List<WindowsDisplayName>();
            foreach (var path in ActivePaths())
            {
                var source = LauncherWindowsMonitors.NameRequest(path.Source, target: false);
                var target = LauncherWindowsMonitors.NameRequest(path.Target, target: true);
                if (DisplayConfigGetDeviceInfo(source) == 0 && DisplayConfigGetDeviceInfo(target) == 0)
                    names.Add(new(LauncherWindowsMonitors.SourceDevice(source), LauncherWindowsMonitors.TargetName(target)));
            }
            return names;
        }
        catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { return []; }
    }

    private const uint OnlyActivePaths = 2; // QDC_ONLY_ACTIVE_PATHS
    private const int InsufficientBuffer = 122; // ERROR_INSUFFICIENT_BUFFER
    private const uint MaxRecords = 1024; // far beyond any desktop

    private static IReadOnlyList<WindowsDisplayPath> ActivePaths()
    {
        // A monitor attached between the two calls makes the buffers too small: asked again, a few times at most.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(OnlyActivePaths, out var pathCount, out var modeCount) != 0 || pathCount > MaxRecords || modeCount > MaxRecords) return [];
            var paths = new byte[pathCount * LauncherWindowsMonitors.PathSize];
            var modes = new byte[modeCount * LauncherWindowsMonitors.ModeSize];
            var result = QueryDisplayConfig(OnlyActivePaths, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (result == 0) return LauncherWindowsMonitors.Paths(paths, (int)Math.Min(pathCount, MaxRecords));
            if (result != InsufficientBuffer) return [];
        }
        return [];
    }

    private const string User32 = "user32.dll";

    private delegate int EachMonitor(IntPtr monitor, IntPtr context, IntPtr area, IntPtr data);

    [DllImport(User32, ExactSpelling = true)] private static extern int EnumDisplayMonitors(IntPtr context, IntPtr clip, EachMonitor each, IntPtr data);
    [DllImport(User32, ExactSpelling = true)] private static extern int GetMonitorInfoW(IntPtr monitor, [In, Out] byte[] info);
    [DllImport(User32, ExactSpelling = true)] private static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport(User32, ExactSpelling = true)]
    private static extern int QueryDisplayConfig(uint flags, ref uint pathCount, [In, Out] byte[] paths, ref uint modeCount, [In, Out] byte[] modes, IntPtr topology);
    [DllImport(User32, ExactSpelling = true)] private static extern int DisplayConfigGetDeviceInfo([In, Out] byte[] request);
}
