using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-071 (B29): a text in the original's font art (<see cref="AreaTextFonts.Text"/>, font 229) in one colour, broken at
/// <see cref="WrapWidth"/> as the message window's text draw does (<see cref="AreaTextFontLayout.Place"/>, ML4) and drawn with the
/// original's blend (<see cref="AreaArtTextDraw"/>, MW31). Its minimum size is the lines' extent, so a container grows with it.
/// </summary>
public partial class AreaArtParagraph : AreaArtTextBlock
{
    private const int FarTooTall = 1 << 20;
    private AreaTextFonts? _fonts;
    private string _text = "";
    private (byte R, byte G, byte B) _colour = (255, 255, 255);
    private int _wrapWidth = 640;

    public AreaArtParagraph() => FitContent = true;

    public string Text => _text;
    /// <summary>The colour the text is drawn in.</summary>
    public (byte R, byte G, byte B) Colour => _colour;
    /// <summary>ARC-UI-2022: the width of the first line (0 without fonts or text), where the original measures a band row's drawn text.</summary>
    public int FirstLineWidth => Items.Count == 0 || Items[0].Lines.Count == 0 || Items[0].Lines[0].Glyphs.Count == 0 ? 0
        : Items[0].Lines[0].X + Items[0].Lines[0].Glyphs[^1].Glyph.Right(Items[0].Lines[0].Glyphs[^1].X);
    /// <summary>The lines the text takes at its wrap width (0 without fonts or text).</summary>
    public int LineCount => Items.Count == 0 ? 0 : Items[0].Lines.Count;

    /// <summary>The width the lines are broken at, in pixels.</summary>
    public int WrapWidth
    {
        get => _wrapWidth;
        set
        {
            value = Math.Max(1, value);
            if (value == _wrapWidth) return;
            _wrapWidth = value;
            Place();
        }
    }

    /// <summary>ARC-UI-2022: the height of the rectangle the text is placed in; a line that does not fit it whole is not placed (a band row: 16 px).</summary>
    public int Room
    {
        get => _room;
        set
        {
            value = Math.Max(1, value);
            if (value == _room) return;
            _room = value;
            Place();
        }
    }
    private int _room = FarTooTall;

    public void SetFonts(AreaTextFonts? fonts)
    {
        if (ReferenceEquals(fonts, _fonts)) return;
        _fonts = fonts;
        Place();
    }

    public void SetText(string text, (byte R, byte G, byte B) colour)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text == _text && colour == _colour) return;
        (_text, _colour) = (text, colour);
        Place();
    }

    internal override void Relay() => Place();

    private void Place()
    {
        if (_fonts is not { } fonts || _text.Length == 0) { Set([]); return; }
        var placed = AreaTextFontLayout.Place(fonts.Text.Font, fonts.TextLineHeight, (0, 0, _wrapWidth, _room), _text);
        Set([new(fonts.Text, fonts.TextLineHeight, placed.Lines, 0, 0, _colour)]);
    }
}
