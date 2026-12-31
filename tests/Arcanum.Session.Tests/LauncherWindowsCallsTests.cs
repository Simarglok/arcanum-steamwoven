using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Session.Tests;

/// <summary>The real system calls: on Windows they answer, elsewhere their library is missing and nothing is thrown.</summary>
[TestClass]
public sealed class LauncherWindowsCallsTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void The_system_calls_answer_on_Windows_and_give_nothing_elsewhere()
    {
        var monitors = LauncherWindowsCalls.Monitors();
        var displays = LauncherWindowsCalls.Displays();
        TestContext.WriteLine($"monitors: {string.Join("; ", monitors)}\ndisplays: {string.Join("; ", displays)}");
        if (!OperatingSystem.IsWindows())
        {
            Assert.IsEmpty(monitors);
            Assert.IsEmpty(displays);
            Assert.IsEmpty(LauncherWindowsCalls.Of([new ScreenArea(0, 0, 1920, 1080)]));
            return;
        }
        Assert.IsNotEmpty(monitors);
        Assert.IsTrue(monitors.Any(monitor => monitor.Area is { X: 0, Y: 0, Width: > 0, Height: > 0 }), "the primary monitor's corner is 0, 0");
        Assert.IsTrue(monitors.All(monitor => monitor.Device.StartsWith(@"\\.\", StringComparison.Ordinal)), "a device");
        Assert.IsNotEmpty(displays);
        Assert.IsTrue(displays.All(display => monitors.Any(monitor => string.Equals(monitor.Device, display.Device, StringComparison.OrdinalIgnoreCase))), "a screen in use shows a monitor of the desktop");
        Assert.HasCount(monitors.Count, LauncherWindowsCalls.Of([.. monitors.Select(monitor => monitor.Area)]));
    }
}
