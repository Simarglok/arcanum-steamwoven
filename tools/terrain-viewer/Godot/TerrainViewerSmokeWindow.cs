using System.Threading.Tasks;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-3485, ARC-DEV-3726: a smoke's size is the viewport's, read and set on its own node. DisplayServer's window is the OS
// window's: on macOS Godot drops WindowSetSize without a word while that window fills its screen's visible frame (a screen
// smaller than the smoke's size), and WindowGetSize then answers that OS window's size, not the viewport that Window.Size set.
public partial class TerrainViewerApp
{
    private Vector2I SmokeViewportSize() => GetViewport() is SubViewport sub ? sub.Size : GetWindow().Size;

    private void SetSmokeViewportSize(Vector2I size)
    {
        if (GetViewport() is SubViewport sub) sub.Size = size; else GetWindow().Size = size;
    }

    // Sets the size and waits for it; a size the viewport does not show is printed with the reason's facts. The caller's own
    // checks decide whether the stage can go on at another size.
    private async Task SetSmokeWindowSizeAsync(Vector2I expected)
    {
        SetSmokeViewportSize(expected);
        await NextFrameAsync();
        var shown = GetViewport().GetVisibleRect().Size;
        if (shown != new Vector2(expected.X, expected.Y))
            GD.Print($"ARC-DEV-3726 smoke size not applied asked={expected} viewport={shown} {WindowState()}");
    }

    // Why a size may not have been applied: the window node, its scale and mode, and what the OS window and screen are.
    private string WindowState()
    {
        var window = GetWindow();
        return $"window={window.Size} mode={window.Mode} scale-mode={window.ContentScaleMode} os-window={DisplayServer.WindowGetSize()} screen-usable={DisplayServer.ScreenGetUsableRect().Size}";
    }
}
