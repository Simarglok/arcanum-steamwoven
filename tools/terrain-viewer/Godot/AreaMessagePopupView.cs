using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3740 (ledger IB7, IB9): the compact message popup drawn: the 385 × 84 container at (210, 479) of the 800 × 600 screen, placed
/// like the <see cref="AreaCompactPanel"/> (whole factor, centred, at the window's bottom, in both layouts), filled and outlined, with
/// the message window's icon and texts in the original's fonts. It takes the pointer over its rectangle, so the world under it gets
/// neither hover nor click, as the original's window. <see cref="AreaMessagePopup"/> holds when it shows.
/// </summary>
public partial class AreaMessagePopupView : CanvasLayer
{
    private Control _root = null!, _box = null!;
    private AreaMessageLogView _message = null!;

    internal AreaMessageLogView MessageForSelfTest => _message;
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
        _message = new AreaMessageLogView { InPopup = true, Position = new(-x, AreaGameBarLayout.BottomTop + AreaMessagePopup.ContentOffsetY - y) };
        _box.AddChild(_message);
        GetViewport().SizeChanged += Place;
        Place();
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= Place;

    private void DrawBox()
    {
        var (_, _, width, height) = AreaMessagePopup.Window;
        var fill = Color.Color8(AreaMessagePopup.FillLevel, AreaMessagePopup.FillLevel, AreaMessagePopup.FillLevel);
        var outline = Color.Color8(AreaMessagePopup.OutlineLevel, AreaMessagePopup.OutlineLevel, AreaMessagePopup.OutlineLevel);
        _box.DrawRect(new Rect2(0, 0, width, height), fill);
        _box.DrawRect(new Rect2(.5f, .5f, width - 1, height - 1), outline, filled: false, width: 1);
    }

    private void Place()
    {
        var size = GetViewport().GetVisibleRect().Size;
        var factor = AreaGameBarPanel.ScreenFactor(size);
        _root.Position = new Vector2(AreaGameBarPanel.ScreenLeft(size, factor), size.Y - AreaGameBarLayout.ScreenHeight * factor);
        _root.Scale = new(factor, factor);
    }
}
