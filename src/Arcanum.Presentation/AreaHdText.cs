using System.Runtime.CompilerServices;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>ARC-UI-4283: one glyph of the HD text font in fine units (<see cref="AreaArtGlyph.Fine"/> per original pixel): its advance, the width its line counts when it is
/// the last, the pixels its cell reaches left of the pen (zero or negative) and the cell's size in whole original pixels (its height is the original font's frames').</summary>
public readonly record struct AreaHdGlyphMetrics(int AdvanceFine, int WidthFine, int OffsetX, int CellWidth, int CellHeight);

/// <summary>ARC-UI-4283: where the HD text font's metrics come from (the viewer's TrueType reading); <see cref="Active"/> is true while the HD interface is on and the font file was read.</summary>
public interface IAreaHdTextSource
{
    bool Active { get; }

    /// <summary>The glyph of font frame <paramref name="frame"/> (character − 31, the byte of the original's text); null when the font has none (the original's glyph is then drawn).</summary>
    AreaHdGlyphMetrics? Glyph(int frame);
}

/// <summary>
/// ARC-UI-4283 (owner decision 2026-12-08, #4246): with the HD interface on, every text of the original's font Flare12 (interface art 229) is drawn with
/// Alegreya SemiBold. This is the Godot-free part: which frame lists are that font (<see cref="Mark"/>, set when the art is read), the source of the
/// HD glyphs' metrics (<see cref="Source"/>, set by the viewer) and the byte-to-character map of the text (bytes 0x80..0x9F are cp1252 characters).
/// With no source or an inactive one every text is laid out and drawn as before.
/// </summary>
public static class AreaHdText
{
    /// <summary>The interface art the HD text font replaces (the text font, Flare12).</summary>
    public const int Art = 229;

    private static readonly ConditionalWeakTable<IReadOnlyList<AreaInterfaceFrame>, object> Targets = new();

    /// <summary>The viewer's TrueType reading; null until it is made (a self-test, or no font file).</summary>
    public static IAreaHdTextSource? Source { get; set; }

    /// <summary>The player chose the original's own font for the HD interface too: the pack's redrawn frames of it are not drawn. (ARC-UI-6532)</summary>
    public static bool Original { get; set; }

    /// <summary>Records <paramref name="frames"/> as the frames of the replaced font.</summary>
    public static void Mark(IReadOnlyList<AreaInterfaceFrame> frames)
    {
        ArgumentNullException.ThrowIfNull(frames);
        Targets.AddOrUpdate(frames, frames);
    }

    public static bool IsTarget(IReadOnlyList<AreaInterfaceFrame> frames) => frames is not null && Targets.TryGetValue(frames, out _);

    /// <summary>True for the interface art file the replaced font is read from (<c>flare12font.art</c>, by name for the loads that name no number).</summary>
    public static bool IsTargetArt(int number, string? name) => number == Art || name is not null && name.Contains("flare12font", StringComparison.OrdinalIgnoreCase);

    // The cp1252 characters of the bytes 0x80..0x9F (0 where cp1252 has none: 0x81, 0x8D, 0x8F, 0x90, 0x9D).
    private static readonly char[] Cp1252High =
    [
        '€', '\0', '‚', 'ƒ', '„', '…', '†', '‡', 'ˆ', '‰', 'Š', '‹', 'Œ', '\0', 'Ž', '\0',
        '\0', '‘', '’', '“', '”', '•', '–', '—', '˜', '™', 'š', '›', 'œ', '\0', 'ž', 'Ÿ',
    ];

    /// <summary>The character a text byte stands for: the viewer decodes game text byte for byte (Latin-1), so bytes 0x80..0x9F come as controls and are mapped to cp1252
    /// (0x85 the ellipsis, 0x92 the right quote, 0x97 the em dash); every other byte is itself. A byte cp1252 leaves undefined stays the control (no glyph).</summary>
    public static char Cp1252(int value) => value is >= 0x80 and <= 0x9F && Cp1252High[value - 0x80] is var mapped and not '\0' ? mapped : (char)value;
}
