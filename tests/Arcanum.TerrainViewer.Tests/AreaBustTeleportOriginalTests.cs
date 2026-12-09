using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Simulation.Movement;
using Arcanum.Scripting.Scr;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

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

    private static void AssertQueued(IEnumerable<KeyValuePair<int, string>> broken) =>
        Assert.IsTrue(broken.All(b => b.Value.EndsWith("Accepted QUEUED", StringComparison.Ordinal)), string.Join("; ", broken.Select(b => $"{b.Key}: {b.Value}")));

    // One object per script of the map, broken by the hero: what the run did and what the map's transfers made of its teleport.
    private static SortedDictionary<int, string> Break(string map, int? catalogue, Func<int, bool> asked)
    {
        var broken = new SortedDictionary<int, string>();
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in bust teleport check; this is not a synthetic pass."); return broken; }
        var arguments = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"),
            "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"),
            "--game-root", root, "--area-map", map]);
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
        var host = new AreaUseScriptHost(session, snapshot.RuntimeMap, snapshot.Objects, [], content, new AreaScriptWorld(() => hero, _ => false, items.ScriptItem, () => drop,
            Critter: _ => true, HeroTeleportRefusal: transfers.ScriptTeleportRefusal, RequestHeroTeleport: t => queued.Add(transfers.QueueScriptTeleport(t))));
        foreach (var row in snapshot.Objects.Where(o => o.Type == 3))
        {
            var script = row.EffectiveFields.FirstOrDefault(f => f.Slot == 31)?.Elements.FirstOrDefault(e => e.Key == (int)ScrPoint.Bust) is { Words.Count: 3 } slot ? (int)slot.Words[2] : 0;
            if (!asked(script) || broken.ContainsKey(script)) continue;
            hero = new CellCoord(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));
            var ran = host.RunBust(AreaUseScriptHost.EntityId(row), host.Pc, session.Rules.Scripts);
            broken[script] = $"{ran.Outcome} {ran.Detail}" + (ran.Outcome == AreaScriptedUseOutcome.Teleport ? $" -> {queued[^1].Outcome} {queued[^1].Reason}" : "");
            transfers.Clear();
        }
        foreach (var (script, outcome) in broken) Console.WriteLine($"BUST-TELEPORT|{script}|{outcome}");
        return broken;
    }
}
