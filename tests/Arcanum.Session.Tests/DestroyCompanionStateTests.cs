using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>ARC-SCRIPT-4119 (ledger CC1–CC4; 0x43CCA0 → 0x45E180, 0x4639E0): the script destroy of the hero's companion, on its own map or carried from the map that keeps its record. Invented numbers only.</summary>
[TestClass]
public sealed class DestroyCompanionStateTests
{
    private const string Npc = "npc-1";
    private static readonly CellCoord Spot = new(101, 202);
    private static readonly SessionMapId Home = new(7);

    private static SessionMapInventorySeed Seed(SessionItemType relic = SessionItemType.Food)
    {
        var facts = InventoryStateTests.Facts(SessionItemType.Food, 3600);
        var invulnerable = InventoryStateTests.Facts(relic, 3601, quantity: relic == SessionItemType.Gold ? 5 : null) with { Invulnerable = true };
        return new([new SessionSeedHolder(Npc, SessionHolderKind.Npc, false, false, [], ["bread", "relic"])],
            [new SessionSeedItem("bread", facts, null), new SessionSeedItem("relic", invulnerable, null)]);
    }

    private static GameSessionOwner Companion(SessionMapId map, SessionMapInventorySeed? seed = null)
    {
        var owner = CreateWith(HalfElf());
        if (seed is not null) Assert.AreEqual(GameSessionDisposition.Changed, owner.AttachMapInventory(map, seed).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, Npc).Disposition);
        return owner;
    }

    [TestMethod]
    public void The_destroy_of_a_follower_or_a_waiting_companion_takes_it_out_of_the_party()
    {
        foreach (var waits in new[] { false, true })
        {
            using var owner = Companion(Exterior, Seed());
            if (waits) Assert.AreEqual(GameSessionDisposition.Changed, owner.WaitParty(owner.Version, Npc).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyMapNpc(owner.Version, Exterior, Npc, Spot).Disposition);
            var after = owner.QueryCompanion(Npc);
            Assert.AreEqual((CompanionStanding.Free, false, false, false), (after.Standing, after.LedByPc, after.WaitBit, after.Jilted));
            Assert.AreEqual(0, owner.QueryFollowers(SessionEventKinds.PlayerEntity).Count);
            Assert.AreEqual(1L, owner.QueryMapChange(Exterior, MapChangeKey.ForEntity(Npc, GameSessionOwner.ObjectDestroyedProperty)));
        }
    }

    [TestMethod]
    public void A_carried_companion_is_destroyed_on_the_map_of_its_record_and_its_invulnerable_item_lies_on_the_map_it_stands_on()
    {
        using var owner = Companion(Home, Seed());
        Assert.IsNull(owner.DestroyMapNpcRefusal(Home, Npc, Spot, dropMap: Exterior));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyMapNpc(owner.Version, Home, Npc, Spot, dropMap: Exterior).Disposition);
        Assert.AreEqual(1L, owner.QueryMapChange(Home, MapChangeKey.ForEntity(Npc, GameSessionOwner.ObjectDestroyedProperty)));
        Assert.IsNull(owner.QueryMapChange(Exterior, MapChangeKey.ForEntity(Npc, GameSessionOwner.ObjectDestroyedProperty)));
        Assert.IsNull(owner.QueryMapChange(Home, MapChangeKey.ForEntity("relic", GameSessionOwner.ItemDroppedProperty)), "it does not lie on the home map");
        var lying = owner.QueryPlacedItems().Single();
        Assert.AreEqual(("relic", SessionPlacedSource.Pc, (SessionMapId?)Home, Exterior, Spot), (lying.Entity, lying.Source, lying.Origin, lying.Map, lying.Cell));
        CollectionAssert.AreEqual(new[] { "bread" }, owner.QueryHolderItems(Npc)!.Select(item => item.Entity).ToArray(), "the other item stays in the destroyed list");
        CollectionAssert.AreEqual(new[] { ("relic", Exterior) }, owner.QueryItemDecays().Select(decay => (decay.Entity, decay.Map)).ToArray());
        Assert.AreEqual(CompanionStanding.Free, owner.QueryCompanion(Npc).Standing);

        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        using var restored = Restore(GameSessionSnapshotCodec.TryDecode(text).Snapshot!);
        Assert.AreEqual(GameSessionDisposition.Changed, restored.AttachMapInventory(Home, Seed()).Disposition, "the home seed still agrees with the save");
        Assert.AreEqual(lying, restored.QueryPlacedItems().Single());
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
    }

    [TestMethod]
    public void What_the_hero_gave_a_companion_drops_with_its_destroy_where_the_attached_window_lists_no_holder_of_it()
    {
        var gift = InventoryStateTests.Facts(SessionItemType.Food, 3601) with { Invulnerable = true };
        var first = new SessionMapInventorySeed([new SessionSeedHolder(Npc, SessionHolderKind.Npc, false, false, [], [])], [new SessionSeedItem("gift", gift, new CellCoord(100, 200))]) { Window = true };
        using var owner = Companion(Exterior, first);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PickUpItem(owner.Version, "gift", _ => SessionInsertVerdict.Accepted).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GiveItemToNpc(owner.Version, Npc, "gift", _ => SessionInsertVerdict.Accepted).Disposition);
        // The next window of the same map number does not list the companion.
        Assert.AreNotEqual(GameSessionDisposition.Rejected, owner.AttachMapInventory(Exterior, new([], []) { Window = true }).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.DestroyMapNpc(owner.Version, Exterior, Npc, Spot).Disposition);
        var lying = owner.QueryPlacedItems().Single();
        Assert.AreEqual(("gift", Exterior, Spot), (lying.Entity, lying.Map, lying.Cell));
    }

    [TestMethod]
    public void A_carried_destroy_the_session_cannot_lay_down_is_refused_whole()
    {
        foreach (var (seed, failure) in new (SessionMapInventorySeed?, GameSessionFailure)[]
                     { (null, GameSessionFailure.InventoryUnavailable), (Seed(SessionItemType.Gold), GameSessionFailure.ItemTypeUnsupported) })
        {
            using var owner = Companion(Home, seed);
            var before = owner.Version;
            Assert.AreEqual(failure, owner.DestroyMapNpcRefusal(Home, Npc, Spot, dropMap: Exterior));
            Assert.AreEqual(failure, owner.DestroyMapNpc(before, Home, Npc, Spot, dropMap: Exterior).Failure);
            Assert.AreEqual((before, CompanionStanding.Following), (owner.Version, owner.QueryCompanion(Npc).Standing));
        }
    }
}
