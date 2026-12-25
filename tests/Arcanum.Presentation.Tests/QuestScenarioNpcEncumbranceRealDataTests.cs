using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-COMBAT-5707 census (<c>DAT_ROOT</c>, the game folder): every NPC and container of the shown town window restocked at once, and how often that reads an NPC's load from the host. An NPC is read at most once a
/// restock, and one whose restock moved no weight not at all.
/// </summary>
[TestClass]
public sealed class QuestScenarioNpcEncumbranceRealDataTests
{
    internal sealed class Offscreen : IAreaRestockScreen
    {
        public int? ShownMap => null;
        public AreaPixelRect? GameWindow => null;
        public (double Width, double Height) WindowSize => (0, 0);
        public AreaPixelRect? BodyRect(AreaObjectKey key) => null;
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(1409, 1314, DisplayName = "Shrouded Hills")]
    public void A_towns_restock_reads_each_npc_once_at_most(int x, int y)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: new AreaSectorCoordinate(x, y));
        var session = world.Session;
        var facts = session.NpcLoadFacts ?? throw new AssertFailedException("the kit links the NPCs' load facts as the viewer does");
        var asked = new List<string>();
        session.NpcLoadFacts = npc => { asked.Add(npc); return facts(npc); };
        var restock = new AreaRestockHost(session, world.Inventory, world.Barter, new Offscreen());
        var events = new AreaEventWorld(() => world.Combat, () => null, restock: () => restock, itemScripts: () => world.Inventory.ItemScripts(session));
        var holders = session.QueryMapInventory(session.QueryActor().Map)!.Holders;
        int npcs = 0, containers = 0, slowed = 0;
        var failures = new Dictionary<GameSessionFailure, int>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        foreach (var holder in holders)
        {
            var before = asked.Count;
            var done = session.RegenerateInventory(session.Version, holder.Entity, events);
            if (done.Disposition != GameSessionDisposition.Changed) { failures[done.Failure] = failures.GetValueOrDefault(done.Failure) + 1; continue; }
            if (holder.Kind == SessionHolderKind.Container) { containers++; Assert.AreEqual(before, asked.Count, "a container has no encumbrance"); continue; }
            npcs++;
            Assert.IsTrue(asked.Count - before <= 1, holder.Entity);
            if (session.QueryHeldNpcEffects(holder.Entity)?.Count(158) > 0) slowed++;
        }
        Console.WriteLine($"ARC-COMBAT-5707 restock holders={holders.Count} npcs={npcs} containers={containers} host-reads={asked.Count} slowed={slowed} ms={watch.ElapsedMilliseconds} unchanged={string.Join(",", failures)}");
        Assert.IsTrue(npcs > 0, "the town's NPCs restock");
    }

    /// <summary>ARC-COMBAT-5726: the encumbrance level of every NPC of a town window as its map data loads it, and what the run decisions of the crowd pay for it: one read of the list each, then only the lookups while nothing changes.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(1409, 1314, DisplayName = "Shrouded Hills")]
    public void A_crowds_run_levels_are_read_once(int x, int y)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        const int Rounds = 2000;
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: new AreaSectorCoordinate(x, y));
        var session = world.Session;
        var npcs = session.QueryMapInventory(session.QueryActor().Map)!.Holders.Where(holder => holder.Kind == SessionHolderKind.Npc).Select(holder => holder.Entity).ToArray();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var levels = npcs.Select(session.QueryNpcEncumbranceLevel).ToArray();
        var first = watch.Elapsed;
        var reads = session.NpcLevelReads;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        watch.Restart();
        for (var round = 0; round < Rounds; round++)
            foreach (var npc in npcs) session.QueryNpcEncumbranceLevel(npc);
        var kept = watch.Elapsed;
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Console.WriteLine($"ARC-COMBAT-5726 npcs={npcs.Length} levels={string.Join(",", levels.CountBy(level => level).OrderBy(pair => pair.Key).Select(pair => $"{pair.Key}:{pair.Value}"))} first-us={first.TotalMicroseconds:F0} " +
            $"kept-ns-per-call={kept.TotalNanoseconds / (Rounds * npcs.Length):F0} allocated={allocated} reads={reads}");
        Assert.IsTrue(npcs.Length > 0);
        Assert.AreEqual(reads, session.NpcLevelReads, "nothing changed, so no list is read again");
    }
}
