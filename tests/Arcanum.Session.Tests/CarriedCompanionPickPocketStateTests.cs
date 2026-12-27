using Arcanum.Data.Scripts;
using Arcanum.Simulation.Combat;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.InventoryStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-WORLD-5730 (PP1, PP3, PP12): the hero picks the pocket of a companion ("pal", listed by the seed of its home map Cave) at home and on another map (Exterior), where its list still lies on the home map's seed.
// Every case runs on both maps, since the original keeps one object wherever it stands. Entities and numbers are invented.
[TestClass]
public sealed class CarriedCompanionPickPocketStateTests
{
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind GoldPile = new(SessionItemType.Gold, 9056, 3200, 33200);
    private static readonly SessionItemKind Bullets = new(SessionItemType.Ammo, 7059, 3301, 33301);
    private const int ItemScript = 811, PocketScript = 812;

    private static SessionMapInventorySeed Home(params int[] points) => new(
        [new("pal", SessionHolderKind.Npc, false, false, [], ["locket", "bow", "purse"]), new("stayer", SessionHolderKind.Npc, false, false, [], ["ribbon"])],
        [
            new("locket", Facts(SessionItemType.Generic, 5700, scripts: points), null),
            new("bow", Facts(SessionItemType.Armor, 2100, location: 1006, scripts: points), null),
            new("purse", Facts(SessionItemType.Gold, 3200, quantity: 150), null),
            new("ribbon", Facts(SessionItemType.Generic, 5701), null),
        ]);

    private static GameSessionOwner Thief(bool away, SkillTraining training = SkillTraining.Master, int points = 20, ulong seed = 0, int[]? scripts = null)
    {
        var stats = HeroStateTests.Defaults(); stats[2] = 20;
        int[] basic = new int[12];
        basic[(int)Skill.PickPocket] = points | (int)training << 6;
        var hero = HeroStateTests.HalfElf(stats) with { Advancement = SessionHeroAdvancement.None with { BasicSkills = [.. basic] } };
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = hero, RandomSeed = seed }).Owner!;
        Attach(owner, scripts);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ForceJoinParty(owner.Version, "pal").Disposition);
        if (away) Stands(owner, "pal", Exterior);
        else Assert.AreEqual(GameSessionDisposition.Changed, owner.PlaceActor(owner.Version, Start with { Map = Cave }).Disposition);
        return owner;
    }

    private static void Attach(GameSessionOwner owner, int[]? scripts = null)
    {
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Exterior, Seed()).Failure);
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, Home(scripts ?? [])).Failure);
    }

    // Where the host records a companion that stands away from home (on its home map's record).
    private static void Stands(GameSessionOwner owner, string npc, SessionMapId map) =>
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, null, [new(Cave, MapChangeKey.ForEntity(npc, "npc.map"), map.RuntimeMap)]).Disposition);

    private static void Fate(GameSessionOwner owner)
    {
        Assert.AreEqual(GameSessionDisposition.Changed, owner.GrantHeroFatePoint(owner.Version).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, owner.ArmHeroFate(owner.Version, FateKind.PickPocket).Disposition);
    }

    private static SessionPickPocketResult Try(GameSessionOwner owner, PickPocketDirection direction, string item, SessionInsertCheck? check = null, ISessionItemScriptHost? scripts = null, SessionItemKind stack = default, string npc = "pal", int perception = 0) =>
        owner.PickPocket(owner.Version, new(npc) { Perception = perception }, direction, item, stack, check ?? Accept, scripts: scripts);

    private static SessionPickPocketResult Steal(GameSessionOwner owner, string item, SessionInsertCheck? check = null, ISessionItemScriptHost? scripts = null) => Try(owner, PickPocketDirection.Steal, item, check, scripts);

    private static string[] List(GameSessionOwner owner) => [.. owner.QueryNpcHolder("pal")!.Value.Holder.Items.Select(item => item.Entity)];

    // How many of the places an item can be in hold it: the hero's lists, the companion's, any other holder's and the ground of both maps.
    private static int Places(GameSessionOwner owner, string item) =>
        owner.QueryPcInventory().Count(held => held.Entity == item) + owner.QueryHeroKit().Count(held => held.Entity == item) + owner.QueryMadeItems().Count(held => held.Entity == item)
        + new[] { Exterior, Cave }.Sum(map => owner.QueryMapInventory(map)!.Holders.Sum(holder => holder.Items.Count(held => held.Entity == item)) + owner.QueryMapInventory(map)!.Ground.Count(ground => ground.Item.Entity == item));

    private static GameSessionOwner Reloaded(GameSessionOwner owner)
    {
        var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(owner.Capture())));
        Attach(restored);
        return restored;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AStolenItemLeavesTheCompanionKeepsItsHomeMapAsItsOriginAndIsPlantedBack(bool away)
    {
        using var owner = Thief(away);
        var stolen = Steal(owner, "locket");
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 1), (stolen.Disposition, stolen.Failure, stolen.Moved));
        CollectionAssert.AreEqual(new[] { "bow", "purse" }, List(owner));
        Assert.AreEqual(Cave, owner.QueryPcInventory().Single(item => item.Entity == "locket").Origin);
        Assert.AreEqual(1, Places(owner, "locket"));
        using (var loaded = Reloaded(owner))
        {
            CollectionAssert.AreEqual(new[] { "bow", "purse" }, List(loaded), "after a save and load");
            Assert.AreEqual((Cave, 1), (loaded.QueryPcInventory().Single(item => item.Entity == "locket").Origin, Places(loaded, "locket")));
        }

        Assert.AreEqual(1, Try(owner, PickPocketDirection.Plant, "locket").Moved);
        CollectionAssert.Contains(List(owner), "locket");
        Assert.AreEqual(1, Places(owner, "locket"));
        Assert.AreEqual(1, Try(owner, PickPocketDirection.Plant, "kit:1").Moved);
        using var again = Reloaded(owner);
        CollectionAssert.AreEquivalent(new[] { "locket", "bow", "purse", "kit:1" }, List(again), "after a save and load");
        Assert.AreEqual((1, 1), (Places(again, "locket"), Places(again, "kit:1")));
        Assert.IsTrue(again.QueryCompanion("pal").LedByPc, "it still follows");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AWornItemIsTakenOffTheCompanionAndARefusedInsertLeavesItWorn(bool away)
    {
        using var owner = Thief(away);
        Fate(owner);
        var refused = Steal(owner, "bow", _ => SessionInsertVerdict.NoRoom);
        Assert.AreEqual((GameSessionDisposition.Changed, 0, false, GameSessionFailure.InsertRefused), (refused.Disposition, refused.Moved, refused.Noticed, refused.Move!.Value.Failure));
        Assert.AreEqual((true, (bool?)false), (refused.Check!.Success, refused.Succeeded), "a won check whose item does not fit is a failure (PP3): the thief's body plays the clip");
        Assert.IsTrue(owner.QueryNpcHolder("pal")!.Value.Holder.Items.Single(item => item.Entity == "bow").Facts.Worn);
        Assert.AreEqual(1, Places(owner, "bow"));
        Fate(owner);
        var taken = Steal(owner, "bow");
        Assert.AreEqual((1, (bool?)true), (taken.Moved, taken.Succeeded));
        Assert.IsNull((taken with { Check = null }).Succeeded, "no check, no answer"); Assert.IsNull((taken with { Disposition = GameSessionDisposition.Rejected }).Succeeded);
        CollectionAssert.AreEqual(new[] { "locket", "purse" }, List(owner));
        Assert.AreEqual(1, Places(owner, "bow"));
        using var loaded = Reloaded(owner);
        Assert.AreEqual(1, Places(loaded, "bow"));
        CollectionAssert.DoesNotContain(List(loaded), "bow");
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void CoinsAndAmmunitionMoveInTheirBoundedAmounts(bool away)
    {
        using var owner = Thief(away);
        var gold = owner.QueryGold();
        Assert.AreEqual(100, Steal(owner, "purse").Moved);
        Assert.AreEqual((gold + 100, 50), (owner.QueryGold(), owner.QueryNpcGold("pal")));
        var stack = owner.AddItemToNpc(owner.Version, "pal", Bullets, Accept, (1, 30)).Item!;
        Assert.AreEqual(20, Try(owner, PickPocketDirection.Steal, stack, stack: Bullets).Moved);
        var mine = owner.QueryHeroAmmo().Single();
        Assert.AreEqual((10, 20), (owner.QueryAmmo(stack)!.Value.Units, mine.Units));
        Assert.AreEqual(20, Try(owner, PickPocketDirection.Plant, mine.Entity, stack: Bullets).Moved);
        Assert.AreEqual(100, Try(owner, PickPocketDirection.Plant, SessionHeroGrid.GoldEntity, stack: GoldPile).Moved);
        using var loaded = Reloaded(owner);
        Assert.AreEqual((30, 150, gold), (loaded.QueryAmmo(stack)!.Value.Units, loaded.QueryNpcGold("pal"), loaded.QueryGold()));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ACaughtTheftMovesNothingAndTheCompanionStaysInTheParty(bool away)
    {
        for (ulong seed = 0; seed < 400; seed++)
        {
            using var owner = Thief(away, SkillTraining.None, 0, seed);
            var result = Try(owner, PickPocketDirection.Steal, "locket", perception: 20);
            Assert.AreEqual(GameSessionDisposition.Changed, result.Disposition, $"{result.Failure}");
            if (!result.Noticed) continue;
            Assert.AreEqual((0, (int?)null), (result.Moved, result.Alignment));
            CollectionAssert.AreEqual(new[] { "locket", "bow", "purse" }, List(owner));
            Assert.IsTrue(owner.QueryCompanion("pal").LedByPc);
            return;
        }
        Assert.Fail("no noticed theft in 400 seeds");
    }

    // The item's remove-item (28) and insert-item (21) scripts run with the companion on the giving side of a steal and on the receiving side of a plant; without a row the host reads the attempt is refused, nothing moved.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheItemsScriptsRunWithTheCompanionAsItsHolder(bool away)
    {
        int[] points = [SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem];
        using var owner = Thief(away, scripts: points);
        Assert.AreEqual(GameSessionFailure.ItemScriptUnsupported, Steal(owner, "locket").Failure, "no script host");
        var host = new HolderTransferScriptTests.Host(owner) { ShownMap = away ? Exterior.RuntimeMap : Cave.RuntimeMap };
        foreach (var point in points) host.Slots[("locket", point)] = ItemScript;
        host.Programs[ItemScript] = InsertItemScriptTests.Program(InsertItemScriptTests.C(ScrCatalogue.Action.ReturnRunDefault));
        if (away)
        {
            var unread = Steal(owner, "locket", scripts: host);
            Assert.AreEqual((GameSessionFailure.ItemScriptUnsupported, 1), (unread.Failure, Places(owner, "locket")), "the host reads no row of it");
            host.CarriedRows["locket"] = points;
        }
        var stolen = Steal(owner, "locket", scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None, 1), (stolen.Disposition, stolen.Failure, stolen.Moved));
        CollectionAssert.Contains(stolen.Move!.Value.Scripts.Select(run => (run.Point, run.Attachee)).ToArray(), (SessionScriptPoint.RemoveItem, "locket"));
        Assert.IsNotNull(stolen.Move!.Value.InsertScript, "the insert-item script ran");
        host.CarriedRows["locket"] = points;
        var planted = Try(owner, PickPocketDirection.Plant, "locket", scripts: host);
        Assert.AreEqual((GameSessionFailure.None, 1, 1), (planted.Failure, planted.Moved, Places(owner, "locket")));
        CollectionAssert.Contains(planted.Move!.Value.Scripts.Select(run => (run.Point, run.Attachee)).ToArray(), (SessionScriptPoint.RemoveItem, "locket"));
        CollectionAssert.Contains(List(owner), "locket");
    }

    // The companion's own transfer script (32), listed by its home map only, is the plant's first gate on both maps.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheCompanionsTransferScriptDeclinesAPlant(bool away)
    {
        using var owner = Thief(away);
        var home = Home() with { Holders = [.. Home().Holders.Select(h => h.Entity == "pal" ? h with { ScriptPoints = [SessionScriptPoint.Transfer] } : h)] };
        Assert.AreEqual(GameSessionFailure.None, owner.AttachMapInventory(Cave, home).Failure);
        var host = new HolderTransferScriptTests.Host(owner) { ShownMap = away ? Exterior.RuntimeMap : Cave.RuntimeMap };
        host.Slots[("pal", SessionScriptPoint.Transfer)] = PocketScript;
        host.Programs[PocketScript] = InsertItemScriptTests.Program(InsertItemScriptTests.C(ScrCatalogue.Action.ReturnSkipDefault));
        var declined = Try(owner, PickPocketDirection.Plant, "kit:1", scripts: host);
        Assert.AreEqual((GameSessionDisposition.Changed, 0, false, 1), (declined.Disposition, declined.Moved, declined.Noticed, Places(owner, "kit:1")));
        CollectionAssert.DoesNotContain(List(owner), "kit:1");
    }

    [TestMethod]
    public void AnNpcThatStandsOnAnotherMapIsNoVictim()
    {
        using var owner = Thief(away: true);
        var (revision, draws) = (owner.Version.Revision, owner.QueryRandom().Draws);
        Assert.AreEqual(GameSessionFailure.InvalidPickPocketVictim, Try(owner, PickPocketDirection.Steal, "ribbon", npc: "stayer").Failure, "it stands on its home map");
        Assert.AreEqual(GameSessionFailure.InvalidPickPocketVictim, Try(owner, PickPocketDirection.Steal, "ribbon", npc: "nobody").Failure);
        Assert.AreEqual((revision, draws), (owner.Version.Revision, owner.QueryRandom().Draws));
        Stands(owner, "pal", new(81));
        Assert.AreEqual(GameSessionFailure.InvalidPickPocketVictim, Steal(owner, "locket").Failure, "it was left on a third map");
    }
}
