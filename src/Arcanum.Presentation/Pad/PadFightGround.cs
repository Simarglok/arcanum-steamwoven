using System.Globalization;
using Arcanum.Simulation.Movement;

namespace Arcanum.Presentation.Pad;

/// <summary>A small picture of a mark, as SVG, with the point it is put at in its middle. Its size is in units.</summary>
public sealed record PadFightGlyph(string Svg, double Width, double Height)
{
    internal static PadFightGlyph Of(double width, double height, string content) =>
        new(string.Create(CultureInfo.InvariantCulture, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{width}\" height=\"{height}\" viewBox=\"{-width / 2} {-height / 2} {width} {height}\">{content}</svg>"), width, height);

    internal static string Stroke(string path, PadColour colour, double width, double opacity) =>
        string.Create(CultureInfo.InvariantCulture, $"<path d=\"{path}\" fill=\"none\" stroke=\"{Hex(colour)}\" stroke-width=\"{width}\" stroke-opacity=\"{opacity}\" stroke-linecap=\"round\" stroke-linejoin=\"round\"/>");

    internal static string Fill(string path, PadColour colour) => $"<path d=\"{path}\" fill=\"{Hex(colour)}\" fill-rule=\"evenodd\"/>";

    /// <summary>A soft oval, whole in its middle and clear at its edge.</summary>
    internal static PadFightGlyph Glow(double x, double y, PadColour colour) => Of(2 * x, 2 * y, string.Create(CultureInfo.InvariantCulture,
        $"<defs><radialGradient id=\"g\" gradientUnits=\"userSpaceOnUse\" cx=\"0\" cy=\"0\" r=\"{x}\"><stop offset=\"0\" stop-color=\"{Hex(colour)}\"/><stop offset=\"1\" stop-color=\"{Hex(colour)}\" stop-opacity=\"0\"/></radialGradient></defs><g transform=\"scale(1 {y / x})\"><circle cx=\"0\" cy=\"0\" r=\"{x}\" fill=\"url(#g)\"/></g>"));

    private static string Hex(PadColour colour) => $"#{colour.R:x2}{colour.G:x2}{colour.B:x2}";
}

/// <summary>A glyph on the ground: its place in units from the middle of the hero's cell, its turn in radians.</summary>
public readonly record struct PadFightStamp(PadFightGlyph Glyph, double X, double Y, double Turn = 0, double Scale = 1, double Opacity = 1);

/// <summary>Where the cells of the chart lie on the ground, in units.</summary>
public static class PadFightCells
{
    /// <summary>The middle of a cell as seen from the middle of another one. One step along the first axis of the chart goes left and down, one along the second right and down.</summary>
    public static (double X, double Y) From(CellCoord hero, CellCoord cell, PadFightTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var (x, y) = (cell.X - hero.X, cell.Y - hero.Y);
        return ((y - x) * table.HalfWidth, (x + y) * table.HalfHeight);
    }
}

/// <summary>
/// The reach as a small picture with one pixel for a cell, which a shader draws the ground by. Red: 0 out of reach, 128 the step is paid, 255 a blow is left. Green: how strong the cell is drawn. Blue: 255 where it came new with the
/// last change. Alpha: 255 where an outer edge of the cell stays although the rest steps back.
/// </summary>
/// <param name="X">The cell of the first pixel, from the hero's.</param>
public sealed record PadReachMap(int X, int Y, int Width, int Height, byte[] Pixels)
{
    public const byte Far = 128, Near = 255;

    /// <param name="before">The reach before the last change; null when it was opened.</param>
    /// <param name="way">The cells of a way the reach steps back under.</param>
    /// <param name="area">The cells of an area it steps back under, where its outer edge stays.</param>
    /// <param name="rest">What is left of it there.</param>
    public static PadReachMap Of(PadFightReach reach, PadFightReach? before, IReadOnlyCollection<CellCoord> way, IReadOnlyCollection<CellCoord> area, double rest)
    {
        ArgumentNullException.ThrowIfNull(reach);
        ArgumentNullException.ThrowIfNull(way);
        ArgumentNullException.ThrowIfNull(area);
        if (reach.Cells.Count == 0) return new(0, 0, 1, 1, [0, 0, 0, 0]);
        var (left, top) = (reach.Cells.Keys.Min(cell => cell.X) - reach.Hero.X, reach.Cells.Keys.Min(cell => cell.Y) - reach.Hero.Y);
        var (width, height) = (reach.Cells.Keys.Max(cell => cell.X) - reach.Hero.X - left + 1, reach.Cells.Keys.Max(cell => cell.Y) - reach.Hero.Y - top + 1);
        var pixels = new byte[4 * width * height];
        foreach (var (cell, paid) in reach.Cells)
        {
            var at = 4 * (cell.X - reach.Hero.X - left + width * (cell.Y - reach.Hero.Y - top));
            var was = before is null ? paid : before.Cells.TryGetValue(cell, out var there) ? there : (PadFightCell?)null;
            (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (paid.BlowLeft ? Near : Far, way.Contains(cell) || area.Contains(cell) ? (byte)Math.Round(255 * rest) : (byte)255, was is null || paid.BlowLeft && !was.Value.BlowLeft ? (byte)255 : (byte)0, area.Contains(cell) ? (byte)255 : (byte)0);
        }
        return new(left, top, width, height, pixels);
    }

    /// <summary>The box of the ground the cells lie in, in units from the middle of the hero's cell.</summary>
    public (double X, double Y, double Width, double Height) Box(PadFightTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        var (w, h) = (table.HalfWidth, table.HalfHeight);
        return ((Y - (X + Width - 1)) * w - w, (X + Y) * h - h, (Width + Height) * w, (Width + Height) * h);
    }
}
