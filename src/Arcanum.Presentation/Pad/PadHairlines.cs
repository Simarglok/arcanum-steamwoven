namespace Arcanum.Presentation.Pad;

/// <summary>
/// The thin line of a part of the kit, laid by geometry and not by the part's picture: a picture brought to another size by a broken number shows its line now over two pixels and now over three. All lengths are units of 1920 × 1080.
/// </summary>
/// <param name="Line">How wide the line is. On the screen it is a whole number of pixels, at least one, and alike on all sides.</param>
/// <param name="Own">How far the picture's own line reaches in from its edge; that much of the picture is left out. 0: the picture is nothing but its line, and only this one is drawn.</param>
/// <param name="Colour">With its strength.</param>
/// <param name="Sides">The sides that have the line: <c>t</c>, <c>b</c>, <c>l</c>, <c>r</c>.</param>
public sealed record PadHair(double Line, double Own, PadColour Colour, string Sides = PadHair.All)
{
    public const string All = "tblr";
    /// <summary>What lies under the line when it lets something through, so that two that meet look like one; null: the ground of the page.</summary>
    public PadColour? Under { get; init; }
    /// <summary>The part is one upright line in the middle of its box whose ends run out over this length; 0: it is a frame.</summary>
    public double Fade { get; init; }
    /// <summary>The dark line beside an upright one, as if it was scored into the ground.</summary>
    public PadColour? Beside { get; init; }

    public bool Has(char side) => Sides.Contains(side, StringComparison.Ordinal);
    /// <summary>The pixels the line has on the screen.</summary>
    public int Pixels(double scale) => Math.Max(1, (int)Math.Round(Line * scale));
}

/// <summary>A filled box of a thin line in whole pixels of the screen, from the colour at its upper end to the one at its lower end.</summary>
public readonly record struct PadHairline(PadBox Box, PadColour Top, PadColour Bottom);

/// <summary>Where the thin lines of a part lie on the screen.</summary>
public static class PadHairlines
{
    /// <summary>The place has room for the line and something inside it.</summary>
    public static bool Fits(PadHair hair, PadBox place, double scale) { ArgumentNullException.ThrowIfNull(hair); return hair.Fade > 0 || Math.Min(place.Width, place.Height) >= 3 * hair.Pixels(scale); }

    /// <param name="place">The box of the element on the screen, on whole pixels.</param>
    /// <param name="seen">Only what lies in here shows; null: all.</param>
    public static IReadOnlyList<PadHairline> Lay(PadHair hair, PadBox place, double scale, PadBox? seen = null)
    {
        ArgumentNullException.ThrowIfNull(hair);
        var (lines, wide) = (new List<PadHairline>(), hair.Pixels(scale));
        if (hair.Fade > 0)
        {
            var x = Math.Round(place.CentreX);
            if (hair.Beside is { } dark) Upright(x - wide, dark);
            Upright(x, hair.Colour);
            return lines;
        }
        if (hair.Under is { } under) Frame(under);
        Frame(hair.Colour);
        return lines;

        void Add(PadBox box, PadColour top, PadColour bottom)
        {
            if (seen is { } only)
            {
                var (x, y) = (Math.Max(box.X, only.X), Math.Max(box.Y, only.Y));
                box = new(x, y, Math.Min(box.Right, only.Right) - x, Math.Min(box.Bottom, only.Bottom) - y);
            }
            if (box.Width > 0 && box.Height > 0) lines.Add(new(box, top, bottom));
        }
        // No two of them lie over each other, or a corner would be stronger than the sides.
        void Frame(PadColour colour)
        {
            var (top, bottom) = (hair.Has('t') ? wide : 0, hair.Has('b') ? wide : 0);
            if (top > 0) Add(place with { Height = wide }, colour, colour);
            if (bottom > 0) Add(place with { Y = place.Bottom - wide, Height = wide }, colour, colour);
            if (hair.Has('l')) Add(new(place.X, place.Y + top, wide, place.Height - top - bottom), colour, colour);
            if (hair.Has('r')) Add(new(place.Right - wide, place.Y + top, wide, place.Height - top - bottom), colour, colour);
        }
        void Upright(double x, PadColour colour)
        {
            var (end, none) = (Math.Min(Math.Round(hair.Fade * scale), Math.Floor(place.Height / 2)), colour with { A = 0 });
            Add(new(x, place.Y, wide, end), none, colour);
            Add(new(x, place.Y + end, wide, place.Height - 2 * end), colour, colour);
            Add(new(x, place.Bottom - end, wide, end), colour, none);
        }
    }
}
