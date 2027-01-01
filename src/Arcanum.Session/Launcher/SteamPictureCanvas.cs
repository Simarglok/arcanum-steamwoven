using System.Numerics;
using Arcanum.Data.Hd;

namespace Arcanum.Session.Launcher;

/// <summary>
/// The four steps the Steam pictures are made with, those of <c>assets/steam-library/compose.py</c>: cut, darken, lay one picture over another, trim. Plain
/// arithmetic on RGBA bytes, so it runs on any worker and needs no engine. (ARC-DEV-7058)
/// </summary>
internal static class SteamPictureCanvas
{
    /// <summary>The colour the ground is darkened towards.</summary>
    private static readonly Vector4 Dark = new(8, 4, 2, 0);

    /// <summary>The part of an opaque picture that starts at (<paramref name="left"/>, <paramref name="top"/>) and is <paramref name="partWidth"/> wide, at the asked size and in its
    /// shape; sharpened a little where it is made larger. What is clear in the source is black.</summary>
    public static HdPngImage Cut(HdPngImage source, double left, double top, double partWidth, int width, int height)
    {
        var pixels = Resample(source, left, top, partWidth, partWidth * height / width, width, height);
        var larger = width / partWidth;
        if (larger > 1) Sharpen(pixels, width, height, 1.2 * larger, .18f, 4);
        return new(width, height, Opaque(pixels));
    }

    /// <summary>Darkens the picture where <paramref name="where"/> says (x and y from 0 to 1, the strength kept between 0 and 1), softly and at most by <paramref name="force"/>.</summary>
    public static void Dim(HdPngImage picture, Func<double, double, double> where, double force)
    {
        var (width, height, rgba) = (picture.Width, picture.Height, picture.Rgba);
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var t = Math.Clamp(where((double)x / width, (double)y / height), 0, 1);
                if (t <= 0) continue;
                var amount = t * t * (3 - 2 * t) * force;
                var at = (y * width + x) * 4;
                for (var c = 0; c < 3; c++) rgba[at + c] = (byte)(rgba[at + c] * (1 - amount) + Dark[c] * amount + .5);
            }
    }

    /// <summary>Lays <paramref name="mark"/>, made <paramref name="width"/> wide, over the opaque picture with its middle at the given pixel.</summary>
    public static void Put(HdPngImage picture, HdPngImage mark, int width, int middleX, int middleY)
    {
        var height = (int)Math.Round((double)mark.Height * width / mark.Width);
        var over = Resample(mark, 0, 0, mark.Width, mark.Height, width, height);
        int left = (int)Math.Round(middleX - width / 2.0), top = (int)Math.Round(middleY - height / 2.0);
        for (var y = Math.Max(0, -top); y < height && top + y < picture.Height; y++)
            for (var x = Math.Max(0, -left); x < width && left + x < picture.Width; x++)
            {
                var pixel = over[y * width + x];
                var rest = 1 - Math.Clamp(pixel.W, 0, 255) / 255;
                var at = ((top + y) * picture.Width + left + x) * 4;
                for (var c = 0; c < 3; c++) picture.Rgba[at + c] = Byte(pixel[c] + picture.Rgba[at + c] * rest);
            }
    }

    /// <summary>The picture without the wholly clear rows and columns around it; the same picture when nothing of it is seen.</summary>
    public static HdPngImage Trim(HdPngImage picture)
    {
        int left = picture.Width, top = picture.Height, right = -1, bottom = -1;
        for (var y = 0; y < picture.Height; y++)
            for (var x = 0; x < picture.Width; x++)
                if (picture.Rgba[(y * picture.Width + x) * 4 + 3] != 0)
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x), Math.Max(bottom, y));
        if (right < 0) return picture;
        var (width, height) = (right - left + 1, bottom - top + 1);
        var rgba = new byte[width * height * 4];
        for (var y = 0; y < height; y++) picture.Rgba.AsSpan(((top + y) * picture.Width + left) * 4, width * 4).CopyTo(rgba.AsSpan(y * width * 4));
        return new(width, height, rgba);
    }

    /// <summary>A box of the picture at another size (Lanczos, three lobes; colours weighted by their opacity), first across, then down.</summary>
    private static Vector4[] Resample(HdPngImage source, double left, double top, double boxWidth, double boxHeight, int width, int height)
    {
        var (across, down) = (Weights(source.Width, left, boxWidth, width), Weights(source.Height, top, boxHeight, height));
        var first = down[0].From;
        var rows = down[^1].From + down[^1].Parts.Length - first;
        var middle = new Vector4[rows * width];
        Parallel.For(0, rows, row =>
        {
            var line = source.Rgba.AsSpan((first + row) * source.Width * 4, source.Width * 4);
            for (var x = 0; x < width; x++)
            {
                var (from, parts) = across[x];
                var sum = Vector4.Zero;
                for (var i = 0; i < parts.Length; i++)
                {
                    var at = (from + i) * 4;
                    float alpha = line[at + 3], share = alpha / 255;
                    sum += new Vector4(line[at] * share, line[at + 1] * share, line[at + 2] * share, alpha) * parts[i];
                }
                middle[row * width + x] = sum;
            }
        });
        var made = new Vector4[width * height];
        Parallel.For(0, height, y =>
        {
            var (from, parts) = down[y];
            var line = made.AsSpan(y * width, width);
            for (var i = 0; i < parts.Length; i++) Add(line, middle.AsSpan((from - first + i) * width, width), parts[i]);
        });
        return made;
    }

    /// <summary>For each pixel of the result the first pixel of the source it is made from and the weight of each from there on.</summary>
    private static (int From, float[] Parts)[] Weights(int size, double start, double length, int result)
    {
        var scale = length / result;
        var wide = Math.Max(1, scale);
        var weights = new (int, float[])[result];
        for (var at = 0; at < result; at++)
        {
            var middle = start + (at + .5) * scale;
            var from = Math.Clamp((int)(middle - 3 * wide + .5), 0, size - 1);
            var to = Math.Clamp((int)(middle + 3 * wide + .5), from + 1, size);
            var parts = new double[to - from];
            for (var i = 0; i < parts.Length; i++) parts[i] = Lanczos((from + i - middle + .5) / wide);
            var sum = parts.Sum();
            weights[at] = (from, [.. parts.Select(part => (float)(part / sum))]);
        }
        return weights;

        static double Lanczos(double x) => x == 0 ? 1 : Math.Abs(x) >= 3 ? 0 : 3 * Math.Sin(Math.PI * x) * Math.Sin(Math.PI * x / 3) / (Math.PI * Math.PI * x * x);
    }

    /// <summary>Adds <paramref name="amount"/> of the difference from a soft copy where that difference is over <paramref name="threshold"/>.</summary>
    private static void Sharpen(Vector4[] pixels, int width, int height, double radius, float amount, float threshold)
    {
        var reach = (int)Math.Ceiling(radius * 3);
        var parts = new float[2 * reach + 1];
        for (var i = -reach; i <= reach; i++) parts[i + reach] = (float)Math.Exp(-i * i / (2 * radius * radius));
        var sum = parts.Sum();
        for (var i = 0; i < parts.Length; i++) parts[i] /= sum;
        var soft = new Vector4[pixels.Length];
        Parallel.For(0, height, y =>
        {
            var line = pixels.AsSpan(y * width, width);
            for (var x = 0; x < width; x++)
            {
                var pixel = Vector4.Zero;
                for (var i = -reach; i <= reach; i++) pixel += line[Math.Clamp(x + i, 0, width - 1)] * parts[i + reach];
                soft[y * width + x] = pixel;
            }
        });
        var sharp = new Vector4[pixels.Length];
        Parallel.For(0, height, y =>
        {
            var line = sharp.AsSpan(y * width, width);
            for (var i = -reach; i <= reach; i++) Add(line, soft.AsSpan(Math.Clamp(y + i, 0, height - 1) * width, width), parts[i + reach]);
            for (var x = 0; x < width; x++)
            {
                var (pixel, away) = (pixels[y * width + x], pixels[y * width + x] - line[x]);
                for (var c = 0; c < 3; c++) if (Math.Abs(away[c]) > threshold) pixel[c] += away[c] * amount;
                line[x] = pixel;
            }
        });
        sharp.CopyTo(pixels, 0);
    }

    private static void Add(Span<Vector4> line, ReadOnlySpan<Vector4> other, float part)
    {
        for (var x = 0; x < line.Length; x++) line[x] += other[x] * part;
    }

    private static byte[] Opaque(Vector4[] pixels)
    {
        var rgba = new byte[pixels.Length * 4];
        for (var i = 0; i < pixels.Length; i++)
        {
            for (var c = 0; c < 3; c++) rgba[i * 4 + c] = Byte(pixels[i][c]);
            rgba[i * 4 + 3] = byte.MaxValue;
        }
        return rgba;
    }

    private static byte Byte(float value) => (byte)Math.Clamp(value + .5f, 0, 255);
}
