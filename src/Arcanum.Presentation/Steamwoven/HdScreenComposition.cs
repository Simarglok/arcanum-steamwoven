namespace Arcanum.Presentation.Steamwoven;

/// <summary>The part of the window the game takes with HD On.</summary>
public enum HdScreen
{
    /// <summary>The world runs to the window's edges; the interface is the centred composition.</summary>
    Full,
    /// <summary>The whole game stands in the centred 4:3 composition; the rest of the window is black.</summary>
    Original,
}

/// <summary>
/// HD with the original's 4:3 screen: the game is laid out as in a window of exactly the composition's pixels, so world, windows, bubbles and lists end at its edges and nothing is scaled afterwards.
/// The automatic world zoom shows the original's 800 × 400 play view between the strips; a step the player chose is kept. (ARC-UI-6535)
/// </summary>
/// <param name="Width">The composition's width in device pixels.</param>
/// <param name="Height">Its height in device pixels.</param>
/// <param name="Scale">Device pixels per original pixel: the window's own, as the strips take it, not that of the rounded sides.</param>
public sealed record HdScreenComposition(int Width, int Height, double Scale)
{
    /// <summary>A window with less than this left over beside the composition, both sides together, counts as 4:3 itself.</summary>
    public const int SmallestRest = 4;

    /// <summary>The composition of a window, or null when the window is 4:3 already (both choices show the same there) or has no size.</summary>
    public static HdScreenComposition? Of(int windowWidth, int windowHeight)
    {
        if (windowWidth <= 0 || windowHeight <= 0) return null;
        var scale = Math.Min(windowWidth / (double)OriginalComposition.ScreenWidth, windowHeight / (double)OriginalComposition.ScreenHeight);
        var (width, height) = (Side(windowWidth, OriginalComposition.ScreenWidth * scale), Side(windowHeight, OriginalComposition.ScreenHeight * scale));
        if (windowWidth - width < SmallestRest && windowHeight - height < SmallestRest) return null;
        if (windowWidth - width >= SmallestRest) (width, height) = (Shown(width, windowHeight, DrawnWidth), windowHeight);
        else (width, height) = (windowWidth, Shown(height, windowWidth, DrawnHeight));
        return new(width, height, scale);
    }

    /// <summary>The composition's side between its two edges, each rounded by itself, as the interface of HD at full width stands.</summary>
    private static int Side(int window, double exact) => Math.Max(1, Edge((window + exact) / 2) - Edge((window - exact) / 2));

    private static int Edge(double exact) => (int)Math.Round(exact, MidpointRounding.AwayFromZero);

    /// <summary>
    /// The engine works the drawn side out again from <paramref name="full"/> and the ratio of the two sides, in single precision, and cuts the fraction off. Where that loses a pixel the picture would be scaled by it,
    /// so the nearest side that comes out whole is taken.
    /// </summary>
    private static int Shown(int side, int full, Func<int, int, int> drawn)
    {
        for (var off = 0; off <= SmallestRest; off++)
            foreach (var candidate in new[] { side + off, side - off })
                if (drawn(candidate, full) == candidate) return candidate;
        return side;
    }

    /// <summary>The width the engine draws for a picture of <paramref name="width"/> pixels in a window as high as the picture.</summary>
    public static int DrawnWidth(int width, int height) => (int)MathF.Floor((float)height * ((float)width / (float)height));

    /// <summary>The height the engine draws for a picture of <paramref name="height"/> pixels in a window as wide as the picture.</summary>
    public static int DrawnHeight(int height, int width) => (int)MathF.Floor((float)width / ((float)width / (float)height));

    /// <summary>The camera's factor over the world zoom step in force: with the automatic setting the step grows to the composition's scale, a chosen step stays what it says.</summary>
    public double ZoomScale(int zoomSetting) => zoomSetting is >= 1 and <= SteamwovenWorldZoom.MaxStep ? 1 : Scale / SteamwovenWorldZoom.Default(Scale);

    /// <summary>How far above the composition's middle the middle of the play view stands, in device pixels.</summary>
    public double ViewShift => (OriginalComposition.ScreenHeight / 2.0 - OriginalComposition.PlayViewCentreY) * Scale;

    /// <summary>The height of the play view between the strips, in device pixels.</summary>
    public double PlayHeight => OriginalComposition.ViewHeight * Scale;

    /// <summary>The pointer as the original's mouse, which cannot leave the screen: a point on the black rests on the nearest border pixel, so the view scrolls there.</summary>
    public static (double X, double Y) Held(double x, double y, double width, double height) =>
        (Math.Clamp(x, 0, Math.Max(0, width - 1)), Math.Clamp(y, 0, Math.Max(0, height - 1)));
}
