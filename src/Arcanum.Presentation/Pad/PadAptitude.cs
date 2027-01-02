namespace Arcanum.Presentation.Pad;

/// <summary>
/// The signs at the two ends of the ruler of the aptitude: the coloured figure on the game's own buttons of the spells and of the schematics, without the round brass plate it lies in. The cut is made while the game runs, from the
/// player's own files or his HD pack.
/// </summary>
public static class PadAptitude
{
    // How much redder than green the gear is at its edge and inside, and how much bluer than red the sign of magick: the plate of olive brass is neither. The same numbers hold for the original's frames and for the redrawn ones.
    private static readonly (int Edge, int Inside) Orange = (26, 42), Blue = (8, 28);
    // The figure lies deep and dark in its button: on a page its strongest colour is this light, and never more times lighter than that.
    private const double Light = 200, MostLighter = 3;

    /// <summary>The art of the button that carries the sign; null for the name of another picture.</summary>
    public static int? ArtOf(string name) => name switch
    {
        PadInstruments.Magick => AreaCharacterSheetArtLayout.SpellsTabArt, PadInstruments.Technology => AreaCharacterSheetArtLayout.TechTabArt, _ => null,
    };

    /// <summary>The figure alone in a square of so many pixels, as RGBA; null when the button has none.</summary>
    /// <param name="name">The name of the sign.</param>
    /// <param name="rgba">The picture of the button, its transparency not taken in.</param>
    public static byte[]? Cut(string name, ReadOnlySpan<byte> rgba, int width, int height, int pixels)
    {
        if (width <= 0 || height <= 0 || pixels <= 0 || rgba.Length < 4 * width * height) return null;
        var (edge, inside) = name == PadInstruments.Magick ? Blue : Orange;
        var (shown, sum, solid) = (new byte[width * height], 0L, 0);
        var (left, top, right, bottom) = (width, height, -1, -1);
        for (var i = 0; i < shown.Length; i++)
        {
            var (red, green, blue) = (rgba[4 * i], rgba[4 * i + 1], rgba[4 * i + 2]);
            var colour = name == PadInstruments.Magick ? blue - red : red - green;
            shown[i] = (byte)(rgba[4 * i + 3] * Math.Clamp(colour - edge, 0, inside - edge) / (inside - edge));
            if (shown[i] <= 127) continue;
            (sum, solid) = (sum + Math.Max(red, blue), solid + 1);
            var (x, y) = (i % width, i / width);
            (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
        }
        if (right < 0) return null;
        var lighter = Math.Clamp(Light * solid / Math.Max(1, sum), 1, MostLighter);
        // One pixel around it for the edge that fades.
        var side = Math.Max(right - left, bottom - top) + 3;
        var (fromX, fromY) = ((left + right + 1 - side) / 2, (top + bottom + 1 - side) / 2);
        var part = new byte[4 * side * side];
        for (var y = Math.Max(0, -fromY); y < side && fromY + y < height; y++)
            for (var x = Math.Max(0, -fromX); x < side && fromX + x < width; x++)
            {
                var (from, to) = ((fromY + y) * width + fromX + x, 4 * (y * side + x));
                for (var c = 0; c < 3; c++) part[to + c] = (byte)Math.Min(255, rgba[4 * from + c] * lighter);
                part[to + 3] = shown[from];
            }
        return PadPartSize.Brought(part, side, side, pixels, pixels);
    }
}
