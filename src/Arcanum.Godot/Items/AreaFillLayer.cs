using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The dark red fills of the inventory windows, over what the window has drawn and under the items that lie on them: each is added to the picture below it, channel by channel up to its top,
/// as the original's fill does (0x523120, mode 0). The window's own canvas mixes, so the fill is a child of its own and the item on it is drawn in the layer after it. (ARC-UI-6259)
/// </summary>
internal sealed partial class AreaFillLayer : Control
{
    internal Fill[] _fills = [];

    /// <summary>One fill: its rectangle in the window's own units and the colour it adds.</summary>
    internal readonly record struct Fill(Rect2 Rect, (int Red, int Green, int Blue) Colour);

    internal AreaFillLayer()
    {
        Name = "Fills";
        MouseFilter = MouseFilterEnum.Ignore;
        Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
    }

    /// <summary>Shows exactly <paramref name="fills"/>.</summary>
    internal void Set(IReadOnlyList<Fill> fills)
    {
        if (_fills.SequenceEqual(fills)) return;
        _fills = [.. fills];
        QueueRedraw();
    }

    public override void _Draw()
    {
        foreach (var fill in _fills) DrawRect(fill.Rect, new Color(fill.Colour.Red / 255f, fill.Colour.Green / 255f, fill.Colour.Blue / 255f));
    }
}
