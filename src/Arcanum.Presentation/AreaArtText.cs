using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-070: how a glyph of an art font meets the screen (ledger MW31). The text draw 0x535570 hands each glyph to the art blit
/// 0x502360 with the font's colour and blit flags 0x2000, plus 0x10 for font flag 0x100 and 0x200 when font flag 0x80 is clear; without
/// a hardware surface the software art renderer 0x505EB0 draws it, and a glyph pixel of palette index 0 is skipped.
/// </summary>
public enum AreaArtTextBlend
{
    /// <summary>Neither font flag 0x80 nor 0x100 (every font the menus and the dialog box make): the glyph pixel's red level is its cover
    /// a; each channel of the screen becomes screen + (colour − screen) × a / 256, rounded down.</summary>
    Coverage,
    /// <summary>Font flag 0x100 (the brown pass of the menu's Morph30 set, MW3): the glyph pixel times the colour, channel by channel
    /// (rounded down), is added to the screen and held at the channel's top.</summary>
    Additive,
    /// <summary>Font flag 0x80 without 0x100: the glyph pixel times the colour replaces the screen.</summary>
    Multiply,
}

/// <summary>
/// ARC-UI-070: the original's text blend (ledger MW31) as arithmetic on 8-bit channels, the precision of the original's 24- and 32-bit
/// screens (a 16-bit screen does the same on its 5- and 6-bit fields), and the glyph pixels that give the same result on a
/// premultiplied-alpha canvas: the drawn colour times the pixel plus the screen times one minus the pixel's alpha. Godot-free.
/// </summary>
public static class AreaArtTextRules
{
    public const int AdditiveFontFlag = 0x100, OpaqueFontFlag = 0x80;

    /// <summary>ARC-RENDER-2939: an HD glyph frame drawn at a smaller share of its own pixels than this (0.4: the Steamwoven step x1/3 is 0.3, x1/2 is 0.45) is drawn from an area-averaged copy at the exact device size,
    /// 1:1; at this share and above (x1/2 = 0.45, x2/3 = 0.6, x1 = 0.9) the glyph keeps the owner's bilinear sample without mipmaps (ARC-UI-145, owner decision 2026-11-21: x1/2 stays as it is).</summary>
    public const float AreaCopyBelow = 0.4f;

    /// <summary>ARC-RENDER-2939: true when an HD glyph frame of a pack of <paramref name="packScale"/> (4 for the 4× pack), drawn at <paramref name="deviceScale"/> device px per original px, is below
    /// <see cref="AreaCopyBelow"/> of its own pixels and so takes the area copy. A thousandth of slack keeps a share of exactly 0.4 on the bilinear side.</summary>
    public static bool NeedsAreaCopy(float deviceScale, int packScale) =>
        deviceScale > 0f && packScale >= 2 && deviceScale / packScale < AreaCopyBelow - 0.001f;

    /// <summary>The cover of a glyph layer times <paramref name="strength"/>, at most full: a thin stroke that the averaging made pale is drawn in its full colour again and its soft edge gets narrower;
    /// what is empty stays empty, so no glyph grows. The array itself is changed and returned (ARC-UI-5970).</summary>
    public static byte[] Strengthen(byte[] layer, float strength)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (!float.IsFinite(strength) || strength < 1f) throw new ArgumentOutOfRangeException(nameof(strength));
        if (strength > 1f)
            for (var i = 0; i < layer.Length; i++) layer[i] = (byte)Math.Min(255f, MathF.Round(layer[i] * strength));
        return layer;
    }

    /// <summary>ARC-RENDER-2939: the pixels of a glyph layer (<see cref="LayerPixels"/>, premultiplied, so every channel averages linearly) of <paramref name="width"/> × <paramref name="height"/> averaged over the area each
    /// pixel of a <paramref name="targetWidth"/> × <paramref name="targetHeight"/> picture covers: the exact box filter for a whole ratio and the area-weighted one otherwise; each channel rounded to the nearest.</summary>
    public static byte[] AreaAverage(ReadOnlySpan<byte> layer, int width, int height, int targetWidth, int targetHeight)
    {
        if (width < 1 || height < 1 || targetWidth < 1 || targetHeight < 1) throw new ArgumentOutOfRangeException(nameof(width));
        if (layer.Length != width * height * 4) throw new ArgumentException("layer RGBA size", nameof(layer));
        var output = new byte[targetWidth * targetHeight * 4];
        double fx = (double)width / targetWidth, fy = (double)height / targetHeight;
        Span<double> sum = stackalloc double[4];
        for (var ty = 0; ty < targetHeight; ty++)
        {
            double y0 = ty * fy, y1 = y0 + fy;
            for (var tx = 0; tx < targetWidth; tx++)
            {
                double x0 = tx * fx, x1 = x0 + fx;
                sum.Clear();
                for (var sy = (int)y0; sy < Math.Min(height, (int)Math.Ceiling(y1)); sy++)
                {
                    var wy = Math.Min(sy + 1, y1) - Math.Max(sy, y0);
                    for (var sx = (int)x0; sx < Math.Min(width, (int)Math.Ceiling(x1)); sx++)
                    {
                        var w = wy * (Math.Min(sx + 1, x1) - Math.Max(sx, x0));
                        var at = (sy * width + sx) * 4;
                        for (var c = 0; c < 4; c++) sum[c] += w * layer[at + c];
                    }
                }
                var area = fx * fy;
                for (var c = 0; c < 4; c++) output[(ty * targetWidth + tx) * 4 + c] = (byte)Math.Min(255, Math.Round(sum[c] / area));
            }
        }
        return output;
    }

    /// <summary>The blend of a font's flags (0x535570: flag 0x100 makes the blit additive whatever else is set, 0x505EB0).</summary>
    public static AreaArtTextBlend Blend(int fontFlags) => (fontFlags & AdditiveFontFlag) != 0 ? AreaArtTextBlend.Additive
        : (fontFlags & OpaqueFontFlag) != 0 ? AreaArtTextBlend.Multiply : AreaArtTextBlend.Coverage;

    /// <summary>The original's result for one screen pixel under one glyph pixel (r, g, b, a of the decoded frame: a 0 is palette index 0,
    /// which leaves the screen).</summary>
    public static (byte R, byte G, byte B) Apply((byte R, byte G, byte B) screen, (byte R, byte G, byte B, byte A) glyph,
        (byte R, byte G, byte B) colour, AreaArtTextBlend blend)
    {
        if (glyph.A == 0) return screen;
        return blend switch
        {
            // The cover table 0x739EA0 holds red × 255 / red's top (255 on an 8-bit field), rounded down.
            AreaArtTextBlend.Coverage => (Mix(screen.R, colour.R, glyph.R), Mix(screen.G, colour.G, glyph.R), Mix(screen.B, colour.B, glyph.R)),
            AreaArtTextBlend.Additive => (Add(screen.R, glyph.R, colour.R), Add(screen.G, glyph.G, colour.G), Add(screen.B, glyph.B, colour.B)),
            AreaArtTextBlend.Multiply => (Times(glyph.R, colour.R), Times(glyph.G, colour.G), Times(glyph.B, colour.B)),
            _ => throw new ArgumentOutOfRangeException(nameof(blend)),
        };
    }

    // The difference times the cover, shifted right by 8 as a signed value (rounded down), then added back.
    private static byte Mix(byte screen, byte colour, byte cover) => (byte)(screen + ((colour - screen) * cover >> 8));

    // The product table 0x739EA4: i × j / the channel's top, rounded down.
    private static byte Times(byte glyph, byte colour) => (byte)(glyph * colour / 255);

    private static byte Add(byte screen, byte glyph, byte colour) => (byte)Math.Min(255, screen + Times(glyph, colour));

    /// <summary>The pixels of a glyph frame (RGBA, palette index 0 transparent) for a premultiplied-alpha canvas drawn with the font's
    /// colour: the cover a as (w, w, w, w) for <see cref="AreaArtTextBlend.Coverage"/>, w = a × 255 / 256 rounded (the original mixes
    /// by a / 256, the canvas by w / 255), the glyph with alpha 0 for
    /// <see cref="AreaArtTextBlend.Additive"/> and the glyph itself for <see cref="AreaArtTextBlend.Multiply"/>; the result is
    /// <see cref="Apply"/>'s within one level.</summary>
    public static byte[] LayerPixels(ReadOnlySpan<byte> rgba, AreaArtTextBlend blend)
    {
        if (rgba.Length % 4 != 0) throw new ArgumentException("ARC-UI-070: RGBA pixels come in fours", nameof(rgba));
        var pixels = new byte[rgba.Length];
        for (var i = 0; i < rgba.Length; i += 4)
        {
            if (rgba[i + 3] == 0) continue;
            switch (blend)
            {
                case AreaArtTextBlend.Coverage:
                    pixels[i] = pixels[i + 1] = pixels[i + 2] = pixels[i + 3] = (byte)((rgba[i] * 255 + 128) / 256);
                    break;
                case AreaArtTextBlend.Additive:
                    (pixels[i], pixels[i + 1], pixels[i + 2]) = (rgba[i], rgba[i + 1], rgba[i + 2]);
                    break;
                case AreaArtTextBlend.Multiply:
                    (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (rgba[i], rgba[i + 1], rgba[i + 2], byte.MaxValue);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(blend));
            }
        }
        return pixels;
    }

    /// <summary>ARC-UI-4032: whether placed glyphs draw any ink (a pixel the coverage blend does not leave alone) at (<paramref name="x"/>,
    /// <paramref name="y"/>) from the text's top left, in the original's own frames.</summary>
    public static bool Inks(IReadOnlyList<AreaInterfaceFrame> frames, IEnumerable<(int X, AreaArtGlyph Glyph)> placed, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(placed);
        foreach (var (left, glyph) in placed)
        {
            var column = x - left;
            if (column < 0 || column >= glyph.Width || y < 0 || y >= glyph.Height) continue;
            // A letter past the original's font has no frame here: its whole cell counts.
            if (AreaArtLetters.Beyond(glyph.Frame)) return true;
            var rgba = frames[glyph.Frame].Rgba;
            var at = (y * glyph.Width + column) * 4;
            if (rgba[at + 3] != 0 && (rgba[at] * 255 + 128) / 256 > 0) return true;
        }
        return false;
    }

    /// <summary>Draws <paramref name="text"/> the original's way into an RGBA screen of <paramref name="width"/> pixels a row: each
    /// glyph's frame at (x + its place, y), clipped to the screen. The reference the viewer's draw is checked against.</summary>
    public static void Render(byte[] screen, int width, AreaArtFont font, IReadOnlyList<AreaInterfaceFrame> frames, string text, int x, int y,
        (byte R, byte G, byte B) colour, AreaArtTextBlend blend)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(frames);
        if (width <= 0 || screen.Length % (width * 4) != 0) throw new ArgumentOutOfRangeException(nameof(width));
        var height = screen.Length / (width * 4);
        foreach (var (gx, glyph) in font.Layout(text))
        {
            if (AreaArtLetters.Beyond(glyph.Frame)) continue; // no frame of the original's
            var frame = frames[glyph.Frame];
            for (var row = 0; row < frame.Height; row++)
                for (var column = 0; column < frame.Width; column++)
                {
                    var (sx, sy) = (x + gx + column, y + row);
                    if (sx < 0 || sy < 0 || sx >= width || sy >= height) continue;
                    var (s, g) = ((sy * width + sx) * 4, (row * frame.Width + column) * 4);
                    var pixel = frame.Rgba;
                    (screen[s], screen[s + 1], screen[s + 2]) = Apply((screen[s], screen[s + 1], screen[s + 2]),
                        (pixel[g], pixel[g + 1], pixel[g + 2], pixel[g + 3]), colour, blend);
                }
        }
    }
}
