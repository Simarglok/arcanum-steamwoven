using System.Runtime.CompilerServices;
using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.EquipmentStateTests;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// What the hero wears and how worn out things are, as one: what a save of it holds, what a refused save says and what reading it costs.
// The hero is the half-elf fixture with two rings and two healing items more, the map seed InventoryStateTests'; item values are invented.
[TestClass]
public sealed class EquipmentAndDurabilityStateTests
{
    // The save of Worn() as the code before the own methods of EquipmentDomain and DurabilityDomain wrote it (save schema 115). A change of the save schema changes how this save is written
    // (the old text still loads through the upgrade): that change, and no other, writes it anew from Worn(). When the text differs without one, correct the code, not the file.
    private const string SavedText = "EquipmentStateBeforeOwnMethods.json";
    private const string Weapon = "kit:1", Spent = "kit:2", Broken = "kit:3", Ring = "kit:4", OtherRing = "kit:5", Bandage = "kit:6", LastBandage = "kit:7";
    private static readonly ItemCondition Baseline = new(20, 0, 0, false);
    private static readonly SessionItemKind RingKind = new(SessionItemType.Armor, 8069, 2851, 8049), BandageKind = new(SessionItemType.Generic, 15179, 6000, 6001);

    private static readonly EquipmentItem Band = new()
    {
        Kind = EquipmentItemKind.Armor, HitPoints = 20, MaxHitPoints = 20, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Ring, AcAdjustment = 2 },
    };

    private static void Changed(GameSessionDisposition disposition) => Assert.AreEqual(GameSessionDisposition.Changed, disposition);

    // A damaged weapon in the hand and two rings that changed places, one of them repaired; beside them a broken and a deleted item, spent uses, a spent and a refilled charge and two mana stores.
    private static GameSessionOwner Worn()
    {
        var stats = Defaults(); stats[4] = 20;
        var basic = new int[12];
        basic[(int)Skill.Heal] = 5 | (int)SkillTraining.Master << 6;
        var hero = HalfElf(stats) with
        {
            Kit = [.. Kit, new(RingKind), new(RingKind), new(BandageKind), new(BandageKind)],
            Advancement = SessionHeroAdvancement.None with { BasicSkills = [.. basic] },
        };
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = hero }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, InventoryStateTests.Seed()).Failure);

        void Wear(string item, EquipmentSlot slot, SessionItemKind kind, EquipmentItem values) =>
            Changed(owner.Equip(owner.Version, item, slot, new(kind, [], false, values), Drawn, _ => SessionInsertVerdict.Accepted).Disposition);
        Wear(Weapon, EquipmentSlot.Weapon, Kit[0].Kind, Blade);
        Wear(Ring, EquipmentSlot.Ring1, RingKind, Band);
        Wear(Ring, EquipmentSlot.Ring2, RingKind, Band);
        Assert.AreEqual(2, owner.QueryEquipment().Worn.Count, "the ring left the slot it was worn in");
        Wear(OtherRing, EquipmentSlot.Ring1, RingKind, Band);
        Changed(owner.DamageItem(owner.Version, Weapon, Baseline, 5).Disposition);
        Changed(owner.DamageItem(owner.Version, Ring, Baseline, 9).Disposition);
        Changed(owner.RepairItem(owner.Version, Ring, Baseline, 4, 10, RepairTraining.None).Disposition);

        Changed(owner.DamageItem(owner.Version, Broken, Baseline, 20).Disposition);
        Changed(owner.DestroyItem(owner.Version, "helmet", Baseline).Disposition);
        Changed(owner.WriteItemManaStore(owner.Version, Spent, 30, 22).Disposition);
        Changed(owner.WriteItemManaStore(owner.Version, "sword", 10, 0).Disposition);
        Changed(owner.SpendItemCharge(owner.Version, Spent, 4).Disposition);
        Changed(owner.SpendItemCharge(owner.Version, "sword", 4).Disposition);
        Changed(owner.RechargeItemCharges(owner.Version, "sword", 4, 9, 7).Disposition);
        Changed(owner.ApplyDamage(owner.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 25 }).Disposition);
        SessionHealingItem Healing(string item, int uses) => new(item, SessionHealingItem.HealingFlag, 50, uses, Baseline, []);
        Assert.AreEqual(4, owner.HealWithItem(owner.Version, SessionLifeTarget.Hero, Healing(Bandage, 5)).UsesLeft);
        Changed(owner.ApplyDamage(owner.Version, SessionLifeTarget.Hero, new LifeDamage { HitPoints = 25 }).Disposition);
        Assert.IsTrue(owner.HealWithItem(owner.Version, SessionLifeTarget.Hero, Healing(LastBandage, 1)).ItemDestroyed);
        return owner;
    }

    [TestMethod]
    public void A_save_from_before_the_state_was_closed_loads_and_is_written_again_as_it_was()
    {
        var text = File.ReadAllText(Saved());
        using (var owner = Worn()) Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(owner.Capture()), "the same acts end in the same save");
        using var restored = Restore(Decode(text));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
    }

    [TestMethod]
    public void A_refused_state_names_its_first_faulty_part()
    {
        var limits = new GameSessionLimits();
        GameSessionFailure Wear(SessionDurabilityState saved) => DurabilityDomain.Restore(saved, limits, out _);
        SessionItemDurability sound = new(Ring, Baseline), bad = new(Ring, Baseline with { Damage = -1 });
        Assert.AreEqual(GameSessionFailure.None, Wear(new([sound], ["helmet"], [new(Bandage, 1)], [new(Spent, 0)], [new(Spent, 5)])));
        Assert.AreEqual(GameSessionFailure.InvalidDurability, Wear(new([bad], [])));
        Assert.AreEqual(GameSessionFailure.InvalidDurability, Wear(new([sound], [Ring])), "a deleted item keeps no condition");
        Assert.AreEqual(GameSessionFailure.InvalidDurability, Wear(new([], [Bandage], [new(Bandage, 1)])), "and no uses");
        Assert.AreEqual(GameSessionFailure.InvalidDurability, Wear(new([], [Spent], null, [new(Spent, 1)])), "and no charges");
        Assert.AreEqual(GameSessionFailure.InvalidDurability, Wear(new([], [Spent], null, null, [new(Spent, 1)])), "and no mana");
        Assert.AreEqual(GameSessionFailure.BudgetExceeded, DurabilityDomain.Restore(new([bad], [Ring]), new GameSessionLimits(maxDurabilityRecords: 1), out _), "the budget comes first");

        // What is worn is looked at before it is compared with the conditions.
        using var owner = Worn();
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        GameSessionFailure Session(string json) => GameSessionOwner.Restore(Decode(json), RestoreOptions()).Failure;
        var otherDamage = text.Replace("\"damage\":5,\"broken\":false", "\"damage\":6,\"broken\":false", StringComparison.Ordinal);
        Assert.AreEqual(GameSessionFailure.InvalidDurability, Session(otherDamage));
        var armourInHand = otherDamage.Replace("\"slot\":\"Weapon\",\"entity\":\"kit:1\"", "\"slot\":\"Weapon\",\"entity\":\"kit:2\"", StringComparison.Ordinal);
        Assert.AreNotEqual(otherDamage, armourInHand);
        Assert.AreEqual(GameSessionFailure.InvalidEquipment, Session(armourInHand));
    }

    // Losing the wear of a destroyed item, and a copy that is as worn out as its item until a budget is full.
    [TestMethod]
    public void Destroying_and_copying_take_all_five_records_together()
    {
        var limits = new GameSessionLimits(maxDurabilityRecords: 4);
        Assert.AreEqual(GameSessionFailure.None, DurabilityDomain.Restore(new([new(Ring, Baseline)], [], [new(Ring, 3)], [new(Ring, 2)], [new(Ring, 9)]), limits, out var wear));
        wear.CopyWear(Ring, OtherRing, limits);
        Assert.AreEqual((Baseline, 3, 2, 9), (wear.Records[OtherRing], wear.Uses[OtherRing], wear.Charges[OtherRing], wear.ManaStores[OtherRing]));
        wear.CopyWear(Ring, Weapon, limits);
        Assert.IsTrue(!wear.Records.ContainsKey(Weapon) && !wear.Uses.ContainsKey(Weapon), "no room for a fifth record");
        Assert.AreEqual((2, 9), (wear.Charges[Weapon], wear.ManaStores[Weapon]), "charges and mana have budgets of their own");
        wear.Destroy(Ring);
        Assert.IsTrue(wear.Destroyed.Contains(Ring));
        Assert.IsFalse(wear.Records.ContainsKey(Ring) || wear.Uses.ContainsKey(Ring) || wear.Charges.ContainsKey(Ring) || wear.ManaStores.ContainsKey(Ring));
        wear.ForgetDestroyed(Ring);
        Assert.AreEqual(0, wear.Destroyed.Count);
    }

    [TestMethod]
    public void Reading_the_state_allocates_nothing()
    {
        using var owner = Worn();
        var saved = owner.Capture();
        Assert.AreEqual(GameSessionFailure.None, DurabilityDomain.Restore(saved.Durability, new(), out var wear));
        var equipment = new EquipmentDomain();
        foreach (var item in saved.Equipment.Worn) equipment.PutOn(item);
        var seen = 0;
        void Read()
        {
            for (var i = 0; i < 100; i++)
            {
                if (owner.IsItemDestroyed("helmet") && !owner.IsItemDestroyed(Weapon)) seen++;
                if (owner.IsItemBroken(Broken) && !owner.IsItemBroken(Weapon)) seen++;
                if (owner.QueryItemCondition(Weapon, Baseline) is { Damage: 5 }) seen++;
                if (owner.QueryItemManaStore(Spent) == 22 && owner.QueryItemCharges(Spent) == 3) seen++;
                if (wear.Records.TryGetValue(Ring, out var ring) && ring.Damage == 5 && wear.Uses.ContainsKey(Bandage) && wear.Count == 6) seen++;
                if (equipment.Worn.TryGetValue(EquipmentSlot.Weapon, out var blade) && blade.Item.HitPoints == 15 && equipment.Worn.Count == 3) seen++;
                if (equipment.Worn.ContainsKey(EquipmentSlot.Ring2) && !equipment.Worn.ContainsKey(EquipmentSlot.Shield)) seen++;
            }
        }
        Read();
        GC.Collect(); // as in AllocationProbe of the World tests: waits out a background collection that would falsify the reading
        var before = GC.GetAllocatedBytesForCurrentThread();
        Read();
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.AreEqual(1400, seen, "every read saw the items");
    }

    private static string Saved([CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here)!, "Fixtures", SavedText);
}
