using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-RENDER-5123 (ledger BA6, BA11, BA12): the NPC wield's art test of a body armour (invented art ids, no original data).</summary>
[TestClass]
public sealed class AreaRestockArmorPartTests
{
    private const uint Critter = (2u << 28) | (1u << 4), Monster = (12u << 28);

    private static SessionWearableItem Armour(int part) => new(new(SessionItemType.Armor, 4030, 2010, 32010), [], false,
        new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, Sizes = ArmorSizes.Medium } })
    { UseArt = (6u << 28) | ((uint)part << 6) };

    [TestMethod]
    public void A_part_the_critter_art_holds_passes_and_one_it_cannot_hold_is_refused()
    {
        Assert.IsTrue(AreaRestockHost.ArmorPartHolds(EquipmentSlot.Armor, Armour(8), Critter, Critter));
        Assert.IsFalse(AreaRestockHost.ArmorPartHolds(EquipmentSlot.Armor, Armour(9), Critter, Critter));
    }

    [TestMethod]
    public void A_monster_art_holds_eight_parts()
    {
        Assert.IsTrue(AreaRestockHost.ArmorPartHolds(EquipmentSlot.Armor, Armour(7), Monster, Monster));
        Assert.IsFalse(AreaRestockHost.ArmorPartHolds(EquipmentSlot.Armor, Armour(8), Monster, Monster));
    }

    [TestMethod]
    public void Another_slot_or_an_unread_art_answers_yes()
    {
        Assert.IsTrue(AreaRestockHost.ArmorPartHolds(EquipmentSlot.Helmet, Armour(9), Critter, Critter));
        Assert.IsTrue(AreaRestockHost.ArmorPartHolds(EquipmentSlot.Armor, Armour(9), null, null));
    }
}
