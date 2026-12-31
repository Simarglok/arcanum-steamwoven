using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>ARC-WORLD-1652 (ledger GS5, the copy 0x4EF920 → 0x406010): a monster generator's copy holds fresh copies of the items the generator holds, in the generator's order, with the facts the session keeps for a made item. Invented numbers and a synthetic seed only.</summary>
[TestClass]
public sealed class GeneratorItemCopyTests
{
    private const int Prototype = 28359;
    private const string Generator = "oid:gen-1", Bystander = "oid:smith";
    private static readonly CellCoord Home = new(100, 201);
    private static readonly SessionItemKind Sword = new(SessionItemType.Weapon, 4021, 2003, 32003), Arrows = new(SessionItemType.Ammo, 7058, 2100, 32100), Gold = new(SessionItemType.Gold, 9056, 3200, 33200),
        Bread = new(SessionItemType.Food, 10094, 2500, 32500), Key = new(SessionItemType.Key, 14001, 2600, 32600), Mail = new(SessionItemType.Armor, 8076, 2700, 32700);

    private sealed class OpenMap : IDropMap
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public CellCoord? Step(CellCoord from, int rotation) => rotation == 8 ? from : new(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y);
        public DropPath Path(CellCoord from, CellCoord to, DropOwner who) => DropPath.None;
        public bool HasCritter(CellCoord cell) => false;
    }

    private static SessionSeedItem Item(string entity, SessionItemKind kind, int location = -1, int? quantity = null, int weight = 0, int complexity = 0, int? ammoType = null) =>
        new(entity, new(kind, weight, complexity, location, quantity, []) { AmmoType = ammoType, MagicWeight = weight / 2 }, null);

    // The generator holds a worn sword and a worn mail, a pile of 25 coins, 17 arrows (type 0), a bread and a key; a bystander holds one bread of its own.
    private static SessionMapInventorySeed Seed() => new(
        [new(Generator, SessionHolderKind.Npc, false, false, [], ["g-sword", "g-gold", "g-arrows", "g-bread", "g-key", "g-mail"]), new(Bystander, SessionHolderKind.Npc, false, false, [], ["s-bread"])],
        [Item("g-sword", Sword, 1004, weight: 40, complexity: 3), Item("g-gold", Gold, quantity: 25), Item("g-arrows", Arrows, quantity: 17, ammoType: 0), Item("g-bread", Bread, 2), Item("g-key", Key), Item("g-mail", Mail, 1006, weight: 120),
            Item("s-bread", Bread, 0)]);

    private static SessionGeneratorRun Run(int cap = 1, int slot = 5, int budget = 9, int options = GeneratorSettings.ByDay) => new()
    {
        Entity = Generator, Map = Exterior, Cell = Home, Prototype = Prototype, Packed = new GeneratorSettings(options, slot, cap, budget, 0).Pack(), Rate = 3, DropMap = new OpenMap(),
    };

    private static GameSessionOwner Owner(bool attach = true)
    {
        var owner = Create();
        if (attach) Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        return owner;
    }

    private static SessionHolderInventory View(GameSessionOwner owner, string holder) => owner.QueryMapInventory(Exterior)!.Holders.Single(candidate => candidate.Entity == holder);

    // ARC-RENDER-4176: the copy carries the generator's object whole, so a generator whose body art the hooks wrote has a copy with that note (and a worn record).
    [TestMethod]
    public void The_copy_of_a_generator_whose_body_art_was_noted_is_noted()
    {
        using var first = Owner();
        var text = GameSessionSnapshotCodec.Encode(first.Capture());
        var noted = text.Replace("\"npcWorn\":[]", "\"npcWorn\":[{\"npc\":\"" + Generator + "\",\"worn\":[{\"slot\":1004,\"item\":\"g-sword\"}]}]", StringComparison.Ordinal)
            .Replace("\"npcBodyArt\":[]", "\"npcBodyArt\":[\"" + Generator + "\"]", StringComparison.Ordinal);
        using var owner = Restore(Decode(noted));
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        var copy = owner.RunGenerator(owner.Version, Run()).Made.Single();
        CollectionAssert.AreEqual(new[] { Generator, copy.Entity }.Order(StringComparer.Ordinal).ToArray(), owner.Capture().Inventory.NpcBodyArt.ToArray());
        // An unnoted generator's copy is not.
        using var plain = Owner();
        plain.RunGenerator(plain.Version, Run());
        Assert.AreEqual(0, plain.Capture().Inventory.NpcBodyArt.Count);
    }

    // The raw copy runs no insertion (GS5), so a loose key beside a ring stays loose in the copy and the ring has the generator's numbers.
    [TestMethod]
    public void A_key_and_a_key_ring_are_copied_as_they_are()
    {
        var seed = new SessionMapInventorySeed([new(Generator, SessionHolderKind.Npc, false, false, [], ["g-key", "g-ring", "g-empty"])],
            [new("g-key", new(Key, 1, 0, -1, null, []) { KeyId = 5 }, null), Item("g-ring", RingKind), Item("g-empty", RingKind)]);
        using var first = Create();
        using var owner = Restore(Decode(GameSessionSnapshotCodec.Encode(first.Capture()).Replace("\"keyRings\":[]", "\"keyRings\":[{\"entity\":\"g-ring\",\"keys\":[7]}]", StringComparison.Ordinal)));
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, seed).Failure);
        var items = View(owner, owner.RunGenerator(owner.Version, Run()).Made.Single().Entity).Items;
        CollectionAssert.AreEqual(new[] { Key, RingKind, RingKind }, items.Select(item => item.Facts.Kind).ToArray());
        Assert.AreEqual((5, 7, 0), (items[0].Facts.KeyId!.Value, items[1].Facts.RingKeys.Single(), items[2].Facts.RingKeys.Count));
    }

    // The generator's light fields go to the copy too, also when it wears nothing any more (ARC-RENDER-6242).
    [TestMethod]
    public void The_copy_of_a_generator_that_wore_a_light_item_is_noted()
    {
        using var first = Owner();
        var noted = GameSessionSnapshotCodec.Encode(first.Capture()).Replace("\"npcWorn\":[]", "\"npcWorn\":[{\"npc\":\"" + Generator + "\",\"worn\":[]}]", StringComparison.Ordinal)
            .Replace("\"npcWornLight\":[]", "\"npcWornLight\":[\"" + Generator + "\"]", StringComparison.Ordinal);
        using var owner = Restore(Decode(noted));
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        Assert.IsTrue(owner.QueryNpcWoreLight(owner.RunGenerator(owner.Version, Run()).Made.Single().Entity));
        Assert.IsFalse(first.QueryNpcWoreLight(first.RunGenerator(first.Version, Run()).Made.Single().Entity));
    }

    [TestMethod]
    public void A_copy_holds_new_items_of_the_generators_kinds_in_its_order_and_the_generators_list_is_unchanged()
    {
        using var owner = Owner();
        var before = View(owner, Generator).Items.Select(item => item.Entity).ToArray();
        var copy = owner.RunGenerator(owner.Version, Run()).Made.Single();
        var items = View(owner, copy.Entity).Items;
        // Every item is copied, in the generator's order, as a new made item.
        CollectionAssert.AreEqual(new[] { Sword, Gold, Arrows, Bread, Key, Mail }, items.Select(item => item.Facts.Kind).ToArray());
        Assert.IsTrue(items.All(item => item.Entity.StartsWith("made:", StringComparison.Ordinal)), "new identities");
        Assert.AreEqual(6, items.Select(item => item.Entity).Distinct().Count());
        CollectionAssert.AreEqual(before, View(owner, Generator).Items.Select(item => item.Entity).ToArray(), "the generator keeps its own items");
        Assert.AreEqual(1, View(owner, Bystander).Items.Count, "no other holder is touched");
    }

    [TestMethod]
    public void The_copies_items_keep_the_coins_the_ammunition_the_weight_facts_and_the_worn_slots()
    {
        using var owner = Owner();
        var copy = owner.RunGenerator(owner.Version, Run()).Made.Single();
        var items = View(owner, copy.Entity).Items.ToDictionary(item => item.Facts.Kind.Prototype);
        Assert.AreEqual(25, items[Gold.Prototype].Facts.Quantity);
        Assert.AreEqual((17, 0), (items[Arrows.Prototype].Facts.Quantity, items[Arrows.Prototype].Facts.AmmoType));
        Assert.AreEqual(3, items[Sword.Prototype].Facts.Complexity);
        Assert.AreEqual(new SessionItemWeight(40, 20, 3), owner.QueryItemWeight(items[Sword.Prototype].Entity), "the weight facts the item had");
        Assert.AreEqual(1004, items[Sword.Prototype].Facts.InventoryLocation, "the copy wears what the generator wears");
        Assert.AreEqual(1006, items[Mail.Prototype].Facts.InventoryLocation);
        Assert.AreEqual(-1, items[Bread.Prototype].Facts.InventoryLocation, "an item in the pack stays in the pack");
        var worn = owner.QueryNpcWorn(copy.Entity)!;
        CollectionAssert.AreEqual(new[] { EquipmentSlot.Weapon, EquipmentSlot.Armor }, worn.Worn.Select(item => item.Slot).ToArray());
    }

    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;

    private static (GameSessionOwner Owner, string Copy, string Pile) Merchant(RuleMode mode)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        owner.SelectRules(mode);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        var copy = owner.RunGenerator(owner.Version, Run()).Made.Single().Entity;
        owner.AttachGeneratorCopyGold(copy);
        return (owner, copy, View(owner, copy).Items.Single(item => item.Facts.Kind == Gold).Entity);
    }

    // Ledger R6402-1 and R6402-3: amount, receive and spend go through the generator's stack in Original; Steamwoven uses the copy's own.
    [TestMethod]
    public void The_copys_gold_is_read_paid_and_received_through_the_generators_stack_in_Original_only()
    {
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            var (owner, copy, pile) = Merchant(mode);
            using var _ = owner;
            var shared = mode == RuleMode.Original;
            Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToNpc(owner.Version, copy, 10, Gold, Accept).Disposition);
            Assert.AreEqual((35, shared ? 35 : 25), (owner.QueryNpcGold(copy), owner.QueryNpcGold(Generator)), mode.ToString());
            Assert.AreEqual(GameSessionDisposition.Changed, owner.TakeGoldFromNpc(owner.Version, copy, 15).Disposition);
            Assert.AreEqual((20, shared ? 20 : 25), (owner.QueryNpcGold(copy), owner.QueryNpcGold(Generator)), mode.ToString());
            Assert.AreEqual(shared ? 25 : 20, View(owner, copy).Items.Single(item => item.Entity == pile).Facts.Quantity, $"{mode}: the copied pile");
        }
    }

    // R6402-4: the copied pile leaving as a whole clears the handle (0x467860); the next gold is the copy's own.
    [TestMethod]
    public void Looting_the_whole_copied_pile_ends_the_sharing()
    {
        var (owner, copy, pile) = Merchant(RuleMode.Original);
        using var _ = owner;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TakeGoldFromNpc(owner.Version, copy, 5, pile).Disposition);
        Assert.AreEqual(25, owner.QueryNpcGold(copy), "a part taken leaves the handle on the generator's stack");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TakeGoldFromNpc(owner.Version, copy, 20, pile).Disposition);
        Assert.AreEqual((0, 25), (owner.QueryNpcGold(copy), owner.QueryNpcGold(Generator)));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveGoldToNpc(owner.Version, copy, 7, Gold, Accept).Disposition);
        owner.AttachGeneratorCopyGold(copy);
        Assert.AreEqual((7, 25), (owner.QueryNpcGold(copy), owner.QueryNpcGold(Generator)));
    }

    // R6402-4: a spend of the whole stack destroys the generator's; the copy reads no gold though it still lists the copied pile.
    [TestMethod]
    public void A_copy_that_spends_the_generators_whole_stack_reads_no_gold_and_a_later_copy_has_none()
    {
        var (owner, copy, pile) = Merchant(RuleMode.Original);
        using var _ = owner;
        Assert.AreEqual(GameSessionDisposition.Changed, owner.TakeGoldFromNpc(owner.Version, copy, 25).Disposition);
        Assert.AreEqual((0, 0), (owner.QueryNpcGold(copy), owner.QueryNpcGold(Generator)));
        Assert.AreEqual(25, View(owner, copy).Items.Single(item => item.Entity == pile).Facts.Quantity);
        var later = owner.RunGenerator(owner.Version, Run(slot: 6)).Made.Single().Entity;
        Assert.IsFalse(View(owner, later).Items.Any(item => item.Facts.Kind == Gold));
    }

    [TestMethod]
    public void Every_copy_gets_its_own_items_and_the_ammunition_and_coins_are_not_shared()
    {
        using var owner = Owner();
        var made = owner.RunGenerator(owner.Version, Run(cap: 3, options: GeneratorSettings.ByDay | GeneratorSettings.Group)).Made;
        Assert.AreEqual(3, made.Count);
        var all = made.SelectMany(copy => View(owner, copy.Entity).Items).ToArray();
        Assert.AreEqual(18, all.Select(item => item.Entity).Distinct().Count());
        Assert.AreEqual(3, all.Count(item => item.Facts.Kind == Gold && item.Facts.Quantity == 25));
        Assert.AreEqual(18, owner.QueryNpcInventory(made[0].Entity).Count + owner.QueryNpcInventory(made[1].Entity).Count + owner.QueryNpcInventory(made[2].Entity).Count);
    }

    [TestMethod]
    public void A_made_item_of_the_generators_list_keeps_its_tracked_weight_on_the_copy()
    {
        using var owner = Owner();
        owner.AttachItemWeights(prototype => prototype == Bread.Prototype ? new SessionItemWeight(7, 2, 1) : null);
        Assert.AreEqual(GameSessionFailure.None, owner.AddItemToNpc(owner.Version, Generator, Bread, _ => SessionInsertVerdict.Accepted).Failure);
        var copy = owner.RunGenerator(owner.Version, Run()).Made.Single();
        var breads = View(owner, copy.Entity).Items.Where(item => item.Facts.Kind == Bread).ToArray();
        Assert.AreEqual(2, breads.Length, "the seed bread and the made one");
        Assert.IsTrue(breads.Any(item => owner.QueryItemWeight(item.Entity) == new SessionItemWeight(7, 2, 1)), "the made item's weight facts are kept");
    }

    [TestMethod]
    public void A_generator_the_session_has_no_seed_for_makes_its_copy_with_no_items()
    {
        using var owner = Owner(attach: false);
        var made = owner.RunGenerator(owner.Version, Run()).Made;
        Assert.AreEqual(1, made.Count);
        Assert.AreEqual(0, owner.QueryNpcInventory(made[0].Entity).Count);
    }

    [TestMethod]
    public void A_copy_made_while_the_generator_holds_less_copies_what_it_holds_then()
    {
        using var owner = Owner();
        var generator = View(owner, Generator).Items.Single(item => item.Facts.Kind == Gold);
        var first = owner.RunGenerator(owner.Version, Run(slot: 6)).Made.Single();
        Assert.AreEqual(6, View(owner, first.Entity).Items.Count);
        // The generator's own pile is destroyed (the durability deletion): later copies do not get it.
        Assert.AreEqual(GameSessionFailure.None, owner.RemoveItemFromNpc(owner.Version, Generator, generator.Entity).Failure);
        var second = owner.RunGenerator(owner.Version, Run(slot: 7)).Made.Single();
        Assert.IsFalse(View(owner, second.Entity).Items.Any(item => item.Facts.Kind == Gold));
        Assert.AreEqual(5, View(owner, second.Entity).Items.Count);
    }

    [TestMethod]
    public void The_copied_items_are_saved_and_restored_with_the_session_without_a_new_schema_field()
    {
        using var owner = Owner();
        var copy = owner.RunGenerator(owner.Version, Run()).Made.Single();
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        using var back = Restore(Decode(text));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(back.Capture()));
        CollectionAssert.AreEqual(owner.QueryNpcInventory(copy.Entity).ToArray(), back.QueryNpcInventory(copy.Entity).ToArray());
        Assert.AreEqual(GameSessionFailure.None, back.AttachMapInventory(Exterior, Seed()).Failure);
        CollectionAssert.AreEqual(View(owner, copy.Entity).Items.Select(item => (item.Entity, item.Facts)).ToArray(), View(back, copy.Entity).Items.Select(item => (item.Entity, item.Facts)).ToArray());
        CollectionAssert.AreEqual(owner.QueryNpcWorn(copy.Entity)!.Worn.ToArray(), back.QueryNpcWorn(copy.Entity)!.Worn.ToArray());
    }

    [TestMethod]
    public void What_the_session_recorded_for_a_generators_item_travels_to_its_copy_and_the_other_items_get_none()
    {
        using var owner = Owner();
        var baseline = new ItemCondition(40, 0, 0, false);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DamageItem(owner.Version, "g-sword", baseline, 12).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.MarkItemIdentified(owner.Version, "g-sword").Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SpendItemCharge(owner.Version, "g-sword", 5).Disposition);
        Assert.AreEqual(GameSessionFailure.None, owner.SetItemWrittenStart(owner.Version, "g-sword", 77).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.ToggleItemDisplay(owner.Version, "g-bread").Failure);
        var copy = owner.RunGenerator(owner.Version, Run()).Made.Single();
        var items = View(owner, copy.Entity).Items.ToDictionary(item => item.Facts.Kind.Prototype);
        var sword = items[Sword.Prototype].Entity;
        Assert.AreEqual(owner.QueryItemCondition("g-sword", baseline), owner.QueryItemCondition(sword, baseline), "the damage the sword took");
        Assert.AreNotEqual(baseline, owner.QueryItemCondition(sword, baseline));
        Assert.IsTrue(owner.QueryItemIdentified(sword));
        Assert.AreEqual(4, owner.QueryItemCharges(sword));
        Assert.AreEqual(new SessionItemFieldWrites(77, false), owner.QueryItemFieldWrites(sword));
        Assert.AreEqual(new SessionItemFieldWrites(null, true), owner.QueryItemFieldWrites(items[Bread.Prototype].Entity));
        // The generator's own records stay, and an item with none gets none.
        Assert.AreEqual(4, owner.QueryItemCharges("g-sword"));
        Assert.IsFalse(owner.QueryItemIdentified(items[Mail.Prototype].Entity));
        Assert.IsNull(owner.QueryItemCharges(items[Mail.Prototype].Entity));
        Assert.AreEqual(baseline, owner.QueryItemCondition(items[Mail.Prototype].Entity, baseline));
        // Saved and restored with the copy, no schema field of its own.
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        using var back = Restore(Decode(text));
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(back.Capture()));
        Assert.AreEqual(4, back.QueryItemCharges(sword));
        Assert.IsTrue(back.QueryItemIdentified(sword));
        Assert.AreEqual(owner.QueryItemCondition(sword, baseline), back.QueryItemCondition(sword, baseline));
        Assert.AreEqual(new SessionItemFieldWrites(77, false), back.QueryItemFieldWrites(sword));
    }

    [TestMethod]
    public void Every_copy_gets_its_own_record_of_the_generators_item_and_the_records_are_independent()
    {
        using var owner = Owner();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SpendItemCharge(owner.Version, "g-sword", 5).Disposition);
        var copy = owner.RunGenerator(owner.Version, Run()).Made.Single();
        Assert.AreEqual(6, View(owner, copy.Entity).Items.Count);
        // A second copy of the same generator copies the same records: every copy has its own record, none is shared.
        var second = owner.RunGenerator(owner.Version, Run(slot: 6)).Made.Single();
        var swords = new[] { copy, second }.Select(made => View(owner, made.Entity).Items.Single(item => item.Facts.Kind == Sword).Entity).ToArray();
        Assert.AreNotEqual(swords[0], swords[1]);
        Assert.IsTrue(swords.All(sword => owner.QueryItemCharges(sword) == 4));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.SpendItemCharge(owner.Version, swords[0], 5).Disposition);
        Assert.AreEqual((3, 4, 4), (owner.QueryItemCharges(swords[0]), owner.QueryItemCharges(swords[1]), owner.QueryItemCharges("g-sword")), "the records are independent");
    }

    [TestMethod]
    public void Destroying_the_copy_destroys_its_items_with_it()
    {
        using var owner = Owner();
        var copy = owner.RunGenerator(owner.Version, Run()).Made.Single();
        Assert.AreEqual(6, owner.QueryNpcInventory(copy.Entity).Count);
        Assert.AreEqual(GameSessionFailure.None, owner.DestroyCreatedObject(owner.Version, copy.Entity).Failure);
        Assert.AreEqual(0, owner.QueryNpcInventory(copy.Entity).Count);
        Assert.IsNull(owner.QueryNpcWorn(copy.Entity));
    }
}
