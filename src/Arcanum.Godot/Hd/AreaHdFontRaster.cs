using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>Draws single characters of a font file with Godot's text server: unhinted, without kerning or ligatures, with lining figures. One object holds one file at one weight.</summary>
internal sealed class AreaHdFontRaster
{
    private const int ProbeSize = 32;
    private readonly TextServer _server;
    // Held so that the server's font outlives the object that made it.
    private readonly FontVariation _variation;
    // The one font of the file: the variation names no others to fall back on.
    private readonly Rid _font;
    private readonly Godot.Collections.Array<Rid> _fonts;
    private readonly Godot.Collections.Dictionary _features;

    private AreaHdFontRaster(TextServer server, FontFile file, int? weight)
    {
        _server = server;
        _variation = new FontVariation { BaseFont = file };
        if (weight is { } set) _variation.VariationOpentype = new() { [(long)server.NameToTag("wght")] = (double)set };
        _font = file.FindVariation(_variation.VariationOpentype);
        _fonts = [_font];
        _features = new() { [(long)server.NameToTag("lnum")] = 1L, [(long)server.NameToTag("liga")] = 0L, [(long)server.NameToTag("clig")] = 0L, [(long)server.NameToTag("kern")] = 0L };
    }

    /// <summary>What a test asks the engine with, beside the reader.</summary>
    internal (TextServer Server, FontVariation Variation, Rid Font, Godot.Collections.Dictionary Features) EngineForSelfTest => (_server, _variation, _font, _features);

    /// <summary>Reads a font file; null when the text server cannot use it.</summary>
    public static AreaHdFontRaster? Open(byte[] data, int? weight)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length < 12 || TextServerManager.GetPrimaryInterface() is not { } server) return null;
        var file = new FontFile
        {
            Data = data, Hinting = TextServer.Hinting.None, SubpixelPositioning = TextServer.SubpixelPositioning.Disabled,
            Antialiasing = TextServer.FontAntialiasing.Gray, GenerateMipmaps = false, ForceAutohinter = false,
            // Without this the engine draws a character the file lacks, or a whole file it cannot read, in a font of the system.
            AllowSystemFallback = false,
        };
        var raster = new AreaHdFontRaster(server, file, weight);
        // A file the engine cannot read still has an id; only a letter with ink tells it apart.
        return new[] { "H", "a", "0" }.Any(raster.Draws) ? raster : null;
    }

    private bool Draws(string letter) => Shape(letter, ProbeSize) is { } glyph && Picture(ProbeSize, glyph.Index, glyph.Font).Picture is not null;

    /// <summary>The glyph of a text of one character at <paramref name="size"/> pixels per em; null when the file has none.</summary>
    public (int Index, double Advance, Rid Font)? Shape(string text, int size)
    {
        var shaped = _server.CreateShapedText();
        try
        {
            _server.ShapedTextAddString(shaped, text, _fonts, size, _features, "en");
            _server.ShapedTextShape(shaped);
            if (_server.ShapedTextGetGlyphCount(shaped) != 1) return null;
            // The engine gives a glyph only in an array, whose count, index and walk are not safe (ChildNodes). The greatest of one entry is that entry, and asking for it passes the engine a copy on the stack.
            // Asked of the untyped array: in 4.7.2 the typed one never releases what the engine hands it.
            var glyphs = _server.ShapedTextGetGlyphs(shaped);
            var glyph = ((Godot.Collections.Array)glyphs).Max().AsGodotDictionary();
            GC.KeepAlive(glyphs);
            var index = (int)glyph["index"];
            var font = (Rid)glyph["font_rid"];
            // A character no font has comes back as its placeholder box, with its code as the index and no font.
            return index == 0 || font != _font ? null : (index, (double)glyph["advance"], font);
        }
        finally { _server.FreeRid(shaped); }
    }

    /// <summary>Where the picture of a glyph starts, in pixels from the pen (x) and the base line (y, down).</summary>
    public Vector2I Offset(int size, int index, Rid font)
    {
        _server.FontRenderGlyph(font, new Vector2I(size, 0), index);
        var offset = _server.FontGetGlyphOffset(font, new Vector2I(size, 0), index);
        return new((int)offset.X, (int)offset.Y);
    }

    /// <summary>The picture of a glyph (RGBA, the cover in its alpha) and its <see cref="Offset"/>; no picture for a character without ink.</summary>
    public (Image? Picture, Vector2I Offset) Picture(int size, int index, Rid font)
    {
        var offset = Offset(size, index, font);
        var at = new Vector2I(size, 0);
        var uv = _server.FontGetGlyphUVRect(font, at, index);
        var region = new Rect2I((int)uv.Position.X, (int)uv.Position.Y, (int)uv.Size.X, (int)uv.Size.Y);
        if (region.Size.X <= 0 || region.Size.Y <= 0 || _server.FontGetTextureImage(font, at, _server.FontGetGlyphTextureIdx(font, at, index)) is not { } atlas) return (null, offset);
        var picture = atlas.GetRegion(region);
        picture.Convert(Image.Format.Rgba8);
        return (picture, offset);
    }
}
