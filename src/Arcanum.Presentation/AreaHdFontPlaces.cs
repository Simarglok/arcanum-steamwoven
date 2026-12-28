using System.Runtime.CompilerServices;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>Where the letters of a font variant come from.</summary>
public enum AreaHdFontSource
{
    /// <summary>The original's own frames.</summary>
    Original,
    /// <summary>The redrawn 4x glyph frames of the HD pack.</summary>
    PackFrames,
    /// <summary>The player's own font file in the HD pack (<c>HdPackFonts</c>), found by the place's art.</summary>
    PackFile,
    /// <summary>A free font of the repository and the packages (<see cref="AreaHdFontVariant.File"/>).</summary>
    ProjectFile,
}

/// <summary>A font file of the project: its folder under <c>assets/fonts</c>, its name there and its name in a package.</summary>
public sealed record AreaHdFontFile(string Folder, string FileName, string PackagedName);

/// <summary>One way to draw the texts of a place while the HD interface is on. Sizes are in original pixels.</summary>
/// <param name="Id">The stored name of the choice; one per place.</param>
/// <param name="Name">The name for the player.</param>
public sealed record AreaHdFontVariant(string Id, string Name, AreaHdFontSource Source)
{
    /// <summary>The font file of a <see cref="AreaHdFontSource.ProjectFile"/>.</summary>
    public AreaHdFontFile? File { get; init; }
    /// <summary>The size of a font file.</summary>
    public double Em { get; init; }
    /// <summary>The weight axis of a variable font file; null for a static one.</summary>
    public int? Weight { get; init; }
    /// <summary>How far the base line of a font file stands below the original's.</summary>
    public double Lower { get; init; }
    /// <summary>False: every character keeps the original's step and stands where the original's ink is. True: the letters stand on the font's own steps (the line breaks stay the original's).</summary>
    public bool OwnSteps { get; init; }
    /// <summary>The cover is multiplied by this, at most to full.</summary>
    public float Gain { get; init; } = 1f;
    /// <summary>Cover up to this level (of 255) is dropped, from three times it on it stays, between them it is eased: the faint haze around the redrawn letters goes.</summary>
    public int HazeCut { get; init; }
    /// <summary>The characters a font file lacks or has with another shape than the original's: the place's fallback draws them.</summary>
    public string FromFallback { get; init; } = "";
}

/// <summary>One place of the interface: the original font its texts are written in, the fonts that can draw them in HD, the one drawn when nothing is chosen, and the one drawn when that is missing.</summary>
/// <param name="Art">The number of the original's font in <c>interface.mes</c>.</param>
/// <param name="ArtName">The art file's name without its ending, for the loads that name no number.</param>
/// <param name="Name">The name of the place for the player.</param>
public sealed record AreaHdFontPlace(int Art, string ArtName, string Name, string Default, string Fallback, IReadOnlyList<AreaHdFontVariant> Variants)
{
    public AreaHdFontVariant? Variant(string? id) => Variants.FirstOrDefault(variant => variant.Id == id);

    /// <summary>The variants to try, the best first: the chosen one if the place has it, the default, the fallback. When none of them can be drawn the original's font is.</summary>
    public IEnumerable<AreaHdFontVariant> Order(string? chosen) => new[] { Variant(chosen), Variant(Default), Variant(Fallback) }.OfType<AreaHdFontVariant>().Distinct();
}

/// <summary>
/// The table from which the drawing takes the HD font of a place: eight fonts of the original's interface (the owner's choice of 2026-12-28, #6519,
/// <c>docs/ui/hd-interface-fonts-pilot.md</c>). The general text (art 229) has its own choice, <see cref="AreaHdTextFontSpec"/>. With the HD interface off nothing here is read. (ARC-UI-6533)
/// </summary>
public static class AreaHdFontPlaces
{
    public const string OriginalId = "original", RedrawnId = "codex";

    /// <summary>EB Garamond 1.003 (SIL OFL 1.1).</summary>
    public static AreaHdFontFile EbGaramond { get; } = new("ebgaramond", "EBGaramond[wght].ttf", "ebgaramond-wght.bin");

    /// <summary>Every font file of the project a place can be drawn with; a package carries them all.</summary>
    public static IReadOnlyList<AreaHdFontFile> ProjectFiles { get; } = [EbGaramond];

    /// <summary>The haze around the redrawn letters is nearly all below this level.</summary>
    public const int Haze = 16;

    private static readonly AreaHdFontVariant Original = new(OriginalId, "Original font", AreaHdFontSource.Original);

    private static AreaHdFontVariant Redrawn(float gain, int hazeCut) => new(RedrawnId, "Redrawn original", AreaHdFontSource.PackFrames) { Gain = gain, HazeCut = hazeCut };

    /// <summary>The project's table.</summary>
    public static IReadOnlyList<AreaHdFontPlace> Standard { get; } =
    [
        new(27, "morph15font", "Titles and names", "morpheus", RedrawnId,
            [new("morpheus", "Morpheus", AreaHdFontSource.PackFile) { Em = 15, Gain = 1.5f, FromFallback = "\u20AC" }, Redrawn(1.5f, 0), Original]),
        new(327, "morph30font", "Menu buttons", "morpheus", RedrawnId,
            [new("morpheus", "Morpheus", AreaHdFontSource.PackFile) { Em = 30, FromFallback = "\u20AC" }, Redrawn(2.2f, Haze), Original]),
        new(171, "cloister18font", "Numbers", "cloister-black", RedrawnId,
            [new("cloister-black", "Cloister Black", AreaHdFontSource.PackFile) { Em = 17, FromFallback = "+/<>\\\u00B5\u00AD" }, Redrawn(1.5f, Haze), Original]),
        new(230, "flare14font", "Hit chance", RedrawnId, OriginalId, [Redrawn(1.5f, Haze), Original]),
        new(301, "nick16font", "Technology page", RedrawnId, OriginalId, [Redrawn(1.5f, Haze), Original]),
        new(371, "casablancaantique30font", "Schematic name", "caslon-antique", RedrawnId,
            [new("caslon-antique", "Caslon Antique", AreaHdFontSource.PackFile) { Em = 32.5, FromFallback = "'-\u20AC\u00B5" }, Redrawn(2f, Haze), Original]),
        new(28, "pork12font", "Spell level line", "eb-garamond", RedrawnId,
            [new("eb-garamond", "EB Garamond", AreaHdFontSource.ProjectFile) { File = EbGaramond, Em = 12.7, Weight = 440, OwnSteps = true }, Redrawn(1f, 0), Original]),
        new(483, "garmond9font", "Newspaper articles", "eb-garamond", RedrawnId,
            [new("eb-garamond", "EB Garamond", AreaHdFontSource.ProjectFile) { File = EbGaramond, Em = 9.86, Weight = 500, Lower = 0.4, OwnSteps = true }, Redrawn(1f, 0), Original]),
    ];

    private static IReadOnlyList<AreaHdFontPlace> _table = Standard;
    private static IReadOnlyDictionary<int, string> _chosen = new Dictionary<int, string>();

    /// <summary>The table in force; a test puts a place of its own in.</summary>
    public static IReadOnlyList<AreaHdFontPlace> Table
    {
        get => _table;
        set { _table = value ?? throw new ArgumentNullException(nameof(value)); Version++; }
    }

    /// <summary>The player's choice: a place's art to a variant's id. A place without a choice, or with one the table does not have, takes its default.</summary>
    public static IReadOnlyDictionary<int, string> Chosen
    {
        get => _chosen;
        set { _chosen = value ?? throw new ArgumentNullException(nameof(value)); Version++; }
    }

    /// <summary>Grows with every change of the table or of the choice; what was made for an older number is made again. An open window keeps its laid-out lines until HD is switched, so the choice is set with none open.</summary>
    public static int Version { get; private set; }

    public static AreaHdFontPlace? For(int art) => _table.FirstOrDefault(place => place.Art == art);

    /// <summary>The variants to try for a place, the best first; empty for an art that is no place.</summary>
    public static IEnumerable<AreaHdFontVariant> Order(int art) => For(art)?.Order(_chosen.GetValueOrDefault(art)) ?? [];

    private sealed record Place(int Art);
    private static readonly ConditionalWeakTable<IReadOnlyList<AreaInterfaceFrame>, Place> Marked = new();

    /// <summary>Records which place's font <paramref name="frames"/> are, by the art's number or its file name; another art is left alone.</summary>
    public static void Mark(IReadOnlyList<AreaInterfaceFrame> frames, int number, string? name)
    {
        ArgumentNullException.ThrowIfNull(frames);
        var place = Standard.FirstOrDefault(place => place.Art == number) ?? (name is null ? null : Standard.FirstOrDefault(place => name.Contains(place.ArtName, StringComparison.OrdinalIgnoreCase)));
        if (place is not null) Marked.AddOrUpdate(frames, new(place.Art));
    }

    /// <summary>The place whose original font these frames are; null for every other list.</summary>
    public static int? ArtOf(IReadOnlyList<AreaInterfaceFrame> frames) => frames is not null && Marked.TryGetValue(frames, out var place) ? place.Art : null;

    /// <summary>The steps of the font that draws these frames' texts now; null while the original's steps hold. Set by the viewer, which reads the font files.</summary>
    public static Func<IReadOnlyList<AreaInterfaceFrame>, IAreaHdTextSource?>? Steps { get; set; }
}

/// <summary>The arithmetic of the HD fonts' pictures: covers of one byte a pixel, without Godot. (ARC-UI-6533)</summary>
public static class AreaHdFontPictures
{
    /// <summary>The cover without its haze (<see cref="AreaHdFontVariant.HazeCut"/>).</summary>
    public static byte WithoutHaze(byte cover, int cut) =>
        cut <= 0 || cover >= 3 * cut ? cover : cover <= cut ? (byte)0 : (byte)Math.Round(cover * ((cover - cut) / (2.0 * cut)));

    /// <summary>The original's base line: the row under the lowest one in which the letter x is at least half covered; the font's height when it has no x.</summary>
    public static int BaseLine(IReadOnlyList<AreaInterfaceFrame> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        const int x = 'x' - AreaArtFont.FirstFrameCharacter;
        if (frames.Count <= x) return frames.Count == 0 ? 0 : frames.Max(frame => frame.Height);
        var letter = frames[x];
        for (var row = letter.Height - 1; row >= 0; row--)
            for (var column = 0; column < letter.Width; column++)
                if (Cover(letter, column, row) >= 128) return row + 1;
        return letter.Height;
    }

    private static byte Cover(AreaInterfaceFrame frame, int column, int row) => frame.Rgba[(row * frame.Width + column) * 4 + 3] == 0 ? (byte)0 : frame.Rgba[(row * frame.Width + column) * 4];

    /// <summary>
    /// Where a font file's glyph stands so that its ink lies on the ink of the original's character: the picture pixels to move it right. The two are compared at the original's resolution
    /// (correlation) at every place up to three quarters of an original pixel around the one where the middles of their inks meet. 0 when one of them has no ink.
    /// </summary>
    /// <param name="cover">The glyph, <paramref name="scale"/> picture pixels per original pixel.</param>
    /// <param name="left">The picture pixels from the pen to the glyph's first column.</param>
    /// <param name="top">The picture pixels from the frame's top to the glyph's first row.</param>
    public static int InkShift(AreaInterfaceFrame original, ReadOnlySpan<byte> cover, int width, int height, int left, int top, int scale)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentOutOfRangeException.ThrowIfLessThan(scale, 1);
        if (cover.Length != width * height) throw new ArgumentException("cover size", nameof(cover));
        const double inked = 0.2 * 255;
        long sum = 0; var count = 0;
        for (var column = 0; column < original.Width; column++)
            for (var row = 0; row < original.Height; row++)
                if (Cover(original, column, row) > inked) { sum += column; count++; break; }
        long glyphSum = 0; var glyphCount = 0;
        for (var column = 0; column < width; column++)
            for (var row = 0; row < height; row++)
                if (cover[row * width + column] > inked) { glyphSum += column; glyphCount++; break; }
        if (count == 0 || glyphCount == 0) return 0;
        // The rows of the glyph gathered into the original's rows, so that only the columns are left to try.
        int FloorDiv(int value) => (int)Math.Floor(value / (double)scale);
        int firstRow = FloorDiv(top), rows = FloorDiv(top + height - 1) - firstRow + 1;
        var gathered = new double[rows, width];
        for (var row = 0; row < height; row++)
        {
            var into = FloorDiv(top + row) - firstRow;
            for (var column = 0; column < width; column++) gathered[into, column] += cover[row * width + column];
        }
        var middle = (int)Math.Round((sum / (double)count + 0.5) * scale - (left + glyphSum / (double)glyphCount + 0.5));
        var reach = (int)Math.Ceiling(0.75 * scale);
        var (best, at) = (-1.0, middle);
        for (var shift = middle - reach; shift <= middle + reach; shift++)
        {
            int start = left + shift, firstColumn = FloorDiv(start), columns = FloorDiv(start + width - 1) - firstColumn + 1;
            double same = 0, own = 0;
            for (var row = 0; row < rows; row++)
            {
                var column = 0;
                for (var c = 0; c < columns; c++)
                {
                    var until = Math.Min(width, (firstColumn + c + 1) * scale - start);
                    double cell = 0;
                    for (; column < until; column++) cell += gathered[row, column];
                    own += cell * cell;
                    int ox = firstColumn + c, oy = firstRow + row;
                    if (ox >= 0 && ox < original.Width && oy >= 0 && oy < original.Height) same += cell * Cover(original, ox, oy);
                }
            }
            var likeness = own > 0 ? same / Math.Sqrt(own) : 0;
            if (likeness > best) (best, at) = (likeness, shift);
        }
        return at;
    }

    /// <summary>A layer (RGBA, premultiplied) sampled for the device: pixel (x, y) of the result is the mean of the source pixels from (<paramref name="x0"/> + x * <paramref name="stepX"/>,
    /// <paramref name="y0"/> + y * <paramref name="stepY"/>) over one step each way; outside the layer is empty.</summary>
    public static byte[] Sample(ReadOnlySpan<byte> layer, int width, int height, double x0, double y0, double stepX, double stepY, int targetWidth, int targetHeight)
    {
        if (width < 1 || height < 1 || targetWidth < 1 || targetHeight < 1 || !(stepX > 0) || !(stepY > 0)) throw new ArgumentOutOfRangeException(nameof(width));
        if (layer.Length != width * height * 4) throw new ArgumentException("layer RGBA size", nameof(layer));
        var output = new byte[targetWidth * targetHeight * 4];
        Span<double> sum = stackalloc double[4];
        for (var ty = 0; ty < targetHeight; ty++)
        {
            double top = Math.Max(0, y0 + ty * stepY), bottom = Math.Min(height, y0 + (ty + 1) * stepY);
            if (bottom <= top) continue;
            for (var tx = 0; tx < targetWidth; tx++)
            {
                double left = Math.Max(0, x0 + tx * stepX), right = Math.Min(width, x0 + (tx + 1) * stepX);
                if (right <= left) continue;
                sum.Clear();
                for (var sy = (int)top; sy < bottom; sy++)
                {
                    var tall = Math.Min(sy + 1, bottom) - Math.Max(sy, top);
                    for (var sx = (int)left; sx < right; sx++)
                    {
                        var weight = tall * (Math.Min(sx + 1, right) - Math.Max(sx, left));
                        var at = (sy * width + sx) * 4;
                        for (var c = 0; c < 4; c++) sum[c] += weight * layer[at + c];
                    }
                }
                for (var c = 0; c < 4; c++) output[(ty * targetWidth + tx) * 4 + c] = (byte)Math.Min(255, Math.Round(sum[c] / (stepX * stepY)));
            }
        }
        return output;
    }
}
