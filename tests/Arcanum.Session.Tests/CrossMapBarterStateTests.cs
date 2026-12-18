using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-WORLD-3118: the barter window's open and the holder's list for a companion carried to another map (its seed is its home map's, Cave;
// the hero stands on Exterior, whose seed lists nobody called "pal"). Entities and numbers are invented.
[TestClass]
public sealed class CrossMapBarterStateTests
{
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9056, 3200, 33200);
    private static readonly SessionItemKind Locket = new(SessionItemType.Generic, 5700, 5700, 35700);

    private static SessionMapInventorySeed HomeSeed() => new(
        [new("pal", SessionHolderKind.Npc, false, false, [], ["locket", "bow", "locket-2"])],
        [
            new("locket", Facts(SessionItemType.Generic, 5700), null),
            new("bow", Facts(SessionItemType.Armor, 2100, location: 1006), null),
            new("locket-2", Facts(SessionItemType.Generic, 5700), null),
        ]);

    private static GameSessionOwner Both()
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HeroStateTests.HalfElf() }).Owner!;
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, HomeSeed()).Failure);
        return owner;
    }

    [TestMethod]
    public void TheHolderQueryFindsACompanionOnItsHomeMapAndReadsItsList()
    {
        using var owner = Both();
        var found = owner.QueryNpcHolder("pal")!.Value;
        Assert.AreEqual(Cave, found.Map);
        CollectionAssert.AreEqual(new[] { "locket", "bow", "locket-2" }, found.Holder.Items.Select(item => item.Entity).ToArray());
        Assert.IsNull(owner.QueryNpcHolder("nobody"));
        Assert.IsFalse(found.Holder.Dead);
        Assert.ThrowsExactly<ArgumentException>(() => owner.QueryNpcHolder(""));
    }

    [TestMethod]
    public void TheOpenIdentifiesTheCompanionsItemsAndRefusesAnUnlistedNpc()
    {
        using var owner = Both();
        var opened = owner.OpenBarter(owner.Version, "pal", null, identify: true, GoldPile, Accept);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 3), (opened.Disposition, opened.Failure, opened.Identified));
        Assert.IsTrue(owner.QueryItemIdentified("locket"));
        Assert.IsTrue(owner.QueryItemIdentified("bow"));
        var refused = owner.OpenBarter(owner.Version, "nobody", null, identify: true, GoldPile, Accept);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.UnknownHolder), (refused.Disposition, refused.Failure));
    }

    [TestMethod]
    public void TheHeroBuysFromTheCompanionAndPaysItsPile()
    {
        using var owner = Both();
        Assert.AreEqual(GameSessionDisposition.NoChange, owner.OpenBarter(owner.Version, "pal", null, identify: false, GoldPile, Accept).Disposition, "nothing to move or mark");
        var gold = owner.QueryGold();
        var bought = owner.BarterBuy(owner.Version, "pal", "locket", 1, 7, Locket, GoldPile, Accept, Accept);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, "locket"), (bought.Disposition, bought.Failure, bought.Item));
        Assert.AreEqual(gold - 7, owner.QueryGold());
        Assert.AreEqual(7, owner.QueryNpcGold("pal"));
        CollectionAssert.AreEqual(new[] { "bow", "locket-2" }, owner.QueryNpcHolder("pal")!.Value.Holder.Items.Where(item => !item.Facts.Kind.Equals(GoldPile)).Select(item => item.Entity).ToArray());
    }

    // ARC-WORLD-3215: the transfer script (point 32) of a companion carried here, listed with the point by its home map's seed only.
    private const int TransferScript = 701;

    private static GameSessionOwner Scripted()
    {
        var owner = HeroStateTests.CreateWith(HeroStateTests.HalfElf());
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        var home = HomeSeed();
        home = home with { Holders = [.. home.Holders.Select(h => h with { ScriptPoints = [SessionScriptPoint.Transfer] })] };
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, home).Failure);
        return owner;
    }

    private static HolderTransferScriptTests.Host Carried(GameSessionOwner owner, params (int Type, (byte Kind, int Value)[] Operands)[] actions)
    {
        var host = new HolderTransferScriptTests.Host(owner) { ShownMap = Exterior.RuntimeMap };
        host.Slots[("pal", SessionScriptPoint.Transfer)] = TransferScript;
        host.Programs[TransferScript] = InsertItemScriptTests.Program(actions);
        return host;
    }

    private static bool BowWorn(GameSessionOwner owner) => owner.QueryNpcHolder("pal")!.Value.Holder.Items.Single(item => item.Entity == "bow").Facts.Worn;

    private static string[] PalList(GameSessionOwner owner) => owner.QueryNpcHolder("pal")!.Value.Holder.Items.Select(item => item.Entity).ToArray();

    [TestMethod]
    public void AGiveToACarriedCompanionRunsItsTransferScript()
    {
        using var owner = Scripted();
        var declined = owner.GiveItemToNpc(owner.Version, "pal", "kit:1", Accept, scripts: Carried(owner, InsertItemScriptTests.C(ScrCatalogue.Action.ReturnSkipDefault)));
        Assert.AreEqual((GameSessionDisposition.NoChange, (int?)SessionScriptPoint.Transfer), (declined.Disposition, declined.DeclinedBy));
        CollectionAssert.DoesNotContain(PalList(owner), "kit:1");

        var given = owner.GiveItemToNpc(owner.Version, "pal", "kit:1", Accept, scripts: Carried(owner, InsertItemScriptTests.C(ScrCatalogue.Action.ReturnRunDefault)));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.Transfer, "pal") }, given.Scripts.Select(run => (run.Point, run.Attachee)).ToArray());
        CollectionAssert.Contains(PalList(owner), "kit:1");
    }

    [TestMethod]
    public void AGiveWithoutAHostOrWithOneThatDoesNotAnswerForTheCompanionIsRefused()
    {
        using var owner = Scripted();
        Assert.AreEqual(GameSessionFailure.HolderScriptUnsupported, owner.GiveItemToNpc(owner.Version, "pal", "kit:1", Accept).Failure);
        var silent = owner.GiveItemToNpc(owner.Version, "pal", "kit:1", Accept, scripts: new HolderTransferScriptTests.Host(owner));
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.HolderScriptUnsupported, 0L), (silent.Disposition, silent.Failure, owner.Version.Revision));
    }

    // ARC-WORLD-4186: what the hero gave a companion stays on it (worn or carried) across the hero's map changes and a save and load; the list is the companion's, not a map's.
    [TestMethod]
    public void AnItemGivenToACarriedCompanionStaysOnItAcrossMapChangesAndASaveLoad()
    {
        using var owner = Both();
        var given = owner.GiveItemToNpc(owner.Version, "pal", "kit:1", Accept);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure));
        var expected = new[] { "locket", "bow", "locket-2", "kit:1" };
        Assert.IsTrue(BowWorn(owner), "the worn bow, before any move");
        CollectionAssert.AreEqual(expected, PalList(owner));
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = Cave }).Disposition);
        CollectionAssert.AreEqual(expected, PalList(owner), "on its home map");
        Assert.IsTrue(BowWorn(owner), "the worn bow stays worn on its home map");
        Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start).Disposition);
        CollectionAssert.AreEqual(expected, PalList(owner), "back on the other map");
        Assert.IsTrue(BowWorn(owner), "the worn bow stays worn on the other map");

        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed()).Failure);
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Cave, HomeSeed()).Failure);
        CollectionAssert.AreEqual(expected, PalList(restored), "after a save and load");
        Assert.IsTrue(BowWorn(restored), "the worn bow stays worn after a save and load");
        Assert.AreEqual(owner.QueryGivenItems().Count, restored.QueryGivenItems().Count);
    }
}
