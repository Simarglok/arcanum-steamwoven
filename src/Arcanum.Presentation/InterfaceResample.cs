namespace Arcanum.Presentation;

/// <summary>
/// ARC-RENDER-3002, ARC-UI-148: the pixel size of an interface frame at a device scale and the area (box) filter that resamples a pack frame to it. Godot-free.
/// ARC-UI-3143: what stays of the retired generated chrome renderer; a frame is the pack's redraw (or the Legacy art) at the device scale, never painted.
/// </summary>
public static class InterfaceResample
{
    /// <summary>The largest device scale a frame is resampled to (an 8K screen at 800 × 600 units fits 7).</summary>
    public const int MaxScale = 8;

    /// <summary>The pixel size of a frame of <paramref name="width"/> × <paramref name="height"/> Legacy pixels at <paramref name="scale"/>
    /// (each edge is <c>round(size × scale)</c>, so a whole scale gives exactly size × scale).</summary>
    public static (int Width, int Height) PixelSize(int width, int height, double scale) =>
        ((int)Math.Round(width * scale, MidpointRounding.AwayFromZero), (int)Math.Round(height * scale, MidpointRounding.AwayFromZero));

    /// <summary>Where a copy of <paramref name="pixels"/> pixels goes on one axis so that each of its pixels fills one device pixel: the picture's start is rounded to a whole pixel, half a pixel at most.
    /// <paramref name="at"/> and <paramref name="length"/> are the drawn part on the device, <paramref name="from"/> and <paramref name="span"/> the same part in the original's
    /// <paramref name="units"/>. The first device pixel, the copy's first pixel and their count; null when the picture is drawn at another size than the copy's, or nothing of it is left.</summary>
    public static (int At, int From, int Count)? WholePixels(double at, double length, double from, double span, int units, int pixels)
    {
        if (units < 1 || pixels < 1 || !(span > 0) || !(length > 0)) return null;
        var unit = length / span;
        if (Math.Abs(unit * units - pixels) > 1) return null;
        int first = Math.Clamp((int)Math.Round(from * pixels / units), 0, pixels), last = Math.Clamp((int)Math.Round((from + span) * pixels / units), 0, pixels);
        return last > first ? ((int)Math.Round(at - from * unit, MidpointRounding.AwayFromZero) + first, first, last - first) : null;
    }

    /// <summary>The pixels of a copy of <paramref name="pixels"/> pixels that show a part of one axis of a frame of <paramref name="units"/>: each axis by itself, because the copy's width and height are rounded to
    /// whole pixels by themselves (<see cref="PixelSize"/>).</summary>
    public static (double From, double Span) CopyPart(double from, double span, int units, int pixels) => (from * pixels / Math.Max(1, units), span * pixels / Math.Max(1, units));

    /// <summary>The area (box) filter for a frame that keeps its transparency: the alpha of a target pixel is the area average of the source alphas
    /// (straight alpha, rounded) and its colour is weighted by alpha, so a transparent texel adds no colour and an edge does not grow a dark or light halo.
    /// <paramref name="source"/> is RGBA of <paramref name="sourceWidth"/> × <paramref name="sourceHeight"/> (e.g. the pack's 4× redraw); a source of the target's
    /// size is copied as it is.</summary>
    public static byte[] ResampleStraight(ReadOnlySpan<byte> source, int sourceWidth, int sourceHeight, int targetWidth, int targetHeight)
    {
        if (sourceWidth < 1 || sourceHeight < 1 || targetWidth < 1 || targetHeight < 1) throw new ArgumentOutOfRangeException(nameof(sourceWidth));
        if (source.Length != sourceWidth * sourceHeight * 4) throw new ArgumentException("source RGBA size", nameof(source));
        if (sourceWidth == targetWidth && sourceHeight == targetHeight) return source.ToArray();
        double fx = (double)sourceWidth / targetWidth, fy = (double)sourceHeight / targetHeight;
        var (across, down) = (new (double, double)[targetWidth], new (double, double)[targetHeight]);
        for (var x = 0; x < targetWidth; x++) across[x] = (x * fx, x * fx + fx);
        for (var y = 0; y < targetHeight; y++) down[y] = (y * fy, y * fy + fy);
        return Average(source, sourceWidth, sourceHeight, across, down);
    }

    /// <summary>How many steps a device pixel is divided into for the place a copy is made for (<see cref="ResamplePlaced"/>).</summary>
    public const int PlaceSteps = 16;

    /// <summary>The device pixels a part of a frame's axis is drawn on: those whose middle lies in it, as the video card chooses them. <paramref name="at"/> is the frame's start, <paramref name="from"/> and
    /// <paramref name="to"/> the part in the original's units, so parts that meet in the frame meet on the device.</summary>
    public static (int First, int End) PlacedPixels(double at, double from, double to, double scale)
    {
        // The small number keeps an end that falls on the middle of a pixel from going either way by a rounding error.
        int Edge(double unit) => (int)Math.Ceiling(at + unit * scale - 0.5 - 1e-4);
        return (Edge(from), Edge(to));
    }

    /// <summary>The frame as the device pixels it touches show it when it starts <paramref name="stepX"/> and <paramref name="stepY"/> (<see cref="PlaceSteps"/>) inside a device pixel: each pixel is the area average of what
    /// lies under it, so the picture keeps its place and is filtered once; the first pixel of the copy is the one the frame starts in. <paramref name="width"/> and <paramref name="height"/> are the original's size, <paramref name="source"/> its redraw.</summary>
    public static (byte[] Rgba, int Width, int Height) ResamplePlaced(ReadOnlySpan<byte> source, int sourceWidth, int sourceHeight, int width, int height, double scale, int stepX, int stepY)
    {
        if (sourceWidth < 1 || sourceHeight < 1 || width < 1 || height < 1 || !double.IsFinite(scale) || scale <= 0 || scale > MaxScale) throw new ArgumentOutOfRangeException(nameof(scale));
        if (stepX is < 0 or >= PlaceSteps || stepY is < 0 or >= PlaceSteps) throw new ArgumentOutOfRangeException(nameof(stepX));
        if (source.Length != sourceWidth * sourceHeight * 4) throw new ArgumentException("source RGBA size", nameof(source));
        (double, double)[] Spans(int step, int units, int pixels)
        {
            var ratio = pixels / (units * scale);
            var spans = new (double, double)[Math.Max(1, (int)Math.Ceiling((double)step / PlaceSteps + units * scale - 1e-4))];
            for (var i = 0; i < spans.Length; i++)
            {
                var at = (i - (double)step / PlaceSteps) * ratio;
                spans[i] = (Math.Max(0, at), Math.Min(pixels, at + ratio));
            }
            return spans;
        }
        var (across, down) = (Spans(stepX, width, sourceWidth), Spans(stepY, height, sourceHeight));
        return (Average(source, sourceWidth, sourceHeight, across, down), across.Length, down.Length);
    }

    // The area average of the source under each target pixel, given as its span on both axes.
    private static byte[] Average(ReadOnlySpan<byte> source, int sourceWidth, int sourceHeight, (double From, double To)[] across, (double From, double To)[] down)
    {
        int targetWidth = across.Length, targetHeight = down.Length;
        var output = new byte[targetWidth * targetHeight * 4];
        for (var ty = 0; ty < targetHeight; ty++)
        {
            var (y0, y1) = down[ty];
            int sy0 = (int)y0, sy1 = Math.Min(sourceHeight - 1, (int)Math.Ceiling(y1) - 1);
            for (var tx = 0; tx < targetWidth; tx++)
            {
                var (x0, x1) = across[tx];
                int sx0 = (int)x0, sx1 = Math.Min(sourceWidth - 1, (int)Math.Ceiling(x1) - 1);
                double r = 0, g = 0, b = 0, weight = 0, rawR = 0, rawG = 0, rawB = 0, area = 0;
                for (var sy = sy0; sy <= sy1; sy++)
                {
                    var wy = Math.Min(sy + 1, y1) - Math.Max(sy, y0);
                    for (var sx = sx0; sx <= sx1; sx++)
                    {
                        var w = wy * (Math.Min(sx + 1, x1) - Math.Max(sx, x0));
                        var i = (sy * sourceWidth + sx) * 4;
                        var aw = w * source[i + 3];
                        r += aw * source[i]; g += aw * source[i + 1]; b += aw * source[i + 2]; weight += aw;
                        rawR += w * source[i]; rawG += w * source[i + 1]; rawB += w * source[i + 2]; area += w;
                    }
                }
                var o = (ty * targetWidth + tx) * 4;
                // A fully transparent area keeps its own colour (the texel under a hole is never shown, but stays defined).
                if (weight > 0) { output[o] = (byte)Math.Round(r / weight); output[o + 1] = (byte)Math.Round(g / weight); output[o + 2] = (byte)Math.Round(b / weight); }
                else { output[o] = (byte)Math.Round(rawR / area); output[o + 1] = (byte)Math.Round(rawG / area); output[o + 2] = (byte)Math.Round(rawB / area); }
                output[o + 3] = (byte)Math.Round(weight / area);
            }
        }
        return output;
    }
}
