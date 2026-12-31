using Arcanum.Data.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-DEV-072 (MIG1, TM3, FM3): <see cref="AreaCombatHost"/> answers an NPC's base record by identity, not by the shown map. Invented
/// maps, no original data: map 1 holds Virgil (a healer with a healing item) and a guard; map 2 is the shown map with one NPC. Virgil
/// travels to map 2; the session names map 1 as his home (<c>npc.map</c>). Whether this run loaded map 1 or not, his fields, build,
/// holder and worn set are the same as on map 1; a map the run never loaded is read on demand once.
/// </summary>
[TestClass]
public sealed class AreaCombatRecordTests
{
    private const int HealingPrototype = 8000;
    private static readonly SessionItemKind Healing = new(SessionItemType.Generic, HealingPrototype, 6000, 6001);
    private static readonly CellCoord HeroCell = new(14, 20);

    private static AreaObjectKey Key(int map, int index) => new(new string('a', 64), map, AreaSourceKind.Mobile, 1, index, index * 100L, (map * 100 + index).ToString("x").PadLeft(64, '0'), 100);
    private static string Entity(int map, int index) => "oid:" + Key(map, index).ObjectIdSha256;
    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
    private static AreaFieldValue Array(int slot, params long[] values) =>
        new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
    private static AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);

    // A human NPC (type 16) with every primary stat 20, level 1, 20 hit points; hit points differ by `hp` so two NPCs have unlike fields.
    private static AreaObjectRecord Npc(int map, int index, int hp = 20, int heal = 0) => new(Key(map, index), 0, 16, 28359, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20,
        Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, hp), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0), Field(37, 0), Array(38, 20, 20, 20, 20, 20, 20, 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 20, 1, 0),
            Array(39, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, heal, 0), Array(40), Array(41), Field(42, 10), Field(43, 0), Field(44, 0), Field(45, 0), Empty(46), Empty(47),
            Field(57, 0), Field(63, 0), Field(69, 0), Field(71, 0), Field(74, 10), Field(75, 10), Field(81, 0), Field(82, 0), Field(84, 0), Field(85, 0), Field(89, 0),
            Array(92),
        ], true, true, true);

    private static AreaObjectRecord Item(int map, int index) => new(Key(map, index), 0, 14, HealingPrototype, "p", "p", "r", "s",
        AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0x1), Field(38, 1), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, 0x60000000), Field(43, 0), Field(44, 0x60000000), Field(45, 0),
            Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0),
            Field(59, 0x08), Field(60, 10), Field(61, 3),
        ], true, true, true);

    // Map 1: Virgil (0, 30 hit points, holds the healing item 2) and a guard (1, 20). Virgil is the roster companion of the tests.
    private static AreaInventoryMap Home() => new(1,
        new([new SessionSeedHolder(Entity(1, 0), SessionHolderKind.Npc, false, false, [], [Entity(1, 2)]),
             new SessionSeedHolder(Entity(1, 1), SessionHolderKind.Npc, false, false, [], [])],
            [new SessionSeedItem(Entity(1, 2), new(Healing, 1, 0, 0, null, []), null)]),
        new Dictionary<string, AreaObjectRecord> { [Entity(1, 0)] = Npc(1, 0, 30, 5), [Entity(1, 1)] = Npc(1, 1), [Entity(1, 2)] = Item(1, 2) });

    // Map 2, the shown map: one NPC.
    private static AreaInventoryMap Shown() => new(2,
        new([new SessionSeedHolder(Entity(2, 0), SessionHolderKind.Npc, false, false, [], [])], []),
        new Dictionary<string, AreaObjectRecord> { [Entity(2, 0)] = Npc(2, 0, 25) });

    private sealed class Source(params AreaInventoryMap[] maps) : IMapRecordSource
    {
        public readonly List<int> Asked = [];
        public readonly List<int> AskedAround = [];
        public AreaInventoryMap? Around;

        public MapRecordsLoad LoadAround(int runtimeMap, string entity, CancellationToken token)
        {
            AskedAround.Add(runtimeMap);
            return Around is { } window && window.RuntimeMap == runtimeMap ? new(window, string.Empty) : new(null, "no other window");
        }

        public MapRecordsLoad Load(int runtimeMap, CancellationToken token)
        {
            Asked.Add(runtimeMap);
            return maps.FirstOrDefault(map => map.RuntimeMap == runtimeMap) is { } found ? new(found, string.Empty) : new(null, "unreadable");
        }
    }

    // A session on map 2 with the shown map's seed attached, and Virgil (map 1's) named as standing on map 2 (his home map's npc.map).
    private static GameSessionOwner Session(AreaInventoryHost inventory, bool travelled = true)
    {
        var identity = new GlobalFlagIdentity(new WorldId(Guid.NewGuid()), new ModuleId(Guid.NewGuid()));
        var hero = new SessionHeroDefinition(16089, CharacterRace.Human, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 0, []);
        var created = GameSessionOwner.Create(new(ConversationSessionFixture.Clock, AreaStartingHero.NewGameFlags(identity, new OwnerEpoch(Guid.NewGuid()), null),
            new(new(2), HeroCell, NeighborDirection.XPlus), Hero: hero));
        var session = created.Owner ?? throw new AssertFailedException($"session {created.Failure}");
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        if (travelled)
            Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), AreaCompanionPlacement.MapKey(Entity(1, 0)), 2).Disposition);
        return session;
    }

    // LifeFacts carries arrays, so equal facts are not equal records: compare the values the build decides.
    private static void SameFacts(Arcanum.Simulation.Combat.LifeFacts expected, Arcanum.Simulation.Combat.LifeFacts actual)
    {
        Assert.AreEqual(expected.HitPointPoints, actual.HitPointPoints);
        Assert.AreEqual(expected.FatiguePoints, actual.FatiguePoints);
        Assert.AreEqual(expected.Level, actual.Level);
        Assert.AreEqual(expected.HealRate, actual.HealRate);
        Assert.AreEqual(expected.NormalResistance, actual.NormalResistance);
    }

    // ARC-SCRIPT-4151: the shown window of map 1 lists none of Virgil's; another window of map 1 does, with his item.
    private static AreaInventoryMap ShownWindowOfHome() => new(1, new SessionMapInventorySeed([], []) { Window = true }, new Dictionary<string, AreaObjectRecord>());

    private static AreaInventoryMap VirgilsWindow() => new(1,
        new SessionMapInventorySeed(
            [new SessionSeedHolder(Entity(1, 0), SessionHolderKind.Npc, false, false, [], [Entity(1, 2)])],
            [new SessionSeedItem(Entity(1, 2), new(Healing, 1, 0, 0, null, []), null)]) { Window = true },
        new Dictionary<string, AreaObjectRecord> { [Entity(1, 0)] = Npc(1, 0, 30, 5), [Entity(1, 2)] = Item(1, 2) });

    [TestMethod]
    public void An_item_listed_by_another_window_of_a_held_map_number_answers_with_its_own_row_not_its_prototype()
    {
        var own = Arcanum.Data.Combat.CombatFieldReader.Read(Item(1, 2)).Fields!;
        var prototype = own with { Item = own.Item! with { Worth = own.Item.Worth + 77 } };
        var source = new Source { Around = VirgilsWindow() };
        var inventory = new AreaInventoryHost([ShownWindowOfHome()], records: source);
        var combat = new AreaCombatHost(inventory, _ => prototype);
        var item = new SessionInventoryItem(Entity(1, 2), new(Healing, 1, 0, 0, null, []));
        var shown = inventory.Resolver.Held(1)!;

        Assert.AreEqual(prototype.Item!.Worth, combat.ItemFields(shown, item)!.Item!.Worth, "before the window is read, the prototype answers");
        Assert.AreEqual(RecordStatus.Found, inventory.Resolver.Resolve(Entity(1, 0), 1).Status);
        Assert.IsNotNull(inventory.Resolver.Window(Entity(1, 2)));
        Assert.AreEqual(own.Item!.Worth, combat.ItemFields(shown, item)!.Item!.Worth, "the window's row answers");
        Assert.AreNotEqual(prototype.Item.Worth, own.Item.Worth);
    }

    [TestMethod]
    public void A_companion_of_a_map_this_run_never_loaded_resolves_as_it_does_on_its_home_map()
    {
        // The reference: both maps given, as a run that loaded them.
        var reference = new AreaInventoryHost([Home(), Shown()]);
        var referenceSession = Session(reference);
        var onHome = new AreaCombatHost(reference, session: () => referenceSession);

        // The run under test holds only the shown map; map 1 is read on demand.
        var source = new Source(Home());
        var inventory = new AreaInventoryHost([Shown()], records: source);
        var session = Session(inventory);
        var combat = new AreaCombatHost(inventory, session: () => session);
        var virgil = Entity(1, 0);

        Assert.IsFalse(inventory.Resolver.Holds(1));
        Assert.AreEqual(1, combat.HomeMap(virgil));
        CollectionAssert.AreEqual(new[] { 1 }, source.Asked);
        Assert.IsTrue(combat.Covers(1));

        Assert.AreEqual(onHome.Fields(1, virgil)!.Object.HitPoints, combat.Fields(virgil)!.Object.HitPoints);
        Assert.AreEqual(30, combat.Fields(virgil)!.Object.HitPoints, "Virgil's own row, not the guard's or the shown NPC's");
        Assert.IsNotNull(combat.Fields(virgil));
        var build = combat.Build(virgil);
        Assert.AreEqual(SessionCritterCombatFailure.None, build.Failure);
        SameFacts(onHome.Build(1, virgil).Combat!.Facts, build.Combat!.Facts);
        SameFacts(onHome.Build(referenceSession, 1, virgil).Combat!.Facts, combat.Build(session, virgil).Combat!.Facts);

        // His holder and the item he carries come from the home map's seed, attached to this session on first use.
        var holder = combat.Holder(session, virgil);
        Assert.IsNotNull(holder);
        CollectionAssert.AreEqual(new[] { Entity(1, 2) }, holder.Items.Select(item => item.Entity).ToArray());
        Assert.IsNotNull(session.QueryMapInventory(new(1)), "the home seed is attached");
        // Nothing in the fixture is worn: the identity question lists him (a holder of the home seed) with an empty set, as the map-keyed one.
        Assert.AreEqual(0, onHome.Worn(referenceSession, 1, virgil)!.Count);
        Assert.AreEqual(0, combat.Worn(session, virgil)!.Count);
        Assert.IsNull(combat.Worn(session, Entity(2, 5)), "an entity no map lists has no worn set");

        // The shown map's own NPC is unchanged, and the guard of map 1 resolves though he never left home.
        Assert.AreEqual(2, combat.HomeMap(Entity(2, 0)));
        Assert.AreEqual(1, combat.HomeMap(Entity(1, 1)));
        CollectionAssert.AreEqual(new[] { 1 }, source.Asked, "the home map was read once");
    }

    [TestMethod]
    public void A_carried_companions_home_is_read_and_attached_for_its_item_questions_before_anything_else_resolved_it()
    {
        // ARC-SCRIPT-3530: after a restore on another map nothing has read the home yet, and the script's item questions answer from the attached list.
        var source = new Source(Home());
        var inventory = new AreaInventoryHost([Shown()], records: source);
        var session = Session(inventory);
        inventory.AttachHolderMap(session, Entity(1, 0));
        Assert.IsNull(session.QueryMapInventory(new(1)), "nothing has resolved the home");

        inventory.AttachCompanionHome(session, Entity(1, 0), 1);
        CollectionAssert.AreEqual(new[] { Entity(1, 2) }, session.QueryMapInventory(new(1))!.Holders.Single(holder => holder.Entity == Entity(1, 0)).Items.Select(item => item.Entity).ToArray());
    }

    [TestMethod]
    public void The_negative_IN_of_a_companion_carried_from_a_map_this_run_never_loaded_takes_its_item_from_the_home_map()
    {
        // ARC-DEV-087 (MIG6e): the dialog port attaches the seed of the map that lists the speaker, which the resolver read on demand, and the
        // session moves the item from that seed: it enters the hero's list with the home map as its origin.
        var source = new Source(Home());
        var inventory = new AreaInventoryHost([Shown()], records: source);
        var session = Session(inventory);
        var virgil = Entity(1, 0);
        var (pc, npc) = (AreaConversationState.PcParticipant, new Arcanum.Scripting.Dialog.DialogParticipantId(2));
        var port = inventory.DialogPort(session, id => id == npc ? virgil : null);
        var give = new Arcanum.Scripting.Dialog.GiveItemCommand(npc, pc, Healing.Name);

        // Nothing is read yet: no map lists him, the session knows no holder and the move is refused with the session's own failure.
        Assert.AreEqual(Arcanum.Scripting.Dialog.DialogCommandResult.Rejected, port.Execute(give));
        Assert.AreEqual(GameSessionFailure.UnknownHolder, port.LastResult!.Value.Failure);
        Assert.IsNull(inventory.AttachReadMap(session, 1), "a map nothing read has nothing to attach");
        Assert.AreEqual(0, session.QueryPcInventory().Count);

        // His home is read through the resolver (as the viewer's record questions do); the port then attaches that map's seed first.
        Assert.AreEqual(RecordStatus.Found, inventory.Resolver.Resolve(virgil, 1).Status);
        Assert.IsNull(session.QueryMapInventory(new(1)));
        Assert.AreEqual(Arcanum.Scripting.Dialog.DialogCommandResult.Applied, port.Execute(give));
        var taken = session.QueryPcInventory().Single();
        Assert.AreEqual((Entity(1, 2), new SessionMapId(1)), (taken.Entity, taken.Origin));
        Assert.AreEqual(0, session.QueryMapInventory(new(1))!.Holders.Single(holder => holder.Entity == virgil).Items.Count);
        Assert.IsNull(inventory.AttachReadMap(session, 1), "an attached map is not attached again");
        Assert.IsNull(inventory.AttachReadMap(session, 2), "a given map is attached with the host");
        CollectionAssert.AreEqual(new[] { 1 }, source.Asked, "the home map was read once");
    }

    // ARC-DEV-3363: the one holder the combat host keeps (ARC-RENDER-3126) is dropped when the session's revision moves and when the host is asked about another session, even one at the same revision.
    [TestMethod]
    public void A_kept_holder_is_read_again_after_a_change_of_the_session_and_for_another_session()
    {
        var inventory = new AreaInventoryHost([Home(), Shown()]);
        var session = Session(inventory);
        var combat = new AreaCombatHost(inventory, session: () => session);
        var virgil = Entity(1, 0);
        var item = Entity(1, 2);
        string[] Items(GameSessionOwner asked) => combat.Holder(asked, virgil)!.Items.Select(held => held.Entity).ToArray();

        var kept = combat.Holder(session, virgil);
        CollectionAssert.AreEqual(new[] { item }, Items(session));
        Assert.AreSame(kept, combat.Holder(session, virgil), "an unchanged session is not read again");

        var (pc, npc) = (AreaConversationState.PcParticipant, new Arcanum.Scripting.Dialog.DialogParticipantId(2));
        var port = inventory.DialogPort(session, id => id == npc ? virgil : null);
        Assert.AreEqual(Arcanum.Scripting.Dialog.DialogCommandResult.Applied, port.Execute(new Arcanum.Scripting.Dialog.GiveItemCommand(npc, pc, Healing.Name)));
        CollectionAssert.AreEqual(System.Array.Empty<string>(), Items(session), "the item he gave is gone from the next answer");

        // Another session (a load) brought to the same revision by an unrelated change: it still lists the item.
        var other = Session(inventory);
        for (var step = 0; other.Version.Revision < session.Version.Revision; step++)
            Assert.AreEqual(GameSessionDisposition.Changed, other.SetMapChange(other.Version, new(2), MapChangeKey.ForEntity(Entity(2, 0), "test.step"), step).Disposition);
        Assert.AreEqual(session.Version.Revision, other.Version.Revision, "the two sessions differ only by identity");
        CollectionAssert.AreEqual(new[] { item }, Items(other));
        CollectionAssert.AreEqual(System.Array.Empty<string>(), Items(session), "and the first session's answer is its own");
    }

    [TestMethod]
    public void Maps_the_run_left_behind_answer_first_and_the_item_questions_by_identity_follow_the_holder_to_its_home_map()
    {
        // ARC-DEV-075 (MIG2): the main map's window nothing reads on demand was left by a map change of this run; its rows still answer.
        var inner = new Source();
        var remembered = new AreaRememberedRecords([Home()], inner);
        Assert.AreEqual(1, remembered.Load(1, default).Map!.RuntimeMap);
        Assert.AreEqual(0, inner.Asked.Count, "a left map is not asked from the game folder");
        Assert.IsNull(remembered.Load(7, default).Map);
        CollectionAssert.AreEqual(new[] { 7 }, inner.Asked);
        Assert.IsNull(new AreaRememberedRecords([], null).Load(1, default).Map, "no left map and no reader: a typed failure");

        var inventory = new AreaInventoryHost([Shown()], records: remembered);
        var session = Session(inventory);
        var combat = new AreaCombatHost(inventory, session: () => session);
        var virgil = Entity(1, 0);
        var item = Entity(1, 2);
        Assert.AreEqual(1, combat.HomeMap(virgil), "his home is the left map");

        // The item questions by identity: the holder's seed is the home map's, whichever map the NPC stands on.
        CollectionAssert.AreEqual(new[] { item }, combat.NpcItems(session, virgil).Select(held => held.Entity).ToArray());
        Assert.AreEqual(virgil, combat.NpcHolder(session, item));
        Assert.IsNotNull(combat.NpcItemFields(session, item));
        Assert.IsNotNull(combat.HeldItemFields(session, virgil, item));
        Assert.IsNull(combat.HeldItemFields(session, Entity(1, 1), item), "another NPC does not hold it");
        Assert.IsNull(combat.NpcHolder(session, Entity(1, 1)), "an NPC is not an item");
        Assert.AreEqual(0, combat.WornItems(session, virgil)!.Count);
        Assert.IsEmpty(combat.NpcItems(session, "oid:" + new string('f', 64)), "an unknown holder holds nothing");
    }

    [TestMethod]
    public void The_map_keyed_questions_keep_their_meaning_and_the_identity_ones_do_not_depend_on_the_map()
    {
        var inventory = new AreaInventoryHost([Home(), Shown()]);
        var session = Session(inventory);
        var combat = new AreaCombatHost(inventory, session: () => session);
        var virgil = Entity(1, 0);

        // On the shown map there is no row for Virgil (the map-keyed question is about that map's own rows)...
        Assert.IsNull(combat.Fields(2, virgil));
        Assert.AreEqual(SessionCritterCombatFailure.NotAnNpc, combat.Build(2, virgil).Failure);
        // ...while the identity question finds the record wherever he stands.
        Assert.AreEqual(combat.Fields(1, virgil)!.Object.HitPoints, combat.Fields(virgil)!.Object.HitPoints);
        Assert.AreEqual(1, combat.Record(virgil)!.HomeMap);
        SameFacts(combat.Build(session, 1, virgil).Combat!.Facts, combat.Build(session, virgil).Combat!.Facts);
        Assert.IsNull(combat.Record("oid:" + new string('f', 64)), "an unknown entity has no record");
        Assert.IsNull(combat.Holder(session, "oid:" + new string('f', 64)));
        Assert.AreEqual(SessionCritterCombatFailure.NotAnNpc, combat.Build(session, "oid:" + new string('f', 64)).Failure);
    }

    [TestMethod]
    public void An_entity_the_session_does_not_place_and_no_map_lists_asks_no_source_and_an_unreadable_home_gives_no_record()
    {
        var source = new Source();
        var inventory = new AreaInventoryHost([Shown()], records: source);
        var session = Session(inventory, travelled: false);
        var combat = new AreaCombatHost(inventory, session: () => session);
        Assert.IsNull(combat.HomeMap(Entity(1, 0)), "no npc.map change: no home to read");
        Assert.AreEqual(0, source.Asked.Count);

        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), AreaCompanionPlacement.MapKey(Entity(1, 0)), 2).Disposition);
        Assert.IsNull(combat.HomeMap(Entity(1, 0)), "the source cannot read map 1");
        Assert.IsNull(combat.Fields(Entity(1, 0)));
        Assert.IsNull(combat.Holder(session, Entity(1, 0)));
        CollectionAssert.AreEqual(new[] { 1 }, source.Asked, "the unreadable map was asked once");
    }

    [TestMethod]
    public void The_entity_home_is_the_map_that_carries_the_away_change_and_a_restored_session_attaches_the_maps_read_on_demand_again()
    {
        var source = new Source(Home());
        var inventory = new AreaInventoryHost([Shown()], records: source);
        var session = Session(inventory);
        Assert.AreEqual(1, EntityHomes.HomeOf(session, Entity(1, 0)));
        Assert.IsNull(EntityHomes.HomeOf(session, Entity(1, 1)));
        var combat = new AreaCombatHost(inventory, session: () => session);
        Assert.IsNotNull(combat.Holder(session, Entity(1, 0)));

        // A new session (a load) gets every held map's seed again, those read on demand too.
        var loaded = Session(inventory);
        Assert.IsNotNull(loaded.QueryMapInventory(new(1)));
        Assert.IsNotNull(loaded.QueryMapInventory(new(2)));
        Assert.AreEqual(1, source.Asked.Count, "attaching did not read again");
    }

    [TestMethod]
    public void A_map_read_on_demand_that_the_session_refuses_does_not_refuse_the_session_and_its_npcs_have_no_holder()
    {
        // Map 3 (read on demand) lists the item of map 1: the session refuses a second map for one item (an object lies on one map).
        var clash = new AreaInventoryMap(3,
            new([new SessionSeedHolder(Entity(3, 0), SessionHolderKind.Npc, false, false, [], [Entity(1, 2)])],
                [new SessionSeedItem(Entity(1, 2), new(Healing, 1, 0, 0, null, []), null)]),
            new Dictionary<string, AreaObjectRecord> { [Entity(3, 0)] = Npc(3, 0), [Entity(1, 2)] = Item(1, 2) });
        var inventory = new AreaInventoryHost([Home(), Shown()], records: new Source(clash));
        var session = Session(inventory, travelled: false);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(3), AreaCompanionPlacement.MapKey(Entity(3, 0)), 2).Disposition);
        var combat = new AreaCombatHost(inventory, session: () => session);
        Assert.AreEqual(3, combat.HomeMap(Entity(3, 0)), "the record resolves");
        Assert.IsNull(combat.Holder(session, Entity(3, 0)), "but the refused seed gives no holder");
        Assert.IsNotNull(combat.Holder(session, Entity(1, 0)), "the given maps are unaffected");

        // A later attach (a load) skips the refused read map instead of refusing the whole session.
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(Session(inventory, travelled: false)));
    }

    // ---- ARC-DEV-076 (MIG3): the consumers ask by identity ----

    // ARC-DEV-337 (B52): map 1 is shown as another window than the one that lists Virgil (the main map's town window against the Crash Site window). He stands on
    // map 1's number, so the session records no away change, only his stored cell on map 1; his record is read from the window around that cell, through the
    // source's other-window read, and his life values (the portrait's bars) exist.
    [TestMethod]
    public void A_companion_that_stands_in_another_window_of_his_home_map_has_a_record_and_life_values_from_the_window_around_his_stored_cell()
    {
        var town = new AreaInventoryMap(1, new([new SessionSeedHolder(Entity(1, 5), SessionHolderKind.Npc, false, false, [], [])], []),
            new Dictionary<string, AreaObjectRecord> { [Entity(1, 5)] = Npc(1, 5) });
        var source = new Source(Home()) { Around = Home() };
        var inventory = new AreaInventoryHost([town], records: source);
        var session = Session(inventory, travelled: false);
        var virgil = Entity(1, 0);
        Assert.IsNull(EntityHomes.HomeOf(session, virgil), "no away change: he stands on his home map's number");
        Assert.IsNull(EntityHomes.RecordedHomeOf(session, virgil), "and no stored cell is recorded yet");
        var combat = new AreaCombatHost(inventory, session: () => session);
        Assert.IsNull(combat.Record(virgil), "without either record nothing names a home map");
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), AreaCompanionPlacement.HomeKey(virgil),
            AreaCompanionPlacement.Encode(new CellCoord(40, 41), NeighborDirection.XPlus)).Disposition);
        Assert.AreEqual(1, EntityHomes.RecordedHomeOf(session, virgil), "the stored cell names the map that lists him");

        var record = combat.Record(virgil);
        Assert.IsNotNull(record, "the window around his stored cell lists him");
        Assert.AreEqual(1, record.HomeMap);
        Assert.IsNotNull(AreaLife.Of(session, combat, virgil), "so the portrait's bars have values");
        Assert.AreNotEqual(combat.Build(session, Entity(1, 1)).Combat!.Facts.HitPointPoints, combat.Build(session, virgil).Combat!.Facts.HitPointPoints, "his own record (30 hit points), not the guard's (20)");
        Assert.IsNotNull(combat.Record(Entity(1, 1)), "another NPC of that window resolves by identity alone");
        CollectionAssert.AreEqual(new[] { 1 }, source.AskedAround, "the window was read once");
        Assert.AreEqual(0, source.Asked.Count, "never as the whole map");
        Assert.IsNotNull(combat.Record(Entity(1, 5)), "the shown window answers its own NPCs");
    }

    private static AreaObjectRecord MagicMail(int map, int index) => new(Key(map, index), 0, 7, 9000, "p", "p", "r", "s",
        AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4),
            Array(30), Empty(31),
            Field(36, 0), Field(38, 1), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, (6L << 28) | ((long)ArmorCoverage.Torso << 14)), Field(43, (int)EquipmentSlot.Armor), Field(44, 0),
            Field(45, 100), Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0),
            Field(59, (long)(CombatArmorFlags.SizeSmall | CombatArmorFlags.SizeMedium | CombatArmorFlags.SizeLarge)), Field(61, 0), Field(62, 0),
            Array(63, 0, 0, 0, 0, 0), Array(64, 60, 0, 0, 0, 0), Field(65, 0), Field(66, 0), Field(67, 0),
        ], true, true, true);

    // ARC-WORLD-5002 (AQ3, AQ5): the poison tick's life facts (AreaCombat.Facts) and the AI host's raw build carry the normal resistance an aptitude-bound armour gives in the sector the NPC stands in now.
    [TestMethod]
    public void The_life_facts_and_the_raw_build_carry_the_resistance_of_the_sector_the_npc_stands_in()
    {
        var mail = Entity(1, 3);
        var home = new AreaInventoryMap(1,
            new([new SessionSeedHolder(Entity(1, 0), SessionHolderKind.Npc, false, false, [], [mail])],
                [new SessionSeedItem(mail, new(new SessionItemKind(SessionItemType.Armor, 9000, 6000, 6001), 1, 100, (int)EquipmentSlot.Armor, null, []), null)]),
            new Dictionary<string, AreaObjectRecord> { [Entity(1, 0)] = Npc(1, 0, 30, 5), [mail] = MagicMail(1, 3) });
        var inventory = new AreaInventoryHost([Shown()], records: new Source(home) { Around = home });
        var session = Session(inventory);
        var combat = new AreaCombatHost(inventory, session: () => session);
        var virgil = Entity(1, 0);
        Assert.AreEqual(mail, combat.NpcItems(session, virgil).Single().Entity, "his home map's seed is attached before the first build");
        var plain = combat.Facts(virgil)!.NormalResistance;
        session.NpcSectorAptitude = _ => 40;
        var high = combat.Facts(virgil)!.NormalResistance;
        session.NpcSectorAptitude = _ => -40;
        var low = combat.Facts(virgil)!.NormalResistance;
        Assert.IsTrue(high > plain && plain > low, $"a higher aptitude counts the armour's magic resistance for more: {low} < {plain} < {high}");
        session.NpcSectorAptitude = _ => 40;
        Assert.AreEqual(high, session.WithNpcSector(combat.Build(session, virgil).Combat!).Facts.NormalResistance, "the AI host's raw build (RawBuild) is the build with the sector applied");
    }

    // ARC-SCRIPT-4145: the event pass asks the same companion whether it exists before it fires its AI tick; a "no" drops the tick, and the follower gets no other until the AI host queues one again.
    [TestMethod]
    public void The_AI_tick_of_a_companion_from_another_window_of_the_shown_map_fires_after_a_miss_by_map_number()
    {
        var town = new AreaInventoryMap(1, new([new SessionSeedHolder(Entity(1, 5), SessionHolderKind.Npc, false, false, [], [])], []),
            new Dictionary<string, AreaObjectRecord> { [Entity(1, 5)] = Npc(1, 5) });
        var inventory = new AreaInventoryHost([town], records: new Source(Home()) { Around = Home() });
        var session = Session(inventory, travelled: false);
        var virgil = Entity(1, 0);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), AreaCompanionPlacement.HomeKey(virgil),
            AreaCompanionPlacement.Encode(new CellCoord(40, 41), NeighborDirection.XPlus)).Disposition);
        var combat = new AreaCombatHost(inventory, session: () => session);

        Assert.IsNull(combat.Facts(1, virgil), "the shown window does not list him");
        Assert.IsNull(combat.Critter(1, virgil));
        Assert.IsNotNull(combat.Critter(virgil), "the miss by map number is not kept for the window that lists him");
        var facts = combat.Facts(virgil);
        Assert.IsNotNull(facts, "his life facts by identity");
        SameFacts(combat.Build(session, virgil).Combat!.Facts, facts);

        // With a life record the pass asks the host for those facts before it fires the tick.
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyDamage(session.Version, combat.Critter(virgil)!.Target, new LifeDamage { HitPoints = 1 }).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ScheduleAiTick(session.Version,
            new SessionAiTickRequest { Entity = virgil, Start = SessionAiTickStart.Immediate }).Disposition);
        Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, 10).Disposition);
        var pass = session.ProcessEvents(new AreaEventWorld(() => combat, () => null));
        Assert.AreEqual(GameSessionFailure.None, pass.Failure);
        Assert.AreEqual(1, pass.AiTicks.Count(tick => tick.Entity == virgil), "the tick reached its handler");
    }

    [TestMethod]
    public void A_companion_on_a_foreign_map_is_a_combat_target_by_entity_and_by_the_key_of_its_home_row()
    {
        var source = new Source(Home());
        var inventory = new AreaInventoryHost([Shown()], records: source);
        var session = Session(inventory);
        var combat = new AreaCombatHost(inventory, session: () => session);
        var virgil = Entity(1, 0);

        // By the key of his home-map row (what a hover gives) a map this host does not hold answers nothing: the hover reads no map...
        Assert.IsNull(combat.Target(session, Key(1, 0)));
        Assert.AreEqual(0, source.Asked.Count, "a key never reads a map");
        // ...by his entity map 1 is read on demand, once, and then his key resolves too.
        Assert.IsNotNull(combat.Target(session, virgil));
        CollectionAssert.AreEqual(new[] { 1 }, source.Asked);
        var byKey = combat.Target(session, Key(1, 0));
        Assert.IsNotNull(byKey);
        Assert.AreEqual((virgil, Key(1, 0), false), (byKey.Entity, byKey.Row.Key, byKey.Dead));
        Assert.IsNotNull(byKey.Build.Combat);
        CollectionAssert.AreEqual(new[] { 1 }, source.Asked);
        Assert.AreEqual(byKey.Entity, combat.Target(session, virgil)!.Entity);
        Assert.IsFalse(combat.Target(session, virgil)!.Follower, "he does not follow the PC in this fixture");

        // The shown map's own NPC resolves the same by key and by entity, as the map-keyed question did.
        Assert.AreEqual(combat.Target(session, 2, Key(2, 0))!.Entity, combat.Target(session, Key(2, 0))!.Entity);
        Assert.AreEqual(Entity(2, 0), combat.Target(session, Entity(2, 0))!.Entity);
        // Not an NPC holder, or no map lists it: no target.
        Assert.IsNull(combat.Target(session, Entity(1, 2)), "an item is no target");
        Assert.IsNull(combat.Target(session, Key(1, 2)));
        Assert.IsNull(combat.Target(session, "oid:" + new string('f', 64)));
        Assert.IsNull(combat.Target(session, Key(9, 0)), "a map this host does not hold");
        CollectionAssert.AreEqual(new[] { 1 }, source.Asked, "the home map was read once");
    }

    [TestMethod]
    public void The_event_facts_the_life_bar_and_the_item_and_armour_questions_by_identity_follow_the_companion_to_the_foreign_map()
    {
        var inventory = new AreaInventoryHost([Home(), Shown()]);
        var session = Session(inventory);
        var combat = new AreaCombatHost(inventory, session: () => session);
        var virgil = Entity(1, 0);

        SameFacts(combat.Facts(1, virgil)!, combat.Facts(virgil)!);
        Assert.IsNull(combat.Facts(2, virgil), "the map-keyed question is about that map's own rows");
        Assert.IsNull(combat.Facts("oid:" + new string('f', 64)));
        Assert.IsTrue(combat.HasObject(virgil));
        Assert.IsFalse(combat.HasObject(2, virgil));
        Assert.IsTrue(combat.HasObject(Entity(1, 2)), "any stored object counts, an item too");
        Assert.IsFalse(combat.HasObject("oid:" + new string('f', 64)));
        Assert.IsNotNull(combat.Critter(virgil));
        Assert.IsNull(combat.Critter(Entity(1, 2)), "an item has no combat values");
        Assert.IsNull(combat.WornArmor(session, virgil), "nothing worn");
        Assert.AreEqual(combat.NpcItemSpells(session, 1, Entity(1, 2)) is null, combat.NpcItemSpells(session, Entity(1, 2)) is null, "the item answers as on its map");

        var life = AreaLife.Of(session, combat, virgil);
        Assert.IsNotNull(life);
        Assert.AreEqual(AreaLife.Of(session, combat, 1, virgil)!.Value.Health, life.Value.Health);
        Assert.AreEqual(AreaLife.Unconscious(session, combat, 1, virgil), AreaLife.Unconscious(session, combat, virgil));
        Assert.IsNull(AreaLife.Of(session, combat, "oid:" + new string('f', 64)));
    }

    [TestMethod]
    public void A_companion_carried_here_is_a_spell_target_party_member_and_critter_by_identity_while_it_stands_on_a_cell_here()
    {
        var inventory = new AreaInventoryHost([Home(), Shown()]);
        var session = Session(inventory);
        var combat = new AreaCombatHost(inventory, session: () => session);
        var virgil = Entity(1, 0);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, virgil).Disposition);

        var terrain = new Dictionary<AreaStepCell, AreaStepTerrainEvidence>();
        for (var x = 0; x < 16; x++) for (var y = 0; y < 16; y++)
            terrain[new(x, y)] = new(new(x, y), 0, CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Open, AreaStepTerrainSource.TileName, "TEST");
        var steps = new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 2, [(0, 0)], terrain,
            new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
        var home = Home().Row(virgil);
        (long X, long Y)? standing = (7, 7);
        var map = new AreaSpellCastMap(session, 2, steps, [], combat, () => null, () => null,
            placed: () => new Dictionary<AreaObjectKey, (long X, long Y)?> { [home.Key] = standing },
            visitors: () => [(virgil, home)]);

        Assert.AreEqual(virgil, map.IdOf(home.Key), "a row of another map has an id by key once it is a visitor here");
        Assert.AreSame(home, map.Row(virgil));
        Assert.IsNotNull(map.Critter(virgil), "his combat values come from the resolver, not the shown map's rows");
        Assert.AreEqual(new SpellLocation(7, 7), map.Object(virgil)!.Location);
        Assert.AreEqual(virgil, map.ObjectsAt(new(7, 7), SpellUiRules.PickTileTypes).Single().Id);
        Assert.AreEqual(0, map.ObjectsAt(new(10, 20), SpellUiRules.PickTileTypes).Count, "not on his home-map cell");
        var hero = new SpellTargetObject(Arcanum.Session.SessionSpellCaster.Hero, 15, new(14, 20));
        CollectionAssert.AreEqual(new[] { hero.Id, virgil }, map.Party(hero).Select(o => o.Id).ToArray());
        Assert.AreEqual(0, map.WornItems(virgil).Count);

        standing = null;
        Assert.IsNull(map.Object(virgil), "not on this map while placed nowhere");
        Assert.IsNull(map.Critter(virgil));

        // A companion no longer carried here leaves the rows, and while listed without a placement it stands nowhere (not on its home cell).
        var listed = true;
        var gone = new AreaSpellCastMap(session, 2, steps, [], combat, () => null, () => null,
            placed: () => new Dictionary<AreaObjectKey, (long X, long Y)?>(), visitors: () => listed ? [(virgil, home)] : []);
        Assert.IsNull(gone.Object(virgil), "listed but placed nowhere: not on its home-map cell");
        Assert.AreEqual(0, gone.ObjectsAt(new((uint)home.WorldX!.Value, (uint)home.WorldY!.Value), SpellUiRules.PickTileTypes).Count);
        Assert.AreEqual(virgil, gone.Id(home), "a visitor blocking a line keeps its entity");
        listed = false;
        Assert.IsNull(gone.IdOf(home.Key));
        Assert.IsNull(gone.Row(virgil));
        Assert.AreEqual(hero.Id, gone.Party(hero).Single().Id);
    }
}

/// <summary>ARC-DEV-072: the viewer's record source over the installed game (opt-in: <c>DAT_ROOT</c> = the game folder).</summary>
[TestClass]
public sealed class AreaMapRecordsRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Original_shop_map_is_read_by_runtime_number_and_the_main_map_window_is_refused()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var source = new AreaMapRecords(launch);

        // The shop map is runtime map 14 (the shop map test of AreaShopMerchantTests); the source builds the same records as the shop loader.
        var shop = AreaShopMap.Load(launch);
        Assert.AreEqual(AreaShopMapStatus.Ready, shop.Status, shop.Detail);
        var load = source.Load(shop.Map!.RuntimeMap, CancellationToken.None);
        Assert.IsNotNull(load.Map, load.Detail);
        Assert.AreEqual(shop.Map.RuntimeMap, load.Map.RuntimeMap);
        Assert.AreEqual(shop.Map.Inventory.Seed.Holders.Count, load.Map.Seed.Holders.Count);
        Assert.AreEqual(shop.Map.Inventory.Seed.Items.Count, load.Map.Seed.Items.Count);
        Assert.IsTrue(load.Map.Seed.Holders.Any(holder => holder.Entity == shop.Map.Merchant));

        // Through the resolver: the merchant of a map the run never held is found by identity once its home is named.
        var resolver = new RecordResolver([], source);
        var found = resolver.Resolve(shop.Map.Merchant, home: shop.Map.RuntimeMap);
        Assert.AreEqual(RecordStatus.Found, found.Status, found.Detail);
        Assert.AreEqual(shop.Map.RuntimeMap, found.Record!.HomeMap);

        // The main world map opens only as a window: refused with a reason, not read.
        var main = source.Load(1, CancellationToken.None);
        Console.WriteLine($"main map runtime 1: {main.Detail}");
        Assert.IsNull(main.Map);
        Assert.IsFalse(source.Load(9999, CancellationToken.None).Map is not null);
    }
}
