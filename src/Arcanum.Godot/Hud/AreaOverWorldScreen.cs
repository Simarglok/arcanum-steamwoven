using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// Where the original's 800 × 600 screen lies for what stands over the world without hanging on a strip: the dialog's replies, and with the bars hidden the message popup, the hotkeys, the compact gauges, the floating
/// lines and the portraits. It is the largest whole factor that fits, centred on the window's bottom; in HD with the screen "Original 4:3" it is the composition itself, at the strips' scale and place. (ARC-UI-6535)
/// </summary>
internal static class AreaOverWorldScreen
{
    /// <summary>HD's 4:3 composition stands (set by <see cref="ViewerComposition"/>).</summary>
    internal static bool Composed { get; set; }

    /// <summary>The screen's top left and its scale in a window of <paramref name="size"/>.</summary>
    internal static (Vector2 Origin, float Scale) Frame(Vector2 size)
    {
        if (Composed && AreaGameBarPanel.SteamwovenOn && SteamwovenHud.Plan((int)size.X, (int)size.Y) is { } plan)
            return (new(plan.StripLeft, plan.BottomStripY - AreaGameBarLayout.BottomTop * (float)plan.StripScale), (float)plan.StripScale);
        var factor = AreaGameBarPanel.ScreenFactor(size);
        return (new(AreaGameBarPanel.ScreenLeft(size, factor), size.Y - AreaGameBarLayout.ScreenHeight * factor), factor);
    }

    internal static float Scale(Vector2 size) => Frame(size).Scale;

    /// <summary>Window pixels as whole original pixels: cut off at a whole scale, the nearest one at a fractional scale, where the composition's rounded edges may lack a part of a pixel.</summary>
    internal static int Units(float pixels, float scale) => (int)(scale == MathF.Floor(scale) ? pixels / scale : MathF.Round(pixels / scale));

    /// <summary>The sampling of the original's art at the scale: whole pixels at a whole one.</summary>
    internal static CanvasItem.TextureFilterEnum Filter(float scale) => scale == MathF.Floor(scale) ? CanvasItem.TextureFilterEnum.Nearest : CanvasItem.TextureFilterEnum.Linear;
}
