namespace Arcanum.Data.Inventory;

internal static class AreaInventoryFixture
{
    /// <summary>The item of the loaded area with this source index.</summary>
    public static bool TryGetItem(this AreaInventory inventory, int sourceIndex, out AreaInventoryItem item)
    {
        item = inventory.Items.FirstOrDefault(i => i.SourceIndex == sourceIndex)!;
        return item is not null;
    }
}
