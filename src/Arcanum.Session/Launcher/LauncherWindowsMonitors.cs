using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Arcanum.Session.Launcher;

/// <summary>A monitor of the Windows desktop: its device (<c>\\.\DISPLAY1</c>) and its rectangle as this process sees it.</summary>
public readonly record struct WindowsDesktopMonitor(string Device, ScreenArea Area);

/// <summary>The name of a screen that shows a desktop device; empty when Windows gives none.</summary>
public readonly record struct WindowsDisplayName(string Device, string Name);

/// <summary>One end of a Windows display path: the adapter's id and the source's or target's number on it.</summary>
public readonly record struct WindowsDisplayEnd(ulong Adapter, uint Id);

/// <summary>An active Windows display path: the desktop source and the screen it goes to.</summary>
public readonly record struct WindowsDisplayPath(WindowsDisplayEnd Source, WindowsDisplayEnd Target);

/// <summary>The monitors' names on Windows out of what the system calls give, without a system call, so that it is tested on made-up
/// data. The records are read by their offsets in <c>wingdi.h</c> and <c>winuser.h</c>, which are the same on every Windows; a record that is too short gives nothing.</summary>
public static class LauncherWindowsMonitors
{
    /// <summary>The name of a built-in panel, which often has none of its own.</summary>
    public const string BuiltInText = "Built-in display";

    /// <summary>Sizes in bytes of DISPLAYCONFIG_PATH_INFO, DISPLAYCONFIG_MODE_INFO, DISPLAYCONFIG_SOURCE_DEVICE_NAME, DISPLAYCONFIG_TARGET_DEVICE_NAME
    /// and MONITORINFOEXW.</summary>
    public const int PathSize = 72, ModeSize = 64, SourceNameSize = 84, TargetNameSize = 420, MonitorInfoSize = 104;

    /// <summary>The names of the engine's screens in its order, or none at all when Windows and the engine do not see the same number of monitors.
    /// <para>The engine's screen and the monitor are matched by the rectangle, counted from the primary monitor's corner, which is 0, 0 on Windows. The
    /// engine takes its rectangles from the same call (EnumDisplayMonitors) in the same process, so both are scaled alike when the monitors' scale factors differ; the display
    /// paths give true pixels instead, so they are tied to a monitor by its device. A screen without exactly one monitor has no name.</para></summary>
    public static string?[] Names(IReadOnlyList<ScreenArea> screens, IReadOnlyList<WindowsDesktopMonitor> monitors, IReadOnlyList<WindowsDisplayName> displays)
    {
        ArgumentNullException.ThrowIfNull(screens);
        ArgumentNullException.ThrowIfNull(monitors);
        ArgumentNullException.ThrowIfNull(displays);
        if (screens.Count != monitors.Count) return [];
        return [.. screens.Select(screen =>
        {
            var here = monitors.Where(monitor => monitor.Area == screen).Take(2).ToArray();
            if (here.Length != 1) return null;
            // Two screens that show the same picture are one monitor of the desktop: always the same one of their names, whatever order Windows lists them in.
            return displays.Where(display => display.Name.Length > 0 && string.Equals(display.Device, here[0].Device, StringComparison.OrdinalIgnoreCase))
                .Select(display => display.Name).Min(StringComparer.Ordinal);
        })];
    }

    /// <summary>The first <paramref name="count"/> paths of an array of DISPLAYCONFIG_PATH_INFO.</summary>
    public static IReadOnlyList<WindowsDisplayPath> Paths(ReadOnlySpan<byte> records, int count)
    {
        var paths = new List<WindowsDisplayPath>();
        for (var i = 0; i < count && records.Length >= PathSize; i++, records = records[PathSize..])
            paths.Add(new(End(records), End(records[20..])));
        return paths;
    }

    private static WindowsDisplayEnd End(ReadOnlySpan<byte> info)
        => new(BinaryPrimitives.ReadUInt64LittleEndian(info), BinaryPrimitives.ReadUInt32LittleEndian(info[8..]));

    /// <summary>The request for the name of a path's source or target: the header that DisplayConfigGetDeviceInfo reads, with room for its answer.</summary>
    public static byte[] NameRequest(WindowsDisplayEnd end, bool target)
    {
        var request = new byte[target ? TargetNameSize : SourceNameSize];
        BinaryPrimitives.WriteUInt32LittleEndian(request, target ? 2u : 1u); // DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME, _GET_SOURCE_NAME
        BinaryPrimitives.WriteInt32LittleEndian(request.AsSpan(4), request.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(request.AsSpan(8), end.Adapter);
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(16), end.Id);
        return request;
    }

    /// <summary>The device of an answered source request.</summary>
    public static string SourceDevice(ReadOnlySpan<byte> answer) => answer.Length < SourceNameSize ? "" : Text(answer[20..SourceNameSize]);

    /// <summary>The name of an answered target request: the monitor's own, else <see cref="BuiltInText"/> for a built-in panel, else empty.</summary>
    public static string TargetName(ReadOnlySpan<byte> answer)
    {
        if (answer.Length < TargetNameSize) return "";
        var name = Text(answer[36..164]).Trim();
        if (name.Length > 0) return name;
        // DISPLAYCONFIG_OUTPUT_TECHNOLOGY_: LVDS, DISPLAYPORT_EMBEDDED, UDI_EMBEDDED, INTERNAL.
        return BinaryPrimitives.ReadUInt32LittleEndian(answer[24..]) is 6 or 11 or 13 or 0x80000000 ? BuiltInText : "";
    }

    /// <summary>The empty MONITORINFOEXW that GetMonitorInfoW fills.</summary>
    public static byte[] MonitorRequest()
    {
        var request = new byte[MonitorInfoSize];
        BinaryPrimitives.WriteInt32LittleEndian(request, MonitorInfoSize);
        return request;
    }

    /// <summary>The device of an answered <see cref="MonitorRequest"/>.</summary>
    public static string MonitorDevice(ReadOnlySpan<byte> answer) => answer.Length < MonitorInfoSize ? "" : Text(answer[40..MonitorInfoSize]);

    /// <summary>The rectangle of a RECT: left, top, right, bottom.</summary>
    public static ScreenArea Area(ReadOnlySpan<int> sides) => sides.Length < 4 ? default : new(sides[0], sides[1], sides[2] - sides[0], sides[3] - sides[1]);

    /// <summary>UTF-16 up to the first zero, or the whole field.</summary>
    private static string Text(ReadOnlySpan<byte> field)
    {
        var text = MemoryMarshal.Cast<byte, char>(field);
        var end = text.IndexOf('\0');
        return new(end < 0 ? text : text[..end]);
    }
}
