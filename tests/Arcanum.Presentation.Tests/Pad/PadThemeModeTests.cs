using Arcanum.Input;
using Arcanum.Presentation.Pad;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>When Auto asks the device for its dark mode, with a stand-in for the system.</summary>
[TestClass]
public sealed class PadThemeModeTests
{
    private sealed class Device : IDeviceTheme
    {
        public bool IsDark, CanTell = true;
        public int Asked, Watched, Left;
        public Action? Changed;
        /// <summary>Runs while the device is asked.</summary>
        public Action? Meanwhile;
        public bool Tells => CanTell;
        public bool Dark { get { Asked++; var dark = IsDark; Meanwhile?.Invoke(); return dark; } }
        public bool Focused { get; set; } = true;
        public void Watch(Action changed) => (Changed, Watched) = (changed, Watched + 1);
        public void StopWatching() => (Changed, Left) = (null, Left + 1);
    }

    [TestMethod]
    public void A_chosen_theme_counts_at_once_and_asks_the_device_nothing()
    {
        var device = new Device { IsDark = true };
        var mode = new PadThemeMode(device);
        Assert.AreEqual(PadThemes.Wood, mode.Theme);
        Assert.IsFalse(mode.Follow(PadTheme.Wood));
        Assert.IsTrue(mode.Follow(PadTheme.Glass));
        Assert.AreEqual(PadThemes.Glass, mode.Theme);
        Assert.IsFalse(mode.Follow(PadTheme.Glass));
        Assert.IsTrue(mode.Follow(PadTheme.Wood));
        Assert.AreEqual((0, 0), (device.Asked, device.Watched));
    }

    [TestMethod]
    public void The_call_only_notes_a_change_and_the_next_frame_asks()
    {
        var device = new Device();
        var mode = new PadThemeMode(device);
        Assert.IsFalse(mode.Follow(PadTheme.Auto));
        Assert.AreEqual((1, 1, PadThemes.Wood), (device.Asked, device.Watched, mode.Theme));
        for (var frame = 0; frame < 5; frame++) Assert.IsFalse(mode.Follow(PadTheme.Auto));
        Assert.AreEqual(1, device.Asked, "a frame without a call asks nothing");
        device.IsDark = true;
        device.Changed!();
        Assert.AreEqual((1, PadThemes.Wood), (device.Asked, mode.Theme), "the call itself asks nothing and changes nothing");
        Assert.IsTrue(mode.Follow(PadTheme.Auto));
        Assert.AreEqual((2, PadThemes.Glass), (device.Asked, mode.Theme));
        // A change of something else in the system.
        device.Changed!();
        Assert.IsFalse(mode.Follow(PadTheme.Auto));
        Assert.AreEqual((3, PadThemes.Glass, 1), (device.Asked, mode.Theme, device.Watched));
    }

    [TestMethod]
    public void A_call_that_comes_while_the_device_is_asked_counts_for_the_next_frame()
    {
        var device = new Device();
        var mode = new PadThemeMode(device);
        device.Meanwhile = () => { device.Meanwhile = null; device.IsDark = true; device.Changed!(); };
        Assert.IsFalse(mode.Follow(PadTheme.Auto));
        Assert.IsTrue(mode.Follow(PadTheme.Auto));
        Assert.AreEqual(PadThemes.Glass, mode.Theme);
    }

    [TestMethod]
    public void The_device_is_asked_again_when_the_window_gets_the_focus_and_when_auto_is_chosen_again()
    {
        var device = new Device();
        var mode = new PadThemeMode(device);
        mode.Follow(PadTheme.Auto);
        device.IsDark = true;
        device.Focused = false;
        Assert.IsFalse(mode.Follow(PadTheme.Auto));
        device.Focused = true;
        Assert.IsTrue(mode.Follow(PadTheme.Auto), "a missed call heals itself");
        Assert.IsTrue(mode.Follow(PadTheme.Wood));
        Assert.IsTrue(mode.Follow(PadTheme.Auto));
        device.IsDark = false;
        mode.Follow(PadTheme.Wood);
        Assert.IsFalse(mode.Follow(PadTheme.Auto), "it is asked anew, not remembered");
        Assert.AreEqual(1, device.Watched);
    }

    [TestMethod]
    public void A_device_that_does_not_tell_has_the_usual_theme()
    {
        var device = new Device { CanTell = false, IsDark = true };
        var mode = new PadThemeMode(device);
        mode.Follow(PadTheme.Auto);
        Assert.AreEqual((PadThemes.Wood, false, 0), (mode.Theme, mode.Tells, device.Asked));
    }

    [TestMethod]
    public void The_callback_is_taken_back_once_and_never_set_again()
    {
        var device = new Device();
        var mode = new PadThemeMode(device);
        mode.Stop();
        Assert.AreEqual(0, device.Left, "there is none to take back");
        mode = new PadThemeMode(device);
        mode.Follow(PadTheme.Auto);
        mode.Stop(); mode.Stop();
        mode.Follow(PadTheme.Auto);
        Assert.AreEqual((1, 1), (device.Watched, device.Left));
        Assert.IsNull(device.Changed);
    }

    // The engine crashes on quit with the callback still set, so the last step before it goes takes it back with an empty Callable.
    [TestMethod]
    public void The_client_takes_the_callback_back_before_it_quits()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Arcanum.Steamwoven.sln"))) folder = folder.Parent;
        void Has(string file, string line) => CollectionAssert.Contains(File.ReadAllLines(Path.Combine(folder!.FullName, "src", "Arcanum.Godot", file)).Select(text => text.Trim()).ToArray(), line, file);
        Has("TerrainViewerApp.cs", "if (_mainScene) ViewerEngineTeardown.Run();");
        Has("Launcher/ViewerEngineTeardown.cs", "PadKitFiles.Mode.Stop();");
        Has("Pad/SystemTheme.cs", "public void StopWatching() => DisplayServer.SetSystemThemeChangeCallback(new Callable());");
    }
}
