using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// A new character's background gives ammunition, so a starting kit holds a pile with its units, which lives on like any other pile the hero
// has (ledger OS4, AM1; ARC-WORLD-6857). Entities, prototypes and numbers are invented.
[TestClass]
public sealed class HeroKitAmmunitionTests
{
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private const int Bullets = 7059;

    private static SessionHeroKitItem Pile(int units, int prototype = Bullets, int type = 1) =>
        new(new(SessionItemType.Ammo, prototype, 100, 200)) { Weight = new(4), Ammunition = new(type, units) };

    private static SessionMapInventorySeed Seed() => new([new("smith", SessionHolderKind.Npc, false, false, [], [])],
        [new("bullets", new(new(SessionItemType.Ammo, Bullets, 100, 200), 0, 0, 0, 7, []) { AmmoType = 1 }, new CellCoord(103, 200))]);

    private static GameSessionOwner Hero()
    {
        var owner = CreateWith(HalfElf() with { Kit = [Kit[0], Pile(50), Kit[1]] });
        Assert.AreEqual(GameSessionDisposition.Changed, owner.AttachMapInventory(Exterior, Seed()).Disposition);
        return owner;
    }

    private static GameSessionOwner Reloaded(GameSessionOwner owner)
    {
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        var restored = Restore(GameSessionSnapshotCodec.TryDecode(text).Snapshot!);
        Assert.AreEqual(text, GameSessionSnapshotCodec.Encode(restored.Capture()));
        Assert.AreEqual(GameSessionDisposition.Changed, restored.AttachMapInventory(Exterior, Seed()).Disposition);
        return restored;
    }

    [TestMethod]
    public void The_same_ammunition_is_one_pile_of_the_kit()
    {
        var kit = new List<SessionHeroKitItem>();
        foreach (var item in new[] { Kit[0], Pile(10), Pile(10), Kit[1], Pile(3, prototype: 7058, type: 0), Pile(10), Kit[1] }) Assert.IsTrue(SessionHeroKitItem.Add(kit, item));
        CollectionAssert.AreEqual(new[] { Kit[0], Pile(30), Kit[1], Pile(3, prototype: 7058, type: 0), Kit[1] }, kit);
        Assert.IsFalse(SessionHeroKitItem.Add(kit, Pile(int.MaxValue)));
        Assert.AreEqual(Pile(30), kit[1], "a pile past an int changes nothing");
    }

    [TestMethod]
    public void A_kit_s_pile_is_the_hero_s_ammunition_and_survives_a_save()
    {
        using var owner = Hero();
        CollectionAssert.AreEqual(new[] { "kit:1", "kit:2", "kit:3" }, owner.QueryHeroKit().Select(item => item.Entity).ToArray());
        Assert.AreEqual(new SessionAmmoRecord("kit:2", 1, 50), owner.QueryHeroAmmo().Single());
        Assert.AreEqual(3, owner.SpendAmmo(owner.Version, SessionAmmoHolder.Hero, 1, 47).UnitsAfter, "a shot takes from it");
        using var loaded = Reloaded(owner);
        Assert.AreEqual(new SessionAmmoRecord("kit:2", 1, 3), loaded.QueryHeroAmmo().Single());
        Assert.AreEqual(GameSessionDisposition.Changed, loaded.PickUpItem(loaded.Version, "bullets", Accept).Disposition);
        Assert.AreEqual(new SessionAmmoRecord("kit:2", 1, 10), loaded.QueryHeroAmmo().Single(), "bullets from the ground join it");
        Assert.IsTrue(loaded.SpendAmmo(loaded.Version, SessionAmmoHolder.Hero, 1, 10).Removed);
        using var spent = Reloaded(loaded);
        Assert.AreEqual((0, 2), (spent.QueryHeroAmmo().Count, spent.QueryHeroKit().Count), "the last bullet ends the pile");
    }

    [TestMethod]
    public void A_kit_s_pile_lies_on_the_ground_or_with_an_npc_with_its_units_and_comes_back()
    {
        using var owner = Hero();
        owner.PlaceHeroItem("kit:2", new CellCoord(110, 200));
        using var placed = Reloaded(owner);
        Assert.AreEqual((0, 50), (placed.QueryHeroAmmo().Count, placed.QueryAmmo("kit:2")!.Value.Units));
        Assert.AreEqual(GameSessionDisposition.Changed, placed.PickUpItem(placed.Version, "kit:2", Accept).Disposition);
        Assert.AreEqual(new SessionAmmoRecord("kit:2", 1, 50), placed.QueryHeroAmmo().Single());

        Assert.AreEqual(GameSessionDisposition.Changed, placed.GiveItemToNpc(placed.Version, "smith", "kit:2", Accept).Disposition);
        using var given = Reloaded(placed);
        Assert.AreEqual((0, 50), (given.QueryHeroAmmo().Count, given.QueryAmmo("kit:2")!.Value.Units));
        Assert.AreEqual(GameSessionDisposition.Changed, given.TakeItemFromNpc(given.Version, "smith", "kit:2", Accept).Disposition);
        using var back = Reloaded(given);
        Assert.AreEqual(new SessionAmmoRecord("kit:2", 1, 50), back.QueryHeroAmmo().Single());
        CollectionAssert.AreEqual(new[] { "kit:1", "kit:2", "kit:3" }, back.QueryHeroKit().Select(item => item.Entity).ToArray());
    }

    [TestMethod]
    public void A_pile_no_hero_can_begin_with_is_refused()
    {
        foreach (var kit in new SessionHeroKitItem[][]
        {
            [Pile(5) with { Ammunition = null }], [Pile(-1)], [Pile(5, type: 4)], [Pile(5, type: -1)], [Kit[0] with { Ammunition = new(1, 5) }], [Pile(5), Pile(5)],
        })
            Assert.AreEqual(GameSessionFailure.InvalidHero, GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() with { Kit = kit } }).Failure);
        Assert.AreEqual(GameSessionFailure.InvalidHero, GameSessionOwner.Create(Descriptor(new(maxAmmoRecords: 1)) with { Hero = HalfElf() with { Kit = [Pile(5), Pile(5, prototype: 7058)] } }).Failure);

        using var owner = Hero();
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        const string row = "{\"entity\":\"kit:2\",\"ammoType\":1,\"units\":50}";
        StringAssert.Contains(text, row);
        Assert.AreEqual(GameSessionFailure.InvalidSnapshot, GameSessionOwner.Restore(GameSessionSnapshotCodec.TryDecode(text.Replace(row, "")).Snapshot!, RestoreOptions()).Failure,
            "a saved pile without its units");
    }
}
