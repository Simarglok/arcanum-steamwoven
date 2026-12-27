using Arcanum.Input;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The replies under the pad: each reply that can be chosen is a place, and the one the pad stands on is lit as under the pointer.</summary>
public partial class AreaConversationPanel : IFocusSurface
{
    object? IFocusSurface.FocusScene => (_conversation, _conversation?.Turn);

    // The places are read from the rows on the screen, so they are in screen pixels already.
    Transform2D IFocusSurface.FocusToScreen => Transform2D.Identity;

    private IEnumerable<Button> FocusButtons() => _buttons.Where(button => !button.Disabled).Concat(LeaveOffered ? [_leave] : []);

    public FocusMap FocusPlaces() => new([.. FocusButtons().Where(button => button.IsVisibleInTree() && button.Size is { X: > 0, Y: > 0 }).Select(button =>
    {
        var rect = button.GetGlobalTransformWithCanvas() * new Rect2(Vector2.Zero, button.Size);
        return new FocusTarget(button.Name, "replies", new(rect.Position.X, rect.Position.Y, rect.Size.X, rect.Size.Y));
    })]);

    private Button? FocusButton(FocusTarget target) => FocusButtons().FirstOrDefault(button => button.Name == target.Id);

    void IFocusSurface.FocusOn(FocusTarget target)
    {
        // Only one row is lit: the pointer that rests over another one lights it again when it moves.
        (_focusLit, _pointer, _hoverStale) = (true, null, false);
        _hover?.Leave();
        FocusButton(target)?.GrabFocus();
    }

    void IFocusSurface.FocusLeft() => _focusLit = false;

    void IFocusSurface.FocusPress(FocusTarget target) => FocusButton(target)?.EmitSignal(BaseButton.SignalName.Pressed);
}
