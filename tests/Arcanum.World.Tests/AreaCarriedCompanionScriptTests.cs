using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-SCRIPT-3530 (epic #3523, slice 7; ledger XM1–XM5): the scripts of a companion carried from its home map 1 to the shown map 2 run the whole engine, its
/// record read as one of the shown map's and its state kept on its home map. Synthetic scripts over the strict owner fixture (no original data).</summary>
[TestClass]
public sealed class AreaCarriedCompanionScriptTests
{
    private const byte Number = 3, GlobalFlag = 4, Local = 2, AttacheeRole = 1;
    private const int RanFlag = 2371, WieldsFlag = 2372, ItemName = 6000, NpcType = 16, WornLocation = 1004;
    private static readonly SessionMapId Home = new(1), Visited = new(2);

    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (Clause, Clause, Clause) If(Clause condition, Clause onTrue, Clause onFalse) => (condition, onTrue, onFalse);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));

    private static byte[] Program(params (Clause Condition, Clause OnTrue, Clause OnFalse)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
            foreach (var (offset, clause) in new[] { (0, lines[line].Condition), (44, lines[line].OnTrue), (88, lines[line].OnFalse) })
            {
                var slot = bytes.AsSpan(64 + line * 132 + offset, 44);
                BinaryPrimitives.WriteInt32LittleEndian(slot, clause.Type);
                for (var i = 0; i < clause.Operands.Length; i++) { slot[4 + i] = clause.Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], clause.Operands[i].Value); }
            }
        return bytes;
    }

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-3530-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            // 921: get object type of the attachee (a command the narrow set did not hold), global flag 2371 only for an NPC.
            Write("scr/00921type.scr", Program(
                Do(new(ScrCatalogue.Action.GetObjectType, (AttacheeRole, 0), (Local, 0))),
                If(new(ScrCatalogue.Condition.Equal, (Local, 0), N(NpcType)), new(ScrCatalogue.Action.Assign, (GlobalFlag, RanFlag), N(1)), new(ScrCatalogue.Action.DoNothing))));
            // 922: sets the slot's local flag 1.
            Write("scr/00922local.scr", Program(Do(new(ScrCatalogue.Action.SetLocalFlag, N(1)))));
            // 923: toggles the attachee off.
            Write("scr/00923toggle.scr", Program(Do(new(ScrCatalogue.Action.ToggleState, (AttacheeRole, 0)))));
            // 924: destroys the attachee.
            Write("scr/00924destroy.scr", Program(Do(new(ScrCatalogue.Action.Destroy, (AttacheeRole, 0)))));
            // 925: ARC-SCRIPT-4121: the attachee holds an item named 6000 sets global flag 2371, and one it wields sets 2372.
            Write("scr/00925items.scr", Program(
                If(new(ScrCatalogue.Condition.HasItemNamed, (AttacheeRole, 0), N(ItemName)), new(ScrCatalogue.Action.Assign, (GlobalFlag, RanFlag), N(1)), new(ScrCatalogue.Action.DoNothing)),
                If(new(ScrCatalogue.Condition.IsWieldingItem, (AttacheeRole, 0), N(ItemName)), new(ScrCatalogue.Action.Assign, (GlobalFlag, WieldsFlag), N(1)), new(ScrCatalogue.Action.DoNothing))));
            // 926, 927: ARC-WORLD-5730: a catching-thief script that runs and ends on run default, or on skip default.
            Write("scr/00926caught.scr", Program(Do(new(ScrCatalogue.Action.Assign, (GlobalFlag, RanFlag), N(1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00927caught.scr", Program(Do(new(ScrCatalogue.Action.Assign, (GlobalFlag, RanFlag), N(1))), Do(new(ScrCatalogue.Action.ReturnSkipDefault))));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static bool Flag(GameSessionOwner session, int flag) =>
        session.Flags.Read(new(new(Guid.NewGuid()), session.FlagVersion, new FlagId(flag))).Value == true;

    // The companion's record as its home map holds it: an NPC with one script slot at the point.
    private static AreaObjectRecord Record(AreaCompanionTemplate template, int point = ScrPoint.Heartbeat, int script = 922) => template.Speaker.Row with
    {
        // The fixture's stand-in body is a static of the area; a companion is a mobile object, named by its id.
        Key = template.Key with { Kind = AreaSourceKind.Mobile }, Type = NpcType,
        EffectiveFields = [.. template.Speaker.Row.EffectiveFields.Where(f => f.Slot is not (31 or 18)),
            new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(point, [0, 0, script])], null),
            new AreaFieldValue(18, AreaPresence.Value, AreaValueOrigin.Instance, 0u, [], null)],
    };

    private static AreaUseScriptHost Uses(GameSessionOwner session, ScriptContent content, AreaCompanionTemplate template, AreaObjectRecord? record) =>
        new(session, Visited.RuntimeMap, [], [], content, AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20),
            CritterCell = obj => obj.Map == Home.RuntimeMap && obj.Code == template.Entity ? new(13, 20) : null,
            Companions = () => record is null ? [] : [new(template.Entity, record, Home.RuntimeMap)] });

    private sealed class OtherWindow(AreaInventoryMap window) : IMapRecordSource
    {
        public MapRecordsLoad Load(int runtimeMap, CancellationToken token) => new(null, "the shown map is given");
        public MapRecordsLoad LoadAround(int runtimeMap, string entity, CancellationToken token) => new(window, string.Empty);
    }

    [TestMethod]
    public void A_companion_of_another_window_of_the_shown_map_answers_holds_and_wields_from_its_own_list()
    {
        // ARC-SCRIPT-4121: one map number, two windows; the shown window does not list the companion, its own window does.
        WithContent(content =>
        {
            var (template, _) = AreaVisitorTalkTests.Load();
            var companion = Record(template, script: 925);
            var item = "oid:" + new string('d', 64);
            var itemRow = companion with { Key = companion.Key with { ObjectIdSha256 = new string('d', 64) }, Type = 5 };
            var shown = new AreaInventoryMap(Home.RuntimeMap, new([], []) { Window = true }, new Dictionary<string, AreaObjectRecord>());
            var own = new AreaInventoryMap(Home.RuntimeMap, new([new SessionSeedHolder(template.Entity, SessionHolderKind.Npc, false, false, [], [item])],
                    [new SessionSeedItem(item, new(new(SessionItemType.Weapon, 8000, ItemName, ItemName), 1, 0, WornLocation, null, []), null)]) { Window = true },
                new Dictionary<string, AreaObjectRecord> { [template.Entity] = companion, [item] = itemRow });
            using var session = ConversationSessionFixture.CreateWithHero(Home.RuntimeMap);
            var inventory = new AreaInventoryHost([shown], records: new OtherWindow(own));
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            var uses = new AreaUseScriptHost(session, Home.RuntimeMap, [], [], content, AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20),
                CritterCell = _ => new(13, 20), Companions = () => [new(template.Entity, companion, Home.RuntimeMap)] });
            var self = new ScrObjectRef(Home.RuntimeMap, template.Entity);
            Assert.IsFalse(((IScrObjectQueries)uses).HoldsItemNamed(self, ItemName), "the shown window's seed lists no list of him");

            var combat = new AreaCombatHost(inventory, session: () => session);
            Assert.IsNull(combat.Holder(session, template.Entity));
            var revision = session.Version.Revision;
            inventory.AttachCompanionHome(session, template.Entity, Home.RuntimeMap);
            Assert.AreEqual(revision, session.Version.Revision, "a seed is not session state");
            Assert.IsNotNull(combat.Holder(session, template.Entity), "the combat host's kept answer is dropped by the attach");
            var ran = uses.RunHeartbeat(companion, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(Flag(session, RanFlag), "holds");
            Assert.IsTrue(Flag(session, WieldsFlag), "wields");
            Assert.IsNotNull(inventory.KnownRow(item), "the item's row names it");

            // A window move attaches the shown window again; the next binding of the companions adds the list again.
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            Assert.IsNull(session.QueryMapHolder(Home, template.Entity));
            inventory.AttachCompanionHome(session, template.Entity, Home.RuntimeMap);
            CollectionAssert.AreEqual(new[] { item }, session.QueryMapHolder(Home, template.Entity)!.Items.Select(listed => listed.Entity).ToArray());

            // What the session refuses.
            Assert.AreEqual(GameSessionFailure.InventoryUnavailable, session.AttachWindowHolder(Visited, own.Seed, template.Entity).Failure);
            Assert.AreEqual(GameSessionFailure.InvalidInventorySeed, session.AttachWindowHolder(Home, own.Seed, "oid:" + new string('e', 64)).Failure);
            Assert.AreEqual(GameSessionDisposition.NoChange, session.AttachWindowHolder(Home, own.Seed, template.Entity).Disposition);
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_list_of_a_dead_or_destroyed_npc_of_another_window_is_attached_again_after_a_window_move_and_a_load(bool destroyed)
    {
        // ARC-SCRIPT-4131: a companion of another window dies or is destroyed on the shown window; its dropped item must stay listed.
        var (template, _) = AreaVisitorTalkTests.Load();
        var companion = Record(template);
        var item = "oid:" + new string('d', 64);
        var kept = "oid:" + new string('f', 64);
        AreaObjectRecord Row(char id) => companion with { Key = companion.Key with { ObjectIdSha256 = new string(id, 64) }, Type = 5 };
        SessionSeedItem Item(string entity, bool invulnerable) => new(entity,
            new SessionItemFacts(new(SessionItemType.Food, 4601, 3601, 33601), 5, 0, 0, null, []) { Invulnerable = invulnerable }, null);
        var shown = new AreaInventoryMap(Home.RuntimeMap, new([], []) { Window = true }, new Dictionary<string, AreaObjectRecord>());
        var own = new AreaInventoryMap(Home.RuntimeMap, new([new SessionSeedHolder(template.Entity, SessionHolderKind.Npc, false, false, [], [item, kept])],
                [Item(item, true), Item(kept, false)]) { Window = true },
            new Dictionary<string, AreaObjectRecord> { [template.Entity] = companion, [item] = Row('d'), [kept] = Row('f') });
        var stands = new CellCoord(13, 20);
        using var first = ConversationSessionFixture.CreateWithHero(Home.RuntimeMap);
        var inventory = new AreaInventoryHost([shown], records: new OtherWindow(own));
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(first));
        // It stands away from its stored place, as a follower brought to the shown window does.
        Assert.AreEqual(GameSessionDisposition.Changed, first.ApplyChanges(first.Version, null,
            AreaCompanionPlacement.Edits(template, Home, stands, Arcanum.Simulation.Movement.NeighborDirection.XPlus)).Disposition);
        inventory.AttachCompanionHome(first, template.Entity, Home.RuntimeMap);
        inventory.AttachFallenWindowHolders(first, Home.RuntimeMap);
        if (destroyed) Assert.AreEqual(GameSessionDisposition.Changed, first.DestroyMapNpc(first.Version, Home, template.Entity, stands).Disposition);
        else
        {
            Assert.AreEqual(GameSessionDisposition.Changed, first.Kill(first.Version, SessionLifeTarget.Critter(template.Entity, new LifeFacts(), LifeState.Unharmed)).Disposition);
            // What a critical miss's weapon drop writes.
            Assert.AreEqual(GameSessionDisposition.Changed, first.ApplyChanges(first.Version, null,
                [new(Home, MapChangeKey.ForEntity(item, GameSessionOwner.ItemDroppedProperty), GameSessionOwner.ItemDroppedValue(stands))]).Disposition);
        }

        void Check(GameSessionOwner session)
        {
            var host = new AreaInventoryHost([shown], records: new OtherWindow(own));
            Assert.AreEqual(GameSessionFailure.None, host.Attach(session));
            Assert.IsNull(session.QueryMapHolder(Home, template.Entity), "the attached shown window lists no list of it");
            host.AttachFallenWindowHolders(session, Home.RuntimeMap);
            var view = session.QueryMapInventory(Home)!;
            Assert.AreEqual((item, stands), view.Ground.Select(ground => (ground.Item.Entity, ground.Cell)).Single());
            CollectionAssert.AreEqual(new[] { kept }, view.Holders.Single(holder => holder.Entity == template.Entity).Items.Select(listed => listed.Entity).ToArray());
            Assert.IsNotNull(host.KnownRow(item), "the item's row names it");
            // ARC-SCRIPT-4140: the viewer draws the dropped item from the row the host added (the shown scene has none for it) and picks it under its own key.
            Assert.AreEqual(Row('d').Key, host.AddedRow(item)!.Key);
            Assert.IsNull(host.AddedRow("oid:" + new string('0', 64)));
            // ARC-SCRIPT-4864: a click on the dead NPC's own body (its row's key) opens its list; a key of no added NPC is no target.
            var body = host.Target(session, Home.RuntimeMap, companion.Key);
            if (destroyed) Assert.IsNull(body, "a destroyed NPC leaves no body to loot");
            else
            {
                Assert.AreEqual((AreaInventoryTargetKind.DeadNpc, template.Entity), (body?.Kind ?? default, body?.Entity));
                Assert.IsTrue(host.IsDeadNpc(session, Home.RuntimeMap, companion.Key));
            }
            Assert.IsNull(host.Target(session, Home.RuntimeMap, Row('e').Key));
        }

        // A window move (a new host over the shown window), then a quick load.
        Check(first);
        using var loaded = ConversationSessionFixture.SaveAndLoad(first);
        Check(loaded);
    }

    [TestMethod]
    [DataRow(926, false, true)]
    [DataRow(926, true, false)]
    [DataRow(927, false, false)]
    [DataRow(927, true, false)]
    public void A_carried_victims_catching_thief_script_runs_and_its_answer_decides(int script, bool led, bool attacked)
    {
        // ARC-WORLD-5730 (PP7): run default goes on to the leader test and then the attack event; skip default stops before both.
        WithContent(content =>
        {
            var (template, _) = AreaVisitorTalkTests.Load();
            var record = Record(template, AreaUseScriptHost.CatchingThiefPoint, script);
            using var session = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
            if (led) Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, template.Entity).Disposition);
            var uses = Uses(session, content, template, record);
            var attacks = new List<string>();
            var caught = AreaPickPocket.Caught(session, record, template.Entity, row => uses.RunCatchingThief(row, session.Rules.Scripts), attacks.Add);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, caught.Script?.Outcome, caught.Detail);
            Assert.IsTrue(Flag(session, RanFlag), "the script ran on the visited map");
            Assert.AreEqual((attacked, attacked ? 1 : 0), (caught.AttackEvent, attacks.Count), caught.Detail);
            Assert.AreEqual(led, session.QueryCompanion(template.Entity).LedByPc, "the party is as before");
        });
    }

    private sealed class HomeMap(AreaInventoryMap home) : IMapRecordSource
    {
        public MapRecordsLoad Load(int runtimeMap, CancellationToken token) => runtimeMap == home.RuntimeMap ? new(home, string.Empty) : new(null, "no such map");
    }

    [TestMethod]
    public void The_body_of_a_companion_that_died_on_a_map_of_another_number_is_a_loot_target_there_and_not_at_home()
    {
        // ARC-WORLD-5729: the list is on the home map's seed, the body on the visited map.
        var (template, _) = AreaVisitorTalkTests.Load();
        var companion = Record(template);
        string taken = "oid:" + new string('d', 64), kept = "oid:" + new string('f', 64);
        AreaObjectRecord Row(char id) => companion with { Key = companion.Key with { ObjectIdSha256 = new string(id, 64) }, Type = 5 };
        SessionSeedItem Item(string entity) => new(entity, new SessionItemFacts(new(SessionItemType.Food, 4601, 3601, 33601), 5, 0, 0, null, []), null);
        var shown = new AreaInventoryMap(Visited.RuntimeMap, new([], []), new Dictionary<string, AreaObjectRecord>());
        var own = new AreaInventoryMap(Home.RuntimeMap, new([new SessionSeedHolder(template.Entity, SessionHolderKind.Npc, false, false, [], [taken, kept])], [Item(taken), Item(kept)]),
            new Dictionary<string, AreaObjectRecord> { [template.Entity] = companion, [taken] = Row('d'), [kept] = Row('f') });
        using var first = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
        Assert.AreEqual(GameSessionDisposition.Changed, first.ApplyChanges(first.Version, null,
            [.. AreaCompanionPlacement.Edits(template, Visited, new CellCoord(13, 20), NeighborDirection.XPlus), new(Home, AreaCompanionPlacement.MapKey(template.Entity), Visited.RuntimeMap)]).Disposition);
        var living = new AreaInventoryHost([shown], records: new HomeMap(own));
        Assert.AreEqual(GameSessionFailure.None, living.Attach(first));
        living.AttachFallenHolders(first, Visited.RuntimeMap);
        Assert.IsNull(living.Target(first, Visited.RuntimeMap, companion.Key), "a living companion is no loot target");
        Assert.IsNull(living.AddedRow(template.Entity), "and no body of it is drawn");
        Assert.AreEqual(GameSessionDisposition.Changed, first.Kill(first.Version, SessionLifeTarget.Critter(template.Entity, new LifeFacts(), LifeState.Unharmed)).Disposition);

        AreaInventoryHost Check(GameSessionOwner session, params string[] items)
        {
            var host = new AreaInventoryHost([shown], records: new HomeMap(own));
            Assert.AreEqual(GameSessionFailure.None, host.Attach(session));
            host.AttachFallenHolders(session, Visited.RuntimeMap);
            var body = host.Target(session, Visited.RuntimeMap, companion.Key);
            Assert.AreEqual((AreaInventoryTargetKind.DeadNpc, template.Entity), (body?.Kind ?? default, body?.Entity));
            Assert.IsTrue(host.IsDeadNpc(session, Visited.RuntimeMap, companion.Key));
            Assert.AreEqual(((long?)13, (long?)20), (body!.Row.WorldX, body.Row.WorldY), "the hero walks to where it lies, not to its stored cell at home");
            Assert.AreEqual((template.Entity, (long?)13, (long?)20), host.FallenHere(session, Visited.RuntimeMap).Select(f => (f.Entity, f.Row.WorldX, f.Row.WorldY)).Single());
            Assert.AreEqual(AreaContainerOpenOutcome.Opened, AreaContainerLoot.Body(session, Visited.RuntimeMap, template.Entity, body!.Row, null).Outcome);
            CollectionAssert.AreEqual(items, host.View(session, null, Visited.RuntimeMap, template.Entity).Loot.Select(line => line.Entity).ToArray());
            // The home map holds no body of it: neither its stored row nor its list there is one to loot.
            var atHome = new AreaInventoryHost([own]);
            Assert.IsNull(atHome.Target(session, Home.RuntimeMap, companion.Key));
            Assert.IsFalse(atHome.IsDeadNpc(session, Home.RuntimeMap, companion.Key));
            return host;
        }

        var host = Check(first, taken, kept);
        Assert.AreEqual(GameSessionDisposition.Changed, host.Loot(first, template.Entity, taken).Disposition);
        Assert.AreEqual(Home, first.QueryPcInventory().Single().Origin, "the item keeps the map its row is of");
        Check(first, kept);
        using var loaded = ConversationSessionFixture.SaveAndLoad(first);
        var last = Check(loaded, kept);
        Assert.AreEqual(1, loaded.QueryPcInventory().Count);
        // A script's destroy of the body leaves nothing to press on or to cast at.
        Assert.AreEqual(GameSessionDisposition.Changed, loaded.DestroyMapNpc(loaded.Version, Home, template.Entity, new CellCoord(13, 20), dropMap: Visited).Disposition);
        Assert.IsNull(last.Target(loaded, Visited.RuntimeMap, companion.Key));
        Assert.AreEqual(0, last.FallenHere(loaded, Visited.RuntimeMap).Count);
    }

    [TestMethod]
    public void A_carried_companions_deferred_call_runs_a_command_of_the_whole_set_over_its_home_record()
    {
        WithContent(content =>
        {
            var (template, area) = AreaVisitorTalkTests.Load();
            foreach (var known in new[] { true, false })
            {
                using var session = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
                var talk = new AreaConversationHost(area, Visited, [], content, session, party: true, null);
                var speaker = talk.AdmitVisitor(template, out var refusal)!;
                Assert.IsNull(refusal);
                var uses = Uses(session, content, template, known ? Record(template) : null);
                talk.Scripts.QueryHost = () => uses;
                var pc = new SessionScriptRole(Visited, SessionEventKinds.PlayerEntity);
                Assert.IsTrue(talk.RunCall(new(921, 0, pc, new(Visited, AreaConversationState.EntityId(speaker.Row))), out var detail), detail);
                Assert.AreEqual(known, Flag(session, RanFlag), "the object type is read from the companion's record; without it the line fails alone");
            }
        });
    }

    [TestMethod]
    public void A_carried_companions_heartbeat_runs_and_keeps_its_slot_on_the_home_map()
    {
        WithContent(content =>
        {
            var (template, _) = AreaVisitorTalkTests.Load();
            using var session = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
            var record = Record(template);
            var uses = Uses(session, content, template, record);
            var ran = uses.RunHeartbeat(record, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(922, ran.Run!.Script);
            Assert.AreEqual(2u, uses.Slot(new(Visited.RuntimeMap, template.Entity), ScrPoint.Heartbeat)!.Value.LocalFlags);
            Assert.AreEqual(Home, session.QueryObjectRecordMap(MapChangeKey.ForEntity(template.Entity, "scr19.lf")), "the state stays on the record's map");
        });
    }

    [TestMethod]
    public void A_carried_companion_is_among_the_critters_around_the_hero_and_its_toggle_is_kept_on_the_home_map()
    {
        WithContent(content =>
        {
            var (template, _) = AreaVisitorTalkTests.Load();
            using var session = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
            var record = Record(template, script: 923);
            var uses = Uses(session, content, template, record);
            var companion = new ScrObjectRef(Visited.RuntimeMap, template.Entity);
            CollectionAssert.Contains(uses.CrittersInVicinity(uses.Pc).ToArray(), companion);
            var ran = uses.RunHeartbeat(record, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(AreaUseScriptHost.SwitchedOff(session, Visited.RuntimeMap, template.Entity), "an object is off wherever it is asked about");
            Assert.AreEqual(Home, session.QueryObjectRecordMap(MapChangeKey.ForEntity(template.Entity, "obj.off")));
            CollectionAssert.DoesNotContain(uses.CrittersInVicinity(uses.Pc).ToArray(), companion);
        });
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void A_script_destroys_a_companion_carried_from_another_map_on_the_map_that_keeps_its_record(bool joined)
    {
        WithContent(content =>
        {
            var (template, _) = AreaVisitorTalkTests.Load();
            using var session = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(Home, HomeSeed(template.Entity)).Disposition);
            if (joined) Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, template.Entity).Disposition);
            // The away record a visitor's body is read by.
            Assert.AreEqual(GameSessionDisposition.Changed, session.ApplyChanges(session.Version, null,
                AreaCompanionPlacement.Edits(template, Visited, new(13, 20), Arcanum.Simulation.Movement.NeighborDirection.XPlus)).Disposition);
            Assert.AreEqual(1, AreaVisitors.Here(session, Visited, []).Count);
            var record = Record(template, script: 924);
            var uses = Uses(session, content, template, record);
            var ran = uses.RunHeartbeat(record, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(AreaUseScriptHost.Destroyed(session, Home.RuntimeMap, template.Entity));
            Assert.AreEqual(CompanionStanding.Free, session.QueryCompanion(template.Entity).Standing);
            var lying = session.QueryPlacedItems().Single();
            Assert.AreEqual(("relic", Home, Visited, new CellCoord(13, 20)), (lying.Entity, lying.Origin!.Value, lying.Map, lying.Cell));
            Assert.AreEqual(0, AreaVisitors.Here(session, Visited, []).Count, "no body of it is read again");
            CollectionAssert.DoesNotContain(uses.CrittersInVicinity(uses.Pc).ToArray(), new ScrObjectRef(Visited.RuntimeMap, template.Entity));
        });
    }

    [TestMethod]
    public void A_script_destroys_a_follower_of_the_PC_on_its_own_map()
    {
        WithContent(content =>
        {
            var (template, _) = AreaVisitorTalkTests.Load();
            using var session = ConversationSessionFixture.CreateWithHero(Home.RuntimeMap);
            Assert.AreEqual(GameSessionDisposition.Changed, session.AttachMapInventory(Home, HomeSeed(template.Entity)).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, template.Entity).Disposition);
            var record = Record(template, script: 924);
            var uses = new AreaUseScriptHost(session, Home.RuntimeMap, [], [], content, AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20),
                CritterCell = _ => new(13, 20), Companions = () => [new(template.Entity, record, Home.RuntimeMap)] });
            var ran = uses.RunHeartbeat(record, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(AreaUseScriptHost.Destroyed(session, Home.RuntimeMap, template.Entity));
            Assert.AreEqual(0, session.QueryFollowers(SessionEventKinds.PlayerEntity).Count);
            Assert.IsNotNull(session.QueryMapChange(Home, MapChangeKey.ForEntity("relic", GameSessionOwner.ItemDroppedProperty)));
        });
    }

    // ARC-SCRIPT-4250 (FM1): the companion body named by its home map, as a tile script's triggerer and a deferred call's role name it, standing on the shown map.
    private const byte TriggererRole = 0, PlayerRole = 21;
    private static readonly (byte, int) Body = (TriggererRole, 0), Hero = (PlayerRole, 0);
    private const int BodyScript = 940;

    private static readonly Dictionary<string, Clause> BodyActions = new()
    {
        ["animate"] = new(ScrCatalogue.Action.PerformAnimation, Body, N(10)),
        ["prone"] = new(ScrCatalogue.Action.BecomeProne, Body),
        ["steal"] = new(ScrCatalogue.Action.StealCoins, Body, Hero),
        ["walk"] = new(ScrCatalogue.Action.WalkTo, Body, N(14), N(21)),
        ["run"] = new(ScrCatalogue.Action.RunTo, Body, N(14), N(21)),
        ["heal"] = new(ScrCatalogue.Action.HealHitPoints, Body, N(5)),
        ["fatigue"] = new(ScrCatalogue.Action.HealFatigue, Body, N(5)),
        ["poison"] = new(ScrCatalogue.Action.HealPoison, Body, N(5)),
        ["damage"] = new(ScrCatalogue.Action.Damage, Body, N(5), N(0)),
        ["cast by"] = new(ScrCatalogue.Action.CastSpell, Body, N(7), Hero),
        ["cast on"] = new(ScrCatalogue.Action.CastSpellOn, N(7), Body),
        ["stop spell"] = new(ScrCatalogue.Action.StopSpellOnObject, N(7), Body),
        ["reaction"] = new(ScrCatalogue.Action.AdjustReaction, Body, Hero, N(5)),
        ["kill"] = new(ScrCatalogue.Action.Kill, Body),
        ["teleport"] = new(ScrCatalogue.Action.Teleport, Body, N(5001), N(14), N(21)),
        ["stop attacking"] = new(ScrCatalogue.Action.StopAttacking, Body),
        ["standpoint"] = new(ScrCatalogue.Action.SetDayStandpoint, Body, N(14), N(21)),
        ["faction"] = new(ScrCatalogue.Action.SetFaction, Body, N(9)),
        ["toggle"] = new(ScrCatalogue.Action.ToggleState, Body),
        ["mastery"] = new(ScrCatalogue.Action.GiveSpellMastery, Body, N(1)),
        ["skill use"] = new(ScrCatalogue.Action.UseItemWithSkill, Body, Body, Hero, N(1), N(0)),
        ["create near"] = new(ScrCatalogue.Action.CreateObject, N(4601), Body),
        ["dialog"] = new(ScrCatalogue.Action.Dialog, N(1)),
    };

    // One tile script of one action on its triggerer, run for the body over a world that records each hook call.
    private static void WithBodyAction(string action, Action<GameSessionOwner, AreaUseScriptHost, Func<AreaScriptedUse>, List<string>, string> test, bool stands = true)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-4250-");
        try
        {
            foreach (var (relative, bytes) in new[] { ("tig.dat", AreaOwnerFixture.Dat()), ("modules/Syn.dat", AreaOwnerFixture.Dat()),
                ($"scr/00{BodyScript}body.scr", Program(Do(BodyActions[action]))) })
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            var (template, _) = AreaVisitorTalkTests.Load();
            using var session = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
            // The record holds the script at the hit point too, for a run with the body as the attachee.
            var record = Record(template, ScrPoint.Hit, BodyScript);
            var calls = new List<string>();
            string Note(string call) { calls.Add(call); return "done"; }
            string Name(ScrObjectRef obj) => $"{obj.Map}:{(obj.Code == template.Entity ? "body" : obj.Code)}";
            string Id(string? code) => code == template.Entity ? "body" : code ?? "none";
            var herb = new AreaPrototypeItem(new(SessionItemType.Food, 10061, 7001, 10061), 0x1234, new(1));
            var world = AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20), Item = number => number == 4601 ? herb : null, DropMap = () => new OpenDrop(),
                Kill = obj => { Note($"kill {Name(obj)}"); return true; }, CanKill = obj => { Note($"can-kill {Name(obj)}"); return true; },
                CritterCell = obj => stands && obj.Map == Home.RuntimeMap && obj.Code == template.Entity ? new(13, 20) : null,
                Companions = () => [new(template.Entity, record, Home.RuntimeMap)],
                ScriptWalk = (npc, cell, run) => Note($"{(run ? "run" : "walk")} {Id(npc)} {cell.X},{cell.Y}"),
                HealFatigue = (obj, amount) => { Note($"fatigue {Name(obj)} {amount}"); return true; },
                ScriptAnimate = (npc, animation) => Note($"animate {Id(npc)} {animation}"),
                ScriptSteal = (thief, victim) => Note($"steal {Id(thief)} {Id(victim)}"),
                ScriptProne = npc => Note($"prone {Id(npc)}"),
                ScriptCast = (caster, target, spell, _, _) => Note($"cast {Id(caster)} {Id(target)} {spell}"),
                ScriptDamage = (victim, amount, _, _) => Note($"damage {Id(victim)} {amount}"),
                ScriptHeal = (victim, amount) => Note($"heal {Id(victim)} {amount}"),
                ScriptHealLife = (victim, fatigue, poison) => Note($"heal-life {Id(victim)} {fatigue} {poison}"),
                ScriptStopSpell = (obj, spell) => Note($"stop-spell {Id(obj)} {spell}"),
                ScriptReaction = (npc, value, _) => Note($"reaction {Id(npc)} {value}"),
                NpcTeleportRefusal = _ => null, RequestNpcTeleport = teleport => Note($"teleport {Id(teleport.Object.Code)} {teleport.X},{teleport.Y}"),
                ScriptUseItemWithSkill = (npc, _, _, _, _) => Note($"skill-use {Id(npc)}"),
                Vitals = npc => { Note($"vitals {Id(npc)}"); return new(10, 20, 5, 8, 0); },
                Aptitude = npc => { Note($"aptitude {Id(npc)}"); return 0; },
                CanSee = (from, to) => { Note($"see {Id(from)} {Id(to)}"); return true; },
                CanHear = (from, to) => { Note($"hear {Id(from)} {Id(to)}"); return true; } };
            var uses = new AreaUseScriptHost(session, Visited.RuntimeMap, [], [], content, world);
            var placed = new Arcanum.Data.Maps.MapPlacedScript(Arcanum.Data.Maps.MapTransitionTrigger.TileEntry, new(0, 0), -1, new(13, 20), 0, 0, BodyScript);
            test(session, uses, () => uses.RunPlaced(placed, session.Rules.Scripts, triggerer: new ScrObjectRef(Home.RuntimeMap, template.Entity)), calls, template.Entity);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    [DataRow("animate", "animate body 10")]
    [DataRow("prone", "prone body")]
    [DataRow("steal", "steal body pc")]
    [DataRow("walk", "walk body 14,21")]
    [DataRow("run", "run body 14,21")]
    [DataRow("heal", "heal body 5")]
    [DataRow("fatigue", "fatigue 2:body 5")]
    [DataRow("poison", "heal-life body 0 5")]
    [DataRow("damage", "damage body 5")]
    [DataRow("cast by", "cast body pc 7")]
    [DataRow("cast on", "cast none body 7")]
    [DataRow("stop spell", "stop-spell body 7")]
    [DataRow("reaction", "reaction body 5")]
    [DataRow("kill", "can-kill 2:body|kill 2:body")]
    [DataRow("teleport", "teleport body 14,21")]
    public void A_body_named_by_its_home_map_takes_the_action_through_the_world(string action, string expected)
    {
        WithBodyAction(action, (_, _, run, calls, _) =>
        {
            var ran = run();
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(expected.Replace(" pc", $" {Arcanum.Simulation.Ai.AiSchedulerRules.Pc}"), string.Join('|', calls));
        });
    }

    [TestMethod]
    public void A_body_named_by_its_home_map_takes_stop_attacking_standpoint_faction_and_toggle()
    {
        WithBodyAction("stop attacking", (_, _, run, _, _) => { var ran = run(); Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail); });
        WithBodyAction("standpoint", (session, _, run, _, entity) =>
        {
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, run().Outcome);
            Assert.IsNotNull(session.QueryMapChange(Home, SessionNpcStandpoint.Key(entity, true)));
        });
        WithBodyAction("faction", (session, _, run, _, entity) =>
        {
            var ran = run();
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(9L, session.QueryMapChange(Home, MapChangeKey.ForEntity(entity, AreaUseScriptHost.FactionProperty)));
        });
        WithBodyAction("toggle", (session, uses, run, _, entity) =>
        {
            var ran = run();
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.IsTrue(AreaUseScriptHost.SwitchedOff(session, Home.RuntimeMap, entity));
            Assert.AreEqual(true, uses.IsSwitchedOff(new(Visited.RuntimeMap, entity)), "an object is off wherever it is asked about");
            // The second toggle names it by the shown map.
            Assert.IsTrue(uses.ApplyMadeRequest(new(ScrObjectStateChange.ToggleOff, new(Visited.RuntimeMap, entity))).Ok);
            Assert.IsFalse(AreaUseScriptHost.SwitchedOff(session, Home.RuntimeMap, entity));
        });
    }

    [TestMethod]
    [DataRow("mastery", "needs its sheet")]
    [DataRow("skill use", "use item with skill 1 is not modelled")]
    public void A_body_named_by_its_home_map_passes_the_object_test_of_a_further_check(string action, string refusal)
    {
        // The fixture record has no sheet and the skill takes no modifier: the run is refused by the check after the one of who the NPC is.
        WithBodyAction(action, (_, _, run, _, _) => StringAssert.Contains(run().Detail, refusal));
    }

    [TestMethod]
    public void A_creation_near_a_body_named_by_its_home_map_lands_on_the_shown_map()
    {
        WithBodyAction("create near", (session, _, run, _, _) =>
        {
            var ran = run();
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(Visited, session.QueryPlacedItems().Single().Map);
        });
    }

    [TestMethod]
    public void A_body_named_by_its_home_map_opens_its_conversation_and_answers_its_dialog_state()
    {
        WithBodyAction("dialog", (session, uses, _, _, entity) =>
        {
            var body = new ScrObjectRef(Home.RuntimeMap, entity);
            var ran = uses.RunCombatPoint(ScrPoint.Hit, body, uses.Pc, null, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            Assert.AreEqual(body, ran.Run!.Effects.Dialog!.Npc);
            Assert.AreEqual(ScrDialogState.Normal, uses.DialogState(body));
            Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(entity, new LifeFacts(), LifeState.Unharmed)).Disposition);
            Assert.AreEqual(ScrDialogState.Dead, uses.DialogState(body));
        });
    }

    [TestMethod]
    public void The_queries_of_a_body_named_by_its_home_map_answer()
    {
        WithBodyAction("prone", (_, uses, _, calls, entity) =>
        {
            var body = new ScrObjectRef(Home.RuntimeMap, entity);
            Assert.AreEqual((10, 20), uses.HitPoints(body));
            Assert.AreEqual((5, 8), uses.FatiguePoints(body));
            Assert.AreEqual(true, uses.CanSee(body, uses.Pc));
            Assert.AreEqual(true, uses.CanHear(uses.Pc, body));
            CollectionAssert.Contains(uses.CrittersInVicinity(body).ToArray(), uses.Pc);
            calls.Clear();
            _ = uses.MagickCancelPercent(body, body, uses.Pc);
            CollectionAssert.Contains(calls, "aptitude body");
        });
    }

    [TestMethod]
    public void A_body_that_does_not_stand_here_is_left_as_it_is()
    {
        WithBodyAction("prone", (_, uses, _, calls, entity) =>
        {
            var body = new ScrObjectRef(Home.RuntimeMap, entity);
            Assert.IsTrue(uses.ApplyObjectState(new(ScrObjectStateChange.BecomeProne, body), null));
            Assert.IsNull(uses.HitPoints(body));
            Assert.IsNotNull(uses.NpcTeleportRefusedBecause(new(body, 5001, 14, 21)));
            Assert.AreEqual(0, calls.Count);
        }, stands: false);
    }

    // ARC-SCRIPT-4269: the talk host asks the same resolver. The body is not listed as a speaker, so a deferred call's role keeps its home map.
    private const int TalkSkillScript = 950, TalkMasteryScript = 951, FireCollege = 12, MeleeSkill = (int)Arcanum.Simulation.Skills.Skill.Melee;

    // A human of level 1 with melee 3 and five ranks of the fire college, which mastery needs; the stat block is invented.
    private static (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers) TalkSheet(string entity)
    {
        var basic = new int[12]; basic[MeleeSkill] = 3;
        var colleges = new int[16]; colleges[FireCollege] = 5;
        return (new SessionNpcAdvancement(entity, new(Arcanum.Simulation.Character.CharacterRace.Human, false, [.. Enumerable.Repeat(8, 8)], 0, 0, 1, 0,
            [.. basic], [.. new int[4]], [.. colleges], [.. new int[8]], 1, 2, 0, 0), 62), Arcanum.Simulation.Character.AdvancementModifiers.None);
    }

    private static int MeleeLevel => Arcanum.Simulation.Skills.SkillRules.Level(Arcanum.Simulation.Skills.Skill.Melee, 3, 8, false);

    private static void WithTalk(bool stands, Action<GameSessionOwner, AreaConversationHost, AreaCompanionTemplate> test, bool useHost = true)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-4269-");
        try
        {
            foreach (var (relative, bytes) in new[] { ("tig.dat", AreaOwnerFixture.Dat()), ("modules/Syn.dat", AreaOwnerFixture.Dat()),
                // 950: get skill melee of the triggerer; global flag 2371 when it is the sheet's level.
                ($"scr/00{TalkSkillScript}skill.scr", Program(
                    Do(new(ScrCatalogue.Action.GetSkill, N(MeleeSkill), (TriggererRole, 0), (Local, 0))),
                    If(new(ScrCatalogue.Condition.Equal, (Local, 0), N(MeleeLevel)), new(ScrCatalogue.Action.Assign, (GlobalFlag, RanFlag), N(1)), new(ScrCatalogue.Action.DoNothing)))),
                ($"scr/00{TalkMasteryScript}master.scr", Program(Do(new(ScrCatalogue.Action.GiveSpellMastery, (TriggererRole, 0), N(FireCollege))))) })
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            var (template, area) = AreaVisitorTalkTests.Load();
            using var session = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
            var talk = new AreaConversationHost(area, Visited, [], content, session, party: true, null,
                npcAdvancement: entity => entity == template.Entity ? TalkSheet(entity).Loaded : null, npcSheet: entity => entity == template.Entity ? TalkSheet(entity) : null);
            var uses = Uses(session, content, template, stands ? Record(template) : null);
            if (useHost) talk.Scripts.QueryHost = () => uses;
            test(session, talk, template);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public void A_talk_run_reads_the_skill_of_a_body_named_by_its_home_map_that_stands_here(bool stands, bool useHost)
    {
        WithTalk(stands, (session, talk, template) =>
        {
            Assert.IsTrue(MeleeLevel > 0);
            var body = new SessionScriptRole(Home, template.Entity);
            Assert.IsTrue(talk.RunCall(new(TalkSkillScript, 0, body, body), out var detail), detail);
            Assert.AreEqual(stands && useHost, Flag(session, RanFlag));
            Assert.AreEqual(stands && useHost ? MeleeLevel : 0, talk.Scripts.SkillLevel(new(Home.RuntimeMap, template.Entity), MeleeSkill));
        }, useHost);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void A_talk_run_gives_spell_mastery_to_a_body_named_by_its_home_map_that_stands_here(bool stands)
    {
        WithTalk(stands, (session, talk, template) =>
        {
            var body = new SessionScriptRole(Home, template.Entity);
            Assert.IsTrue(talk.RunCall(new(TalkMasteryScript, 0, body, body), out var detail), detail);
            Assert.AreEqual(stands ? FireCollege : null, session.QueryNpcSpellBook(template.Entity)?.MasteredCollege);
        });
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void The_talk_hosts_speaker_lookup_takes_a_listed_body_named_by_its_home_map(bool stands)
    {
        WithTalk(stands, (session, talk, template) =>
        {
            var speaker = talk.AdmitVisitor(template, out var refusal)!;
            Assert.IsNull(refusal);
            var shown = talk.Scripts.Object(speaker);
            var home = new ScrObjectRef(Home.RuntimeMap, shown.Code);
            Assert.AreEqual(stands ? speaker : null, talk.Scripts.SpeakerOf(home));
            Assert.AreEqual(speaker, talk.Scripts.SpeakerOf(shown));
            if (!stands) return;
            Assert.AreEqual(talk.Scripts.ReactionOf(shown, talk.Scripts.Pc), talk.Scripts.ReactionOf(home, talk.Scripts.Pc));
            Assert.AreEqual(talk.Scripts.Slot(shown, ScrPoint.Dialog), talk.Scripts.Slot(home, ScrPoint.Dialog));
            // An NPC leader is named on the shown map, where the speaker stands.
            const string leader = "oid:leader";
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinLeader(session.Version, shown.Code, leader).Disposition);
            Assert.AreEqual(new ScrObjectRef(Visited.RuntimeMap, leader), talk.Scripts.Leader(home));
            Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, SessionLifeTarget.Critter(shown.Code, new LifeFacts(), LifeState.Unharmed)).Disposition);
            Assert.AreEqual(ScrDialogState.Dead, talk.Scripts.DialogState(home) & ScrDialogState.Dead);
        });
    }

    [TestMethod]
    [DataRow(1, 926)]
    [DataRow(2, 926)]
    [DataRow(1, 927)]
    [DataRow(2, 927)]
    public void An_item_of_a_companion_reads_its_own_row_and_runs_its_examine_script_wherever_it_is(int shownMap, int script)
    {
        // ARC-WORLD-5810 (HK24): in the companion's list, in the hero's, over a map change, on the ground and after a load; at home and on the visited map.
        WithContent(content =>
        {
            var (template, _) = AreaVisitorTalkTests.Load();
            var companion = Record(template);
            var item = "oid:" + new string('d', 64);
            AreaObjectRecord ItemRow(int examine) => companion with
            {
                Key = companion.Key with { ObjectIdSha256 = new string('d', 64) }, Type = 14, WorldX = null, WorldY = null,
                EffectiveFields = [.. companion.EffectiveFields.Where(f => f.Slot != 31), new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(ScrPoint.Examine, [0, 0, examine])], null)],
            };
            var itemRow = ItemRow(script);
            var kind = new SessionItemKind(SessionItemType.Generic, 15199, 6000, 6001);
            var home = new AreaInventoryMap(Home.RuntimeMap, new([new SessionSeedHolder(template.Entity, SessionHolderKind.Npc, false, false, [], [item])], [new(item, new(kind, 1, 0, 0, null, []), null)]),
                new Dictionary<string, AreaObjectRecord> { [template.Entity] = companion, [item] = itemRow });
            AreaInventoryHost Stand(GameSessionOwner on, int map, AreaInventoryCarry? carry = null)
            {
                var host = new AreaInventoryHost([map == Home.RuntimeMap ? home : new AreaInventoryMap(map, new([], []), new Dictionary<string, AreaObjectRecord>())], records: new HomeMap(home));
                Assert.AreEqual(GameSessionFailure.None, host.Attach(on));
                carry?.Hand(host);
                host.ReadCarriedRows(on);
                host.AttachCompanionHome(on, template.Entity, Home.RuntimeMap);
                return host;
            }
            void Check(GameSessionOwner on, AreaInventoryHost host, int map, string where)
            {
                Assert.AreEqual(itemRow, host.KnownRow(item), where);
                var uses = new AreaUseScriptHost(on, map, [], [], content, AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20) });
                var ran = uses.RunExamine(host.KnownRow(item)!, on.Rules.Scripts);
                Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, where + " " + ran.Detail);
                Assert.IsNotNull(ran.Run, where + ": the script ran");
                Assert.IsTrue(Flag(on, RanFlag), where);
                Assert.AreEqual(script == 927, AreaUseScriptHost.ExamineSkips(ran), where);
                Assert.AreEqual(script == 927, uses.ProbeExamine(host.KnownRow(item)!, on.Rules.Scripts)?.Skips, where);
            }

            using var session = ConversationSessionFixture.CreateWithHero(shownMap);
            Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, template.Entity).Disposition);
            var inventory = Stand(session, shownMap);
            Check(session, inventory, shownMap, "in the companion's list");
            Assert.AreEqual(GameSessionFailure.None, session.TakeItemFromNpc(session.Version, template.Entity, item, _ => SessionInsertVerdict.Accepted).Failure);
            Check(session, inventory, shownMap, "just taken");

            Assert.AreEqual(GameSessionDisposition.Changed, session.PlaceActor(session.Version, session.QueryActor() with { Map = new(3) }).Disposition);
            inventory = Stand(session, 3, AreaInventoryCarry.Of(inventory, session));
            Check(session, inventory, 3, "after a map change");
            using (var loaded = ConversationSessionFixture.SaveAndLoad(session)) Check(loaded, Stand(loaded, 3), 3, "after a load");

            Assert.AreEqual(GameSessionFailure.None, session.DropHeroItem(session.Version, item, new(kind, false, [])).Failure);
            Assert.AreEqual(item, session.QueryMapInventory(new(3))!.Ground.Single().Item.Entity);
            Check(session, inventory, 3, "on the ground");
            using var again = ConversationSessionFixture.SaveAndLoad(session);
            Check(again, Stand(again, 3), 3, "on the ground after a load");
        });
    }

    [TestMethod]
    public void The_examine_slot_of_a_carried_companions_item_is_kept_on_its_home_map()
    {
        // ARC-WORLD-5810: what the script writes on the visited map is what it reads at home.
        WithContent(content =>
        {
            var (template, _) = AreaVisitorTalkTests.Load();
            var row = Record(template, ScrPoint.Examine) with { Type = 14 };
            using var session = ConversationSessionFixture.CreateWithHero(Visited.RuntimeMap);
            var world = AreaScriptEmptyWorld.World with { PcCell = () => new(12, 20) };
            var ran = new AreaUseScriptHost(session, Visited.RuntimeMap, [], [], content, world).RunExamine(row, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            var key = MapChangeKey.ForEntity(template.Entity, AreaUseScriptHost.SlotProperty(ScrPoint.Examine, "lf"));
            Assert.IsNotNull(session.QueryObjectChange(Home, key));
            Assert.AreEqual(2u, new AreaUseScriptHost(session, Home.RuntimeMap, [row], [], content, world).Slot(new(Home.RuntimeMap, template.Entity), ScrPoint.Examine)?.LocalFlags, "read at home");
            Assert.IsNull(new AreaUseScriptHost(session, Visited.RuntimeMap, [], [], content, world).Slot(new(Home.RuntimeMap, template.Entity), ScrPoint.Examine), "outside the run the visited map's host knows no such row");
        });
    }

    private sealed class OpenDrop : Arcanum.Simulation.Items.IDropMap
    {
        private static readonly (int X, int Y)[] Offsets = [(-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1), (1, 0), (1, -1), (0, -1)];
        public CellCoord? Step(CellCoord from, int rotation) => rotation == 8 ? from : new(from.X + Offsets[rotation].X, from.Y + Offsets[rotation].Y);
        public Arcanum.Simulation.Items.DropPath Path(CellCoord from, CellCoord to, Arcanum.Simulation.Items.DropOwner who)
        {
            var steps = new List<int>();
            for (var at = from; at != to; at = Step(at, steps[^1])!.Value) steps.Add(Array.IndexOf(Offsets, (Math.Sign(to.X - at.X), Math.Sign(to.Y - at.Y))));
            return new(steps.Count, 0, steps);
        }
        public bool HasCritter(CellCoord cell) => false;
    }

    // The companion's home seed: it holds one item with object flag 0x400000 (invented facts).
    private static SessionMapInventorySeed HomeSeed(string entity) => new(
        [new SessionSeedHolder(entity, SessionHolderKind.Npc, false, false, [], ["relic"])],
        [new SessionSeedItem("relic", new SessionItemFacts(new(SessionItemType.Food, 4601, 3601, 33601), 5, 0, 0, null, []) { Invulnerable = true }, null)]);
}
