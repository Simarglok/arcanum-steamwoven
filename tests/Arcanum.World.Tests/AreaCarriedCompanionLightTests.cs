using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-RENDER-5731 (0x467E80, ledger RM3d): the light of a companion follows its worn items wherever it stands. Invented values, no original data: a companion of map 1 that is handed a torch with the large light flag (0x800) on map 1 and on map 2,
/// where its list still lies on the seed of map 1.
/// </summary>
[TestClass]
public sealed class AreaCarriedCompanionLightTests
{
    private const int TorchPrototype = 15199, LargeLight = 0x800, ShieldSlot = 1005;
    private static readonly SessionMapId Home = new(1), Visited = new(2);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    private static readonly string Companion = Entity(0), Torch = Entity(1);
    internal static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
    private static AreaFieldValue Array(int slot, params long[] values) =>
        new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
    private static AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);

    internal static AreaObjectRecord TorchRow() => new(Key(1), 0, 14, TorchPrototype, "p", "p", "r", "s", AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 10), Field(27, 0), Field(28, 0), Field(29, 4), Array(30), Empty(31),
            Field(36, 0x1 | LargeLight), Field(38, 1), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, 0x60000000), Field(43, 0), Field(44, 0x60000000), Field(45, 0),
            Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0), Field(59, 0x1), Field(60, 0), Field(61, 0),
        ], true, true, true);

    internal static AreaObjectRecord NpcRow() => new(Key(0), 0, 16, 28359, "p", "p", "r", "s", AreaScope.Core, null, 10, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 20), Field(27, 0), Field(28, 0), Field(29, 4), Array(30), Empty(31),
            Field(36, 0), Field(37, 0), Array(38, 8, 8, 8, 8, 8, 8, 8, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 20, 1, 0),
            Array(39), Array(40), Array(41), Field(42, 10), Field(43, 0), Field(44, 0), Field(45, 0), Empty(46), Empty(47), Field(57, 0), Field(63, 0),
            Field(69, 0), Field(71, 0), Field(74, 10), Field(75, 10), Field(81, 0), Field(82, 0), Field(84, 0), Field(85, 0), Field(89, 0), Array(92),
        ], true, true, true);

    private sealed class Screen : IAreaRestockScreen
    {
        public int? ShownMap => null;
        public AreaPixelRect? GameWindow => null;
        public (double Width, double Height) WindowSize => (800, 600);
        public AreaPixelRect? BodyRect(AreaObjectKey key) => null;
    }

    // The host's side of the companion's best-items wield; with Refuses its wear check refuses every item, so it takes off what it wears.
    private sealed class Wields(AreaRestockHost restock, AreaCombatHost combat) : ISessionRestockWorld
    {
        public bool Refuses { get; set; }
        public LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public RestockHolder? RestockFacts(SessionMapId map, string entity) => null;
        public string? RestockMerchant(SessionMapId map, string container) => null;
        public bool Persistent(SessionMapId map, string item) => false;
        public SessionRestockSet RestockSet(int source) => new(SessionRestockSetStatus.Unsupported, null);
        public SessionRestockItem? RestockItem(int basicPrototype) => null;
        public SessionItemKind RestockPileKind => restock.PileKind;
        public SessionInsertCheck RestockInsertCheck(SessionMapId map, string holder) => _ => SessionInsertVerdict.Accepted;
        public SessionNpcWielder? RestockWielder(SessionMapId map, string npc) =>
            restock.Wielder(map, npc, combat.Critter(npc)) is { } wielder ? wielder with { Wearer = wielder.Wearer with { Transformed = Refuses } } : null;
        public SessionNpcWieldScripts? NpcWieldScripts(SessionMapId map, string npc) => null;
    }

    private sealed class HomeRecords : IMapRecordSource
    {
        public MapRecordsLoad Load(int runtimeMap, CancellationToken token) => runtimeMap == Home.RuntimeMap ? new(HomeMap(), string.Empty) : new(null, "only the home map is read");
    }

    private static AreaInventoryMap HomeMap() => new(Home.RuntimeMap,
        new([new(Companion, SessionHolderKind.Npc, false, false, [], [Torch])], [new SessionSeedItem(Torch, new(new(SessionItemType.Generic, TorchPrototype, 6000, 6001), 1, 0, 0, null, []), null)]),
        new Dictionary<string, AreaObjectRecord> { [Companion] = NpcRow(), [Torch] = TorchRow() });

    private sealed class Stand
    {
        internal Stand(GameSessionOwner session, int shown)
        {
            // Every map change and load makes the hosts anew over the shown map; the home map is read when somebody asks for the companion.
            Session = session;
            var inventory = new AreaInventoryHost([shown == Home.RuntimeMap ? HomeMap() : new AreaInventoryMap(shown, new([], []), new Dictionary<string, AreaObjectRecord>())], records: new HomeRecords());
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            inventory.AttachCompanionHome(session, Companion, Home.RuntimeMap);
            inventory.AttachFallenHolders(session, shown);
            (Inventory, Shown) = (inventory, shown);
            Combat = new(inventory, session: () => session);
            Restock = new(session, inventory, null, new Screen());
            World = new(Restock, Combat);
        }

        private AreaInventoryHost Inventory { get; }
        private int Shown { get; }
        internal IReadOnlyList<(AreaAiNpc Npc, int OffsetX, int OffsetY)> Fallen => Inventory.FallenStands(Session, Shown);
        internal GameSessionOwner Session { get; }
        internal AreaCombatHost Combat { get; }
        internal AreaRestockHost Restock { get; }
        internal Wields World { get; }
        internal CarriedLightSize? Light => Restock.NpcLight(Companion, Combat);

        internal void Take() => Done(Session.TakeItemFromNpc(Session.Version, Companion, Torch, _ => SessionInsertVerdict.Accepted, unwield: true));
        internal void GiveAndWield()
        {
            Done(Session.GiveItemToNpc(Session.Version, Companion, Torch, _ => SessionInsertVerdict.Accepted));
            Rewield();
            Assert.AreEqual(Torch, Session.QueryNpcWorn(Companion)!.Worn.Single().Item, "the companion wields what it was given");
        }
        internal void Rewield()
        {
            var wield = Session.RewieldNpc(Session.Version, Companion, true, World);
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (wield.Disposition, wield.Failure));
        }
        private static void Done(InventoryMutationResult result) => Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
    }

    private static Stand On(GameSessionOwner session, SessionMapId map)
    {
        if (session.QueryActor().Map != map) Assert.AreEqual(GameSessionDisposition.Changed, session.PlaceActor(session.Version, session.QueryActor() with { Map = map }).Disposition);
        return new(session, map.RuntimeMap);
    }

    private static bool Lit(CarriedLightSize? light) => light is { } size && size != CarriedLightSize.None;

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void A_light_item_given_to_a_companion_or_taken_back_changes_its_light_on_every_map(int map)
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Companion).Disposition);
        var stand = On(session, new(map));
        Assert.IsNull(stand.Light, "the torch lies in its pack, nothing was recalculated");
        stand.Take();
        Assert.IsFalse(Lit(stand.Light), "the hero holds the torch");
        stand.GiveAndWield();
        Assert.AreEqual(CarriedLightSize.Large, stand.Light, "given and wielded");
        Assert.AreEqual(CarriedLightSize.Large, stand.Restock.NpcLights([Companion], stand.Combat)[Companion], "the batch the viewer asks");
        stand.Take();
        Assert.IsFalse(Lit(stand.Light), "taken back");
        stand.GiveAndWield();
        Assert.AreEqual(CarriedLightSize.Large, stand.Light, "given again");
        stand.World.Refuses = true;
        stand.Rewield();
        Assert.AreEqual(0, session.QueryNpcWorn(Companion)!.Worn.Count);
        Assert.IsFalse(Lit(stand.Light), "it took the torch off by itself and still holds it");
        Assert.AreEqual(Torch, session.QueryNpcHolder(Companion)!.Value.Holder.Items.Single().Entity);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void A_dead_companion_keeps_its_light_until_the_item_leaves_its_slot(int map)
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var stand = On(session, new(map));
        stand.Rewield();
        Assert.AreEqual(CarriedLightSize.Large, stand.Light, "it wields the torch of its own pack");
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, stand.Combat.Critter(Companion)!.Target).Disposition);
        Assert.AreEqual(CarriedLightSize.Large, stand.Light, "0x467E80 runs when an item moves, not at a death");
        // What a weapon or shield drop writes: the item lies on the ground.
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null,
            [new(Home, MapChangeKey.ForEntity(Torch, GameSessionOwner.ItemDroppedProperty), GameSessionOwner.ItemDroppedValue(new(12, 20)))]).Disposition);
        Assert.IsFalse(Lit(stand.Light), "the dropped torch lights nobody");
    }

    [TestMethod]
    public void The_body_of_a_companion_that_died_away_lights_the_place_it_lies_on_until_the_item_is_taken()
    {
        var fell = new CellCoord(12, 20);
        using var session = ConversationSessionFixture.CreateWithHero(1);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Companion).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null,
            [.. AreaCompanionPlacement.Edits(Companion, Home, new(10, 20), Visited, fell, NeighborDirection.XPlus), new(Home, AreaCompanionPlacement.MapKey(Companion), Visited.RuntimeMap)]).Disposition);
        var away = On(session, Visited);
        away.Rewield();
        Assert.AreEqual(0, away.Fallen.Count, "a living companion is the group's, not a body");
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, away.Combat.Critter(Companion)!.Target).Disposition);

        void Lights(Stand stand, (int X, int Y) offset, string when)
        {
            var (npc, x, y) = stand.Fallen.Single();
            Assert.AreEqual((Companion, Key(0), fell), (npc.Entity, npc.Row.Key, npc.Origin), when);
            Assert.AreEqual(offset, (x, y), when);
            Assert.AreEqual(CarriedLightSize.Large, stand.Restock.NpcLights([npc.Entity], stand.Combat).GetValueOrDefault(npc.Entity), when);
        }
        Lights(On(session, Visited), (0, 0), "where it died");
        Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, [new(Home, SessionNpcOffset.Key(Companion), SessionNpcOffset.Encode((7, -3)))]).Disposition);
        Lights(On(session, Visited), (7, -3), "at the offset recorded for the body");
        Assert.AreEqual(0, On(session, Home).Fallen.Count, "its home map has no body of it");
        Assert.AreEqual(0, On(session, new(3)).Fallen.Count, "nor has a third map");
        Lights(On(session, Visited), (7, -3), "after the hero left the map and came back");

        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        var back = new Stand(loaded, Visited.RuntimeMap);
        Lights(back, (7, -3), "after a load on that map");
        var loot = loaded.LootItem(loaded.Version, Companion, Torch, _ => SessionInsertVerdict.Accepted);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (loot.Disposition, loot.Failure));
        Assert.AreEqual(1, back.Fallen.Count, "the looted body still lies there");
        Assert.IsFalse(Lit(back.Light), "without the torch it is dark");
        Assert.IsFalse(Lit(On(loaded, Visited).Light), "and stays dark when the map is entered again");
    }

    [TestMethod]
    public void The_light_goes_with_the_companion_from_map_to_map_and_through_a_load()
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Companion).Disposition);
        var away = On(session, Visited);
        away.Take();
        away.GiveAndWield();
        foreach (var map in new[] { Home, Visited, new SessionMapId(3), Visited })
            Assert.AreEqual(CarriedLightSize.Large, On(session, map).Light, $"on map {map.RuntimeMap}");
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        var back = new Stand(loaded, Visited.RuntimeMap);
        Assert.AreEqual(CarriedLightSize.Large, back.Light, "after a load on the visited map");
        back.Take();
        Assert.IsFalse(Lit(back.Light), "and taken back there");
        Assert.IsFalse(Lit(On(loaded, Home).Light), "it is dark at home too");
    }

    // None is dark, null the light of the map data. The torch lies in the pack at load, so only the session knows that it was worn (ARC-RENDER-6242, 0x467CB0, 0x467E80; RM3d).
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void An_npc_that_wore_and_lost_a_light_item_is_dark_and_one_that_never_wore_one_keeps_its_saved_light(int map)
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, Companion).Disposition);
        var stand = On(session, new(map));
        stand.Take();
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterStat(session.Version, Home, Companion, 22, 10).Disposition);
        Assert.IsNotNull(session.QueryNpcWearStamp(Companion), "the point write ran the rewield over nothing worn");
        Assert.IsNull(stand.Light, "it never wore a light item: its saved light stands");
        stand.GiveAndWield();
        Assert.AreEqual(CarriedLightSize.Large, stand.Light);
        stand.Take();
        Assert.AreEqual(CarriedLightSize.None, stand.Light, "it wore the torch: dark");
        foreach (var other in new[] { Home, Visited }) Assert.AreEqual(CarriedLightSize.None, On(session, other).Light, $"on map {other.RuntimeMap}");
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        Assert.AreEqual(CarriedLightSize.None, new Stand(loaded, loaded.QueryActor().Map.RuntimeMap).Light, "after a load");
    }

    [TestMethod]
    public void The_worn_items_are_read_only_when_they_or_the_points_changed()
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var stand = On(session, Visited);
        Assert.IsNull(session.QueryNpcWearStamp(Companion));
        Assert.IsNull(stand.Light);
        Assert.AreEqual(0, stand.Restock.LightReads, "an NPC nobody dressed is not read at all");
        stand.Take();
        stand.GiveAndWield();
        for (var tick = 0; tick < 50; tick++)
        {
            // What an AI tick writes: the revision moves, the worn items do not.
            Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, Visited, MapChangeKey.ForEntity(Companion, "test.tick"), tick + 1).Disposition);
            Assert.AreEqual(CarriedLightSize.Large, stand.Light);
        }
        Assert.AreEqual(1, stand.Restock.LightReads, "read once for the wield");
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterStat(session.Version, Visited, Companion, 23, 10).Disposition);
        Assert.AreEqual(CarriedLightSize.Large, stand.Light);
        Assert.AreEqual(2, stand.Restock.LightReads, "a tech point write recalculates (0x465530)");
        var wear = stand.Combat.WornItems(session, Companion)![EquipmentSlot.Shield];
        Assert.AreEqual(GameSessionDisposition.Changed, session.DamageItem(session.Version, Torch, wear.Baseline, ItemDurabilityLimits.MaxDamageStep).Disposition);
        Assert.IsFalse(Lit(stand.Light), "a broken torch is taken off");
        var reads = stand.Restock.LightReads;
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, Visited, MapChangeKey.ForEntity(Companion, "test.tick"), 99).Disposition);
        Assert.IsFalse(Lit(stand.Light));
        Assert.AreEqual(reads, stand.Restock.LightReads, "the answer without it is kept too");
    }

    [TestMethod]
    public void The_saved_light_of_a_visitor_nobody_dressed_comes_along()
    {
        const long SmallLight = 0x90080000, SmallColor = 0xA7583A;
        AreaAiNpc Lit(int index, long art, CellCoord at) => new(Entity(index), NpcRow() with { Key = Key(index), EffectiveFields = [Field(2, 5), Field(3, -4), .. NpcRow().EffectiveFields, Field(12, 0x80), Field(13, art), Field(14, SmallColor)] }, at);
        var (own, carried, dark, dressed, body) = (Lit(2, SmallLight, new(1, 1)), Lit(3, SmallLight, new(30, 40)), Lit(4, 0xFFFFFFFF, new(31, 40)), Lit(5, SmallLight, new(32, 40)), Lit(6, SmallLight, new(33, 40)));
        IReadOnlyList<AreaAiNpc> scene = [own];
        var lights = AreaCritterLights.Visitors(scene, [own, carried, dark, dressed], [(body, 7, 8)], [], [dressed.Entity]);
        CollectionAssert.AreEqual(new[] { (carried.Row.Key, 30L, 40L, 5, -4, false), (body.Row.Key, 33L, 40L, 7, 8, true) },
            lights.Select(one => (one.Light.Object, one.Light.X, one.Light.Y, one.Light.OffsetX, one.Light.OffsetY, one.Lies)).ToArray(), "the scene's own is the plan's, a dressed one's is recalculated");
        var light = lights[0].Light;
        Assert.IsTrue(light.Critter && light.Primary);
        Assert.AreEqual((1, 0, new AmbientColor(0xA7, 0x58, 0x3A), StationaryLightFlags.None), (light.ArtNumber, light.Frame, light.Color, light.Flags), "the runtime bit is dropped");
        var stood = AreaCritterLights.Place(light, new AreaCritterPose(carried.Row.Key, 31, 40, -40, 20));
        Assert.AreEqual((31L, 40L, 5, -4), (stood.X, stood.Y, stood.OffsetX, stood.OffsetY), "a step moves it with the body");
        Assert.AreEqual(0, AreaCritterLights.Visitors(scene, scene, [], [], []).Count);
        Assert.IsNull(ObjectLightReader.CritterPrimary(carried.Row with { Type = 14 }));
        Assert.IsNull(ObjectLightReader.CritterPrimary(Lit(3, 0x10080000, default).Row), "no light ART");
    }

    [TestMethod]
    public void The_light_stands_where_the_carried_companion_stands_and_not_on_its_home_cell()
    {
        var (template, area) = AreaVisitorTalkTests.Load();
        using var session = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, template.Entity).Disposition);
        using var source = new AreaOwnerFixture(motionBodies: true);
        var steps = AreaOwnerFixture.Steps(area, source.Streams[new(AreaSourceRole.Module)].Bytes, 7);
        var home = new CellCoord(checked((int)template.Speaker.WorldX), checked((int)template.Speaker.WorldY));
        AreaCompanionGroup At(CellCoord cell)
        {
            Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null, [.. AreaCompanionPlacement.Edits(template, Visited, cell, NeighborDirection.XPlus), new(Home, AreaCompanionPlacement.MapKey(template.Entity), Visited.RuntimeMap)]).Disposition);
            var group = AreaCompanionGroup.Create([template], steps, AreaChart.Exterior, session, Visited, SimulationTime.At(0));
            Assert.AreEqual(1, group.Companions.Count, string.Join("; ", group.Skipped));
            return group;
        }
        foreach (var shift in new[] { 1, 2 })
        {
            var cell = new CellCoord(home.X + shift, home.Y);
            var group = At(cell);
            var npc = AreaCompanionGroup.WithCarried([], group).Single();
            Assert.AreEqual((template.Entity, template.Key), (npc.Entity, npc.Row.Key), "the shown map's scene does not list it, the viewer asks for it all the same");
            var stood = AreaCritterLights.Stand(npc.Origin.X, npc.Origin.Y, npc.MapOffset.X, npc.MapOffset.Y, group.Poses().Single());
            Assert.AreEqual((cell.X, cell.Y), (stood.CellX, stood.CellY), "on the body's cell");
            Assert.AreEqual(group.StandOf(template.Key, npc.MapOffset), stood, "where everything drawn on its body stands");
        }
        // A companion the scene lists (its home map is shown) is asked once, with the scene's own row; without a group the scene is handed back.
        IReadOnlyList<AreaAiNpc> scene = [new(template.Entity, template.Speaker.Row, home)];
        Assert.AreSame(scene, AreaCompanionGroup.WithCarried(scene, At(home)));
        Assert.AreSame(scene, AreaCompanionGroup.WithCarried(scene, null));
    }
}
