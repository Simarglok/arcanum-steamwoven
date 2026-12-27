using Arcanum.Input;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The quantity question under the pad: its five buttons are the places.</summary>
public partial class AreaQuantityPaneView : IFocusSurface
{
    object? IFocusSurface.FocusScene => null;

    Transform2D IFocusSurface.FocusToScreen => GetGlobalTransformWithCanvas();

    public FocusMap FocusPlaces() => new([.. _buttons.Where(button => button.Visible && button.Size is { X: > 0, Y: > 0 })
        .Select(button => new FocusTarget(button.Name, "quantity", new(button.Position.X, button.Position.Y, button.Size.X, button.Size.Y)))]);

    private int FocusIndex(FocusTarget target) => Array.FindIndex(_buttons, button => button.Name == target.Id);

    void IFocusSurface.FocusOn(FocusTarget target) { _hovered = FocusIndex(target); Render(); }

    void IFocusSurface.FocusLeft() { _hovered = null; Render(); }

    void IFocusSurface.FocusPress(FocusTarget target)
    {
        if (FocusIndex(target) is not (>= 0 and var index)) return;
        ButtonPressed?.Invoke(QuantityPaneRules.Buttons[index].Action);
        ButtonReleased?.Invoke(QuantityPaneRules.Buttons[index].Action, true);
    }
}
