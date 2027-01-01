using System.Numerics;

namespace Arcanum.Presentation.Pad;

/// <summary>Brings the picture of a part to the size of the screen: in linear light and with the transparency taken in, so that no dark seam and no halo comes, by the filter of Lanczos.</summary>
public static class PadPartSize
{
    private static readonly float[] Linear = [.. Enumerable.Range(0, 256).Select(value => value / 255d).Select(part => (float)(part <= .04045 ? part / 12.92 : Math.Pow((part + .055) / 1.055, 2.4)))];
    private static readonly byte[] Shown = [.. Enumerable.Range(0, 65536).Select(value => value / 65535d).Select(part => (byte)Math.Round(255 * (part <= .0031308 ? 12.92 * part : 1.055 * Math.Pow(part, 1 / 2.4) - .055)))];

    /// <param name="rgba">Four bytes a pixel, the transparency not taken in.</param>
    public static byte[] Brought(byte[] rgba, int width, int height, int wide, int high)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        if (width <= 0 || height <= 0 || wide <= 0 || high <= 0 || rgba.Length != 4L * width * height) throw new ArgumentException("the picture has another size than it says", nameof(rgba));
        if (width == wide && height == high) return [.. rgba];
        // A part of a few pixels would ring.
        var soft = Math.Min(wide, high) <= 8;
        var (across, down) = (Weights(width, wide, soft), Weights(height, high, soft));
        var rows = new Vector4[wide * height];
        Parallel.For(0, height, y =>
        {
            var line = new Vector4[width];
            for (int x = 0, at = y * width * 4; x < width; x++, at += 4)
            {
                var alpha = rgba[at + 3] / 255f;
                line[x] = new(Linear[rgba[at]] * alpha, Linear[rgba[at + 1]] * alpha, Linear[rgba[at + 2]] * alpha, alpha);
            }
            for (var x = 0; x < wide; x++)
            {
                var ((from, weights), sum) = (across[x], Vector4.Zero);
                for (var i = 0; i < weights.Length; i++) sum += line[from + i] * weights[i];
                rows[y * wide + x] = sum;
            }
        });
        var made = new byte[4 * wide * high];
        Parallel.For(0, high, y =>
        {
            var (from, weights) = down[y];
            var line = new Vector4[wide];
            for (var i = 0; i < weights.Length; i++)
            {
                for (int x = 0, at = (from + i) * wide; x < wide; x++, at++) line[x] += rows[at] * weights[i];
            }
            for (int x = 0, at = y * wide * 4; x < wide; x++, at += 4)
            {
                var alpha = Math.Clamp(line[x].W, 0, 1);
                if (alpha <= .002f) continue;
                var colour = Vector4.Clamp(line[x] / alpha, Vector4.Zero, Vector4.One) * 65535;
                (made[at], made[at + 1], made[at + 2], made[at + 3]) = (Shown[(int)colour.X], Shown[(int)colour.Y], Shown[(int)colour.Z], (byte)(alpha * 255 + .5f));
            }
        });
        return made;
    }

    /// <summary>A grey part in the colour of its value: the dark of it is the dark of the colour, and only the brightest light goes to white.</summary>
    public static byte[] Tinted(byte[] rgba, PadColour tint)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        byte Part(byte grey, byte of)
        {
            var shade = grey / 255d;
            return (byte)Math.Round(Math.Clamp(shade < .8 ? shade / .8 * of : of + (255 - of) * (shade - .8) / .2 * .8, 0, 255));
        }
        var made = new byte[rgba.Length];
        for (var at = 0; at + 3 < rgba.Length; at += 4) (made[at], made[at + 1], made[at + 2], made[at + 3]) = (Part(rgba[at], tint.R), Part(rgba[at + 1], tint.G), Part(rgba[at + 2], tint.B), rgba[at + 3]);
        return made;
    }

    private static (int From, float[] Weights)[] Weights(int size, int wanted, bool soft)
    {
        var ratio = (double)size / wanted;
        var (wider, reach) = (Math.Max(1, ratio), soft ? .5 : 3);
        static double Wave(double x) => x == 0 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);
        var all = new (int, float[])[wanted];
        for (var i = 0; i < wanted; i++)
        {
            var middle = (i + .5) * ratio;
            var (from, until) = (Math.Max(0, (int)(middle - reach * wider + .5)), Math.Min(size, (int)(middle + reach * wider + .5)));
            if (until <= from) (from, until) = (Math.Min(size - 1, (int)middle), Math.Min(size - 1, (int)middle) + 1);
            var weights = new double[until - from];
            for (var at = from; at < until; at++)
            {
                var away = (at + .5 - middle) / wider;
                weights[at - from] = soft ? 1 : Math.Abs(away) >= reach ? 0 : Wave(away) * Wave(away / reach);
            }
            var sum = weights.Sum();
            all[i] = (from, [.. weights.Select(weight => (float)(weight / sum))]);
        }
        return all;
    }
}
