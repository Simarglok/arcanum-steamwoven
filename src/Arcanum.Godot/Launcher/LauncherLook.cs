using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// Sizes and colours of the launcher in units of a screen 1080 high, with the colours of the pad's interface (<see cref="PadPicture"/>), so launcher and game are one family. The text grows by its own factor; the boxes grow
/// with their text. (ARC-UI-6744)
/// </summary>
/// <param name="Scale">Pixels of one unit.</param>
/// <param name="Text">1, 1.25 or 1.5: how large the player wants the text.</param>
/// <param name="Television">The outer part of the picture may be hidden: 96 units at the sides and 54 above and below stay free.</param>
internal sealed record LauncherLook(float Scale, float Text, bool Television = false)
{
    /// <summary>The narrowest window the whole width is laid out for: 1280 x 800 in units of a height of 1080.</summary>
    private const float Width = 1728, Height = 1080;
    /// <summary>No text is smaller than this many pixels, in the smallest window too.</summary>
    private const int TextFloor = 9;
    public const float Label = 30, Help = 28, Prompt = 26, Build = 24, Title = 38, Heading = 44;
    public const float Pad = 12, Gap = 14, FocusLine = 4, ScrollBar = 18;

    public static readonly Color Ground = Of(PadPicture.Page), Plate = Of(PadPicture.Plate), Border = Of(PadPicture.Border), Light = Of(PadPicture.Light), Dark = Of(PadPicture.Dark),
        Dim = Of(PadPicture.Dim), Off = Of(PadPicture.Off), Marked = Of(PadPicture.OffDark), Red = Of(PadPicture.Red);

    /// <summary>The free edge at the sides, where the tabs begin, how high the strip of the prompts is and how much lies under it.</summary>
    public float Edge => Television ? 96 : 32;
    public float Top => Television ? 54 : 24;
    public float Strip => !Television ? 80 : Text > 1.25f ? 78 : 60; // beside the largest prompts the build's name takes two lines
    public float Under => Television ? 54 : 0;
    public float Foot => Strip + Under;

    private readonly Dictionary<(Color Fill, Color Border, float Line, float Radius, float Out), StyleBoxFlat> _boxes = [];
    private static FontVariation? _heavy;

    public static LauncherLook For(Vector2 screen, PadLook look) => new(Math.Min(screen.X / Width, screen.Y / Height), (float)look.Text, look.Television);

    /// <summary>The engine's own font, heavier.</summary>
    public static Font Heavy => _heavy ??= new FontVariation { BaseFont = ThemeDB.FallbackFont, VariationEmbolden = .7f };

    public float Px(float units) => units * Scale;
    public int Font(float units) => Math.Max(TextFloor, (int)Math.Round(units * Scale * Text));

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

    public void Dress(Label label, float size, Color colour, bool heavy = false)
    {
        label.AddThemeFontSizeOverride("font_size", Font(size));
        label.AddThemeColorOverride("font_color", colour);
        if (heavy) label.AddThemeFontOverride("font", Heavy); else label.RemoveThemeFontOverride("font");
    }

    /// <summary>A scroll bar that is seen whenever there is more than fits, wide enough for a finger beside the rows.</summary>
    public void Dress(ScrollContainer scroll)
    {
        var bar = scroll.GetVScrollBar();
        // The engine leaves beside the bar only the room the style asks for; a width of the bar's own would lie over the rows.
        var track = Box(Plate, Border, 1);
        track.ContentMarginLeft = track.ContentMarginRight = Px(ScrollBar) / 2;
        bar.AddThemeStyleboxOverride("scroll", track);
        foreach (var state in new[] { "grabber", "grabber_highlight", "grabber_pressed" }) bar.AddThemeStyleboxOverride(state, Box(Dim, Plate));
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
