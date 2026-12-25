using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.NpcThrowStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// ARC-MAGIC-5723 (0x466E00 → 0x467860, 0x4B3C00, 0x4B2690; ledger TW1, TW3, TW6): an NPC throws what it holds now, whatever brought it there: an item the hero handed it, one it picked up from the ground, one the session made for it and its own
/// thrown one it took up again. The item leaves the list once, lies hidden on the thrower's cell while it flies and lies where it lands. The thrower and its values are NpcThrowStateTests'; the items are invented.
/// </summary>
[TestClass]
public sealed class NpcThrowHeldItem5723Tests
{
    private const string Handed = "handed", Picked = "picked", Made = "made", Own = "own", Carried = "carried", Kit = "kit";
    private static readonly SessionMapId Home = new(80);
    private static readonly CellCoord Tile = new(98, 203);

    private static SessionInsertVerdict Accept(SessionInventoryItem item) => SessionInsertVerdict.Accepted;

    private static SessionItemFacts Facts(bool grenade, params int[] scripts) => InventoryStateTests.Facts(grenade ? SessionItemType.Generic : SessionItemType.Weapon, grenade ? 5640 : 2001, location: -1, scripts: scripts) with { Weight = 15 };

    // The thrower on the exterior; the item lies loose there, or is its own, or (carried) its own of the home map the companion came from.
    private static SessionMapInventorySeed Seed(string route, bool grenade, params int[] scripts)
    {
        var owns = route is Own or Carried;
        return new([new(Thrower, SessionHolderKind.Npc, false, false, [], owns ? ["thing"] : []), new(Other, SessionHolderKind.Npc, false, false, [], [])],
            [new("thing", Facts(grenade, scripts), owns ? null : new CellCoord(101, 200))]);
    }

    private static void Attach(GameSessionOwner owner, string route, bool grenade, params int[] scripts) =>
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(route == Carried ? Home : Exterior, Seed(route, grenade, scripts)).Failure);

    private static void Done(InventoryMutationResult result) => Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));

    // A session whose thrower holds the item by the route, and the item's entity.
    private static (GameSessionOwner Owner, string Item) Holding(string route, bool grenade, GameSessionLimits? limits = null)
    {
        var hero = HeroStateTests.HalfElf();
        var owner = GameSessionOwner.Create(Descriptor(limits) with { Hero = route == Kit ? hero with { Kit = [new(Facts(grenade).Kind)] } : hero }).Owner!;
        Attach(owner, route, grenade);
        var item = "thing";
        switch (route)
        {
            case Handed:
                Done(owner.PickUpItem(owner.Version, item, Accept));
                Done(owner.GiveItemToNpc(owner.Version, Thrower, item, Accept));
                break;
            case Kit:
                item = owner.QueryHeroKit().Single().Entity;
                Done(owner.GiveItemToNpc(owner.Version, Thrower, item, Accept));
                break;
            case Picked:
                Done(owner.PickUpItemByNpc(owner.Version, Thrower, item, Accept));
                break;
            case Made:
                var added = owner.AddItemToNpc(owner.Version, Thrower, Facts(grenade).Kind, Accept);
                Done(added);
                item = added.Item!;
                break;
        }
        Assert.IsTrue(Holds(owner, item), $"{route}: the thrower holds it");
        return (owner, item);
    }

    private static bool Holds(GameSessionOwner owner, string item) => owner.QueryHolderItems(Thrower)?.Any(held => held.Entity == item) == true;

    private static int Listed(GameSessionOwner owner, string item) => owner.QueryMapInventory(Exterior) is { } view
        ? view.Ground.Count(ground => ground.Item.Entity == item) + view.Holders.Sum(holder => holder.Items.Count(held => held.Entity == item)) + owner.QueryPcInventory().Count(held => held.Entity == item)
        : (owner.QueryPlacedItems().Count(placed => placed.Entity == item) + (Holds(owner, item) ? 1 : 0));

    private static CellCoord? Lies(GameSessionOwner owner, string item) => owner.QueryPlacedItems().FirstOrDefault(placed => placed.Entity == item && placed.Map == Exterior)?.Cell ?? (owner.QueryMapInventory(Exterior) is null ? null : Lying(owner, item));

    private static SessionNpcThrow Request(string item, bool grenade, bool flight = true) => grenade ? new(Combat(armed: false), item, 15, ThrowerCell, Tile)
        : new(Combat(), item, 15, ThrowerCell, Tile) { ThrowerWorn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(item, new(20, 0, 0, false)) }, Flight = flight };

    [TestMethod]
    [DataRow(Handed, false)]
    [DataRow(Handed, true)]
    [DataRow(Picked, false)]
    [DataRow(Picked, true)]
    [DataRow(Made, false)]
    [DataRow(Made, true)]
    [DataRow(Own, false)]
    [DataRow(Own, true)]
    [DataRow(Carried, false)]
    [DataRow(Carried, true)]
    [DataRow(Kit, false)]
    [DataRow(Kit, true)]
    public void A_held_item_leaves_the_list_once_flies_lands_and_is_picked_up_and_thrown_again(string route, bool grenade)
    {
        var (owner, item) = Holding(route, grenade);
        using var _ = owner;
        for (var throws = 1; throws <= 3; throws++)
        {
            var result = owner.ThrowByNpc(owner.Version, Request(item, grenade));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure), $"throw {throws}");
            var shot = result.Shots.Single();
            Assert.AreEqual((false, 1, true, (CellCoord?)ThrowerCell), (Holds(owner, item), Listed(owner, item), owner.QueryItemInFlight(item), Lies(owner, item)), $"throw {throws}: out of the list, hidden on the thrower's cell");
            Assert.AreEqual(GameSessionFailure.ItemNotAvailable, owner.ThrowByNpc(owner.Version, Request(item, grenade)).Failure, "it is thrown once");
            Assert.AreEqual(GameSessionFailure.ItemNotAvailable, owner.PickUpItemByNpc(owner.Version, Other, item, Accept).Failure, "nobody takes it in flight");
            Assert.AreEqual(GameSessionDisposition.Changed, owner.LandThrownItem(owner.Version, shot, Tile).Disposition);
            Assert.AreEqual((1, false, (CellCoord?)Tile), (Listed(owner, item), owner.QueryItemInFlight(item), Lies(owner, item)), $"throw {throws}: it lies where it landed");
            Assert.IsFalse(owner.QueryItemDecays().Any(decay => decay.Entity == item), "a thrown item gets no decay (TW6, ID9)");
            Assert.IsTrue(owner.QueryDanger(Thrower).Flags.HasFlag(DangerFlags.CheckWield), "the removal asks the thrower to wield again (0x467860, VP1)");
            Done(owner.PickUpItemByNpc(owner.Version, Thrower, item, Accept));
            Assert.AreEqual((true, 1, (CellCoord?)null), (Holds(owner, item), Listed(owner, item), Lies(owner, item)), $"throw {throws}: the thrower holds it again");
        }
        var last = owner.ThrowByNpc(owner.Version, Request(item, grenade)).Shots.Single();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.LandThrownItem(owner.Version, last, Tile).Disposition);
        Done(owner.PickUpItem(owner.Version, item, Accept));
        Assert.AreEqual((false, (CellCoord?)null, true), (Holds(owner, item), Lies(owner, item), owner.QueryPcInventory().Any(held => held.Entity == item) || owner.QueryMadeItems().Any(held => held.Entity == item) || owner.QueryHeroKit().Any(held => held.Entity == item)), "the hero picks it up");
    }

    [TestMethod]
    [DataRow(Handed)]
    [DataRow(Picked)]
    [DataRow(Made)]
    [DataRow(Carried)]
    public void A_dagger_the_host_cannot_fly_lands_at_once(string route)
    {
        var (owner, item) = Holding(route, false);
        using var _ = owner;
        var result = owner.ThrowByNpc(owner.Version, Request(item, false, flight: false));
        Assert.AreEqual((GameSessionFailure.None, 0), (result.Failure, result.Shots.Count));
        Assert.AreEqual((result.Landed, 1, false), (Lies(owner, item), Listed(owner, item), Holds(owner, item)));
    }

    [TestMethod]
    [DataRow(Handed, false)]
    [DataRow(Handed, true)]
    [DataRow(Picked, false)]
    [DataRow(Picked, true)]
    [DataRow(Made, false)]
    [DataRow(Made, true)]
    public void A_refused_throw_leaves_the_item_with_the_npc(string route, bool grenade)
    {
        var (owner, item) = Holding(route, grenade);
        using var _ = owner;
        var before = owner.Version;
        var stale = before with { Revision = before.Revision + 1 };
        Assert.AreEqual(GameSessionFailure.StaleVersion, owner.ThrowByNpc(stale, Request(item, grenade)).Failure);
        Assert.AreEqual(GameSessionFailure.ItemNotAvailable, owner.ThrowByNpc(before, Request(item, grenade) with { Thrower = Combat(Other, armed: !grenade) }).Failure, "another NPC does not hold it");
        if (!grenade)
        {
            var kept = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(item, new(20, 0, 0, false)) { NoDrop = true } };
            Assert.AreEqual(GameSessionFailure.InvalidAttack, owner.ThrowByNpc(before, Request(item, false) with { ThrowerWorn = kept }).Failure, "the remove check keeps it (0x466DA0)");
        }
        Assert.AreEqual((before, true, 1), (owner.Version, Holds(owner, item), Listed(owner, item)));
    }

    [TestMethod]
    [DataRow(Handed, false)]
    [DataRow(Handed, true)]
    [DataRow(Picked, false)]
    [DataRow(Picked, true)]
    [DataRow(Made, false)]
    [DataRow(Made, true)]
    [DataRow(Carried, false)]
    [DataRow(Carried, true)]
    [DataRow(Kit, false)]
    [DataRow(Kit, true)]
    public void A_save_in_the_flight_neither_loses_the_item_nor_makes_it_twice(string route, bool grenade)
    {
        var (owner, item) = Holding(route, grenade);
        using var _ = owner;
        var shot = owner.ThrowByNpc(owner.Version, Request(item, grenade)).Shots.Single();
        SavedFlightStateTests.Fly(owner, shot, Thrower, Thrower, critter: false, thrower: Thrower);
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Attach(restored, route, grenade);
        Assert.AreEqual((true, 1, false, (CellCoord?)ThrowerCell), (restored.QueryItemInFlight(item), Listed(restored, item), Holds(restored, item), Lies(restored, item)), "it flies on after the load");
        Assert.AreEqual(GameSessionDisposition.Changed, restored.LandThrownItem(restored.Version, shot, Tile).Disposition);
        Assert.AreEqual((false, 1, false, (CellCoord?)Tile), (restored.QueryItemInFlight(item), Listed(restored, item), Holds(restored, item), Lies(restored, item)), "one item, where it landed");
        using var again = Restore(Decode(GameSessionSnapshotCodec.Encode(restored.Capture())));
        Attach(again, route, grenade);
        Assert.AreEqual((1, (CellCoord?)Tile), (Listed(again, item), Lies(again, item)), "and it stays there");
        Done(again.PickUpItemByNpc(again.Version, Thrower, item, Accept));
        Assert.AreEqual((true, 1), (Holds(again, item), Listed(again, item)));
    }

    // The hero's three kit items fill the ground store's bound, so an item with no map change of its own cannot be laid down.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_full_ground_store_refuses_the_throw_and_the_item_stays(bool grenade)
    {
        var (owner, item) = Holding(Picked, grenade, new GameSessionLimits(maxPcItems: 3));
        using var _ = owner;
        var (before, draws) = (owner.Version, owner.QueryRandom().Draws);
        Assert.IsFalse(owner.QueryNpcItemCanLie(Thrower, item));
        Assert.AreEqual(GameSessionFailure.BudgetExceeded, owner.ThrowByNpc(owner.Version, Request(item, grenade)).Failure);
        Assert.AreEqual((before, draws, true, 1), (owner.Version, owner.QueryRandom().Draws, Holds(owner, item), Listed(owner, item)));
        var (roomy, held) = Holding(Picked, grenade);
        using var __ = roomy;
        Assert.AreEqual((true, false), (roomy.QueryNpcItemCanLie(Thrower, held), roomy.QueryNpcItemCanLie(Other, held)));
    }
}
