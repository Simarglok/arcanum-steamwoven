using Arcanum.Data.Terrain;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>
/// The hover rings of HD drawn by rule instead of from the original's 40 pixel wide pictures: the same ellipse, width, halo, brightness round the ring and steps of
/// the animation, without the pixel stairs. The numbers were measured on the frames of arts 467 (468 is the same picture) and 555. Godot-free. (ARC-UI-6872)
/// </summary>
public static class AreaHoverRingDrawn
{
    /// <summary>Picture pixels per world pixel.</summary>
    public const int Scale = 8;
    /// <summary>The box of every frame in world pixels from the object's anchor. One box for all frames, so nothing moves between them.</summary>
    public const int Left = -26, Top = -20, Width = 56, Height = 46;
    /// <summary>The frames the rings have in the original; an art with another count is not the one that was measured.</summary>
    public const int PlainFrames = 15, AttackFrames = 14;
    /// <summary>Different frames of the attack ring: after them it repeats.</summary>
    public const int AttackPeriod = 7;
    /// <summary>All the pictures: those of the plain ring, then those of the attack ring.</summary>
    public const int Pictures = PlainFrames + AttackPeriod;

    private const int Tails = 3;

    /// <summary>The picture of <paramref name="frame"/> of an art that has <paramref name="frames"/> frames; null for an art that is not drawn by rule.</summary>
    public static int? Picture(int art, int frame, int frames) => art switch
    {
        _ when frame < 0 || frame >= frames => null,
        AreaHoverRingRules.UnderArt or AreaHoverRingRules.OverArt when frames == PlainFrames => frame,
        AreaHoverRingRules.AttackArt when frames == AttackFrames => PlainFrames + frame % AttackPeriod,
        _ => null,
    };

    /// <summary>The command that draws the picture in the place of <paramref name="frame"/>, which <paramref name="ring"/> draws: the same anchor, the box of all pictures.</summary>
    public static AreaDrawCommand Command(AreaDrawCommand ring, AreaHoverRingFrame frame)
    {
        ArgumentNullException.ThrowIfNull(ring); ArgumentNullException.ThrowIfNull(frame);
        var x = checked(ring.Destination.X - frame.DeltaX + frame.Visual.HotX + Left);
        var y = checked(ring.Destination.Y - frame.DeltaY + frame.Visual.HotY + Top);
        return ring with { Source = new TerrainRect(0, 0, Width, Height), Destination = new TerrainRect(x, y, Width, Height) };
    }

    /// <summary>The brightness (0 to 255) of a picture at a point given in world pixels from the object's anchor.</summary>
    public static double Brightness(int picture, double x, double y) =>
        Math.Clamp(picture < PlainFrames ? Plain(picture, x, y) : Attack(picture - PlainFrames, x, y), 0, 255);

    /// <summary>The picture as rows of one grey byte a pixel: the additive draw tints it.</summary>
    public static byte[] Render(int picture)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(picture); ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(picture, Pictures);
        const int wide = Width * Scale, high = Height * Scale;
        var pixels = new byte[wide * high];
        for (var row = 0; row < high; row++)
        for (var column = 0; column < wide; column++)
            pixels[row * wide + column] = (byte)Math.Round(Brightness(picture, Left + (column + .5) / Scale, Top + (row + .5) / Scale));
        return pixels;
    }

    // A thin line of one brightness for all frames in a halo that swells to the middle frame and back; both are bright at the sides and fade to the top and the bottom.
    private static double Plain(int frame, double x, double y)
    {
        const double a = 15.292, b = 10.893, half = .561, soft = .5, reach = 4.88;
        var (dx, dy) = (x - .491, y - .684);
        var (u, v) = (dx / a, dy / b);
        var f = Math.Sqrt(u * u + v * v);
        if (f < .3) return 0;
        // The distance to the ellipse to the first order: near the line it is exact enough.
        var away = Math.Abs((f - 1) * f / Math.Sqrt(u * u / (a * a) + v * v / (b * b)));
        var side = u / f; side *= side;
        var line = Smooth((half - away) / soft + .5) * 111 * (.055 + .686 * side + .259 * side * side);
        var swell = 1 - Math.Abs(frame - 7) / 7.0;
        return line + Math.Max(1 - away / reach, 0) * (53.5 + 15.6 * swell) * (.045 + .843 * side + .112 * side * side);
    }

    // Three arcs a third of a turn apart, each brightest at its head and fading to its tail, that run a seventh of that third a frame.
    private static double Attack(int frame, double x, double y)
    {
        const double a = 17.464, b = 12.371, inner = 2.213, outer = 1.316, soft = .651, head = -.715, length = 1.487;
        var (dx, dy) = (x - 1.479, (y - 2.252) * a / b);
        var away = Math.Sqrt(dx * dx + dy * dy) - a;
        if (away is < -10 or > 9) return 0;
        var angle = Math.Atan2(dy, dx) - head + frame * (Math.Tau / Tails / AttackPeriod);
        var across = Math.Clamp((outer - away) / soft + .5, 0, 1) * Math.Clamp((inner + away) / soft + .5, 0, 1);
        var bow = (away + (inner - outer) / 2) / ((outer + inner) / 2);
        bow = 1 + .128 * (Math.Min(bow * bow, 1) - .5);
        var beside = away > 0 ? Math.Max(away - outer, 0) / 6.123 : Math.Max(-away - inner, 0) / 6.905;
        var fall = Math.Pow(Math.Max(1 - beside, 0), 2.164);
        double body = 0, halo = 0;
        for (var tail = 0; tail < Tails; tail++)
        {
            var behind = (angle + tail * (Math.Tau / Tails)) % Math.Tau;
            if (behind < 0) behind += Math.Tau;
            if (behind > Math.PI + length / 2) behind -= Math.Tau;
            var along = Math.Clamp(behind / length, 0, 1);
            var inside = Math.Min(behind, length - behind) * a;
            var cover = across * Math.Clamp(inside / .744 + .5, 0, 1);
            body += cover * Math.Clamp((302.3 - 298.3 * along) * bow, 0, 255);
            halo = Math.Max(halo, (1 - cover) * fall * (11.04 + 89.56 * Math.Pow(1 - along, 1.232)) / (1 + Math.Exp(-inside * 4 / 5.944)));
        }
        return body + halo;
    }

    private static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
}
