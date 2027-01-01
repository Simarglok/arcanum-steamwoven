using System.Globalization;

namespace Arcanum.Presentation.Pad;

/// <summary>Something that runs again and again while an element is open.</summary>
public sealed record PadFightIdle(double Every, double Run);

/// <summary>Help or harm: each has a colour and a sign of its own, a cross or a spark.</summary>
public sealed record PadSpellSide(string Colour, string Sign, string SignColour);

/// <summary>Spell 32: fronds for help, thorns for harm, which grow from the foot on both sides.</summary>
public sealed record PadSigilsLook(PadFightMotion Motion, PadSigil Friend, PadSigil Foe, double UnfoldFrom, double ShadowWidth, double ShadowOpacity, double Width, double LeafWidth, double LeafOpacity, double GlowX, double GlowY, double GlowAt,
    double GlowOpacity, double SignAt, double SignScale);
/// <param name="Frond">The right half; the left one is its mirror.</param>
public sealed record PadSigil(string Frond, string Leaf);

/// <summary>Spell 33: a thread from the hand to the receiver, signs and dust around him, and a light tint on him.</summary>
/// <param name="Signs">Places in the box of the figure: x from its middle in half widths, y from its foot in heights, and the size.</param>
public sealed record PadTransferLook(PadFightMotion Motion, PadFightIdle Idle, PadTransferWave Wave, PadTransferThread Thread, double[] FriendBend, double FoeLift, double EndAside, double EndFriend, double EndFoe, double ChangeGlow, double ChangeSign,
    double TintFriend, double TintFoe, double Glow, double GlowOpacity, double[][] Signs, double[][] SignsFoe, double[][] Dust, double DustRadius, double DustOpacity);
public sealed record PadTransferWave(double Length, double Width, string Colour, double Opacity);
public sealed record PadTransferThread(double ShadowWidth, double ShadowOpacity, double Width, double Opacity, double[] Beads, double BeadWidth, string BeadColour, double BeadOpacity);
public sealed record PadFightHand(double Right, double Left, double Up);

/// <summary>A line over the bodies, in units.</summary>
public sealed record PadFightStroke(IReadOnlyList<(double X, double Y)> Line, double Width, PadColour Colour, double Opacity);

/// <summary>What a spell shows over the bodies, in units from the foot of the receiver: the lines, and over them the stamps.</summary>
public sealed record PadFightOver(IReadOnlyList<PadFightStroke> Lines, IReadOnlyList<PadFightStamp> Stamps);

/// <summary>The two styles of a spell on one creature, in a theme. Help and harm have other lines and another sign, so the colour is not needed to tell them.</summary>
public sealed class PadFightSpells
{
    // The fronds unfold in so many pictures.
    private const int Unfolds = 6;
    private readonly PadFightTable _table;
    private readonly string _theme;
    private readonly Dictionary<(bool Friend, int Part, double Wide, double High, bool Lit), PadFightGlyph> _fronds = [];
    private readonly PadFightGlyph[] _signs, _glows, _dust, _sigilGlows;
    private readonly PadFightGlyph _bead;

    public PadFightSpells(PadFightTable table, string theme)
    {
        ArgumentNullException.ThrowIfNull(table);
        (_table, _theme) = (table, theme);
        PadSpellSide[] sides = [table.SpellFoe, table.SpellFriend];
        var (look, sigils) = (table.Transfer, table.Sigils);
        _signs = [.. sides.Select(side => PadFightGlyph.Of(28, 28, PadFightGlyph.Stroke(side.Sign, Ink("ink"), table.SignShadow, 1) + PadFightGlyph.Fill(side.Sign, Ink(side.SignColour))))];
        _glows = [.. sides.Select(side => PadFightGlyph.Glow(look.Glow, look.Glow, Ink(side.Colour)))];
        _sigilGlows = [.. sides.Select(side => PadFightGlyph.Glow(sigils.GlowX, sigils.GlowY, Ink(side.Colour)))];
        PadFightGlyph Dot(PadColour colour) => PadFightGlyph.Of(2 * look.DustRadius + 2, 2 * look.DustRadius + 2, PadFightGlyph.Stroke("M0 0H.01", colour, 2 * look.DustRadius, 1));
        _dust = [Dot(Ink("lit")), .. sides.Select(side => Dot(Ink(side.Colour)))];
        var thread = look.Thread;
        _bead = PadFightGlyph.Of(thread.Beads[0] + thread.BeadWidth + 2, thread.BeadWidth + 2, PadFightGlyph.Stroke(string.Create(CultureInfo.InvariantCulture, $"M{-thread.Beads[0] / 2} 0H{thread.Beads[0] / 2}"), Ink(thread.BeadColour), thread.BeadWidth, 1));
    }

    private PadColour Ink(string name) => _table.Colour(_theme, name);

    /// <summary>What lies over the bodies for a receiver of this figure.</summary>
    /// <param name="hand">The caster's hand from the receiver's foot; null when he means himself, and no thread leads to him.</param>
    public PadFightOver Over(string style, bool friend, PadFightFigure figure, (double X, double Y)? hand, PadFightPhase phase)
    {
        ArgumentNullException.ThrowIfNull(figure);
        return style == "32" ? Sigils(friend, figure, phase) : Transfer(friend, figure, hand, phase);
    }

    private PadFightOver Sigils(bool friend, PadFightFigure figure, PadFightPhase phase)
    {
        var (look, side) = (_table.Sigils, friend ? 1 : 0);
        var open = look.UnfoldFrom + (1 - look.UnfoldFrom) * phase.Open;
        List<PadFightStamp> stamps = [];
        void Put(PadFightGlyph glyph, double y, double scale, double opacity) { if (opacity > 0) stamps.Add(new(glyph, figure.Grown > 1 ? figure.Middle : 0, y, 0, scale, opacity * phase.Opacity)); }
        Put(Frond(friend, (int)Math.Ceiling(open * Unfolds - 1e-9), figure, lit: false), 0, 1, 1);
        Put(Frond(friend, Unfolds, figure, lit: true), 0, 1, 1 - phase.Change);
        Put(_sigilGlows[side], look.GlowAt, Math.Sqrt(figure.Grown), look.GlowOpacity);
        Put(_signs[side], look.SignAt, look.SignScale, 1);
        return new([], stamps);
    }

    private PadFightGlyph Frond(bool friend, int part, PadFightFigure figure, bool lit)
    {
        var (wide, high) = (Math.Round(figure.Grown, 2), Math.Round(figure.Raised, 2));
        if (_fronds.TryGetValue((friend, part, wide, high, lit), out var made)) return made;
        if (_fronds.Count > 64) _fronds.Clear();
        var (look, shape, colour) = (_table.Sigils, friend ? _table.Sigils.Friend : _table.Sigils.Foe, Ink((friend ? _table.SpellFriend : _table.SpellFoe).Colour));
        // The places grow with the creature, and the lines stay as fine as at a small one.
        IReadOnlyList<(double X, double Y)> Sized(string path, int side) => [.. PadFightLines.Flat(path).Select(point => (side * wide * point.X, point.Y > 0 ? point.Y : high * point.Y))];
        string Side(int side)
        {
            var (frond, leaf) = (Sized(shape.Frond, side), PadFightLines.PathOf(Sized(shape.Leaf, side)));
            var line = PadFightLines.PathOf(PadFightLines.Cut(frond, 0, PadFightLines.Length(frond) * part / Unfolds));
            return lit ? PadFightGlyph.Stroke(line, Ink("#ffffff"), look.Width, 1)
                : PadFightGlyph.Stroke(line, Ink("ink"), look.ShadowWidth, look.ShadowOpacity) + PadFightGlyph.Stroke(line, colour, look.Width, 1) + PadFightGlyph.Stroke(leaf, Ink("lit"), look.LeafWidth, look.LeafOpacity);
        }
        return _fronds[(friend, part, wide, high, lit)] = PadFightGlyph.Of(116 * wide + 8, 112 * high + 8, Side(-1) + Side(1));
    }

    private PadFightOver Transfer(bool friend, PadFightFigure figure, (double X, double Y)? hand, PadFightPhase phase)
    {
        var (look, side, kind) = (_table.Transfer, friend ? 1 : 0, friend ? _table.SpellFriend : _table.SpellFoe);
        var (half, tall, middle, lit) = (figure.Half, figure.Tall, figure.Middle, 1 - phase.Change);
        List<PadFightStroke> lines = [];
        List<PadFightStamp> stamps = [];
        void Put(PadFightGlyph glyph, double x, double y, double turn, double scale, double opacity) { if (opacity > 0) stamps.Add(new(glyph, x, y, turn, scale, opacity * phase.Opacity)); }
        if (hand is { } from)
        {
            var thread = look.Thread;
            var (x, y) = (middle + (from.X <= middle ? -1 : 1) * (half + look.EndAside), -tall * (friend ? look.EndFriend : look.EndFoe));
            var line = friend ? PadFightLines.Curve(from, (from.X + (x - from.X) * look.FriendBend[0], from.Y), (from.X + (x - from.X) * look.FriendBend[1], y), (x, y))
                : PadFightLines.Curve(from, ((from.X + x) / 2, Math.Min(from.Y, y) - look.FoeLift), (x, y));
            lines.Add(new(line, thread.ShadowWidth, Ink("ink"), thread.ShadowOpacity * phase.Opacity));
            lines.Add(new(line, thread.Width, Ink(kind.Colour), thread.Opacity * phase.Opacity));
            foreach (var (beadX, beadY, turn) in PadRoute.Dashes(line, thread.Beads)) Put(_bead, beadX, beadY, turn, 1, thread.BeadOpacity);
            // The wave comes in at one end and goes out at the other.
            if ((phase.Run < 1 ? phase.Run : phase.Idle) is { } run && PadFightLines.Length(line) is var length && (length + look.Wave.Length) * run is var head
                && PadFightLines.Cut(line, head - look.Wave.Length, head) is { Count: > 1 } wave) lines.Add(new(wave, look.Wave.Width, Ink(look.Wave.Colour), look.Wave.Opacity * phase.Opacity));
        }
        for (var i = 0; i < look.Dust.Length; i++) Put(_dust[i % 3 != 0 ? 0 : 1 + side], middle + look.Dust[i][0] * half, -look.Dust[i][1] * tall, 0, 1, look.DustOpacity);
        foreach (var sign in friend ? look.Signs : look.SignsFoe)
        {
            var (x, y) = (middle + sign[0] * half, -sign[1] * tall);
            Put(_glows[side], x, y, 0, 1 + look.ChangeGlow * lit, look.GlowOpacity);
            Put(_signs[side], x, y, 0, sign[2] * (1 + look.ChangeSign * lit), 1);
        }
        return new(lines, stamps);
    }
}

/// <summary>Lines made of points.</summary>
internal static class PadFightLines
{
    private const int Parts = 12;

    public static IReadOnlyList<(double X, double Y)> Curve((double X, double Y) from, (double X, double Y) bend, (double X, double Y) to) =>
        Curve(from, (from.X + (bend.X - from.X) * 2 / 3, from.Y + (bend.Y - from.Y) * 2 / 3), (to.X + (bend.X - to.X) * 2 / 3, to.Y + (bend.Y - to.Y) * 2 / 3), to);

    public static IReadOnlyList<(double X, double Y)> Curve((double X, double Y) from, (double X, double Y) first, (double X, double Y) second, (double X, double Y) to) =>
        [.. Enumerable.Range(0, 2 * Parts + 1).Select(i =>
        {
            var t = i / (2d * Parts);
            var (a, b, c, d) = ((1 - t) * (1 - t) * (1 - t), 3 * t * (1 - t) * (1 - t), 3 * t * t * (1 - t), t * t * t);
            return (a * from.X + b * first.X + c * second.X + d * to.X, a * from.Y + b * first.Y + c * second.Y + d * to.Y);
        })];

    /// <summary>A path of M, L and Q as points.</summary>
    public static IReadOnlyList<(double X, double Y)> Flat(string path)
    {
        List<(double X, double Y)> line = [];
        for (var at = 0; at < path.Length;)
        {
            var (command, end) = (path[at], path.AsSpan(at + 1).IndexOfAnyInRange('A', 'Z') is var next && next < 0 ? path.Length : at + 1 + next);
            var numbers = path[(at + 1)..end].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(number => double.Parse(number, CultureInfo.InvariantCulture)).ToArray();
            if (command == 'Q')
                line.AddRange(Enumerable.Range(1, Parts).Select(i => i / (double)Parts).Select(t => ((1 - t) * (1 - t) * line[^1].X + 2 * t * (1 - t) * numbers[0] + t * t * numbers[2], (1 - t) * (1 - t) * line[^1].Y + 2 * t * (1 - t) * numbers[1] + t * t * numbers[3])).ToArray());
            else if (command is 'M' or 'L') line.Add((numbers[0], numbers[1]));
            else throw new ArgumentException($"A path with '{command}' is not read.", nameof(path));
            at = end;
        }
        return line;
    }

    public static string PathOf(IReadOnlyList<(double X, double Y)> line) => "M" + string.Join('L', line.Select(point => string.Create(CultureInfo.InvariantCulture, $"{point.X:0.##} {point.Y:0.##}")));

    public static double Length(IReadOnlyList<(double X, double Y)> line) => line.Zip(line.Skip(1), (a, b) => Apart(a, b)).Sum();

    /// <summary>What lies between two lengths along a line.</summary>
    public static IReadOnlyList<(double X, double Y)> Cut(IReadOnlyList<(double X, double Y)> line, double from, double to)
    {
        List<(double X, double Y)> cut = [];
        var passed = 0d;
        for (var i = 1; i < line.Count; i++)
        {
            var (a, b) = (line[i - 1], line[i]);
            var length = Apart(a, b);
            (double, double) At(double where) => (a.X + (b.X - a.X) * (where - passed) / length, a.Y + (b.Y - a.Y) * (where - passed) / length);
            if (length > 0 && passed + length > from && passed < to)
            {
                if (cut.Count == 0) cut.Add(At(Math.Max(from, passed)));
                cut.Add(At(Math.Min(to, passed + length)));
            }
            passed += length;
        }
        return cut;
    }

    private static double Apart((double X, double Y) a, (double X, double Y) b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
