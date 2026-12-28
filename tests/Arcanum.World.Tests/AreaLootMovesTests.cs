using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// The loot window's moves name the session's call for each kind of holder: a body, a container and a junk pile the session made. Entities and numbers are invented.
[TestClass]
public sealed class AreaLootMovesTests
{
    [TestMethod]
    public void The_window_names_what_went_in_what_lies_beside_and_what_was_refused()
    {
        var version = default(GameSessionVersion);
        InventoryMutationResult Result(GameSessionDisposition disposition, GameSessionFailure failure = GameSessionFailure.None) => new(disposition, failure, "made:1", null, version);
        Assert.AreEqual("put 25 of Gold into the holder", AreaLootMoves.GivenText(Result(GameSessionDisposition.Changed), "Gold", 25));
        StringAssert.Contains(AreaLootMoves.GivenText(Result(GameSessionDisposition.Changed) with { OnTile = true }, "Gold", 25), "the recipient cannot take it");
        Assert.AreEqual("put nothing: 0 of Gold", AreaLootMoves.GivenText(Result(GameSessionDisposition.NoChange), "Gold", 0));
        StringAssert.StartsWith(AreaLootMoves.GivenText(Result(GameSessionDisposition.Rejected, GameSessionFailure.GoldShort), "Gold", 5), "not moved: ");
        Assert.AreEqual("took 3 of Bullets", AreaLootMoves.TakenText(Result(GameSessionDisposition.Changed), "Bullets", 3));
        Assert.AreEqual("took nothing: 0 of Bullets", AreaLootMoves.TakenText(Result(GameSessionDisposition.NoChange), "Bullets", 0));
    }

    private const string Chest = "chest";
    private const int Plain = 7001, Heavy = 7002, Bullet = 7059;
    private static readonly string[] Kit = ["kit:1", "kit:2", "kit:3", "kit:4"];

    // The hero carries three plain things of weight 1 and a heavy one (kit:4); the NPC B is a dead body with an empty list and the chest holds a ring.
    private sealed class Loot : IDisposable
    {
        public required AreaAiHostRebindTests.Fixture World { get; init; }
        public required AreaInventoryHost Host { get; init; }
        public GameSessionOwner Session => World.Session;
        public string Body => World.B;
        public void Dispose() => World.Dispose();

        public InventoryMutationResult Give(string holder, string item) => AreaLootMoves.Give(Session, Host, holder, item, [.. Session.QueryHeroKit().Select(held => Move(held.Kind))], null);
        public InventoryMutationResult? Ask(string holder, string item, SessionItemKind? kind = null) =>
            AreaLootMoves.RefusedBeforeLift(Session, Host, holder, item, kind ?? Session.QueryHeroKit().Single(held => held.Entity == item).Kind);
        public string Held() => string.Join(" ", Session.QueryHeroKit().Select(item => item.Entity));
        public int Count(string holder) => Session.QueryHolderItems(holder)!.Count;
        public int[] Read() => [.. Session.TakeItemRefusalReceipts().Select(receipt => receipt.Message)];
    }

    private static SessionGridMoveItem Move(SessionItemKind kind) => new(kind, false, []);
    private static SessionItemKind Thing(int prototype) => new(SessionItemType.Generic, prototype, 5600, 100);

    // The named items are as wide as a grid and as high as asked; every other item takes one cell.
    private static Loot Open(params (string Item, int Rows)[] slabs)
    {
        AreaObjectKey Key(int index, char id) => new(new string('a', 64), 1, AreaSourceKind.Static, 1, index, index * 100L, new string(id, 64), 100);
        AreaObjectRecord Row(int index, char id) => new(Key(index, id), 0, 2, 9999, "p", "p", "r", "s", AreaScope.Core, null, 61, 14, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);
        SessionHeroKitItem Item(int prototype, int weight) => new(Thing(prototype)) { Weight = new() { Weight = weight } };
        var world = AreaAiHostRebindTests.Open(heroEdit: hero => hero with { Gold = 50, Kit = [Item(Plain, 1), Item(Plain, 1), Item(Plain, 1), Item(Heavy, 1_000_000)] },
            extra: (new(Chest, SessionHolderKind.Container, false, false, [], ["ring"]), new("ring", new(Thing(Plain), 1, 0, 0, null, []), null), Row(6, 'e'), Row(7, 'd')));
        world.Session.AttachItemArtSizes((entity, _) => slabs.FirstOrDefault(slab => slab.Item == entity) is { Item: not null } slab ? (320u, (uint)slab.Rows * 32) : (32u, 32u));
        var ai = world.Build(world.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(world)]));
        var target = world.Combat.Build(world.Session, world.B).Combat!.Target;
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ApplyDamage(world.Session.Version, target, new LifeDamage { HitPoints = 10_000, PlainDeath = true }).Disposition);
        return new() { World = world, Host = new AreaInventoryHost([]) { NpcGridInsertCheck = ai.GridInsertCheck } };
    }

    private static void Refused(Loot loot, InventoryMutationResult? result, SessionInsertVerdict verdict, int message, string holder, int count)
    {
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused, (SessionInsertVerdict?)verdict), (result!.Value.Disposition, result.Value.Failure, result.Value.Verdict));
        CollectionAssert.AreEqual(new[] { message }, loot.Read(), "the line the player reads, once");
        Assert.AreEqual(count, loot.Count(holder), "nothing entered the holder");
    }

    [TestMethod]
    public void A_dead_body_refuses_what_it_cannot_carry_and_the_item_stays_with_the_hero()
    {
        using var loot = Open();
        var version = loot.Session.Version;
        Refused(loot, loot.Give(loot.Body, "kit:4"), SessionInsertVerdict.TooHeavy, GameSessionOwner.TooHeavyMessage, loot.Body, 0);
        Refused(loot, loot.Ask(loot.Body, "kit:4"), SessionInsertVerdict.TooHeavy, GameSessionOwner.TooHeavyMessage, loot.Body, 0);
        Assert.AreEqual((version, string.Join(" ", Kit)), (loot.Session.Version, loot.Held()));
        Assert.IsNull(loot.Ask(loot.Body, "kit:1"));
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(loot.Body, "kit:1").Disposition);
        Assert.AreEqual((1, 0), (loot.Count(loot.Body), loot.Read().Length));
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, "kit:4").Disposition, "a container asks no weight");
    }

    [TestMethod]
    public void A_full_body_and_a_full_container_refuse_and_the_item_stays_with_the_hero()
    {
        foreach (var (body, rows) in new[] { (true, 12), (false, 95) })
        {
            using var loot = Open(("kit:1", rows), ("ring", 1));
            var holder = body ? loot.Body : Chest;
            Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(holder, "kit:1").Disposition, "the slab fits exactly");
            var (version, count) = (loot.Session.Version, loot.Count(holder));
            Refused(loot, loot.Give(holder, "kit:2"), SessionInsertVerdict.NoRoom, GameSessionOwner.NoRoomMessage, holder, count);
            Refused(loot, loot.Ask(holder, "kit:2"), SessionInsertVerdict.NoRoom, GameSessionOwner.NoRoomMessage, holder, count);
            Assert.AreEqual((version, "kit:2 kit:3 kit:4"), (loot.Session.Version, loot.Held()));
        }
    }

    [TestMethod]
    public void A_full_junk_pile_refuses_and_a_no_drop_item_is_named_before_the_weight()
    {
        using var loot = Open(("kit:1", 48), ("kit:2", 48));
        foreach (var item in Kit[..2]) Assert.AreEqual(GameSessionDisposition.Changed, loot.Session.DropHeroItem(loot.Session.Version, item, Move(Thing(Plain))).Disposition);
        var pile = loot.Session.QueryJunkPiles().Single().Entity;
        int Piled() => loot.Session.QueryMapInventory(loot.Session.QueryActor().Map)!.JunkPiles.Single().Items.Count;
        var moves = new SessionGridMoveItem?[] { Move(Thing(Plain)), Move(Thing(Plain)), Move(Thing(Plain)), Move(Thing(Heavy)) with { NoDrop = true } };
        InventoryMutationResult Give(string item) => AreaLootMoves.Give(loot.Session, loot.Host, pile, item, moves, null);
        Assert.AreEqual(SessionInsertVerdict.NoRoom, Give("kit:3").Verdict);
        Assert.AreEqual(SessionInsertVerdict.NoRoom, loot.Ask(pile, "kit:3")!.Value.Verdict);
        CollectionAssert.AreEqual(new[] { GameSessionOwner.NoRoomMessage, GameSessionOwner.NoRoomMessage }, loot.Read());
        Assert.AreEqual(GameSessionFailure.ItemNotDroppable, Give("kit:4").Failure);
        loot.Session.AttachItemNoDrop(prototype => prototype == Heavy);
        Assert.AreEqual(GameSessionFailure.ItemNotDroppable, loot.Give(loot.Body, "kit:4").Failure, "a drag: the no-drop flag before the weight");
        CollectionAssert.AreEqual(new[] { GameSessionOwner.NoDropMessage, GameSessionOwner.NoDropMessage }, loot.Read());
        Refused(loot, loot.Ask(loot.Body, "kit:4"), SessionInsertVerdict.TooHeavy, GameSessionOwner.TooHeavyMessage, loot.Body, 0);
        Assert.AreEqual((2, "kit:3 kit:4"), (Piled(), loot.Held()));
    }

    [TestMethod]
    public void Coins_and_ammunition_are_asked_by_a_right_release_with_the_whole_stack()
    {
        using var loot = Open(("kit:1", 95), ("ring", 1), ("kit:2", 12));
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, "kit:1").Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(loot.Body, "kit:2").Disposition);
        foreach (var holder in new[] { Chest, loot.Body })
        {
            var count = loot.Count(holder);
            Refused(loot, loot.Ask(holder, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind), SessionInsertVerdict.NoRoom, GameSessionOwner.NoRoomMessage, holder, count);
            Refused(loot, loot.Ask(holder, "made:9", new(SessionItemType.Ammo, Bullet, 3301, 33301)), SessionInsertVerdict.NoRoom, GameSessionOwner.NoRoomMessage, holder, count);
        }
        using var roomy = Open(("kit:1", 94), ("ring", 1), ("kit:2", 1));
        foreach (var item in Kit[..1]) Assert.AreEqual(GameSessionDisposition.Changed, roomy.Give(Chest, item).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.GiveStack(roomy.Session, roomy.Host, Chest, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind, 10).Disposition);
        roomy.Session.AttachItemArtSizes((entity, _) => entity == "ring" ? (320u, 32u) : entity == "kit:1" ? (320u, 3040u) : (32u, 32u));
        Assert.IsNotNull(roomy.Ask(Chest, "kit:3"), "the grid is full now");
        Assert.IsNull(roomy.Ask(Chest, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind), "coins join the pile that is there");
    }

    [TestMethod]
    public void The_window_names_the_holder_as_the_one_that_refused()
    {
        InventoryMutationResult Result(SessionInsertVerdict verdict) => new(GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused, null, verdict, default);
        Assert.AreEqual("not moved: the holder cannot carry that much weight", AreaLootMoves.GivenText(Result(SessionInsertVerdict.TooHeavy), "Axe"));
        Assert.AreEqual("not moved: the holder has no free room", AreaLootMoves.GivenText(Result(SessionInsertVerdict.NoRoom), "Axe"));
        Assert.AreEqual("put Axe into the holder", AreaLootMoves.GivenText(new(GameSessionDisposition.Changed, GameSessionFailure.None, "kit:1", null, default), "Axe"));
    }
}
