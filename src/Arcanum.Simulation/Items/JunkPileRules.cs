namespace Arcanum.Simulation.Items;

/// <summary>An item in a holder's inventory grid: its slot (row × <see cref="InventoryGridRules.Columns"/> + column, the original's
/// inventory location, field 0x5E) and its size in cells.</summary>
public readonly record struct InventoryGridItem(int Slot, int Width, int Height);

/// <summary>
/// ARC-WORLD-063: the original's inventory grid of a holder (0x466260, 0x466310, 0x4675A0, 0x461780, read in the retail 1.0.7.4
/// executable by two readers, ledger "Junk piles" JP3): ten columns, 96 rows for a container and 12 for a critter; an item takes
/// its inventory art's size in 32-pixel cells (1 × 1 when the art does not read) from its slot, and a new item goes to the first
/// top-left cell, row by row and column by column, where its whole rectangle is free.
/// </summary>
public static class InventoryGridRules
{
    public const int Columns = 10;
    public const int ContainerRows = 96;
    public const int CritterRows = 12;
    public const int CellPixels = 32;

    /// <summary>
    /// An item's size in cells from its inventory art's frame in pixels (0x461780): each side (pixels − 1) / 32 + 1 in unsigned
    /// 32-bit arithmetic, so a side of 0 pixels is 2^27 cells and never fits; null (the art does not read) is 1 × 1.
    /// </summary>
    [OriginalFunction(0x461780, OriginalFunctionScope.Full)]
    public static (int Width, int Height) CellsOf((uint Width, uint Height)? artPixels) =>
        artPixels is not { } px ? (1, 1) : ((int)(unchecked(px.Width - 1) / CellPixels + 1), (int)(unchecked(px.Height - 1) / CellPixels + 1));

    /// <summary>
    /// The holder's occupied cells (0x466260, 0x466310): each item marks its rectangle from its slot. Items in the worn slots
    /// (1000..1008) and the quick slots (2000..2009) take no cell. A rectangle that leaves the grid is refused here: the original
    /// writes past its buffer (crash class), and callers keep their slots inside it (<see cref="Fits"/>).
    /// </summary>
    [OriginalFunction(0x466260, OriginalFunctionScope.Full)]
    [OriginalFunction(0x466310, OriginalFunctionScope.Partial)]
    public static bool[] Occupied(IEnumerable<InventoryGridItem> items, int rows)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (rows is not (ContainerRows or CritterRows)) throw new ArgumentOutOfRangeException(nameof(rows));
        var grid = new bool[rows * Columns];
        foreach (var item in items)
        {
            if (item.Slot is >= 1000 and <= 1008 or >= 2000 and <= 2009) continue;
            if (!Fits(item, rows)) throw new ArgumentOutOfRangeException(nameof(items), "An item's rectangle leaves the grid.");
            for (var row = 0; row < item.Height; row++)
                for (var column = 0; column < item.Width; column++)
                    grid[item.Slot + row * Columns + column] = true;
        }
        return grid;
    }

    /// <summary>Whether an item's rectangle lies inside a grid of <paramref name="rows"/> rows.</summary>
    public static bool Fits(InventoryGridItem item, int rows) =>
        item.Slot >= 0 && item.Width >= 1 && item.Height >= 1 && item.Slot / Columns + (long)item.Height <= rows &&
        item.Slot % Columns + (long)item.Width <= Columns;

    /// <summary>
    /// The first free slot for an item of <paramref name="width"/> × <paramref name="height"/> cells (0x4675A0): rows from the top,
    /// columns from the left, the first top-left cell whose whole rectangle is free; −1 when none is (an item wider than the grid or
    /// taller than its rows included).
    /// </summary>
    [OriginalFunction(0x4675A0, OriginalFunctionScope.Full)]
    public static int FindSlot(IReadOnlyList<bool> occupied, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(occupied);
        if (occupied.Count % Columns != 0 || occupied.Count / Columns is not (ContainerRows or CritterRows)) throw new ArgumentOutOfRangeException(nameof(occupied));
        if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(width < 1 ? nameof(width) : nameof(height));
        var rows = occupied.Count / Columns;
        for (var row = 0; row <= rows - height; row++)
            for (var column = 0; column <= Columns - width; column++)
                if (Free(occupied, row * Columns + column, width, height)) return row * Columns + column;
        return -1;
    }

    /// <summary>One item of a holder's list for <see cref="HolderFreeSlot"/>: its inventory location (field 0x5E: a grid slot; 1000..1008 worn and 2000..2009 on a quick slot take no cell;
    /// −1 or any other value is no known place) and its size in cells.</summary>
    public readonly record struct HolderListItem(int Location, int Width, int Height);

    /// <summary>
    /// ARC-AI-1654 (the room test of 0x466510: 0x4664C0 → 0x466260, 0x466310, 0x4675A0): the first free slot a holder's grid has for an item of <paramref name="width"/> × <paramref name="height"/>
    /// cells, −1 when none (the insert check's answer code 2). The list's items mark their rectangles from their locations in one flat buffer of a container's size (the original's local
    /// buffer holds 960 cells for either grid: a rectangle that crosses the right edge continues in the next row, one that ends past the buffer is dropped here where the original
    /// writes beyond it) and only the first <paramref name="rows"/> rows are searched. An item with no known place (a made, given or picked-up item carries none in the session) takes
    /// the first free place for its size after the items with a place, in list order, as the original's insert gave it one; one that finds none takes no cell. Godot-free.
    /// </summary>
    /// <param name="wanted">The place asked for, the released cell of a window: it is the answer when the rectangle from it lies inside the grid and is free (0x466390), else the first free one is.</param>
    public static int HolderFreeSlot(IReadOnlyList<HolderListItem> list, int rows, int width, int height, int? wanted = null)
    {
        ArgumentNullException.ThrowIfNull(list);
        if (rows is not (ContainerRows or CritterRows)) throw new ArgumentOutOfRangeException(nameof(rows));
        if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(width < 1 ? nameof(width) : nameof(height));
        var buffer = new bool[ContainerRows * Columns];
        void Mark(int slot, int itemWidth, int itemHeight)
        {
            // The loops stop at the buffer's end: an item's size may be up to 2^27 cells a side (a frame of 0 pixels), which must cost no more than the buffer.
            for (var row = 0; row < itemHeight && slot + row * Columns < buffer.Length; row++)
                for (var column = 0; column < itemWidth && slot + row * Columns + column < buffer.Length; column++)
                    buffer[slot + row * Columns + column] = true;
        }
        var unplaced = new List<HolderListItem>();
        foreach (var item in list)
        {
            if (item.Width < 1 || item.Height < 1 || item.Location is >= 1000 and <= 1008 or >= 2000 and <= 2009) continue;
            if (item.Location is < 0 or >= ContainerRows * Columns) unplaced.Add(item);
            else Mark(item.Location, item.Width, item.Height);
        }
        foreach (var item in unplaced)
            if (item.Width <= Columns && item.Height <= rows && FindSlot(buffer.AsSpan(0, rows * Columns).ToArray(), item.Width, item.Height) is >= 0 and var slot) Mark(slot, item.Width, item.Height);
        return width > Columns || height > rows ? -1 : PlaceIn(buffer.AsSpan(0, rows * Columns).ToArray(), rows, width, height, wanted);
    }

    /// <summary>The place <paramref name="wanted"/> when an item of this size fits there (0x466390), else the first free one, -1 when none is.</summary>
    [OriginalFunction(0x466390, OriginalFunctionScope.Partial)]
    public static int PlaceIn(IReadOnlyList<bool> occupied, int rows, int width, int height, int? wanted)
    {
        ArgumentNullException.ThrowIfNull(occupied);
        return wanted is { } slot && Fits(new(slot, width, height), rows) && Free(occupied, slot, width, height) ? slot : FindSlot(occupied, width, height);
    }

    private static bool Free(IReadOnlyList<bool> occupied, int slot, int width, int height)
    {
        for (var row = 0; row < height; row++)
            for (var column = 0; column < width; column++)
                if (occupied[slot + row * Columns + column]) return false;
        return true;
    }
}

/// <summary>Where a dropped item goes (0x466EF0): into a junk pile that lies on the tile, into a new junk pile made with the loose items
/// there, or loose onto the tile.</summary>
public enum JunkPilePlacementKind
{
    /// <summary>A junk pile on the tile takes the item at <see cref="JunkPilePlacement.Slot"/>.</summary>
    JoinPile,
    /// <summary>A new junk pile is made on the tile and the loose items it can hold are moved into it, in tile order.</summary>
    NewPile,
    /// <summary>The item lies loose on the tile (0x4415C0).</summary>
    Loose,
}

/// <summary>One loose item on the drop's tile: its size, whether the move into a new pile may take it (the pickup 0x4617F0, whose
/// get script can refuse it) and its stack when it is gold or ammunition.</summary>
public readonly record struct JunkPileLooseItem(int Width, int Height, bool Movable, ItemStack? Stack = null);

/// <summary>
/// A drop's placement: the kind; for <see cref="JunkPilePlacementKind.JoinPile"/> the pile's index among the tile's piles; for
/// <see cref="JunkPilePlacementKind.NewPile"/> each loose item's slot in the new pile (−1 for one left on the ground or merged) and the loose item whose
/// stack it merges into (−1: none), both in tile order; and the dropped item's slot (−1: it lies loose, beside a new pile when one was made).
/// </summary>
public sealed record JunkPilePlacement(JunkPilePlacementKind Kind, int Pile, IReadOnlyList<int> Swept, IReadOnlyList<int> Joins, int Slot);

/// <summary>What happens to a junk pile after an item left it (0x463540).</summary>
public enum JunkPileDissolve
{
    /// <summary>Two or more items: nothing.</summary>
    Keep,
    /// <summary>No item: the pile is destroyed.</summary>
    Remove,
    /// <summary>One item: it leaves the pile, the pile is destroyed and the item is dropped again on the pile's tile.</summary>
    Release,
}

/// <summary>
/// ARC-WORLD-063: the original's junk piles (containers of description 3023, prototype 3043), read in the retail 1.0.7.4 executable
/// by two readers (ledger "Junk piles" JP1–JP8).
/// </summary>
public static class JunkPileRules
{
    /// <summary>The description number of a junk pile (container prototype 3043).</summary>
    public const int Description = ItemDecayRules.JunkPileDescription;

    /// <summary>The prototype a new junk pile is created from (description 3023 + 20).</summary>
    public const int Prototype = Description + 20;

    /// <summary>The name number (field 22) of a new pile, which a script's name test reads (installed prototype 3043).</summary>
    public const int NameNumber = 1200;

    /// <summary>The object flags of a new pile (0x468930 writes them on the prototype, ledger R5837-1): invulnerable (0x400000) among them, so a spell that spares the invulnerable does not take a pile and no damage reaches one.</summary>
    public const int ObjectFlags = 0x404430;

    /// <summary>The container flags of a new pile, as every container prototype has them (0x9). A spell's area test reads them raw, though the lock functions never count a pile as locked (0x441CF0).</summary>
    public const int ContainerFlags = 0x9;

    /// <summary>
    /// The placement of a dropped item of <paramref name="width"/> × <paramref name="height"/> cells (0x466EF0): the tile's junk
    /// piles, in tile order (each the grid of its items, <see cref="InventoryGridRules.Occupied"/> with container rows), are tried
    /// first and the first with a free slot takes it. Else, when loose items lie on the tile, a new pile is made: each movable item
    /// enters it at its first free slot in tile order (one that does not fit or may not move stays on the ground; gold or ammunition whose
    /// prototype the pile already holds joins that stack and needs no slot, 0x466510), then the dropped item when it fits; a dropped item that
    /// does not fit lies loose beside it. Else the item lies loose. The dropped item needs its free slot (0x4664C0) even where it will merge
    /// (R5774-1), so a full pile never takes it; the merge itself is the insertion's (<see cref="StackMergeRules"/>).
    /// </summary>
    [OriginalFunction(0x466EF0, OriginalFunctionScope.Full)]
    public static JunkPilePlacement Place(IReadOnlyList<IReadOnlyList<bool>> piles, IReadOnlyList<JunkPileLooseItem> loose, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(piles);
        ArgumentNullException.ThrowIfNull(loose);
        for (var pile = 0; pile < piles.Count; pile++)
            if (InventoryGridRules.FindSlot(piles[pile], width, height) is var slot and >= 0) return new(JunkPilePlacementKind.JoinPile, pile, [], [], slot);
        if (loose.Count == 0) return new(JunkPilePlacementKind.Loose, -1, [], [], -1);
        var grid = new bool[InventoryGridRules.ContainerRows * InventoryGridRules.Columns];
        var (swept, joins) = (new int[loose.Count], new int[loose.Count]);
        var held = new ItemStack?[loose.Count];
        for (var i = 0; i < loose.Count; i++)
        {
            (swept[i], joins[i]) = (-1, loose[i] is { Movable: true, Stack: { } incoming } ? StackMergeRules.Target(held, incoming) : -1);
            if (joins[i] is >= 0 and var into)
            {
                held[into] = held[into]!.Value with { Units = held[into]!.Value.Units + loose[i].Stack!.Value.Units };
                continue;
            }
            swept[i] = loose[i].Movable ? InventoryGridRules.FindSlot(grid, loose[i].Width, loose[i].Height) : -1;
            if (swept[i] < 0) continue;
            Mark(grid, swept[i], loose[i].Width, loose[i].Height);
            held[i] = loose[i].Stack;
        }
        return new(JunkPilePlacementKind.NewPile, -1, Array.AsReadOnly(swept), Array.AsReadOnly(joins), InventoryGridRules.FindSlot(grid, width, height));
    }

    /// <summary>The check after an item left a junk pile (0x463540), by the items it still holds.</summary>
    [OriginalFunction(0x463540, OriginalFunctionScope.Partial)]
    public static JunkPileDissolve Dissolve(int items) => items switch
    {
        < 0 => throw new ArgumentOutOfRangeException(nameof(items)),
        0 => JunkPileDissolve.Remove,
        1 => JunkPileDissolve.Release,
        _ => JunkPileDissolve.Keep,
    };

    private static void Mark(bool[] grid, int slot, int width, int height)
    {
        for (var row = 0; row < height; row++)
            for (var column = 0; column < width; column++)
                grid[slot + row * InventoryGridRules.Columns + column] = true;
    }
}
