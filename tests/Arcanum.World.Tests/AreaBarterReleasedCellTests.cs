using Arcanum.Data;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// Where a sold item lies: on the released cell of the merchant's grid or of its container's (ledger R6522-1). Entities and numbers are invented.
public sealed partial class AreaBarterTests
{
    private static int SoldPlace(GameSessionOwner session, string holder, string item) => session.QueryHolderItems(holder)!.Single(held => held.Entity == item).Facts.InventoryLocation;

    // The merchant's and the container's axe lie on cell 0; the hero's sword is two columns wide.
    private static AreaBarter Shop(GameSessionOwner session, bool container)
    {
        session.AttachItemArtSizes((entity, _) => entity == "kit:1" ? (64u, 32u) : (32u, 32u));
        var data = Data("{1}{4010 4020 7039}");
        var merchant = new AreaBarterMerchant("merchant", "Smith", 100, false, false, data.BuyList(1), false) { Container = container ? "chest" : null };
        return new(session, new AreaInventoryHost([]), data, merchant, () => 50, _ => true, (entity, _) => entity);
    }

    [TestMethod]
    public void A_sold_item_lies_on_the_released_cell_when_it_is_free_and_else_on_the_first_free_place()
    {
        foreach (var (container, cell, expected, why) in new[]
        {
            (false, (int?)45, 45, "a free cell"), (false, 48, 48, "it ends at the right edge"), (false, 49, 1, "past the right edge"), (false, 0, 1, "a taken cell"), (false, 120, 1, "below a critter's grid"),
            (false, null, 1, "a right release"), (true, 45, 45, "a free cell"), (true, 0, 1, "a taken cell"), (true, 950, 950, "a container has 96 rows"), (true, null, 1, "a right release"),
        })
        {
            using var session = Session(chest: true, vest: false);
            var sold = Shop(session, container).Sell("kit:1", cell: cell);
            Assert.IsTrue(sold.Moved, sold.Text);
            Assert.AreEqual(expected, SoldPlace(session, container ? "chest" : "merchant", "kit:1"), $"container {container}, cell {cell}: {why}");
        }
    }

    [TestMethod]
    public void A_sold_stack_takes_the_first_free_place_whatever_the_cell()
    {
        using var session = Session(chest: true, vest: false, bolts: true);
        Assert.IsTrue(Barter(session, Data(), []).Buy("bolts", 3).Moved);
        // The container holds no bolts, so the sale makes a new stack there.
        var shop = Shop(session, container: true);
        var sold = shop.Sell(shop.View().Hero.Single(line => line.Stack).Entity, 3, 45);
        Assert.IsTrue(sold.Moved, sold.Text);
        Assert.AreEqual(1, session.QueryHolderItems("chest")!.Single(item => item.Facts.Kind.Type == SessionItemType.Ammo).Facts.InventoryLocation);
    }
}
