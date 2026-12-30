using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-UI-070: an art font ready to draw: its layout (<see cref="AreaArtFont"/>, MW4) and its glyph frames, whose textures for
/// each blend (<see cref="AreaArtTextRules.LayerPixels"/>) are made on first use.
/// <para>ARC-DEV-361: with the HD interface on and an active pack that holds a traced coverage frame for a glyph (a 4× entry of the font's ART,
/// see docs/formats/hd-pack.md), the <see cref="AreaArtTextBlend.Coverage"/> texture is that frame, drawn into the same Legacy-size
/// rectangle through its own <see cref="CanvasTexture"/> with bilinear sampling and no mipmaps (ARC-UI-145; interface frames keep trilinear, ARC-UI-112), so
/// the layout, the advances and the blend are the original's and only the glyph's edge is finer. A glyph without an entry, every other blend and
/// everything with the switch off or no pack draw the Legacy frame as before.</para></summary>
public sealed class AreaArtFontFace
{
    private readonly IReadOnlyList<AreaInterfaceFrame> _frames;
    private readonly Dictionary<(int Frame, AreaArtTextBlend Blend), Texture2D?> _textures = [];
    private readonly Dictionary<(int Frame, AreaArtTextBlend Blend), Texture2D?> _hdTextures = [];
    private readonly Dictionary<(int Frame, AreaArtTextBlend Blend, int ScaleMilli), AreaGlyphCopy?> _copies = [];
    private readonly List<int> _copyScales = [];
    private HdPack? _hdFor;
    // ARC-UI-4283: the text font's glyphs while the HD text font is on (the pictures of AreaHdTextFont, one texture per blend; area copies per device scale).
    private readonly bool _hdTextTarget;
    private readonly Dictionary<(int Frame, AreaArtTextBlend Blend), Texture2D?> _hdTextTextures = [];
    private readonly Dictionary<(int Frame, AreaArtTextBlend Blend, int ScaleMilli), AreaGlyphCopy?> _hdTextCopies = [];
    private readonly List<int> _hdTextScales = [];
    private AreaHdTextFont? _hdTextFor;
    // The HD font of the place these frames are the font of (AreaHdFontPlaces); null for every other font.
    private readonly AreaHdPlaceFont? _place;
    private int _placeStamp;
    private readonly Dictionary<(int Frame, AreaArtTextBlend Blend), Texture2D?> _placeTextures = [];
    private readonly Dictionary<(int Frame, AreaArtTextBlend Blend, int ScaleMilli, int Phase), AreaGlyphCopy?> _placeCopies = [];
    private readonly List<int> _placeScales = [];

    // The pictures of the letters past the font among the original's own pixels (AreaArtLetterFont).
    private readonly Dictionary<(int Frame, AreaArtTextBlend Blend), Texture2D?> _letterTextures = [];

    static AreaArtFontFace() => AreaArtLetterFont.Install();

    public AreaArtFontFace(IReadOnlyList<AreaInterfaceFrame> frames)
    {
        _frames = frames ?? throw new ArgumentNullException(nameof(frames));
        Font = new(frames);
        _hdTextTarget = AreaHdText.IsTarget(frames);
        _place = AreaHdPlaceFont.For(frames);
    }

    // ARC-UI-4283: the HD text font's glyph of a frame now, null while the original's glyph draws (HD off, no font file, a face that is not the text font, a character the face lacks).
    private AreaHdTextGlyph? HdTextGlyph(int frame)
    {
        if (!_hdTextTarget || AreaHdText.Source is not AreaHdTextFont { Active: true } font)
        {
            if (_hdTextFor is not null) { _hdTextFor = null; _hdTextTextures.Clear(); _hdTextCopies.Clear(); _hdTextScales.Clear(); }
            return LetterGlyph(frame);
        }
        if (!ReferenceEquals(_hdTextFor, font)) { _hdTextFor = font; _hdTextTextures.Clear(); _hdTextCopies.Clear(); _hdTextScales.Clear(); }
        // a frame the font lacks draws the original's glyph without touching the cache of the others (review)
        if (font.Glyph(frame) is not { Rgba: not null } glyph) return LetterGlyph(frame);
        return glyph;
    }

    // A letter past the font beside HD glyphs, drawn as they are; null for a frame of the font and while the text is in the original's pixels.
    private AreaHdTextGlyph? LetterGlyph(int frame) =>
        AreaArtLetters.Beyond(frame) && AreaArtLetterFont.Smooth(_frames) && AreaArtLetterFont.Hd(_frames)?.Glyph(frame) is { Rgba: not null } glyph ? glyph : null;

    // The same letter beside the original's glyphs: a picture of one pixel to the original's pixel, scaled with them.
    private Texture2D? LetterTexture(int frame, AreaArtTextBlend blend)
    {
        if (_letterTextures.TryGetValue((frame, blend), out var known)) return known;
        Texture2D? texture = null;
        if (AreaArtLetterFont.For(_frames)?.Pixels(frame) is { } art)
        {
            using HeldImage image = Image.CreateFromData(art.Width, art.Height, false, Image.Format.Rgba8, AreaArtTextRules.LayerPixels(art.Rgba, blend));
            texture = ImageTexture.CreateFromImage(image);
        }
        return _letterTextures[(frame, blend)] = texture;
    }

    public AreaArtFont Font { get; }

    // The place's character from a font file, null while its fallback or the original's glyph draws. Every HD cache of another choice is dropped here.
    private AreaHdPlaceGlyph? PlaceGlyph(int frame, AreaArtTextBlend blend)
    {
        if (_place is not { } place) return null;
        place.Drawn();
        if (_placeStamp != place.Stamp)
        {
            _placeStamp = place.Stamp;
            _placeTextures.Clear(); _placeCopies.Clear(); _placeScales.Clear();
            _hdTextures.Clear(); _copies.Clear(); _copyScales.Clear();
        }
        return blend is AreaArtTextBlend.Coverage or AreaArtTextBlend.Additive ? place.Picture(frame) : null;
    }

    // How the pack's frames of this font are drawn: a place's own way, plain for every other font, null when the place draws the original's font.
    private (float Gain, int HazeCut)? PackLook => _place is { } place ? place.Redrawn : (1f, 0);

    public IReadOnlyList<AreaInterfaceFrame> Frames => _frames;

    /// <summary>A glyph frame's texture for <paramref name="blend"/>; null for an empty frame.</summary>
    public Texture2D? Texture(int frame, AreaArtTextBlend blend)
    {
        // ARC-UI-4283: the text font with the HD text font on.
        if (HdTextGlyph(frame) is { } text) return HdTextTexture(frame, blend, text);
        if (AreaArtLetters.Beyond(frame)) return LetterTexture(frame, blend);
        if (PlaceGlyph(frame, blend) is { } own) return PlaceTexture(frame, blend, own);
        // ARC-UI-2795: the additive blend (the inventory windows' counts, font flag 0x10) draws the same HD coverage frame, as the glyph pixel added instead of covering.
        if (blend is AreaArtTextBlend.Coverage or AreaArtTextBlend.Additive && HdTexture(frame, blend) is { } hd) return hd;
        if (_textures.TryGetValue((frame, blend), out var known)) return known;
        var art = _frames[frame];
        var texture = art.Width > 0 && art.Height > 0
            ? ImageTexture.CreateFromImage(Image.CreateFromData(art.Width, art.Height, false, Image.Format.Rgba8, AreaArtTextRules.LayerPixels(art.Rgba, blend)))
            : null;
        _textures[(frame, blend)] = texture;
        return texture;
    }

    /// <summary>Where a character drawn from a place's font file lies, in original pixels from the frame's own corner; null when another glyph draws, which fills its frame.</summary>
    public Rect2? PlaceBox(int frame, AreaArtTextBlend blend)
    {
        const float raster = AreaHdPlaceFont.Raster;
        if (AreaArtLetters.Beyond(frame)) return null;
        return PlaceGlyph(frame, blend) is { } own ? new Rect2(own.Left / raster, own.Top / raster, own.Width / raster, own.Height / raster) : null;
    }

    // Drawn only where the layout is not the Steamwoven one, as the text font's below.
    private Texture2D PlaceTexture(int frame, AreaArtTextBlend blend, AreaHdPlaceGlyph glyph)
    {
        if (_placeTextures.TryGetValue((frame, blend), out var known) && known is not null) return known;
        using HeldImage image = Image.CreateFromData(glyph.Width, glyph.Height, false, Image.Format.Rgba8, AreaArtTextRules.LayerPixels(glyph.Rgba, blend));
        image.Value.GenerateMipmaps();
        Texture2D texture = new CanvasTexture { DiffuseTexture = ImageTexture.CreateFromImage(image), TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps };
        _placeTextures[(frame, blend)] = texture;
        return texture;
    }

    // A place's character at the device's size. Its rows lie as the redrawn frames' do (a frame's height rounded to whole device pixels), so a line in which the fallback draws some of the
    // characters has one base line; its columns take the fraction of a device pixel the pen stands at, in quarters, so the gaps between the letters stay even.
    private AreaGlyphCopy? PlaceCopy(int frame, AreaArtTextBlend blend, float deviceScale, int phase, AreaHdPlaceGlyph glyph)
    {
        if (deviceScale <= 0f || _place?.Drawn() is not { } look) return null;
        var milli = (int)Math.Round(deviceScale * 1000f);
        Used(_placeScales, milli, dropped => { foreach (var key in _placeCopies.Keys.Where(key => key.ScaleMilli == dropped).ToArray()) _placeCopies.Remove(key); });
        if (_placeCopies.TryGetValue((frame, blend, milli, phase), out var known)) return known;
        AreaGlyphCopy? copy = null;
        var lines = _frames[frame].Height;
        var rows = InterfaceResample.PixelSize(1, lines, milli / 1000.0).Height;
        if (lines > 0 && rows > 0)
        {
            double stepX = AreaHdPlaceFont.Raster / (milli / 1000.0), stepY = AreaHdPlaceFont.Raster * lines / (double)rows, shift = phase / (double)Phases;
            int left = (int)Math.Floor(glyph.Left / stepX + shift), right = (int)Math.Ceiling((glyph.Left + glyph.Width) / stepX + shift);
            int top = (int)Math.Floor(glyph.Top / stepY), bottom = (int)Math.Ceiling((glyph.Top + glyph.Height) / stepY);
            var pixels = AreaArtTextRules.Strengthen(AreaHdFontPictures.Sample(AreaArtTextRules.LayerPixels(glyph.Rgba, blend), glyph.Width, glyph.Height,
                (left - shift) * stepX - glyph.Left, top * stepY - glyph.Top, stepX, stepY, right - left, bottom - top), look.Gain);
            using HeldImage image = Image.CreateFromData(right - left, bottom - top, false, Image.Format.Rgba8, pixels);
            copy = new AreaGlyphCopy(new CanvasTexture { DiffuseTexture = ImageTexture.CreateFromImage(image), TextureFilter = CanvasItem.TextureFilterEnum.Linear }, right - left, bottom - top, left, top);
        }
        _placeCopies[(frame, blend, milli, phase)] = copy;
        return copy;
    }

    /// <summary>The parts of a device pixel a place's character is made for.</summary>
    public const int Phases = 4;

    // The three scales used last are kept; the one in use moves to the end.
    private static void Used(List<int> scales, int milli, Action<int> drop)
    {
        if (!scales.Remove(milli) && scales.Count >= 3) { drop(scales[0]); scales.RemoveAt(0); }
        scales.Add(milli);
    }

    private Texture2D? HdTextTexture(int frame, AreaArtTextBlend blend, AreaHdTextGlyph glyph)
    {
        if (_hdTextTextures.TryGetValue((frame, blend), out var known)) return known;
        var (width, height) = (glyph.Metrics.CellWidth * AreaHdTextFont.Raster, glyph.Height * AreaHdTextFont.Raster);
        using HeldImage image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, AreaArtTextRules.LayerPixels(glyph.Rgba!, blend));
        // Drawn only where the layout is not the Steamwoven one (the area copy below draws the Steamwoven one): a mip chain keeps the tenfold picture from aliasing.
        image.Value.GenerateMipmaps();
        Texture2D texture = new CanvasTexture { DiffuseTexture = ImageTexture.CreateFromImage(image), TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps };
        _hdTextTextures[(frame, blend)] = texture;
        return texture;
    }

    /// <summary>True when <paramref name="frame"/> draws its HD coverage frame now (the switch is on and the pack holds a valid entry).</summary>
    public bool IsHd(int frame) => HdTextGlyph(frame) is not null || !AreaArtLetters.Beyond(frame) && (PlaceGlyph(frame, AreaArtTextBlend.Coverage) is not null || HdTexture(frame, AreaArtTextBlend.Coverage) is not null);

    // The glyph's HD frame as a premultiplied coverage layer (the HD pixels are grey with alpha 255 on ink: LayerPixels gives (w, w, w, w)),
    // decoded once per pack and frame; null while Legacy draws. Dropped when the pack or the switch changes.
    private Texture2D? HdTexture(int frame, AreaArtTextBlend blend)
    {
        if (!HdPackNow(out var pack)) return null;
        if (_hdTextures.TryGetValue((frame, blend), out var known)) return known;
        Texture2D? texture = null;
        if (HdLayer(pack, frame, blend) is { } layer)
        {
            using HeldImage image = Image.CreateFromData(layer.Width, layer.Height, false, Image.Format.Rgba8, layer.Pixels);
            // ARC-UI-145: bilinear, no mipmaps. The mip chain of a 4× glyph blurred the edge at the sheet's and the windows' scales (2.5-3.5 here),
            // where one level down is a quarter of the detail; the owner chose this over trilinear, nearest and a sharper trace by comparing them on screen.
            texture = new CanvasTexture { DiffuseTexture = ImageTexture.CreateFromImage(image), TextureFilter = CanvasItem.TextureFilterEnum.Linear };
        }
        _hdTextures[(frame, blend)] = texture;
        return texture;
    }

    // The pack the HD glyphs come from now, false (and every HD cache dropped once) while Legacy draws or the pack changed.
    private bool HdPackNow(out HdPack pack)
    {
        if (!InterfaceHd.Enabled || _hdTextTarget && AreaHdText.Original || InterfaceHd.Pack is not { } active)
        {
            if (_hdFor is not null) { _hdFor = null; _hdTextures.Clear(); _copies.Clear(); _copyScales.Clear(); }
            pack = null!;
            return false;
        }
        if (!ReferenceEquals(_hdFor, active)) { _hdFor = active; _hdTextures.Clear(); _copies.Clear(); _copyScales.Clear(); }
        pack = active;
        return true;
    }

    private (int Width, int Height, byte[] Pixels)? HdLayer(HdPack pack, int frame, AreaArtTextBlend blend)
    {
        var art = _frames[frame];
        if (PackLook is not { } look || art.Hd is not { } query || art.Width <= 0 || art.Height <= 0
            || pack.ResolveSprite(query, art.Rgba) is not { Status: HdFrameStatus.Hd, Rgba: { } rgba } result) return null;
        var pixels = AreaArtTextRules.LayerPixels(rgba, blend);
        if (look.HazeCut > 0) for (var i = 0; i < pixels.Length; i++) pixels[i] = AreaHdFontPictures.WithoutHaze(pixels[i], look.HazeCut);
        return (result.Width, result.Height, pixels);
    }

    /// <summary>ARC-RENDER-2939: one glyph's area-averaged copy at a device scale: the texture, its size in device pixels (drawn 1:1) and its corner from the frame's own.</summary>
    public readonly record struct AreaGlyphCopy(Texture2D Texture, int Width, int Height, int Left = 0, int Top = 0);

    /// <summary>ARC-RENDER-2939: below 0.4 of the HD frame's pixels (the Steamwoven step x1/3) the HD glyph of the Coverage or Additive blend is an area-averaged copy of the pack frame at the exact
    /// device size (the Legacy size times <paramref name="deviceScale"/>, each edge rounded), made once per scale and blend and kept for the three most recently used scales (the pack frame's average of the same
    /// box filter as the direct frames' copies, ARC-RENDER-3002, made here on the main thread because a glyph is a few hundred pixels); null when the glyph draws as before (no HD entry, another blend, the scale
    /// at or above the bound, a frame that is not the pack's scale times the Legacy one).</summary>
    public AreaGlyphCopy? AreaCopy(int frame, AreaArtTextBlend blend, float deviceScale, int phase = 0)
    {
        // ARC-UI-4283: the HD text font's glyph at every Steamwoven step is the area average of its tenfold picture at the exact device size (a box filter, no bilinear skip of texels).
        if (HdTextGlyph(frame) is { } text) return HdTextCopy(frame, blend, deviceScale, text);
        if (AreaArtLetters.Beyond(frame)) return null;
        if (PlaceGlyph(frame, blend) is { } own) return PlaceCopy(frame, blend, deviceScale, phase, own);
        var strength = PackLook?.Gain ?? 1f;
        if (blend is not (AreaArtTextBlend.Coverage or AreaArtTextBlend.Additive) || !HdPackNow(out var pack)
            || !(strength > 1f ? deviceScale > 0f : AreaArtTextRules.NeedsAreaCopy(deviceScale, pack.Scale))) return null;
        var milli = (int)Math.Round(deviceScale * 1000f);
        // Least recently used: the scale drawn now moves to the end, so a scale in use is not the one dropped.
        var at = _copyScales.IndexOf(milli);
        if (at >= 0 && at != _copyScales.Count - 1) { _copyScales.RemoveAt(at); _copyScales.Add(milli); }
        if (_copies.TryGetValue((frame, blend, milli), out var known)) return known;
        if (at < 0)
        {
            // The last three scales stay (a frame shared by two views at different scales does not rebuild on every draw).
            if (_copyScales.Count >= 3)
            {
                var drop = _copyScales[0];
                _copyScales.RemoveAt(0);
                foreach (var key in _copies.Keys.Where(key => key.ScaleMilli == drop).ToArray()) _copies.Remove(key);
            }
            _copyScales.Add(milli);
        }
        AreaGlyphCopy? copy = null;
        var art = _frames[frame];
        if (HdLayer(pack, frame, blend) is { } layer && layer.Width == art.Width * pack.Scale && layer.Height == art.Height * pack.Scale)
        {
            var (width, height) = InterfaceResample.PixelSize(art.Width, art.Height, milli / 1000.0);
            if (width >= 1 && height >= 1)
            {
                var pixels = AreaArtTextRules.Strengthen(AreaArtTextRules.AreaAverage(layer.Pixels, layer.Width, layer.Height, width, height), strength);
                using HeldImage image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
                // Drawn 1:1, so the filter only decides a sub-pixel offset of the window's origin: linear, not nearest (as the direct frames' copies at a fractional device scale).
                copy = new AreaGlyphCopy(new CanvasTexture { DiffuseTexture = ImageTexture.CreateFromImage(image), TextureFilter = CanvasItem.TextureFilterEnum.Linear }, width, height);
            }
        }
        _copies[(frame, blend, milli)] = copy;
        return copy;
    }

    private AreaGlyphCopy? HdTextCopy(int frame, AreaArtTextBlend blend, float deviceScale, AreaHdTextGlyph glyph)
    {
        if (deviceScale <= 0f) return null;
        var milli = (int)Math.Round(deviceScale * 1000f);
        var at = _hdTextScales.IndexOf(milli);
        if (at >= 0 && at != _hdTextScales.Count - 1) { _hdTextScales.RemoveAt(at); _hdTextScales.Add(milli); }
        if (_hdTextCopies.TryGetValue((frame, blend, milli), out var known)) return known;
        if (at < 0)
        {
            if (_hdTextScales.Count >= 3)
            {
                var drop = _hdTextScales[0];
                _hdTextScales.RemoveAt(0);
                foreach (var key in _hdTextCopies.Keys.Where(key => key.ScaleMilli == drop).ToArray()) _hdTextCopies.Remove(key);
            }
            _hdTextScales.Add(milli);
        }
        var (cellWidth, cellHeight) = (glyph.Metrics.CellWidth, glyph.Height);
        var (width, height) = InterfaceResample.PixelSize(cellWidth, cellHeight, milli / 1000.0);
        AreaGlyphCopy? copy = null;
        if (width >= 1 && height >= 1)
        {
            var layer = AreaArtTextRules.LayerPixels(glyph.Rgba!, blend);
            using HeldImage image = Image.CreateFromData(width, height, false, Image.Format.Rgba8,
                AreaArtTextRules.AreaAverage(layer, cellWidth * AreaHdTextFont.Raster, cellHeight * AreaHdTextFont.Raster, width, height));
            copy = new AreaGlyphCopy(new CanvasTexture { DiffuseTexture = ImageTexture.CreateFromImage(image), TextureFilter = CanvasItem.TextureFilterEnum.Linear }, width, height);
        }
        _hdTextCopies[(frame, blend, milli)] = copy;
        return copy;
    }
}

/// <summary>
/// ARC-UI-070: the one art-font text draw of the viewer's windows, with the original's blend (ledger MW31): a canvas made ready by
/// <see cref="Prepare"/> draws in premultiplied alpha, so a glyph drawn with its blend's texture and the font's colour covers, adds to
/// or replaces what the canvas drew under it as the software art renderer 0x505EB0 does, in the order of the canvas's draws. Every other
/// draw of a prepared canvas must be opaque or fully transparent with black transparent pixels (as the art decoder makes them).
/// </summary>
public static class AreaArtTextDraw
{
    private static CanvasItemMaterial? _material;

    /// <summary>Gives <paramref name="canvas"/> the premultiplied-alpha material the text draw needs.</summary>
    public static void Prepare(CanvasItem canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        canvas.Material = _material ??= new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };
    }

    public static bool Prepared(CanvasItem canvas) => _material is not null && ReferenceEquals(canvas.Material, _material);

    /// <summary>Placed glyphs (their x from the text's left edge) from (x, y) in <paramref name="colour"/>; <paramref name="alpha"/> (ARC-DEV-156,
    /// the floaters' fade) scales the draw's effect on the canvas under it, as the original's art blit with an opacity does.
    /// ARC-UI-2795: <paramref name="scale"/> (a window drawn larger than the original's 1:1) enlarges the glyphs and their advances alike.
    /// ARC-RENDER-2939: <paramref name="drawSetScale"/> is the scale a caller has set with <c>DrawSetTransform</c> on <paramref name="canvas"/> (the floaters and bubbles); the node's own transform does not hold it, and it only picks the glyph's area copy.</summary>
    public static void Glyphs(CanvasItem canvas, AreaArtFontFace face, IEnumerable<(int X, AreaArtGlyph Glyph)> placed, int x, int y,
        (byte R, byte G, byte B) colour, AreaArtTextBlend blend = AreaArtTextBlend.Coverage, byte alpha = byte.MaxValue, float scale = 1f, float drawSetScale = 1f)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(placed);
        if (!Prepared(canvas)) throw new InvalidOperationException("ARC-UI-070: the canvas is not prepared for art text");
        // Premultiplied: the colour and the alpha both carry the opacity.
        var opacity = alpha / 255f;
        var tint = new Color(colour.R / 255f * opacity, colour.G / 255f * opacity, colour.B / 255f * opacity, opacity);
        var (unit, origin) = DeviceUnit(canvas, drawSetScale);
        var held = Held(canvas);
        foreach (var (gx, glyph) in placed)
        {
            var pen = x + (gx + glyph.Sub / (float)AreaArtGlyph.Fine) * scale;
            // A place's font file: the copy is made for the quarter of a device pixel the pen stands at, and its corner may lie outside the original's frame.
            if (face.PlaceBox(glyph.Frame, blend) is { } box)
            {
                if (unit > 0f)
                {
                    var quarters = (int)MathF.Round((origin.X + pen * unit) * AreaArtFontFace.Phases);
                    var phase = (quarters % AreaArtFontFace.Phases + AreaArtFontFace.Phases) % AreaArtFontFace.Phases;
                    if (face.AreaCopy(glyph.Frame, blend, scale * unit, phase) is not { } made) continue;
                    var corner = new Vector2((quarters - phase) / AreaArtFontFace.Phases + made.Left, MathF.Round(origin.Y + y * unit) + made.Top);
                    held.Add(made.Texture);
                    canvas.DrawTextureRect(made.Texture, new Rect2((corner - origin) / unit, new Vector2(made.Width, made.Height) / unit), false, tint);
                }
                else if (face.Texture(glyph.Frame, blend) is { } whole)
                {
                    held.Add(whole);
                    canvas.DrawTextureRect(whole, new Rect2(pen + box.Position.X * scale, y + box.Position.Y * scale, box.Size.X * scale, box.Size.Y * scale), false, tint);
                }
            }
            // ARC-RENDER-2939: below 0.4 of the HD frame (x1/3) the glyph is the area copy at the exact device size, drawn 1:1 at a whole device pixel (the position is snapped in device space from the node's own origin).
            else if (unit > 0f && face.AreaCopy(glyph.Frame, blend, scale * unit) is { } copy)
            {
                // ARC-UI-4283: the HD text font's glyph sits at a fraction of a pixel (Sub) and may reach left of its pen (OffsetX); an original glyph has neither.
                var left = (MathF.Round(origin.X + (pen + glyph.OffsetX * scale) * unit) - origin.X) / unit;
                var top = (MathF.Round(origin.Y + y * unit) - origin.Y) / unit;
                held.Add(copy.Texture);
                canvas.DrawTextureRect(copy.Texture, new Rect2(left, top, copy.Width / unit, copy.Height / unit), false, tint);
            }
            else if (face.Texture(glyph.Frame, blend) is { } texture)
            {
                held.Add(texture);
                canvas.DrawTextureRect(texture, new Rect2(pen + glyph.OffsetX * scale, y, glyph.Width * scale, glyph.Height * scale), false, tint);
            }
        }
    }

    // ARC-UI-4914: a canvas that draws once keeps only the textures' RIDs in its draw commands, so a glyph texture the face's caches let go (the area copies keep the last three scales) leaves a
    // solid rectangle where the text was (the prompt strip's). The canvas holds the textures of its latest draw in a meta of its own: they are released with the canvas itself, natively, not with a
    // collection of its wrapper. The set restarts with the first call of a new process frame (the counter advances in a hidden window too); the ids only deduplicate, they hold nothing.
    private static readonly StringName HeldMeta = "art_text_held_textures";
    private sealed class HeldIds { public long Frame = -1; public bool Stale; public WeakReference<Godot.Collections.Array<Texture2D>>? Array; public readonly HashSet<ulong> Seen = []; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CanvasItem, HeldIds> _heldIds = new();

    // The meta is read only when a texture is new to this frame's draw (once per distinct texture, not per glyph or per call), and no managed wrapper of the array is kept, so the canvas's free releases the textures.
    private readonly record struct Hold(CanvasItem Canvas, HeldIds Ids)
    {
        public void Add(Texture2D texture)
        {
            if (!Ids.Seen.Add(texture.GetInstanceId())) return;
            // The array's wrapper is cached per canvas weakly (no GetMeta and no new wrapper per texture while it lives, and no pin on the textures once the canvas is freed).
            if (Ids.Array is null || !Ids.Array.TryGetTarget(out var textures))
            {
                if (Canvas.HasMeta(HeldMeta)) textures = Canvas.GetMeta(HeldMeta).As<Godot.Collections.Array<Texture2D>>();
                else Canvas.SetMeta(HeldMeta, textures = []);
                Ids.Array = new(textures);
            }
            if (Ids.Stale) { textures.Clear(); Ids.Stale = false; }
            textures.Add(texture);
        }
    }

    private static Hold Held(CanvasItem canvas)
    {
        var ids = _heldIds.GetOrCreateValue(canvas);
        long frame = (long)Engine.GetProcessFrames();
        if (ids.Frame != frame) { ids.Frame = frame; ids.Seen.Clear(); ids.Stale = true; }
        return new(canvas, ids);
    }

    /// <summary>ARC-RENDER-2939: the device pixels per drawn unit of <paramref name="canvas"/> while the Steamwoven layout is on (its canvas and viewport scale, as the inventory area's DeviceScale, times
    /// <paramref name="drawSetScale"/>) and the device position of its origin; (0, zero) otherwise, which keeps the whole-number layout and the Original mode on the bilinear glyph they drew before.</summary>
    private static (float Unit, Vector2 Origin) DeviceUnit(CanvasItem canvas, float drawSetScale)
    {
        if (!AreaGameBarPanel.SteamwovenOn) return (0f, Vector2.Zero);
        if (!canvas.IsInsideTree()) return (drawSetScale, Vector2.Zero);
        var device = canvas.GetViewport().GetStretchTransform() * canvas.GetGlobalTransformWithCanvas();
        return (drawSetScale * device.Scale.X, device.Origin);
    }

    /// <summary>One line of text from (x, y) in <paramref name="colour"/>.</summary>
    public static void Text(CanvasItem canvas, AreaArtFontFace face, string text, int x, int y, (byte R, byte G, byte B) colour,
        AreaArtTextBlend blend = AreaArtTextBlend.Coverage, byte alpha = byte.MaxValue, float scale = 1f, float drawSetScale = 1f, int fitWidth = 0) => Glyphs(canvas, face, face.Font.Layout(text, fitWidth), x, y, colour, blend, alpha, scale, drawSetScale);
}
