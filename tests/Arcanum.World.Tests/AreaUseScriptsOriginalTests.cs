using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-SCRIPT-015 checks (DAT_ROOT = the game folder): map mode runs the use scripts of guarded use sites
/// over the installed content, and a script's teleport of the player queues the transfer.</summary>
[TestClass]
public sealed class AreaUseScriptsOriginalTests
{
    [TestMethod, TestCategory("RealData")]
    public void A_door_behind_a_global_flag_prints_its_line_and_opens_once_the_flag_is_set()
    {
        var root = Root();
        using var content = ConversationSessionFixture.Scripts(root);
        var result = AreaLoadOperation.Execute(1, Arguments(root, "tulla interior"), default);
        var map = new AreaMapRuntime(result.Area!.Snapshot, result.AreaStepSnapshot!, result.Area.Plan.Chart);
        var transfers = new AreaMapTransfers(map, result.MapTransitions!, result.MapDestinations!);
        // Seven guarded use sites on this map: six doors out to the start map (5000) and one door inside it (script 2353).
        Assert.AreEqual(7, transfers.ScriptedTriggers.Count);
        var door = transfers.ScriptedTriggers.Single(key => transfers.ScriptedSite(key)!.Script == 2353);
        using var session = ConversationSessionFixture.Create(map.RuntimeMap);
        transfers.ScriptRunner = (_, row, refusal) => new AreaUseScriptHost(session, map.RuntimeMap, map.Snapshot.Objects, [], content).Run(row, session.Rules.Scripts, refusal);
        var at = new AreaStepCell(transfers.Object(door).WorldX!.Value, transfers.Object(door).WorldY!.Value);

        var shut = transfers.RequestUse(door, at);
        Assert.AreEqual(AreaUseOutcome.ScriptEnded, shut.Outcome, shut.Reason);
        Assert.AreEqual(1, transfers.LastScripted!.Lines.Count, "the door's line from its DLG");

        // Global flag 2376 opens it: the script teleports the player to (168,218) on this map.
        var flags = session.Flags;
        Assert.AreEqual(GlobalFlagWriteDisposition.Applied, flags.Write(new GlobalFlagWriteRequest(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(2376), true)).Disposition);
        var open = transfers.RequestUse(door, at);
        Assert.AreEqual(AreaUseOutcome.Accepted, open.Outcome, open.Reason);
        Assert.AreEqual((true, new AreaStepCell(168, 218)), (transfers.Pending!.SameMap, transfers.Pending.Arrival));
        Assert.AreEqual(0, transfers.LastScripted!.Lines.Count);
    }

    // ARC-SCRIPT-3930: seven placed sceneries of the start map have use scripts 1583-1589 that lead to no transition; each looks for an NPC in the vicinity and calls its talk script (eight below), which asks for node 1.
    [TestMethod, TestCategory("RealData")]
    public void A_use_of_a_start_map_scenery_without_a_transition_asks_for_its_npcs_conversation()
    {
        var root = Root();
        using var content = ConversationSessionFixture.Scripts(root);
        // Each script with the sector its scenery stands in (the window is centred on it).
        foreach (var (script, sector) in new[] { (1583, "971,1025"), (1584, "970,1024"), (1585, "968,1024"), (1586, "968,1027"), (1587, "969,1026"), (1588, "970,1026"), (1589, "969,1025") })
        {
            var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
                "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
                "--game-root", root, "--area-map", "Arcanum1-024-fixed", "--area-map-sector", sector]), default);
            var map = new AreaMapRuntime(result.Area!.Snapshot, result.AreaStepSnapshot!, result.Area.Plan.Chart);
            using var session = ConversationSessionFixture.Create(map.RuntimeMap);
            var host = new AreaUseScriptHost(session, map.RuntimeMap, map.Snapshot.Objects, [], content);
            var row = map.Snapshot.Objects.Single(o => o.Type == AreaMapTransfers.SceneryObjectType && o.WorldX is not null && host.UseScriptOf(o) == script);
            var transfers = new AreaMapTransfers(map, result.MapTransitions!, result.MapDestinations!) { UseScript = host.UseScriptOf };
            transfers.ScriptRunner = (_, used, refusal) => host.Run(used, session.Rules.Scripts, refusal);
            Assert.AreEqual(script, transfers.ScriptScenery(row.Key));
            var use = transfers.RequestUse(row.Key, new(row.WorldX!.Value, row.WorldY!.Value));
            Assert.AreEqual(AreaUseOutcome.ScriptEnded, use.Outcome, $"{script}: {use.Reason}");
            StringAssert.Contains(use.Reason, $"conversation of script {script - 8} node 1");
            Assert.IsNotNull(transfers.LastScripted!.Dialog, $"{script}");
        }
    }

    // ARC-SCRIPT-046: at the plane wreck tile script 1695 waits for Virgil (name 6409) to step onto its tile; then it calls 1696, whose
    // dialog asks for node 1 of its own DLG with the player and Virgil. The player stepping on it, or the flag 2304 its DLG sets, end it
    // with nothing.
    [TestMethod, TestCategory("RealData")]
    public void Virgil_stepping_onto_the_wreck_tile_asks_for_his_flying_machine_conversation()
    {
        var root = Root();
        using var content = ConversationSessionFixture.Scripts(root);
        var arguments = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", "Arcanum1-024-fixed", "--area-map-sector", "1451,1289"]);
        var result = AreaLoadOperation.Execute(1, arguments, default);
        var snapshot = result.Area!.Snapshot;
        var wreck = result.MapTransitions!.Placed.Single(p => p.Script == 1695 && p.Location == new Arcanum.Data.Maps.WorldLocation(92915, 82552));
        using var session = ConversationSessionFixture.Create(snapshot.RuntimeMap);
        var host = new AreaUseScriptHost(session, snapshot.RuntimeMap, snapshot.Objects, [], content);
        var virgil = snapshot.Objects.Where(r => r.Type == 16).Select(r => new ScrObjectRef(snapshot.RuntimeMap, AreaUseScriptHost.EntityId(r)))
            .Single(r => host.NameOf(r) == 6409);

        Assert.IsNull(host.RunPlaced(wreck, session.Rules.Scripts).Dialog, "the player is not Virgil");
        var ran = host.RunPlaced(wreck, session.Rules.Scripts, _ => "no teleport", virgil);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.AreEqual(new ScrDialogStart(host.Pc, virgil, 1696, 0, 1) { Point = ScrPoint.Use }, ran.Dialog);
        Assert.AreEqual(AreaConversationStartStatus.Started, AreaScriptHost.LoadDialog(content, 1696, 1, session.Rules.Data).Status);

        var flags = session.Flags;
        Assert.AreEqual(GlobalFlagWriteDisposition.Applied, flags.Write(new GlobalFlagWriteRequest(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(2304), true)).Disposition);
        Assert.IsNull(host.RunPlaced(wreck, session.Rules.Scripts, _ => "no teleport", virgil).Dialog, "once seen, never again");
    }

    // ARC-SCRIPT-052 (audit slice 8): Virgil stepping onto the altar tiles of script 1328 runs his own dialog point from line 14 through
    // call-ex (81), with the player as the triggerer: line 14 of his dialog script 1324 asks for node 250 of its DLG. The tile sets global
    // flag 2380 first, so it runs once.
    [TestMethod, TestCategory("RealData")]
    public void Virgil_stepping_onto_the_altar_tile_asks_for_his_altar_conversation()
    {
        var root = Root();
        using var content = ConversationSessionFixture.Scripts(root);
        var arguments = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", "Arcanum1-024-fixed", "--area-map-sector", "1452,1292"]);
        var result = AreaLoadOperation.Execute(1, arguments, default);
        var snapshot = result.Area!.Snapshot;
        var altars = result.MapTransitions!.Placed.Where(p => p.Script == 1328).ToArray();
        Assert.IsTrue(altars.Length > 0, "the altar tiles are in the window");
        using var session = ConversationSessionFixture.Create(snapshot.RuntimeMap);
        var host = new AreaUseScriptHost(session, snapshot.RuntimeMap, snapshot.Objects, [], content);
        var virgil = snapshot.Objects.Where(r => r.Type == 16).Select(r => new ScrObjectRef(snapshot.RuntimeMap, AreaUseScriptHost.EntityId(r)))
            .Single(r => host.NameOf(r) == 6409);
        var altar = altars[0];

        var pc = host.RunPlaced(altar, session.Rules.Scripts);
        Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, (ScrDialogStart?)null), (pc.Outcome, pc.Dialog), "the player is not Virgil: " + pc.Detail);
        var ran = host.RunPlaced(altar, session.Rules.Scripts, _ => "no teleport", virgil);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.AreEqual(new ScrDialogStart(host.Pc, virgil, 1324, 14, 250) { Point = ScrPoint.Dialog }, ran.Dialog);
        Assert.AreEqual(AreaConversationStartStatus.Started, AreaScriptHost.LoadDialog(content, 1324, 250, session.Rules.Data).Status);
        Assert.IsTrue(host.GlobalFlag(2380), "the tile set its flag");
        Assert.IsNull(host.RunPlaced(altars[^1], session.Rules.Scripts, _ => "no teleport", virgil).Dialog, "once seen, never again");
    }

    [TestMethod, TestCategory("RealData")]
    public void An_exit_tile_script_of_iron_clan_hq_takes_the_player_to_the_start_map()
    {
        var root = Root();
        using var content = ConversationSessionFixture.Scripts(root);
        var result = AreaLoadOperation.Execute(1, Arguments(root, "iron clan hq"), default);
        var map = new AreaMapRuntime(result.Area!.Snapshot, result.AreaStepSnapshot!, result.Area.Plan.Chart);
        var transfers = new AreaMapTransfers(map, result.MapTransitions!, result.MapDestinations!);
        using var session = ConversationSessionFixture.Create(map.RuntimeMap);
        transfers.PlacedRunner = (placed, refusal) => new AreaUseScriptHost(session, map.RuntimeMap, map.Snapshot.Objects, [], content).RunPlaced(placed, session.Rules.Scripts, refusal);
        Assert.AreEqual(18, transfers.ScriptTiles.Count);
        var entered = transfers.Enter(new(166, 114)).Single();
        Assert.AreEqual(AreaUseOutcome.Accepted, entered.Outcome, entered.Reason);
        Assert.AreEqual((5000, new AreaStepCell(96948, 75722), 2203), (transfers.Pending!.To.Catalogue, transfers.Pending.Arrival, transfers.Pending.Site.Script));
    }

    [TestMethod, TestCategory("RealData")]
    public void The_unconditional_tile_teleports_of_void_still_fire_when_their_script_is_refused()
    {
        var root = Root();
        using var content = ConversationSessionFixture.Scripts(root);
        var result = AreaLoadOperation.Execute(1, Arguments(root, "void"), default);
        var map = new AreaMapRuntime(result.Area!.Snapshot, result.AreaStepSnapshot!, result.Area.Plan.Chart);
        var transfers = new AreaMapTransfers(map, result.MapTransitions!, result.MapDestinations!);
        using var session = ConversationSessionFixture.Create(map.RuntimeMap);
        transfers.PlacedRunner = (placed, refusal) => new AreaUseScriptHost(session, map.RuntimeMap, map.Snapshot.Objects, [], content).RunPlaced(placed, session.Rules.Scripts, refusal);
        var cells = transfers.TriggerCells.Where(c => transfers.CellSite(c)!.Trigger == Arcanum.Data.Maps.MapTransitionTrigger.TileEntry).ToArray();
        Assert.AreEqual(4, cells.Length);
        foreach (var cell in cells)
        {
            var entered = transfers.Enter(cell).Single();
            // Their scripts (2549-2558: script eye candy, then the teleport) needed an action outside the set, so the ARC-WORLD-031 teleport was taken; since ARC-SCRIPT-1481 (set S43: the use host admits
            // script eye candy, which no host plays) they run to their own teleport.
            Assert.AreEqual((AreaScriptedUseOutcome.Teleport, AreaUseOutcome.Accepted), (transfers.LastScripted!.Outcome, entered.Outcome), entered.Reason);
            Assert.IsTrue(transfers.Clear()!.SameMap);
        }
    }

    // ARC-SCRIPT-020: the use scripts of the two readable prototypes with one (note 14086: script 1146, book 14090: script 1891) run
    // in a new game's state and let the reading go on, with their story effects in the session. The item rows are synthetic.
    [TestMethod, TestCategory("RealData")]
    public void The_use_scripts_of_the_readable_note_and_book_let_the_reading_go_on()
    {
        var root = Root();
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.Create();
        static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
        static AreaObjectRecord Item(int index, int script) => new(Key(index), 0, 13, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20,
            Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null,
                [new AreaSparseElement(1, [0, 0, script])], null)], true, true, true);
        var note = "oid:" + Key(1).ObjectIdSha256; var book = "oid:" + Key(2).ObjectIdSha256;
        static SessionItemFacts Facts(int prototype) => new(new(SessionItemType.Written, prototype, 0, 0), 1, 0, 0, null, [1]);
        var items = new AreaInventoryMap(1, new([], [new(note, Facts(14086), new CellCoord(11, 20)), new(book, Facts(14090), new CellCoord(12, 20))]),
            new Dictionary<string, AreaObjectRecord> { [note] = Item(1, 1146), [book] = Item(2, 1891) });
        var host = new AreaUseScriptHost(session, 1, [], [items], content);

        var read = host.RunItemUse(1, note, session.Rules.Scripts);
        Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.RunDefault), (read.Outcome, read.Run!.Outcome), read.Detail);
        Assert.AreEqual((15, SessionQuestState.Completed), (session.QueryStoryState(), session.QueryQuest(1016)!.Value.State));
        Assert.IsNotNull(session.QueryRumor(2107));

        var opened = host.RunItemUse(1, book, session.Rules.Scripts);
        Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.RunDefault), (opened.Outcome, opened.Run!.Outcome), opened.Detail);
        CollectionAssert.Contains(session.QueryKnownAreas().ToArray(), 44);
        Assert.AreEqual(SessionQuestState.Accepted, session.QueryQuest(1103)!.Value.State, "the PC does not hold item 2021");
    }

    // ARC-SCRIPT-2789: Joachim's note to Virgil (use script 1567) loops over everyone near the note and calls Virgil's script on him; the run was refused at its line 4 (the vicinity focus kind) and the whole reading was lost.
    // With nobody near, the loop is empty and the script runs to its run-default end, with its flag and rumor in the session. The item row is synthetic.
    [TestMethod, TestCategory("RealData")]
    public void The_use_script_of_joachims_note_with_its_loop_over_the_vicinity_lets_the_reading_go_on()
    {
        var root = Root();
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.Create();
        var key = new AreaObjectKey(new string('a', 64), 1, AreaSourceKind.Mobile, 1, 1, 100L, new string('b', 64), 100);
        var row = new AreaObjectRecord(key, 0, 13, 0, "p", "p", "r", "s", AreaScope.Core, null, 11, 20,
            Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null,
                [new AreaSparseElement(1, [0, 0, 1567])], null)], true, true, true);
        var note = "oid:" + key.ObjectIdSha256;
        var items = new AreaInventoryMap(1, new([], [new(note, new(new(SessionItemType.Written, 14086, 0, 0), 1, 0, 0, null, [1]), new CellCoord(11, 20))]),
            new Dictionary<string, AreaObjectRecord> { [note] = row });
        var host = new AreaUseScriptHost(session, 1, [], [items], content);
        var read = host.RunItemUse(1, note, session.Rules.Scripts);
        Assert.AreEqual((AreaScriptedUseOutcome.NoTeleport, ScrOutcome.RunDefault), (read.Outcome, read.Run!.Outcome), read.Detail);
        Assert.IsTrue(host.GlobalFlag(1100), "line 0 sets global flag 1100");
    }

    // ARC-SCRIPT-3622: the eight guarded use sites of `fal'kins maze` that newly run (scripts 2609-2616; each calls 2618, whose first line floats a line, and float line entered the use set with ARC-RENDER-2197, PR #2659)
    // teleport the PC once their guard, global flag 2728, holds: seven within the maze (catalogue 5069), script 2616 to the start map (5000). Script 2608 ran before and is not counted here.
    [TestMethod, TestCategory("RealData")]
    public void The_use_sites_of_falkins_maze_that_run_since_float_line_teleport_behind_global_flag_2728()
    {
        var root = Root();
        using var content = ConversationSessionFixture.Scripts(root);
        var result = AreaLoadOperation.Execute(1, Arguments(root, "fal'kins maze"), default);
        var map = new AreaMapRuntime(result.Area!.Snapshot, result.AreaStepSnapshot!, result.Area.Plan.Chart);
        var transfers = new AreaMapTransfers(map, result.MapTransitions!, result.MapDestinations!);
        var teleports = new List<(int Script, int Catalogue, int X, int Y)>();
        foreach (var key in transfers.ScriptedTriggers)
        {
            var script = transfers.ScriptedSite(key)!.Script;
            if (script == 2608) continue;
            using var session = ConversationSessionFixture.Create(map.RuntimeMap);
            SetGlobalFlag(session, 2728);
            var ran = new AreaUseScriptHost(session, map.RuntimeMap, map.Snapshot.Objects, [], content).Run(transfers.Object(key), session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.Teleport, ran.Outcome, $"{script}: {ran.Detail}");
            Assert.AreEqual("pc", ran.Teleport!.Object.Code);
            teleports.Add((script, ran.Teleport.CatalogueMap, ran.Teleport.X, ran.Teleport.Y));
        }
        CollectionAssert.AreEquivalent(new[]
        {
            (2609, 5069, 603, 539), (2610, 5069, 603, 667), (2611, 5069, 731, 539), (2612, 5069, 667, 731),
            (2613, 5069, 535, 479), (2614, 5069, 731, 667), (2615, 5069, 667, 603), (2616, 5000, 28410, 31170),
        }, teleports, string.Join(" | ", teleports));
    }

    // ARC-SCRIPT-3622: the four start-map tiles of script 2023 run in a new game since set auto level scheme entered the use set (ARC-SCRIPT-3565, PR #3583). The script teleports Virgil (to map 5023) when he steps on a tile with
    // global flag 2593 set at story state 15, and its departure path applies since #3626: the write onto the first-heartbeat slot of Virgil, who loads no element there, makes the element as the original does (TZ97).
    [TestMethod, TestCategory("RealData")]
    public void The_departure_path_of_start_map_tile_script_2023_applies_and_teleports_Virgil()
    {
        var root = Root();
        using var content = ConversationSessionFixture.Scripts(root);
        var result = AreaLoadOperation.Execute(1, Arguments(root, "arcanum1-024-fixed"), default);
        var snapshot = result.Area!.Snapshot;
        var tiles = result.MapTransitions!.Placed.Where(p => p.Script == 2023).ToArray();
        Assert.AreEqual(4, tiles.Length);
        foreach (var tile in tiles)
        {
            using var session = ConversationSessionFixture.Create(snapshot.RuntimeMap);
            var teleports = new List<ScrTeleport>();
            var world = new AreaScriptWorld(() => null, _ => false, _ => null, () => null, NpcTeleportRefusal: _ => null, RequestNpcTeleport: teleports.Add);
            var host = new AreaUseScriptHost(session, snapshot.RuntimeMap, snapshot.Objects, [], content, world);
            var virgil = snapshot.Objects.Where(r => r.Type == 16).Select(r => new ScrObjectRef(snapshot.RuntimeMap, AreaUseScriptHost.EntityId(r)))
                .Single(r => host.NameOf(r) == 6409);
            SetGlobalFlag(session, 2593);
            Assert.AreEqual(GameSessionDisposition.Changed, session.RaiseStoryState(session.Version, 15).Disposition);

            var ran = host.RunPlaced(tile, session.Rules.Scripts, _ => "no teleport", virgil);
            Assert.AreNotEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
            Assert.AreEqual(1, teleports.Count, ran.Detail);
            Assert.AreEqual(virgil, teleports[0].Object);
            // The slot the write made is kept and read back (a missing element is made from zeros, TZ97).
            Assert.IsNotNull(host.Slot(virgil, 10));
        }
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Every_guarded_use_site_and_every_tile_and_sector_script_runs_or_is_refused_by_its_set()
    {
        var root = Root();
        using var content = ConversationSessionFixture.Scripts(root);
        var first = InteriorLoads.Load(root, "crematorium-lev 1")!;
        var outcomes = new Dictionary<AreaScriptedUseOutcome, int>();
        var placedOutcomes = new Dictionary<(Arcanum.Data.Maps.MapTransitionTrigger, AreaScriptedUseOutcome), int>();
        var teleports = new List<string>();
        var tileReasons = new Dictionary<string, int>(); var tileSamples = new Dictionary<string, string>();
        foreach (var destination in first.Destinations!.Values)
        {
            var load = InteriorLoads.Load(root, destination.Name)!;
            var map = new AreaMapRuntime(load.Snapshot, load.Steps!, load.Chart);
            var transfers = new AreaMapTransfers(map, load.Transitions!, load.Destinations!);
            foreach (var key in transfers.ScriptedTriggers)
            {
                // A new game's state: no flag set, no quest, nothing carried.
                using var session = ConversationSessionFixture.Create(map.RuntimeMap);
                var ran = new AreaUseScriptHost(session, map.RuntimeMap, map.Snapshot.Objects, [], content).Run(transfers.Object(key), session.Rules.Scripts);
                outcomes[ran.Outcome] = outcomes.GetValueOrDefault(ran.Outcome) + 1;
            }
            // ARC-SCRIPT-017: every tile and sector script of the map, each in a new game's state.
            foreach (var placed in load.Transitions!.Placed)
            {
                using var session = ConversationSessionFixture.Create(map.RuntimeMap);
                var ran = new AreaUseScriptHost(session, map.RuntimeMap, map.Snapshot.Objects, [], content).RunPlaced(placed, session.Rules.Scripts);
                placedOutcomes[(placed.Trigger, ran.Outcome)] = placedOutcomes.GetValueOrDefault((placed.Trigger, ran.Outcome)) + 1;
                if (ran.Outcome == AreaScriptedUseOutcome.Teleport) teleports.Add($"{destination.Name}:{placed.Script}");
                if (placed.Trigger == Arcanum.Data.Maps.MapTransitionTrigger.TileEntry && ran.Outcome is AreaScriptedUseOutcome.Refused or AreaScriptedUseOutcome.EffectsRejected)
                {
                    // The refusal without the script number and line, to count the first stops by kind.
                    var reason = ran.Outcome + ": " + System.Text.RegularExpressions.Regex.Replace(ran.Detail ?? "", @"^script \d+ SCR line \d+: ", "");
                    tileReasons[reason] = tileReasons.GetValueOrDefault(reason) + 1; tileSamples.TryAdd(reason, $"{destination.Name}:{placed.Script}");
                }
            }
        }
        // ARC_TILE_CENSUS, when set, names a file the first stops of the refused tile scripts are written to (reason, count, one sample script; no game data).
        if (Environment.GetEnvironmentVariable("ARC_TILE_CENSUS") is { Length: > 0 } reasonFile)
            File.WriteAllLines(reasonFile, tileReasons.OrderByDescending(p => p.Value).Select(p => $"{p.Value}\t{p.Key}\t{tileSamples[p.Key]}"));
        // 21 guarded use sites on 6 maps all run and their guards hold the teleport back (scripts 2319 and 2644, refused until ARC-SCRIPT-3914 for their loop over everyone in the vicinity, run too). 11 ran until ARC-RENDER-2197 (PR #2659) put float
        // line in the use set, which runs the eight sites of `fal'kins maze` whose callee 2618 floats a line (measured after that merge by ARC-SCRIPT-3622; their teleports behind the guard are checked above).
        CollectionAssert.AreEquivalent(new[] { (AreaScriptedUseOutcome.NoTeleport, 21) },
            outcomes.Select(p => (p.Key, p.Value)).ToArray(), string.Join(", ", outcomes.Select(p => $"{p.Key}={p.Value}")));
        // 3,012 tile and 20 sector scripts on the 79 maps map mode opens (the start map holds 2,439 tile scripts): since
        // ARC-SCRIPT-018 (call script, assign object, get object type) 644 tile scripts run, since ARC-SCRIPT-019 (story state and
        // story actions) 684; the 6 that teleport are the exit tiles
        // of `iron clan hq` to the start map and one tile of `void-kerghans castle` (script 3070, through a call). Since ARC-WORLD-081 (set
        // S15) the 15 own sector files with the plant generator 30285 run (here with no marker near the session's actor), and the 130 tiles of
        // script 1629 on the start map run to their create object of prototype 28464 (eight critters next to the PC), which the viewer does
        // not create, so their effects are refused. Since ARC-SCRIPT-052 (call-ex, destroy and stop attacking in the tile set) 829 run. Since
        // ARC-DEV-100 (#629, set S21: global variable, PC variable and PC flag operands) 27 more run (850 run without a teleport, 2,026 refused) and
        // since ARC-DEV-157 (#683, set S22: get stat in the tile and use set, vicinity loops in the tile and sector set) 330 more
        // (1,180 without a teleport, 1,696 refused, 1,186 run in all); the teleports (6), the rejected effects (130) and the sector counts do not
        // move. Measured at d07ea71d and at 7758742b on 2026-11-07 (ARC-DEV-166). Since then the sets admitted the casts, damage, heal, walk, animation, steal and prone
        // actions (S29, S30 and the walk slices) and the sector scripts took 17 runs and 3 refusals (unfog town map, ARC-DEV-205): at af8eb52b plus ARC-DEV-298 (float line) 1,216
        // tile scripts run without a teleport, 1,612 are refused by their set and 178 run to effects this host (no AI host, no viewer session) cannot apply (create object of
        // script 1629, damage, casts); the sector counts are 17 and 3. Since ARC-SCRIPT-1165 (set S34, the story and time commands) 62 more tile scripts teleport (the Tulla battle interiors' exits, script 2698), 30 more run without one and 92 fewer are refused (68 teleports, 1,246 without, 1,520 refused, 178 rejected). Since ARC-SCRIPT-1163 (set S36, the NPC state actions: disband, standpoints, change script) 189 more tile scripts run without a teleport and 189 fewer are refused (68 teleports, 1,435 without, 1,331 refused, 178 rejected). ARC_TILE_CENSUS lists the first stops (the biggest: script 30286 not modelled, 584 tiles; see the B23 note).
        // Since ARC-SCRIPT-1164 (set S37, the world-object commands: the sector block pair, the generator pair, lock state, open toggle, create item, touch art) 151 more tile scripts run without a teleport and 151 fewer are refused (1,586 and 1,180),
        // and 2 more sector scripts run (19 and 1).
        // Re-measured on 2026-11-13 (ARC-SCRIPT-1294; the numbers had not moved with the later sets): 35 more tile scripts run without a teleport and 35 fewer are refused (1,621 and 1,145), the same with and without the spell stop (130) of set S42.
        // Since ARC-SCRIPT-1481 (set S43: the use host admits script eye candy, magick tech adjustment, the vitals commands and heal poison) the 68 exit tiles of the void maps (scripts 2549-2558, script eye candy then the teleport)
        // run to their teleport (136 teleports and 1,077 refused) and the last refused sector script runs (20 without a teleport, none refused).
        // Since ARC-SCRIPT-1772 (the critter getters, toggle invulnerability and rename of set S56) 44 more tile scripts run without a teleport and 44 fewer are refused (1,665 and 1,033); the teleports, the rejected effects and the sector counts do not move.
        // Re-measured on 2026-11-14 on main after ARC-SCRIPT-1772 (commit 77723e2ea): 91 more tile scripts run than the 1,665 just above (1,756 without a teleport, 942 refused; 135 more than the 1,621 of ARC-SCRIPT-1294, the 44 of S56 included); the teleports (136), the rejected effects (178) and the sector counts (20) did not move.
        // Re-measured on 2026-11-16 (ARC-SCRIPT-2321, set S64): 1,768 without a teleport and 930 refused before the focus kind any scenery in the vicinity (16); its 20 tile sites of script 2561 on the k'na tha map run now (1,788 and 910), and the group kinds
        // (ARC-SCRIPT-2319, S61) and toggle state in the use set (ARC-SCRIPT-2248) 5 more (1,793 and 905), the container kinds (ARC-SCRIPT-2322, S62) 3 more (1,796 and 902); the 12 more runs than the 1,756 above came with the portal focus kind 19 of ARC-SCRIPT-2041. The teleports (136), the rejected effects (178) and the sector counts (20) did not move.
        // Re-measured on 2026-11-16 with ARC-SCRIPT-2320 (set S65, the follower focus kinds, ledger FK1–FK7): 13 more tile scripts run without a teleport (1,809 and 889 refused); the teleports (136), the rejected effects (178) and the sector counts (20) did not move. The pinned counts of the other opt-in admission checks (loop break, NPC state, attack, spell state, story and time, world object) moved with the follower kinds the same way.
        // Re-measured on 2026-12-02 (ARC-SCRIPT-3622): 4 more tile scripts run without a teleport and 4 fewer are refused (1,813 and 885), the four start-map tiles of script 2023, since set auto level scheme entered the use set
        // (ARC-SCRIPT-3565, PR #3583, slice 2f of epic #3523); the teleports (136), the rejected effects (178) and the sector counts (20) did not move.
        // ARC-SCRIPT-3914 (one set at every point of the use host): the tile scripts 2061 (8) and 2080 (70) run (1,891 without a teleport), the 85 tiles of script 1628 (get skill, then a create object this harness has no world for) and the 4 of 2151
        // (kill of the PC; since ARC-SCRIPT-3929 applied, and refused here only because this harness session has no hero) are rejected at their effects (267) and no tile is refused for a command the set lacks except the computed goto of 1779 (718 refused, the rest questions the host cannot answer).
        // ARC-SCRIPT-3527 (computed goto): the 20 tiles of script 1779 run (1,911 and 698 refused).
        // ARC-SCRIPT-4058: a question this harness (a session without a hero) cannot answer fails its line, so the 698 tiles it refused run without a teleport (2,609; none refused).
        var tile = Arcanum.Data.Maps.MapTransitionTrigger.TileEntry; var sector = Arcanum.Data.Maps.MapTransitionTrigger.SectorEntry;
        // Since ARC-SCRIPT-1165 (set S34: the story and time commands) the 62 exit tiles of script 2698 on the Tulla battle interiors run to their teleport too.
        static bool IsTullaExit(string t) => t.StartsWith("tulla interior - battle - ", StringComparison.Ordinal) && t.EndsWith(":2698", StringComparison.Ordinal);
        Assert.AreEqual(62, teleports.Count(IsTullaExit));
        // Since ARC-SCRIPT-1481 the exit tiles of the void maps (scripts 2549-2558: script eye candy, then the teleport) run to their teleport too.
        static bool IsVoidExit(string t) => t.StartsWith("void:25", StringComparison.Ordinal);
        CollectionAssert.AreEquivalent(Enumerable.Repeat("iron clan hq:2203", 5).Append("void-kerghans castle:3070").ToArray(), teleports.Where(t => !IsTullaExit(t) && !IsVoidExit(t)).ToArray(), string.Join(", ", teleports));
        CollectionAssert.AreEquivalent(new[]
        {
            ((tile, AreaScriptedUseOutcome.Teleport), 136), ((tile, AreaScriptedUseOutcome.NoTeleport), 2609),
            ((tile, AreaScriptedUseOutcome.EffectsRejected), 267), ((sector, AreaScriptedUseOutcome.NoTeleport), 20),
        }, placedOutcomes.Select(p => (p.Key, p.Value)).ToArray(), string.Join(", ", placedOutcomes.Select(p => $"{p.Key}={p.Value}")));
    }

    private static void SetGlobalFlag(GameSessionOwner session, int flag)
    {
        var flags = session.Flags;
        Assert.AreEqual(GlobalFlagWriteDisposition.Applied, flags.Write(new GlobalFlagWriteRequest(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(flag), true)).Disposition);
    }

    private static string Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in use script check; this is not a synthetic pass.");
        return string.Empty;
    }

    private static TerrainViewerArguments Arguments(string root, string map) => TerrainViewerArguments.Parse(["--mode", "crash-site-area",
        "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
        "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", map]);
}
