using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-020: one health or fatigue bar drawn as rectangles (no original fill art): the filled part grows from the left, or from
/// the bottom when <see cref="Vertical"/>; the empty part is drawn only when <see cref="DrawEmpty"/> (inside the interface bar's
/// vials the art shows it) and only while above 0, as the original's gauges. Its size is fixed (<see cref="Length"/> pixels along
/// the fill), so the filled pixels are the rule's for that length. The owner sets the fill and the colour.
/// </summary>
public partial class AreaLifeBar : Control
{
    public static readonly Color HealthColor = new(.78f, .14f, .12f);
    public static readonly Color PoisonedHealthColor = new(.32f, .72f, .18f);
    public static readonly Color FatigueColor = new(.24f, .44f, .86f);
    private static readonly Color EmptyColor = new(.05f, .05f, .07f, .9f);

    public bool Vertical { get; init; }
    /// <summary>The bar's length along the fill and its thickness, in pixels.</summary>
    public int Length { get; init; } = 96;
    public int Thickness { get; init; } = 5;
    public int Filled { get; private set; }
    public Color FillColor { get; private set; } = HealthColor;
    private bool _drawEmpty = true;
    public bool DrawEmpty { get => _drawEmpty; set { if (_drawEmpty == value) return; _drawEmpty = value; QueueRedraw(); } }
    private Vector2 BarSize => Vertical ? new Vector2(Thickness, Length) : new Vector2(Length, Thickness);

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = BarSize;
    }

    public void SetFill(int filled, Color color)
    {
        filled = Math.Clamp(filled, 0, Length);
        if (filled == Filled && color == FillColor) return;
        Filled = filled; FillColor = color;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (DrawEmpty && Filled < Length) DrawRect(new Rect2(Vector2.Zero, BarSize), EmptyColor);
        if (Filled <= 0) return;
        DrawRect(Vertical ? new Rect2(0, Length - Filled, Thickness, Filled) : new Rect2(0, 0, Filled, Thickness), FillColor);
    }
}

/// <summary>
/// ARC-UI-024: one of the PC's gauges in the interface bar's vial, drawn with the original's art (ledger PA1–PA3): the empty
/// vial's top rows over the empty part and the fill art from 8 rows above the fill line down to the gauge's bottom
/// (<see cref="LifeBarRules.GaugeArt"/>), both frame 0. Without the art (no game folder) the fill is a plain rectangle.
/// </summary>
public partial class AreaVialGauge : Control
{
    internal Texture2D? _fillArt, _emptyArt;
    private Color _fallback = AreaLifeBar.HealthColor;
    public int Filled { get; private set; }
    /// <summary>The fill art's number drawn (null for the plain fallback) and whether the empty vial art is drawn.</summary>
    public int? FillArt { get; private set; }
    public bool EmptyArt => _emptyArt is not null;

    private readonly LevelGlide _level = new();

    /// <summary>The height drawn now: <see cref="Filled"/>, or on its way there while the strip's glow is on. (ARC-UI-5807)</summary>
    internal double Level => _level.Shown;

    // The living liquid over the glass; null while the liquid is part of the gauge's own drawing. (ARC-UI-6780)
    private AreaLiquidView? _liquid;

    /// <summary>The liquid moves: the gauge draws the glass alone and the liquid is a view of its own over it.</summary>
    internal void Live(bool alive)
    {
        if (alive == _liquid is not null) { Pour(); return; }
        if (alive) AddChild(_liquid = new AreaLiquidView());
        else { RemoveChild(_liquid!); _liquid!.QueueFree(); _liquid = null; }
        Pour();
        QueueRedraw();
    }

    internal void Beat(double now, double light, double boil, double liquid) => _liquid?.Beat(now, light, boil, liquid);

    // The living liquid at the present height; green for the poisoned hero, whatever its art.
    private void Pour() => _liquid?.Fill(_level.Shown, _fillArt, _fallback, _fallback == AreaLifeBar.FatigueColor ? new(.35f, .45f, 1) : _fallback == AreaLifeBar.PoisonedHealthColor ? new(.5f, 1, .3f) : new(1, .35f, .25f), _fallback == AreaLifeBar.PoisonedHealthColor);

    /// <summary>The drawn height moved on.</summary>
    internal event Action? Moved;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetProcess(_level.Moving);
        CustomMinimumSize = new Vector2(AreaGameBarLayout.HealthGauge.Width, LifeBarRules.GaugeHeight);
    }

    /// <summary>Ends the way of the level at its height.</summary>
    internal void StandAtOnce() => Set(Filled, FillArt, _fillArt, _emptyArt, _fallback);

    /// <summary>Shows a height; <paramref name="atOnce"/>: without the way there.</summary>
    public void Set(int filled, int? art, Texture2D? fillArt, Texture2D? emptyArt, Color fallback, bool atOnce = true)
    {
        filled = Math.Clamp(filled, 0, LifeBarRules.GaugeHeight);
        var moved = _level.Moving;
        _level.To(filled, atOnce);
        SetProcess(_level.Moving);
        if (moved && !_level.Moving) QueueRedraw();
        if (filled == Filled && FillArt == (fillArt is null ? null : art) && _fillArt == fillArt && _emptyArt == emptyArt && _fallback == fallback) return;
        Filled = filled; FillArt = fillArt is null ? null : art; _fillArt = fillArt; _emptyArt = emptyArt; _fallback = fallback;
        // The kit's picture is near the screen's own size, not at it.
        TextureFilter = emptyArt is not null && SteamwovenKitStore.PartOf(emptyArt) is not null ? TextureFilterEnum.Linear : TextureFilterEnum.ParentNode;
        Pour();
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        _level.Step(delta);
        SetProcess(_level.Moving);
        Pour();
        QueueRedraw();
        Moved?.Invoke();
    }

    public override void _Draw()
    {
        var width = AreaGameBarLayout.HealthGauge.Width;
        if (_liquid is not null)
        {
            if (_emptyArt is not null) Glass(LifeBarRules.GaugeHeight);
            return;
        }
        if (_level.Moving) { DrawMoving(); return; }
        var (empty, top, source, rows) = LifeBarRules.GaugeArt(Filled, LifeBarRules.GaugeHeight);
        // Each part is cut from its art's top left (the empty vial is wider and taller than the gauge).
        if (_emptyArt is not null && empty > 0) Glass(empty);
        if (rows <= 0) return;
        if (_fillArt is null) { DrawRect(new Rect2(0, LifeBarRules.GaugeHeight - Filled, width, Filled), _fallback); return; }
        Cut(_fillArt, FillSize, new Rect2(0, top, width, rows), source);
    }

    // The arts' sizes, units: the picture may have any number of pixels a unit (the kit's has the window's).
    private static readonly Vector2 FillSize = new(AreaGameBarLayout.HealthGauge.Width, LifeBarRules.GaugeHeight + LifeBarRules.GaugeLip), EmptySize = new(34, 90);

    private void Glass(float height) => Cut(_emptyArt!, EmptySize, new Rect2(0, 0, AreaGameBarLayout.HealthGauge.Width, height), 0);

    private void Cut(Texture2D art, Vector2 units, Rect2 place, float from)
    {
        var pixels = art.GetSize() / units;
        DrawTextureRectRegion(art, place, new Rect2(new Vector2(0, from) * pixels, place.Size * pixels));
        if (AreaSourceProbe.On && SteamwovenKitStore.PartOf(art) is not null) AreaSourceProbe.Texture(this, place, art);
    }

    // The same two parts at a height between two units, on a whole device pixel.
    private void DrawMoving()
    {
        float width = AreaGameBarLayout.HealthGauge.Width, height = LifeBarRules.GaugeHeight, scale = Math.Max(GetGlobalTransformWithCanvas().Scale.Y, 0.01f);
        var empty = Math.Clamp(height - MathF.Round((float)_level.Shown * scale) / scale, 0, height);
        if (_emptyArt is not null && empty > 0) Glass(empty);
        if (empty >= height) return;
        if (_fillArt is null) { DrawRect(new Rect2(0, empty, width, height - empty), _fallback); return; }
        var top = Math.Max(0, empty - LifeBarRules.GaugeLip);
        Cut(_fillArt, FillSize, new Rect2(0, top, width, height - top), top - empty + LifeBarRules.GaugeLip);
    }
}

/// <summary>
/// ARC-UI-024: the original's compact panel (ledger PA4, PA5), shown while the interface bars are not drawn: a 49 × 102 window
/// with a (9, 9, 9) outline and divider, the health column (red, green while poisoned) and the fatigue column (blue) filled by
/// <see cref="LifeBarRules.CompactFill"/>, each number (<see cref="LifeBarRules.CompactNumber"/>) in white at its fill's top and
/// a poisoned PC's poison level 40 rows lower. ARC-UI-2795: the numbers are drawn in the original's font (art 229 <c>Flare12Font</c>, white; the HD redraw with
/// the HD interface on, <see cref="AreaArtLabel"/>), not Godot's default font.
/// </summary>
public partial class AreaCompactPanel : Control
{
    internal (int Top, int Rows) _health, _fatigue;
    internal bool _poisoned;
    internal AreaArtLabel _healthNumber = null!, _fatigueNumber = null!, _poison = null!;

    private static Color Rgb((int R, int G, int B) c) => Color.Color8((byte)c.R, (byte)c.G, (byte)c.B);

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
        var (_, _, width, height) = AreaCompactPanelLayout.Window;
        Size = CustomMinimumSize = new Vector2(width, height);
        _healthNumber = Number("HealthNumber"); _fatigueNumber = Number("FatigueNumber"); _poison = Number("Poison");
    }

    private AreaArtLabel Number(string name)
    {
        var label = new AreaArtLabel { Name = name, Align = AreaArtLabel.Alignment.Centre, Size = new Vector2(AreaCompactPanelLayout.ColumnWidth, 12), Face = _font };
        AddChild(label);
        return label;
    }

    private AreaArtFontFace? _font;

    /// <summary>ARC-UI-2795: the number font (art 229); null draws no number.</summary>
    public void SetFont(AreaArtFontFace? face)
    {
        _font = face;
        foreach (var number in new[] { _healthNumber, _fatigueNumber, _poison }) if (number is not null) number.Face = face;
    }

    public void Set(AreaLife life)
    {
        _health = LifeBarRules.CompactFill(life.Health, life.MaxHealth, fatigue: false);
        _fatigue = LifeBarRules.CompactFill(life.Fatigue, life.MaxFatigue, fatigue: true);
        _poisoned = life.Poisoned;
        _healthNumber.Text = LifeBarRules.CompactNumber(life.Health);
        _fatigueNumber.Text = LifeBarRules.CompactNumber(life.Fatigue);
        _poison.Visible = life.Poisoned;
        _poison.Text = life.Poisoned ? LifeBarRules.CompactNumber(life.Poison) : "";
        _healthNumber.Position = new Vector2(AreaCompactPanelLayout.HealthX, _health.Top);
        _fatigueNumber.Position = new Vector2(AreaCompactPanelLayout.FatigueX, _fatigue.Top);
        _poison.Position = new Vector2(AreaCompactPanelLayout.HealthX, _health.Top + LifeBarRules.CompactPoisonOffset);
        QueueRedraw();
    }

    /// <summary>ARC-UI-4032 (ledger IB14): the window takes the pointer over the pixels it draws only (the original's window hit test
    /// skips colour-key pixels) while its mouse filter stops it, which the owner sets while F10 has hidden the bar; it has no click or
    /// hover action of its own.</summary>
    public override bool _HasPoint(Vector2 point)
    {
        int x = (int)MathF.Floor(point.X), y = (int)MathF.Floor(point.Y);
        var (_, _, width, height) = AreaCompactPanelLayout.Window;
        if (x < 0 || y < 0 || x >= width || y >= height) return false;
        if (AreaCompactPanelLayout.Draws(x, y, _health, _fatigue)) return true;
        foreach (var number in new[] { _healthNumber, _fatigueNumber, _poison })
            if (number.Visible && number.Inks(point - number.Position)) return true;
        return false;
    }

    public override void _Draw()
    {
        // The window's colour key (0, 155, 0) is transparent: only the outline, the divider and the fills show.
        var (_, _, width, height) = AreaCompactPanelLayout.Window;
        var dark = Rgb(AreaCompactPanelLayout.Outline);
        DrawRect(new Rect2(0.5f, 0.5f, width - 1, height - 1), dark, filled: false, width: 1);
        var (x, top, bottom) = AreaCompactPanelLayout.Divider;
        DrawLine(new Vector2(x + .5f, top), new Vector2(x + .5f, bottom + 1), dark, 1);
        if (_health.Rows > 0)
            DrawRect(new Rect2(AreaCompactPanelLayout.HealthX, _health.Top, AreaCompactPanelLayout.ColumnWidth, _health.Rows),
                Rgb(_poisoned ? AreaCompactPanelLayout.PoisonedHealth : AreaCompactPanelLayout.Health));
        if (_fatigue.Rows > 0)
            DrawRect(new Rect2(AreaCompactPanelLayout.FatigueX, _fatigue.Top, AreaCompactPanelLayout.ColumnWidth, _fatigue.Rows), Rgb(AreaCompactPanelLayout.Fatigue));
    }
}

/// <summary>
/// ARC-UI-020 (ledger CH7): the PC's two gauges, health and fatigue, each 88 px high filled from the bottom
/// (<see cref="LifeBarRules.GaugeFill"/>), with the current value printed under it (<see cref="LifeBarRules.GaugeNumber"/>) and,
/// while the PC is poisoned, the health gauge in its poisoned art and the poison level over it. While the interface bars
/// (ARC-UI-018) are shown the gauges fill the bottom strip's vials at the original's places (health 14, 472 and fatigue 754, 473 of
/// the 800 × 600 screen, the numbers at 15, 578, 755, 578 and the poison at 15, 500), at the bars' scale and over them, with the
/// vial art (ARC-UI-024, <see cref="AreaVialGauge"/>); otherwise the original's compact panel (<see cref="AreaCompactPanel"/>)
/// stands at the screen's bottom right, as the original draws it with the interface hidden.
/// </summary>
public partial class AreaHeroGauges : CanvasLayer
{
    private Control _root = null!;
    internal AreaVialGauge _health = null!;
    internal AreaVialGauge _fatigue = null!;
    internal AreaCompactPanel _compact = null!;
    internal AreaBarNumber _healthNumber = null!;
    internal AreaBarNumber _fatigueNumber = null!;
    internal AreaBarNumber _poison = null!;
    private AreaGameBarPanel? _bars;
    internal AreaLife _life;
    private (ObjectMark? Game, int Map) _of;

    /// <summary>ARC-UI-4032: whether the shown compact panel takes the pointer at a window point: a drawn pixel of it while the bar is hidden.</summary>
    internal bool CompactCovers(Vector2 screen) => Visible && _compact is { Visible: true, MouseFilter: Control.MouseFilterEnum.Stop }
        && _compact._HasPoint(_compact.GetGlobalTransformWithCanvas().AffineInverse() * screen);

    public override void _Ready()
    {
        // Nearest, as the bars' strips: the numbers are scaled with them by the whole factor.
        _root = new Control { Name = "HeroGauges", MouseFilter = Control.MouseFilterEnum.Ignore, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        AddChild(_root);
        _health = new AreaVialGauge { Name = "HealthGauge" };
        _fatigue = new AreaVialGauge { Name = "FatigueGauge" };
        _compact = new AreaCompactPanel { Name = "CompactPanel" };
        // ARC-UI-2368: the digit writer's slots (ledger BC5, BC9): black fill (not the poison's), white bar font with a shadow.
        _healthNumber = Number("HealthNumber", BarNumberRules.Health); _fatigueNumber = Number("FatigueNumber", BarNumberRules.Fatigue); _poison = Number("Poison", BarNumberRules.Poison);
        _health.Moved += Light; _fatigue.Moved += Light;
        StripGlow.Changed += LevelsAtOnce;
        _root.AddChild(_health); _root.AddChild(_fatigue); _root.AddChild(_compact);
        _root.AddChild(_healthNumber); _root.AddChild(_fatigueNumber); _root.AddChild(_poison);
        GetViewport().SizeChanged += LookChanged;
        AreaGameBarPanel.InsetsChanged += LookChanged;
        InterfaceHd.Changed += LookChanged;
        Hide();
    }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= LookChanged;
        AreaGameBarPanel.InsetsChanged -= LookChanged;
        InterfaceHd.Changed -= LookChanged;
        StripGlow.Changed -= LevelsAtOnce;
    }

    // The liquids as drawn light the strip under them. (ARC-UI-5807)
    private void Light()
    {
        var shown = Visible && _health.Visible;
        _bars?._glow.Vials(_health, _fatigue);
        _bars?._glow.Columns(shown ? _health.Level : 0, _life.Poisoned, shown ? _fatigue.Level : 0);
    }

    private void LevelsAtOnce()
    {
        foreach (var gauge in new[] { _health, _fatigue }) gauge.StandAtOnce();
        Light();
    }

    private static AreaBarNumber Number(string name, int slot)
    {
        var (x, y, width, height) = BarNumberRules.Slot(slot);
        return new(BarNumberRules.Filled(slot)) { Name = name, MouseFilter = Control.MouseFilterEnum.Ignore, Position = new(x, y), Size = new(width, height) };
    }

    /// <summary>ARC-UI-2368: the bar font (art 171) the numbers are written in; null: the stand-in font.</summary>
    public void SetFont(AreaArtFontFace? face) => _healthNumber.Face = _fatigueNumber.Face = _poison.Face = face;

    /// <summary>ARC-UI-2795: the text font (art 229) the compact panel's numbers are written in.</summary>
    public void SetCompactFont(AreaArtFontFace? face) => _compact.SetFont(face);

    /// <summary>Shows the PC's values, in the vials of <paramref name="bars"/> when given (shown), else in the compact panel; or
    /// hides the gauges (null life). <paramref name="barHidden"/> (F10, ARC-UI-4032) makes the compact panel take the pointer over its
    /// drawn pixels. <paramref name="of"/> is the game and the map the values belong to: with another one, or when the vials were not on the screen, the levels stand at once.</summary>
    public void Show(AreaLife? life, AreaGameBarPanel? bars, bool barHidden = false, (ObjectMark? Game, int Map) of = default)
    {
        if (life is not { } value) { Hide(); Light(); return; }
        var atOnce = !StripGlow.Smooth || !Visible || !_health.Visible || _of != of;
        _of = of;
        _life = value;
        _bars = bars;
        Vials(atOnce);
        _healthNumber.Text = LifeBarRules.GaugeNumber(value.Health);
        _fatigueNumber.Text = LifeBarRules.GaugeNumber(value.Fatigue);
        _poison.Text = value.Poisoned ? LifeBarRules.GaugeNumber(value.Poison) : "";
        _compact.Set(value);
        _compact.MouseFilter = barHidden ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore;
        Show();
        Place();
    }

    // The vials' values and pictures: the kit's of the window's own step while the Steamwoven look is on, else the bars' frames.
    private void Vials(bool atOnce)
    {
        var healthArt = _life.Poisoned ? AreaGameBarLayout.PoisonedVialArt : AreaGameBarLayout.HealthVialArt;
        var screen = GetViewport().GetVisibleRect().Size;
        Texture2D? Art(int number) => _bars is null ? null : AreaKitGauges.Texture(number, screen) ?? _bars.ArtFrame(number);
        var empty = Art(AreaGameBarLayout.EmptyVialArt);
        _health.Set(LifeBarRules.GaugeFill(_life.Health, _life.MaxHealth, LifeBarRules.GaugeHeight), healthArt, Art(healthArt), empty,
            _life.Poisoned ? AreaLifeBar.PoisonedHealthColor : AreaLifeBar.HealthColor, atOnce);
        _fatigue.Set(LifeBarRules.GaugeFill(_life.Fatigue, _life.MaxFatigue, LifeBarRules.GaugeHeight), AreaGameBarLayout.FatigueVialArt,
            Art(AreaGameBarLayout.FatigueVialArt), empty, AreaLifeBar.FatigueColor, atOnce);
    }

    // Another look or window size: the shown vials take its pictures at once, not with the next change of the hero.
    private void LookChanged()
    {
        if (Visible) Vials(atOnce: false);
        Place();
    }

    private static void Put(Control control, Rect2 rect) { control.Position = rect.Position; control.Size = rect.Size; }

    private void Place()
    {
        if (_root is null) return;
        var size = GetViewport().GetVisibleRect().Size;
        var inBars = _bars is { Visible: true } && AreaGameBarPanel.BottomInset > 0;
        // Over the bars (layer 5) in their vials; without them under the hover tooltip (layer 3), which may flip into the bottom
        // right corner, and under the windows (layer 4).
        Layer = inBars ? 6 : 2;
        _health.Visible = _fatigue.Visible = _healthNumber.Visible = _fatigueNumber.Visible = inBars;
        _poison.Visible = inBars && _life.Poisoned;
        _compact.Visible = !inBars;
        // The bars' own placement, or while they are hidden the same screen without them.
        // ARC-UI-2452: in the Steamwoven layout the screen lies where the strips put it, at the strips' fractional scale.
        var (origin, scale) = inBars ? _bars!.ScreenFrame(size) : AreaOverWorldScreen.Frame(size);
        _root.Position = origin;
        _root.Scale = new(scale, scale);
        _root.TextureFilter = inBars ? CanvasItem.TextureFilterEnum.Nearest : AreaOverWorldScreen.Filter(scale);
        if (!inBars)
        {
            var (x, y, width, height) = AreaCompactPanelLayout.Window;
            Put(_compact, new Rect2(x, y, width, height));
            Light();
            return;
        }
        var (hx, hy, hw, hh) = AreaGameBarLayout.HealthGauge; var (fx, fy, fw, fh) = AreaGameBarLayout.FatigueGauge;
        Put(_health, new Rect2(hx, hy, hw, hh)); Put(_fatigue, new Rect2(fx, fy, fw, fh));
        Light();
    }
}

/// <summary>ARC-UI-020 (ledger CH8): the hovered critter's health and fatigue bars under its name in the tooltip (the original
/// draws them side by side on its description line; the tooltip stacks them), each with its text (<see cref="LifeBarRules.HoverText"/>: "current/maximum" for the PC's followers, a percent for anyone else) and the
/// original's fill (<see cref="LifeBarRules.HoverFill"/>); the health bar takes the poisoned colour while the critter is poisoned.</summary>
public partial class AreaHoverLifeBars : VBoxContainer
{
    public const int BarWidth = 120;
    internal AreaLifeBar _health = null!;
    internal AreaLifeBar _fatigue = null!;
    internal AreaArtLabel _healthText = null!;
    internal AreaArtLabel _fatigueText = null!;
    private AreaArtFontFace? _font;

    /// <summary>ARC-UI-2940: the font of the two texts (art 229, the original's, white); null draws no text.</summary>
    public void SetFont(AreaArtFontFace? face)
    {
        _font = face;
        foreach (var text in new[] { _healthText, _fatigueText })
            if (text is not null) { text.Face = face; Fit(text); }
    }

    private void Fit(AreaArtLabel text) => text.CustomMinimumSize = _font is { } face ? new Vector2(text.TextWidth, AreaTextFontLayout.LineHeight(face.Frames)) : Vector2.Zero;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AddThemeConstantOverride("separation", 2);
        (_health, _healthText) = Pair("Health");
        (_fatigue, _fatigueText) = Pair("Fatigue");
        Visible = false;
    }

    private (AreaLifeBar, AreaArtLabel) Pair(string name)
    {
        var row = new HBoxContainer { Name = name, MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 6);
        var bar = new AreaLifeBar { Name = name + "Bar", Length = BarWidth, Thickness = 8, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var text = new AreaArtLabel { Name = name + "Text", Face = _font, Colour = (255, 255, 255) };
        row.AddChild(bar); row.AddChild(text); AddChild(row);
        return (bar, text);
    }

    /// <summary>Shows the bars of a critter (its life and whether it is on the PC's side), or hides them (null).</summary>
    public void Show((AreaLife Life, bool PcSide)? critter)
    {
        if (critter is not { } shown) { Visible = false; return; }
        var life = shown.Life;
        _health.SetFill(LifeBarRules.HoverFill(LifeBarRules.Percent(life.Health, life.MaxHealth), BarWidth), life.Poisoned ? AreaLifeBar.PoisonedHealthColor : AreaLifeBar.HealthColor);
        _fatigue.SetFill(LifeBarRules.HoverFill(LifeBarRules.Percent(life.Fatigue, life.MaxFatigue), BarWidth), AreaLifeBar.FatigueColor);
        _healthText.Text = LifeBarRules.HoverText(life.Health, life.MaxHealth, shown.PcSide);
        _fatigueText.Text = LifeBarRules.HoverText(life.Fatigue, life.MaxFatigue, shown.PcSide);
        Fit(_healthText); Fit(_fatigueText);
        Visible = true;
    }
}

/// <summary>ARC-UI-057 (ledger CH8, OH7): the hovered critter's bars in the message window, in the bottom strip's own frame: health on the
/// third line (290, 546) and fatigue on the fourth (290, 564), each 235 px long (its art's width) with its text (<see cref="LifeBarRules.HoverText"/>)
/// right-aligned on its line; the health bar takes the poisoned colour while the critter is poisoned. The original's bar art (463–466,
/// 665, 666) is drawn as the original does: the full bar from the left, over it the empty one from the right, from the kit with the Steamwoven look on (<see cref="KitGauges"/>), else from the art's own frames (the HD pack's with HD on); without the art the viewer's bar colours stand in.</summary>
public partial class AreaWindowLifeBars : Control
{
    /// <summary>ARC-UI-2795 (exe 0x554640): the bar is drawn at its art's own width, 235 (arts 463-466, 665, 666 are 235 × 11), not at its rectangle's 291; the text is right-aligned to the rectangle's right edge (flag 2, 0x550A10), so it stands beside the bar, not on it.</summary>
    public const int BarWidth = 235, TextWidth = 291, LineHeight = 18, BarThickness = 8;
    public static readonly (int X, int Y) HealthLine = (290, 546), FatigueLine = (290, 564);
    /// <summary>ARC-UI-2795 (exe 0x553F70): the health text is drawn in font 0x64C49C (art 229, red), the fatigue text in 0x64C500 (art 229, blue).</summary>
    public static readonly (byte R, byte G, byte B) HealthTextColour = (255, 0, 0), FatigueTextColour = (0, 0, 255);
    internal AreaLifeBar _health = null!;
    internal AreaLifeBar _fatigue = null!;
    internal AreaArtLabel _healthText = null!;
    internal AreaArtLabel _fatigueText = null!;
    private AreaArtFontFace? _font;
    internal readonly AreaKitFaceLayer _kitBars = new() { Name = "KitBars" };
    // The art's own frames, sampled as everything else the strip draws. (ARC-UI-6793)
    internal readonly AreaKitFaceLayer _artBars = new(TextureFilterEnum.ParentNode) { Name = "ArtBars" };
    private Func<int, Texture2D[]?>? _art;
    private (int Health, int Fatigue, bool Poisoned) _percents;

    public override void _Ready()
    {
        Name = "HoverWindowLifeBars";
        MouseFilter = MouseFilterEnum.Ignore;
        AddChild(_kitBars);
        AddChild(_artBars);
        (_health, _healthText) = Line("Health", HealthLine);
        (_fatigue, _fatigueText) = Line("Fatigue", FatigueLine);
        Visible = false;
    }

    /// <summary>ARC-UI-2795: the font of the two texts (art 229 <c>Flare12Font</c>; health in red, fatigue in blue, ledger IW47); null draws no text.</summary>
    public void SetFont(AreaArtFontFace? face)
    {
        _font = face;
        if (_healthText is not null) _healthText.Face = face;
        if (_fatigueText is not null) _fatigueText.Face = face;
    }

    /// <summary>The frames of a bar's art by its number (null: no game art, the plain bars stand in). (ARC-UI-6793)</summary>
    internal Func<int, Texture2D[]?>? Art { get => _art; set { _art = value; QueueRedraw(); } }

    // Another look or window size takes its own pictures while the pointer rests on the critter.
    public override void _EnterTree() { InterfaceHd.Changed += QueueRedraw; GetViewport().SizeChanged += QueueRedraw; }

    public override void _ExitTree() { InterfaceHd.Changed -= QueueRedraw; GetViewport().SizeChanged -= QueueRedraw; }

    private (AreaLifeBar, AreaArtLabel) Line(string name, (int X, int Y) at)
    {
        var top = at.Y - AreaGameBarLayout.BottomTop;
        var bar = new AreaLifeBar { Name = name + "Bar", Length = BarWidth, Thickness = BarThickness, Position = new Vector2(at.X, top) }; // ARC-UI-2795: the bar and its text start at the rectangle's top (exe 0x554640, 0x550A10)
        var text = new AreaArtLabel
        {
            Name = name + "Text", Align = AreaArtLabel.Alignment.Right, Position = new Vector2(at.X, top), Size = new Vector2(TextWidth, LineHeight), Face = _font,
            Colour = name == "Health" ? HealthTextColour : FatigueTextColour,
        };
        AddChild(bar); AddChild(text);
        return (bar, text);
    }

    /// <summary>Shows the bars of a critter (its life and whether it is on the PC's side), or hides them (null).</summary>
    public void Show((AreaLife Life, bool PcSide)? critter)
    {
        if (critter is not { } shown) { Visible = false; return; }
        var life = shown.Life;
        _health.SetFill(LifeBarRules.HoverFill(LifeBarRules.Percent(life.Health, life.MaxHealth), BarWidth), life.Poisoned ? AreaLifeBar.PoisonedHealthColor : AreaLifeBar.HealthColor);
        _fatigue.SetFill(LifeBarRules.HoverFill(LifeBarRules.Percent(life.Fatigue, life.MaxFatigue), BarWidth), AreaLifeBar.FatigueColor);
        _healthText.Text = LifeBarRules.HoverText(life.Health, life.MaxHealth, shown.PcSide);
        _fatigueText.Text = LifeBarRules.HoverText(life.Fatigue, life.MaxFatigue, shown.PcSide);
        Visible = true;
        var percents = (LifeBarRules.Percent(life.Health, life.MaxHealth), LifeBarRules.Percent(life.Fatigue, life.MaxFatigue), life.Poisoned);
        if (percents == _percents) return;
        _percents = percents;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var kit = Bars((art, rect, shown) => AreaKitGauges.Item(art, rect, this, shown));
        var own = kit.Count > 0 ? [] : Bars((art, rect, shown) => _art?.Invoke(art) is [var frame, ..]
            ? new(art, frame, rect, new Rect2(shown.From, 0, shown.To - shown.From, KitGauges.HoverBarHeight)) : null);
        _kitBars.Show(kit);
        _artBars.Show(own);
        _health.Visible = _fatigue.Visible = kit.Count + own.Count == 0;
    }

    // The parts of both bars from one source, or none when it lacks one of them.
    private List<AreaKitFaceLayer.Item> Bars(Func<int, Rect2, (float From, float To, float Width), AreaKitFaceLayer.Item?> source)
    {
        const int width = KitGauges.HoverBarWidth;
        var parts = new List<AreaKitFaceLayer.Item?>();
        Bar(_percents.Health, HealthLine, _percents.Poisoned ? KitGauges.PoisonedFull : KitGauges.HealthFull, _percents.Poisoned ? KitGauges.PoisonedEmpty : KitGauges.HealthEmpty);
        Bar(_percents.Fatigue, FatigueLine, KitGauges.FatigueFull, KitGauges.FatigueEmpty);
        return parts.Contains(null) ? [] : [.. parts.OfType<AreaKitFaceLayer.Item>()];

        void Bar(int percent, (int X, int Y) at, int full, int empty)
        {
            Part(full, 0, LifeBarRules.HoverFill(percent, width));
            Part(empty, width - LifeBarRules.HoverEmpty(percent, width), width);

            void Part(int art, int from, int to)
            {
                if (from < to) parts.Add(source(art, new Rect2(at.X + from, at.Y - AreaGameBarLayout.BottomTop, to - from, KitGauges.HoverBarHeight), (from, to, width)));
            }
        }
    }
}
