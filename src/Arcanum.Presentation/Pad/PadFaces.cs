using System.Globalization;

namespace Arcanum.Presentation.Pad;

/// <summary>How the picture of one is made who has no portrait: a light, his pale shape and his own picture on it. The ground is that of every picture.</summary>
/// <param name="Brighter">How much of his own colours is added once more, so that he can be told at the size of a letter.</param>
public sealed record PadFaceLook(string Ground, string GroundGlass, string Light, double LightOpacity, string Back, double BackOpacity, double Sprite, double Brighter, string Frame, double FrameWidth)
{
    public static PadFaceLook Standard { get; } = PadFightTable.Standard.Part<PadFaceLook>("faces");
}

/// <summary>The names of the pictures of the fighters, and the picture of one without a portrait from his own sprite.</summary>
public static class PadFaces
{
    private const string Mark = "face:";
    // A standing one is this much higher than wide; then only his head and shoulders are shown, this part of his height.
    private const double Upright = 1.2, Head = .42, Low = .85;

    /// <summary>The name of the picture of somebody in the round.</summary>
    public static string Of(string who) => Mark + who;

    /// <summary>The same at a size in units: the picture is made for the pixels it is drawn at.</summary>
    public static string Sized(string name, int units) => string.Create(CultureInfo.InvariantCulture, $"{name}/{units}");

    /// <summary>Who is in the picture and how large it is; null for the picture of something else.</summary>
    public static (string Who, int Units)? Read(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.StartsWith(Mark, StringComparison.Ordinal) && name.LastIndexOf('/') is > 0 and var at && int.TryParse(name.AsSpan(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var units) ? (name[Mark.Length..at], units) : null;
    }

    /// <summary>The square of a sprite that shows who he is: of one that stands upright the head, of a low one nearly all, from the left, where the head of one that stands turned to the left is. In pixels of the sprite, and it may reach over its edge; null when nothing of it is seen.</summary>
    public static (int X, int Y, int Side)? Cut(ReadOnlySpan<byte> rgba, int width, int height)
    {
        var (left, top, right, bottom) = (width, height, -1, -1);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                if (rgba[4 * (y * width + x) + 3] > 127) (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
        if (right < 0) return null;
        var (wide, high) = (right - left + 1, bottom - top + 1);
        var upright = high > Upright * wide;
        var side = Math.Max(1, (int)Math.Round(upright ? Head * high : Low * Math.Max(wide, high)));
        // The upper part of the body is where the head is.
        var (sum, seen) = (0L, 0L);
        for (var y = top; y < top + Math.Max(1, high / 4); y++)
            for (var x = left; x <= right; x++)
                if (rgba[4 * (y * width + x) + 3] > 127) (sum, seen) = (sum + x, seen + 1);
        var at = (int)Math.Round((double)sum / seen - side / 2d);
        if (!upright) at = left - Math.Max(0, (side - wide) / 2);
        return (at, upright ? top - (int)Math.Round(side * .08) : top - Math.Max(0, (side - high) / 2), side);
    }

    /// <summary>The picture, square, as RGBA without a clear pixel.</summary>
    /// <param name="rgba">The sprite as it faces.</param>
    public static byte[]? Paint(ReadOnlySpan<byte> rgba, int width, int height, int pixels, string theme)
    {
        if (pixels <= 0 || Cut(rgba, width, height) is not { } cut) return null;
        var part = new byte[4 * cut.Side * cut.Side];
        for (var y = Math.Max(0, -cut.Y); y < cut.Side && cut.Y + y < height; y++)
            for (var x = Math.Max(0, -cut.X); x < cut.Side && cut.X + x < width; x++)
                rgba.Slice(4 * ((cut.Y + y) * width + cut.X + x), 4).CopyTo(part.AsSpan(4 * (y * cut.Side + x)));
        var (look, table, seen) = (PadFaceLook.Standard, PadFightTable.Standard, PadPartSize.Brought(part, cut.Side, cut.Side, pixels, pixels));
        var (ground, light, back) = (table.Colour(theme, theme == PadThemes.Glass ? look.GroundGlass : look.Ground), table.Colour(theme, look.Light), table.Colour(theme, look.Back));
        var made = new byte[4 * pixels * pixels];
        for (var i = 0; i < pixels * pixels; i++)
        {
            var (x, y, at) = ((i % pixels + .5) / pixels - .5, (i / pixels + .5) / pixels - .5, 4 * i);
            var (glow, shown) = (look.LightOpacity * Math.Max(0, 1 - Math.Sqrt(x * x + y * y) / .72), seen[at + 3] / 255d);
            byte Of(byte under, byte lit, byte pale, byte own)
            {
                var colour = under + (lit - under) * glow;
                colour += (pale - colour) * shown * look.BackOpacity;
                colour += (own - colour) * shown * look.Sprite;
                return (byte)Math.Round(Math.Min(255, colour + own * shown * look.Brighter));
            }
            (made[at], made[at + 1], made[at + 2], made[at + 3]) = (Of(ground.R, light.R, back.R, seen[at]), Of(ground.G, light.G, back.G, seen[at + 1]), Of(ground.B, light.B, back.B, seen[at + 2]), 255);
        }
        return made;
    }
}
