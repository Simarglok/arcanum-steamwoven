using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Objects;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World;

namespace Arcanum.World.Tests;

// ARC-WORLD-096: the viewer's restock host over an invented map (entities, cells, sets and prototypes are invented): the schedule at a
// window open, the holders' facts and screen test, the merchant search in the window-sized area, the persistent flag, the sets and
// the items, and a whole restock through the event world.
[TestClass]
public sealed class AreaRestockHostTests
{
    private const int Axe = 4040, Bullets = 7059;

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;

    private static AreaObjectRecord Row(int index, int type, long x, long y) =>
        new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, x, y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
            // The merchant (row 0) wears a critter art (type 2, base art equal): ARC-RENDER-5123's art test reads it.
            index == 0 ? [new AreaFieldValue(0, AreaPresence.Value, AreaValueOrigin.Instance, (2L << 28) | (1L << 4), [], null)] : [], true, true, true);

    private static SessionItemFacts Facts(SessionItemType type, int prototype, int? quantity = null) => new(new(type, prototype, 4200, 34200), 10, 0, 0, quantity, []);

    // 0 the merchant at (100,100), whose substitute is 1, the chest at (105,100) (source 5, flags 0x1) holding 2 coins and 3 a persistent
    // ring; 4 a clerk at (101,100), first in the seed's order, whose substitute is another box 5 at (101,101); 6 a far NPC at (100,140)
    // whose substitute is also the chest (beyond the vicinity and 20 tiles).
    private static AreaInventoryMap Map()
    {
        var seed = new SessionMapInventorySeed(
            [
                new(Entity(4), SessionHolderKind.Npc, false, true, [], []),
                new(Entity(0), SessionHolderKind.Npc, false, true, [], []),
                new(Entity(1), SessionHolderKind.Container, false, false, [], [Entity(2), Entity(3)]),
                new(Entity(5), SessionHolderKind.Container, false, false, [], []),
                new(Entity(6), SessionHolderKind.Npc, false, true, [], []),
            ],
            [new(Entity(2), Facts(SessionItemType.Gold, AreaBarterData.GoldPrototype, 30), null), new(Entity(3), Facts(SessionItemType.Armor, 2805), null)]);
        var rows = new[] { Row(0, 16, 100, 100), Row(1, 2, 105, 100), Row(2, 8, 105, 100), Row(3, 7, 105, 100), Row(4, 16, 101, 100), Row(5, 2, 101, 101), Row(6, 16, 100, 140) }
            .ToDictionary(row => Entity(row.Key.SourceIndex));
        var substitutes = new Dictionary<string, AreaSubstituteContainer>
        {
            [Entity(0)] = new(Entity(1), 5, new(105, 100)),
            [Entity(4)] = new(Entity(5), 0, new(101, 101)),
            [Entity(6)] = new(Entity(1), 5, new(105, 100)),
        };
        return new(1, seed, rows, substitutes: substitutes, restock: new Dictionary<string, AreaRestockSeed> { [Entity(1)] = new(5, 0x1) }, persistent: [Entity(3)]);
    }

    private static CombatFields Item(int type, int prototype, CombatAmmoFields? ammo = null) =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields(type, prototype, 0, 0, 3000 + type, 33000 + type, 0, 40, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 10, 100, 0, 0, 0, 0, [], 0, 0, 0, 0), null, ammo, null, null, null, null);

    // Set 5 generates 25 coins, an axe always and bullets always; set 6's loot line names a basic number without a prototype (emptied, its
    // coins 7..9 stay); set 7 has no colon (the project refuses it); 8 is past the table.
    private static AreaBarterData Data() => AreaBarterData.Create(
        MesFile.Parse(Encoding.ASCII.GetBytes("{1}{A: 1,1}{2}{B: 1,1}{3}{C: 1,1}{4}{D: 1,1}{5}{Chest: 25,25 100,4020 100,7039}{6}{Broken: 7,9 100,4021}{7}{No pair here}")).File!,
        null, new Dictionary<int, CombatFields>
        {
            [Axe] = Item((int)SessionItemType.Weapon, Axe),
            [Bullets] = Item((int)SessionItemType.Ammo, Bullets, new CombatAmmoFields(0, 10, 1)),
            [AreaBarterData.GoldPrototype] = Item((int)SessionItemType.Gold, AreaBarterData.GoldPrototype),
        });

    private sealed class Screen : IAreaRestockScreen
    {
        public int? ShownMap { get; set; } = 1;
        public AreaPixelRect? GameWindow { get; set; } = new(0, 0, 800, 600);
        public (double Width, double Height) WindowSize { get; set; } = (800, 600);
        public Dictionary<AreaObjectKey, AreaPixelRect> Bodies { get; } = [];
        public AreaPixelRect? BodyRect(AreaObjectKey key) => Bodies.TryGetValue(key, out var rect) ? rect : null;
    }

    private static (GameSessionOwner Session, AreaInventoryHost Inventory, AreaRestockHost Host, Screen Screen) Host()
    {
        var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(),
            AreaGridSession.Cell(AreaGridSession.Spawn), 1).Owner!;
        var inventory = new AreaInventoryHost([Map()]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var screen = new Screen();
        return (session, inventory, new AreaRestockHost(session, inventory, Data(), screen), screen);
    }

    [TestMethod]
    public void A_window_open_schedules_a_seed_holder_with_a_source_only()
    {
        var (session, inventory, _, _) = Host();
        using var owned = session;
        Assert.AreEqual(GameSessionDisposition.Changed, AreaRestockHost.Schedule(session, inventory, Entity(1))?.Disposition, "the chest has source 5");
        Assert.AreEqual(Entity(1), session.QueryRestocks().Single().Holder);
        Assert.AreEqual(GameSessionDisposition.NoChange, AreaRestockHost.Schedule(session, inventory, Entity(0))?.Disposition, "the merchant has none");
        Assert.IsNull(AreaRestockHost.Schedule(session, inventory, "junk:1"), "a junk pile is no seed holder");
        Assert.IsNull(AreaRestockHost.Schedule(session, new AreaInventoryHost([]), Entity(1)), "a map without a seed");
    }

    [TestMethod]
    public void The_screen_test_meets_the_game_window_strictly_on_the_shown_map()
    {
        var (session, _, host, screen) = Host();
        using var owned = session;
        var map = new SessionMapId(1);
        Assert.IsFalse(host.OnScreen(map, Entity(1)), "a holder the plan draws no body for is off screen");
        screen.Bodies[Key(1)] = new(790, 590, 20, 20);
        Assert.AreEqual(new RestockHolder(RestockHolderKind.Container, 5, false, false, 0x1, true), host.Facts(map, Entity(1)));
        screen.Bodies[Key(1)] = new(800, 100, 20, 20);
        Assert.IsFalse(host.OnScreen(map, Entity(1)), "a body that only touches the window's edge does not meet it (strict)");
        screen.Bodies[Key(1)] = new(-19.5, -19.5, 20, 20);
        Assert.IsTrue(host.OnScreen(map, Entity(1)));
        screen.ShownMap = 2;
        Assert.IsFalse(host.OnScreen(map, Entity(1)), "another map is shown");
        Assert.AreEqual(new RestockHolder(RestockHolderKind.Npc, 0, false, false, 0, false), host.Facts(map, Entity(0)));
        Assert.IsNull(host.Facts(map, Entity(2)), "an item is no holder");
        Assert.IsNull(host.Facts(new(2), Entity(1)), "a map without a seed");
    }

    [TestMethod]
    public void The_merchant_search_takes_the_first_npc_of_the_window_sized_area_whose_substitute_is_the_container()
    {
        Assert.AreEqual((88, 88, 113, 113), AreaRestockHost.Vicinity(new(100, 100), (800, 600)), "the tiles under an 800 x 600 rectangle's corners");
        var (session, _, host, screen) = Host();
        using var owned = session;
        var map = new SessionMapId(1);
        Assert.AreEqual(Entity(0), host.Merchant(map, Entity(1)), "the clerk before it uses another box; the far NPC is outside");
        Assert.AreEqual(Entity(4), host.Merchant(map, Entity(5)));
        screen.WindowSize = (80, 40);
        Assert.IsNull(host.Merchant(map, Entity(1)), "a window that small reaches no NPC five tiles away");
        Assert.IsNull(host.Merchant(map, Entity(0)), "an NPC is no container");
    }

    // The shown window of the main map lists the chest at its edge (sector 1,1); its merchant may stand in a sector that is not read yet.
    [TestMethod]
    public void A_chest_at_the_edge_of_a_window_waits_for_the_part_its_merchant_may_stand_in()
    {
        static AreaInventoryMap Shown(bool merchant, params (long X, long Y)[] sectors)
        {
            var all = Map();
            string[] left = merchant ? [Entity(1), Entity(0)] : [Entity(1)];
            var rows = left.Concat([Entity(2), Entity(3)]).ToDictionary(entity => entity, all.Row);
            return new(1, new(all.Seed.Holders.Where(holder => left.Contains(holder.Entity)).ToArray(), all.Seed.Items) { Window = true }, rows,
                substitutes: merchant ? new Dictionary<string, AreaSubstituteContainer> { [Entity(0)] = new(Entity(1), 5, new(105, 100)) } : null,
                restock: new Dictionary<string, AreaRestockSeed> { [Entity(1)] = new(5, 0x1) }, persistent: [Entity(3)]) { CoreSectors = sectors.ToHashSet() };
        }
        var (session, _, _, screen) = Host();
        using var owned = session;
        SessionRestockFiring Pass(AreaInventoryMap map, long ms)
        {
            var inventory = new AreaInventoryHost([map]);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            var combat = new AreaCombatHost(inventory, session: () => session);
            var restock = new AreaRestockHost(session, inventory, Data(), screen);
            return new FrameStep(session, new AreaEventWorld(() => combat, () => null, restock: () => restock)).Jump(ms).Restocks.Single();
        }
        Assert.AreEqual(GameSessionDisposition.Changed, session.ScheduleRestock(session.Version, Entity(1), true).Disposition);
        // The area around the chest is x 93..118, y 88..113: one sector. A larger game window reaches into the next one.
        screen.WindowSize = (2400, 1200);
        Assert.IsTrue(Pass(Shown(false, (1, 1)), RestockRules.MaxDelayMs).Postponed);
        var every = (from x in Enumerable.Range(0, 4) from y in Enumerable.Range(0, 4) select ((long)x, (long)y)).ToArray();
        var fired = Pass(Shown(true, every), SessionEventKinds.RestockWindowDelayMs);
        Assert.AreEqual((false, RestockStep.RegenerateMerchantAndContainer), (fired.Postponed, fired.Decision.Step));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ScheduleRestock(session.Version, Entity(1), true).Disposition);
        Assert.IsTrue(Pass(Shown(false, every), RestockRules.MaxDelayMs) is { Postponed: false, Decision.Step: RestockStep.None }, "no merchant in the whole area: nothing (RK3)");
    }

    // The queue asked the shown window's host whether the holder exists and dropped its event.
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void An_event_of_an_npc_or_a_chest_of_another_window_waits_through_the_event_world(int holder)
    {
        var (session, _, _, screen) = Host();
        using var owned = session;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ScheduleRestock(session.Version, Entity(holder), true).Disposition);
        var row = Row(5, 2, 101, 101);
        var inventory = new AreaInventoryHost([new AreaInventoryMap(1, new([new(Entity(5), SessionHolderKind.Container, false, false, [], [])], []) { Window = true },
            new Dictionary<string, AreaObjectRecord> { [Entity(5)] = row })]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var combat = new AreaCombatHost(inventory, session: () => session);
        var restock = new AreaRestockHost(session, inventory, Data(), screen);
        var step = new FrameStep(session, new AreaEventWorld(() => combat, () => null, restock: () => restock));
        Assert.IsTrue(step.Jump(RestockRules.MaxDelayMs).Restocks.Single().Postponed);
        Assert.AreEqual(Entity(holder), session.QueryRestocks().Single().Holder);
    }

    [TestMethod]
    public void The_merchant_search_reads_the_cells_the_ai_has_the_npcs_on_now()
    {
        var (session, inventory, host, _) = Host();
        using var owned = session;
        var map = new SessionMapId(1);
        // Clerk 0 walked 30 tiles off its chest (out of the window-sized area); clerk 6 at T0 40 tiles off walked into it.
        var live = new Dictionary<string, CellCoord> { [Entity(0)] = new(100, 130), [Entity(6)] = new(103, 100) };
        inventory.NpcLiveCell = npc => live.TryGetValue(npc, out var cell) ? cell : null;
        Assert.AreEqual(Entity(6), host.Merchant(map, Entity(1)), "the walked-in clerk is found, the walked-out one is not");
        inventory.NpcLiveCell = null;
        Assert.AreEqual(Entity(0), host.Merchant(map, Entity(1)), "without a live cell the T0 cells decide");
    }

    [TestMethod]
    public void The_holder_cell_the_session_lays_a_refused_pile_on_is_the_ai_cell_else_the_row_of_the_shown_map()
    {
        // ARC-SCRIPT-2911: Attach hands the session this answer (GameSessionOwner.AttachHolderCells).
        var (session, inventory, _, _) = Host();
        using var owned = session;
        Assert.AreEqual(new CellCoord(100, 100), inventory.HolderCell(session, Entity(0)), "the NPC's map row");
        Assert.AreEqual(new CellCoord(105, 100), inventory.HolderCell(session, Entity(1)), "a container's map row");
        inventory.NpcLiveCell = npc => npc == Entity(0) ? new CellCoord(100, 130) : null;
        Assert.AreEqual(new CellCoord(100, 130), inventory.HolderCell(session, Entity(0)), "where the AI has walked it");
        Assert.AreEqual(new CellCoord(105, 100), inventory.HolderCell(session, Entity(1)));
        Assert.IsNull(inventory.HolderCell(session, "oid:nobody"), "a holder with no row");
    }

    [TestMethod]
    public void Sets_items_persistence_and_the_pile_come_from_the_data()
    {
        var (session, _, host, _) = Host();
        using var owned = session;
        var chest = host.Set(5);
        Assert.AreEqual(SessionRestockSetStatus.Read, chest.Status);
        Assert.AreEqual((25, 25), (chest.Set!.MinCoins, chest.Set.MaxCoins));
        CollectionAssert.AreEqual(new[] { new RestockLine(100, 4020), new RestockLine(100, 7039) }, chest.Set.Lines.ToArray());
        var broken = host.Set(6);
        Assert.AreEqual((SessionRestockSetStatus.Read, 7, 9, 0), (broken.Status, broken.Set!.MinCoins, broken.Set.MaxCoins, broken.Set.Lines.Count),
            "an emptied set keeps the coins its loot line read (RK6)");
        Assert.AreEqual(SessionRestockSetStatus.Unsupported, host.Set(7).Status);
        Assert.AreEqual(SessionRestockSetStatus.Unreachable, host.Set(8).Status);
        Assert.AreEqual(SessionRestockSetStatus.Unreachable, host.Set(0).Status);
        Assert.AreEqual(new SessionRestockItem(new(SessionItemType.Weapon, Axe, 3005, 33005)), host.Item(4020));
        Assert.AreEqual(new SessionRestockItem(new(SessionItemType.Ammo, Bullets, 3006, 33006), 1, 10), host.Item(7039));
        Assert.IsNull(host.Item(4021), "no prototype");
        Assert.AreEqual(new SessionItemKind(SessionItemType.Gold, AreaBarterData.GoldPrototype, 3008, 33008), host.PileKind);
        Assert.IsTrue(host.Persistent(new(1), Entity(3)));
        Assert.IsFalse(host.Persistent(new(1), Entity(2)) || host.Persistent(new(1), "made:1") || host.Persistent(new(2), Entity(3)));
        // Data that failed to load: every set keeps the lists and no item is known.
        var empty = new AreaRestockHost(session, new AreaInventoryHost([Map()]), null, new Screen());
        Assert.AreEqual((SessionRestockSetStatus.Unsupported, (SessionRestockItem?)null, AreaBarterData.GoldPrototype),
            (empty.Set(5).Status, empty.Item(4020), empty.PileKind.Prototype));
    }

    [TestMethod]
    public void An_off_screen_chest_regenerates_through_its_merchant_and_an_on_screen_one_waits()
    {
        var (session, inventory, host, screen) = Host();
        using var owned = session;
        var restock = (AreaRestockHost?)null;
        var world = new AreaEventWorld(() => new AreaCombatHost(inventory), () => null, restock: () => restock);
        AreaRestockHost.Schedule(session, inventory, Entity(1));
        var pump = new FrameStep(session, world);
        var waited = pump.Jump(RestockRules.MaxDelayMs).Restocks.Single();
        Assert.IsTrue(waited.Postponed, "no restock host yet: a minute on");
        restock = host;
        screen.Bodies[Key(1)] = new(100, 100, 40, 40);
        var rescheduled = pump.Jump(SessionEventKinds.RestockRetryDelayMs).Restocks.Single();
        Assert.AreEqual(RestockStep.Reschedule, rescheduled.Decision.Step, "on screen");
        Assert.AreEqual(1, session.QueryRestocks().Count);
        screen.Bodies.Clear();
        var fired = pump.Jump(RestockRules.MaxDelayMs).Restocks.Single();
        Assert.AreEqual(new RestockDecision(RestockStep.RegenerateMerchantAndContainer, false), fired.Decision, "the merchant has no source of its own");
        var done = fired.Regenerations.Single();
        Assert.AreEqual((Entity(1), SessionRestockOutcome.Regenerated, 1, 25), (done.Holder, done.Outcome, done.Removed, done.Coins));
        var chest = session.QueryMapInventory(new(1))!.Holders.Single(holder => holder.Entity == Entity(1)).Items.Select(item => item.Facts.Kind.Prototype).ToArray();
        CollectionAssert.AreEqual(new[] { 2805, AreaBarterData.GoldPrototype, Axe, Bullets }, chest, "the ring stays, then coins, axe and bullets");
        Assert.IsTrue(session.IsItemDestroyed(Entity(2)), "the old coins are destroyed");
        Assert.AreEqual(0, session.QueryRestocks().Count);
    }

    // ARC-DEV-386 (E1-c4, OM16, RK3, RK14): a critter the session created is a holder of its one-row map the resolver was given; its inventory source is its row's, so the restock host answers its facts and
    // the creation's regeneration generates its goods (the set 5 above) through the same event world a map NPC's restock uses.
    [TestMethod]
    public void A_created_critter_is_a_holder_for_the_restock_host_and_its_creation_generates_its_goods()
    {
        var (session, inventory, host, _) = Host();
        using var owned = session;
        var map = new SessionMapId(1);
        var critter = session.CreateObject(session.Version, SessionCreatedKind.Critter, 28359, map, new(100, 102)).Object!;
        var led = session.CreateObject(session.Version, SessionCreatedKind.Critter, 28359, map, new(101, 102)).Object!;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, led.Entity).Disposition);
        var created = new AreaCreatedCritters(session, made => new(CreatedRowFailure.None,
            new(new("created", 1, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(made.Entity), 0), 0, 16, 0, "p", "p", "r", "s", AreaScope.Core, null, made.Cell.X, made.Cell.Y,
                Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true)), row => 5);
        Assert.IsNull(host.Facts(map, critter.Entity), "the resolver is not given the critters yet");
        inventory.Resolver.SetCreated(created.Maps(map));
        Assert.AreEqual(new RestockHolder(RestockHolderKind.Npc, 5, false, false, 0, false), host.Facts(map, critter.Entity), "the prototype's source, alive, no PC leader (RK3)");
        Assert.IsNull(host.Facts(new(2), critter.Entity), "another map");
        Assert.IsTrue(host.GeneratesAtCreation(map, critter.Entity), "a living NPC with a source and no leader: the creation's restock body generates (RK17)");
        // ARC-MAGIC-053: a summoned creature is the summoner's follower by the time the viewer's frame generates; the creation's restock ran before that join (0x442260 inside 0x450C40), so its leader is not read.
        Assert.IsFalse(host.GeneratesAtCreation(map, led.Entity), "a follower of the PC is skipped (RK3)");
        Assert.IsTrue(host.GeneratesAtCreation(map, led.Entity, beforeLeader: true), "a summoned one generated before its join");
        Assert.AreEqual(GameSessionDisposition.Changed, AreaRestockHost.Schedule(session, inventory, critter.Entity)?.Disposition, "a window open on it schedules its restock as a map NPC's");
        var world = new AreaEventWorld(() => new AreaCombatHost(inventory), () => null, restock: () => host);
        var result = session.RegenerateInventory(session.Version, critter.Entity, world);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        var done = result.Regeneration!;
        Assert.AreEqual((critter.Entity, SessionRestockOutcome.Regenerated, 0, 25), (done.Holder, done.Outcome, done.Removed, done.Coins));
        var goods = session.QueryMapInventory(map)!.Holders.Single(holder => holder.Entity == critter.Entity).Items.Select(item => item.Facts.Kind.Prototype).ToArray();
        CollectionAssert.AreEqual(new[] { AreaBarterData.GoldPrototype, Axe, Bullets }, goods, "coins, axe and bullets of set 5");
        // A living created critter is no loot target (its corpse's is found by the key of its row among the created maps; no test or smoke kills one yet: the owner's re-check list, ARC-DEV-386 step 2).
        Assert.IsNull(inventory.Target(session, 1, created.Maps(map).First().Row(critter.Entity).Key), "alive: no loot target");
    }

    [TestMethod]
    public void The_creations_restock_body_does_nothing_for_a_critter_without_a_source_a_container_or_a_stranger()
    {
        var (session, inventory, host, _) = Host();
        using var owned = session;
        var map = new SessionMapId(1);
        var critter = session.CreateObject(session.Version, SessionCreatedKind.Critter, 28359, map, new(100, 102)).Object!;
        var created = new AreaCreatedCritters(session, made => new(CreatedRowFailure.None,
            new(new("created", 1, AreaSourceKind.Mobile, null, 0, 0, CreatedObjectRows.KeyId(made.Entity), 0), 0, 16, 0, "p", "p", "r", "s", AreaScope.Core, null, made.Cell.X, made.Cell.Y,
                Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [], true, true, true)), row => 0);
        inventory.Resolver.SetCreated(created.Maps(map));
        Assert.IsFalse(host.GeneratesAtCreation(map, critter.Entity), "source 0: 0x463C60 returns before the clear (RK17)");
        Assert.IsFalse(host.GeneratesAtCreation(map, Entity(1)), "a container takes the other branch");
        Assert.IsFalse(host.GeneratesAtCreation(map, "oid:critter:99"), "not a holder here");
    }

    [TestMethod]
    public void An_npcs_wield_facts_come_from_its_combat_values_and_its_items_rows_or_prototypes()
    {
        var (session, _, host, _) = Host();
        using var owned = session;
        var map = new SessionMapId(1);
        var stats = new int[28];
        for (var i = 0; i < 8; i++) stats[i] = 8;
        stats[17] = 1; stats[25] = 20;
        var fields = new CombatFields(CombatFieldOrigin.AreaObject, new CombatObjectFields(16, 17102, 0, 0, 0, 0, 0, 1, 2, 0, 4, [0, 0, 0, 0, 0], 0),
            null, null, null, null, null, new CombatCritterFields(0x100, 0, stats, [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0], new int[4], new int[25], 0, 0, 0, 1, 0, 0),
            new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)]));
        var combat = SessionCritterCombat.From(Entity(0), fields).Combat!;
        Assert.IsNull(host.Wielder(map, Entity(0), null), "no combat values");
        Assert.IsNull(host.Wielder(map, Entity(1), combat), "a container");
        Assert.IsNull(host.Wielder(new(2), Entity(0), combat), "a map without a seed");
        var wielder = host.Wielder(map, Entity(0), combat)!;
        Assert.AreEqual(combat.Wearer(Arcanum.Simulation.Combat.LifeConditions.CrippledArmOne), wielder.Wearer, "its crippled arm from the map data's life state");
        Assert.AreEqual((false, combat.Chooser(combat.Loaded).MeleeLevel), (wielder.Chooser.IsPc, wielder.Chooser.MeleeLevel));
        var bare = new Dictionary<Arcanum.Simulation.Equipment.EquipmentSlot, SessionWearableItem>();
        // ARC-RENDER-5123: the body armour's part against the NPC's own art (row field 0); a part a critter art cannot hold (9) is refused.
        SessionWearableItem Part(int part) => new(new(SessionItemType.Armor, 2805, 4200, 34200), [], false,
            new Arcanum.Simulation.Equipment.EquipmentItem { Kind = Arcanum.Simulation.Equipment.EquipmentItemKind.Armor }) { UseArt = (6u << 28) | ((uint)part << 6) };
        Assert.IsTrue(wielder.ArtCheck(Arcanum.Simulation.Equipment.EquipmentSlot.Armor, Part(8), bare));
        Assert.IsFalse(wielder.ArtCheck(Arcanum.Simulation.Equipment.EquipmentSlot.Armor, Part(9), bare));
        Assert.IsTrue(host.Wielder(map, Entity(4), combat)!.ArtCheck(Arcanum.Simulation.Equipment.EquipmentSlot.Armor, Part(9), bare), "an NPC row without a stored art answers yes");
        var axe = new SessionItemKind(SessionItemType.Weapon, Axe, 3005, 33005);
        Assert.AreEqual(SessionEquipmentFacts.Wearable(axe, Data().Prototype(Axe)!), wielder.Items(new("made:1", Facts(SessionItemType.Weapon, Axe) with { Kind = axe })),
            "an item without a row reads its prototype");
        Assert.IsNull(wielder.Items(new("made:2", Facts(SessionItemType.Weapon, 4021))), "no prototype");
        Assert.IsNull(wielder.Items(new(Entity(3), Facts(SessionItemType.Armor, 2805))), "a row without item fields is worn nowhere");
    }
}
