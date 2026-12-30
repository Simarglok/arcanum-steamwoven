using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-UI-4283: one glyph of the HD text font: its metrics for the layout and its coverage picture, <see cref="AreaHdTextFont.Raster"/> picture pixels per original pixel,
/// as the RGBA of an original frame whose red is the cover (<see cref="AreaArtTextRules.LayerPixels"/> takes it); <see cref="ClippedRows"/> counts the raster rows of ink the cell cut off.</summary>
public sealed record AreaHdTextGlyph(AreaHdGlyphMetrics Metrics, int Height, byte[]? Rgba, int ClippedRows, int InkLeft, int InkRight);

/// <summary>
/// ARC-UI-4283 (owner decision 2026-12-08, #4246): the chosen face (ARC-UI-4332; Alegreya SemiBold 2.009, weight axis 600, lining figures, by default) for the text of art 229 while the HD interface is on. The TrueType file is read
/// once; Godot's text server shapes each character alone (no ligature or kerning: the layout is the original's, character by character) and renders it unhinted at
/// <see cref="Raster"/> times the original pixel, in a cell as tall as the original font's frames with the baseline on the original's baseline row. Advances come from the same face
/// at a hundred times the original pixel, so they are exact to a hundredth of an original pixel; the layout keeps them in sixteenths (<see cref="AreaArtGlyph.Fine"/>).
/// Godot-free users see only <see cref="IAreaHdTextSource"/>.
/// </summary>
public sealed class AreaHdTextFont : IAreaHdTextSource
{
    /// <summary>Picture pixels per original pixel of the glyph pictures.</summary>
    public const int Raster = 10;
    /// <summary>The pilot's size of the default face (#4246): em in original pixels at which it sets its sample texts as wide as the original does (ARC-UI-4332: every face has its own, <see cref="AreaHdTextFontSpec.Em"/>).</summary>
    public const double EmOriginalPixels = 12.4;
    /// <summary>The row of the original font's baseline (the bottom of its x, measured on frame 'x' of art 229: ink on rows 6..11).</summary>
    public const int BaselineRow = 12;
    /// <summary>The original font's line cell (its frames are 15 rows tall on the player's installation, checked in the layout check).</summary>
    public const int OriginalLineHeight = 15;
    public const int WeightAxis = 600;

    private const int MetricPerPixel = 100;
    private readonly int _metricSize, _rasterSize;
    private readonly AreaHdFontRaster _raster;
    private readonly int _lineHeight, _baseLine;
    /// <summary>The face this font draws (ARC-UI-4332); the default one when the font was made without a spec.</summary>
    public AreaHdTextFontSpec Spec { get; }
    private readonly Dictionary<int, AreaHdTextGlyph?> _glyphs = [];

    private AreaHdTextFont(AreaHdFontRaster raster, int lineHeight, double em, AreaHdTextFontSpec spec, int baseLine)
    {
        Spec = spec;
        (_metricSize, _rasterSize) = ((int)Math.Round(em * MetricPerPixel), (int)Math.Round(em * Raster));
        _raster = raster;
        (_lineHeight, _baseLine) = (lineHeight, baseLine);
    }

    /// <summary>True while the HD interface is on (the file was read, or there would be no source).</summary>
    public bool Active => InterfaceHd.Enabled;

    /// <summary>The number of glyphs made so far.</summary>
    public int Made => _glyphs.Count;

    /// <summary>Reads the font from <paramref name="data"/> (the TrueType file); null when it does not read as a font.</summary>
    /// <param name="em">The em in original pixels (<see cref="EmOriginalPixels"/> unless a smoke run measures another).</param>
    /// <param name="spec">The face; its weight axis is set when it has one (default: Alegreya SemiBold).</param>
    /// <param name="baseLine">The row of the original font's base line.</param>
    public static AreaHdTextFont? FromData(byte[] data, int lineHeight, double em = EmOriginalPixels, AreaHdTextFontSpec? spec = null, int baseLine = BaselineRow)
    {
        spec ??= AreaHdTextFontSpec.All[0];
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length < 12 || lineHeight <= 0 || em is < 4 or > 64) return null;
        try
        {
            if (AreaHdFontRaster.Open(data, spec.Weight) is not { } raster) return null;
            var font = new AreaHdTextFont(raster, lineHeight, em, spec, baseLine);
            return font.Glyph('a' - AreaArtFont.FirstFrameCharacter) is null ? null : font;
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            GD.PushWarning("ARC-UI-4283 HD text font did not read: " + error.Message);
            return null;
        }
    }

    /// <summary>The font file's place: the packaged copy beside the viewer's resources first, then the repository's assets above the viewer project (a run from the source).</summary>
    public static byte[]? ReadFile(AreaHdTextFontSpec? spec = null)
    {
        spec ??= AreaHdTextFontSpec.All[0];
        return ReadFile(spec.Folder, spec.FileName, spec.PackagedName);
    }

    /// <summary>The same for any font file of the project (folder and name under <c>assets/fonts</c>, name in a package).</summary>
    public static byte[]? ReadFile(string folder, string fileName, string packagedName)
    {
        var checkout = ViewerCheckout.Above(ProjectSettings.GlobalizePath("res://"));
        foreach (var path in new[] { "res://" + AreaHdTextFontSpec.PackageFolder + "/" + packagedName, checkout is null ? null : checkout + "/assets/fonts/" + folder + "/" + fileName })
        {
            if (path is null || !(path.StartsWith("res://") ? Godot.FileAccess.FileExists(path) : System.IO.File.Exists(path))) continue;
            using var access = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
            if (access is not null && access.GetLength() is > 0 and < 8 * 1024 * 1024) return access.GetBuffer((long)access.GetLength());
        }
        return null;
    }

    AreaHdGlyphMetrics? IAreaHdTextSource.Glyph(int frame) => Glyph(frame)?.Metrics;

    /// <summary>The glyph of font frame <paramref name="frame"/> (character − 31) made on first use; null where the face has none.</summary>
    public AreaHdTextGlyph? Glyph(int frame)
    {
        if (_glyphs.TryGetValue(frame, out var known)) return known;
        var made = Make(frame);
        _glyphs[frame] = made;
        return made;
    }

    private AreaHdTextGlyph? Make(int frame)
    {
        var value = frame + AreaArtFont.FirstFrameCharacter;
        // Controls have no glyph (0x7F and the cp1252 holes too): the original's frame is drawn.
        if (value is < 32 or 0x7F or > char.MaxValue || char.IsSurrogate((char)value)) return null;
        var character = AreaHdText.Cp1252(value);
        if (character < 32 || character is >= '\u007F' and <= '\u009F') return null;
        var metric = _raster.Shape(character.ToString(), _metricSize);
        if (metric is null) return null;
        var advance = metric.Value.Advance / (double)MetricPerPixel;
        var advanceFine = (int)Math.Round(advance * AreaArtGlyph.Fine);
        var raster = _raster.Shape(character.ToString(), _rasterSize);
        if (raster is null || raster.Value.Index == 0) return null;
        var (bitmap, offset) = _raster.Picture(_rasterSize, raster.Value.Index, raster.Value.Font);
        // The font's lining figures stand 0.93 of its capitals (598 against 646 units); at the interface's 1x that is a short, light top row. A figure is stretched
        // about the baseline to the capitals' height (its own top for the 5, which already stands above), so a digit and a capital of one line agree.
        if (bitmap is not null && character is >= '0' and <= '9' && CapTopRaster() is { } capTop && -offset.Y > 0 && capTop > -offset.Y)
        {
            var stretch = capTop / (double)-offset.Y;
            var height = (int)Math.Round(bitmap.GetHeight() * stretch);
            bitmap.Resize(bitmap.GetWidth(), height, Image.Interpolation.Lanczos);
            offset = new Vector2I(offset.X, (int)Math.Round(offset.Y * stretch));
        }
        // The ink box in picture pixels from the pen (x) and the baseline (y, down).
        int minX = int.MaxValue, maxX = int.MinValue;
        if (bitmap is not null)
            for (var y = 0; y < bitmap.GetHeight(); y++)
                for (var x = 0; x < bitmap.GetWidth(); x++)
                    if (bitmap.GetPixel(x, y).A > 0f) { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); }
        var inkLeft = bitmap is null || minX == int.MaxValue ? 0 : offset.X + minX;
        var inkRight = bitmap is null || maxX == int.MinValue ? 0 : offset.X + maxX + 1;
        var advanceRaster = (int)Math.Ceiling(advance * Raster);
        var left = Math.Min(0, (int)Math.Floor(inkLeft / (double)Raster));
        var right = (int)Math.Ceiling(Math.Max(advanceRaster, inkRight) / (double)Raster);
        var cellWidth = Math.Max(1, right - left);
        var widthFine = Math.Max(advanceFine, (int)Math.Ceiling(inkRight * (double)AreaArtGlyph.Fine / Raster));
        var rgba = new byte[cellWidth * Raster * _lineHeight * Raster * 4];
        var (cellW, cellH) = (cellWidth * Raster, _lineHeight * Raster);
        var clipped = 0;
        if (bitmap is not null && minX != int.MaxValue)
        {
            for (var y = 0; y < bitmap.GetHeight(); y++)
            {
                var row = _baseLine * Raster + offset.Y + y;
                var rowInk = false;
                for (var x = 0; x < bitmap.GetWidth(); x++)
                {
                    var cover = (byte)Math.Clamp((int)Math.Round(bitmap.GetPixel(x, y).A * 255f), 0, 255);
                    if (cover == 0) continue;
                    var column = -left * Raster + offset.X + x;
                    if (row < 0 || row >= cellH || column < 0 || column >= cellW) { rowInk = true; continue; }
                    var at = (row * cellW + column) * 4;
                    (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (cover, cover, cover, 255);
                }
                if (rowInk) clipped++;
            }
        }
        return new(new(advanceFine, widthFine, left, cellWidth, _lineHeight), _lineHeight, rgba, clipped, inkLeft, inkRight);
    }

    private int? _capTop;

    /// <summary>The capital H's ink top above the baseline in raster pixels (the capitals' height).</summary>
    private int? CapTopRaster()
    {
        if (_capTop is { } known) return known;
        var shaped = _raster.Shape("H", _rasterSize);
        if (shaped is null) return null;
        _capTop = -_raster.Offset(_rasterSize, shaped.Value.Index, shaped.Value.Font).Y;
        return _capTop;
    }
}
