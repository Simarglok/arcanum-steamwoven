using System.Diagnostics;
using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-DEV-4416 census (<c>DAT_ROOT</c> = the game folder; ARC-RENDER-027 and the headless half of the retired windowed <c>census</c> smoke stage): every map of the catalogue opens, in turn, through the
/// ordinary map load (<c>AreaLoadOperation.Execute</c>; the main world map as a window around its map-list start) without the viewer window. Each must publish, have drawable bodies, have a walker spawn it can step from
/// and a step evidence that leaves no terrain cell, object or edge Unknown but the edges Unknown by contract; the main map's window centres on its start sector; the load stays within the census load budget and
/// the managed heap and the process working set within theirs. A load that fails is recorded for its map and the census goes on. What needs the window (the frame periods, visible draw commands, texture and art upload)
/// stays in the windowed census sample of three maps. Ids and counts only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class AreaMapCensusRealDataTests
{
    // Load and working-set budgets: about two to three times the values observed over five runs (K'na Tha being the largest); the heap budget is growth (see below), about twice the 534 MB observed.
    private const long LoadBudgetMs = 60000, HeapBudgetBytes = 1L << 30, WorkingSetBudgetBytes = 3L << 30;
    // Edge reasons Unknown by contract (ARC-WORLD-018, ARC-RES-049): reported, any other reason fails the census.
    private static readonly HashSet<string> ContractEdges = new(StringComparer.Ordinal) { "PORTAL_UNLOCK_SCRIPT", "PORTAL_LOCK_DEPENDS_ON_HOUR" };

    [TestMethod, TestCategory("RealData")]
    public void Every_catalogue_map_opens_with_a_drawable_plan_a_spawn_it_can_step_from_and_no_unknown_but_by_contract()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var origin = TerrainViewerArguments.Parse([
            "--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var maps = AreaMapCensus.Maps(origin);
        // ARC-DEV-4458: the heap and working-set budgets bound what the census itself keeps, not what earlier tests of the run left behind (the shared
        // interior loads alone hold about 2 GB and the process working set peaks near 5 GB in the full run): both are growth over the start of this test,
        // and the heap is measured after each map's frame has returned, so only what the loads leave behind counts (observed: 534 MB after 81 maps,
        // flat when the 81 are opened a second time, so the caches fill once and do not grow; a map's own heap while it is open is up to about 1.4 GB).
        var baseHeap = GC.GetTotalMemory(true); var baseWorkingSet = Environment.WorkingSet; long maxHeapGrowth = 0, maxWorkingSetGrowth = 0;
        var failures = new List<string>(); var contractEdges = new Dictionary<string, int>(StringComparer.Ordinal);
        long maxLoad = 0; var published = 0; var passed = 0;
        foreach (var entry in maps)
        {
            if (!entry.Openable) { failures.Add($"{entry.Name}: NOT_OPENABLE sectors={entry.SectorFiles}"); continue; }
            // Each map is opened in its own frame, so nothing of it is live when the heap is measured (a local of this test method would hold the last map).
            [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
            string? OpenOne() {
                var clock = Stopwatch.StartNew();
                string? failure;
                try
                {
                    var result = AreaLoadOperation.Execute(1, origin with { AreaMapName = entry.Name, AreaMapSector = null, AreaMapArrival = null }, default);
                    var loadMs = clock.ElapsedMilliseconds; maxLoad = Math.Max(maxLoad, loadMs);
                    if (result.Area is not { } area || result.AreaStepSnapshot is not { } steps) failure = "NOT_PUBLISHED";
                    else
                    {
                        published++;
                        var spawn = area.Plan.Chart.ToWorld(area.Plan.Chart.Spawn);
                        var gaps = steps.UnknownEdges.Where(e => !ContractEdges.Contains(e.Key)).ToArray();
                        foreach (var (reason, count) in steps.UnknownEdges.Where(e => ContractEdges.Contains(e.Key))) contractEdges[reason] = contractEdges.GetValueOrDefault(reason) + count;
                        var startSector = entry.Start is { } start ? new AreaSectorCoordinate(start.X >> 6, start.Y >> 6) : (AreaSectorCoordinate?)null;
                        failure = area.Plan.DrawableBodies <= 0 ? "NOTHING_DRAWN"
                            : !AreaMapCensus.Stands(steps, spawn) ? $"SPAWN_CANNOT_STEP {spawn}"
                            : entry.Window && result.AreaMapWindowCentre != startSector ? $"WINDOW_NOT_AT_START {result.AreaMapWindowCentre}"
                            : steps.TerrainUnknownCells != 0 || steps.UnknownObjects != 0 || gaps.Length > 0
                                ? $"UNKNOWN terrain={steps.TerrainUnknownCells} objects={steps.UnknownObjects} edges={string.Join(",", gaps.Select(g => $"{g.Key}:{g.Value}"))}"
                            : loadMs > LoadBudgetMs ? $"LOAD_BUDGET {loadMs}" : null;
                    }
                }
                catch (Exception exception) { failure = "LOAD_FAILED " + exception.GetType().Name + " " + exception.Message.Split('\n')[0]; }
            return failure; }
            var failure = OpenOne();
            var heapGrowth = GC.GetTotalMemory(true) - baseHeap; var workingSetGrowth = Environment.WorkingSet - baseWorkingSet;
            maxHeapGrowth = Math.Max(maxHeapGrowth, heapGrowth); maxWorkingSetGrowth = Math.Max(maxWorkingSetGrowth, workingSetGrowth);
            failure ??= heapGrowth > HeapBudgetBytes ? $"HEAP_BUDGET {heapGrowth}" : workingSetGrowth > WorkingSetBudgetBytes ? $"WORKING_SET_BUDGET {workingSetGrowth}" : null;
            if (failure is null) passed++; else failures.Add($"{entry.Name}: {failure}");
        }
        Console.WriteLine($"ARC-DEV-4416 census catalogued={maps.Count} openable={maps.Count(m => m.Openable)} published={published} passed={passed} maxLoadMs={maxLoad} baseHeapMb={baseHeap >> 20} maxHeapGrowthMb={maxHeapGrowth >> 20} maxWorkingSetGrowthMb={maxWorkingSetGrowth >> 20} contractEdges={string.Join(",", contractEdges.Select(e => $"{e.Key}:{e.Value}"))}");
        Assert.AreEqual(0, failures.Count, "census failures: " + string.Join("; ", failures));
        Assert.AreEqual(maps.Count, passed);
    }
}
