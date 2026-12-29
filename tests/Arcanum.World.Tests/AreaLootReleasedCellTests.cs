using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// Where an item given in the loot window lies: on the released cell or the released slot of the body's doll (ledger R6489-1 to R6489-3). Entities and numbers are invented.
public sealed partial class AreaLootMovesTests
{
    private static int Place(Loot loot, string holder, string item) => SessionJunkPile.Number(holder) is null
        ? loot.Session.QueryHolderItems(holder)!.Single(held => held.Entity == item).Facts.InventoryLocation
        : loot.Session.QueryJunkPiles().Single().Items.Single(held => held.Entity == item).Slot;

    private static InventoryMutationResult GiveAt(Loot loot, string holder, string item, int? cell) =>
        AreaLootMoves.Give(loot.Session, loot.Host, holder, item, [Move(Thing(Plain)), Move(Thing(Plain)), Move(Thing(Plain)), Move(Thing(Heavy))], null, cell);

    [TestMethod]
    public void A_given_item_lies_on_the_released_cell_when_it_is_free_and_else_on_the_first_free_place()
    {
        foreach (var kind in new[] { "body", Chest, "pile" })
        {
            // The ring of the chest and the first thing of the pile take cell 0; the second thing is three columns wide.
            using var loot = Open();
            loot.Session.AttachItemArtSizes((entity, _) => entity == "kit:2" ? (96u, 32u) : (32u, 32u));
            var holder = kind == "body" ? loot.Body : kind;
            if (kind == "pile")
            {
                foreach (var item in new[] { "kit:4", "kit:1" }) Assert.AreEqual(GameSessionDisposition.Changed, loot.Session.DropHeroItem(loot.Session.Version, item, Move(loot.Session.QueryHeroKit().Single(held => held.Entity == item).Kind)).Disposition);
                holder = loot.Session.QueryJunkPiles().Single().Entity;
            }
            else
            {
                Assert.AreEqual(GameSessionDisposition.Changed, GiveAt(loot, holder, "kit:1", 25).Disposition);
                Assert.AreEqual(25, Place(loot, holder, "kit:1"), $"{kind}: the released cell");
            }
            Assert.AreEqual(GameSessionDisposition.Changed, GiveAt(loot, holder, "kit:2", 47).Disposition);
            Assert.AreEqual(47, Place(loot, holder, "kit:2"), $"{kind}: the item ends at the right edge");
            Assert.AreEqual(GameSessionDisposition.Changed, GiveAt(loot, holder, "kit:3", 48).Disposition);
            Assert.AreEqual(kind switch { "body" => 0, Chest => 1, _ => 2 }, Place(loot, holder, "kit:3"), $"{kind}: a taken cell sends it to the first free place");
        }
    }

    [TestMethod]
    public void A_place_past_an_edge_of_the_grid_is_the_first_free_one()
    {
        foreach (var (cell, rows, expected) in new[] { (8, 1, 0), (110, 2, 0), (110, 1, 110), (120, 1, 0), (null as int?, 1, 0) })
        {
            using var loot = Open();
            loot.Session.AttachItemArtSizes((_, _) => (cell == 8 ? 96u : 32u, (uint)rows * 32));
            Assert.AreEqual(GameSessionDisposition.Changed, GiveAt(loot, loot.Body, "kit:1", cell).Disposition);
            Assert.AreEqual(expected, Place(loot, loot.Body, "kit:1"), $"cell {cell}, {rows} rows");
        }
        using var chest = Open();
        Assert.AreEqual(GameSessionDisposition.Changed, GiveAt(chest, Chest, "kit:1", 959).Disposition);
        Assert.AreEqual(959, Place(chest, Chest, "kit:1"), "a container has 96 rows");
    }

    private static SessionWearableItem Wear(EquipmentItem item) => new(Thing(Plain), [], false, item);
    private static readonly SessionWearableItem Sword = Wear(new() { Kind = EquipmentItemKind.Weapon, Weapon = new EquipmentWeapon() });

    private static AreaInventoryHost Dressing(Loot loot, SessionInsertCheck? weight = null, bool art = true) => new([])
    {
        NpcGridInsertCheck = loot.Host.NpcGridInsertCheck, NpcWearerFacts = (_, _) => new EquipmentWearer(), NpcSlotInsertCheck = _ => weight ?? (_ => SessionInsertVerdict.Accepted),
        NpcWielder = (_, _) => new(new EquipmentWearer(), null!, _ => Sword, (_, _, _) => art),
    };

    private static string Worn(Loot loot) => string.Join(" ", loot.Session.QueryHolderItems(loot.Body)!.Where(item => item.Facts.Worn).Select(item => $"{item.Facts.InventoryLocation}:{item.Entity}"));

    [TestMethod]
    public void A_dead_body_wears_what_is_released_on_a_fitting_empty_slot_without_room_in_its_grid()
    {
        using var loot = Open(("kit:1", 12));
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(loot.Body, "kit:1").Disposition, "the grid is full");
        var host = Dressing(loot);
        InventoryMutationResult On(string item, EquipmentSlot slot, SessionWearableItem? facts) => AreaLootMoves.GiveOnSlot(loot.Session, host, loot.Body, item, slot, facts, null);
        Assert.AreEqual(GameSessionDisposition.Changed, On("kit:2", EquipmentSlot.Weapon, Sword).Disposition);
        Assert.AreEqual(($"{(int)EquipmentSlot.Weapon}:kit:2", "kit:3 kit:4"), (Worn(loot), loot.Held()));
        var version = loot.Session.Version;
        foreach (var (slot, facts, why) in new[] { (EquipmentSlot.Weapon, (SessionWearableItem?)Sword, "a filled slot"), (EquipmentSlot.Shield, Sword, "a slot it does not fit"), (EquipmentSlot.Helmet, null, "no wear facts") })
        {
            var back = On("kit:3", slot, facts);
            Assert.IsTrue(AreaLootMoves.PutBack(back), why);
            Assert.AreEqual("Ring went back to its place", AreaLootMoves.GivenText(back, "Ring"), why);
        }
        Assert.AreEqual((version, "kit:3 kit:4", 0), (loot.Session.Version, loot.Held(), loot.Read().Length), "nothing moved and nothing is said");
        var shield = Wear(new() { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Shield } });
        Assert.AreEqual(GameSessionDisposition.Changed, On("kit:3", EquipmentSlot.Shield, shield).Disposition, "beside a starting item the body already wears");
        Assert.AreEqual(50, loot.Session.QueryGold(), "nothing is paid");
    }

    [TestMethod]
    public void The_weight_still_refuses_on_a_slot_and_a_missing_picture_puts_the_item_back()
    {
        using var loot = Open();
        var heavy = AreaLootMoves.GiveOnSlot(loot.Session, Dressing(loot, _ => SessionInsertVerdict.TooHeavy), loot.Body, "kit:2", EquipmentSlot.Weapon, Sword, null);
        Refused(loot, heavy, SessionInsertVerdict.TooHeavy, GameSessionOwner.TooHeavyMessage, loot.Body, 0);
        Assert.IsTrue(AreaLootMoves.PutBack(AreaLootMoves.GiveOnSlot(loot.Session, Dressing(loot, art: false), loot.Body, "kit:2", EquipmentSlot.Weapon, Sword, null)));
        Assert.AreEqual(("", string.Join(" ", Kit)), (Worn(loot), loot.Held()));
    }

    // The steal window asks the same two questions before a plant (0x574C07, 0x574C22): of a living victim, and nothing else, neither the weight nor the room.
    [TestMethod]
    public void A_plant_on_a_slot_is_an_attempt_when_the_victim_can_wear_the_item_there_and_the_slot_is_empty()
    {
        using var loot = OpenBody(Thing(Plain), dead: false, []);
        bool Takes(EquipmentSlot slot, SessionWearableItem? facts, bool art = true) => AreaHolderWear.Takes(loot.Session, Dressing(loot, _ => SessionInsertVerdict.TooHeavy, art), loot.Body, facts, slot);
        var version = loot.Session.Version;
        Assert.IsTrue(Takes(EquipmentSlot.Weapon, Sword), "an empty slot that takes it; the weight is the attempt's question");
        Assert.IsFalse(Takes(EquipmentSlot.Shield, Sword), "a slot it does not fit");
        Assert.IsFalse(Takes(EquipmentSlot.Weapon, Sword, art: false), "no picture of the victim with it");
        Assert.IsFalse(Takes(EquipmentSlot.Weapon, null), "coins, ammunition and what has no wear facts");
        Assert.AreEqual((version, 0), (loot.Session.Version, loot.Read().Length), "asking changes nothing and says nothing");
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.GiveOnSlot(loot.Session, Dressing(loot), loot.Body, "kit:1", EquipmentSlot.Weapon, Sword, null).Disposition);
        Assert.IsFalse(Takes(EquipmentSlot.Weapon, Sword), "a filled slot");
    }

    // A fated attempt succeeds, so only the victim's insert check is left to answer (0x461CA0, 0x466510): the item stays, nobody notices and the hero reads why.
    [TestMethod]
    [DataRow("kit:4", 0, SessionInsertVerdict.TooHeavy, GameSessionOwner.TooHeavyMessage)]
    [DataRow("kit:2", 12, SessionInsertVerdict.NoRoom, GameSessionOwner.NoRoomMessage)]
    [DataRow("kit:2", 0, SessionInsertVerdict.Accepted, 0)]
    public void A_plant_the_victim_cannot_carry_fails_unnoticed_and_the_hero_reads_why(string item, int filledRows, SessionInsertVerdict verdict, int line)
    {
        using var loot = OpenBody(Thing(Plain), dead: false, filledRows > 0 ? [("kit:1", filledRows)] : []);
        SessionPickPocketResult Plant(string what)
        {
            Assert.AreEqual(GameSessionDisposition.Changed, loot.Session.GrantHeroFatePoint(loot.Session.Version).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, loot.Session.ArmHeroFate(loot.Session.Version, FateKind.PickPocket).Disposition);
            return AreaPickPocket.Attempt(loot.Session, loot.Host, new(loot.Body), PickPocketDirection.Plant, what, default, null, null);
        }
        if (filledRows > 0) Assert.AreEqual(1, Plant("kit:1").Moved, "the slab fills the victim's grid");
        var fits = verdict == SessionInsertVerdict.Accepted;
        var result = Plant(item);
        Assert.AreEqual((GameSessionDisposition.Changed, true, fits ? 1 : 0, false, (SessionInsertVerdict?)verdict), (result.Disposition, result.Check!.Success, result.Moved, result.Noticed, result.Move!.Value.Verdict));
        Assert.AreEqual(!fits, loot.Session.QueryHeroKit().Any(held => held.Entity == item), "a refused item stays with the hero");
        CollectionAssert.AreEqual(fits ? Array.Empty<int>() : [line], loot.Read());
    }
}
