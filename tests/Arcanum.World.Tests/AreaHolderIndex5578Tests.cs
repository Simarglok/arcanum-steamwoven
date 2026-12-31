using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-5578: the lists of NPCs and containers <see cref="AreaCombatHost"/> keeps are read again when something they are listed by changes (<see cref="GameSessionOwner.QueryHolderListVersion"/>), for nothing else, and always equal
/// a full reading. Invented rows, no original data.</summary>
[TestClass]
public sealed class AreaHolderIndex5578Tests
{
    private static readonly SessionMapId Home = new(1), Far = new(9);
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    private static readonly SessionItemKind Coins = new(SessionItemType.Gold, 9056, 3200, 33200), Arrows = new(SessionItemType.Ammo, 1500, 1500, 31500), Junk = new(SessionItemType.Generic, 15199, 6000, 6001),
        Rings = new(SessionItemType.KeyRing, 10057, 7000, 7001), Keys = new(SessionItemType.Key, 10056, 7002, 7003);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, index.ToString("x64"), 100);
    private static string Id(int index) => "oid:" + Key(index).ObjectIdSha256;

    // The home map: an archer with a bow in its hand, arrows and a club, a smith with coins and a cog, a chest with a crate and an apple, a stone, a key and more arrows on the ground, a key ring with the smith. The far map: a guard with a key-like trinket and a box.
    private static readonly string Archer = Id(1), Smith = Id(2), Chest = Id(3), Bow = Id(4), Quiver = Id(5), Club = Id(6), Purse = Id(7), Cog = Id(8), Crate = Id(9), Apple = Id(10), Stone = Id(11), Loose = Id(12),
        Guard = Id(13), Box = Id(14), Trinket = Id(15), Tin = Id(16), Stranger = Id(17), Ring = Id(18), Key7 = Id(19);

    private static AreaObjectRecord Row(int index, int type) => new(Key(index), 0, type, 1000 + index, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true);

    private static SessionSeedItem Item(string entity, SessionItemKind kind, CellCoord? cell = null, int location = 0, int? units = null, int width = 1) =>
        new(entity, new(kind, 1, 2, location, units, []) { AmmoType = kind.Type == SessionItemType.Ammo ? 0 : null, InventoryWidth = width, KeyId = kind.Type == SessionItemType.Key ? 7 : null }, cell);

    private static AreaInventoryMap Map(SessionMapId map, SessionSeedHolder[] holders, SessionSeedItem[] items, bool window = false)
    {
        var rows = new Dictionary<string, AreaObjectRecord>();
        for (var index = 1; index <= 19; index++)
        {
            var entity = Id(index);
            if (holders.FirstOrDefault(holder => holder.Entity == entity) is { } holder) rows[entity] = Row(index, (int)holder.Kind);
            else if (items.FirstOrDefault(item => item.Entity == entity) is { } item) rows[entity] = Row(index, (int)item.Facts.Kind.Type);
        }
        return new(map.RuntimeMap, new(holders, items) { Window = window }, rows);
    }

    private static SessionSeedHolder Holder(string entity, SessionHolderKind kind, params string[] items) => new(entity, kind, false, false, [], items);

    private static AreaInventoryMap HomeMap() => Map(Home,
        [Holder(Archer, SessionHolderKind.Npc, Bow, Quiver, Club), Holder(Smith, SessionHolderKind.Npc, Purse, Cog, Ring), Holder(Chest, SessionHolderKind.Container, Crate, Apple)],
        [
            Item(Bow, new(SessionItemType.Weapon, 3901, 2901, 32901), location: (int)EquipmentSlot.Weapon), Item(Quiver, Arrows, units: 20), Item(Club, new(SessionItemType.Weapon, 3001, 2001, 32001), location: 5),
            Item(Purse, Coins, units: 50), Item(Cog, Junk, location: 7), Item(Crate, Junk, location: 40, width: 2), Item(Apple, Junk, location: 3), Item(Stone, Junk, new CellCoord(30, 30)), Item(Loose, Arrows, new CellCoord(31, 30), units: 9),
            Item(Ring, Rings, location: 11), Item(Key7, Keys, new CellCoord(32, 30)),
        ], window: true);

    private static AreaInventoryMap FarMap() => Map(Far, [Holder(Guard, SessionHolderKind.Npc, Trinket), Holder(Box, SessionHolderKind.Container, Tin)], [Item(Trinket, Junk, location: 9), Item(Tin, Junk, location: 9)]);

    private static (AreaCombatHost Combat, AreaInventoryHost Inventory) Host()
    {
        var inventory = new AreaInventoryHost([HomeMap(), FarMap()]);
        return (new(inventory), inventory);
    }

    private static GameSessionOwner Session(out AreaCombatHost combat)
    {
        var session = ConversationSessionFixture.CreateWithHero();
        (combat, var inventory) = Host();
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        return session;
    }

    // Everything a list shows of each holder and item, with the two indexes from item to holder.
    private static string Lists(AreaCombatHost combat, GameSessionOwner session, int map)
    {
        var (holders, npcItems) = combat.HolderIndex(session, map);
        return string.Join("\n", holders.Values.Select(Listed)) + "\nnpc " + string.Join(" ", npcItems) + "\ncontainer " + string.Join(" ", combat.ContainerItemIndex(session, map));
    }

    private static string Listed(SessionHolderInventory? holder) => holder is null ? "none"
        : $"{holder.Entity} {holder.Kind} dead={holder.Dead}: {string.Join(" ", holder.Items.Select(item => $"{item.Entity}@{item.Facts.InventoryLocation}x{item.Facts.Quantity}/{item.Facts.AmmoType}/{item.Facts.Complexity}/{item.Facts.KeyId}/{string.Join("+", item.Facts.RingKeys)}/{item.Facts.Kind}"))}";

    // The kept answers of the two hosts (one keeps whole maps, one single holders) against those of a host that never kept any.
    private static void SameAsAFullReading(AreaCombatHost whole, AreaCombatHost single, GameSessionOwner session, string why)
    {
        var fresh = Host().Combat;
        foreach (var map in new[] { Home.RuntimeMap, Far.RuntimeMap })
        {
            Assert.AreEqual(Lists(fresh, session, map), Lists(whole, session, map), $"{why}: map {map}");
            foreach (var holder in new[] { Archer, Smith, Chest, Guard, Box, Stranger })
                Assert.AreEqual(Listed(fresh.HolderNow(session, map, holder)), Listed(single.HolderNow(session, map, holder)), $"{why}: holder {holder} of map {map}");
        }
    }

    private static SessionLifeTarget Life(string npc) => SessionLifeTarget.Critter(npc, new LifeFacts
    {
        HitPointPoints = 10, FatiguePoints = 10, Level = 1, Strength = 8, PoisonedStrength = [8, 8, 8], Constitution = 8, Willpower = 8, HealRate = 1, PoisonRecovery = 1,
    }, LifeState.Unharmed);

    private static GameSessionMutationResult Write(GameSessionOwner session, SessionMapId map, string entity, string property, long? value) =>
        session.ApplyChanges(session.Version, null, [new(map, MapChangeKey.ForEntity(entity, property), value)]);

    private static long Spilled(CellCoord cell) => (long)SessionObjectCondition.Destroyed | GameSessionOwner.ItemDroppedValue(cell) << 8;

    private sealed class Wields(string weapon) : ISessionRestockWorld
    {
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public RestockHolder? RestockFacts(SessionMapId map, string entity) => null;
        public string? RestockMerchant(SessionMapId map, string container) => null;
        public bool Persistent(SessionMapId map, string item) => false;
        public SessionRestockSet RestockSet(int source) => new(SessionRestockSetStatus.Unsupported, null);
        public SessionRestockItem? RestockItem(int basicPrototype) => null;
        public SessionItemKind RestockPileKind => Coins;
        public SessionInsertCheck RestockInsertCheck(SessionMapId map, string holder) => Accept;
        public SessionNpcWielder? RestockWielder(SessionMapId map, string npc) => new(new EquipmentWearer(), new EquipmentChooser { MeleeLevel = 10, BowLevel = 10, IsPc = true },
            item => item.Facts.Kind.Type != SessionItemType.Weapon && item.Entity != weapon ? null : new(item.Facts.Kind, [], false, new EquipmentItem
            {
                Kind = EquipmentItemKind.Weapon, Weapon = new EquipmentWeapon { Skill = CombatSkill.Melee, Damage = DamageRanges.None with { Normal = item.Entity == weapon ? new(20, 40) : new(1, 2) } },
            }) { Worth = item.Entity == weapon ? 500 : 1 }, (_, _, _) => true);
    }

    // Each way a list changes, by name; every one of them must change what the full reading shows.
    private static IEnumerable<(string Name, Action<GameSessionOwner> Before, Action<GameSessionOwner> Change)> Ways()
    {
        static void None(GameSessionOwner session) { }
        static void PickStone(GameSessionOwner session) => session.PickUpItem(session.Version, Stone, Accept);
        static void PickArrows(GameSessionOwner session) => session.PickUpItem(session.Version, Loose, Accept);
        static void Kill(GameSessionOwner session) => session.Kill(session.Version, Life(Archer));
        yield return ("looted from a chest", None, s => s.LootItem(s.Version, Chest, Crate, Accept));
        yield return ("taken from an NPC", None, s => s.TakeItemFromNpc(s.Version, Smith, Cog, Accept));
        yield return ("given to an NPC", PickStone, s => s.GiveItemToNpc(s.Version, Smith, Stone, Accept));
        yield return ("given to a container", PickStone, s => s.GiveItemToContainer(s.Version, Chest, Stone, Accept));
        yield return ("handed between NPCs", None, s => s.HandItemBetweenNpcs(s.Version, Smith, Archer, Cog, Accept));
        yield return ("picked up by an NPC", None, s => s.PickUpItemByNpc(s.Version, Smith, Stone, Accept));
        yield return ("a key put on an NPC's ring", None, s => s.PickUpItemByNpc(s.Version, Smith, Key7, Accept));
        yield return ("a key given with no ring", s => s.PickUpItem(s.Version, Key7, Accept), s => s.GiveItemToNpc(s.Version, Archer, Key7, Accept));
        yield return ("made for an NPC", None, s => s.AddItemToNpc(s.Version, Smith, Junk, Accept));
        yield return ("destroyed in an NPC's list", None, s => s.RemoveItemFromNpc(s.Version, Smith, Cog));
        yield return ("arrows spent", None, s => s.SpendAmmo(s.Version, new SessionAmmoHolder(Archer), 0, 3));
        yield return ("arrows given", PickArrows, s => s.GiveAmmoToNpc(s.Version, Smith, Loose, 4, Arrows, Accept));
        yield return ("coins taken", None, s => s.TakeGoldFromNpc(s.Version, Smith, 10));
        yield return ("coins given", None, s => s.GiveGoldToNpcFromNothing(s.Version, Smith, 7, Coins, Accept));
        yield return ("another weapon wielded", None, s => s.RewieldNpc(s.Version, Archer, true, new Wields(Club)));
        yield return ("a list arranged", None, s => s.ArrangeHolderGrid(s.Version, Chest));
        yield return ("an item dropped by a critical", None, s => Write(s, Home, Bow, GameSessionOwner.ItemDroppedProperty, GameSessionOwner.ItemDroppedValue(new(40, 40))));
        yield return ("a dropped item back in the list", s => Write(s, Home, Bow, GameSessionOwner.ItemDroppedProperty, GameSessionOwner.ItemDroppedValue(new(40, 40))), s => Write(s, Home, Bow, GameSessionOwner.ItemDroppedProperty, null));
        yield return ("a container spilled", None, s => Write(s, Home, Chest, GameSessionOwner.ObjectConditionProperty, Spilled(new(41, 40))));
        yield return ("an NPC killed", None, Kill);
        yield return ("an NPC raised", Kill, s => s.Heal(s.Version, Life(Archer), new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }));
        yield return ("a critter created", None, s => s.CreateSummonedCritter(s.Version, 28359, Home, new(35, 35), null, null));
        yield return ("a created critter gone", s => s.CreateSummonedCritter(s.Version, 28359, Home, new(35, 35), null, null), s => s.DestroyCreatedObject(s.Version, s.QueryCreatedObjects(Home).Single().Entity));
        yield return ("a holder of another window", None, s => s.AttachWindowHolder(Home, new([Holder(Stranger, SessionHolderKind.Npc)], []) { Window = true }, Stranger));
        yield return ("the map's lists attached anew", None, s => s.AttachMapInventory(Home, new([Holder(Smith, SessionHolderKind.Npc)], []) { Window = true }));
    }

    [TestMethod]
    public void Each_way_a_list_changes_is_seen_at_once()
    {
        foreach (var (name, before, change) in Ways())
        {
            using var session = Session(out var whole);
            var single = Host().Combat;
            before(session);
            SameAsAFullReading(whole, single, session, $"before {name}");
            var was = Lists(Host().Combat, session, Home.RuntimeMap);
            var version = session.QueryHolderListVersion();
            change(session);
            Assert.AreNotEqual(was, Lists(Host().Combat, session, Home.RuntimeMap), $"{name}: the change took place");
            Assert.AreNotEqual(version, session.QueryHolderListVersion(), $"{name}: the version moved");
            SameAsAFullReading(whole, single, session, name);
        }
    }

    // In play a move writes the item's slot too, so another store's count hides a missing one; a holder without room for slots writes none.
    [TestMethod]
    public void The_lists_and_the_given_records_count_their_own_writes()
    {
        var items = new InventoryDomain();
        void Counts(string what, Action change)
        {
            var before = items.HolderWrites;
            change();
            Assert.AreNotEqual(before, items.HolderWrites, what);
        }
        Counts("added to an NPC", () => items.AddToNpc(Archer, new(Cog, Junk)));
        Counts("added to a container", () => items.AddToContainer(Chest, new(Apple, Junk)));
        Counts("its complexity learnt", () => items.LearnComplexity(new SessionMadeItem(Cog, Junk), 30));
        Counts("its origin remembered", () => items.RememberOrigin(Cog, Home));
        Counts("its origin forgotten", () => items.Hero.TakeGiven(Cog));
        Counts("taken from the NPC", () => items.RemoveFromNpc(Cog));
        Counts("taken from the container", () => items.RemoveFromNpc(Apple));
        Counts("a key's number kept", () => items.Weigh(Key7, new SessionItemWeight(1, 0) { KeyId = 7 }));
        Counts("another number", () => items.Weigh(Key7, new SessionItemWeight(1, 0) { KeyId = 8 }));
        Counts("the number forgotten", () => items.ForgetScriptsAndWeight(Key7));
        Counts("a key on a ring", () => items.PutOnRing(Ring, 7));
        Counts("a second one", () => items.PutOnRing(Ring, 7));
        Counts("the ring copied", () => items.CopyRing(Ring, Stone));
        Counts("the ring gone", () => items.ForgetStack(Stone));
        items.EmptyRingInto(Ring, Stone);
        Assert.AreEqual((0, 2), (items.KeysOn(Ring).Count, items.KeysOn(Stone).Count));
        var none = items.HolderWrites;
        items.Weigh(Cog, new SessionItemWeight(5, 0));
        items.ForgetScriptsAndWeight(Cog);
        Assert.IsFalse(items.RemoveFromNpc(Cog));
        Assert.IsNull(items.Hero.TakeGiven(Cog));
        items.ForgetSlot(Cog);
        items.ForgetHolder(Archer);
        items.ForgetStack(Cog);
        Assert.AreEqual(none, items.HolderWrites, "nothing was there to change");
    }

    [TestMethod]
    public void A_change_of_anything_else_reads_no_list_again()
    {
        using var session = Session(out var combat);
        var npc = combat.HolderIndex(session, Home.RuntimeMap);
        combat.HolderIndex(session, Far.RuntimeMap);
        var (reads, version, revision) = (combat.HolderReads, session.QueryHolderListVersion(), session.Version.Revision);
        foreach (var (entity, property) in new[] { (Archer, "npc.cell"), (Archer, "use.lf"), (Archer, "scr19.counters"), (Archer, "npc.faction"), (Chest, "object.damage"), (Chest, "lock.flags"), (Smith, "obj.off"), (Smith, "npc.map") })
            Assert.AreEqual(GameSessionDisposition.Changed, Write(session, Home, entity, property, 1).Disposition, property);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, Life(Archer), new LifeDamage { HitPoints = 2 }).Disposition, "a wound");
        Assert.AreEqual(GameSessionDisposition.Changed, session.Heal(session.Version, Life(Archer), new LifeHeal { HitPoints = 1 }).Disposition, "a healing");
        session.ApplyChanges(session.Version, new ActorPlacement(Far, new(12, 12), session.QueryActor().Facing), []);
        Assert.IsTrue(session.Version.Revision >= revision + 11, "the session moved each time");
        Assert.AreEqual(version, session.QueryHolderListVersion());
        Assert.AreSame(npc.Holders, combat.HolderIndex(session, Home.RuntimeMap).Holders);
        combat.HolderIndex(session, Far.RuntimeMap);
        Assert.AreEqual(reads, combat.HolderReads, "no list was read again");
    }

    [TestMethod]
    public void The_same_created_critters_given_again_read_no_list_and_another_set_does()
    {
        using var session = Session(out _);
        var (combat, inventory) = Host();
        AreaInventoryMap Made(int index) => Map(Home, [Holder(Id(index), SessionHolderKind.Npc)], []);
        AreaInventoryMap first = Made(16), second = Made(17);
        bool Read(params AreaInventoryMap[] created)
        {
            var before = combat.HolderReads;
            inventory.Resolver.SetCreated(created);
            var holders = combat.HolderIndex(session, Home.RuntimeMap).Holders;
            foreach (var made in created) Assert.IsTrue(holders.ContainsKey(made.Seed.Holders[0].Entity));
            Assert.AreEqual(3 + created.Length, holders.Count);
            return combat.HolderReads != before;
        }
        Assert.IsTrue(Read(first));
        Assert.IsFalse(Read(first), "the host gives the set again in every frame the session moved");
        Assert.IsTrue(Read(first, second), "one more");
        Assert.IsFalse(Read(first, second));
        Assert.IsTrue(Read(second), "one gone");
        Assert.IsTrue(Read(Made(17)), "its row built anew");
        Assert.IsTrue(Read(), "none left");
        Assert.IsFalse(Read());
    }

    [TestMethod]
    public void A_map_asked_about_before_its_lists_are_attached_is_asked_again()
    {
        using var session = ConversationSessionFixture.CreateWithHero();
        var (combat, inventory) = Host();
        Assert.AreEqual(0, combat.HolderIndex(session, Home.RuntimeMap).Holders.Count, "nothing is attached");
        Assert.IsNull(combat.HolderNow(session, Home.RuntimeMap, Archer));
        var reads = combat.HolderReads;
        combat.HolderIndex(session, Home.RuntimeMap);
        Assert.AreEqual(reads, combat.HolderReads, "once per revision");
        Write(session, Home, Archer, "npc.faction", 1);
        combat.HolderIndex(session, Home.RuntimeMap);
        Assert.AreEqual(reads + 1, combat.HolderReads, "a map without lists is asked again when the session moved");
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(3, combat.HolderIndex(session, Home.RuntimeMap).Holders.Count);
        Assert.IsNotNull(combat.HolderNow(session, Home.RuntimeMap, Archer));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void After_a_long_series_of_random_moves_deaths_loads_and_map_changes_the_kept_lists_equal_a_full_reading(int seed)
    {
        var random = new Random(seed);
        var session = Session(out var whole);
        var single = Host().Combat;
        var changes = 0;
        try
        {
            for (var step = 0; step < 2500; step++)
            {
                var why = $"seed {seed} step {step}";
                T Any<T>(params T[] of) => of[random.Next(of.Length)];
                var here = session.QueryActor().Map;
                var (npc, other) = here == Home ? (Any(Archer, Smith), Any(Archer, Smith)) : (Guard, Guard);
                var box = here == Home ? Chest : Box;
                string Of(string holder) => session.QueryMapHolder(here, holder) is { Items.Count: > 0 } held ? held.Items[random.Next(held.Items.Count)].Entity : Cog;
                string Own() => session.QueryPcInventory().Select(item => item.Entity).Concat(session.QueryMadeItems().Select(item => item.Entity)).ToArray() is { Length: > 0 } own ? own[random.Next(own.Length)] : Stone;
                string Lying() => session.QueryMapInventory(here) is { Ground.Count: > 0 } view ? view.Ground[random.Next(view.Ground.Count)].Item.Entity : Stone;
                var version = session.QueryHolderListVersion();
                switch (random.Next(26))
                {
                    case 0: session.LootItem(session.Version, box, Of(box), Accept); break;
                    case 1: session.TakeItemFromNpc(session.Version, npc, Of(npc), Accept); break;
                    case 2: session.GiveItemToNpc(session.Version, npc, Own(), Accept); break;
                    case 3: session.GiveItemToContainer(session.Version, box, Own(), Accept); break;
                    case 4: session.HandItemBetweenNpcs(session.Version, npc, other, Of(npc), Accept); break;
                    case 5: session.PickUpItemByNpc(session.Version, npc, Lying(), Accept); break;
                    case 6: session.PickUpItem(session.Version, Lying(), Accept); break;
                    case 7: if (session.QueryMadeItems().Count + session.QueryNpcInventory(npc).Count < 12) session.AddItemToNpc(session.Version, npc, Junk, Accept); break;
                    case 8: if (random.Next(4) == 0) session.RemoveItemFromNpc(session.Version, npc, Of(npc)); break;
                    case 9: session.SpendAmmo(session.Version, new SessionAmmoHolder(npc), 0, 1); break;
                    case 10: session.TakeAmmoFromNpc(session.Version, npc, Of(npc), 1, Arrows, Accept); break;
                    case 11: session.GiveAmmoToNpc(session.Version, npc, Own(), 1, Arrows, Accept); break;
                    case 12: session.TakeGoldFromNpc(session.Version, npc, 1); break;
                    case 13: session.GiveGoldToNpc(session.Version, npc, 1, Coins, Accept); break;
                    case 14: session.GiveGoldToNpcFromNothing(session.Version, npc, 2, Coins, Accept); break;
                    case 15: session.RewieldNpc(session.Version, npc, random.Next(2) == 0, new Wields(Of(npc))); break;
                    case 16: session.ArrangeHolderGrid(session.Version, Any(npc, box)); break;
                    case 17: Write(session, here, Any(Bow, Cog, Trinket, Tin, Apple), GameSessionOwner.ItemDroppedProperty, random.Next(3) == 0 ? GameSessionOwner.ItemDroppedValue(new(random.Next(50), 40)) : null); break;
                    case 18: Write(session, here, box, GameSessionOwner.ObjectConditionProperty, random.Next(4) == 0 ? Spilled(new(random.Next(50), 41)) : null); break;
                    case 19: if (random.Next(2) == 0) session.Kill(session.Version, Life(npc)); else session.Heal(session.Version, Life(npc), new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }); break;
                    case 20: session.ApplyDamage(session.Version, Life(npc), new LifeDamage { HitPoints = random.Next(1, 30) }); break;
                    case 21: if (session.QueryCreatedObjects(here).Count < 4) session.CreateSummonedCritter(session.Version, 28359, Any(Home, Far), new(35, 35), null, null); break;
                    case 22: if (session.QueryCreatedObjects(here) is { Count: > 0 } made) session.DestroyCreatedObject(session.Version, made[random.Next(made.Count)].Entity); break;
                    case 23: Write(session, here, npc, Any("npc.cell", "use.lf", "npc.faction", "obj.off"), random.Next(4)); break;
                    case 24: session.ApplyChanges(session.Version, new ActorPlacement(here == Home ? Far : Home, new(random.Next(30), random.Next(30)), session.QueryActor().Facing), []); break;
                    default:
                        if (random.Next(8) != 0) break;
                        var loaded = ConversationSessionFixture.SaveAndLoad(session);
                        session.Dispose();
                        session = loaded;
                        // The host asks about the loaded session before its maps are attached, and after.
                        if (random.Next(2) == 0) { whole.HolderIndex(session, Home.RuntimeMap); single.HolderNow(session, Home.RuntimeMap, Archer); }
                        Assert.AreEqual(GameSessionFailure.None, Host().Inventory.Attach(session), why);
                        break;
                }
                if (session.QueryHolderListVersion() != version) changes++;
                if (random.Next(3) == 0) continue; // several changes may come between two questions
                SameAsAFullReading(whole, single, session, why);
            }
            Assert.IsTrue(changes > 500, $"{changes} steps changed a list");
        }
        finally { session.Dispose(); }
    }
}
