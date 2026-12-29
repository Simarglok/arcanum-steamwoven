using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>Where the letters that no original font has come from (the viewer's reading of a font file).</summary>
public interface IAreaArtLetterSource
{
    /// <summary>The letter in the size and on the line of the font with <paramref name="frames"/>; null when the file has none either.</summary>
    /// <param name="original">The metrics it has among the original's own frames, whatever draws the text now: a text breaks at the same place in both looks.</param>
    AreaArtGlyph? Glyph(IReadOnlyList<AreaInterfaceFrame> frames, char character, bool original);
}

/// <summary>
/// The one rule for a text a player typed in an original art font: the original's text has one byte a letter, so its fonts end at character 255. What lies above is the original's own glyph when
/// code page 1252 has it (a curly quote, a dash, the euro sign), else the letter of a free font (Cyrillic, Greek), and nothing when that font lacks it too. Such a letter is a glyph whose
/// frame number lies past the font's frames. A text of the game decoded by code page 1252 comes here with its quotes and dashes
/// only, which are the original's own glyphs. (ARC-UI-6678)
/// </summary>
public static class AreaArtLetters
{
    /// <summary>The viewer's font file; null in a run without the viewer, where such a letter has no glyph.</summary>
    public static IAreaArtLetterSource? Source { get; set; }

    /// <summary>The byte of the original's text for a character above 255; null when code page 1252 has none.</summary>
    public static char? Byte(char character)
    {
        for (var value = 0x80; value <= 0x9F; value++)
            if (character > 255 && AreaHdText.Cp1252(value) == character) return (char)value;
        return null;
    }

    /// <summary>Whether a glyph's frame is a letter past the original's font.</summary>
    public static bool Beyond(int frame) => frame + AreaArtFont.FirstFrameCharacter > 255;
}
