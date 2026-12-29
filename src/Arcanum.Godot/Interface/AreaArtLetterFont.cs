using System.Runtime.CompilerServices;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>One letter in the original's pixels: the cover in red, as in a frame of a font.</summary>
internal sealed record AreaArtLetterPixels(byte[] Rgba, int Width, int Height);

/// <summary>
/// The letters above character 255 for one original art font (<see cref="AreaArtLetters"/>): Alegreya SemiBold, the free font of the HD text and of the gamepad's pages, as tall as the font's own
/// capitals and on its base line. Beside HD glyphs a letter is drawn as they are (<see cref="Smooth"/>); beside the original's it is a picture in the original's pixels on whole-pixel steps. (ARC-UI-6678)
/// </summary>
internal sealed class AreaArtLetterFont
{
    private static readonly ConditionalWeakTable<IReadOnlyList<AreaInterfaceFrame>, Slot> Made = new();
    // One opened font for each size: the windows read the same art several times.
    private static readonly Dictionary<(int Height, int BaseLine, double Em), AreaArtLetterFont?> Sizes = [];

    private sealed record Slot(AreaArtLetterFont? Font);

    private sealed class Letters : IAreaArtLetterSource
    {
        public AreaArtGlyph? Glyph(IReadOnlyList<AreaInterfaceFrame> frames, char character, bool original)
        {
            var frame = character - AreaArtFont.FirstFrameCharacter;
            var smooth = !original && Smooth(frames);
            if ((smooth ? Hd(frames) : For(frames))?.Glyph(frame) is not { Metrics: var metrics }) return null;
            var step = (metrics.AdvanceFine + AreaArtGlyph.Fine / 2) / AreaArtGlyph.Fine;
            return smooth
                ? new(frame, metrics.CellWidth, metrics.CellHeight, step, metrics.AdvanceFine, metrics.WidthFine, 0, metrics.OffsetX)
                : new(frame, metrics.CellWidth, metrics.CellHeight, step, OffsetX: metrics.OffsetX);
        }
    }

    private readonly AreaHdTextFont _font;

    private AreaArtLetterFont(AreaHdTextFont font) => _font = font;

    /// <summary>Gives the text layout these letters. A source set from outside (a self-test) is kept.</summary>
    public static void Install() => AreaArtLetters.Source ??= new Letters();

    /// <summary>The letters for a font's frames; null when the font has no capitals to measure or the font file is missing.</summary>
    public static AreaArtLetterFont? For(IReadOnlyList<AreaInterfaceFrame> frames) => Made.GetValue(frames, key => new(Make(key))).Font;

    /// <summary>The letters beside HD glyphs. A face of the HD text (art 229) is set as wide as the original and stands lower than its capitals, so a letter it lacks takes the size of the default face.</summary>
    public static AreaArtLetterFont? Hd(IReadOnlyList<AreaInterfaceFrame> frames) => AreaHdText.IsTarget(frames) && AreaHdText.Source is { Active: true }
        ? Sized(AreaTextFontLayout.LineHeight(frames), AreaHdTextFont.BaselineRow, AreaHdTextFont.EmOriginalPixels) : For(frames);

    /// <summary>Whether the text in this font is drawn in HD now, so that its letters are too.</summary>
    public static bool Smooth(IReadOnlyList<AreaInterfaceFrame> frames) => InterfaceHd.Enabled && (AreaHdText.IsTarget(frames)
        ? AreaHdText.Source is { Active: true } || InterfaceHd.Pack is not null && !AreaHdText.Original
        : AreaHdPlaceFont.For(frames) is { } place ? place.Drawn() is not null : InterfaceHd.Pack is not null);

    public AreaHdTextGlyph? Glyph(int frame) => _font.Glyph(frame);

    /// <summary>The letter averaged to the original's pixels, its cover raised to the strength of the original's strokes.</summary>
    public AreaArtLetterPixels? Pixels(int frame)
    {
        if (_font.Glyph(frame) is not { Rgba: { } rgba } glyph) return null;
        var (width, height) = (glyph.Metrics.CellWidth, glyph.Height);
        return new(AreaArtTextRules.Strengthen(AreaArtTextRules.AreaAverage(rgba, width * AreaHdTextFont.Raster, height * AreaHdTextFont.Raster, width, height), PixelStrength), width, height);
    }

    private static AreaArtLetterFont? Make(IReadOnlyList<AreaInterfaceFrame> frames)
    {
        var baseLine = AreaHdFontPictures.BaseLine(frames);
        if (AreaHdFontPictures.CapitalHeight(frames, baseLine) is not { } capitals) return null;
        return Sized(AreaTextFontLayout.LineHeight(frames), baseLine, Math.Round(capitals / CapitalShare, 1));
    }

    private static AreaArtLetterFont? Sized(int height, int baseLine, double em)
    {
        if (Sizes.TryGetValue((height, baseLine, em), out var known)) return known;
        var font = AreaHdTextFont.ReadFile() is { } data ? AreaHdTextFont.FromData(data, height, em, baseLine: baseLine) : null;
        GD.Print($"ARC-UI-6678 letters past the original's font: line={height} base={baseLine} em={em.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} {(font is null ? "no font file" : "Alegreya")}");
        return Sizes[(height, baseLine, em)] = font is null ? null : new(font);
    }

    // The height of Alegreya's capitals in its em.
    private const double CapitalShare = .646;
    // Averaged strokes are paler than the drawn ones of the original's font.
    private const float PixelStrength = 1.3f;
}
