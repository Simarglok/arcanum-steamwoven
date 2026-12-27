namespace Arcanum.Presentation.Steamwoven;

/// <summary>
/// The ink of a schematic record's opaque picture, for a record the kit has no picture of: the drawing alone, as the multiply layer the kit's records are (white where nothing is drawn), so the kit's one sheet and ruling show round it. The original painted every record on
/// one bare sheet, and that sheet is an art of its own (<see cref="BareSheetArt"/>): what an original record is darker than it, is the drawing. A redraw of the HD pack has a paper of its own, read from the picture where the original draws nothing; its rim, stains and ruling
/// are no part of the drawing, because the original's lies elsewhere. Godot-free. (ARC-UI-5953)
/// </summary>
public static class SchematicRecordInk
{
    /// <summary>The bare sheet the original painted every record on: art 562, the record without a drawing.</summary>
    public const int BareSheetArt = 562;

    /// <summary>The record's size in original units, in which the drawing is found.</summary>
    private const int Width = 295, Height = 225, Count = Width * Height;

    /// <summary>The ruling inside a record (TRD "Schematic record constructor"): the first line of each direction, the pitch, and how far a line may lie from its place, units: the original's and a redraw's.</summary>
    private const int LineX = 19, LineY = 4, Pitch = 32, OwnReach = 1, LineReach = 2;

    /// <summary>The original: a place under this share of the bare sheet's light is drawn, in a piece of at least so many units squared.</summary>
    private const float OwnDrawn = 0.95f;
    private const int Least = 20;

    /// <summary>A redraw: paper is lighter than the first share of the picture's middle light; a place is drawn under the second share of the paper's light this near to the original's drawing, and under the third as far as a redraw may reach over it.</summary>
    private const float PaperLight = 0.85f, Drawn = 0.90f, Firm = 0.75f;
    private const int Near = 3, Far = 16, Inside = 4;

    /// <summary>The ink of a redraw fades in between these two shares of the paper's light, so the paper's own grain leaves no trace.</summary>
    private const float InkFrom = 0.99f, InkFull = 0.89f;

    /// <summary>The box blur's half width, units: three passes stand for a Gaussian of 12 units.</summary>
    private const int Soft = 11;

    /// <summary>
    /// The ink of <paramref name="rgba"/> (<paramref name="width"/> x <paramref name="height"/>, straight, opaque) at its own size: the record's <paramref name="original"/> itself or a larger redraw of it. <paramref name="original"/> and
    /// <paramref name="bare"/> (<see cref="BareSheetArt"/>) are the original's pixels, 295 x 225; null when a picture has another size.
    /// </summary>
    public static byte[]? Of(ReadOnlySpan<byte> rgba, int width, int height, ReadOnlySpan<byte> original, ReadOnlySpan<byte> bare)
    {
        if (width < Width || height < Height || rgba.Length != width * height * 4 || original.Length != Count * 4 || bare.Length != Count * 4) return null;
        var own = OwnInk(original, bare);
        var solid = OwnDrawing(own);
        var body = Filled(solid);
        return width == Width && height == Height ? Original(own, body) : Redraw(rgba, width, height, solid, body);
    }

    /// <summary>The original's three channels as shares of the bare sheet's. On the ruling's lines, where the sheet has no light to compare with, what stands on the two sides goes straight across.</summary>
    private static float[][] OwnInk(ReadOnlySpan<byte> original, ReadOnlySpan<byte> bare)
    {
        float[][] ink = [new float[Count], new float[Count], new float[Count]];
        for (var i = 0; i < Count; i++)
            for (var k = 0; k < 3; k++) ink[k][i] = Math.Min(1f, original[i * 4 + k] / (float)Math.Max(bare[i * 4 + k], (byte)1));
        foreach (var channel in ink) AcrossRuling(channel);
        return ink;
    }

    // The original's drawing, open where it leaves the sheet bare.
    private static bool[] OwnDrawing(float[][] ink)
    {
        var light = Boxed(Boxed(Light(ink), 1, Width, 1, Height, Width), 1, Height, Width, Width, 1);
        var dark = new bool[Count];
        for (var i = 0; i < Count; i++) dark[i] = light[i] < OwnDrawn;
        return Grown(Pieces(dark, piece => piece.Count >= Least), 1);
    }

    private static byte[] Original(float[][] own, bool[] body)
    {
        var (share, ink) = (Edged(body), new byte[Count * 4]);
        for (var i = 0; i < Count; i++)
        {
            for (var k = 0; k < 3; k++) ink[i * 4 + k] = (byte)MathF.Round(255 * (1 - (1 - own[k][i]) * share[i]));
            ink[i * 4 + 3] = 255;
        }
        return ink;
    }

    private static byte[] Redraw(ReadOnlySpan<byte> rgba, int width, int height, bool[] solid, bool[] body)
    {
        var small = Reduced(rgba, width, height);
        var (light, near) = (Light(small), Grown(body, Near));
        var paper = Paper(small, light, near);
        var share = RedrawDrawing(small, light, paper, solid, body, near, out var line);
        var ink = new byte[rgba.Length];
        var (stepX, stepY) = ((float)Width / width, (float)Height / height);
        Span<float> of = stackalloc float[3];
        for (var y = 0; y < height; y++)
        {
            var (y0, y1, fy) = Between((y + 0.5f) * stepY - 0.5f, Height);
            for (var x = 0; x < width; x++)
            {
                var at = (y * width + x) * 4;
                ink[at] = ink[at + 1] = ink[at + 2] = ink[at + 3] = 255;
                var (x0, x1, fx) = Between((x + 0.5f) * stepX - 0.5f, Width);
                int a = y0 * Width + x0, b = y0 * Width + x1, c = y1 * Width + x0, d = y1 * Width + x1;
                float wa = (1 - fx) * (1 - fy), wb = fx * (1 - fy), wc = (1 - fx) * fy, wd = fx * fy;
                var drawn = share[a] * wa + share[b] * wb + share[c] * wc + share[d] * wd;
                if (drawn <= 0f) continue;
                for (var k = 0; k < 3; k++) of[k] = Math.Min(1f, rgba[at + k] / (paper[k][a] * wa + paper[k][b] * wb + paper[k][c] * wc + paper[k][d] * wd));
                if (line[(int)((y + 0.5f) * stepY) * Width + (int)((x + 0.5f) * stepX)]) drawn *= Math.Clamp(((OfRuling(of[0], of[1]) ? 0.72f : 0.88f) - of[0]) / 0.12f, 0f, 1f);
                var fade = Math.Clamp((InkFrom - Luma(of[0], of[1], of[2])) / (InkFrom - InkFull), 0f, 1f);
                drawn *= fade * fade * (3 - 2 * fade);
                for (var k = 0; k < 3; k++) ink[at + k] = (byte)MathF.Round(255 * (1 - (1 - of[k]) * drawn));
            }
        }
        return ink;
    }

    private static float Luma(float r, float g, float b) => 0.299f * r + 0.587f * g + 0.114f * b;

    private static float[] Light(float[][] channels)
    {
        var light = new float[Count];
        for (var i = 0; i < Count; i++) light[i] = Luma(channels[0][i], channels[1][i], channels[2][i]);
        return light;
    }

    private static (int First, int Second, float Share) Between(float at, int length)
    {
        at = Math.Clamp(at, 0, length - 1);
        var first = Math.Min((int)at, length - 2);
        return (first, first + 1, at - first);
    }

    /// <summary>The picture's three channels at one value a unit, each the mean of the pixels whose middle lies in it.</summary>
    private static float[][] Reduced(ReadOnlySpan<byte> rgba, int width, int height)
    {
        float[][] sums = [new float[Count], new float[Count], new float[Count]];
        var counts = new int[Count];
        for (var y = 0; y < height; y++)
        {
            var row = (int)((y + 0.5f) * Height / height) * Width;
            for (var x = 0; x < width; x++)
            {
                var (at, unit) = ((y * width + x) * 4, row + (int)((x + 0.5f) * Width / width));
                for (var k = 0; k < 3; k++) sums[k][unit] += rgba[at + k];
                counts[unit]++;
            }
        }
        foreach (var channel in sums)
            for (var i = 0; i < Count; i++) channel[i] /= counts[i];
        return sums;
    }

    /// <summary>The redraw's paper at every unit: the mean of the bare places round it, and where a drawing leaves few of them the whole picture's paper.</summary>
    private static float[][] Paper(float[][] small, float[] light, bool[] near)
    {
        var least = PaperLight * Middle(light, near);
        var (weight, whole, paper) = (new float[Count], new float[3], new float[3][]);
        for (var i = 0; i < Count; i++) weight[i] = !near[i] && light[i] > least ? 1f : 0f;
        for (var k = 0; k < 3; k++)
        {
            whole[k] = Math.Max(1f, Middle(small[k], near));
            var sum = new float[Count];
            for (var i = 0; i < Count; i++) sum[i] = weight[i] * small[k][i];
            paper[k] = Blurred(sum, Soft);
        }
        weight = Blurred(weight, Soft);
        for (var i = 0; i < Count; i++)
        {
            var own = Math.Clamp(weight[i] / 0.3f, 0f, 1f);
            for (var k = 0; k < 3; k++) paper[k][i] = Math.Max(1f, paper[k][i] / Math.Max(weight[i], 1e-3f) * own + whole[k] * (1 - own));
        }
        return paper;
    }

    // The middle value of the places outside a drawing; of all of them when it leaves none.
    private static float Middle(float[] values, bool[] drawing)
    {
        var most = new List<float>(Count);
        for (var i = 0; i < Count; i++) if (!drawing[i]) most.Add(values[i]);
        if (most.Count == 0) most.AddRange(values);
        most.Sort();
        return most[most.Count / 2];
    }

    /// <summary>
    /// How much of each unit belongs to the redraw's drawing, 0 to 1 with a soft edge, and where one of the redraw's own ruling lines may run beside the drawing (<paramref name="line"/>). The ruling is orange ink: it leaves the paper's red as light as it was, and a drawing
    /// darkens it, so on the lines the red says what is drawn.
    /// </summary>
    private static float[] RedrawDrawing(float[][] small, float[] light, float[][] paper, bool[] solid, bool[] body, bool[] near, out bool[] line)
    {
        var (share, dark, far) = (new float[Count], new bool[Count], Grown(body, Far));
        line = new bool[Count];
        for (var i = 0; i < Count; i++)
        {
            var (y, x) = Math.DivRem(i, Width);
            line[i] = OnLine(x, LineX) || OnLine(y, LineY);
            share[i] = light[i] / Luma(paper[0][i], paper[1][i], paper[2][i]);
            if (!line[i]) continue;
            var (red, green) = (small[0][i] / paper[0][i], small[1][i] / paper[1][i]);
            share[i] = OfRuling(red, green) && red > 0.6f ? 1f : Math.Max(red, share[i]);
        }
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var (up, left) = (Math.Max(y - 1, 0) * Width, Math.Max(x - 1, 0));
                var i = y * Width + x;
                var calm = (share[i] + share[up + x] + share[y * Width + left] + share[up + left]) / 4;
                dark[i] = (near[i] && calm < Drawn) || (far[i] && calm < Firm);
            }
        dark = Pieces(dark, piece => piece.Exists(at => body[at]));
        // Well inside a drawing the lines stay: a light metal there is no paper.
        var whole = new bool[Count];
        for (var i = 0; i < Count; i++) whole[i] = dark[i] || solid[i];
        whole = Shrunk(Shrunk(Grown(whole, 2), 2), Inside);
        for (var i = 0; i < Count; i++) line[i] &= !whole[i];
        dark = Shrunk(Grown(dark, 2), 2);
        // A light place inside a drawing is the drawing's where the original's drawing holds it too: between a bow and its string lies paper.
        var held = Filled(dark);
        for (var i = 0; i < Count; i++) held[i] = dark[i] || (held[i] && body[i]);
        return Edged(held);
    }

    // The darker lines of the ruling are a full orange red.
    private static bool OfRuling(float red, float green) => green < 0.6f * red;

    private static bool OnLine(int at, int first) => (at - first + LineReach + Pitch) % Pitch <= 2 * LineReach;

    private static void AcrossRuling(float[] share)
    {
        for (var line = LineX; line < Width + OwnReach; line += Pitch) Across(share, line, Width, 1, Height, Width);
        for (var line = LineY; line < Height + OwnReach; line += Pitch) Across(share, line, Height, Width, Width, 1);
    }

    // A ruling line lets what stands on its two sides through: from side to side of the line's reach.
    private static void Across(float[] share, int line, int length, int step, int lines, int next)
    {
        var (low, high) = (line - OwnReach - 1, line + OwnReach + 1);
        for (var n = 0; n < lines; n++)
        {
            var start = n * next;
            var after = share[start + Math.Min(high, length - 1) * step];
            var before = low >= 0 ? share[start + low * step] : after;
            if (high >= length) after = before;
            for (var at = Math.Max(low + 1, 0); at < Math.Min(high, length); at++)
            {
                var t = (float)(at - low) / (high - low);
                share[start + at * step] = before * (1 - t) + after * t;
            }
        }
    }

    // The connected pieces that `keep` takes.
    private static bool[] Pieces(bool[] dark, Predicate<List<int>> keep)
    {
        var (kept, seen, piece) = (new bool[Count], new bool[Count], new List<int>());
        for (var first = 0; first < Count; first++)
        {
            if (!dark[first] || seen[first]) continue;
            piece.Clear(); piece.Add(first); seen[first] = true;
            for (var n = 0; n < piece.Count; n++)
            {
                var (y, x) = Math.DivRem(piece[n], Width);
                for (var dy = Math.Max(y - 1, 0); dy <= Math.Min(y + 1, Height - 1); dy++)
                    for (var dx = Math.Max(x - 1, 0); dx <= Math.Min(x + 1, Width - 1); dx++)
                        if (dy * Width + dx is var beside && dark[beside] && !seen[beside]) { seen[beside] = true; piece.Add(beside); }
            }
            if (keep(piece)) foreach (var at in piece) kept[at] = true;
        }
        return kept;
    }

    // A unit more on every side, with a soft edge.
    private static float[] Edged(bool[] body)
    {
        var (share, grown) = (new float[Count], Grown(body, 1));
        for (var i = 0; i < Count; i++) share[i] = grown[i] ? 1f : 0f;
        return Blurred(share, 1, passes: 2);
    }

    // Every place with one of the body within `reach` units along both directions.
    private static bool[] Grown(bool[] body, int reach) => Spread(body, reach, true);

    private static bool[] Shrunk(bool[] body, int reach) => Spread(body, reach, false);

    private static bool[] Spread(bool[] body, int reach, bool to)
    {
        var share = new float[Count];
        for (var i = 0; i < Count; i++) share[i] = body[i] == to ? 1f : 0f;
        share = Boxed(share, reach, Width, 1, Height, Width);
        for (var i = 0; i < Count; i++) share[i] = share[i] > 0f ? 1f : 0f;        // whole numbers, so the running sum stays exact
        share = Boxed(share, reach, Height, Width, Width, 1);
        var next = new bool[Count];
        for (var i = 0; i < Count; i++) next[i] = share[i] > 0f == to;
        return next;
    }

    // What the drawing encloses belongs to it: everything the picture's edge does not reach.
    private static bool[] Filled(bool[] body)
    {
        var (outside, open) = (new bool[Count], new Stack<int>());
        void Reach(int at) { if (!body[at] && !outside[at]) { outside[at] = true; open.Push(at); } }
        for (var x = 0; x < Width; x++) { Reach(x); Reach(Count - 1 - x); }
        for (var y = 0; y < Height; y++) { Reach(y * Width); Reach(y * Width + Width - 1); }
        while (open.TryPop(out var at))
        {
            var (y, x) = Math.DivRem(at, Width);
            if (x > 0) Reach(at - 1);
            if (x < Width - 1) Reach(at + 1);
            if (y > 0) Reach(at - Width);
            if (y < Height - 1) Reach(at + Width);
        }
        var filled = new bool[Count];
        for (var i = 0; i < Count; i++) filled[i] = !outside[i];
        return filled;
    }

    private static float[] Blurred(float[] values, int reach, int passes = 3)
    {
        for (var pass = 0; pass < passes; pass++) values = Boxed(Boxed(values, reach, Width, 1, Height, Width), reach, Height, Width, Width, 1);
        return values;
    }

    // The mean over `reach` units to each side along one direction, the edge's value going on outside.
    private static float[] Boxed(float[] values, int reach, int length, int step, int lines, int next)
    {
        var mean = new float[Count];
        for (var n = 0; n < lines; n++)
        {
            var start = n * next;
            float At(int at) => values[start + Math.Clamp(at, 0, length - 1) * step];
            var sum = 0f;
            for (var at = -reach; at <= reach; at++) sum += At(at);
            for (var at = 0; at < length; at++)
            {
                mean[start + at * step] = sum / (2 * reach + 1);
                sum += At(at + reach + 1) - At(at - reach);
            }
        }
        return mean;
    }
}
