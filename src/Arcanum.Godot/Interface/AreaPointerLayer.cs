using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The canvas layer of a picture that goes with the pointer: a dragged hotkey entry, the item in the hand of an item window. It lies over the bars, the portraits, the gauges, the windows and the change of
/// place's veil (8), and under the panels outside the stack that own the input (19 and up). Its children draw in their owner's own coordinates, and it is shown only while the owner is. (ARC-UI-5488, ARC-UI-6382)
/// </summary>
internal sealed partial class AreaPointerLayer : CanvasLayer
{
    internal const int Number = 9;

    public AreaPointerLayer() { Layer = Number; }

    /// <summary>Takes the place, the scale and the visibility of <paramref name="owner"/>: a canvas layer inherits none of them from the control above it.</summary>
    internal void Follow(Control owner)
    {
        Visible = owner.IsVisibleInTree();
        Transform = owner.GetGlobalTransformWithCanvas();
    }

    /// <summary>The texture filter <paramref name="owner"/> draws with; a canvas layer cuts the inheritance, so its child takes it by name.</summary>
    internal static CanvasItem.TextureFilterEnum FilterOf(Control owner)
    {
        for (Node? node = owner; node is CanvasItem item; node = node.GetParent()) if (item.TextureFilter != CanvasItem.TextureFilterEnum.ParentNode) return item.TextureFilter;
        return CanvasItem.TextureFilterEnum.ParentNode;
    }
}
