using Arcanum.Presentation.Steamwoven;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// The drawing of a schematic as the tab Schematics shows it: the game's own ink on rough paper of our own, with the ruling of the original's sheets between them (docs/ui/console-interface/pad-prototype.md, round 9). It is made for the pixels it is shown in, so its lines are sharp. Godot-free.
/// </summary>
public static class PadDrawing
{
    private const int SheetWidth = 900, SheetHeight = 700, Fibres = 5200, Rims = 26, Squares = 32, Original = 295;
    // The room around the drawing, in units, and how large an original's picture, which is small, may become.
    private const double Margin = 18, Most = 2;
    // The ink of the ruling leaves so much of the paper's light; it is nearly gone at some places and full at others.
    private static readonly float[] RulingInk = [237 / 255f, 178 / 255f, 13 / 255f];
    private const double Wave = 44, Least = .1, Full = .8;
    private static readonly Lazy<float[]> Sheet = new(Paper);

    private sealed class Dice(long seed) { private long _at = seed; public double Next() => (_at = _at * 48271 % 2147483647) / 2147483647d; }

    /// <param name="ink">The drawing, white where nothing is drawn (<see cref="SchematicRecordInk"/>), four bytes a pixel; null: the sheet stays bare.</param>
    /// <param name="scale">The pixels of a unit.</param>
    /// <returns>The picture of <paramref name="width"/> × <paramref name="height"/> pixels, four bytes each.</returns>
    public static byte[] Compose(int width, int height, double scale, byte[]? ink, int inkWidth, int inkHeight)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        var of = new float[width * height * 3];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++) Sample(Sheet.Value, SheetWidth, SheetHeight, (x + .5) * SheetWidth / width - .5, (y + .5) * SheetHeight / height - .5, of.AsSpan((y * width + x) * 3, 3));
        var drawn = ink is not null && ink.Length == inkWidth * inkHeight * 4 ? Drawn(ink, inkWidth, inkHeight) : null;
        var (pitch, room) = (Squares * scale, 2 * Margin * scale);
        if (drawn is var (left, top, right, bottom))
        {
            var (wide, high, master) = (right - left, bottom - top, (double)inkWidth / Original);
            var k = Math.Min(Math.Min((width - room) / wide, (height - room) / high), master > 1 ? 1 : Most * scale);
            pitch = Squares * master * k;
            Rule(of, width, height, pitch, scale);
            Lay(of, width, height, ink!, inkWidth, left, top, wide, high, Math.Max(.01, k));
        }
        else Rule(of, width, height, pitch, scale);
        var picture = new byte[width * height * 4];
        for (var i = 0; i < width * height; i++)
        {
            for (var c = 0; c < 3; c++) picture[i * 4 + c] = (byte)Math.Clamp(MathF.Round(of[i * 3 + c]), 0, 255);
            picture[i * 4 + 3] = 255;
        }
        return picture;
    }

    /// <summary>The part of an ink that is drawn at all; null when none is.</summary>
    internal static (int Left, int Top, int Right, int Bottom)? Drawn(byte[] ink, int width, int height)
    {
        const int white = 242;
        var (left, top, right, bottom) = (width, height, 0, 0);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var at = (y * width + x) * 4;
                if (ink[at] >= white && ink[at + 1] >= white && ink[at + 2] >= white) continue;
                (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
            }
        return right > left ? (left, top, right, bottom) : null;
    }

    // The ink multiplied onto the paper, in the middle: each pixel is the mean of what lies under it, or between its neighbours where the drawing becomes larger.
    private static void Lay(float[] of, int width, int height, byte[] ink, int inkWidth, int left, int top, int wide, int high, double k)
    {
        var (w, h) = (Math.Max(1, (int)Math.Round(wide * k)), Math.Max(1, (int)Math.Round(high * k)));
        var (x0, y0) = ((width - w) / 2, (height - h) / 2);
        Span<double> sum = stackalloc double[3];
        for (var y = Math.Max(0, -y0); y < h && y + y0 < height; y++)
            for (var x = Math.Max(0, -x0); x < w && x + x0 < width; x++)
            {
                sum.Clear();
                var all = 0d;
                var (u0, u1, v0, v1) = ((double)x * wide / w, (x + 1d) * wide / w, (double)y * high / h, (y + 1d) * high / h);
                if (u1 - u0 < 1) { var middle = (u0 + u1) / 2; (u0, u1) = (middle - .5, middle + .5); }
                if (v1 - v0 < 1) { var middle = (v0 + v1) / 2; (v0, v1) = (middle - .5, middle + .5); }
                for (var v = (int)Math.Floor(v0); v < v1; v++)
                    for (var u = (int)Math.Floor(u0); u < u1; u++)
                    {
                        var share = (Math.Min(u1, u + 1) - Math.Max(u0, u)) * (Math.Min(v1, v + 1) - Math.Max(v0, v));
                        if (share <= 0) continue;
                        var at = ((Math.Clamp(v, 0, high - 1) + top) * inkWidth + Math.Clamp(u, 0, wide - 1) + left) * 4;
                        for (var c = 0; c < 3; c++) sum[c] += ink[at + c] * share;
                        all += share;
                    }
                for (var c = 0; c < 3; c++) of[((y + y0) * width + x + x0) * 3 + c] *= (float)(sum[c] / all / 255);
            }
    }

    // Squares that leave as much over on both sides; their lines lie on whole pixels.
    private static void Rule(float[] of, int width, int height, double pitch, double scale)
    {
        var (step, line, dice) = ((int)Math.Round(pitch), Math.Max(1, (int)Math.Round(1.1 * scale)), new Dice(7));
        if (width < 8 || height < 8 || step < 4) return;
        foreach (var upright in (bool[])[true, false])
        {
            var (along, across) = upright ? (height, width) : (width, height);
            var count = across / step;
            if (across - count * step < 12) count--;
            var (from, slow) = ((across - count * step) / 2, Wave * line);
            for (var i = 0; i <= count; i++)
            {
                var (a, b, q) = (dice.Next(), dice.Next(), 0d);
                for (var t = 0; t < along; t += 2, q += 2)
                {
                    if (q >= slow) (q, a, b) = (0, b, dice.Next());
                    var strong = (float)(Least + (Full - Least) * ((a + (b - a) * q / slow) * .7 + dice.Next() * .3));
                    for (var s = t; s < Math.Min(along, t + 2); s++)
                        for (var l = 0; l < line; l++)
                        {
                            var at = from + i * step + l;
                            if (at < 0 || at >= across) continue;
                            var pixel = (upright ? s * width + at : at * width + s) * 3;
                            for (var c = 0; c < 3; c++) of[pixel + c] *= 1 - (1 - RulingInk[c]) * strong;
                        }
                }
            }
        }
    }

    // Rough paper: short fibres, dark and light, and an edge that is a little darker.
    private static float[] Paper()
    {
        var (sheet, dice) = (new float[SheetWidth * SheetHeight * 3], new Dice(19));
        for (var i = 0; i < SheetWidth * SheetHeight; i++) (sheet[i * 3], sheet[i * 3 + 1], sheet[i * 3 + 2]) = (0xcd, 0xbb, 0x95);
        void Blend(int x, int y, (float R, float G, float B) ink, double part)
        {
            if (x < 0 || y < 0 || x >= SheetWidth || y >= SheetHeight || part <= 0) return;
            var (at, a) = ((y * SheetWidth + x) * 3, (float)part);
            (sheet[at], sheet[at + 1], sheet[at + 2]) = (sheet[at] + (ink.R - sheet[at]) * a, sheet[at + 1] + (ink.G - sheet[at + 1]) * a, sheet[at + 2] + (ink.B - sheet[at + 2]) * a);
        }
        for (var i = 0; i < Fibres; i++)
        {
            var (x, y, turn, length, dark) = (dice.Next() * SheetWidth, dice.Next() * SheetHeight, dice.Next() * 7, 3 + dice.Next() * 13, dice.Next() < .5);
            var half = (.6 + dice.Next()) / 2;
            var (dx, dy) = (length * Math.Cos(turn), length * Math.Sin(turn) * .5);
            for (var py = (int)(Math.Min(y, y + dy) - 2); py <= Math.Max(y, y + dy) + 2; py++)
                for (var px = (int)(Math.Min(x, x + dx) - 2); px <= Math.Max(x, x + dx) + 2; px++)
                {
                    var (cx, cy) = (px + .5 - x, py + .5 - y);
                    var t = Math.Clamp((cx * dx + cy * dy) / (dx * dx + dy * dy), 0, 1);
                    Blend(px, py, dark ? (84, 58, 26) : (255, 246, 220), Math.Clamp(half + .5 - Math.Sqrt(Math.Pow(cx - t * dx, 2) + Math.Pow(cy - t * dy, 2)), 0, Math.Min(1, 2 * half)) * (dark ? .075 : .1));
                }
        }
        for (var i = 0; i < Rims; i++)
            for (var y = 0; y < SheetHeight; y++)
                for (var x = 0; x < SheetWidth; x++)
                    if (Math.Min(Math.Min(x, SheetWidth - 1 - x), Math.Min(y, SheetHeight - 1 - y)) <= i) Blend(x, y, (70, 42, 14), .0045 * (Rims - i));
        return sheet;
    }

    private static void Sample(float[] from, int width, int height, double x, double y, Span<float> into)
    {
        (x, y) = (Math.Clamp(x, 0, width - 1), Math.Clamp(y, 0, height - 1));
        var (x0, y0) = (Math.Min((int)x, width - 2), Math.Min((int)y, height - 2));
        var (fx, fy, at) = ((float)(x - x0), (float)(y - y0), (y0 * width + x0) * 3);
        for (var c = 0; c < 3; c++)
            into[c] = (from[at + c] * (1 - fx) + from[at + 3 + c] * fx) * (1 - fy) + (from[at + width * 3 + c] * (1 - fx) + from[at + width * 3 + 3 + c] * fx) * fy;
    }
}
