using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-RENDER-5123, ARC-RENDER-5131 (ledger BA6, BA11, BA12, WA7, WA8): the NPC wield's art test (invented art ids and file sets, no original data).</summary>
[TestClass]
public sealed class AreaRestockArtCheckTests
{
    // A human male (body 0, gender 1) standing, palette 1; monster and unique NPC number 0.
    private const uint Critter = (2u << 28) | (1u << 27) | (1u << 4), Monster = 12u << 28, Unique = 13u << 28, Scenery = 4u << 28;
    private static readonly Dictionary<EquipmentSlot, SessionWearableItem> Bare = [];

    private static SessionWearableItem Armour(int part) => new(new(SessionItemType.Armor, 4030, 2010, 32010), [], false,
        new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, Sizes = ArmorSizes.Medium } })
    { UseArt = (6u << 28) | ((uint)part << 6) };

    private static SessionWearableItem Shield() => new(new(SessionItemType.Armor, 4031, 2011, 32011), [], false,
        new EquipmentItem { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Shield } }) { UseArt = 6u << 28 };

    private static SessionWearableItem Torch() => new(new(SessionItemType.Generic, 4033, 2013, 32013), [], false,
        new EquipmentItem { Kind = EquipmentItemKind.Generic, UsesShieldLocation = true }) { UseArt = 6u << 28 };

    private static SessionWearableItem Weapon(int part) => new(new(SessionItemType.Weapon, 4032, 2012, 32012), [], false,
        new EquipmentItem { Kind = EquipmentItemKind.Weapon }) { UseArt = (6u << 28) | ((uint)part << 6) };

    private static Func<uint, bool> Files(params string[] held) =>
        new AreaCritterArtFiles((role, number) => number == 0 ? role == AreaMappingRole.MonsterNames ? "mon" : "uni" : null, path => held.Contains(path)).Exists;

    private static bool Holds(EquipmentSlot slot, SessionWearableItem item, uint? art, Func<uint, bool>? files = null, Dictionary<EquipmentSlot, SessionWearableItem>? worn = null) =>
        AreaRestockHost.ArtHolds(slot, item, worn ?? Bare, art, art, files);

    [TestMethod]
    public void A_part_the_critter_art_holds_passes_and_one_it_cannot_hold_is_refused()
    {
        Assert.IsTrue(Holds(EquipmentSlot.Armor, Armour(8), Critter));
        Assert.IsFalse(Holds(EquipmentSlot.Armor, Armour(9), Critter));
        Assert.IsTrue(Holds(EquipmentSlot.Armor, Armour(7), Monster));
        Assert.IsFalse(Holds(EquipmentSlot.Armor, Armour(8), Monster), "a monster art holds eight parts");
        Assert.IsFalse(Holds(EquipmentSlot.Armor, Armour(0), Unique), "a unique NPC wears no body armour");
        Assert.IsTrue(Holds(EquipmentSlot.Weapon, Weapon(14), Critter));
        Assert.IsFalse(Holds(EquipmentSlot.Weapon, Weapon(15), Critter), "a weapon part the art cannot hold");
    }

    [TestMethod]
    public void Another_slot_or_an_unread_art_answers_yes()
    {
        Assert.IsTrue(Holds(EquipmentSlot.Helmet, Armour(9), Critter, Files()));
        Assert.IsTrue(Holds(EquipmentSlot.Armor, Armour(9), null, Files()));
        Assert.IsTrue(Holds(EquipmentSlot.Weapon, Weapon(2), null, Files()));
    }

    [TestMethod]
    public void A_body_armour_needs_the_file_of_the_dressed_stand()
    {
        var files = Files("art/critter/HMM/HMMLAXAa.art", "art/critter/HMM/HMMUWXAa.art", "art/critter/HMM/HMMV1XBa.art");
        Assert.IsTrue(Holds(EquipmentSlot.Armor, Armour(2), Critter, files));
        Assert.IsFalse(Holds(EquipmentSlot.Armor, Armour(3), Critter, files));
        Assert.IsFalse(Holds(EquipmentSlot.Armor, Armour(1), Critter, files), "the repair reads the body's mask, whose unarmoured stand exists");
        Assert.IsTrue(Holds(EquipmentSlot.Armor, Armour(2), Critter | (20u << 6) | 3u, files), "the stand is asked whatever the art shows");
        Assert.IsTrue(Holds(EquipmentSlot.Armor, Armour(1), Monster, Files("art/monster/mon/monV1XBa.art")), "a body without an unarmed stand reads the armed one (MA1)");
        Assert.IsFalse(Holds(EquipmentSlot.Armor, Armour(1), Monster | (1u << 23), Files("art/monster/mon/monV1XAa.art")), "a number without a name has no file");
    }

    [TestMethod]
    public void A_weapon_needs_the_attack_file_with_the_shield_held()
    {
        var files = Files("art/unique_npc/uni/uniXDu.art", "art/unique_npc/uni/uniXCa.art", "art/unique_npc/uni/uniSEu.art");
        Assert.IsTrue(Holds(EquipmentSlot.Weapon, Weapon(3), Unique, files));
        Assert.IsFalse(Holds(EquipmentSlot.Weapon, Weapon(2), Unique, files), "only its stand exists");
        var shield = new Dictionary<EquipmentSlot, SessionWearableItem> { [EquipmentSlot.Shield] = Shield() };
        Assert.IsFalse(Holds(EquipmentSlot.Weapon, Weapon(3), Unique, files, shield));
        Assert.IsTrue(Holds(EquipmentSlot.Weapon, Weapon(4), Unique, files, shield));
        Assert.IsTrue(Holds(EquipmentSlot.Weapon, Weapon(3), Unique, files, new() { [EquipmentSlot.Shield] = Torch() }), "a torch is no shield");
    }

    [TestMethod]
    public void A_shield_needs_the_attack_file_with_the_weapon_held()
    {
        var files = Files("art/unique_npc/uni/uniSBu.art", "art/unique_npc/uni/uniSDu.art");
        Assert.IsTrue(Holds(EquipmentSlot.Shield, Shield(), Unique, files), "bare hands");
        Assert.IsTrue(Holds(EquipmentSlot.Shield, Shield(), Unique, files, new() { [EquipmentSlot.Weapon] = Weapon(3) }));
        Assert.IsFalse(Holds(EquipmentSlot.Shield, Shield(), Unique, files, new() { [EquipmentSlot.Weapon] = Weapon(5) }));
    }

    [TestMethod]
    public void An_art_type_without_a_weapon_part_refuses_the_weapon_only()
    {
        Assert.IsFalse(Holds(EquipmentSlot.Weapon, Weapon(2), Scenery, Files()));
        Assert.IsTrue(Holds(EquipmentSlot.Shield, Shield(), Scenery, Files()));
    }
}
