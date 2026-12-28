using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>Where the quantity question's diagnostic row waits while the interface bar is hidden: it lays nothing out in its window, is not seen, takes no pointer and keeps the focus for the pad.</summary>
internal sealed partial class AreaQuantityRowRest : CanvasLayer
{
    public Control Place { get; } = new() { Modulate = new Color(1, 1, 1, 0), MouseFilter = Control.MouseFilterEnum.Ignore };

    public AreaQuantityRowRest()
    {
        Name = "QuantityRowRest";
        AddChild(Place);
    }
}
