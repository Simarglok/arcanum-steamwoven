using Arcanum.Presentation;
using Arcanum.Session.Launcher;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-2771: which fullscreen kind each platform gets.</summary>
[TestClass]
public sealed class ViewerFullscreenTests
{
    [TestMethod]
    public void MacOsGetsTheExclusiveModeSoTheDockAndMenuBarStayHidden()
    {
        Assert.IsTrue(ViewerFullscreen.UsesExclusiveMode("macOS"));
        foreach (var other in new[] { "Windows", "Linux", "iOS", "Android", "macos", "", null }) Assert.IsFalse(ViewerFullscreen.UsesExclusiveMode(other), other ?? "null");
    }

    /// <summary>A run with the queue's mark stays in a window whatever is wanted; the player's own start, without it, is unchanged. (ARC-DEV-7082)</summary>
    [TestMethod]
    public void OnlyARunWithTheQueuesMarkNeverOpensInFullscreen()
    {
        Assert.AreEqual("ARCANUM_WINDOWED_RUN", ViewerFullscreen.WindowedRunVariable); // the name run_queue.py sets
        foreach (LauncherFullscreenKind? wanted in new LauncherFullscreenKind?[] { LauncherFullscreenKind.Exclusive, LauncherFullscreenKind.Borderless, null })
        {
            Assert.IsNull(ViewerFullscreen.Allowed(wanted, "1"));
            foreach (var none in new[] { null, "", "0" }) Assert.AreEqual(wanted, ViewerFullscreen.Allowed(wanted, none));
        }
    }

    /// <summary>Without a choice each system keeps its own kind; a chosen one is taken everywhere. (ARC-UI-6650)</summary>
    [TestMethod]
    public void TheChosenKindGoesBeforeTheSystemsOwn()
    {
        var plain = LauncherDisplay.Default;
        Assert.AreEqual(0, ViewerFullscreen.Line(plain, "macOS"));
        Assert.AreEqual(1, ViewerFullscreen.Line(plain, "Windows"));
        foreach (var os in new[] { "macOS", "Windows" })
        {
            Assert.AreEqual(0, ViewerFullscreen.Line(plain with { Kind = LauncherFullscreenKind.Exclusive }, os), os);
            Assert.AreEqual(1, ViewerFullscreen.Line(plain with { Kind = LauncherFullscreenKind.Borderless }, os), os);
            Assert.AreEqual(2, ViewerFullscreen.Line(plain with { WindowMode = LauncherWindowMode.Windowed, Kind = LauncherFullscreenKind.Exclusive }, os), os);
        }
    }
}
