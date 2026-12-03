using Arcanum.Data.Hd;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-2293: the HD readbacks of the menu smoke's windows (the premade browser, the save and load windows, the new-character window). The HD interface is
// switched on only around the HD part and the previous state restored, because the rest of the menu smoke compares Legacy pixels. The HD part starts only when the
// window's pixels differ from its Legacy readback, so a switch that did not reach the screen fails instead of saving a Legacy picture under an HD name. That gate
// does not say what the pack draws (the switch also moves the window to the Steamwoven layout): each window's own part requires its art frames to resolve HD.
public partial class TerrainViewerApp
{
    /// <summary>The least share of a window's pixels that the HD interface must change against the Legacy readback of the same window.</summary>
    private const double HdCaptureLeastChanged = 0.01;

    /// <summary>True inside <see cref="HdInterfaceForSmoke"/>: every readback saved then must be drawn with the HD interface on.</summary>
    private bool _hdCaptureRequired;

    private static bool HdVerifyOn(string variable) => System.Environment.GetEnvironmentVariable(variable) == "1";

    private async Task HdSmokeFrames(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
    }

    /// <summary>Saves the window's readback as drawn now; inside the HD part it also requires the HD interface to be still on, so that a step that switched it back
    /// cannot leave a Legacy picture among the HD ones.</summary>
    private void SaveSmokeReadback(string path, Action<bool, string> require)
    {
        if (_hdCaptureRequired) require(InterfaceHd.Enabled, "ARC-DEV-2293: the HD interface is still on for " + System.IO.Path.GetFileName(path));
        using var image = GetViewport().GetTexture().GetImage();
        require(image.SavePng(path) == Error.Ok, "the capture saved to " + path);
    }

    /// <summary>Runs <paramref name="body"/> with the HD interface switched on through the game setting (as the player's switch, so a nested pass that restores the
    /// setting keeps it on). First the window <paramref name="screen"/> (its two corners in canvas coordinates) is read back in Legacy and in HD, and the two must
    /// differ. The earlier setting and interface state come back, also after a failed requirement.</summary>
    private async Task HdInterfaceForSmoke(string what, Func<(Vector2 From, Vector2 To)> screen, Func<HdPack, Task> body, Action<bool, string> require)
    {
        var pack = _canvas?.HdSource?.Pack;
        require(pack is not null, what + ": HD verification needs ARC_HD_PACK");
        var savedSetting = _gameSettings.HdInterface;
        var (savedPack, savedEnabled) = (InterfaceHd.Pack, InterfaceHd.Enabled);
        async Task Switch(bool on)
        {
            _gameSettings = _gameSettings with { HdInterface = on };
            SyncInterfaceHd();
            InterfaceHd.Configure(pack, on);
            InterfaceHd.RedrawAll(GetTree().Root);
            await HdSmokeFrames(3);
        }
        try
        {
            await Switch(false);
            using var legacy = GetViewport().GetTexture().GetImage();
            await Switch(true);
            require(InterfaceHd.Enabled, what + ": HD interface switch enabled");
            using (var hd = GetViewport().GetTexture().GetImage())
            {
                var changed = ChangedShare(legacy, hd, screen());
                require(changed >= HdCaptureLeastChanged, $"{what}: the HD interface repaints the window: {changed:P2} of its pixels differ from Legacy");
                GD.Print($"ARC-DEV-2293 native-smoke HD readback PASS window={what} changed={changed.ToString("P1", System.Globalization.CultureInfo.InvariantCulture)} pack={pack!.Id}");
            }
            _hdCaptureRequired = true;
            await body(pack!);
            require(InterfaceHd.Enabled, what + ": the HD interface stayed on to the end of the HD part");
        }
        finally
        {
            _hdCaptureRequired = false;
            _gameSettings = _gameSettings with { HdInterface = savedSetting };
            SyncInterfaceHd();
            InterfaceHd.Configure(savedPack, savedEnabled);
            InterfaceHd.RedrawAll(GetTree().Root);
            await HdSmokeFrames(3);
        }
    }

    /// <summary>The share of the pixels inside the window's rectangle that differ between two readbacks of one size.</summary>
    private double ChangedShare(Image before, Image after, (Vector2 From, Vector2 To) screen)
    {
        if (before.GetSize() != after.GetSize()) return 0;
        var transform = GetViewport().GetFinalTransform();
        var (from, to) = (transform * screen.From, transform * screen.To);
        var (width, height) = (before.GetWidth(), before.GetHeight());
        int left = Math.Clamp((int)from.X, 0, width), right = Math.Clamp((int)to.X, 0, width);
        int top = Math.Clamp((int)from.Y, 0, height), bottom = Math.Clamp((int)to.Y, 0, height);
        if (right <= left || bottom <= top) return 0;
        before.Convert(Image.Format.Rgba8);
        after.Convert(Image.Format.Rgba8);
        var (a, b) = (before.GetData(), after.GetData());
        var changed = 0;
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right; x++)
            {
                var at = (y * width + x) * 4;
                if (a[at] != b[at] || a[at + 1] != b[at + 1] || a[at + 2] != b[at + 2]) changed++;
            }
        return (double)changed / ((right - left) * (bottom - top));
    }
}
