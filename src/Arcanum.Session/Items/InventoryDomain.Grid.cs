using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Items;

namespace Arcanum.Session;

// Where the hero's items lie in its inventory grid. A worn item, one on an item hotkey and one without room lie nowhere.
internal sealed partial class InventoryDomain
{
    private readonly Dictionary<string, SessionHeroGridItem> _grid = new(StringComparer.Ordinal);

    /// <summary>The items in the grid with their cells, by entity; the hero's gold pile is one of them (ARC-UI-019).</summary>
    internal IReadOnlyDictionary<string, SessionHeroGridItem> Grid => _grid;

    /// <summary>The item lies on these cells from now on and on no others. The caller found them free.</summary>
    internal void LayInGrid(SessionHeroGridItem item) => _grid[item.Entity] = item;

    /// <summary>The item lies in the grid no more; its cells are free.</summary>
    internal void LeaveGrid(string entity) => _grid.Remove(entity);

    // A saved grid: each item one the PC holds and does not wear, on no item hotkey entry (ARC-UI-022), once, inside the grid, with no shared cell.
    internal GameSessionFailure RestoreGrid(IReadOnlyList<SessionHeroGridItem> saved, EquipmentDomain equipment, IReadOnlyList<HotkeyEntry> hotkeys)
    {
        var held = Hero.PackKinds.Select(item => item.Entity)
            .Where(entity => equipment.SlotOf(entity) is null && !hotkeys.Any(entry => entry.Kind == HotkeyKind.Item && entry.Item == entity))
            .ToHashSet(StringComparer.Ordinal);
        if (Gold > 0) held.Add(SessionHeroGrid.GoldEntity);
        var occupied = new bool[SessionHeroGrid.Slots];
        foreach (var item in saved)
        {
            if (item is null || !held.Contains(item.Entity) || _grid.ContainsKey(item.Entity) || !InventoryGridRules.Fits(item.Cells, SessionHeroGrid.Rows))
                return GameSessionFailure.InvalidGrid;
            for (var row = 0; row < item.Height; row++)
                for (var column = 0; column < item.Width; column++)
                {
                    var cell = item.Slot + row * SessionHeroGrid.Columns + column;
                    if (occupied[cell]) return GameSessionFailure.InvalidGrid;
                    occupied[cell] = true;
                }
            _grid[item.Entity] = item;
        }
        return GameSessionFailure.None;
    }
}
