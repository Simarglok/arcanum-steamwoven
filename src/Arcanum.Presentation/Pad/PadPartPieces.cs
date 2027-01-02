namespace Arcanum.Presentation.Pad;

/// <summary>A piece of a part: from where in its picture to where on the screen, both in whole or broken pixels.</summary>
public readonly record struct PadPiece(PadBox From, PadBox To);

/// <summary>
/// How a part lies over a place on the screen. Corners keep their size. Edges and the middle are repeated a whole number of times and drawn out or in by less than half a piece, so that no seam shows; a place smaller than one piece takes
/// a part of it, so nothing is pressed together. All in pixels of the screen.
/// </summary>
public static class PadPartPieces
{
    /// <summary>How far each row of tiles is moved along, as a part of their width.</summary>
    private const double Shift = .375;

    private readonly record struct Span(double From, double Until, double Start, double End);

    /// <param name="place">The box of the element on the screen, on whole pixels.</param>
    /// <param name="scale">The pixels of the screen for one unit.</param>
    /// <param name="width">The size of the picture of the part, which was made for this scale or, for the moment after the window changed, for another one.</param>
    /// <param name="seen">Only what lies in here is drawn; null: all.</param>
    /// <param name="hair">The line of the part is laid by itself (<see cref="PadHairlines"/>): the picture comes without its own one and lies inside of it.</param>
    public static IReadOnlyList<PadPiece> Lay(PadPart part, PadBox place, double scale, int width, int height, PadBox? seen = null, PadHair? hair = null)
    {
        ArgumentNullException.ThrowIfNull(part);
        if (width <= 0 || height <= 0) return [];
        // How much of the picture goes at a side, and how far the line reaches there.
        (int Own, int Line) Gone(char side) => hair?.Has(side) == true ? ((int)Math.Ceiling(hair.Own * scale - .01), hair.Pixels(scale)) : (0, 0);
        var (l, r, t, b) = (Gone('l'), Gone('r'), Gone('t'), Gone('b'));
        var (wide, high, beyond) = (Size(part.Width, scale), Size(part.Height, scale), Math.Round(part.Out * scale));
        int Cut(double side) => (int)Math.Round((side + part.Out) * scale);
        var (left, top, right, bottom) = (place.X - beyond, place.Y - beyond, place.Right + beyond, place.Bottom + beyond);
        // A part of one height stands in the middle of its place.
        var (x, y) = (Math.Round(place.CentreX - wide / 2d), Math.Round(place.CentreY - high / 2d));
        Span[] One(double from, int size) => [new(0, size, from, from + size)];
        var across = part.Stretch switch
        {
            PadStretch.Fixed or PadStretch.Upright => One(x, wide), PadStretch.Fit => [new(l.Own, wide - r.Own, place.X + l.Line, place.Right - r.Line)], PadStretch.Tile => Side(left, right, wide), _ => Along(left + l.Line, right - r.Line, Cut(part.Cut.Left) - l.Own, Cut(part.Cut.Right) - r.Own, wide - l.Own - r.Own, l.Own),
        };
        var down = part.Stretch switch
        {
            PadStretch.Fixed or PadStretch.Three => One(y, high), PadStretch.Fit => [new(t.Own, high - b.Own, place.Y + t.Line, place.Bottom - b.Line)], PadStretch.Tile => Side(top, bottom, high), _ => Along(top + t.Line, bottom - b.Line, Cut(part.Cut.Top) - t.Own, Cut(part.Cut.Bottom) - b.Own, high - t.Own - b.Own, t.Own),
        };
        // The picture of another scale has the same pieces.
        var (byX, byY) = ((double)width / wide, (double)height / high);
        var pieces = new List<PadPiece>(across.Length * down.Length);
        // Tiles lie like bricks, each row moved along, so that what stands in one does not stand under itself.
        for (var line = 0; line < down.Length; line++) foreach (var column in part.Stretch == PadStretch.Tile && line > 0 ? Side(left, right, wide, (int)(wide * (line * Shift % 1))) : across)
        {
            var row = down[line];
            var (from, to) = (new PadBox(column.From * byX, row.From * byY, (column.Until - column.From) * byX, (row.Until - row.From) * byY), new PadBox(column.Start, row.Start, column.End - column.Start, row.End - row.Start));
            if (seen is { } only)
            {
                var (x0, y0, x1, y1) = (Math.Max(to.X, only.X), Math.Max(to.Y, only.Y), Math.Min(to.Right, only.Right), Math.Min(to.Bottom, only.Bottom));
                if (x1 <= x0 || y1 <= y0) continue;
                var (w, h) = (from.Width / to.Width, from.Height / to.Height);
                (from, to) = (new(from.X + (x0 - to.X) * w, from.Y + (y0 - to.Y) * h, (x1 - x0) * w, (y1 - y0) * h), new(x0, y0, x1 - x0, y1 - y0));
            }
            pieces.Add(new(from, to));
        }
        return pieces;
    }

    /// <summary>The pixels a side of a part has at a scale.</summary>
    public static int Size(int units, double scale) => Math.Max(1, (int)Math.Round(units * scale));

    // Side by side from the left, the first one from so many pixels on; the last one is cut.
    private static Span[] Side(double start, double end, int size, int first = 0)
    {
        var spans = new List<Span>();
        for (var (at, from) = (start, first); at < end; at += size - from, from = 0) spans.Add(new(from, Math.Min(size, from + end - at), at, Math.Min(end, at + size - from)));
        return [.. spans];
    }

    // Corners keep their size, what is between them is repeated. So many pixels of the picture are left out before the first.
    private static Span[] Along(double start, double end, int first, int last, int size, int skip = 0)
    {
        var (room, middle) = (end - start - first - last, size - first - last);
        // No room for both corners: each gives up its inner side.
        if (room < 0)
        {
            var half = Math.Round((end - start) * first / (first + last));
            return [new(skip, skip + half, start, start + half), new(skip + size - (end - start - half), skip + size, start + half, end)];
        }
        var spans = new List<Span>();
        if (first > 0) spans.Add(new(skip, skip + first, start, start + first));
        if (room > 0 && middle > 0)
        {
            var times = room < middle ? 1 : (int)Math.Round(room / middle);
            var until = first + Math.Min(room, middle);
            for (var i = 0; i < times; i++) spans.Add(new(skip + first, skip + until, start + first + Math.Round(room * i / times), start + first + Math.Round(room * (i + 1) / times)));
        }
        if (last > 0) spans.Add(new(skip + size - last, skip + size, end - last, end));
        return [.. spans];
    }
}
