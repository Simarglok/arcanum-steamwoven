using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// Sizes and colours of the launcher in units of a screen 1080 high, with the colours of the pad's interface (<see cref="PadPicture"/>), so launcher and game are one family. The text grows by its own factor; the boxes grow
/// with their text. With the kit of parts the boxes are its parts, the colours those of its theme and the letters Alegreya; without it, or for an element that lacks a part, everything is flat as before. (ARC-UI-6744, ARC-UI-6420)
/// </summary>
/// <param name="Scale">Pixels of one unit.</param>
/// <param name="Text">1, 1.25 or 1.5: how large the player wants the text.</param>
/// <param name="Television">The outer part of the picture may be hidden: 96 units at the sides and 54 above and below stay free.</param>
/// <param name="Parts">The parts of the kit; null: the launcher is drawn plainly.</param>
/// <param name="Device">The pixels of the screen for one of the canvas.</param>
internal sealed record LauncherLook(float Scale, float Text, bool Television = false, LauncherParts? Parts = null, float Device = 1)
{
    /// <summary>The narrowest window the whole width is laid out for: 1280 x 800 in units of a height of 1080.</summary>
    private const float Width = 1728, Height = 1080;
    /// <summary>No text is smaller than this many pixels, in the smallest window too.</summary>
    private const int TextFloor = 9;
    public const float Label = 30, Help = 28, Prompt = 26, Build = 24, Title = 38, Heading = 44;
    /// <summary>From one line of a text to the next, for each unit of its height.</summary>
    private const float Pitch = 1.36f;
    public const float Pad = 12, Gap = 14, FocusLine = 4, ScrollBar = 18;

    public static readonly Color Ground = Of(PadPicture.Page), Plate = Of(PadPicture.Plate), Border = Of(PadPicture.Border), Light = Of(PadPicture.Light), Dark = Of(PadPicture.Dark),
        Dim = Of(PadPicture.Dim), Off = Of(PadPicture.Off), Marked = Of(PadPicture.OffDark), Red = Of(PadPicture.Red);

    /// <summary>The free edge at the sides, where the tabs begin, how high the strip of the prompts is and how much lies under it.</summary>
    public float Edge => Television ? 96 : 32;
    public float Top => Television ? 54 : 24;
    public float Strip => !Television ? 74 : Text > 1.25f ? 78 : 60; // beside the largest prompts the build's name takes two lines
    public float Under => Television ? 54 : 0;
    public float Foot => Strip + Under;

    private readonly Dictionary<(Color Fill, Color Border, float Line, float Radius, float Out), StyleBoxFlat> _boxes = [];
    private readonly Dictionary<(string Kind, string State, string Over, LauncherPartSize Size, float Margin), LauncherPartBox?> _dressed = [];
    private static FontVariation? _heavy;
    private static PadFont? _own;

    /// <param name="kit">Makes the parts for this window; null: plain.</param>
    /// <param name="device">The pixels of the screen for one of the canvas.</param>
    public static LauncherLook For(Vector2 screen, PadLook look, LauncherKit? kit = null, float device = 1)
    {
        var plain = new LauncherLook(Math.Min(screen.X / Width, screen.Y / Height), (float)look.Text, look.Television, Device: device);
        return plain.PartsOf(kit) is { } parts ? new(plain.Scale, plain.Text, plain.Television, parts, device) : plain;
    }

    /// <summary>The parts there are now for this window, which may still be those of another one.</summary>
    public LauncherParts? PartsOf(LauncherKit? kit)
    {
        double unit = Scale * Device;
        return kit?.Fit(unit, unit * Grown(LauncherPartSize.Prompt), unit * Grown(LauncherPartSize.Side));
    }

    /// <summary>The same parts are made ahead for a window of so many pixels.</summary>
    public static LauncherKit Ahead(Vector2 pixels, PadLook look)
    {
        var (kit, plain) = (new LauncherKit(), For(pixels, look));
        kit.Ask(plain.Scale, plain.Scale * plain.Grown(LauncherPartSize.Prompt), plain.Scale * plain.Grown(LauncherPartSize.Side));
        return kit;
    }

    /// <summary>How much larger than its own size a part is drawn: prompts and the signs beside the pages grow with the text, as far as the strip of the prompts has room.</summary>
    public float Grown(LauncherPartSize size) => size switch { LauncherPartSize.Prompt => Math.Min(1.08f * Text, (Strip - 8) / 48), LauncherPartSize.Side => Text, _ => 1 };

    /// <summary>The font of the kit; null where the launcher is plain or the font was not read.</summary>
    private PadFont? Own => Parts is null ? null : (_own ??= PadFont.Read(ThemeDB.FallbackFont)) is { Own: true } font ? font : null;

    /// <summary>The engine's own font, heavier.</summary>
    public static Font Heavy => _heavy ??= new FontVariation { BaseFont = ThemeDB.FallbackFont, VariationEmbolden = .7f };

    public float Px(float units) => units * Scale;
    /// <summary>The size of the font whose letters are so many units high, from a tall one to a hanging one.</summary>
    public int Font(float units) => Own is { } own ? Math.Max(TextFloor, (int)Math.Ceiling(units * Scale * Text / own.Letters - .01)) : Math.Max(TextFloor, (int)Math.Round(units * Scale * Text));

    /// <summary>The parts of a kind of element in a state (<see cref="PadKit.For"/>) as a box; null: the element is drawn plainly.</summary>
    /// <param name="over">A kind that lies over it.</param>
    /// <param name="margin">The pixels the box keeps free inside.</param>
    public StyleBox? Part(string kind, string state = "", string over = "", LauncherPartSize size = LauncherPartSize.Usual, float margin = 0)
    {
        if (Parts is not { } parts) return null;
        if (_dressed.TryGetValue((kind, state, over, size, margin), out var known)) return known;
        LauncherPartBox? box = null;
        if (parts.For(kind, state, size) is { } laid && (over.Length == 0 ? [] : parts.For(over, "", size)) is { } above)
        {
            box = new LauncherPartBox(parts, [.. laid, .. above], size, (double)Scale * Device * Grown(size), Device);
            box.SetContentMarginAll(margin);
        }
        return _dressed[(kind, state, over, size, margin)] = box;
    }

    /// <summary>Dresses the panel. What is scrolled in it, and its bar, begin behind its frame and clear of its corners; the margins of what lies there are as much smaller (<see cref="Inside"/>), so nothing moves.</summary>
    public void DressPanel(PanelContainer panel)
    {
        StyleBox flat = Box(Plate, Border), box = Part("panel") ?? flat;
        if (box != flat) (box.ContentMarginLeft, box.ContentMarginTop, box.ContentMarginRight, box.ContentMarginBottom) = (Px(Behind.Left), Px(Behind.Top), Px(Behind.Right), Px(Behind.Top));
        panel.AddThemeStyleboxOverride("panel", box);
    }

    private static readonly (float Left, float Top, float Right) Behind = (12, 18, 22);

    /// <summary>The margins inside the panel, from its frame on.</summary>
    /// <param name="side">That at its left and right.</param>
    /// <param name="end">That above and below.</param>
    public (float Left, float Top, float Right) Inside(float side, float end)
    {
        if (Part("panel") is null) return (Px(side), Px(end), Px(side));
        var line = Box(Plate, Border).BorderWidthTop;
        return (Px(side - Behind.Left) + line, Px(end - Behind.Top) + line, Px(side - Behind.Right) + line);
    }

    /// <summary>The height of a part that stands in the middle of its place, in whole pixels: even or odd as its picture is, so that the middles of two of them meet.</summary>
    public int Tall(float units, int whole, LauncherPartSize size)
    {
        var (wanted, picture) = (Px(units) * Grown(size), PadPartPieces.Size(whole, (double)Scale * Device * Grown(size)));
        var even = (int)Math.Round(wanted);
        return Device != 1 || (even - picture) % 2 == 0 ? even : even < wanted ? even + 1 : even - 1;
    }

    /// <summary>How far a line of capitals has to go down to stand in the middle of a place so high.</summary>
    public int Lower(float size, int high) => Own is not { } own ? 0 : (int)Math.Round((high + own.Capital * Font(size)) / 2 - own.Heavy.GetAscent(Font(size)) - Math.Floor((high - own.Heavy.GetHeight(Font(size))) / 2));

    /// <summary>A colour of the plain launcher in the theme of the kit.</summary>
    private Color InkOf(Color plain) => Parts is not { } parts ? plain
        : plain == Light ? Of(parts.Kit.Ink("text")) : plain == Dim ? Of(parts.Kit.Ink("dim")) : plain == Off ? Of(parts.Kit.Ink("off")) : plain == Dark ? Of(parts.Kit.Ink("focus")) : plain == Red ? Of(parts.Kit.Of(PadPicture.Red)) : plain;

    /// <summary>An ink of the kit by its name, for a plain sign on an element that has its parts.</summary>
    public Color Ink(string name, Color plain) => Parts is { } parts ? Of(parts.Kit.Ink(name)) : plain;

    /// <param name="outside">How far the box reaches over the edge of its control.</param>
    public StyleBoxFlat Box(Color fill, Color border, float line = 2, float radius = 0, float outside = 0)
    {
        if (_boxes.TryGetValue((fill, border, line, radius, outside), out var known)) return known;
        var box = new StyleBoxFlat { BgColor = fill, BorderColor = border, DrawCenter = fill.A > 0 };
        box.SetBorderWidthAll(line <= 0 ? 0 : Math.Max(1, (int)Math.Round(Px(line))));
        box.SetCornerRadiusAll((int)Math.Round(Px(radius)));
        box.SetExpandMarginAll(Px(outside));
        return _boxes[(fill, border, line, radius, outside)] = box;
    }

    /// <param name="ink">The name of an ink of the kit; null: what becomes of the colour there.</param>
    /// <param name="plain">It stands on an element that is drawn plainly, so it keeps the colour.</param>
    public void Dress(Label label, float size, Color colour, bool heavy = false, string? ink = null, bool plain = false)
    {
        var (font, kit) = (Font(size), plain ? null : Parts?.Kit);
        label.AddThemeFontSizeOverride("font_size", font);
        label.AddThemeColorOverride("font_color", kit is null ? colour : ink is null ? InkOf(colour) : Of(kit.Ink(ink)));
        if (Own is { } own)
        {
            var face = heavy ? own.Heavy : own.Plain;
            label.AddThemeFontOverride("font", face);
            // Lines stand as far apart as those of the engine's font do.
            label.AddThemeConstantOverride("line_spacing", (int)Math.Round(size * Scale * Text * Pitch - face.GetHeight(font)));
        }
        else
        {
            if (heavy) label.AddThemeFontOverride("font", Heavy); else label.RemoveThemeFontOverride("font");
            label.RemoveThemeConstantOverride("line_spacing");
        }
        // Letters that are cut into metal have a light lower edge.
        if (kit?.Edge is { } edge && ink == "focus")
        {
            label.AddThemeColorOverride("font_shadow_color", Of(edge));
            label.AddThemeConstantOverride("shadow_offset_x", 0);
            label.AddThemeConstantOverride("shadow_offset_y", Math.Max(1, (int)Math.Round(Scale)));
        }
        else label.RemoveThemeColorOverride("font_shadow_color");
    }

    /// <summary>A scroll bar that is seen whenever there is more than fits, wide enough for a finger beside the rows.</summary>
    public void Dress(ScrollContainer scroll)
    {
        var bar = scroll.GetVScrollBar();
        // The engine leaves beside the bar only the room the style asks for; a width of the bar's own would lie over the rows.
        var (track, thumb) = (Part("scroll", margin: Px(ScrollBar) / 2), Part("scroll.thumb"));
        // The thumb goes from end to end.
        if (track is not null) track.ContentMarginTop = track.ContentMarginBottom = 0;
        if (track is null || thumb is null)
        {
            (track, thumb) = (Box(Plate, Border, 1), Box(Dim, Plate));
            track.ContentMarginLeft = track.ContentMarginRight = Px(ScrollBar) / 2;
        }
        bar.AddThemeStyleboxOverride("scroll", track);
        foreach (var state in new[] { "grabber", "grabber_highlight", "grabber_pressed" }) bar.AddThemeStyleboxOverride(state, thumb);
    }

    public static MarginContainer Margins(float horizontal, float vertical, Control inner)
    {
        var margins = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        Margins(margins, horizontal, vertical);
        margins.AddChild(inner);
        return margins;
    }

    public static void Margins(MarginContainer margins, float horizontal, float vertical)
    {
        foreach (var side in new[] { "margin_left", "margin_right" }) margins.AddThemeConstantOverride(side, (int)Math.Round(horizontal));
        foreach (var side in new[] { "margin_top", "margin_bottom" }) margins.AddThemeConstantOverride(side, (int)Math.Round(vertical));
    }

    private static Color Of(PadColour colour) => Color.Color8(colour.R, colour.G, colour.B, colour.A);
}
