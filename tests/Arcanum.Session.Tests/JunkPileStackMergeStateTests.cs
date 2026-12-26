using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// Gold and ammunition that fall on a tile where other items lie join the stack of their prototype in the junk pile (0x466EF0 → 0x466640, ledger JP8, R5774-1).
// The half-elf hero holds 385 coins and 30 bullets (made:2); the map has two loose stacks of coins, a stack of bullets and an apple. Entities and numbers are invented.
[TestClass]
public sealed class JunkPileStackMergeStateTests
{
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9076, 3200, 33200);
    private static readonly SessionItemKind Bullets = new(SessionItemType.Ammo, 7059, 3301, 33301);
    private static readonly SessionItemKind Arrows = new(SessionItemType.Ammo, 7058, 3300, 33300);
    private static readonly CellCoord Coins = new(90, 200), Shells = new(91, 200);

    private static SessionItemFacts Stack(SessionItemKind kind, int units, int? ammoType = null) =>
        InventoryStateTests.Facts(kind.Type, kind.Prototype) with { Kind = kind, Quantity = units, AmmoType = ammoType };

    private static SessionMapInventorySeed Seed(int first = 40, int second = 5) => new([new SessionSeedHolder("virgil", SessionHolderKind.Npc, false, false, [], [])],
    [
        new SessionSeedItem("coins-a", Stack(GoldPile, first), Coins), new SessionSeedItem("coins-b", Stack(GoldPile, second), Coins),
        new SessionSeedItem("shells", Stack(Bullets, 12, 1), Shells),
        new SessionSeedItem("apple", InventoryStateTests.Facts(SessionItemType.Food, 3600), new(95, 200)),
    ]);

    private static GameSessionOwner Hero(RuleMode rules = RuleMode.Steamwoven, SessionMapInventorySeed? seed = null, GameSessionLimits? limits = null)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf(), limits);
        owner.SelectRules(rules);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, seed ?? Seed()).Failure);
        var npcStack = owner.AddItemToNpc(owner.Version, "virgil", Bullets, Accept, (1, 30)).Item!;
        Assert.AreEqual("made:2", owner.TakeAmmoFromNpc(owner.Version, "virgil", npcStack, 30, Bullets, Accept).Item);
        return owner;
    }

    private static (string Entity, int? Units)[] Listed(GameSessionOwner owner) =>
        owner.QueryMapInventory(Exterior)!.JunkPiles.Single().Items.Select(item => (item.Entity, item.Facts.Quantity)).ToArray();

    private static void Advance(GameSessionOwner owner, long ms) => Assert.AreEqual(ClockMutationDisposition.Changed,
        owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, ms, ClockAdvanceReason.OrdinaryAdvance).Disposition);

    private static void DropGold(GameSessionOwner owner, int count) => Assert.AreEqual(GameSessionDisposition.Changed, owner.DropHeroGold(owner.Version, count, GoldPile).Disposition);

    private static void DropBullets(GameSessionOwner owner, int count) => Assert.AreEqual(GameSessionDisposition.Changed, owner.DropHeroAmmo(owner.Version, "made:2", count, Bullets).Disposition);

    private static void GoTo(GameSessionOwner owner, CellCoord cell) =>
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, Start with { Cell = cell }, []).Disposition);

    [TestMethod]
    public void Coins_and_bullets_dropped_again_on_the_tile_join_the_stacks_that_lie_there()
    {
        using var owner = Hero();
        DropGold(owner, 50);
        var revision = owner.Version.Revision;
        DropGold(owner, 70);
        Assert.AreEqual(revision + 1, owner.Version.Revision, "one revision for the drop and its merge");
        CollectionAssert.AreEqual(new[] { ("made:3", (int?)120) }, Listed(owner), "a pile of one stack, which stands (nothing left it)");
        Assert.IsTrue(owner.IsItemDestroyed("made:4"));
        DropBullets(owner, 10);
        DropBullets(owner, 4);
        DropGold(owner, 1);
        CollectionAssert.AreEqual(new[] { ("made:3", (int?)121), ("made:5", 14) }, Listed(owner));
        Assert.AreEqual((264, 16), (owner.QueryGold(), owner.QueryAmmo("made:2")!.Value.Units), "nothing is lost or doubled");
        CollectionAssert.AreEquivalent(new[] { "made:3", "made:5" }, owner.QueryPlacedItems().Select(item => item.Entity).ToArray());
        CollectionAssert.AreEquivalent(new[] { "made:3", "made:5" }, owner.QueryItemDecays().Select(decay => decay.Entity).ToArray(), "a merged stack has no decay event of its own");
    }

    [TestMethod]
    public void A_merged_stack_is_taken_whole_or_in_part_and_the_closed_pile_drops_it_again()
    {
        using var owner = Hero();
        DropGold(owner, 50);
        DropGold(owner, 70);
        var pile = owner.QueryJunkPiles().Single().Entity;
        Assert.AreEqual(GameSessionFailure.None, owner.TakeGoldFromJunkPile(owner.Version, pile, "made:3", 20).Failure);
        CollectionAssert.AreEqual(new[] { ("made:3", (int?)100) }, Listed(owner));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.CloseJunkPile(owner.Version, pile).Disposition, "a pile of one item dissolves on the close (JP5)");
        Assert.AreEqual(100, owner.QueryMapInventory(Exterior)!.Ground.Single(lying => lying.Item.Entity == "made:3").Item.Facts.Quantity);
        Assert.AreEqual(GameSessionFailure.None, owner.PickUpItem(owner.Version, "made:3", Accept).Failure);
        Assert.AreEqual(385, owner.QueryGold(), "the whole amount comes back");
        Assert.AreEqual(0, owner.QueryItemDecays().Count);
    }

    [TestMethod]
    public void A_merged_stack_survives_a_save_and_grows_after_the_load()
    {
        using var owner = Hero();
        DropGold(owner, 50);
        DropGold(owner, 70);
        DropBullets(owner, 10);
        DropBullets(owner, 4);
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        using var restored = Restore(Decode(text), RestoreOptions());
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed()).Failure);
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
        DropGold(restored, 5);
        DropBullets(restored, 1);
        CollectionAssert.AreEqual(new[] { ("made:3", (int?)125), ("made:5", 15) }, Listed(restored));
    }

    [TestMethod]
    public void Loose_stacks_of_the_map_merge_as_the_new_pile_takes_them_and_the_grown_one_is_saved()
    {
        using var owner = Hero();
        GoTo(owner, Coins);
        DropGold(owner, 100);
        CollectionAssert.AreEqual(new[] { ("coins-a", (int?)145) }, Listed(owner), "the first loose stack takes the second one, then the dropped coins");
        Assert.IsTrue(owner.IsItemDestroyed("coins-b"));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())), RestoreOptions());
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed()).Failure);
        CollectionAssert.AreEqual(new[] { ("coins-a", (int?)145) }, Listed(restored));
        GoTo(restored, Shells);
        DropBullets(restored, 8);
        Assert.AreEqual(20, restored.QueryAmmo("shells")!.Value.Units);
    }

    [TestMethod]
    public void Another_prototype_and_a_sum_past_the_number_range_stay_stacks_of_their_own()
    {
        using var owner = Hero(seed: Seed(first: int.MaxValue - 10, second: 5));
        var arrows = owner.AddItemToNpc(owner.Version, "virgil", Arrows, Accept, (0, 9)).Item!;
        var mine = owner.TakeAmmoFromNpc(owner.Version, "virgil", arrows, 9, Arrows, Accept).Item!;
        GoTo(owner, Coins);
        DropGold(owner, 6);
        var own = owner.QueryPlacedItems().Single().Entity;
        CollectionAssert.AreEqual(new[] { ("coins-a", (int?)(int.MaxValue - 5)), (own, 6) }, Listed(owner), "a full stack takes no more: the original's sum would turn negative");
        DropGold(owner, 5);
        CollectionAssert.AreEqual(new[] { ("coins-a", (int?)int.MaxValue), (own, 6) }, Listed(owner), "the first stack with room takes them");
        DropGold(owner, 1);
        Assert.AreEqual((own, (int?)7), Listed(owner)[1]);
        DropBullets(owner, 10);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DropHeroAmmo(owner.Version, mine, 9, Arrows).Disposition);
        CollectionAssert.AreEqual(new int?[] { int.MaxValue, 7, 10, 9 }, Listed(owner).Select(entry => entry.Units).ToArray(), "bullets and arrows are two kinds");
    }

    [TestMethod]
    public void A_store_with_no_room_for_the_destroyed_stack_keeps_both()
    {
        using var owner = Hero(limits: new GameSessionLimits(maxDurabilityRecords: 1));
        DropGold(owner, 50);
        DropGold(owner, 70);
        CollectionAssert.AreEqual(new[] { 50, 70 }, Listed(owner).Select(entry => entry.Units!.Value).ToArray(), "no coin is lost at the project's bound");
        using var roomy = Hero(limits: new GameSessionLimits(maxDurabilityRecords: 8));
        DropGold(roomy, 50);
        DropGold(roomy, 70);
        Assert.AreEqual(120, Listed(roomy).Single().Units);
        for (var i = 0; i < 8; i++) DropGold(roomy, 1);
        var records = roomy.Capture().Durability.Items.Count + roomy.Capture().Durability.Destroyed.Count;
        Assert.IsTrue(records <= 6 && Listed(roomy).Length > 1, $"the last quarter of the store is left to the caller of a drop ({records} records)");
        Assert.AreEqual(128, Listed(roomy).Sum(entry => entry.Units!.Value));
    }

    [TestMethod]
    public void A_stack_that_never_decays_makes_the_stack_it_joins_stay_in_Steamwoven()
    {
        foreach (var rules in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            var lasting = new SessionSeedItem("lasting", Stack(GoldPile, 9) with { NoDecay = true }, null);
            var seed = new SessionMapInventorySeed([new SessionSeedHolder("virgil", SessionHolderKind.Npc, false, false, [], []), new SessionSeedHolder("chest", SessionHolderKind.Container, false, false, [], ["lasting"])],
                [lasting]);
            using var owner = Hero(rules, seed);
            DropGold(owner, 50);
            DropGold(owner, 70);
            Assert.AreEqual(1, owner.QueryItemDecays().Count);
            // As a spill of the chest drops it: the placement alone, on the stack's cell.
            owner.SettleDrop("lasting", Exterior, Start.Cell);
            Assert.AreEqual(129, Listed(owner).Single().Units);
            Assert.AreEqual(rules == RuleMode.Original ? 1 : 0, owner.QueryItemDecays().Count, rules.ToString());
        }
    }

    [TestMethod]
    public void Original_keeps_the_old_stacks_time_and_Steamwoven_gives_the_grown_stack_the_drops_two_days()
    {
        foreach (var rules in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            using var owner = Hero(rules);
            DropGold(owner, 50);
            var first = owner.QueryItemDecays().Single().DeadlineMs;
            Advance(owner, 60_000);
            DropGold(owner, 70);
            Assert.AreEqual(("made:3", rules == RuleMode.Original ? first : first + 60_000),
                owner.QueryItemDecays().Select(decay => (decay.Entity, decay.DeadlineMs)).Single(), rules.ToString());
            // A stack of the map's data has no decay event: what joins it does not decay either.
            GoTo(owner, Shells);
            DropBullets(owner, 3);
            Assert.AreEqual("made:3", owner.QueryItemDecays().Single().Entity, rules.ToString());
        }
    }
}
