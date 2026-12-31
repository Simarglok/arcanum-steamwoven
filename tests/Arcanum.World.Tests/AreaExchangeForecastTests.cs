using Arcanum.Session;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// What a move across the loot window would meet, asked ahead: the answer and the place are those of the move itself, and asking changes and tells nothing.
public sealed partial class AreaLootMovesTests
{
    private static AreaExchangeForecast Ahead(Loot loot, string holder, string item) =>
        AreaExchangeForecast.Take(loot.Session, loot.Host, holder, item, loot.Session.QueryHolderItems(holder)!.Single(held => held.Entity == item).Facts.Kind);

    // The heavy thing goes first: with it the hero can carry nothing more.
    private static void Unburden(Loot loot) => Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, "kit:4").Disposition);

    [TestMethod]
    public void The_place_told_ahead_is_the_one_the_taken_thing_gets()
    {
        using var loot = Open(("kit:1", 2), ("ring", 3));
        Assert.AreEqual(new AreaExchangeForecast(SessionInsertVerdict.TooHeavy), Ahead(loot, Chest, "ring"), "the hero carries too much");
        Unburden(loot);
        var version = loot.Session.Version;
        var ahead = Ahead(loot, Chest, "ring");
        Assert.AreEqual((true, false, version, 0), (ahead.Goes, ahead.Joins, loot.Session.Version, loot.Read().Length));
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.Take(loot.Session, loot.Host, Chest, "ring").Disposition);
        var lies = loot.Session.QueryHeroGrid().Items.Single(item => item.Entity == "ring");
        Assert.AreEqual(new InventoryGridItem(lies.Slot, lies.Width, lies.Height), ahead.Place);
    }

    [TestMethod]
    public void A_refusal_is_told_ahead_as_the_move_gives_it_and_leaves_no_line()
    {
        using var loot = Open(("kit:1", 9), ("ring", 4));
        AreaExchangeForecast Given(string item) => AreaExchangeForecast.Give(loot.Session, loot.Host, loot.Body, item, loot.Session.QueryHeroKit().Single(held => held.Entity == item).Kind);
        Assert.AreEqual((SessionInsertVerdict.TooHeavy, SessionInsertVerdict.Accepted, 0), (Given("kit:4").Verdict, Given("kit:2").Verdict, loot.Read().Length));
        Assert.AreEqual(SessionInsertVerdict.TooHeavy, loot.Give(loot.Body, "kit:4").Verdict);
        loot.Read();
        Unburden(loot);
        Assert.AreEqual(new AreaExchangeForecast(SessionInsertVerdict.NoRoom), Ahead(loot, Chest, "ring"));
        Assert.AreEqual(0, loot.Read().Length);
        Assert.AreEqual(SessionInsertVerdict.NoRoom, AreaLootMoves.Take(loot.Session, loot.Host, Chest, "ring").Verdict);
    }

    [TestMethod]
    public void Coins_join_the_hero_s_pile_and_new_ammunition_gets_a_place()
    {
        using var loot = OpenWith(new(SessionItemType.Ammo, Bullet, 5600, 100));
        Unburden(loot);
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.GiveStack(loot.Session, loot.Host, Chest, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind, 20).Disposition);
        var pile = loot.Session.QueryHolderItems(Chest)!.Single(item => item.Facts.Kind.Type == SessionItemType.Gold).Entity;
        Assert.AreEqual(new AreaExchangeForecast(SessionInsertVerdict.Accepted, Joins: true), Ahead(loot, Chest, pile));
        Assert.IsNotNull(Ahead(loot, Chest, "ring").Place);
    }

    [TestMethod]
    public void A_key_gets_a_place_and_joins_the_ring_the_hero_holds()
    {
        using var loot = OpenWith(new(SessionItemType.Key, 7003, 5600, 100));
        Unburden(loot);
        Assert.AreEqual((false, true), (Ahead(loot, Chest, "ring").Joins, Ahead(loot, Chest, "ring").Place is not null), "no ring");
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Session.CreateItemForHero(loot.Session.Version, new(SessionItemType.KeyRing, 7004, 5600, 100), _ => SessionInsertVerdict.Accepted).Disposition);
        Assert.AreEqual(new AreaExchangeForecast(SessionInsertVerdict.Accepted, Joins: true), Ahead(loot, Chest, "ring"));
    }
}
