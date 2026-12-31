using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-UI-2159 (ledger IW35, IE4; exe 0x578EA0 -> 0x461CA0 -> 0x466640): a sale onto a slot of a merchant's doll runs the item's event scripts with the merchant as the wearer: its wield on (24) and insert item (21) change the merchant's own effects, the weight test is the
// caller's insert check; a merchant without a wield context, or a verdict that refuses, sells nothing. Entities and scripts are invented.
[TestClass]
public sealed class BarterSellWornScriptTests
{
    private const string Merchant = "oid:merchant";
    private static readonly SessionLifeTarget Target = SessionCritterCombat.From(Merchant, AttackStateTests.Npc()).Combat!.Target;

    private static readonly EquipmentItem RingFacts = new()
    {
        Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Ring, AcAdjustment = 1 },
    };

    private static SessionInsertVerdict Accept(SessionInventoryItem _) => SessionInsertVerdict.Accepted;

    private static GameSessionOwner Open()
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior,
            new SessionMapInventorySeed([new(Merchant, SessionHolderKind.Npc, false, true, [], [])], [])).Failure);
        return owner;
    }

    private static SessionWearableItem Ring(params int[] points) => new(Kit[2].Kind, points, false, RingFacts);

    private static SessionNpcWieldScripts Wield(NpcWieldItemScriptTests.Host host) => new(host, Target, [.. AttackStateTests.Stats()]);

    private static int Charms(GameSessionOwner owner) => owner.QueryNpcEffects(Target)!.Entries.Count(e => e.Number == NpcWieldItemScriptTests.Charm && e.Cause == EffectCause.Item);

    [TestMethod]
    public void The_merchant_wears_a_sold_ring_with_its_wield_on_script_over_its_own_effects()
    {
        using var owner = Open();
        var host = new NpcWieldItemScriptTests.Host();
        host.Slots[("kit:3", SessionScriptPoint.WieldOn)] = NpcWieldItemScriptTests.AddCharm;
        var ring = Ring(SessionScriptPoint.WieldOn);
        var before = owner.Version;

        // Without the script host or the merchant's wield context the sale is refused with nothing changed.
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Ring1, ring, 0, default, Accept).Failure);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Ring1, ring, 0, default, Accept, scripts: host).Failure);
        // The weight test (the caller's insert check) refuses before any script runs.
        var heavy = owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Ring1, ring, 0, default, _ => SessionInsertVerdict.TooHeavy, scripts: host, npcWearer: Wield(host));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused, SessionInsertVerdict.TooHeavy, 0), (heavy.Disposition, heavy.Failure, heavy.Verdict, heavy.Scripts.Count));
        Assert.AreEqual((before, 0, null), (owner.Version, Charms(owner), owner.QueryNpcWorn(Merchant)));

        var sold = owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Ring1, ring, 0, default, Accept, scripts: host, npcWearer: Wield(host));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (sold.Disposition, sold.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOn, "kit:3") }, sold.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        Assert.AreEqual(1, Charms(owner), "the wield on added its charm to the merchant");
        Assert.AreEqual(0, owner.QueryHeroEffects()!.Effects.Count(effect => effect.Number == NpcWieldItemScriptTests.Charm), "and none to the hero");
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Ring1, "kit:3") }, owner.QueryNpcWorn(Merchant)!.Worn.Select(worn => (worn.Slot, worn.Item)).ToArray());
    }

    // ARC-RENDER-4176: a sale onto the body-armour slot notes the merchant (its body art is the hooks' result then); a ring, or a sale that is refused, notes nothing.
    [TestMethod]
    public void A_sold_body_armour_notes_the_merchants_body_art_and_a_ring_or_a_refused_sale_does_not()
    {
        using var owner = Open();
        var torso = new SessionWearableItem(Kit[2].Kind, [], false, new() { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, AcAdjustment = 1 } });
        var refused = owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Armor, torso, 0, default, _ => SessionInsertVerdict.TooHeavy);
        Assert.AreEqual(GameSessionFailure.InsertRefused, refused.Failure);
        Assert.AreEqual(0, owner.Capture().Inventory.NpcBodyArt.Count, "a refused sale leaves no note");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Ring1, Ring(), 0, default, Accept).Disposition);
        Assert.AreEqual(0, owner.Capture().Inventory.NpcBodyArt.Count, "a ring is no body armour");
    }

    [TestMethod]
    public void A_sold_body_armour_is_noted_and_the_note_is_saved()
    {
        using var owner = Open();
        var torso = new SessionWearableItem(Kit[2].Kind, [], false, new() { Kind = EquipmentItemKind.Armor, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Torso, AcAdjustment = 1 } });
        Assert.AreEqual(GameSessionDisposition.Changed, owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Armor, torso, 0, default, Accept).Disposition);
        CollectionAssert.AreEqual(new[] { Merchant }, owner.Capture().Inventory.NpcBodyArt.ToArray());
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        StringAssert.Contains(text, "\"npcBodyArt\":[\"" + Merchant + "\"]");
        using var restored = Restore(Decode(text));
        CollectionAssert.AreEqual(new[] { Merchant }, restored.Capture().Inventory.NpcBodyArt.ToArray());
    }

    // A light item the merchant wears notes it for good, also in the save; a refused sale and an item without light flags note nothing (ARC-RENDER-6242, RM3d).
    [TestMethod]
    public void A_merchant_that_wore_a_light_item_is_noted_and_the_note_outlives_the_item_and_a_load()
    {
        using var owner = Open();
        var lamp = Ring() with { Item = Ring().Item with { Light = EquipmentLight.Large } };
        Assert.AreEqual(GameSessionFailure.InsertRefused, owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Ring1, lamp, 0, default, _ => SessionInsertVerdict.TooHeavy).Failure);
        Assert.IsFalse(owner.QueryNpcWoreLight(Merchant), "a refused sale leaves no note");
        using (var plain = Open())
        {
            Assert.AreEqual(GameSessionDisposition.Changed, plain.BarterSellWorn(plain.Version, Merchant, "kit:3", EquipmentSlot.Ring1, Ring(), 0, default, Accept).Disposition);
            Assert.IsFalse(plain.QueryNpcWoreLight(Merchant), "a ring without light flags");
        }
        Assert.AreEqual(GameSessionDisposition.Changed, owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Ring1, lamp, 0, default, Accept).Disposition);
        Assert.IsTrue(owner.QueryNpcWoreLight(Merchant));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TakeItemFromNpc(owner.Version, Merchant, "kit:3", Accept, unwield: true).Disposition);
        Assert.IsTrue(owner.QueryNpcWoreLight(Merchant), "the item is gone, the note stays");
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        const string Saved = ",\"npcWornLight\":[\"" + Merchant + "\"]";
        StringAssert.Contains(text, Saved);
        using (var restored = Restore(Decode(text))) Assert.IsTrue(restored.QueryNpcWoreLight(Merchant));
        // A save of schema 115 kept no such note: it loads without one and writes the empty field.
        using (var older = Restore(Decode(text.BeforeKeyRings().Replace("\"schemaVersion\":116", "\"schemaVersion\":115", StringComparison.Ordinal).Replace(Saved, "", StringComparison.Ordinal))))
        {
            Assert.IsFalse(older.QueryNpcWoreLight(Merchant));
            Assert.AreEqual(text.Replace(Saved, ",\"npcWornLight\":[]", StringComparison.Ordinal), GameSessionSnapshotCodec.Encode(older.Capture()));
        }
        // A field an older schema cannot carry, a missing one, a repeated note and a note of an NPC without a worn record are refused.
        Assert.AreEqual(SnapshotDecodeFailure.UnknownField, GameSessionSnapshotCodec.TryDecode(text.BeforeKeyRings().Replace("\"schemaVersion\":116", "\"schemaVersion\":115", StringComparison.Ordinal)).Failure);
        Assert.AreEqual(SnapshotDecodeFailure.MissingField, GameSessionSnapshotCodec.TryDecode(text.Replace(Saved, "", StringComparison.Ordinal)).Failure);
        Assert.AreEqual(SnapshotDecodeFailure.NotCanonical, GameSessionSnapshotCodec.TryDecode(text.Replace(Saved, Saved.Replace("]", ",\"" + Merchant + "\"]", StringComparison.Ordinal), StringComparison.Ordinal)).Failure);
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, GameSessionOwner.Restore(Decode(text.Replace(Saved, ",\"npcWornLight\":[\"nobody\"]", StringComparison.Ordinal)), RestoreOptions()).Failure);
    }

    [TestMethod]
    public void Wield_on_and_insert_item_run_for_the_merchant_in_that_order_and_the_insert_run_is_reported()
    {
        using var owner = Open();
        var host = new NpcWieldItemScriptTests.Host();
        host.Slots[("kit:3", SessionScriptPoint.WieldOn)] = NpcWieldItemScriptTests.AddCharm;
        host.Slots[("kit:3", SessionScriptPoint.InsertItem)] = NpcWieldItemScriptTests.Say;
        var sold = owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Ring1, Ring(SessionScriptPoint.WieldOn, SessionScriptPoint.InsertItem), 0, default, Accept, scripts: host, npcWearer: Wield(host));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (sold.Disposition, sold.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOn, "kit:3"), (SessionScriptPoint.InsertItem, "kit:3") }, sold.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        Assert.IsNotNull(sold.InsertScript);
        Assert.AreEqual(1, sold.Messages.Count, "the insert script's printed line");
        Assert.AreEqual(1, Charms(owner));
    }

    // ARC-SCRIPT-4094 (ledger IAT50; 0x461CA0, 0x466640): the sale is made first and the scripts run at their lines: the hero's removal, then the merchant's wield on and insert item, each over the list the move left.
    [TestMethod]
    public void The_scripts_of_a_worn_sale_run_after_the_item_is_on_the_merchant()
    {
        using var owner = Open();
        var host = new NpcWieldItemScriptTests.Host();
        foreach (var point in new[] { SessionScriptPoint.RemoveItem, SessionScriptPoint.WieldOn, SessionScriptPoint.InsertItem })
            host.Slots[("kit:3", point)] = NpcWieldItemScriptTests.Say;
        var seen = new List<(bool Hero, bool Merchant, bool Worn)>();
        host.Printed = () => seen.Add((owner.QueryPcInventory().Any(item => item.Entity == "kit:3"),
            owner.QueryHolderItems(Merchant)!.Any(item => item.Entity == "kit:3"), owner.QueryNpcWorn(Merchant)!.Worn.Any(worn => worn.Item == "kit:3")));
        var points = new[] { SessionScriptPoint.RemoveItem, SessionScriptPoint.WieldOn, SessionScriptPoint.InsertItem };
        var sold = owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Ring1, Ring(points), 0, default, Accept, scripts: host, npcWearer: Wield(host));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (sold.Disposition, sold.Failure));
        CollectionAssert.AreEqual(points, sold.Scripts.Select(run => run.Point).ToArray());
        // The hero's line is read on the hero's print path; the merchant's two lines read the merchant's.
        Assert.AreNotEqual(0, seen.Count);
        foreach (var state in seen) Assert.AreEqual((false, true, true), state);
    }

    [TestMethod]
    public void A_run_the_session_cannot_apply_keeps_the_sale_and_names_the_failure()
    {
        using var owner = Open();
        var host = new NpcWieldItemScriptTests.Host();
        host.Slots[("kit:3", SessionScriptPoint.WieldOn)] = NpcWieldItemScriptTests.Broken;
        var sold = owner.BarterSellWorn(owner.Version, Merchant, "kit:3", EquipmentSlot.Ring1, Ring(SessionScriptPoint.WieldOn), 0, default, Accept, scripts: host, npcWearer: Wield(host));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.ItemScriptUnsupported), (sold.Disposition, sold.Failure));
        Assert.AreEqual(0, Charms(owner));
        CollectionAssert.AreEqual(new[] { (EquipmentSlot.Ring1, "kit:3") }, owner.QueryNpcWorn(Merchant)!.Worn.Select(worn => (worn.Slot, worn.Item)).ToArray());
    }
}
