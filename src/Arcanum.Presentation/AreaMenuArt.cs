using Arcanum.Data.Content;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>
/// ARC-UI-058: the original look of the menu's button windows (main 2, single player 5, new game 11, in-play 3 and 26), read from the
/// window table 0x5C3A40 and the window build 0x546340 (ledger MW1–MW8). Each window's background art fills the 800 × 600 screen (an
/// art 600 rows high is drawn at (0, 0); a shorter one goes to (0, 41) between the strips 336 and 335, which none of these windows
/// uses); its buttons are text only (no art), the i-th at (410, 143 + 50 × i), centred on x (flag 4), in the font set of flag 8 (the
/// Morph30 art font 327). A label is drawn three times: black at (−1, −1), brown at (+1, +1) and the face colour at (0, 0); the face is
/// dark red, bright red while the pointer is over the button (event 2, back on event 3). The hit area is the label's measured size.
/// ARC-UI-059: the options window (6) is drawn the same way over its own background 556 `OptionsMenuBack` (800 × 600), its page
/// buttons (window flags 0xD) at x 130, in the original four at y 221 + 40 × i, here six closer together (descriptor 0x5C44A0, button table 0x5C43D0; ledger MW7); its page's controls stand
/// in two columns of four slots (0x589280, MW8), each drawn in its own art (ARC-UI-061, <see cref="AreaOptionsControlLayout"/>). Godot-free.
/// </summary>
public static class AreaMenuArtLayout
{
    public const int ScreenWidth = 800, ScreenHeight = 600;
    public const int MainArt = 329, SinglePlayerArt = 331, FontArt = 327;
    public const int ButtonX = 410, FirstButtonY = 143, ButtonStep = 50;
    /// <summary>The most lines a button window of the original has; a longer block keeps the middle of these.</summary>
    public const int OriginalLines = 5;
    // The original's four buttons stand at y 221 + 40 × i; the pages Controls and Gamepad make the rows closer, so that the letters of all six stay inside the plaque of the background, 10 rows from its edges.
    public const int OptionsArt = 556, OptionsButtonX = 130, OptionsFirstButtonY = 206, OptionsButtonStep = 30;

    /// <summary>The x of the options page's two slot columns (0x5CCD38) and the y of their four rows (0x5CCD58).</summary>
    public static IReadOnlyList<int> OptionsSlotColumns { get; } = [261, 531];
    public static IReadOnlyList<int> OptionsSlotRows { get; } = [122, 197, 272, 347];

    /// <summary>The colours of the three passes (r, g, b of the table 0x5C4040), in drawing order, with their offsets (table 0x5C4070,
    /// added in turn: −1, +2, −1). ARC-UI-070: and their blends, by the fonts' flags (the font build 0x540A22 gives the second font of
    /// each set flag 0x100, the others 0; MW31): the black and the face cover the background, the brown is added to it.</summary>
    public static IReadOnlyList<(int Dx, int Dy, (byte R, byte G, byte B) Colour, AreaArtTextBlend Blend)> Passes { get; } =
        [(-1, -1, (0, 0, 0), AreaArtTextBlend.Coverage), (1, 1, (97, 61, 42), AreaArtTextBlend.Additive), (0, 0, (100, 0, 0), AreaArtTextBlend.Coverage)];

    /// <summary>The face colour of a hovered button (the second font set, 0x64C234, third entry).</summary>
    public static (byte R, byte G, byte B) HoverFace { get; } = (240, 15, 15);

    /// <summary>ARC-UI-061: the options controls' art (control build 0x57FAD0, MW9): the slider's and the list's backgrounds (0x57FC20),
    /// the slider's bar (whose size is also the list's value field), the two arrows, the label font and the value font (0x57F500).</summary>
    public const int SliderArt = 688, ListArt = 671, BarArt = 623, LessArt = 667, MoreArt = 668, LabelFontArt = 27, ValueFontArt = 229;

    public static IReadOnlyList<int> ArtNumbers { get; } = [MainArt, SinglePlayerArt, FontArt, OptionsArt, SliderArt, ListArt, BarArt, LessArt, MoreArt,
        LabelFontArt, ValueFontArt];

    /// <summary>The background art of a button window (descriptor +0), or null for a window this look does not draw.</summary>
    public static int? Background(AreaMenuWindow window) => window switch
    {
        AreaMenuWindow.Main or AreaMenuWindow.NewGame or AreaMenuWindow.InPlay or AreaMenuWindow.InPlayLimited => MainArt,
        AreaMenuWindow.SinglePlayer => SinglePlayerArt,
        AreaMenuWindow.Options => OptionsArt,
        _ => null,
    };

    /// <summary>ARC-DEV-344: true for the button windows whose background is the table scene (MainMenuBack 329 or SinglePlayerBack 331),
    /// which the local 16:9 HD plate can replace: the main menu, single player, new game and the in-play menus. The options window (its
    /// own wooden board 556) and every other window keep their own art.</summary>
    public static bool UsesWidescreenPlate(AreaMenuWindow window) => Background(window) is MainArt or SinglePlayerArt;

    /// <summary>The place of the i-th label of <paramref name="size"/> on the 800 × 600 screen: its top-left is the button's point moved
    /// left by half the label's width (0x5469B3, the half rounded toward zero) and its size is the label's.</summary>
    public static (int X, int Y, int Width, int Height) Button(int slot, (int Width, int Height) size) => Button(AreaMenuWindow.Main, slot, size);

    /// <summary>As <see cref="Button(int, ValueTuple{int, int})"/> at <paramref name="window"/>'s button points (the options window's
    /// own, MW7; every other button window's MW2). PROJECT: with more than <see cref="OriginalLines"/> shown labels (<paramref name="count"/>; the
    /// in-play menu with the gamepad's quick save) each further one moves the block half a step up, so its middle stays.</summary>
    public static (int X, int Y, int Width, int Height) Button(AreaMenuWindow window, int slot, (int Width, int Height) size, int count = OriginalLines)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        var (x, y, step) = window == AreaMenuWindow.Options ? (OptionsButtonX, OptionsFirstButtonY, OptionsButtonStep)
            : (ButtonX, FirstButtonY - Math.Max(0, count - OriginalLines) * ButtonStep / 2, ButtonStep);
        return (x - size.Width / 2, y + step * slot, size.Width, size.Height);
    }

    /// <summary>The point of the options page's control slot 0..7 (the first column's four rows, then the second's; MW8).</summary>
    public static (int X, int Y) OptionsSlot(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, OptionsSlotColumns.Count * OptionsSlotRows.Count);
        return (OptionsSlotColumns[slot / OptionsSlotRows.Count], OptionsSlotRows[slot % OptionsSlotRows.Count]);
    }

    /// <summary>The label under a point of the 800 × 600 screen, or -1.</summary>
    public static int HitTest(IReadOnlyList<(int X, int Y, int Width, int Height)> buttons, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(buttons);
        for (var i = 0; i < buttons.Count; i++)
        {
            var (left, top, width, height) = buttons[i];
            if (x >= left && x < left + width && y >= top && y < top + height) return i;
        }
        return -1;
    }
}

/// <summary>ARC-UI-061: an options control's arrow (0x57FE60: the left lowers the value, 0x580390; the right raises it, 0x5803D0).</summary>
public enum AreaOptionsArrow { Less, More }

/// <summary>
/// ARC-UI-061: an options control in the original's look (control build 0x57FAD0 and its parts, ledger MW9–MW10). The control stands
/// at its slot's point (MW8): its background (688 `OptionSlider` for a slider, 671 `OptionMultiChoice` for a list) at the point, its
/// label centred on the background's width 2 rows lower in the label font (27 `morph15font`, white; grey when disabled), and, when
/// enabled, its two arrows (667 and 668, push buttons with the press sound 3000 and the release sound 3001, acting on the release) at
/// (+6, +21) and (+180, +21). A slider's bar 623 `SkilGauge` is drawn from its left edge at (+47, +24) as wide as value × the bar's width
/// / the top (rounded toward zero); the rest of the field is the background's. A list's value is its text centred on the bar's width at
/// (+47, +30) in the value font (229 `Flare12Font`, red). PROJECT: Steamwoven's shown controls take the page's first slots in order
/// (the hidden ones leave no gap, as the menu's hidden buttons, MW2); a text is one line (the text draw's line break 0x535C40 is not
/// modelled; every installed label and value fits its field). Godot-free.
/// </summary>
public static class AreaOptionsControlLayout
{
    public const int LabelDown = 2, LessX = 6, MoreX = 180, ArrowY = 21, FieldX = 47, BarY = 24, ValueY = 30;

    /// <summary>The label's face (font 0x6839B8) and a list value's (0x684244): the colour tables' entries 255 and red 255 alone
    /// (0x57F52C..0x57F661; a disabled control's grey 130, 0x684240, is not drawn: no Steamwoven control is disabled, OP4).</summary>
    public static (byte R, byte G, byte B) LabelFace { get; } = (255, 255, 255);
    public static (byte R, byte G, byte B) ValueFace { get; } = (255, 0, 0);

    /// <summary>The background art of a control (0x57FC20: a slider's 688, a list's 671).</summary>
    public static int Background(AreaOptionKind kind) => kind == AreaOptionKind.Slider ? AreaMenuArtLayout.SliderArt : AreaMenuArtLayout.ListArt;

    /// <summary>The point of the i-th shown control (PROJECT: the first slots in order).</summary>
    public static (int X, int Y) Place(int shown) => AreaMenuArtLayout.OptionsSlot(shown);

    /// <summary>The top-left of a text of <paramref name="width"/> centred on a field of <paramref name="fieldWidth"/> at x (font flag
    /// 0x10 of the text draw 0x535570: the free width halved toward zero).</summary>
    public static int Centred(int x, int fieldWidth, int width) => x + (fieldWidth - width) / 2;

    /// <summary>The label's top-left: centred on the background's width, 2 rows below the point (0x57FD80).</summary>
    public static (int X, int Y) Label((int X, int Y) point, int backgroundWidth, int width) => (Centred(point.X, backgroundWidth, width), point.Y + LabelDown);

    /// <summary>An arrow's top-left (0x57FE60).</summary>
    public static (int X, int Y) Arrow((int X, int Y) point, AreaOptionsArrow arrow) => (point.X + (arrow == AreaOptionsArrow.Less ? LessX : MoreX), point.Y + ArrowY);

    /// <summary>The value field's top-left: a slider's bar (0x580000) and a list's field (0x580190) start there.</summary>
    public static (int X, int Y) Field((int X, int Y) point) => (point.X + FieldX, point.Y + BarY);

    /// <summary>A list value's top-left: centred on the bar's width, 6 rows below the field (0x58031C).</summary>
    public static (int X, int Y) Value((int X, int Y) point, int barWidth, int width) => (Centred(point.X + FieldX, barWidth, width), point.Y + ValueY);

    /// <summary>The width of a slider's bar drawn for <paramref name="value"/> of <paramref name="top"/> (0x580076: value × width / top,
    /// a signed division).</summary>
    public static int Filled(int value, int top, int barWidth)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(top);
        ArgumentOutOfRangeException.ThrowIfNegative(barWidth);
        if (value < 0 || value > top) throw new ArgumentOutOfRangeException(nameof(value));
        return value * barWidth / top;
    }
}

/// <summary>One glyph of an art font: its frame's size and its advance (the frame header's centre x, ledger MW4).
/// ARC-UI-4283: a glyph of the HD text font (<see cref="AreaHdText"/>) also carries its advance and width in 1/<see cref="Fine"/> original pixels
/// (<see cref="AdvanceFine"/>, <see cref="WidthFine"/>; −1 for an original glyph, whose fine values are its pixel values times <see cref="Fine"/>), the
/// fraction of a pixel its pen sits at in a laid-out line (<see cref="Sub"/>, 0 to <see cref="Fine"/> − 1) and the pixels its cell reaches left of the
/// pen (<see cref="OffsetX"/>, zero or negative); <see cref="Width"/> and <see cref="Height"/> then are the cell's size, which the glyph's texture covers.</summary>
public readonly record struct AreaArtGlyph(int Frame, int Width, int Height, int Advance, int AdvanceFine = -1, int WidthFine = -1, int Sub = 0, int OffsetX = 0)
{
    /// <summary>Fine units per original pixel of a laid-out HD text glyph.</summary>
    public const int Fine = 16;

    /// <summary>The advance in fine units.</summary>
    public int AdvanceU => AdvanceFine >= 0 ? AdvanceFine : Advance * Fine;

    /// <summary>The width a line counts for its last glyph, in fine units.</summary>
    public int WidthU => WidthFine >= 0 ? WidthFine : Width * Fine;

    /// <summary>The right end, in whole pixels, of the glyph placed with its pen at pixel <paramref name="x"/> (an original glyph: x + Width).</summary>
    public int Right(int x) => x + (Sub + WidthU + Fine - 1) / Fine;

    /// <summary>The same in fine units, not rounded up.</summary>
    public int RightU(int x) => x * Fine + Sub + WidthU;
}

/// <summary>
/// ARC-UI-058: an interface art font (ledger MW4): a character's glyph is frame (character − 31) of the art (0x535D10, the character
/// as its byte); a text's width is the sum of its glyphs' advances (the frame header's centre x) except the last, which counts its
/// width, and its height the glyphs' height (0x535390). A character without a frame has no glyph and is skipped; one above 255 is <see cref="AreaArtLetters"/>'.
/// ARC-UI-4283: for the text font (art 229, <see cref="AreaHdText.Mark"/>) while <see cref="AreaHdText.Source"/> is active (HD on and the font file read)
/// the glyphs, their advances and their widths are the HD text font's, in fine units; the line height is the original's.
/// </summary>
public sealed class AreaArtFont
{
    public const int FirstFrameCharacter = 31;
    private readonly IReadOnlyList<AreaInterfaceFrame> _frames;
    private readonly bool _allowHd, _hdTarget, _place;

    /// <param name="frames">The font's frames.</param>
    /// <param name="allowHd">False for the original's own metrics even for the text font while the HD text font is on (the layout check's "before").</param>
    public AreaArtFont(IReadOnlyList<AreaInterfaceFrame> frames, bool allowHd = true)
    {
        _frames = frames ?? throw new ArgumentNullException(nameof(frames));
        _allowHd = allowHd;
        _hdTarget = allowHd && AreaHdText.IsTarget(frames);
        _place = allowHd && AreaHdFontPlaces.ArtOf(frames) is not null;
    }

    /// <summary>ARC-UI-1877 (ledger WR21): the height of a line of this font as the text draw 0x535570 steps it, the height of the space glyph (frame 1); a font
    /// without a space frame or with an empty one uses its tallest glyph.</summary>
    public int LineHeight => _frames.Count > 1 && _frames[1].Height > 0 ? _frames[1].Height : _frames.Count == 0 ? 0 : _frames.Max(frame => frame.Height);

    /// <summary>The glyph of a character. <paramref name="original"/>: the original's own metrics even for the HD text font (ARC-UI-4283: the
    /// wrap decisions are the original's, so a text breaks where it breaks with HD off).</summary>
    public AreaArtGlyph? Glyph(char character, bool original = false)
    {
        var frame = character - FirstFrameCharacter;
        if (character > 255) return Beyond(character, original);
        if (frame < 0 || frame >= _frames.Count) return null;
        var art = _frames[frame];
        if (!original && _hdTarget && AreaHdText.Source is { Active: true } source && source.Glyph(frame) is { } hd)
        {
            // A word space and a punctuation mark that ends a clause are never narrower than the original's (the HD font's own made words and the figure after "level:" run together).
            var advance = frame == SpaceFrame || ",.:;!?".Contains(character) ? Math.Max(hd.AdvanceFine, art.HotX * AreaArtGlyph.Fine) : hd.AdvanceFine;
            return new(frame, hd.CellWidth, hd.CellHeight, (advance + AreaArtGlyph.Fine / 2) / AreaArtGlyph.Fine, advance, hd.WidthFine, 0, hd.OffsetX);
        }
        // A place of the interface whose HD font stands on its own steps (AreaHdFontPlaces); the original's hold else.
        if (!original && _place && AreaHdFontPlaces.Steps?.Invoke(_frames) is { Active: true } steps && steps.Glyph(frame) is { } own)
            return new(frame, own.CellWidth, own.CellHeight, (own.AdvanceFine + AreaArtGlyph.Fine / 2) / AreaArtGlyph.Fine, own.AdvanceFine, own.WidthFine, 0, own.OffsetX);
        return new(frame, art.Width, art.Height, art.HotX);
    }

    // A character the original's fonts end before (AreaArtLetters): its byte's glyph, the HD text font's own letter, or the letter of the free font.
    private AreaArtGlyph? Beyond(char character, bool original)
    {
        if (AreaArtLetters.Byte(character) is { } value) return Glyph(value, original);
        var frame = character - FirstFrameCharacter;
        var letter = AreaArtLetters.Source?.Glyph(_frames, character, original || !_allowHd);
        // A letter only the HD face has counts in a wrap too, or its line would run past the edge.
        return (!original || letter is null) && _hdTarget && AreaHdText.Source is { Active: true } source && source.Glyph(frame) is { } hd
            ? new(frame, hd.CellWidth, hd.CellHeight, (hd.AdvanceFine + AreaArtGlyph.Fine / 2) / AreaArtGlyph.Fine, hd.AdvanceFine, hd.WidthFine, 0, hd.OffsetX) : letter;
    }

    private const int SpaceFrame = 1;

    /// <summary>ARC-UI-3493 (ledger MW26, 0x535D10, 0x535D73, 0x502C40): a tab byte (31 above the frame) is a negative frame, which the frame setter turns
    /// into the art's last frame; its advance is that frame's centre x plus 20 and its width (the last-character rule) that frame's width. Always the
    /// original's metrics, also for the HD text font (as the wrap's); a tab draws no ink. Fine units.</summary>
    public const int TabExtra = 20;

    /// <summary>The tab's advance in fine units.</summary>
    public int TabAdvanceU => (_frames.Count == 0 ? TabExtra : _frames[^1].HotX + TabExtra) * AreaArtGlyph.Fine;

    /// <summary>The tab's width in fine units (the last-character rule).</summary>
    public int TabWidthU => _frames.Count == 0 ? 0 : _frames[^1].Width * AreaArtGlyph.Fine;

    /// <summary>The glyphs of a text with their x from its left edge (a glyph of the HD text font at a fraction of a pixel has it in <see cref="AreaArtGlyph.Sub"/>).</summary>
    public IReadOnlyList<(int X, AreaArtGlyph Glyph)> Layout(string text) => Layout(text, 0);

    /// <summary>The same with a fit width (original pixels, 0: none): an HD text line whose last glyph would end within 2 pixels of it has its pen positions scaled down (<see cref="AreaArtGlyphs.Squeeze"/>).</summary>
    public IReadOnlyList<(int X, AreaArtGlyph Glyph)> Layout(string text, int fitWidth)
    {
        ArgumentNullException.ThrowIfNull(text);
        var fine = new List<(int FineX, AreaArtGlyph Glyph)>(text.Length);
        var x = 0;
        foreach (var character in text)
        {
            if (Glyph(character) is not { } glyph) continue;
            fine.Add((x, glyph));
            x += glyph.AdvanceU;
        }
        if (fitWidth > 0) AreaArtGlyphs.Squeeze(fine, fitWidth);
        return fine.Select(placed => AreaArtGlyphs.At(placed.FineX, placed.Glyph)).ToList();
    }

    /// <param name="original">The original's own metrics even for the HD text font (the wrap decisions of a bubble).</param>
    public (int Width, int Height) Measure(string text, bool original = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        var (x, last, height, any) = (0, default(AreaArtGlyph), 0, false);
        foreach (var character in text)
        {
            if (Glyph(character, original) is not { } glyph) continue;
            if (any) x += last.AdvanceU;
            (last, any) = (glyph, true);
            height = Math.Max(height, glyph.Height);
        }
        return any ? ((x + last.WidthU + AreaArtGlyph.Fine - 1) / AreaArtGlyph.Fine, height) : (0, 0);
    }
}

/// <summary>ARC-UI-4283: where a glyph whose pen is at fine position <c>x</c> is placed: the whole pixels, and the fraction in the glyph's <see cref="AreaArtGlyph.Sub"/>.</summary>
public static class AreaArtGlyphs
{
    /// <summary>ARC-UI-4283: a laid-out line of the HD text font whose last glyph that is not a space ends (pen or ink) closer than
    /// <paramref name="slackPixels"/> to <paramref name="width"/> has its pen positions scaled down so that it does not (the wrap is the original's,
    /// the wider HD glyphs are fitted to it); returns the scale (1: untouched, also for an original glyph).</summary>
    public static double Squeeze(List<(int FineX, AreaArtGlyph Glyph)> line, int width, int slackPixels = 2)
    {
        var lastIndex = line.FindLastIndex(placed => placed.Glyph.Frame != 1);
        if (lastIndex <= 0 || line[lastIndex].Glyph.AdvanceFine < 0) return 1;
        var (x, glyph) = line[lastIndex];
        if (x <= 0) return 1;
        var limit = (width - slackPixels) * AreaArtGlyph.Fine;
        var end = x + Math.Max(glyph.AdvanceU, glyph.WidthU);
        if (end <= limit) return 1;
        var scale = Math.Max(0.5, (limit - Math.Max(glyph.AdvanceU, glyph.WidthU)) / (double)x);
        for (var i = 0; i < line.Count; i++) line[i] = ((int)Math.Round(line[i].FineX * scale), line[i].Glyph);
        return scale;
    }

    /// <summary>The characters a laid-out line was made of (a tab and a character without a glyph are not in it).</summary>
    public static string TextOf(IReadOnlyList<(int X, AreaArtGlyph Glyph)> line) => string.Concat(line.Select(placed => (char)(placed.Glyph.Frame + AreaArtFont.FirstFrameCharacter)));

    public static (int X, AreaArtGlyph Glyph) At(int fineX, AreaArtGlyph glyph) =>
        fineX % AreaArtGlyph.Fine == 0 ? (fineX / AreaArtGlyph.Fine, glyph) : (fineX / AreaArtGlyph.Fine, glyph with { Sub = fineX % AreaArtGlyph.Fine });
}

/// <summary>ARC-UI-058: the menu art read from the game folder (<see cref="AreaMenuArtLayout.ArtNumbers"/>).</summary>
public sealed record AreaMenuArtContent(IReadOnlyDictionary<int, AreaInterfaceArtLoad> Art, string Detail)
{
    /// <summary>True when every art read: the button windows then show the original look. All or nothing (ARC-UI-059: the options
    /// background 556 too; ARC-UI-061: the options controls' art), as every one of them is in the installed game.</summary>
    public bool ArtReady => AreaMenuArtLayout.ArtNumbers.All(number => Art.TryGetValue(number, out var load) && load.Status == AreaInterfaceArtStatus.Ready
        && load.Frames.Count > 0);

    public AreaArtFont? Font => ArtReady ? new(Art[AreaMenuArtLayout.FontArt].Frames) : null;

    /// <summary>ARC-UI-061: the options controls' label and value fonts (MW10).</summary>
    public AreaArtFont? LabelFont => ArtReady ? new(Art[AreaMenuArtLayout.LabelFontArt].Frames) : null;
    public AreaArtFont? ValueFont => ArtReady ? new(Art[AreaMenuArtLayout.ValueFontArt].Frames) : null;

    public static AreaMenuArtContent Empty(string reason) => new(new Dictionary<int, AreaInterfaceArtLoad>(), reason);

    /// <summary>Reads the art from the game folder of <paramref name="modulePath"/>; failures are reported, never thrown. The frame limit
    /// is raised to 256 for the font's 225 frames (one per character 31..255).</summary>
    public static AreaMenuArtContent Load(string modulePath)
    {
        ArgumentNullException.ThrowIfNull(modulePath);
        var found = AreaContentRoot.Discover(modulePath);
        if (found.Status != AreaContentRootStatus.Ready) return Empty($"not read ({found.Status} {found.Detail})");
        var opened = ContentStack.OpenShared(found.Plan!);
        if (opened.Status != ContentStackStatus.Ready) return Empty($"not read (content stack {opened.Status})");
        using var stack = opened.Stack!;
        var art = AreaInterfaceArt.Load(stack, AreaMenuArtLayout.ArtNumbers, new AreaInterfaceArtLimits(MaxFrames: 256));
        var failed = art.Values.Where(load => load.Status != AreaInterfaceArtStatus.Ready).Select(load => $"{load.Number} {load.Status} {load.Detail}").ToArray();
        return new(art, $"art {art.Count - failed.Length}/{art.Count} read{(failed.Length == 0 ? "" : " (" + string.Join("; ", failed) + ")")}");
    }
}
