namespace Arcanum.Presentation.Steamwoven;

/// <summary>
/// The ink of a schematic record's opaque picture, for a record the kit has no picture of: the drawing alone, as the multiply layer the kit's records are (white where nothing is drawn). The picture's own paper, its light rim and its ruling are left out,
/// so the kit's one sheet and ruling show round the drawing. The paper's colour is read from the picture itself; what is darker than the paper and no ruling, edge or corner stain of the sheet is the drawing. Godot-free. (ARC-UI-5953)
/// </summary>
public static class SchematicRecordInk
{
    /// <summary>The record's size in original units, in which the drawing is found.</summary>
    private const int Width = 295, Height = 225, Count = Width * Height;

    /// <summary>The ruling inside a record (TRD "Schematic record constructor"): the first line of each direction, the pitch, and how far a redrawn line may lie from its place, units.</summary>
    private const int LineX = 19, LineY = 4, Pitch = 32, LineReach = 2;

    /// <summary>Shares of the paper's light: below the first a place may be paper, below the second it is drawn, and a drawing has a place below the third.</summary>
    private const float PaperLight = 0.85f, Drawn = 0.90f, Deep = 0.80f;

    /// <summary>The old sheet darkens this near its edge, units: there a place lighter than the share <see cref="Firm"/> belongs to the drawing only within two units of a darker one.</summary>
    private const int EdgeReach = 16;
    private const float Firm = 0.75f;

    /// <summary>The least drawing, units squared; the ink fades in between these two shares of the paper's light, so the paper's own grain leaves no trace.</summary>
    private const int Least = 30;
    private const float InkFrom = 0.99f, InkFull = 0.89f;

    /// <summary>The box blur's half width, units: three passes stand for a Gaussian of 12 units.</summary>
    private const int Soft = 11;

    /// <summary>The ink of <paramref name="rgba"/> (<paramref name="width"/> x <paramref name="height"/>, straight, opaque) at its own size, or null for a picture smaller than the record's 295 x 225 units.</summary>
    public static byte[]? Of(ReadOnlySpan<byte> rgba, int width, int height)
    {
        if (width < Width || height < Height || rgba.Length != width * height * 4) return null;
        var small = Reduced(rgba, width, height);
        var paper = Paper(small, out var light);
        var share = Drawing(light, paper);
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
                var fade = Math.Clamp((InkFrom - Luma(of[0], of[1], of[2])) / (InkFrom - InkFull), 0f, 1f);
                drawn *= fade * fade * (3 - 2 * fade);
                for (var k = 0; k < 3; k++) ink[at + k] = (byte)MathF.Round(255 * (1 - (1 - of[k]) * drawn));
            }
        }
        return ink;
    }

    private static float Luma(float r, float g, float b) => 0.299f * r + 0.587f * g + 0.114f * b;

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

    /// <summary>The paper's colour at every unit: the mean of the light places round it, and where a drawing leaves few of them the whole picture's paper.</summary>
    private static float[][] Paper(float[][] small, out float[] light)
    {
        light = new float[Count];
        for (var i = 0; i < Count; i++) light[i] = Luma(small[0][i], small[1][i], small[2][i]);
        var sorted = (float[])light.Clone();
        Array.Sort(sorted);
        var bright = sorted[(int)(Count * 0.6)];
        var whole = new float[3];
        for (var k = 0; k < 3; k++)
        {
            var most = new List<float>(Count / 2);
            for (var i = 0; i < Count; i++) if (light[i] > bright) most.Add(small[k][i]);
            most.Sort();
            whole[k] = Math.Max(1f, most.Count > 0 ? most[most.Count / 2] : small[k][0]);
        }
        var least = PaperLight * Luma(whole[0], whole[1], whole[2]);
        var weight = new float[Count];
        for (var i = 0; i < Count; i++) weight[i] = light[i] > least ? 1f : 0f;
        var paper = new float[3][];
        for (var k = 0; k < 3; k++)
        {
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

    /// <summary>How much of each unit belongs to the drawing, 0 to 1 with a soft edge.</summary>
    private static float[] Drawing(float[] light, float[][] paper)
    {
        var share = new float[Count];
        for (var i = 0; i < Count; i++) share[i] = light[i] / Luma(paper[0][i], paper[1][i], paper[2][i]);
        for (var line = LineX; line < Width + LineReach; line += Pitch) Across(share, line, Width, 1, Height, Width);
        for (var line = LineY; line < Height + LineReach; line += Pitch) Across(share, line, Height, Width, Width, 1);
        var calm = new float[Count];
        var dark = new bool[Count];
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var (up, left) = (Math.Max(y - 1, 0) * Width, Math.Max(x - 1, 0));
                var i = y * Width + x;
                calm[i] = (share[i] + share[up + x] + share[y * Width + left] + share[up + left]) / 4;
                dark[i] = calm[i] < Drawn;
            }
        var firm = new bool[Count];
        for (var i = 0; i < Count; i++) firm[i] = calm[i] < Firm;
        firm = Grown(firm, 2);
        for (var i = 0; i < Count; i++)
        {
            var (y, x) = Math.DivRem(i, Width);
            if (!firm[i] && Math.Min(Math.Min(x, Width - 1 - x), Math.Min(y, Height - 1 - y)) < EdgeReach) dark[i] = false;
        }
        var body = Pieces(Opened(dark), calm);
        body = Filled(Grown(Shrunk(Grown(body, 2), 2), 1));
        for (var i = 0; i < Count; i++) share[i] = body[i] ? 1f : 0f;
        return Blurred(share, 1, passes: 2);
    }

    // A ruling line lets what stands on its two sides through: from side to side of the line's reach, never darker than it is.
    private static void Across(float[] share, int line, int length, int step, int lines, int next)
    {
        var (low, high) = (line - LineReach - 1, line + LineReach + 1);
        for (var n = 0; n < lines; n++)
        {
            var start = n * next;
            var after = share[start + Math.Min(high, length - 1) * step];
            var before = low >= 0 ? share[start + low * step] : after;
            if (high >= length) after = before;
            for (var at = Math.Max(low + 1, 0); at < Math.Min(high, length); at++)
            {
                var t = (float)(at - low) / (high - low);
                share[start + at * step] = Math.Max(share[start + at * step], before * (1 - t) + after * t);
            }
        }
    }

    // Takes out what is less than two units wide.
    private static bool[] Opened(bool[] dark)
    {
        var opened = new bool[Count];
        for (var y = 0; y < Height - 1; y++)
            for (var x = 0; x < Width - 1; x++)
            {
                var i = y * Width + x;
                if (dark[i] && dark[i + 1] && dark[i + Width] && dark[i + Width + 1]) opened[i] = opened[i + 1] = opened[i + Width] = opened[i + Width + 1] = true;
            }
        return opened;
    }

    // The connected pieces that are a drawing and no mark of the old sheet.
    private static bool[] Pieces(bool[] dark, float[] calm)
    {
        var (kept, seen, piece) = (new bool[Count], new bool[Count], new List<int>());
        for (var first = 0; first < Count; first++)
        {
            if (!dark[first] || seen[first]) continue;
            piece.Clear(); piece.Add(first); seen[first] = true;
            int left = Width, right = 0, top = Height, bottom = 0;
            var deepest = 1f;
            for (var n = 0; n < piece.Count; n++)
            {
                var (y, x) = Math.DivRem(piece[n], Width);
                (left, right, top, bottom) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(bottom, y));
                deepest = Math.Min(deepest, calm[piece[n]]);
                for (var dy = Math.Max(y - 1, 0); dy <= Math.Min(y + 1, Height - 1); dy++)
                    for (var dx = Math.Max(x - 1, 0); dx <= Math.Min(x + 1, Width - 1); dx++)
                        if (dy * Width + dx is var beside && dark[beside] && !seen[beside]) { seen[beside] = true; piece.Add(beside); }
            }
            if (piece.Count >= Least && deepest < Deep && !IsSheet(left, top, right + 1, bottom + 1, piece.Count, deepest)) foreach (var at in piece) kept[at] = true;
        }
        return kept;
    }

    /// <summary>True for a mark of the old sheet by its box in units: a rest of the ruling, the stain in a corner (the upper left one is the largest), a strip along an edge, a speck beside an edge.</summary>
    private static bool IsSheet(int left, int top, int right, int bottom, int area, float deepest)
    {
        var (wide, high) = (right - left, bottom - top);
        var (thin, along) = (Math.Min(wide, high), Math.Max(wide, high));
        var (sideways, upright) = (Math.Min((left + right) / 2f, Width - (left + right) / 2f), Math.Min((top + bottom) / 2f, Height - (top + bottom) / 2f));
        if (along >= 4 * thin && thin <= 5) return true;
        if (wide < 80 && high < 50 && left + right < 84 && top + bottom < 60 && deepest > 0.55f) return true;
        return thin <= 3 || (wide < 75 && high < 40 && sideways < 40 && upright < 22) || (thin <= 14 && along > 100 && Math.Min(sideways, upright) < 18) || (area < 300 && Math.Min(sideways, upright) < 12);
    }

    private static bool[] Grown(bool[] body, int times) => Spread(body, times, true);

    private static bool[] Shrunk(bool[] body, int times) => Spread(body, times, false);

    // Each time a unit takes the value `to` when one of its eight neighbours has it; outside the picture there is none.
    private static bool[] Spread(bool[] body, int times, bool to)
    {
        for (var n = 0; n < times; n++)
        {
            var next = (bool[])body.Clone();
            for (var y = 0; y < Height; y++)
                for (var x = 0; x < Width; x++)
                {
                    if (body[y * Width + x] != to) continue;
                    for (var dy = Math.Max(y - 1, 0); dy <= Math.Min(y + 1, Height - 1); dy++)
                        for (var dx = Math.Max(x - 1, 0); dx <= Math.Min(x + 1, Width - 1); dx++) next[dy * Width + dx] = to;
                }
            body = next;
        }
        return body;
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
