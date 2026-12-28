using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3928 (ledger IB19): the hidden bar's hotkey window on its own layer, placed like the other compact windows
/// (<see cref="AreaCompactPanel"/>, <see cref="AreaMessagePopupView"/>): on the original's 800 × 600 screen
/// (<see cref="AreaOverWorldScreen"/>); under the hover tooltip and the windows, as they are.
/// </summary>
public partial class AreaHiddenHotkeyWindow : CanvasLayer
{
    private Control _root = null!;

    /// <summary>The window's slots.</summary>
    public AreaHotkeyBarView View { get; } = new() { Compact = true };

    public override void _Ready()
    {
        Name = "HiddenHotkeyWindow";
        Layer = 2;
        _root = new Control { Name = "Screen", MouseFilter = Control.MouseFilterEnum.Ignore, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        AddChild(_root);
        View.Position = new(0, HotkeyBarRules.HiddenY);
        _root.AddChild(View);
        GetViewport().SizeChanged += Place;
        InterfaceHd.Changed += Place;
        AreaGameBarPanel.InsetsChanged += Place;
        Place();
    }

    public override void _ExitTree() { GetViewport().SizeChanged -= Place; InterfaceHd.Changed -= Place; AreaGameBarPanel.InsetsChanged -= Place; }

    private void Place()
    {
        var size = GetViewport().GetVisibleRect().Size;
        var (origin, scale) = AreaOverWorldScreen.Frame(size);
        _root.Position = origin;
        _root.Scale = new(scale, scale);
        _root.TextureFilter = AreaOverWorldScreen.Filter(scale);
    }
}
