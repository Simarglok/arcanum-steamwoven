using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// Where the original's 800 × 600 screen lies for what stands over the world without hanging on a strip: the dialog's replies, and with the bars hidden the message popup, the hotkeys, the compact gauges, the floating
/// lines and the portraits. With HD On it is the strips' screen, at their place and scale whether they show or not; with HD Off the largest whole factor that fits, centred on the window's bottom. (ARC-UI-6535, ARC-UI-6558)
/// </summary>
internal static class AreaOverWorldScreen
{
    private static (Vector2 Size, SteamwovenLayoutOptions Options, SteamwovenHudPlan? Plan)? _strips;

    /// <summary>The screen's top left and its scale in a window of <paramref name="size"/>.</summary>
    internal static (Vector2 Origin, float Scale) Frame(Vector2 size)
    {
        if (AreaGameBarPanel.SteamwovenOn && Strips(size) is { } plan)
            return (new(plan.StripLeft, plan.BottomStripY - AreaGameBarLayout.BottomTop * (float)plan.StripScale), (float)plan.StripScale);
        var factor = AreaGameBarPanel.ScreenFactor(size);
        return (new(AreaGameBarPanel.ScreenLeft(size, factor), size.Y - AreaGameBarLayout.ScreenHeight * factor), factor);
    }

    /// <summary>The top and the bottom edge of the part of the window the game stands in: the whole height, or with HD On in a window narrower than 4:3 the composition's between the black.</summary>
    internal static (float Top, float Bottom) Edges(Vector2 size) =>
        AreaGameBarPanel.SteamwovenOn && Strips(size) is { } plan ? (plan.Layout.Frame.Y, plan.Layout.Frame.Bottom) : (0, size.Y);

    // Asked several times a frame while a dialog or a line shows: worked out once per size and options.
    private static SteamwovenHudPlan? Strips(Vector2 size)
    {
        var options = SteamwovenHud.Options;
        if (_strips is { } last && last.Size == size && Equals(last.Options, options)) return last.Plan;
        var plan = SteamwovenHud.Plan((int)size.X, (int)size.Y, options);
        _strips = (size, options, plan);
        return plan;
    }

    internal static float Scale(Vector2 size) => Frame(size).Scale;

    /// <summary>Window pixels as whole original pixels: cut off at a whole scale, the nearest one at a fractional scale, where the composition's rounded edges may lack a part of a pixel.</summary>
    internal static int Units(float pixels, float scale) => (int)(scale == MathF.Floor(scale) ? pixels / scale : MathF.Round(pixels / scale));

    /// <summary>The sampling of the original's art at the scale: whole pixels at a whole one.</summary>
    internal static CanvasItem.TextureFilterEnum Filter(float scale) => scale == MathF.Floor(scale) ? CanvasItem.TextureFilterEnum.Nearest : CanvasItem.TextureFilterEnum.Linear;
}
