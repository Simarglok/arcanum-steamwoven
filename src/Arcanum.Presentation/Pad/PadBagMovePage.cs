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
            new(Room, PadElementKind.Label, PadBagPage.FootLine, other is null ? "It fits here" : "In the way: " + (bag.Describe(other.Entity, focused: false)?.Name ?? other.Name), 24) { OnPlate = true, Strong = true, Ink = other is null ? null : PadPicture.Red },
            new(InHand, PadElementKind.Thing, PadBagPage.BoxOf(now with { Slot = _slot })) { TakesFocus = true, Role = InHand, Picture = thing.Entity, Text = Count(now), TextSize = PadBagPage.Small, Grey = other is not null },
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
        Put(_slot / SessionHeroGrid.Columns + (direction == PadDirection.Down ? 1 : direction == PadDirection.Up ? -1 : 0),
            _slot % SessionHeroGrid.Columns + (direction == PadDirection.Right ? 1 : direction == PadDirection.Left ? -1 : 0));
        return true;
    }

    /// <summary>The thing goes with its middle to the place; a second finger, then on the thing itself, puts it down.</summary>
    public PadTouched Touch(double x, double y)
    {
        var grid = PadBagPage.BoxOf(0, SessionHeroGrid.Columns, SessionHeroGrid.Rows);
        if (x < grid.X || x >= grid.Right || y < grid.Y || y >= grid.Bottom) return PadTouched.Nothing;
        var cell = PadBagPage.BoxOf(0, 1, 1).Width + 2;
        Put((int)Math.Round((y - grid.Y) / cell - thing.Height / 2d), (int)Math.Round((x - grid.X) / cell - thing.Width / 2d));
        return PadTouched.Chose;
    }

    private void Put(int row, int column) =>
        _slot = Math.Clamp(row, 0, SessionHeroGrid.Rows - thing.Height) * SessionHeroGrid.Columns + Math.Clamp(column, 0, SessionHeroGrid.Columns - thing.Width);

    public bool GoBack() { Order(PadBagOrder.PutBack); return false; }

    private void Order(PadBagOrder order, int? cell = null)
    {
        if (bag.View is { } before) bag.Order(order, thing.Entity, cell: cell, words: (after, answers) => PadExchangeWords.Shifted(before, after, answers, thing.Entity, name));
    }
}
