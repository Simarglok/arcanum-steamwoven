using Arcanum.Input;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// A thing of the bag in hand, over its page: the D-pad or the left stick moves it cell by cell inside the grid, A lays it down where nothing is in the way, B leaves it where it was. Until A
/// nothing has moved. Whether the game takes the thing there it says itself when A is pressed.
/// </summary>
public sealed class PadBagMovePage(IPadBagPort bag, AreaGridItem thing, string name, IPadLayers layers) : IPadPage
{
    public const string PutDown = "put down", InHand = "in hand", Room = "room";
    private int _slot = thing.Slot;

    public PadLayer Layer { get; } = new("bag move", PadLayer.Row(PutDown, "Put down", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Put back", ControllerButtons.B)) { FirstFocus = InHand };

    // The thing as it lies now; null when it is no longer in the bag.
    private AreaGridItem? Now(out AreaGridItem? inTheWay)
    {
        var now = bag.View?.Grid.FirstOrDefault(item => item.Entity == thing.Entity);
        inTheWay = now is null ? null : AreaInventoryDrag.InTheWay(bag.View!.Grid, now, _slot);
        return now;
    }

    public IReadOnlyList<PadElement> Elements()
    {
        if (Now(out var other) is not { } now) { layers.Close(Layer.Id); return []; }
        return
        [
            new(Room, PadElementKind.Label, PadBagPage.ButtonRow, other is null ? "It fits here" : "In the way: " + (bag.Describe(other.Entity, focused: false)?.Name ?? other.Name), 24) { Centred = true, Grey = other is not null },
            new(InHand, PadElementKind.Thing, PadBagPage.BoxOf(now with { Slot = _slot })) { TakesFocus = true, Picture = thing.Entity, Text = Count(now), TextSize = PadBagPage.Small, Grey = other is not null },
        ];
    }

    private string Count(AreaGridItem now) => bag.View is { } view ? PadBagPage.CountOf(view, now.Entity) : string.Empty;

    public bool Can(string action, string? focus) => action != PutDown || Now(out var other) is not null && other is null;

    public void Do(string action, string? focus)
    {
        layers.Close(Layer.Id);
        Order(PadBagOrder.Move, _slot);
    }

    public bool Move(PadDirection direction, bool again)
    {
        var (row, column) = (_slot / SessionHeroGrid.Columns, _slot % SessionHeroGrid.Columns);
        row = Math.Clamp(row + (direction == PadDirection.Down ? 1 : direction == PadDirection.Up ? -1 : 0), 0, SessionHeroGrid.Rows - thing.Height);
        column = Math.Clamp(column + (direction == PadDirection.Right ? 1 : direction == PadDirection.Left ? -1 : 0), 0, SessionHeroGrid.Columns - thing.Width);
        _slot = row * SessionHeroGrid.Columns + column;
        return true;
    }

    public bool GoBack() { Order(PadBagOrder.PutBack); return false; }

    private void Order(PadBagOrder order, int? cell = null)
    {
        if (bag.View is { } before) bag.Order(order, thing.Entity, cell: cell, words: (after, answers) => PadExchangeWords.Shifted(before, after, answers, thing.Entity, name));
    }
}
