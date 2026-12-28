using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>One character of a font file for a place of the interface: its cover, <see cref="AreaHdPlaceFont.Raster"/> picture pixels per original pixel, as the RGBA of an original frame
/// (the cover in red), and where the picture's corner is, in picture pixels from the left and the top of the original's frame.</summary>
internal sealed record AreaHdPlaceGlyph(byte[] Rgba, int Width, int Height, int Left, int Top);

/// <summary>
/// The HD font of one place of the interface (<see cref="AreaHdFontPlaces"/>) for one list of the original's frames. It opens the first variant of the place that can be drawn: the player's font file in
/// the HD pack, a free one of the project, or the pack's redrawn frames; the original's font when there is none. A character the font file lacks is drawn by the place's fallback. (ARC-UI-6533)
/// </summary>
internal sealed class AreaHdPlaceFont : IAreaHdTextSource
{
    /// <summary>Picture pixels per original pixel of the glyph pictures.</summary>
    public const int Raster = 10;
    private const int MetricPerPixel = 100;

    private static readonly ConditionalWeakTable<IReadOnlyList<AreaInterfaceFrame>, AreaHdPlaceFont> Made = new();
    // The opened files: one per art of the pack in use and one per project file and weight.
    private static readonly Dictionary<(string File, int? Weight), AreaHdFontRaster?> ProjectFiles = [];
    private static readonly Dictionary<int, (AreaHdFontRaster? Raster, HdPackFontStatus Status)> PackFiles = [];
    private static readonly Dictionary<int, string> Told = [];
    private static HdPack? _packFilesOf;

    private readonly IReadOnlyList<AreaInterfaceFrame> _frames;
    private readonly int _art, _baseLine;
    private readonly Dictionary<int, AreaHdPlaceGlyph?> _glyphs = [];
    private readonly Dictionary<int, AreaHdGlyphMetrics?> _metrics = [];
    private (HdPack? Pack, bool Enabled, int Version)? _chosenFor;
    private AreaHdFontVariant? _variant, _redrawn;
    private AreaHdFontRaster? _file;

    private AreaHdPlaceFont(IReadOnlyList<AreaInterfaceFrame> frames, int art) => (_frames, _art, _baseLine) = (frames, art, AreaHdFontPictures.BaseLine(frames));

    static AreaHdPlaceFont() => AreaHdFontPlaces.Steps = frames => For(frames) is { } font && font.Drawn() is { OwnSteps: true } ? font : null;

    /// <summary>The place font of these frames; null for frames that are no place's font.</summary>
    public static AreaHdPlaceFont? For(IReadOnlyList<AreaInterfaceFrame> frames) =>
        Made.TryGetValue(frames, out var known) ? known : AreaHdFontPlaces.ArtOf(frames) is { } art ? Made.GetValue(frames, key => new(key, art)) : null;

    public bool Active => InterfaceHd.Enabled;

    /// <summary>Grows each time another font is chosen; what was drawn before is stale then.</summary>
    public int Stamp { get; private set; }

    /// <summary>The variant that draws the place now; null while the original's font does (HD off, or none of the place's variants can be drawn).</summary>
    public AreaHdFontVariant? Drawn()
    {
        var now = (InterfaceHd.Pack, InterfaceHd.Enabled, AreaHdFontPlaces.Version);
        if (_chosenFor == now) return _variant;
        _chosenFor = now;
        Stamp++;
        _glyphs.Clear(); _metrics.Clear();
        (_variant, _redrawn, _file) = (null, null, null);
        if (!InterfaceHd.Enabled) return null;
        var said = new List<string>();
        foreach (var variant in AreaHdFontPlaces.Order(_art))
        {
            if (!Opens(variant, said)) continue;
            _variant = variant.Source == AreaHdFontSource.Original ? null : variant;
            break;
        }
        // What the pack's redrawn frames look like in this place: as the drawn variant, or for the characters a font file lacks.
        _redrawn = _variant?.Source == AreaHdFontSource.PackFrames ? _variant
            : _variant is not null && AreaHdFontPlaces.For(_art) is { } place ? place.Variants.FirstOrDefault(variant => variant.Source == AreaHdFontSource.PackFrames) : null;
        Tell($"ARC-UI-6533 HD font {_art}: {_variant?.Id ?? AreaHdFontPlaces.OriginalId}{(said.Count == 0 ? "" : " (" + string.Join("; ", said) + ")")}");
        return _variant;
    }

    /// <summary>How the pack's redrawn frame of a character is drawn here: the cover's gain and the haze taken off; null when the pack's frame is not drawn.</summary>
    public (float Gain, int HazeCut)? Redrawn => Drawn() is not null && _redrawn is { } look ? (look.Gain, look.HazeCut) : null;

    /// <summary>The character of font frame <paramref name="frame"/> from the font file; null when the fallback draws it.</summary>
    public AreaHdPlaceGlyph? Picture(int frame)
    {
        if (Drawn() is not { } variant || _file is null) return null;
        if (_glyphs.TryGetValue(frame, out var known)) return known;
        return _glyphs[frame] = Make(frame, variant, _file);
    }

    /// <summary>The steps of the font file for a variant that stands on its own; null for a character the fallback draws.</summary>
    AreaHdGlyphMetrics? IAreaHdTextSource.Glyph(int frame)
    {
        if (Drawn() is not { OwnSteps: true } variant || _file is null) return null;
        if (_metrics.TryGetValue(frame, out var known)) return known;
        AreaHdGlyphMetrics? made = null;
        if (Character(frame, variant) is { } character && _file.Shape(character, (int)Math.Round(variant.Em * MetricPerPixel)) is { } shaped)
        {
            var step = (int)Math.Round(shaped.Advance / MetricPerPixel * AreaArtGlyph.Fine);
            if (character == " " && !variant.OwnSpace) step = Math.Max(step, _frames[frame].HotX * AreaArtGlyph.Fine);
            made = new(step, step, 0, Math.Max(1, (step + AreaArtGlyph.Fine - 1) / AreaArtGlyph.Fine), _frames[frame].Height);
        }
        return _metrics[frame] = made;
    }

    /// <summary>Whether a variant's font is here: its file opens, or a pack is in use for the redrawn frames.</summary>
    public static bool CanDraw(int art, AreaHdFontVariant variant) => variant.Source switch
    {
        AreaHdFontSource.PackFrames => InterfaceHd.Pack is not null,
        AreaHdFontSource.PackFile => InterfaceHd.Pack is { } pack && PackFile(pack, art).Raster is not null,
        AreaHdFontSource.ProjectFile => variant.File is { } file && ProjectFile(file, variant.Weight) is not null,
        _ => true,
    };

    private bool Opens(AreaHdFontVariant variant, List<string> said)
    {
        switch (variant.Source)
        {
            case AreaHdFontSource.Original: return true;
            case AreaHdFontSource.PackFrames: return InterfaceHd.Pack is not null;
            case AreaHdFontSource.PackFile:
                if (InterfaceHd.Pack is not { } pack) return false;
                var (raster, status) = PackFile(pack, _art);
                if (raster is null) said.Add($"{variant.Id}: {(status == HdPackFontStatus.Found ? "the text engine refused it" : status)}");
                return (_file = raster) is not null;
            case AreaHdFontSource.ProjectFile:
                if (variant.File is not { } file) return false;
                if ((_file = ProjectFile(file, variant.Weight)) is null) said.Add(variant.Id + ": no file");
                return _file is not null;
            default: throw new ArgumentOutOfRangeException(nameof(variant));
        }
    }

    private static (AreaHdFontRaster? Raster, HdPackFontStatus Status) PackFile(HdPack pack, int art)
    {
        if (!ReferenceEquals(_packFilesOf, pack)) { _packFilesOf = pack; PackFiles.Clear(); }
        if (PackFiles.TryGetValue(art, out var known)) return known;
        var read = HdPackFonts.Open(pack).Read(art);
        return PackFiles[art] = (read.Data is { } data ? AreaHdFontRaster.Open(data, null) : null, read.Status);
    }

    private static AreaHdFontRaster? ProjectFile(AreaHdFontFile file, int? weight)
    {
        if (ProjectFiles.TryGetValue((file.PackagedName, weight), out var known)) return known;
        return ProjectFiles[(file.PackagedName, weight)] = AreaHdTextFont.ReadFile(file.Folder, file.FileName, file.PackagedName) is { } data ? AreaHdFontRaster.Open(data, weight) : null;
    }

    // Once per place and state: several windows read the same font.
    private void Tell(string line)
    {
        if (Told.TryGetValue(_art, out var told) && told == line) return;
        Told[_art] = line;
        GD.Print(line);
    }

    private static string? Character(int frame, AreaHdFontVariant variant)
    {
        var value = frame + AreaArtFont.FirstFrameCharacter;
        if (value is < 32 or 0x7F or > 255) return null;
        var character = AreaHdText.Cp1252(value);
        return character is >= '\u007F' and <= '\u009F' || variant.FromFallback.Contains(character) ? null : character.ToString();
    }

    private AreaHdPlaceGlyph? Make(int frame, AreaHdFontVariant variant, AreaHdFontRaster file)
    {
        if (frame < 0 || frame >= _frames.Count || Character(frame, variant) is not { } character) return null;
        var size = (int)Math.Round(variant.Em * Raster);
        if (file.Shape(character, size) is not { } shaped) return null;
        var (picture, offset) = file.Picture(size, shaped.Index, shaped.Font);
        if (picture is null) return null;
        var (width, height) = (picture.GetWidth(), picture.GetHeight());
        var pixels = picture.GetData();
        var cover = new byte[width * height];
        for (var i = 0; i < cover.Length; i++) cover[i] = pixels[i * 4 + 3];
        var top = (int)Math.Round((_baseLine + variant.Lower) * Raster) + offset.Y;
        var left = offset.X + (variant.OwnSteps ? 0 : AreaHdFontPictures.InkShift(_frames[frame], cover, width, height, offset.X, top, Raster));
        for (var i = 0; i < cover.Length; i++) MemoryMarshal.Cast<byte, uint>(pixels.AsSpan())[i] = cover[i] == 0 ? 0 : 0xFF000000u | cover[i] * 0x010101u;
        return new(pixels, width, height, left, top);
    }
}
