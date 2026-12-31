using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3740 (ledger IB7, IB9): the compact message popup drawn: the 385 × 84 container at (210, 479) of the 800 × 600 screen, placed
/// like the <see cref="AreaCompactPanel"/> (<see cref="AreaOverWorldScreen"/>), filled and outlined, with
/// the message window's icon and texts in the original's fonts. It takes the pointer over its rectangle, so the world under it gets
/// neither hover nor click, as the original's window. ARC-UI-3912: a hovered object's window (with a critter's portrait and bars) and a
/// pane's hover text are drawn here too. <see cref="AreaMessagePopup"/> holds when it shows.
/// </summary>
public partial class AreaMessagePopupView : CanvasLayer
{
    private Control _root = null!, _box = null!;
    internal AreaMessageLogView _message = null!;
    // ARC-UI-3912: a hovered critter's portrait and bars, and the outline drawn again over a combat panel's arts (0x554B00 → 0x568E70).
    internal TextureRect _portrait = null!;
    private AreaWindowLifeBars _bars = null!;
    private Control _outline = null!;

    internal AreaWindowLifeBars Bars => _bars;
    /// <summary>The container's window rectangle.</summary>
    internal Rect2 RectForSelfTest => _box.GetGlobalRect();
    internal AreaMessageLogView Message => _message;

    public override void _Ready()
    {
        // Under the hover tooltip (layer 3) and the windows (layer 4), as the compact panel.
        Layer = 2;
        _root = new Control { Name = "MessagePopup", MouseFilter = Control.MouseFilterEnum.Ignore, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        AddChild(_root);
        var (x, y, width, height) = AreaMessagePopup.Window;
        _box = new Control { Name = "Container", Position = new(x, y), Size = new(width, height), ClipContents = true, MouseFilter = Control.MouseFilterEnum.Stop };
        _box.Draw += DrawBox;
        _root.AddChild(_box);
        // The view draws in the bottom strip's coordinates: this puts its screen places ContentOffsetY higher than the bar draws them.
        var strip = new Vector2(-x, AreaGameBarLayout.BottomTop + AreaMessagePopup.ContentOffsetY - y);
        _message = new AreaMessageLogView { InPopup = true, Position = strip };
        _box.AddChild(_message);
        var (ix, iy) = AreaGameBarLayout.HoverImage;
        _portrait = new TextureRect
        {
            Name = "HoverPortrait", ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Keep,
            Position = strip + new Vector2(ix + AreaMessagePopup.PortraitOffsetX, iy - AreaGameBarLayout.BottomTop), MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = new(AreaGameBarLayout.HoverPortraitSize, AreaGameBarLayout.HoverPortraitSize), Visible = false,
        };
        _box.AddChild(_portrait);
        _bars = new AreaWindowLifeBars { Position = strip };
        _box.AddChild(_bars);
        _outline = new Control { Name = "Outline", Size = new(width, height), MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _outline.Draw += () => DrawOutline(_outline);
        _box.AddChild(_outline);
        GetViewport().SizeChanged += Place;
        InterfaceHd.Changed += Place;
        AreaGameBarPanel.InsetsChanged += Place;
        Place();
    }

    public override void _ExitTree() { GetViewport().SizeChanged -= Place; InterfaceHd.Changed -= Place; AreaGameBarPanel.InsetsChanged -= Place; }

    private void DrawBox()
    {
        var (_, _, width, height) = AreaMessagePopup.Window;
        var fill = Color.Color8(AreaMessagePopup.FillLevel, AreaMessagePopup.FillLevel, AreaMessagePopup.FillLevel);
        _box.DrawRect(new Rect2(0, 0, width, height), fill);
        DrawOutline(_box);
    }

    private static void DrawOutline(Control on)
    {
        var (_, _, width, height) = AreaMessagePopup.Window;
        var outline = Color.Color8(AreaMessagePopup.OutlineLevel, AreaMessagePopup.OutlineLevel, AreaMessagePopup.OutlineLevel);
        on.DrawRect(new Rect2(.5f, .5f, width - 1, height - 1), outline, filled: false, width: 1);
    }

    /// <summary>The log and the popup's own textures of the interface arts, for the message and the hovered critter's bars. (ARC-UI-6793)</summary>
    internal void Bind(AreaMessageLog log, IReadOnlyDictionary<int, Texture2D[]> art)
    {
        _message.Bind(log, art);
        _bars.Art = art.GetValueOrDefault;
    }

    /// <summary>ARC-UI-3912: a hovered critter's portrait in the popup (null hides it).</summary>
    public void ShowHoverPortrait(Texture2D? portrait)
    {
        _portrait.Texture = portrait;
        _portrait.Visible = portrait is not null;
    }

    /// <summary>Draws the message window's entry or pane name; the portrait and bars of an object window are given afterwards.</summary>
    public void Redraw(AreaMessageEntry? entry)
    {
        ShowHoverPortrait(null);
        _bars.Show(null);
        _outline.Visible = entry?.CombatPanel is not null;
        _message.Render();
    }

    private void Place()
    {
        var size = GetViewport().GetVisibleRect().Size;
        var (origin, scale) = AreaOverWorldScreen.Frame(size);
        _root.Position = origin;
        _root.Scale = new(scale, scale);
        _root.TextureFilter = AreaOverWorldScreen.Filter(scale);
    }
}
