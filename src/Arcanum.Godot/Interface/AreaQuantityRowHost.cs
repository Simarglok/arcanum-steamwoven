using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The black ground on the bottom strip's message window that holds the quantity question's diagnostic row (ARC-UI-2615), in the strip's coordinates.</summary>
internal sealed partial class AreaQuantityRowHost : PanelContainer
{
    public AreaQuantityRowHost()
    {
        var (x, y, width, height) = AreaMessageLayout.Window;
        (Name, Position, Size, Visible) = ("QuantityRowHost", new(x, y - AreaGameBarLayout.BottomTop), new(width, height), false);
        AddThemeStyleboxOverride("panel", new StyleBoxFlat { BgColor = Colors.Black });
    }
}
