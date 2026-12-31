using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// A key ring is an item (ledger LB20, KY1 to KY5, R6249-1 to R6249-6): the hero takes one, loose keys fold into it, a second one gives it its keys, and rings and loose keys change hands, lie on the ground and are saved.
/// Entities and key numbers are invented.
/// </summary>
[TestClass]
public sealed class KeyRingItemTests
{
    private const string Chest = "oid:chest", Pal = "oid:pal", Guard = "oid:guard";
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionInsertCheck Heavy = _ => SessionInsertVerdict.TooHeavy;
    private static readonly SessionOpenable Door = new(Exterior, "sector:1:7");

    private static SessionSeedItem Key(string entity, int number, CellCoord? cell = null) =>
        new(entity, new SessionItemFacts(new(SessionItemType.Key, 12080, 4400, 12060), 1, 0, -1, null, []) { KeyId = number }, cell);

    private static SessionSeedItem Ring(string entity, CellCoord? cell = null) => new(entity, new SessionItemFacts(RingKind, 1, 0, -1, null, []), cell);

    private static SessionMapInventorySeed Seed() => new(
        [
            new(Chest, SessionHolderKind.Container, false, false, [], ["ring-chest", "key-chest"]),
            new(Pal, SessionHolderKind.Npc, false, false, [], ["key-pal"]),
            new(Guard, SessionHolderKind.Npc, false, false, [], ["key-guard"]),
        ],
        [Key("key-1", 11, new(101, 200)), Key("key-2", 22, new(102, 200)), Key("key-3", 33, new(103, 200)), Ring("ring-ground", new(104, 200)),
            Ring("ring-chest"), Key("key-chest", 44), Key("key-pal", 55), Key("key-guard", 66)]);

    private static GameSessionOwner Hero(RuleMode mode = RuleMode.Steamwoven)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        owner.SelectRules(mode);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AttachMapInventory(Exterior, Seed()).Disposition);
        return owner;
    }

    private static void Did(InventoryMutationResult result) => Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));

    private static void PickUp(GameSessionOwner owner, params string[] items) { foreach (var item in items) Did(owner.PickUpItem(owner.Version, item, Accept)); }

    private static int[] Keys(GameSessionOwner owner, string ring) => [.. owner.QueryRingKeys(ring)];

    private static string[] Held(GameSessionOwner owner) => [.. owner.QueryPcInventory().Select(item => item.Entity)];

    private static OpenAttempt Asks(GameSessionOwner owner, int lockKey) => owner.AttemptOpen(Door, new(OpenableKind.Portal, LockRules.LockedBit, lockKey, 0), false);

    private static GameSessionOwner Reload(GameSessionOwner owner)
    {
        using (owner)
        {
            var text = GameSessionSnapshotCodec.Encode(owner.Capture());
            var restored = Restore(Decode(text));
            Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
            Assert.AreEqual(GameSessionDisposition.Changed, restored.AttachMapInventory(Exterior, Seed()).Disposition);
            return restored;
        }
    }

    [TestMethod]
    public void Before_the_first_ring_a_key_is_an_ordinary_item_with_a_place_and_a_weight()
    {
        var owner = Hero();
        try
        {
            var refused = owner.PickUpItem(owner.Version, "key-1", Heavy);
            Assert.AreEqual((GameSessionFailure.InsertRefused, (SessionInsertVerdict?)SessionInsertVerdict.TooHeavy), (refused.Failure, refused.Verdict), "the insert check is asked");
            var light = owner.QueryHeroCarry()!.Weight;
            PickUp(owner, "key-1", "key-2");
            CollectionAssert.AreEqual(new[] { "key-1", "key-2" }, Held(owner));
            Assert.IsTrue(owner.QueryHeroGrid().Items.Any(item => item.Entity == "key-1"), "it has a place of its own");
            Assert.AreEqual(light + 2, owner.QueryHeroCarry()!.Weight);
            Assert.AreEqual(0, owner.QueryHeroKeys()!.Count, "the logbook lists the ring's keys only");
            Assert.AreEqual((OpenAttempt.Opens, OpenAttempt.Locked), (Asks(owner, 22), Asks(owner, 99)));
            owner = Reload(owner);
            Assert.AreEqual((OpenAttempt.Opens, 11, light + 2), (Asks(owner, 11), owner.QueryItemWeight("key-1")!.Value.KeyId, owner.QueryHeroCarry()!.Weight));
        }
        finally { owner.Dispose(); }
    }

    [TestMethod]
    [DataRow("ring-ground")]
    [DataRow("ring-chest")]
    public void A_ring_takes_the_loose_keys_last_in_the_list_first(string ring)
    {
        using var owner = Hero();
        PickUp(owner, "key-1", "key-2", "key-3");
        var before = owner.Version.Revision;
        Did(ring == "ring-chest" ? owner.LootItem(owner.Version, Chest, ring, Accept) : owner.PickUpItem(owner.Version, ring, Accept));
        Assert.AreEqual(before + 1, owner.Version.Revision, "one revision");
        CollectionAssert.AreEqual(new[] { 33, 22, 11 }, Keys(owner, ring));
        CollectionAssert.AreEqual(new[] { ring }, Held(owner));
        CollectionAssert.AreEqual(Keys(owner, ring), owner.QueryHeroKeys()!.ToArray());
        // The next key goes to the end, and needs neither weight nor room.
        Did(owner.LootItem(owner.Version, Chest, "key-chest", Heavy));
        CollectionAssert.AreEqual(new[] { 33, 22, 11, 44 }, Keys(owner, ring));
    }

    [TestMethod]
    public void A_ring_pays_weight_and_room_also_when_the_keys_would_free_some()
    {
        using var owner = Hero();
        PickUp(owner, "key-1");
        Assert.AreEqual(SessionInsertVerdict.TooHeavy, owner.PickUpItem(owner.Version, "ring-ground", Heavy).Verdict);
        CollectionAssert.AreEqual(new[] { "key-1" }, Held(owner));
    }

    [TestMethod]
    public void A_second_ring_gives_its_keys_to_the_held_one_in_reverse_and_stays_empty()
    {
        var owner = Hero();
        try
        {
            PickUp(owner, "key-1", "key-2", "ring-ground");
            Did(owner.DropHeroItem(owner.Version, "ring-ground", new(RingKind, false, [])));
            Assert.AreEqual(0, owner.QueryHeroKeys()!.Count, "the keys went with the ring");
            Assert.AreEqual(OpenAttempt.Locked, Asks(owner, 11));
            owner = Reload(owner);
            CollectionAssert.AreEqual(new[] { 22, 11 }, Keys(owner, "ring-ground"), "it lies there with its keys");
            PickUp(owner, "key-3");
            Did(owner.LootItem(owner.Version, Chest, "ring-chest", Accept));
            Did(owner.PickUpItem(owner.Version, "ring-ground", Accept));
            CollectionAssert.AreEqual(new[] { 33, 11, 22 }, Keys(owner, "ring-chest"));
            Assert.AreEqual(0, Keys(owner, "ring-ground").Length);
            CollectionAssert.AreEquivalent(new[] { "ring-chest", "ring-ground" }, Held(owner));
            CollectionAssert.AreEqual(new[] { 33, 11, 22 }, owner.QueryHeroKeys()!.ToArray(), "the finder answers with the ring that has keys");
        }
        finally { owner.Dispose(); }
    }

    [TestMethod]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    public void A_ring_moved_in_the_bag_gives_its_keys_to_the_other_one_in_the_original_only(RuleMode mode, bool gives)
    {
        using var owner = Hero(mode);
        PickUp(owner, "key-1", "key-2", "ring-ground");
        Did(owner.LootItem(owner.Version, Chest, "ring-chest", Accept));
        var moved = owner.MoveHeroItem(owner.Version, "ring-ground", 60, new(RingKind, false, []), Accept);
        Assert.AreEqual(GameSessionDisposition.Changed, moved.Disposition);
        CollectionAssert.AreEqual(gives ? new[] { 11, 22 } : new[] { 22, 11 }, owner.QueryHeroKeys()!.ToArray());
        Assert.AreEqual(gives ? 2 : 0, Keys(owner, "ring-chest").Length);
    }

    [TestMethod]
    public void A_ring_and_a_loose_key_go_to_an_NPC_and_a_container_and_back_and_survive_a_save()
    {
        var owner = Hero();
        try
        {
            PickUp(owner, "key-1", "key-2");
            Did(owner.GiveItemToNpc(owner.Version, Guard, "key-1", Accept));
            Assert.AreEqual((OpenAttempt.Locked, 11), (Asks(owner, 11), owner.QueryHolderItems(Guard)!.Single(item => item.Entity == "key-1").Facts.KeyId));
            PickUp(owner, "ring-ground");
            // The guard's own key and the one it was given fold into the ring it gets, over the ring's own.
            Did(owner.GiveItemToNpc(owner.Version, Guard, "ring-ground", Accept));
            CollectionAssert.AreEqual(new[] { "ring-ground" }, owner.QueryHolderItems(Guard)!.Select(item => item.Entity).ToArray());
            CollectionAssert.AreEqual(new[] { 22, 11, 66 }, Keys(owner, "ring-ground"));
            owner = Reload(owner);
            CollectionAssert.AreEqual(new[] { 22, 11, 66 }, owner.QueryHolderItems(Guard)!.Single().Facts.RingKeys.ToArray());
            Did(owner.TakeItemFromNpc(owner.Version, Guard, "ring-ground", Accept));
            // A container folds nothing: its loose key lies beside the ring.
            Did(owner.GiveItemToContainer(owner.Version, Chest, "ring-ground", Accept));
            CollectionAssert.AreEquivalent(new[] { "ring-chest", "key-chest", "ring-ground" }, owner.QueryHolderItems(Chest)!.Select(item => item.Entity).ToArray());
            owner = Reload(owner);
            Assert.AreEqual((OpenAttempt.Locked, 3), (Asks(owner, 66), Keys(owner, "ring-ground").Length));
            Did(owner.LootItem(owner.Version, Chest, "ring-ground", Accept));
            Assert.AreEqual((OpenAttempt.Opens, OpenAttempt.Opens), (Asks(owner, 66), Asks(owner, 11)));
        }
        finally { owner.Dispose(); }
    }

    [TestMethod]
    public void The_open_attempt_reads_the_rings_of_a_follower_and_of_a_free_NPC()
    {
        using var owner = Hero();
        PickUp(owner, "key-1", "ring-ground");
        Did(owner.GiveItemToNpc(owner.Version, Pal, "ring-ground", Accept));
        Assert.AreEqual(OpenAttempt.Locked, Asks(owner, 11), "the NPC does not follow");
        OpenAttempt Free() => owner.AttemptOpen(Door, new(OpenableKind.Portal, LockRules.LockedBit | LockRules.AlwaysLockedBit, 11, 0), false, walker: OpenAttemptWalker.FreeNpc, walkerEntity: Pal);
        Assert.AreEqual(OpenAttempt.Opens, Free(), "its own always locked door");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Pal).Disposition);
        Assert.AreEqual((OpenAttempt.Opens, OpenAttempt.Opens), (Asks(owner, 11), Asks(owner, 55)));
        Assert.AreEqual(0, owner.QueryHeroKeys()!.Count);
    }

    [TestMethod]
    public void The_empty_ring_the_finder_answers_with_is_the_last_one()
    {
        using var owner = Hero();
        PickUp(owner, "ring-ground");
        Did(owner.LootItem(owner.Version, Chest, "ring-chest", Accept));
        PickUp(owner, "key-1");
        Assert.AreEqual((0, 1), (Keys(owner, "ring-ground").Length, Keys(owner, "ring-chest").Length));
    }

    [TestMethod]
    public void A_destroyed_ring_is_gone_with_its_keys()
    {
        using var owner = Hero();
        PickUp(owner, "key-1", "ring-ground");
        owner.DestroyObject("ring-ground");
        Assert.AreEqual((0, 0, OpenAttempt.Locked), (Held(owner).Length, owner.QueryHeroKeys()!.Count, Asks(owner, 11)));
        Assert.AreEqual(0, owner.Capture().Inventory.KeyRings.Count);
    }

    [TestMethod]
    public void A_stolen_key_goes_onto_the_thiefs_ring_and_a_stolen_ring_brings_its_keys()
    {
        var stats = HeroStateTests.Defaults(); stats[2] = 20;
        var basic = new int[12]; basic[(int)Skill.PickPocket] = 20 | (int)SkillTraining.Master << 6;
        var thief = HeroStateTests.HalfElf(stats) with { Advancement = SessionHeroAdvancement.None with { BasicSkills = [.. basic] } };
        using var owner = GameSessionOwner.Create(Descriptor() with { Hero = thief }).Owner!;
        owner.AttachMapInventory(Exterior, Seed());
        void Steal(string npc, string item)
        {
            for (var tries = 0; tries < 40; tries++)
            {
                var result = owner.PickPocket(owner.Version, new(npc), PickPocketDirection.Steal, item, default, Accept);
                Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
                if (result.Moved == 1) return;
            }
            Assert.Fail("no theft succeeded");
        }
        PickUp(owner, "ring-ground");
        Did(owner.GiveItemToNpc(owner.Version, Pal, "ring-ground", Accept));
        Steal(Guard, "key-guard");
        Assert.AreEqual((1, 0), (Held(owner).Length, owner.QueryHeroKeys()!.Count), "loose without a ring");
        Steal(Pal, "ring-ground");
        CollectionAssert.AreEqual(new[] { "ring-ground" }, Held(owner));
        CollectionAssert.AreEqual(new[] { 55, 66 }, owner.QueryHeroKeys()!.ToArray(), "the loose key folds into the stolen ring");
        Did(owner.GiveItemToNpc(owner.Version, Pal, "ring-ground", Accept));
        Did(owner.LootItem(owner.Version, Chest, "ring-chest", Accept));
        PickUp(owner, "key-3");
        Did(owner.LootItem(owner.Version, Chest, "key-chest", Accept));
        CollectionAssert.AreEqual(new[] { 33, 44 }, owner.QueryHeroKeys()!.ToArray());
    }

    [TestMethod]
    public void A_loose_key_an_NPC_gets_keeps_its_place_in_the_list()
    {
        using var owner = Hero();
        PickUp(owner, "key-1", "key-2");
        Did(owner.GiveItemToNpc(owner.Version, Guard, "key-1", Accept));
        Did(owner.GiveItemToNpc(owner.Version, Guard, "key-2", Accept));
        int Place(string item) => owner.QueryHolderItems(Guard)!.Single(held => held.Entity == item).Facts.InventoryLocation;
        var second = Place("key-2");
        Assert.IsTrue(Place("key-1") >= 0 && second >= 0 && second != Place("key-1"));
        Did(owner.TakeItemFromNpc(owner.Version, Guard, "key-1", Accept));
        Assert.AreEqual(second, Place("key-2"));
    }

    [TestMethod]
    public void A_ring_put_back_on_the_ground_keeps_its_keys_through_a_save()
    {
        var owner = Hero();
        try
        {
            PickUp(owner, "key-1", "key-2", "ring-ground");
            Did(owner.DropHeroItem(owner.Version, "ring-ground", new SessionGridMoveItem(RingKind, false, [])));
            Assert.AreEqual((0, OpenAttempt.Locked), (owner.QueryHeroKeys()!.Count, Asks(owner, 11)));
            owner = Reload(owner);
            var piled = owner.QueryJunkPiles().FirstOrDefault(pile => pile.Items.Any(item => item.Entity == "ring-ground"));
            Did(piled is null ? owner.PickUpItem(owner.Version, "ring-ground", Accept) : owner.LootItem(owner.Version, piled.Entity, "ring-ground", Accept));
            CollectionAssert.AreEqual(new[] { 22, 11 }, owner.QueryHeroKeys()!.ToArray());
        }
        finally { owner.Dispose(); }
    }

    [TestMethod]
    public void An_older_save_keeps_its_keys_beside_a_ring_that_lies_elsewhere()
    {
        using var before = Hero();
        before.DestroyObject("key-guard");
        PickUp(before, "ring-ground");
        Did(before.GiveItemToNpc(before.Version, Guard, "ring-ground", Accept));
        var text = GameSessionSnapshotCodec.Encode(before.Capture()).BeforeKeyRings().Replace("\"heroKeys\":[]", "\"heroKeys\":[7,8]", StringComparison.Ordinal);
        using var older = Restore(Decode(text));
        Assert.AreEqual(GameSessionDisposition.Changed, older.AttachMapInventory(Exterior, Seed()).Disposition);
        CollectionAssert.AreEqual(new[] { 7, 8 }, older.QueryHeroKeys()!.ToArray());
        Assert.IsTrue(older.QueryHolderItems(Guard)!.Any(item => item.Entity == "ring-ground"));
        // The guard's ring is empty, so it takes nothing from the hero's when the hero gets it back.
        Did(older.TakeItemFromNpc(older.Version, Guard, "ring-ground", Accept));
        CollectionAssert.AreEqual(new[] { 7, 8 }, older.QueryHeroKeys()!.ToArray());
        Assert.AreEqual(0, Keys(older, "ring-ground").Length);
    }

    [TestMethod]
    [DataRow(Guard, SessionCreatePlace.NpcList, new[] { 66 })]
    [DataRow(Chest, SessionCreatePlace.ContainerList, new int[0])]
    public void A_ring_made_in_a_list_takes_the_keys_of_a_critter_and_not_those_of_a_container(string holder, SessionCreatePlace place, int[] keys)
    {
        using var owner = Hero();
        var ring = owner.NextObjectEntity(SessionObjectOrigin.Made)!;
        owner.CreateMadeItem(new(ring, RingKind, place, new SessionItemWeight(1, 0, 0), 0, holder));
        CollectionAssert.AreEqual(keys, Keys(owner, ring));
        Assert.AreEqual(keys.Length == 0, owner.QueryHolderItems(holder)!.Any(item => item.Facts.Kind.Type == SessionItemType.Key));
    }

    [TestMethod]
    public void A_made_ring_takes_no_key_when_the_list_of_destroyed_things_is_full()
    {
        using var owner = GameSessionOwner.Create(Descriptor(new(maxDurabilityRecords: 1)) with { Hero = HeroStateTests.HalfElf() }).Owner!;
        owner.AttachMapInventory(Exterior, Seed());
        PickUp(owner, "key-1", "key-2");
        var ring = GiveRing(owner);
        Assert.AreEqual((0, 3), (Keys(owner, ring).Length, owner.QueryHeroGrid().Items.Count(item => item.Entity != SessionHeroGrid.GoldEntity)));
    }
}
