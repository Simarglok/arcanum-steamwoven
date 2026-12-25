using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-WORLD-5877: one companion of map 1 goes through a fight on map 1 and on map 2: it is pointed at and ordered against, changes its look, is hit, dies, is looted, is loaded from a save, decays. What every reader answers
/// must be the same on both. Invented values, no original data.
/// </summary>
[TestClass]
public sealed class AreaCarriedCompanionEverywhereTests
{
    private static readonly SessionMapId Home = new(1), Visited = new(2);
    private static readonly CellCoord Stood = new(12, 20);
    private static readonly AreaObjectRecord NpcRow = AreaCarriedCompanionLightTests.NpcRow(), TorchRow = AreaCarriedCompanionLightTests.TorchRow();
    private static readonly string Companion = "oid:" + NpcRow.Key.ObjectIdSha256, Torch = "oid:" + TorchRow.Key.ObjectIdSha256;

    private static AreaInventoryMap HomeMap() => new(Home.RuntimeMap,
        new([new(Companion, SessionHolderKind.Npc, false, false, [], [Torch])], [new SessionSeedItem(Torch, new(new(SessionItemType.Generic, 15199, 6000, 6001), 7, 0, 0, null, []), null)]),
        new Dictionary<string, AreaObjectRecord> { [Companion] = NpcRow, [Torch] = TorchRow });

    private sealed class HomeRecords : IMapRecordSource
    {
        public MapRecordsLoad Load(int runtimeMap, CancellationToken token) => runtimeMap == Home.RuntimeMap ? new(HomeMap(), string.Empty) : new(null, "only the home map is read");
    }

    // The hosts a map change or a load makes anew over the shown map; the home map of the companion is read when somebody asks for it.
    private sealed class Stand
    {
        internal Stand(GameSessionOwner session, int shown)
        {
            (Session, Shown) = (session, shown);
            Contents = shown == Home.RuntimeMap ? HomeMap() : new AreaInventoryMap(shown, new([], []), new Dictionary<string, AreaObjectRecord>());
            Inventory = new([Contents], records: new HomeRecords());
            Assert.AreEqual(GameSessionFailure.None, Inventory.Attach(session));
            Inventory.AttachCompanionHome(session, Companion, Home.RuntimeMap);
            Inventory.AttachFallenHolders(session, shown);
            Combat = new(Inventory, session: () => session);
        }

        internal GameSessionOwner Session { get; }
        internal int Shown { get; }
        internal AreaInventoryMap Contents { get; }
        internal AreaInventoryHost Inventory { get; }
        internal AreaCombatHost Combat { get; }
        internal IAreaKnownObjects Known => Inventory.Known(Session, Shown);

        /// <summary>What every repaired reader says of the companion and of its torch now, one line each.</summary>
        internal IEnumerable<string> Answers(string when)
        {
            var known = Known;
            // The kit's and the client's Removed test over an NPC of the shown map's data.
            var facts = AreaRoundScan.Facts(Session, Combat, Contents, _ => known.Gone(Companion), Companion);
            yield return $"{when}: row {known.Critter(Companion)?.PrototypeNumber} item {known.Item(Torch)?.PrototypeNumber} pressed {known.CritterOf(NpcRow.Key)} here {known.StandsHere(Companion)} gone {known.Gone(Companion)}";
            yield return $"{when}: order target {AreaCompanionOrders.Target(Combat, Session, Shown, NpcRow.Key)}";
            yield return $"{when}: round {facts is not null}";
            // The attachee of an item script carries the shown map's number, whatever map lists the item.
            var scripts = new AreaItemScriptHost(Session, [Contents], null) { CarriedRows = entity => Inventory.CarriedItemRow(Session, entity) };
            yield return $"{when}: identified {scripts.IsIdentified(new(Shown, Torch))}";
            // A script that names the companion, alive or dead: its record, its list, its combat values and what it wears.
            var uses = new AreaUseScriptHost(Session, Shown, Contents.RuntimeMap == Home.RuntimeMap ? [NpcRow] : [], [Contents], null) { Known = () => known };
            var self = new Arcanum.Scripting.Scr.ScrObjectRef(Shown, Companion);
            yield return $"{when}: script knows {uses.KnowsObject(self)} type {uses.ObjectType(self)} holds {uses.HoldsItemNamed(self, 6000)}";
            yield return $"{when}: script build {WorldAssembly.ScriptNpcBuild(Combat, Session, Shown, Companion, false).Combat is not null} worn {WorldAssembly.ScriptNpcWorn(Combat, Session, Shown, Companion, false)?.Count}";
            yield return $"{when}: look {string.Join(" ", AreaBodyStyleChanges.Of(Session, known, entity => Combat.Fields(entity)?.Object.Flags, false).Select(one => $"{one.Key == NpcRow.Key} {one.Value}"))}";
            yield return $"{when}: deaths {string.Join(" ", Session.QueryCritterDeaths().Where(one => known.StandsHere(one.Entity)).Select(one => one.Entity))}";
            yield return $"{when}: holds {string.Join(" ", Inventory.View(Session, null, Shown, Companion).Loot.Select(line => line.Text))}";
            yield return $"{when}: hero holds {string.Join(" ", Inventory.View(Session, null, Shown).Pc.Select(line => line.Text))}";
        }
    }

    private sealed class Screen : IAreaRestockScreen
    {
        public int? ShownMap => null;
        public AreaPixelRect? GameWindow => null;
        public (double Width, double Height) WindowSize => (800, 600);
        public AreaPixelRect? BodyRect(AreaObjectKey key) => null;
    }

    [TestMethod]
    public void An_item_picked_up_on_another_map_is_judged_by_its_own_row()
    {
        const string found = "oid:9999999999999999999999999999999999999999999999999999999999999999";
        var row = TorchRow with { Key = TorchRow.Key with { ObjectIdSha256 = new string('9', 64), SourceIndex = 9 } };
        var item = new SessionSeedItem(found, new(new(SessionItemType.Generic, 15199, 6000, 6001), 7, 0, 0, null, []), Stood);
        using var session = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
        var inventory = new AreaInventoryHost([new AreaInventoryMap(Visited.RuntimeMap, new([], [item]), new Dictionary<string, AreaObjectRecord> { [found] = row })], records: new HomeRecords());
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        inventory.AttachCompanionHome(session, Companion, Home.RuntimeMap);
        var combat = new AreaCombatHost(inventory, session: () => session);
        var wielder = new AreaRestockHost(session, inventory, null, new Screen()).Wielder(Home, Companion, combat.Critter(Companion))!;
        Assert.IsNotNull(wielder.Items(new SessionInventoryItem(Torch, item.Facts)), "its own torch");
        Assert.IsNotNull(wielder.Items(new SessionInventoryItem(found, item.Facts)), "the one of the visited map, without a prototype to fall back to");
    }

    private static void Done(GameSessionDisposition disposition) => Assert.AreEqual(GameSessionDisposition.Changed, disposition);

    private static List<string> Fight(SessionMapId map)
    {
        var said = new List<string>();
        using var session = ConversationSessionFixture.CreateWithHero(map.RuntimeMap);
        Done(session.ForceJoinParty(session.Version, Companion).Disposition);
        MapChangeEdit[] placed = [.. AreaCompanionPlacement.Edits(Companion, Home, new(10, 20), map, Stood, NeighborDirection.XPlus)];
        Done(session.ApplyChanges(session.Version, null, map == Home ? placed : [.. placed, new(Home, AreaCompanionPlacement.MapKey(Companion), map.RuntimeMap)]).Disposition);
        var stand = new Stand(session, map.RuntimeMap);
        said.AddRange(stand.Answers("joined"));

        Done(session.WriteObjectFlag(session.Version, Companion, SessionObjectFlagField.Object, AreaBodyStyleRules.Translucent, true, false).Disposition);
        said.AddRange(stand.Answers("translucent"));

        var target = stand.Combat.Critter(Companion)!.Target;
        Done(session.ApplyDamage(session.Version, target, new LifeDamage { HitPoints = 3 }).Disposition);
        said.AddRange(stand.Answers($"hit {session.QueryLife(target).View?.Record.State}"));

        Done(session.Kill(session.Version, target).Disposition);
        said.AddRange(stand.Answers("dead"));
        said.AddRange(new Stand(session, map.RuntimeMap).Answers("dead, the map entered again"));

        using var loaded = ConversationSessionFixture.SaveAndLoad(session);
        var back = new Stand(loaded, map.RuntimeMap);
        said.AddRange(back.Answers("dead, loaded"));
        var elsewhere = new Stand(loaded, 3);
        Assert.IsFalse(elsewhere.Known.StandsHere(Companion), "a third map has no body of it");
        Assert.IsNull(AreaCompanionOrders.Target(elsewhere.Combat, loaded, 3, NpcRow.Key));

        Done(loaded.LootItem(loaded.Version, Companion, Torch, _ => SessionInsertVerdict.Accepted).Disposition);
        said.AddRange(back.Answers("looted"));

        Done(loaded.ApplyChanges(loaded.Version, null, [new(Home, MapChangeKey.ForEntity(Companion, GameSessionOwner.ObjectDestroyedProperty), 1)]).Disposition);
        said.AddRange(back.Answers("decayed"));
        return said;
    }

    [TestMethod]
    public void A_fight_away_from_home_answers_as_the_same_fight_at_home()
    {
        var (home, away) = (Fight(Home), Fight(Visited));
        CollectionAssert.AreEqual(home, away, string.Join("\n", home.Zip(away).Where(pair => pair.First != pair.Second).Select(pair => $"home {pair.First}\naway {pair.Second}")));

        // The answers themselves, so that two equal wrong ones do not pass.
        string Line(string start) => home.Single(line => line.StartsWith(start, StringComparison.Ordinal));
        Assert.AreEqual($"joined: row 28359 item 15199 pressed {Companion} here True gone False", Line("joined: row"));
        Assert.AreEqual($"joined: order target {SessionCombatant.Critter(Companion)}", Line("joined: order"));
        Assert.AreEqual("joined: identified True", Line("joined: identified"));
        foreach (var when in new[] { "joined", "dead, loaded" })
        {
            Assert.AreEqual($"{when}: script knows True type 16 holds True", Line($"{when}: script knows"));
            StringAssert.StartsWith(Line($"{when}: script build"), $"{when}: script build True");
        }
        Assert.AreEqual("looted: script knows True type 16 holds False", Line("looted: script knows"));
        Assert.AreEqual("joined: look ", Line("joined: look"));
        StringAssert.Contains(Line("translucent: look"), "True ");
        Assert.AreEqual("joined: deaths ", Line("joined: deaths"));
        Assert.AreEqual("dead, loaded: deaths " + Companion, Line("dead, loaded: deaths"));
        Assert.AreEqual("looted: holds ", Line("looted: holds"));
        StringAssert.Contains(Line("looted: hero holds"), Line("dead: holds")["dead: holds ".Length..], "the taken torch keeps its name and its weight");
        Assert.AreEqual($"decayed: row 28359 item 15199 pressed {Companion} here True gone True", Line("decayed: row"));
        Assert.AreEqual("joined: round True", Line("joined: round"));
        Assert.AreEqual("decayed: round False", Line("decayed: round"));
    }

    [TestMethod]
    public void The_body_of_a_carried_companion_lies_where_the_session_recorded_it_and_a_row_of_the_map_needs_no_record()
    {
        using var session = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
        Done(session.ForceJoinParty(session.Version, Companion).Disposition);
        Done(session.ApplyChanges(session.Version, null,
            [.. AreaCompanionPlacement.Edits(Companion, Home, new(10, 20), Visited, Stood, NeighborDirection.XPlus), new(Home, AreaCompanionPlacement.MapKey(Companion), Visited.RuntimeMap)]).Disposition);
        Assert.AreEqual((Stood, 0, 0), new Stand(session, Visited.RuntimeMap).Known.Place(Companion));
        Done(session.ApplyChanges(session.Version, null, [new(Home, SessionNpcOffset.Key(Companion), SessionNpcOffset.Encode((7, -3)))]).Disposition);
        Assert.AreEqual((Stood, 7, -3), new Stand(session, Visited.RuntimeMap).Known.Place(Companion));
        Assert.IsNull(new Stand(session, Home.RuntimeMap).Known.Place(Companion), "the home map asks its own row and movers");
        Assert.IsNull(new Stand(session, 3).Known.Place(Companion));
    }

    // Review of ARC-WORLD-5877: the map a companion comes from is remembered as another window, which does not list it; its own window is kept beside it.
    private sealed class TwoWindows(bool own) : IMapRecordSource
    {
        internal static AreaInventoryMap Other() => new(Home.RuntimeMap, new([], []) { Window = true }, new Dictionary<string, AreaObjectRecord>());
        public MapRecordsLoad Load(int runtimeMap, CancellationToken token) => new(Other(), string.Empty);
        public MapRecordsLoad LoadAround(int runtimeMap, string entity, CancellationToken token) => own ? new(HomeMap(), string.Empty) : new(null, "not read");
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void A_companion_of_another_window_of_its_home_map_is_found_by_its_key(bool windowRead)
    {
        using var session = ConversationSessionFixture.CreateWithHero(Home.RuntimeMap);
        Done(session.ForceJoinParty(session.Version, Companion).Disposition);
        var before = new AreaInventoryHost([TwoWindows.Other()], records: new TwoWindows(true));
        Assert.AreEqual(GameSessionFailure.None, before.Attach(session));
        before.AttachCompanionHome(session, Companion, Home.RuntimeMap);
        Done(session.PlaceActor(session.Version, session.QueryActor() with { Map = Visited }).Disposition);
        Done(session.ApplyChanges(session.Version, null,
            [.. AreaCompanionPlacement.Edits(Companion, Home, new(10, 20), Visited, Stood, NeighborDirection.XPlus), new(Home, AreaCompanionPlacement.MapKey(Companion), Visited.RuntimeMap)]).Disposition);
        // A window the resolver no longer keeps is not read here; the group's record answers then.
        var inventory = new AreaInventoryHost([new AreaInventoryMap(Visited.RuntimeMap, new([], []), new Dictionary<string, AreaObjectRecord>())], records: new TwoWindows(windowRead))
            { PartyRows = () => windowRead ? [] : [new(Companion, NpcRow, Home.RuntimeMap)] };
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        inventory.AttachCompanionHome(session, Companion, Home.RuntimeMap);
        var known = inventory.Known(session, Visited.RuntimeMap);
        Assert.IsNotNull(known.Critter(Companion));
        Assert.AreEqual(Companion, known.CritterOf(NpcRow.Key));
        Assert.AreEqual(SessionCombatant.Critter(Companion), AreaCompanionOrders.Target(new(inventory, session: () => session), session, Visited.RuntimeMap, NpcRow.Key));
    }

    [TestMethod]
    public void An_object_nobody_knows_and_an_item_are_no_critters()
    {
        using var session = ConversationSessionFixture.CreateWithHero(1);
        var known = new Stand(session, 1).Known;
        Assert.IsNull(known.Critter("oid:" + new string('9', 64)));
        Assert.IsNull(known.Critter(Torch));
        Assert.IsNull(known.Item(Companion));
        Assert.IsNull(known.CritterOf(TorchRow.Key));
        Assert.IsFalse(known.StandsHere(Torch));
        Assert.IsFalse(known.Gone("oid:" + new string('9', 64)), "nothing is known of it, so nobody says that it left");
    }
}
