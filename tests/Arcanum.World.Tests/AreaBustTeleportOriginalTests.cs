using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.Simulation.ChangeOfPlace;
using Arcanum.Simulation.Movement;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-SCRIPT-4275 check (DAT_ROOT = the game folder, ledger BTP1-BTP3): the scripted scenery of the installed K'na Tha and Ruins of Szabo, broken by the
/// hero, asks for the hero's teleport and the map's transfers take it.</summary>
[TestClass]
public sealed class AreaBustTeleportOriginalTests
{
    [TestMethod, TestCategory("RealData")]
    public void Breaking_the_scripted_scenery_of_kna_tha_queues_the_heros_teleport()
    {
        var broken = Break("k'na tha", 5067, script => script is >= 2562 and <= 2571 or >= 2588 and <= 2591 or 3046);
        CollectionAssert.AreEqual(new[] { 2562, 2563, 2564, 2565, 2566, 2567, 2569, 2570, 2571, 2588, 2589, 2590, 2591, 3046 }, broken.Keys.ToArray(), "the loaded map holds every one");
        // 2590 teleports only once a story value stands (its first line), so a fresh session's run goes on without one.
        StringAssert.StartsWith(broken[2590], "NoTeleport", broken[2590]);
        AssertQueued(broken.Where(b => b.Key != 2590));
    }

    [TestMethod, TestCategory("RealData")]
    public void Breaking_the_scripted_scenery_of_the_ruins_of_szabo_queues_the_players_teleport()
    {
        var broken = Break("ruins of szabo", null, script => script is 2533 or 2534 or 2732 or 2733);
        CollectionAssert.AreEqual(new[] { 2533, 2534, 2732, 2733 }, broken.Keys.ToArray(), "the loaded map holds every one");
        AssertQueued(broken);
    }

    /// <summary>ARC-SCRIPT-4278 (ledger STF1): the same installed scenery broken by a follower of the hero (a K'na Tha NPC joined to the party) asks for the follower's teleport, which the AI host takes
    /// and carries out: the follower moves alone to the script's cell and stays a follower.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Breaking_kna_tha_scenery_by_a_follower_teleports_the_follower_alone()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in bust teleport check; this is not a synthetic pass."); return; }
        var arguments = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", "k'na tha"]);
        // The map whole: the game shows a window of it, and the broken things lie all over it.
        using var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack!;
        var plan = AreaMapPlans.Create(stack, Arcanum.Data.Maps.WorldCatalog.Open(stack), "k'na tha", Arcanum.Data.Fixes.DataFixProfile.Steamwoven).Plan!;
        using var owner = plan.Open();
        var snapshot = owner.LoadStrict(default);
        var steps = Arcanum.Data.Traversal.AreaStepInspector.InspectWholeMap(snapshot, stack, plan.Map.AggregatePath, 1);
        var chart = AreaMapLoadOperation.Chart(snapshot);
        var row = snapshot.Objects.First(o => o.Type == 16 && o.WorldX is not null);
        var companion = AreaUseScriptHost.EntityId(row);
        var start = new CellCoord(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.Create(snapshot.RuntimeMap);
        var inventory = new AreaInventoryHost([new AreaInventoryMap(snapshot.RuntimeMap, new([new(companion, SessionHolderKind.Npc, false, false, [], [])], []),
            new Dictionary<string, AreaObjectRecord> { [companion] = row })]);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, companion).Disposition);
        var walks = new AreaAiRouteTests.Walks(new(companion, row, start));
        var combat = new AreaCombatHost(inventory, session: () => session);
        var empty = AreaAiEmptyScene.On(snapshot.RuntimeMap, chart, steps, [], combat, () => start);
        var scene = empty with
        {
            Shared = empty.Shared with { Companions = () => [(companion, row.Key, walks.Cells[companion])], Followers = walks },
        };
        AreaAiHost? ai = null;
        ai = new AreaAiHost(session, scene, new AreaEventWorld(() => combat, () => null, ai: () => ai), new AreaCombatWorld(snapshot.RuntimeMap, () => [], _ => null));
        using var items = new AreaPrototypeItems(ContentStack.Open(AreaContentRoot.Discover(arguments.ModulePath).Plan!).Stack!);
        var drop = new AreaDropMap(steps, snapshot.Objects, new HashSet<AreaObjectKey>(), new HashSet<CellCoord>(), _ => false, _ => false);
        var requested = new List<ScrTeleport>();
        var host = new AreaUseScriptHost(session, snapshot.RuntimeMap, snapshot.Objects, [], content, AreaScriptEmptyWorld.World with { PcCell = () => start, Item = items.ScriptItem, DropMap = () => drop,
            Critter = _ => true, NpcTeleportRefusal = t => ai.ScriptTeleportRefusal(t.Object.Code, t.RuntimeMap, new(t.X, t.Y)),
            RequestNpcTeleport = t => { requested.Add(t); ai.RequestScriptTeleport(t.Object.Code, t.RuntimeMap, new(t.X, t.Y), ChangeOfPlaceFlags.None, 0); } });
        var outcomes = new SortedDictionary<int, string>();
        foreach (var broken in snapshot.Objects.Where(o => o.Type == 3))
        {
            var script = broken.EffectiveFields.FirstOrDefault(f => f.Slot == 31)?.Elements.FirstOrDefault(e => e.Key == (int)ScrPoint.Bust) is { Words.Count: 3 } slot ? (int)slot.Words[2] : 0;
            // 2588 leads to the main map and 2590 waits for a story value (BTP1).
            if (script is not (>= 2562 and <= 2571 or 2589 or 2591 or 3046) || outcomes.ContainsKey(script)) continue;
            var ran = host.RunBust(AreaUseScriptHost.EntityId(broken), new ScrObjectRef(snapshot.RuntimeMap, companion), session.Rules.Scripts);
            var done = "";
            if (requested.Count == outcomes.Count + 1 && ai.FlushHomecomings())
            {
                var run = session.ProcessChangeOfPlace(new Ping());
                var asked = requested[^1];
                var text = ai.PlaceTeleported(companion, new(asked.X, asked.Y));
                done = $" moved {run.Status} {text} at {walks.Cells[companion].X},{walks.Cells[companion].Y} asked {asked.X},{asked.Y}";
            }
            outcomes[script] = $"{ran.Outcome} {ran.Detail}{done}";
        }
        foreach (var (script, outcome) in outcomes) Console.WriteLine($"BUST-FOLLOWER|{script}|{outcome}");
        var said = string.Join("; ", outcomes.Select(o => $"{o.Key}: {o.Value}"));
        CollectionAssert.AreEqual(new[] { 2562, 2563, 2564, 2565, 2566, 2567, 2569, 2570, 2571, 2589, 2591, 3046 }, outcomes.Keys.ToArray(), said);
        // 2569 and 2570 lead to the cell the run before them left the follower on, so the host answers "already on".
        Assert.IsTrue(outcomes.Values.All(o => o.Contains("moved Completed", StringComparison.Ordinal) && (o.Contains("->", StringComparison.Ordinal) || o.Contains("already on", StringComparison.Ordinal))), said);
        Assert.AreEqual(SessionEventKinds.PlayerEntity, session.QueryPcLeader(companion), "still a follower");
    }

    private sealed class Ping : IChangeOfPlaceHost
    {
        public bool DestinationListed(int map) => true;
        public SessionTransferFacts TransferFacts(ChangeOfPlaceRequest request) => new();
        public ChangeOfPlaceReadiness ReadyDestination(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) => ChangeOfPlaceReadiness.Ready;
        public ChangeOfPlaceArrival Arrive(ChangeOfPlaceRequest request, SessionMapId destination, SessionMoveList moveList) => new(request.Destination, NeighborDirection.XPlus, []);
        public bool Run(ChangeOfPlaceStep step, ChangeOfPlaceRequest request) => true;
    }

    private static void AssertQueued(IEnumerable<KeyValuePair<int, string>> broken) =>
        Assert.IsTrue(broken.All(b => b.Value.EndsWith("Accepted QUEUED", StringComparison.Ordinal)), string.Join("; ", broken.Select(b => $"{b.Key}: {b.Value}")));

    // One object per script of the map, broken by the hero: what the run did and what the map's transfers made of its teleport.
    private static SortedDictionary<int, string> Break(string map, int? catalogue, Func<int, bool> asked)
    {
        var broken = new SortedDictionary<int, string>();
        // K'na Tha opens as a window: its own sectors, 5..18 by 4..17, by windows of three.
        if (map == "k'na tha") for (var i = 0; i < 25 && broken.Count < 14; i++) Break(broken, map, new(6 + 3 * (i % 5), 5 + 3 * (i / 5)), catalogue, asked);
        else Break(broken, map, null, catalogue, asked);
        foreach (var (script, outcome) in broken) Console.WriteLine($"BUST-TELEPORT|{script}|{outcome}");
        return broken;
    }

    private static void Break(SortedDictionary<int, string> broken, string map, AreaSectorCoordinate? sector, int? catalogue, Func<int, bool> asked)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in bust teleport check; this is not a synthetic pass."); return; }
        var arguments = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", map]) with { AreaMapSector = sector };
        var result = AreaLoadOperation.Execute(1, arguments, default);
        var snapshot = result.Area!.Snapshot;
        if (catalogue is { } expected) Assert.AreEqual(expected, snapshot.CatalogueMap);
        var transfers = new AreaMapTransfers(new(snapshot, result.AreaStepSnapshot!, result.Area.Plan.Chart), result.MapTransitions!, result.MapDestinations!);
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.Create(snapshot.RuntimeMap);
        var queued = new List<AreaMapUseResult>();
        using var items = new AreaPrototypeItems(ContentStack.Open(AreaContentRoot.Discover(arguments.ModulePath).Plan!).Stack!);
        var hero = new CellCoord(0, 0);
        var drop = new AreaDropMap(result.AreaStepSnapshot!, snapshot.Objects, new HashSet<AreaObjectKey>(), new HashSet<CellCoord>(), _ => false, _ => false);
        var host = new AreaUseScriptHost(session, snapshot.RuntimeMap, snapshot.Objects, [], content, AreaScriptEmptyWorld.World with { PcCell = () => hero, Item = items.ScriptItem, DropMap = () => drop,
            Critter = _ => true, HeroTeleportRefusal = transfers.ScriptTeleportRefusal, RequestHeroTeleport = t => queued.Add(transfers.QueueScriptTeleport(t)) });
        foreach (var row in snapshot.Objects.Where(o => o.Type == 3))
        {
            var script = row.EffectiveFields.FirstOrDefault(f => f.Slot == 31)?.Elements.FirstOrDefault(e => e.Key == (int)ScrPoint.Bust) is { Words.Count: 3 } slot ? (int)slot.Words[2] : 0;
            if (!asked(script) || broken.ContainsKey(script)) continue;
            hero = new CellCoord(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));
            var ran = host.RunBust(AreaUseScriptHost.EntityId(row), host.Pc, session.Rules.Scripts);
            broken[script] = $"{ran.Outcome} {ran.Detail}" + (ran.Outcome == AreaScriptedUseOutcome.Teleport ? $" -> {queued[^1].Outcome} {queued[^1].Reason}" : "");
            transfers.Clear();
        }
    }
}
