using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// The loot window's moves name the session's call for each kind of holder: a body, a container and a junk pile the session made. Entities and numbers are invented.
[TestClass]
public sealed partial class AreaLootMovesTests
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
    private static SessionItemKind Thing(int prototype) => new(SessionItemType.Weapon, prototype, 5600, 100);

    // The named items are as wide as a grid and as high as asked; a gold pile takes a row, every other item one cell.
    private static Loot Open(params (string Item, int Rows)[] slabs) => OpenWith(Thing(Plain), slabs);
    private static Loot OpenWith(SessionItemKind ring, params (string Item, int Rows)[] slabs) => OpenBody(ring, dead: true, slabs);

    private static Loot OpenBody(SessionItemKind ring, bool dead, (string Item, int Rows)[] slabs)
    {
        AreaObjectKey Key(int index, char id) => new(new string('a', 64), 1, AreaSourceKind.Static, 1, index, index * 100L, new string(id, 64), 100);
        AreaObjectRecord Row(int index, char id) => new(Key(index, id), 0, 2, 9999, "p", "p", "r", "s", AreaScope.Core, null, 61, 14, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);
        SessionHeroKitItem Item(int prototype, int weight) => new(Thing(prototype)) { Weight = new() { Weight = weight } };
        var world = AreaAiHostRebindTests.Open(heroEdit: hero => hero with { Gold = 50, Kit = [Item(Plain, 1), Item(Plain, 1), Item(Plain, 1), Item(Heavy, 1_000_000)] },
            extra: (new(Chest, SessionHolderKind.Container, false, false, [], ["ring"]), new("ring", new(ring, 1, 0, 0, ring.Type == SessionItemType.Ammo ? 20 : null, []) { AmmoType = ring.Type == SessionItemType.Ammo ? 0 : null }, null), Row(6, 'e'), Row(7, 'd')));
        world.Session.AttachItemArtSizes((entity, kind) => kind.Type == SessionItemType.Gold ? (320u, 32u) : slabs.FirstOrDefault(slab => slab.Item == entity) is { Item: not null } slab ? (320u, (uint)slab.Rows * 32) : (32u, 32u));
        var ai = world.Build(world.Scene(0, AreaAiHostRebindTests.Sector(0, 0), [AreaAiHostRebindTests.NpcA(world)]));
        var target = world.Combat.Build(world.Session, world.B).Combat!.Target;
        if (dead) Assert.AreEqual(GameSessionDisposition.Changed, world.Session.ApplyDamage(world.Session.Version, target, new LifeDamage { HitPoints = 10_000, PlainDeath = true }).Disposition);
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
    public void Coins_join_the_pile_of_a_full_body_and_of_a_full_junk_pile()
    {
        using var loot = Open(("kit:1", 11), ("kit:2", 48), ("kit:3", 47));
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.GiveStack(loot.Session, loot.Host, loot.Body, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind, 10).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(loot.Body, "kit:1").Disposition);
        foreach (var item in Kit[1..3]) Assert.AreEqual(GameSessionDisposition.Changed, loot.Session.DropHeroItem(loot.Session.Version, item, Move(Thing(Plain))).Disposition);
        var pile = loot.Session.QueryJunkPiles().Single().Entity;
        var asked = loot.Ask(pile, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind);
        Assert.IsNull(asked, "one row is free");
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.GiveStack(loot.Session, loot.Host, pile, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind, 10).Disposition);
        foreach (var holder in new[] { loot.Body, pile })
        {
            Assert.AreEqual(SessionInsertVerdict.NoRoom, loot.Ask(holder, "made:9", Thing(Plain))?.Verdict, "the grid is full");
            Assert.IsNull(loot.Ask(holder, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind), "the coins need no place");
        }
    }

    [TestMethod]
    public void A_key_for_a_body_with_a_key_ring_needs_neither_weight_nor_room()
    {
        using var loot = OpenWith(new(SessionItemType.KeyRing, 7004, 5600, 100), ("ring", 1), ("kit:1", 11));
        var key = new SessionInventoryItem("made:9", new(new(SessionItemType.Key, 7003, 5600, 100), 1_000_000, 0, -1, null, []));
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, "kit:4").Disposition, "the hero can carry again");
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(loot.Body, "kit:1").Disposition);
        var check = loot.Host.NpcGridInsertCheck!(loot.Body)!;
        Assert.AreEqual((SessionInsertVerdict.TooHeavy, true), (check(key), loot.Session.QueryHolderRoom(loot.Body, key)));
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.Take(loot.Session, loot.Host, Chest, "ring").Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(loot.Body, "ring").Disposition);
        Assert.AreEqual((SessionInsertVerdict.Accepted, true), (check(key), loot.Session.QueryHolderRoom(loot.Body, key)), "the grid is full and the body cannot carry it");
        Assert.AreEqual((SessionInsertVerdict.Accepted, SessionInsertVerdict.NoRoom), (check(key), check(new("made:9", new(Thing(Plain), 0, 0, -1, null, [])))));
    }

    [TestMethod]
    public void A_worn_item_the_body_cannot_carry_stays_worn()
    {
        using var loot = Open();
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, "kit:4").Disposition, "the hero can move again");
        var refusing = new AreaInventoryHost([]) { NpcGridInsertCheck = _ => _ => SessionInsertVerdict.TooHeavy };
        var sword = new EquipmentItem { Kind = EquipmentItemKind.Weapon, Weapon = new EquipmentWeapon() };
        Assert.AreEqual(GameSessionFailure.None, loot.Session.Equip(loot.Session.Version, "kit:3", EquipmentSlot.Weapon, new(Thing(Plain), [], false, sword), (_, _) => true, _ => SessionInsertVerdict.Accepted).Failure);
        loot.Read();
        Refused(loot, AreaLootMoves.Give(loot.Session, refusing, loot.Body, "kit:3", null, null), SessionInsertVerdict.TooHeavy, GameSessionOwner.TooHeavyMessage, loot.Body, 0);
        Assert.AreEqual((EquipmentSlot.Weapon, "kit:3"), loot.Session.QueryEquipment().Worn.Select(worn => (worn.Slot, worn.Entity)).Single());
    }

    // The refused take: the line of a drag, the line of a right release under these rules, both read apart.
    private static (int[] Drag, int[] Right) TakeBothWays(Loot loot, RuleMode mode, string holder, string item, SessionInsertVerdict verdict)
    {
        loot.Session.SelectRules(mode);
        var (version, count) = (loot.Session.Version, loot.Count(holder));
        var drag = AreaLootMoves.Take(loot.Session, loot.Host, holder, item);
        var read = loot.Read();
        var right = AreaLootMoves.TakeRefusedBeforeLift(loot.Session, loot.Host, holder, item);
        Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused, (SessionInsertVerdict?)verdict), (right!.Value.Disposition, right.Value.Failure, right.Value.Verdict));
        Assert.AreEqual(GameSessionDisposition.Rejected, drag.Disposition);
        Assert.AreEqual((version, count), (loot.Session.Version, loot.Count(holder)), "nothing moved");
        return (read, loot.Read());
    }

    [TestMethod]
    public void A_take_the_hero_is_too_weak_for_shows_the_line_once_and_a_right_release_none_under_Original()
    {
        using var loot = Open();
        foreach (var item in new[] { "kit:4", "kit:1" }) Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, item).Disposition);
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            var (drag, right) = TakeBothWays(loot, mode, Chest, "kit:4", SessionInsertVerdict.TooHeavy);
            CollectionAssert.AreEqual(new[] { GameSessionOwner.TooHeavyMessage }, drag, $"{mode}: the drag");
            CollectionAssert.AreEqual(mode == RuleMode.Original ? [] : new[] { GameSessionOwner.TooHeavyMessage }, right, $"{mode}: the right release");
        }
        Assert.IsNull(AreaLootMoves.TakeRefusedBeforeLift(loot.Session, loot.Host, Chest, "kit:1"), "a light thing may go on");
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.Take(loot.Session, loot.Host, Chest, "kit:1").Disposition);
        Assert.AreEqual(0, loot.Read().Length, "a take that succeeds says nothing");
    }

    [TestMethod]
    public void A_take_without_room_and_one_of_a_no_drop_item_show_their_lines()
    {
        using var loot = Open(("kit:1", 12));
        foreach (var item in new[] { "kit:1", "kit:3", "kit:4" }) Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, item).Disposition);
        var (drag, right) = TakeBothWays(loot, RuleMode.Original, Chest, "kit:1", SessionInsertVerdict.NoRoom);
        CollectionAssert.AreEqual(new[] { GameSessionOwner.NoRoomMessage }, drag);
        Assert.AreEqual(0, right.Length);
        loot.Session.AttachItemNoDrop(prototype => prototype == Heavy);
        (drag, right) = TakeBothWays(loot, RuleMode.Original, Chest, "kit:4", SessionInsertVerdict.TooHeavy);
        CollectionAssert.AreEqual(new[] { GameSessionOwner.NoDropMessage }, drag, "a drag asks the flag before the weight");
        Assert.AreEqual(0, right.Length, "a right release asks the weight first");
        loot.Session.AttachItemNoDrop(prototype => prototype == Plain);
        Assert.IsNull(AreaLootMoves.TakeRefusedBeforeLift(loot.Session, loot.Host, Chest, "kit:3"), "the insert check does not ask the flag");
        Assert.AreEqual(GameSessionFailure.ItemNotDroppable, AreaLootMoves.Take(loot.Session, loot.Host, Chest, "kit:3").Failure);
        CollectionAssert.AreEqual(new[] { GameSessionOwner.NoDropMessage }, loot.Read(), "so the move refuses it with its line");
    }

    [TestMethod]
    public void Take_all_is_silent_about_weight_and_room_and_names_a_no_drop_item()
    {
        using var loot = Open(("kit:1", 12));
        foreach (var item in new[] { "kit:1", "kit:3", "kit:4" }) Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, item).Disposition);
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            loot.Session.SelectRules(mode);
            Assert.AreEqual(SessionInsertVerdict.NoRoom, AreaLootMoves.TakeOfAll(loot.Session, loot.Host, Chest, new("kit:1", "slab")).Verdict);
            Assert.AreEqual(SessionInsertVerdict.TooHeavy, AreaLootMoves.TakeOfAll(loot.Session, loot.Host, Chest, new("kit:4", "heavy")).Verdict);
            Assert.AreEqual(0, loot.Read().Length, $"{mode}");
        }
        loot.Session.AttachItemNoDrop(prototype => prototype == Plain);
        Assert.AreEqual(GameSessionFailure.ItemNotDroppable, AreaLootMoves.TakeOfAll(loot.Session, loot.Host, Chest, new("kit:3", "bound")).Failure);
        CollectionAssert.AreEqual(new[] { GameSessionOwner.NoDropMessage }, loot.Read());
        loot.Session.AttachItemNoDrop(_ => false);
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.TakeOfAll(loot.Session, loot.Host, Chest, new("kit:3", "ring")).Disposition);
    }

    [TestMethod]
    public void Coins_without_room_stay_on_a_right_release_and_Take_all_and_lie_on_the_tile_with_the_line_on_a_drag()
    {
        using var loot = Open(("kit:2", 12));
        foreach (var item in new[] { "kit:1", "kit:3", "kit:4" }) Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, item).Disposition);
        // The slab is the hero's only item, laid anew as high as the grid once the coins are gone.
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.GiveStack(loot.Session, loot.Host, Chest, SessionHeroGrid.GoldEntity, SessionHeroGrid.GoldKind, 50).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, "kit:2").Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.Take(loot.Session, loot.Host, Chest, "kit:2").Disposition);
        loot.Read();
        var coins = loot.Session.QueryHolderItems(Chest)!.Single(item => item.Facts.Kind.Type == SessionItemType.Gold);
        loot.Session.SelectRules(RuleMode.Original);
        Assert.AreEqual(SessionInsertVerdict.NoRoom, AreaLootMoves.TakeRefusedBeforeLift(loot.Session, loot.Host, Chest, coins.Entity)?.Verdict);
        Assert.AreEqual(SessionInsertVerdict.NoRoom, AreaLootMoves.TakeOfAll(loot.Session, loot.Host, Chest, new(coins.Entity, "coins") { StackKind = coins.Facts.Kind, Units = 50 }).Verdict);
        Assert.AreEqual((0, 0), (loot.Read().Length, loot.Session.QueryGold()));
        Assert.AreEqual(GameSessionDisposition.Changed, AreaLootMoves.TakeStack(loot.Session, loot.Host, Chest, coins.Entity, coins.Facts.Kind, 50).Disposition);
        CollectionAssert.AreEqual(new[] { GameSessionOwner.NoRoomMessage }, loot.Read(), "the coins lie on the hero's tile");
        Assert.AreEqual(0, loot.Session.QueryGold());
    }

    [TestMethod]
    public void A_junk_pile_is_asked_like_any_holder()
    {
        using var loot = Open();
        Assert.AreEqual(GameSessionDisposition.Changed, loot.Give(Chest, "kit:4").Disposition);
        foreach (var item in Kit[..2]) Assert.AreEqual(GameSessionDisposition.Changed, loot.Session.DropHeroItem(loot.Session.Version, item, Move(Thing(Plain))).Disposition);
        var pile = loot.Session.QueryJunkPiles().Single().Entity;
        var refusing = new AreaInventoryHost([], _ => SessionInsertVerdict.TooHeavy);
        loot.Session.SelectRules(RuleMode.Original);
        Assert.AreEqual(SessionInsertVerdict.TooHeavy, AreaLootMoves.TakeRefusedBeforeLift(loot.Session, refusing, pile, "kit:1")?.Verdict);
        Assert.AreEqual(0, loot.Read().Length);
        Assert.AreEqual(SessionInsertVerdict.TooHeavy, AreaLootMoves.Take(loot.Session, refusing, pile, "kit:1").Verdict);
        CollectionAssert.AreEqual(new[] { GameSessionOwner.TooHeavyMessage }, loot.Read());
        Assert.IsNull(AreaLootMoves.TakeRefusedBeforeLift(loot.Session, loot.Host, pile, "kit:1"));
    }

    [TestMethod]
    public void A_right_release_in_the_steal_window_asks_the_living_victim_or_the_hero_and_a_drag_nobody()
    {
        // kit:2 finds no place in a critter's grid; kit:4 is too heavy for anybody.
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            using var loot = OpenBody(Thing(Plain), dead: false, [("kit:2", 13)]);
            loot.Session.SelectRules(mode);
            InventoryMutationResult? Asked(PickPocketDirection direction, string item, bool right) =>
                AreaPickPocket.RefusedBeforeLift(loot.Session, loot.Host, loot.Body, direction, item, Thing(item == "kit:4" ? Heavy : Plain), right);
            void Refusal(PickPocketDirection direction, string item, SessionInsertVerdict verdict, int[] lines)
            {
                var (version, count) = (loot.Session.Version, loot.Count(loot.Body));
                Assert.IsNull(Asked(direction, item, right: false), "a drag makes its attempt unasked");
                Assert.AreEqual(0, loot.Read().Length);
                Assert.AreEqual((SessionInsertVerdict?)verdict, Asked(direction, item, right: true)?.Verdict, $"{mode} {direction} {item}");
                CollectionAssert.AreEqual(lines, loot.Read(), $"{mode} {direction} {item}");
                Assert.AreEqual((version, count), (loot.Session.Version, loot.Count(loot.Body)), "nothing moved, nothing was spent");
            }
            Refusal(PickPocketDirection.Plant, "kit:2", SessionInsertVerdict.NoRoom, [GameSessionOwner.NoRoomMessage]);
            Refusal(PickPocketDirection.Plant, "kit:4", SessionInsertVerdict.TooHeavy, [GameSessionOwner.TooHeavyMessage]);
            Assert.IsNull(Asked(PickPocketDirection.Plant, "kit:1", right: true), "a light thing may be tried");
            Assert.IsNull(AreaPickPocket.RefusedBeforeLift(loot.Session, loot.Host, loot.Body, PickPocketDirection.Plant, "kit:2", null, true), "an item without facts is the attempt's to answer");
            // The victim carries the same three things now, laid in by hand: what it would refuse itself is the hero's question here.
            foreach (var item in new[] { "kit:1", "kit:2", "kit:4" })
                Assert.AreEqual(GameSessionDisposition.Changed, loot.Session.GiveItemToNpc(loot.Session.Version, loot.Body, item, _ => SessionInsertVerdict.Accepted).Disposition, item);
            loot.Read();
            var silent = mode == RuleMode.Original;
            Refusal(PickPocketDirection.Steal, "kit:2", SessionInsertVerdict.NoRoom, silent ? [] : [GameSessionOwner.NoRoomMessage]);
            Refusal(PickPocketDirection.Steal, "kit:4", SessionInsertVerdict.TooHeavy, silent ? [] : [GameSessionOwner.TooHeavyMessage]);
            Assert.IsNull(Asked(PickPocketDirection.Steal, "kit:1", right: true));
        }
        InventoryMutationResult refused = new(GameSessionDisposition.Rejected, GameSessionFailure.InsertRefused, null, SessionInsertVerdict.NoRoom, default);
        Assert.AreEqual("pick pocket: not moved: the holder has no free room", AreaPickPocket.RefusedText(refused, PickPocketDirection.Plant, "Axe"));
        StringAssert.StartsWith(AreaPickPocket.RefusedText(refused, PickPocketDirection.Steal, "Axe"), "pick pocket: not taken: ");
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
