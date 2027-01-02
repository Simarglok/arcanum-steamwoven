using System.Globalization;
using Arcanum.Simulation.Movement;

namespace Arcanum.Presentation.Pad;

/// <summary>A soft shadow along a line of the ground, in units from the middle of the hero's cell.</summary>
/// <param name="Soft">How far its edge fades, half inside its width and half outside. The first and the last point of the line are clear.</param>
public sealed record PadFightShade(IReadOnlyList<(double X, double Y)> Line, double Width, double Soft, PadColour Colour, double Opacity);

/// <summary>A style of the way in a theme: what it puts on the ground for a way at a moment.</summary>
public abstract class PadWayStyle
{
    private readonly string _theme;
    private readonly PadFightGlyph _request;

    private protected PadWayStyle(PadFightTable table, string theme)
    {
        ArgumentNullException.ThrowIfNull(table);
        (Table, _theme) = (table, theme);
        var asked = table.Request;
        var rhomb = Rhomb(asked.Size, asked.Size * table.HalfHeight / table.HalfWidth);
        _request = PadFightGlyph.Of(2 * asked.Size + 6, asked.Size + 6, PadFightGlyph.Stroke(rhomb, Ink(asked.Shadow), asked.ShadowWidth, 1) + PadFightGlyph.Stroke(rhomb, Ink(asked.Colour), asked.Width, asked.Opacity));
    }

    /// <summary>The style of this name; one that is not drawn yet has the look of the usual set.</summary>
    public static PadWayStyle Of(PadFightTable table, string theme, string style) => Drawn(style) is var drawn && drawn == "24" ? new PadEscapement(table, theme) : new PadRoute(table, theme, drawn[^1..]);

    /// <summary>The style that is drawn for one that was chosen: the ways 1, 3, 5 and 23 and the worn finish are still to come (#7073).</summary>
    public static string Drawn(string style) => style is "24" or "6a" or "6c" ? style : "6c";

    private protected PadFightTable Table { get; }

    private protected PadColour Ink(string name) => Table.Colour(_theme, name);

    public abstract PadFightMotion Motion { get; }

    /// <summary>The marks of a way at a moment, from the lowest up.</summary>
    public abstract IReadOnlyList<PadFightStamp> Stamps(PadFightWay way, PadFightPhase phase);

    /// <summary>What lies under them; null: nothing.</summary>
    public virtual PadFightShade? Shade(PadFightWay way, PadFightPhase phase) => null;

    private protected (double X, double Y)[] Places(PadFightWay way) => [.. way.Cells.Select(cell => PadFightCells.From(way.Cells[0], cell, Table))];

    private protected static void Put(List<PadFightStamp> stamps, PadFightGlyph glyph, double x, double y, double turn, double scale, double opacity) { if (opacity > 0) stamps.Add(new(glyph, x, y, turn, scale, opacity)); }

    // The rhomb at the cell that was asked for and is not reached.
    private protected void Ask(List<PadFightStamp> stamps, PadFightWay way, PadFightPhase phase)
    {
        if ((way.Asked ?? (way.Short ? way.Cells[^1] : null)) is not { } asked) return;
        var (x, y) = PadFightCells.From(way.Cells[0], asked, Table);
        Put(stamps, _request, x, y, 0, 1, phase.Opacity);
    }

    private protected static string Rhomb(double x, double y, double down = 0) => string.Create(CultureInfo.InvariantCulture, $"M{-x} {down}L0 {down - y}L{x} {down}L0 {down + y}Z");
}

/// <summary>Way 6, the route of an old map, in a theme and a finish: dashes along a smooth line over a soft shadow, and a cross where the points or the way end.</summary>
public sealed class PadRoute : PadWayStyle
{
    private readonly PadRouteLook _look;
    private readonly PadFightFinish _finish;
    private readonly double[] _dash;
    private readonly double _width;
    private readonly PadFightGlyph _stroke, _cross, _crossShade, _crossLit, _unpaid;

    /// <param name="finish">a, see-through, or c, broken.</param>
    public PadRoute(PadFightTable table, string theme, string finish) : base(table, theme)
    {
        ArgumentNullException.ThrowIfNull(table);
        (_look, _finish) = (table.Route, table.Finish(finish));
        var (broken, cross, unpaid) = (finish == "c", _look.Cross, _look.Unpaid);
        (_dash, _width) = broken ? (_look.BrokenDash, _look.BrokenWidth) : (_look.Dash, _look.Width);
        _stroke = Dash(_dash[0], PadFightGlyph.Stroke(Along(_dash[0]), Ink("gold"), _width, 1), _width);
        _unpaid = Dash(unpaid.Dash[0], PadFightGlyph.Stroke(Along(unpaid.Dash[0]), Ink("ink"), unpaid.Width + unpaid.Shadow, unpaid.ShadowOpacity) + PadFightGlyph.Stroke(Along(unpaid.Dash[0]), Ink(unpaid.Colour), unpaid.Width, 1),
            unpaid.Width + unpaid.Shadow);
        var arms = string.Create(CultureInfo.InvariantCulture, $"M{-cross.X} {-cross.Y}L{cross.X} {cross.Y}M{cross.X} {-cross.Y}L{-cross.X} {cross.Y}");
        PadFightGlyph Cross(string content) => PadFightGlyph.Of(2 * (cross.X + cross.ShadowWidth), 2 * (cross.Y + cross.ShadowWidth), content);
        _cross = Cross(PadFightGlyph.Stroke(arms, Ink("gold"), broken ? cross.BrokenWidth : cross.Width, 1));
        _crossLit = Cross(PadFightGlyph.Stroke(arms, Ink("lit"), cross.Width, 1));
        // Soft by a few strokes over each other, the widest the faintest: together as dark as one.
        const int layers = 6;
        var faint = 1 - Math.Pow(1 - _finish.Shadow, 1.0 / layers);
        _crossShade = Cross(string.Concat(Enumerable.Range(0, layers).Select(i => PadFightGlyph.Stroke(arms, Ink("shade"), cross.ShadowWidth + _finish.Blur * (1 - 2.0 * i / (layers - 1)), faint))));
    }

    private static string Along(double length) => string.Create(CultureInfo.InvariantCulture, $"M{-length / 2} 0H{length / 2}");
    private static PadFightGlyph Dash(double length, string content, double width) => PadFightGlyph.Of(length + width + 2, width + 2, content);

    public override PadFightMotion Motion => _look.Motion;

    // The line goes through the middles of the steps and bends at the cells between them.
    internal static IReadOnlyList<(double X, double Y)> Smooth(ReadOnlySpan<(double X, double Y)> cells)
    {
        List<(double X, double Y)> line = [cells[0]];
        for (var i = 1; i < cells.Length - 1; i++)
        {
            const int parts = 8;
            var (from, bend, to) = (line[^1], cells[i], ((cells[i].X + cells[i + 1].X) / 2, (cells[i].Y + cells[i + 1].Y) / 2));
            for (var part = 1; part <= parts; part++)
            {
                var (t, s) = (part / (double)parts, 1 - part / (double)parts);
                line.Add((s * s * from.X + 2 * s * t * bend.X + t * t * to.Item1, s * s * from.Y + 2 * s * t * bend.Y + t * t * to.Item2));
            }
        }
        if (cells.Length > 1) line.Add(cells[^1]);
        return line;
    }

    // The middles of the dashes along a line with the direction there; one that the line is too short for is left out.
    internal static IEnumerable<(double X, double Y, double Turn)> Dashes(IReadOnlyList<(double X, double Y)> line, double[] dash)
    {
        var (next, passed) = (dash[0] / 2, 0d);
        for (var i = 1; i < line.Count; i++)
        {
            var (x, y) = (line[i].X - line[i - 1].X, line[i].Y - line[i - 1].Y);
            var length = Math.Sqrt(x * x + y * y);
            for (; length > 0 && next <= passed + length; next += dash[0] + dash[1])
                yield return (line[i - 1].X + x * (next - passed) / length, line[i - 1].Y + y * (next - passed) / length, Math.Atan2(y, x));
            passed += length;
        }
    }

    public override PadFightShade? Shade(PadFightWay way, PadFightPhase phase)
    {
        ArgumentNullException.ThrowIfNull(way);
        if (way.Paid == 0) return null;
        List<(double X, double Y)> line = [.. Smooth(Places(way).AsSpan(0, way.Paid + 1))];
        // Its ends fade: a point near each of them, under the cross farther in, as that has a shadow of its own.
        (double, double) Near((double X, double Y) end, (double X, double Y) next, double far)
        {
            var (x, y) = (next.X - end.X, next.Y - end.Y);
            var part = Math.Min(.5, far / Math.Sqrt(x * x + y * y));
            return (end.X + x * part, end.Y + y * part);
        }
        var (first, last) = (Near(line[0], line[1], _finish.Blur), Near(line[^1], line[^2], _look.Cross.ShadowWidth));
        line.Insert(1, first); line.Insert(line.Count - 1, last);
        return new(line, _look.ShadowWidth, _finish.Blur, Ink("shade"), _finish.Shadow * phase.Opacity);
    }

    public override IReadOnlyList<PadFightStamp> Stamps(PadFightWay way, PadFightPhase phase)
    {
        ArgumentNullException.ThrowIfNull(way);
        var at = Places(way);
        List<PadFightStamp> stamps = [];
        void Put(PadFightGlyph glyph, double x, double y, double turn, double opacity) => PadWayStyle.Put(stamps, glyph, x, y, turn, 1, opacity * phase.Opacity);
        // While it opens the ink darkens from a half; after a change the last step and the cross are lit.
        var (mark, ink, lit) = (_finish.Mark, Table.Motion.AccentFrom + (1 - Table.Motion.AccentFrom) * phase.Open, 1 - phase.Change);
        if (way.Paid > 0)
        {
            var (x, y) = at[way.Paid];
            Put(_crossShade, x, y, 0, 1);
            foreach (var (dashX, dashY, turn) in Dashes(Smooth(at.AsSpan(0, way.Paid + 1)), _dash)) Put(_stroke, dashX, dashY, turn, mark * ink);
            Put(_cross, x, y, 0, mark * ink);
            Put(_crossLit, x, y, 0, mark * lit);
            if (lit > 0)
            {
                var (fromX, fromY) = at[way.Paid - 1];
                var length = Math.Sqrt((x - fromX) * (x - fromX) + (y - fromY) * (y - fromY)) / 2;
                Put(Dash(length, PadFightGlyph.Stroke(Along(length), Ink("lit"), _width, 1), _width), (fromX + 3 * x) / 4, (fromY + 3 * y) / 4, Math.Atan2(y - fromY, x - fromX), mark * lit);
            }
        }
        if (way.Short) foreach (var (x, y, turn) in Dashes(at[way.Paid..], _look.Unpaid.Dash)) Put(_unpaid, x, y, turn, mark);
        Ask(stamps, way, phase);
        return stamps;
    }
}

/// <summary>Way 24, the escapement, in a theme: ticks along the way, a long one at every cell, a bar where the points end and the sign of the stop where they do not.</summary>
public sealed class PadEscapement : PadWayStyle
{
    private readonly PadEscapementLook _look;
    private readonly PadFightGlyph _tick, _point, _unpaidTick, _unpaidPoint, _shine, _shinePoint, _bar, _stop;

    public PadEscapement(PadFightTable table, string theme) : base(table, theme)
    {
        _look = table.Escapement;
        var (look, ink) = (_look, Ink("ink"));
        // The ground is seen from the side, so what lies across the way is flatter, its round ends too.
        string Line(double half, double width, double x = 0) => string.Create(CultureInfo.InvariantCulture, $"M{x} {-Flat(half, width)}V{Flat(half, width)}");
        double Flat(double half, double width) => (half + width / 2) * look.Flat - width / 2;
        PadFightGlyph Ticked(double half, string content) => PadFightGlyph.Of(look.ShadowWidth + 2, 2 * half + look.ShadowWidth + 2, content);
        PadFightGlyph Tick(double half, double width, string colour, double opacity) =>
            Ticked(half, PadFightGlyph.Stroke(Line(half, look.ShadowWidth), ink, look.ShadowWidth, look.ShadowOpacity) + PadFightGlyph.Stroke(Line(half, width), Ink(colour), width, opacity));
        PadFightGlyph Shine(double half) => Ticked(half, PadFightGlyph.Stroke(Line(half, look.PointWidth), Ink(look.Glint.Colour), look.PointWidth, look.Glint.Opacity));
        (_tick, _point) = (Tick(look.Tick, look.Width, look.Colour, look.Opacity), Tick(look.PointTick, look.PointWidth, look.PointColour, look.Opacity));
        (_unpaidTick, _unpaidPoint) = (Tick(look.Tick, look.Width, look.Unpaid.Colour, look.Unpaid.Opacity), Tick(look.PointTick, look.PointWidth, look.Unpaid.Colour, look.Unpaid.Opacity));
        (_shine, _shinePoint) = (Shine(look.Tick), Shine(look.PointTick));
        var bar = look.Bar;
        _bar = PadFightGlyph.Of(2 * (bar.ShadowWidth + 1), 2 * bar.Half + bar.ShadowWidth + 2, PadFightGlyph.Stroke(Line(bar.Half, bar.ShadowWidth), ink, bar.ShadowWidth, 1)
            + PadFightGlyph.Stroke(Line(bar.Half - 1, bar.Width), Ink(bar.Colour), bar.Width, 1) + PadFightGlyph.Stroke(Line(bar.Half - bar.GlintShorter, bar.GlintWidth, bar.GlintAside), Ink(bar.Glint), bar.GlintWidth, 1));
        var stop = table.Stop;
        string Bead(double size) => Rhomb(size, size / 2, stop.BeadAt);
        _stop = PadFightGlyph.Of(60, 40, PadFightGlyph.Stroke(stop.Shape, Ink(stop.Shadow), stop.ShadowWidth, stop.ShadowOpacity) + PadFightGlyph.Fill(stop.Shape, Ink(stop.Colour))
            + PadFightGlyph.Fill(Bead(stop.Bead + 1), Ink(stop.Shadow)) + PadFightGlyph.Fill(Bead(stop.Bead), Ink(stop.BeadColour)));
    }

    private readonly record struct Tick(double X, double Y, double Turn, bool Full, bool Last, bool Paid, double Along);

    public override PadFightMotion Motion => _look.Motion;

    public override IReadOnlyList<PadFightStamp> Stamps(PadFightWay way, PadFightPhase phase)
    {
        ArgumentNullException.ThrowIfNull(way);
        var at = Places(way);
        List<Tick> ticks = [];
        for (var i = 1; i < at.Length; i++)
        {
            var ((x, y), (u, v)) = (at[i - 1], at[i]);
            var (count, turn) = ((int)Math.Round(Math.Sqrt((u - x) * (u - x) + (v - y) * (v - y)) / _look.Every), Math.Atan2((v - y) * 2, u - x));
            for (var j = 0; j < count; j++)
                ticks.Add(new(x + (u - x) * (j + .5) / count, y + (v - y) * (j + .5) / count, turn, j == count - 1, j == count - 1 && i == way.Paid, i <= way.Paid, (ticks.Count + 1) * _look.Every));
        }
        List<PadFightStamp> stamps = [];
        void Put(PadFightGlyph glyph, double x, double y, double turn = 0, double scale = 1, double opacity = 1) => PadWayStyle.Put(stamps, glyph, x, y, turn, scale, opacity * phase.Opacity);
        var (paid, slide) = (ticks.Count(tick => tick.Paid) * _look.Every, _look.Glint.Length);
        foreach (var tick in ticks)
        {
            Put((tick.Paid, tick.Full) switch { (true, true) => _point, (true, false) => _tick, (false, true) => _unpaidPoint, _ => _unpaidTick }, tick.X, tick.Y, tick.Turn);
            // While the way opens a light slides along what is paid; after a change the last long tick is lit.
            var lit = tick.Last && phase.Change < 1 ? 1 - phase.Change : phase.Run < 1 && tick.Paid ? 1 - Math.Abs(phase.Run * (paid + slide) - slide / 2 - tick.Along) / slide : 0;
            Put(tick.Full ? _shinePoint : _shine, tick.X, tick.Y, tick.Turn, 1, lit);
        }
        if (way.Paid > 0)
        {
            var (x, y) = at[way.Paid];
            if (way.Short) Put(_bar, x, y, ticks.FirstOrDefault(tick => tick.Last).Turn); else Put(_stop, x, y, 0, Table.Stop.Scale);
        }
        Ask(stamps, way, phase);
        return stamps;
    }
}
