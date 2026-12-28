using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-3343: a window that can hold the quantity question (interface mode 13, ledger QW2): the inventory window and the barter window. The bottom strip's quantity pane and its
/// message-window row (ARC-UI-1884, ARC-UI-2615) read the asking one through this surface.
/// </summary>
internal interface IAreaQuantityHost
{
    bool IsOpen { get; }
    /// <summary>The window shows the original look, not the diagnostic one.</summary>
    bool ArtMode { get; }
    /// <summary>The question is up.</summary>
    bool Asking { get; }
    /// <summary>The count and maximum while it asks, null otherwise.</summary>
    QuantityBar? Quantity { get; }
    void HideQuantityRow(bool hidden);
    void HostQuantityRow(Control? host);
    void PressQuantity(QuantityAction action, int digit = 0);
    void AcceptQuantity();
    void CancelQuantity();
}
