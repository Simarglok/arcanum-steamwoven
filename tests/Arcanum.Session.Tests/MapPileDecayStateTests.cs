using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// What the hero gives to a junk pile of the map's data decays there two days on (0x461CA0 → 0x468110, 0x468090; ledger ID2, ID4, R5773-3), as in a pile the session made. The half-elf hero holds 385 coins,
// 30 bullets (made:2) and three kit items. Entities and numbers are invented.
[TestClass]
public sealed class MapPileDecayStateTests
{
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9056, 3200, 33200);
    private static readonly SessionItemKind Bullets = new(SessionItemType.Ammo, 7059, 3301, 33301);

    private sealed class World(bool shows = false) : ISessionLootWindowWorld
    {
        public bool LootWindowShowsContainer => shows;
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
    }

    private static SessionMapInventorySeed Seed(bool window = false, bool pile = true) => new(
        [
            new("virgil", SessionHolderKind.Npc, false, false, [], []), new("chest", SessionHolderKind.Container, false, false, [], []),
            .. pile ? [new SessionSeedHolder("pile", SessionHolderKind.Container, false, false, [], ["cup", "knife"]) { JunkPile = true }] : Array.Empty<SessionSeedHolder>(),
        ],
        pile ? [new("cup", InventoryStateTests.Facts(SessionItemType.Generic, 5650), null), new("knife", InventoryStateTests.Facts(SessionItemType.Generic, 5651) with { NoDecay = true }, null)] : []) { Window = window };

    private static GameSessionOwner Hero(RuleMode rules = RuleMode.Steamwoven)
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        owner.SelectRules(rules);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        var npcStack = owner.AddItemToNpc(owner.Version, "virgil", Bullets, Accept, (1, 30)).Item!;
        Assert.AreEqual("made:2", owner.TakeAmmoFromNpc(owner.Version, "virgil", npcStack, 30, Bullets, Accept).Item);
        return owner;
    }

    private static InventoryMutationResult Changed(InventoryMutationResult result)
    {
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        return result;
    }

    private static void Give(GameSessionOwner owner, string holder, string item) => Changed(owner.GiveItemToContainer(owner.Version, holder, item, Accept));

    private static string Holds(GameSessionOwner owner, string holder) => string.Join(" ", owner.QueryHolderItems(holder)!.Select(item => item.Entity));

    private static long InTwoDays(GameSessionOwner owner) => owner.QueryClockSnapshot().GameTimestampMs + ItemDecayRules.DelayMs;

    private static void Advance(GameSessionOwner owner, long ms) => Assert.AreEqual(ClockMutationDisposition.Changed,
        owner.AdvanceGameTime(owner.QueryClockSnapshot().Token, ms, ClockAdvanceReason.OrdinaryAdvance).Disposition);

    private static ItemDecayStep Fired(GameSessionOwner owner, bool shows = false) => owner.ProcessEvents(new World(shows)).Decays.Single().Step;

    [TestMethod]
    public void An_item_given_to_the_pile_decays_two_days_on_and_leaves_the_rest()
    {
        foreach (var rules in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            using var owner = Hero(rules);
            var revision = owner.Version.Revision;
            Give(owner, "pile", "kit:1");
            Assert.AreEqual(revision + 1, owner.Version.Revision, "one revision");
            Assert.AreEqual(("kit:1", Exterior, InTwoDays(owner)), owner.QueryItemDecays().Single(), rules.ToString());
            Advance(owner, ItemDecayRules.DelayMs - 1);
            Assert.AreEqual(0, owner.ProcessEvents(new World()).Decays.Count, "not a millisecond early");
            Advance(owner, 1);
            Assert.AreEqual(ItemDecayStep.Destroy, Fired(owner));
            Assert.IsTrue(owner.IsItemDestroyed("kit:1"));
            Assert.AreEqual("cup knife", Holds(owner, "pile"), "what the map's data put there has no event");
        }
    }

    [TestMethod]
    public void A_taken_item_loses_the_event_and_a_second_give_starts_the_two_days_again()
    {
        using var owner = Hero();
        Give(owner, "pile", "kit:1");
        Advance(owner, 1000);
        Changed(owner.LootItem(owner.Version, "pile", "kit:1", Accept));
        Assert.AreEqual(0, owner.QueryItemDecays().Count);
        Give(owner, "pile", "kit:1");
        Assert.AreEqual(InTwoDays(owner), owner.QueryItemDecays().Single().DeadlineMs);
    }

    [TestMethod]
    public void The_pile_s_own_item_taken_and_put_back_decays_unless_it_carries_the_flag()
    {
        using var owner = Hero();
        foreach (var item in new[] { "cup", "knife" })
        {
            Changed(owner.LootItem(owner.Version, "pile", item, Accept));
            Give(owner, "pile", item);
        }
        Assert.AreEqual("cup", owner.QueryItemDecays().Single().Entity);
        Advance(owner, ItemDecayRules.DelayMs);
        Assert.AreEqual(ItemDecayStep.Destroy, Fired(owner));
        Assert.AreEqual("knife", Holds(owner, "pile"));
    }

    [TestMethod]
    public void A_chest_and_a_body_schedule_nothing()
    {
        using var owner = Hero();
        Give(owner, "chest", "kit:1");
        Changed(owner.GiveGoldToNpc(owner.Version, "chest", 10, GoldPile, Accept));
        Changed(owner.GiveAmmoToNpc(owner.Version, "chest", "made:2", 10, Bullets, Accept));
        Changed(owner.GiveItemToNpc(owner.Version, "virgil", "kit:2", Accept));
        Assert.AreEqual(0, owner.QueryItemDecays().Count);
    }

    [TestMethod]
    public void What_a_script_moves_from_a_critter_into_the_pile_decays_and_loses_the_event_on_the_way_out()
    {
        using var owner = Hero();
        var kind = new SessionItemKind(SessionItemType.Generic, 5650, 3400, 33400);
        var item = Changed(owner.AddItemToNpc(owner.Version, "virgil", kind, Accept)).Item!;
        Changed(owner.TransferNamedItem(owner.Version, "virgil", "pile", kind.Name, Accept));
        Assert.AreEqual((item, Exterior, InTwoDays(owner)), owner.QueryItemDecays().Single());
        Changed(owner.TransferNamedItem(owner.Version, "pile", null, kind.Name, Accept));
        Assert.AreEqual(0, owner.QueryItemDecays().Count);
    }

    [TestMethod]
    public void An_open_loot_window_holds_the_decay_a_minute()
    {
        using var owner = Hero();
        Give(owner, "pile", "kit:1");
        Advance(owner, ItemDecayRules.DelayMs);
        Assert.AreEqual(ItemDecayStep.Retry, Fired(owner, shows: true));
        Assert.IsFalse(owner.IsItemDestroyed("kit:1"));
        Advance(owner, ItemDecayRules.RetryDelayMs);
        Assert.AreEqual(ItemDecayStep.Destroy, Fired(owner));
    }

    [TestMethod]
    public void Coins_and_ammunition_decay_in_Steamwoven_and_stay_in_Original()
    {
        foreach (var rules in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            using var owner = Hero(rules);
            var coins = Changed(owner.GiveGoldToNpc(owner.Version, "pile", 10, GoldPile, Accept)).Item!;
            var shells = Changed(owner.GiveAmmoToNpc(owner.Version, "pile", "made:2", 10, Bullets, Accept)).Item!;
            var first = InTwoDays(owner);
            Assert.AreEqual(rules == RuleMode.Original ? "" : $"{coins}@{first} {shells}@{first}", Decays(owner), rules.ToString());
            Advance(owner, 1000);
            Changed(owner.GiveGoldToNpc(owner.Version, "pile", 10, GoldPile, Accept));
            Changed(owner.GiveAmmoToNpc(owner.Version, "pile", "made:2", 10, Bullets, Accept));
            Assert.AreEqual(rules == RuleMode.Original ? "" : $"{coins}@{first + 1000} {shells}@{first + 1000}", Decays(owner), $"{rules}: a stack that grew takes the later time");
        }
        static string Decays(GameSessionOwner owner) => string.Join(" ", owner.QueryItemDecays().Select(decay => $"{decay.Entity}@{decay.DeadlineMs}"));
    }

    [TestMethod]
    public void A_saved_game_keeps_the_event_for_the_decay_and_for_the_take()
    {
        using var owner = Hero();
        Give(owner, "pile", "kit:1");
        Give(owner, "pile", "kit:2");
        Give(owner, "chest", "kit:3");
        Advance(owner, 1000);
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        using var restored = Restore(Decode(text));
        CollectionAssert.AreEqual(owner.QueryItemDecays().ToArray(), restored.QueryItemDecays().ToArray());
        Assert.AreEqual(2, restored.QueryItemDecays().Count, "the chest's item has none");
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed()).Failure);
        Changed(restored.LootItem(restored.Version, "pile", "kit:2", Accept));
        Assert.AreEqual("kit:1", restored.QueryItemDecays().Single().Entity, "the take after the load ends the event");
        Advance(restored, ItemDecayRules.DelayMs - 1000);
        Assert.AreEqual(ItemDecayStep.Destroy, Fired(restored));
        Assert.AreEqual("cup knife", Holds(restored, "pile"));
        Assert.AreEqual("kit:3", Holds(restored, "chest"));
    }

    [TestMethod]
    public void A_decay_due_before_the_pile_is_known_again_waits_for_it()
    {
        using var owner = Hero();
        Give(owner, "pile", "kit:1");
        Advance(owner, ItemDecayRules.DelayMs);
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        var early = restored.ProcessEvents(new World()).Decays.Single();
        Assert.IsTrue(early.Postponed, "no inventory of the map is attached");
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed(window: true, pile: false)).Failure);
        Advance(restored, ItemDecayRules.RetryDelayMs);
        Assert.IsTrue(restored.ProcessEvents(new World()).Decays.Single().Postponed, "a window of the map without the pile");
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed()).Failure);
        Advance(restored, ItemDecayRules.RetryDelayMs);
        Assert.AreEqual(ItemDecayStep.Destroy, Fired(restored));
        Assert.IsTrue(restored.IsItemDestroyed("kit:1"));
    }
}
