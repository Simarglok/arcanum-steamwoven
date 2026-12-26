using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// A companion of map 1 with an inventory source, dismissed on map 1 and on map 2, where its list still lies on the seed of map 1, is scheduled and restocked the same
/// way; one the hero leads is left alone (0x4640C0, 0x463C60, ledger RK2, RK3, TL33; ARC-WORLD-5892). Invented values, no original data.
/// </summary>
[TestClass]
public sealed class AreaCarriedCompanionRestockTests
{
    private const int Source = 5, Axe = 4040;
    private static readonly SessionMapId Home = new(1), Visited = new(2);
    private static readonly AreaObjectRecord NpcRow = AreaCarriedCompanionLightTests.NpcRow(), TorchRow = AreaCarriedCompanionLightTests.TorchRow();
    private static readonly AreaObjectRecord CharmRow = Persistent(TorchRow with { Key = TorchRow.Key with { ObjectIdSha256 = new string('8', 64), SourceIndex = 8 } });
    private static readonly string Companion = Id(NpcRow), Torch = Id(TorchRow), Charm = Id(CharmRow);

    private static AreaObjectRecord Persistent(AreaObjectRecord row) =>
        row with { EffectiveFields = [.. row.EffectiveFields.Select(field => field.Slot == 36 ? AreaCarriedCompanionLightTests.Field(36, 0x2000) : field)] };

    private static string Id(AreaObjectRecord row) => "oid:" + row.Key.ObjectIdSha256;

    private static SessionSeedItem Item(string entity) => new(entity, new(new(SessionItemType.Generic, 15199, 6000, 6001), 7, 0, 0, null, []), null);

    // The torch goes at a restock; the charm carries the persistent flag and stays.
    private static AreaInventoryMap HomeMap() => new(Home.RuntimeMap,
        new([new(Companion, SessionHolderKind.Npc, false, false, [], [Torch, Charm])], [Item(Torch), Item(Charm)]),
        new Dictionary<string, AreaObjectRecord> { [Companion] = NpcRow, [Torch] = TorchRow, [Charm] = CharmRow },
        restock: new Dictionary<string, AreaRestockSeed> { [Companion] = new(Source, 0) }, persistent: [Charm]);

    private sealed class HomeRecords : IMapRecordSource
    {
        public MapRecordsLoad Load(int runtimeMap, CancellationToken token) => runtimeMap == Home.RuntimeMap ? new(HomeMap(), string.Empty) : new(null, "only the home map is read");
    }

    private sealed class Screen : IAreaRestockScreen
    {
        public int? ShownMap => null;
        public AreaPixelRect? GameWindow => null;
        public (double Width, double Height) WindowSize => (800, 600);
        public AreaPixelRect? BodyRect(AreaObjectKey key) => null;
    }

    // 25 coins and one axe, always.
    private static AreaBarterData Data() => AreaBarterData.Create(
        MesFile.Parse(Encoding.ASCII.GetBytes("{1}{A: 1,1}{2}{B: 1,1}{3}{C: 1,1}{4}{D: 1,1}{5}{Companion: 25,25 100,4020}")).File!, null,
        new Dictionary<int, CombatFields> { [Axe] = Fields((int)SessionItemType.Weapon, Axe), [AreaBarterData.GoldPrototype] = Fields((int)SessionItemType.Gold, AreaBarterData.GoldPrototype) });

    private static CombatFields Fields(int type, int prototype) =>
        new(CombatFieldOrigin.Prototype, new CombatObjectFields(type, prototype, 0, 0, 3000 + type, 33000 + type, 0, 40, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 10, 100, 0, 0, 0, 0, [], 0, 0, 0, 0), null, null, null, null, null, null);

    // The hosts a map change or a load makes anew over the shown map; the home map is read when somebody asks for the companion.
    private sealed class Stand
    {
        internal Stand(GameSessionOwner session, bool homeRead = true, AreaInventoryMap? contents = null)
        {
            Session = session;
            var shown = session.QueryActor().Map.RuntimeMap;
            Inventory = new([contents ?? (shown == Home.RuntimeMap ? HomeMap() : new AreaInventoryMap(shown, new([], []), new Dictionary<string, AreaObjectRecord>()))], records: new HomeRecords());
            Assert.AreEqual(GameSessionFailure.None, Inventory.Attach(session));
            if (homeRead) Inventory.AttachCompanionHome(session, Companion, Home.RuntimeMap);
            var combat = new AreaCombatHost(Inventory, session: () => session);
            var restock = new AreaRestockHost(session, Inventory, Data(), new Screen());
            World = new(() => combat, () => null, restock: () => restock);
        }

        internal GameSessionOwner Session { get; }
        internal AreaInventoryHost Inventory { get; }
        internal AreaEventWorld World { get; }

        internal GameSessionMutationResult? Schedule() => AreaRestockHost.Schedule(Session, Inventory, Companion);
        internal IReadOnlyList<SessionRestockFiring> Pass() => new FrameStep(Session, World).Jump(RestockRules.MaxDelayMs).Restocks;
        internal int[] Goods() => Session.QueryNpcHolder(Companion)!.Value.Holder.Items.Select(item => item.Facts.Kind.Prototype).ToArray();
        internal bool Holds(string item) => Session.QueryNpcHolder(Companion)!.Value.Holder.Items.Any(held => held.Entity == item);
    }

    private static void Done(GameSessionDisposition? disposition) => Assert.AreEqual(GameSessionDisposition.Changed, disposition);

    // The companion joins at home and goes to the map with the hero.
    private static GameSessionOwner Led(SessionMapId map, Action<GameSessionOwner>? beforeTheWay = null)
    {
        var session = ConversationSessionFixture.CreateWithHero(Home.RuntimeMap);
        Done(session.ForceJoinParty(session.Version, Companion).Disposition);
        beforeTheWay?.Invoke(session);
        if (map == Home) return session;
        Go(session, map);
        Done(session.ApplyChanges(session.Version, null, [.. AreaCompanionPlacement.Edits(Companion, Home, new(10, 20), map, new(12, 20), NeighborDirection.XPlus),
            new(Home, AreaCompanionPlacement.MapKey(Companion), map.RuntimeMap)]).Disposition);
        return session;
    }

    private static void Go(GameSessionOwner session, SessionMapId map) => Done(session.PlaceActor(session.Version, session.QueryActor() with { Map = map }).Disposition);
    private static void Dismiss(GameSessionOwner session) => Done(session.LeaveParty(session.Version, Companion, new PartyLeave(Force: true)).Disposition);

    private static void Restocked(Stand stand, SessionMapId map)
    {
        var fired = stand.Pass().Single();
        Assert.AreEqual((map, Companion, false, RestockStep.Regenerate), (fired.Map, fired.Holder, fired.Postponed, fired.Decision.Step));
        var done = fired.Regenerations.Single();
        Assert.AreEqual((SessionRestockOutcome.Regenerated, 1, 25, 0, 0), (done.Outcome, done.Removed, done.Coins, done.Refused, done.Skipped));
        Assert.IsNotNull(done.Wield, "the best items are chosen after it");
        Fresh(stand);
        Assert.AreEqual(0, stand.Session.QueryRestocks().Count, "a regeneration sets no new event");
    }

    private static void Fresh(Stand stand)
    {
        CollectionAssert.AreEqual(new[] { 15199, AreaBarterData.GoldPrototype, Axe }, stand.Goods());
        Assert.IsTrue(stand.Holds(Charm), "the persistent item stays");
        Assert.IsTrue(stand.Session.IsItemDestroyed(Torch));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void A_dismissed_companion_is_scheduled_and_restocked_where_it_stands(int at)
    {
        var map = new SessionMapId(at);
        using var session = Led(map);
        Dismiss(session);
        Done(new Stand(session).Schedule()?.Disposition);
        Assert.AreEqual((Companion, map), (session.QueryRestocks().Single().Holder, session.QueryRestocks().Single().Map));
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        Restocked(new Stand(loaded), map);
        using var again = ConversationSessionFixture.SaveAndLoad(loaded);
        Fresh(new Stand(again));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void A_companion_the_hero_leads_is_left_alone(int at)
    {
        using var session = Led(new(at));
        var stand = new Stand(session);
        Done(stand.Schedule()?.Disposition);
        var fired = stand.Pass().Single();
        Assert.AreEqual((RestockStep.None, 0), (fired.Decision.Step, fired.Regenerations.Count));
        Assert.IsTrue(stand.Holds(Torch));
    }

    // The event travels with the companion (TL33), so one set at home fires on the map it is dismissed on; the event waits there while the hero is elsewhere.
    [TestMethod]
    public void An_event_set_at_home_fires_on_the_map_the_companion_is_dismissed_on()
    {
        using var session = Led(Visited, owner => Done(new Stand(owner).Schedule()?.Disposition));
        Dismiss(session);
        Assert.AreEqual(Visited, session.QueryRestocks().Single().Map);
        Go(session, Home);
        var home = new Stand(session);
        Assert.AreEqual(0, home.Pass().Count, "the companion is not at home");
        Assert.IsTrue(home.Holds(Torch));
        Go(session, Visited);
        Restocked(new Stand(session), Visited);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    public void A_regeneration_asked_for_directly_finds_the_dismissed_companion(int at)
    {
        using var session = Led(new(at));
        Dismiss(session);
        var stand = new Stand(session);
        var result = session.RegenerateInventory(session.Version, Companion, stand.World);
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (result.Disposition, result.Failure));
        Fresh(stand);
    }

    // A companion that stands outside the shown window of a map is bound to no group, so nobody attached its home list: the event waits a minute and fires once the list is there.
    [TestMethod]
    public void The_event_waits_while_the_home_list_is_not_read()
    {
        using var session = Led(Visited);
        Dismiss(session);
        Done(new Stand(session).Schedule()?.Disposition);
        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        var waited = new Stand(loaded, homeRead: false).Pass().Single();
        Assert.AreEqual((true, 0), (waited.Postponed, waited.Regenerations.Count));
        Assert.AreEqual(Visited, loaded.QueryRestocks().Single().Map);
        Restocked(new Stand(loaded), Visited);
    }

    // The flag belongs to the item: one of the visited map the hero hands over stays as the companion's own does.
    [TestMethod]
    public void A_persistent_item_of_another_map_stays_too()
    {
        var row = Persistent(TorchRow with { Key = TorchRow.Key with { ObjectIdSha256 = new string('9', 64), SourceIndex = 9 } });
        var found = Id(row);
        var ground = new AreaInventoryMap(Visited.RuntimeMap, new([], [Item(found) with { Cell = new CellCoord(12, 20) }]), new Dictionary<string, AreaObjectRecord> { [found] = row }, persistent: [found]);
        using var session = Led(Visited);
        var stand = new Stand(session, contents: ground);
        Done(session.PickUpItem(session.Version, found, _ => SessionInsertVerdict.Accepted).Disposition);
        Done(session.GiveItemToNpc(session.Version, Companion, found, _ => SessionInsertVerdict.Accepted).Disposition);
        Dismiss(session);
        Done(session.RegenerateInventory(session.Version, Companion, stand.World).Disposition);
        Assert.IsTrue(stand.Holds(found) && stand.Holds(Charm));
        Assert.IsFalse(stand.Holds(Torch));
    }

    [TestMethod]
    public void A_companion_that_stands_on_another_map_than_the_hero_is_no_holder_here()
    {
        using var session = Led(Visited);
        Dismiss(session);
        Go(session, new(3));
        var stand = new Stand(session);
        Assert.IsNull(stand.Schedule());
        Assert.AreEqual(GameSessionFailure.UnknownHolder, session.RegenerateInventory(session.Version, Companion, stand.World).Failure);
        Assert.IsTrue(stand.Holds(Torch));
    }
}
