using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Equipment;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// What the holder shows, released on a slot of the hero's doll: the wear test refuses with its line and nothing moves (ledger R6490-3, EQ1).
public sealed partial class AreaLootMovesTests
{
    private const int WrongSlotMessage = 103;

    private static EquipmentRefusal? OnHeroSlot(Loot loot, AreaInventoryHost host, SessionInventoryItem item, EquipmentSlot slot) =>
        AreaLootMoves.RefusedOnHeroSlot(loot.Session, host, item.Entity, item.Facts.Kind, slot, (_, _) => true);

    [TestMethod]
    public void Coins_and_ammunition_released_on_a_slot_of_the_hero_s_doll_stay_with_the_holder_with_the_line_once()
    {
        using var loot = OpenWith(new(SessionItemType.Ammo, Bullet, 5600, 100));
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.GiveStack(loot.Session, loot.Host, Chest, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind, 20).Disposition);
        loot.Read();
        foreach (var type in new[] { SessionItemType.Gold, SessionItemType.Ammo })
            foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
                foreach (var slot in Enum.GetValues<EquipmentSlot>())
                {
                    loot.Session.SelectRules(mode);
                    var stack = loot.Session.QueryHolderItems(Chest)!.Single(item => item.Facts.Kind.Type == type);
                    var (version, gold) = (loot.Session.Version, loot.Session.QueryGold());
                    Assert.AreEqual(EquipmentRefusal.WrongType, OnHeroSlot(loot, loot.Host, stack, slot), $"{type} {mode} {slot}");
                    CollectionAssert.AreEqual(new[] { WrongSlotMessage }, loot.Read(), $"{type} {mode} {slot}: the line, once");
                    Assert.AreEqual((version, gold), (loot.Session.Version, loot.Session.QueryGold()), $"{type} {mode} {slot}: nothing moved");
                    Assert.AreEqual(stack, loot.Session.QueryHolderItems(Chest)!.Single(item => item.Entity == stack.Entity));
                }
    }

    [TestMethod]
    [DataRow(SessionItemType.Food)]
    [DataRow(SessionItemType.Scroll)]
    [DataRow(SessionItemType.Key)]
    [DataRow(SessionItemType.Written)]
    public void A_thing_without_a_slot_is_refused_by_the_wear_test_with_its_own_complexity(SessionItemType type)
    {
        CombatFields? facts = null;
        using var loot = OpenWith(new(type, Plain, 5600, 100));
        var host = new AreaInventoryHost([], prototypeFields: _ => facts);
        var thing = loot.Session.QueryHolderItems(Chest)!.Single();
        Assert.AreEqual(EquipmentRefusal.WrongType, OnHeroSlot(loot, host, thing, EquipmentSlot.Weapon));
        CollectionAssert.AreEqual(new[] { WrongSlotMessage }, loot.Read());
        // The complexity is what the Magick Allergy reads before the slot (0x464D20).
        facts = new(CombatFieldOrigin.AreaObject, new CombatObjectFields((int)type, Plain, 0, 0, 0, 0, 0, 10, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 1, 1, 0, 30, 0, -1, [10000, 10000, 10000, 10000, 10000], 0, 0, 0, 0), null, null, null, null, null, null);
        Assert.AreEqual(30, host.HolderItemWearTested(loot.Session, thing.Entity, thing.Facts.Kind)!.Item.MagickTechComplexity);
        Assert.AreEqual(EquipmentRefusal.WrongType, OnHeroSlot(loot, host, thing, EquipmentSlot.Weapon), "this hero has no allergy");
        loot.Read();
    }

    [TestMethod]
    public void A_thing_of_the_hero_s_kit_in_a_chest_has_the_places_and_the_name_of_its_prototype()
    {
        using var loot = Open();
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, "kit:1").Disposition);
        var kind = loot.Session.QueryHolderItems(Chest)!.Single(item => item.Entity == "kit:1").Facts.Kind;
        CombatFields facts = new(CombatFieldOrigin.AreaObject, new CombatObjectFields((int)SessionItemType.Weapon, Plain, 0, 0, 0, 0, 0, 10, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 1, 1, 0, 30, 0, -1, [10000, 10000, 10000, 10000, 10000], 0, 0, 0, 0), null, null, null, null, null, null);
        var asked = new List<int>();
        var host = new AreaInventoryHost([], prototypeFields: number => { asked.Add(number); return facts; });
        host.HolderItemWearable(loot.Session, "kit:1", kind);
        CollectionAssert.AreEqual(new[] { Plain }, asked, "its prototype is read");
        Assert.IsNull(host.HolderItemWearable(loot.Session, "oid:elsewhere", kind), "a thing of a map that is not held has facts of its own");
        CollectionAssert.AreEqual(new[] { Plain }, asked, "and its prototype does not stand in for them");
        Assert.AreEqual(AreaInventoryHost.KindName(kind, null), host.ItemName(loot.Session, "kit:1", null));
    }

    [TestMethod]
    public void A_weapon_whose_facts_do_not_read_goes_back_without_a_line()
    {
        using var loot = Open();
        Assert.IsNull(OnHeroSlot(loot, loot.Host, loot.Session.QueryHolderItems(Chest)!.Single(), EquipmentSlot.Weapon));
        Assert.AreEqual(0, loot.Read().Length);
    }
}
