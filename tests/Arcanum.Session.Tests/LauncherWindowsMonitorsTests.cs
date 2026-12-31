using System.Buffers.Binary;
using System.Text;
using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>The monitors' names on Windows from made-up answers of the system.</summary>
[TestClass]
public sealed class LauncherWindowsMonitorsTests
{
    private const string One = @"\\.\DISPLAY1", Two = @"\\.\DISPLAY2";
    private static readonly ScreenArea Primary = new(0, 0, 1920, 1080), Left = new(-2560, -200, 2560, 1440);

    [TestMethod]
    public void A_screen_gets_the_name_of_the_monitor_with_its_rectangle_whatever_the_order()
    {
        WindowsDesktopMonitor[] monitors = [new(One, Primary), new(Two, Left)];
        WindowsDisplayName[] displays = [new(Two.ToLowerInvariant(), "DELL U2720Q"), new(One, "Built-in display")];
        CollectionAssert.AreEqual(new[] { "Built-in display", "DELL U2720Q" }, LauncherWindowsMonitors.Names([Primary, Left], monitors, displays));
        CollectionAssert.AreEqual(new[] { "DELL U2720Q", "Built-in display" }, LauncherWindowsMonitors.Names([Left, Primary], monitors, displays));
    }

    [TestMethod]
    public void What_is_missing_or_does_not_match_leaves_the_name_empty()
    {
        WindowsDesktopMonitor[] monitors = [new(One, Primary), new(Two, Left)];
        WindowsDisplayName[] displays = [new(One, "A"), new(Two, "")];
        CollectionAssert.AreEqual(new[] { "A", null }, LauncherWindowsMonitors.Names([Primary, Left], monitors, displays), "Windows gives no name");
        CollectionAssert.AreEqual(new string?[] { "A", null }, LauncherWindowsMonitors.Names([Primary, Left with { X = -2559 }], monitors, displays), "no monitor there");
        CollectionAssert.AreEqual(new string?[] { null, null }, LauncherWindowsMonitors.Names([Primary, Left], monitors, []), "the paths failed");
        CollectionAssert.AreEqual(new string?[] { null, null }, LauncherWindowsMonitors.Names([Primary, Primary], [new(One, Primary), new(Two, Primary)], displays), "two monitors in one place");
        Assert.IsEmpty(LauncherWindowsMonitors.Names([Primary], monitors, displays), "another count");
        Assert.IsEmpty(LauncherWindowsMonitors.Names([Primary, Left], [], displays), "the monitors failed");
    }

    [TestMethod]
    public void Of_two_screens_with_the_same_picture_the_name_does_not_depend_on_the_order()
    {
        WindowsDisplayName[] displays = [new(One, "TV"), new(One, ""), new(One, "BenQ")];
        foreach (var order in new[] { displays, [.. displays.Reverse()] })
            CollectionAssert.AreEqual(new[] { "BenQ" }, LauncherWindowsMonitors.Names([Primary], [new(One, Primary)], order));
    }

    [TestMethod]
    public void Paths_are_read_from_records_of_72_bytes()
    {
        var records = new byte[2 * 72];
        Path(records, 0x1_0000_0002, 3, 0x4_0000_0005, 6);
        Path(records.AsSpan(72), 7, 8, 9, 10);
        WindowsDisplayPath[] expected = [new(new(0x1_0000_0002, 3), new(0x4_0000_0005, 6)), new(new(7, 8), new(9, 10))];
        CollectionAssert.AreEqual(expected, LauncherWindowsMonitors.Paths(records, 2).ToArray());
        CollectionAssert.AreEqual(expected[..1], LauncherWindowsMonitors.Paths(records, 1).ToArray(), "fewer than the buffer holds");
        CollectionAssert.AreEqual(expected[..1], LauncherWindowsMonitors.Paths(records.AsSpan(0, 143), 5).ToArray(), "a cut record");

        static void Path(Span<byte> record, ulong sourceAdapter, uint source, ulong targetAdapter, uint target)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(record, sourceAdapter);
            BinaryPrimitives.WriteUInt32LittleEndian(record[8..], source);
            BinaryPrimitives.WriteUInt64LittleEndian(record[20..], targetAdapter);
            BinaryPrimitives.WriteUInt32LittleEndian(record[28..], target);
        }
    }

    [TestMethod]
    public void A_request_names_its_kind_size_and_end()
    {
        foreach (var (target, kind, size) in new[] { (false, 1u, 84), (true, 2u, 420) })
        {
            var request = LauncherWindowsMonitors.NameRequest(new(0x1_0000_0002, 3), target);
            Assert.HasCount(size, request);
            Assert.AreEqual((kind, (uint)size, 0x1_0000_0002ul, 3u), (BinaryPrimitives.ReadUInt32LittleEndian(request), BinaryPrimitives.ReadUInt32LittleEndian(request.AsSpan(4)),
                BinaryPrimitives.ReadUInt64LittleEndian(request.AsSpan(8)), BinaryPrimitives.ReadUInt32LittleEndian(request.AsSpan(16))));
        }
        var monitor = LauncherWindowsMonitors.MonitorRequest();
        Assert.HasCount(104, monitor);
        Assert.AreEqual(104, BinaryPrimitives.ReadInt32LittleEndian(monitor));
    }

    [TestMethod]
    public void Answers_give_the_device_the_name_and_the_rectangle()
    {
        var source = new byte[84];
        Write(source, 20, Two);
        Assert.AreEqual(Two, LauncherWindowsMonitors.SourceDevice(source));
        Assert.AreEqual("", LauncherWindowsMonitors.SourceDevice(source.AsSpan(0, 83)));

        var target = new byte[420];
        BinaryPrimitives.WriteUInt32LittleEndian(target.AsSpan(24), 5); // HDMI
        Write(target, 164, @"\\?\DISPLAY#DEL41A8");
        Assert.AreEqual("", LauncherWindowsMonitors.TargetName(target), "the device path is no name");
        foreach (var builtIn in new[] { 6u, 11u, 13u, 0x80000000u })
        {
            BinaryPrimitives.WriteUInt32LittleEndian(target.AsSpan(24), builtIn);
            Assert.AreEqual("Built-in display", LauncherWindowsMonitors.TargetName(target));
        }
        Write(target, 36, "DELL U2720Q");
        Assert.AreEqual("DELL U2720Q", LauncherWindowsMonitors.TargetName(target));
        Write(target, 36, new string('b', 64));
        Assert.AreEqual(new string('b', 64), LauncherWindowsMonitors.TargetName(target), "a full field has no zero at its end");
        Assert.AreEqual("", LauncherWindowsMonitors.TargetName(target.AsSpan(0, 419)));

        var monitor = new byte[104];
        foreach (var (side, value) in new[] { (4, -2560), (8, -200), (12, 0), (16, 1240) }) BinaryPrimitives.WriteInt32LittleEndian(monitor.AsSpan(side), value);
        Write(monitor, 40, One);
        Assert.AreEqual(new WindowsDesktopMonitor(One, Left), LauncherWindowsMonitors.Monitor(monitor));
        Assert.IsNull(LauncherWindowsMonitors.Monitor(monitor.AsSpan(0, 103)));

        static void Write(byte[] record, int offset, string text) => Encoding.Unicode.GetBytes(text, record.AsSpan(offset));
    }
}
