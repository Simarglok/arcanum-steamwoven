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
    [DataRow(SessionItemType.Gold)]
    [DataRow(SessionItemType.Ammo)]
    [DataRow(SessionItemType.Food)]
    [DataRow(SessionItemType.Scroll)]
    [DataRow(SessionItemType.Written)]
    public void The_hero_s_own_thing_without_a_slot_released_on_its_doll_goes_back_with_the_line_once(SessionItemType type)
    {
        using var loot = OpenWith(new(type == SessionItemType.Gold ? SessionItemType.Food : type, type == SessionItemType.Ammo ? Bullet : Plain, 5600, 100));
        var (item, kind) = (SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind);
        if (type != SessionItemType.Gold)
        {
            kind = loot.Session.QueryHolderItems(Chest)!.Single().Facts.Kind;
            Assert.IsTrue(AreaInventoryHost.Moved(loot.Give(Chest, "kit:4")), "the heavy thing, which leaves no strength for another");
            Assert.IsTrue(AreaInventoryHost.Moved(AreaLootMoves.Take(loot.Session, loot.Host, Chest, "ring")));
            item = loot.Session.QueryHeroGrid().Items.Single(placed => placed.Entity != SessionHeroGrid.GoldEntity && !Kit.Contains(placed.Entity)).Entity;
        }
        loot.Read();
        Assert.IsNull(loot.Host.Wearable(loot.Session, item, null), "it has no wear facts, so the wear itself is never asked");
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
            foreach (var slot in Enum.GetValues<EquipmentSlot>())
            {
                loot.Session.SelectRules(mode);
                var before = (loot.Session.Version, loot.Session.QueryGold(), loot.Session.QueryAmmo(item), string.Join(' ', loot.Session.QueryHeroGrid().Items));
                var result = AreaHeroWear.RefusedWithoutSlot(loot.Session, loot.Host, item, kind, slot, (_, _) => true)!.Value;
                Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.WearRefused, EquipmentRefusal.WrongType), (result.Disposition, result.Failure, result.Refusal), $"{type} {mode} {slot}");
                CollectionAssert.AreEqual(new[] { WrongSlotMessage }, loot.Read(), $"{type} {mode} {slot}: the line, once");
                Assert.AreEqual(before, (loot.Session.Version, loot.Session.QueryGold(), loot.Session.QueryAmmo(item), string.Join(' ', loot.Session.QueryHeroGrid().Items)), "it lies where it lay, with its count");
            }
    }

    [TestMethod]
    public void The_hero_s_own_thing_with_a_slot_is_left_to_the_wear_itself()
    {
        using var loot = Open();
        foreach (var type in new[] { SessionItemType.Weapon, SessionItemType.Armor, SessionItemType.Generic })
            Assert.IsNull(AreaHeroWear.RefusedWithoutSlot(loot.Session, loot.Host, Kit[0], new(type, Plain, 5600, 100), EquipmentSlot.Weapon, (_, _) => true));
        Assert.AreEqual(0, loot.Read().Length);
    }

    [TestMethod]
    public void A_merchant_s_ware_without_a_slot_released_on_the_hero_s_doll_is_refused_before_it_is_bought()
    {
        using var loot = OpenBody(Thing(Plain), dead: false, []);
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.GiveStack(loot.Session, loot.Host, loot.Body, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind, 20).Disposition);
        loot.Read();
        var ware = loot.Session.QueryHolderItems(loot.Body)!.Single();
        var (version, gold) = (loot.Session.Version, loot.Session.QueryGold());
        Assert.AreEqual(EquipmentRefusal.WrongType, OnHeroSlot(loot, loot.Host, ware, EquipmentSlot.Helmet));
        CollectionAssert.AreEqual(new[] { WrongSlotMessage }, loot.Read(), "the line, once");
        Assert.AreEqual((version, gold, ware), (loot.Session.Version, loot.Session.QueryGold(), loot.Session.QueryHolderItems(loot.Body)!.Single()), "nothing is bought");
    }

    [TestMethod]
    public void A_weapon_whose_facts_do_not_read_goes_back_without_a_line()
    {
        using var loot = Open();
        Assert.IsNull(OnHeroSlot(loot, loot.Host, loot.Session.QueryHolderItems(Chest)!.Single(), EquipmentSlot.Weapon));
        Assert.AreEqual(0, loot.Read().Length);
    }
}
