using System.Collections.Concurrent;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>): from how many cells the hero reaches the installed containers and doors by the distance alone, and how many of them a wall on the first step (0x425840, ledger R6350) leaves.
/// The main map is read in windows of three by three sectors. Ids, cells and counts only.</summary>
[TestClass]
public sealed class ReachThroughWallCensusRealDataTests
{
    private const int ContainerType = 2;
    // The installed data's counts: all of them, those the distance alone reaches, those of them with a cell behind a wall, those on blocked ground, those no cell reaches without a wall.
    private static readonly (int All, int Reached, int BehindAWall, int Ground, int Lost) Containers = (915, 913, 516, 2, 0), DoorsAndWindows = (2104, 2104, 2082, 42, 0);
    // Clear: the cells with no wall on the first step, in Original (a door between never counts) and in Steamwoven (one the hero cannot open does). Ground: the target's own tile is blocked terrain.
    private sealed record Found(string Map, bool Portal, long X, long Y, int Cells, int Original, int Steamwoven, bool Ground);

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Installed_containers_and_doors_are_counted_by_the_cells_that_reach_them()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var origin = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var loads = new List<(string Map, AreaSectorCoordinate? Sector)>();
        using (var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!)
            foreach (var map in WorldCatalog.Open(stack).Maps)
                if (map.SectorFiles.Count <= AreaMapPlans.MaxSectorFiles) loads.Add((map.Name, null));
                else loads.AddRange(map.SectorFiles.Select(s => (X: s.X / 3 * 3 + 1, Y: s.Y / 3 * 3 + 1)).Distinct().Select(s => (map.Name, (AreaSectorCoordinate?)new AreaSectorCoordinate(s.X, s.Y))));
        var found = new ConcurrentDictionary<(string, bool, long, long), Found>(); var failed = new ConcurrentBag<string>();
        Parallel.ForEach(loads, new ParallelOptions { MaxDegreeOfParallelism = 4 }, load =>
        {
            // A window whose middle sector has nowhere to stand is read around its other sectors.
            var fault = "";
            foreach (var sector in load.Sector is { } middle ? Enumerable.Range(0, 9).OrderBy(i => i != 4).Select(i => (AreaSectorCoordinate?)new AreaSectorCoordinate(middle.X + i % 3 - 1, middle.Y + i / 3 - 1)) : [null])
            {
                try { foreach (var row in Read(origin with { AreaMapName = load.Map, AreaMapSector = sector, AreaMapArrival = null }, load.Map)) found[(row.Map, row.Portal, row.X, row.Y)] = row; }
                catch (Exception error) when (error is InvalidOperationException or AreaException) { fault = error.Message; continue; }
                if (sector == load.Sector) return;
            }
            if (load.Sector is null) failed.Add($"{load.Map}: {fault}");
        });
        Assert.AreEqual(0, failed.Count, string.Join("; ", failed.Order(StringComparer.Ordinal)));
        foreach (var portal in new[] { false, true })
        {
            var kind = found.Values.Where(f => f.Portal == portal).ToArray(); var reached = kind.Where(f => f.Cells > 0).ToArray();
            var ground = reached.Where(f => f.Ground).OrderBy(f => f.Map, StringComparer.Ordinal).ThenBy(f => f.X).ThenBy(f => f.Y).ToArray();
            var lost = reached.Where(f => f.Original == 0 || f.Steamwoven == 0).ToArray();
            var counted = (All: kind.Length, Reached: reached.Length, BehindAWall: reached.Count(f => f.Steamwoven < f.Cells), Ground: ground.Length, Lost: lost.Length);
            Console.WriteLine($"{(portal ? "doors and windows" : "containers")} {counted} on blocked ground: {string.Join("; ", ground.Select(f => $"{f.Map} {f.X},{f.Y}"))}");
            Assert.AreEqual("", string.Join("; ", lost.Select(f => f.ToString())), "no cell reaches them without a wall between");
            Assert.AreEqual(portal ? DoorsAndWindows : Containers, counted);
        }
    }

    private static IEnumerable<Found> Read(TerrainViewerArguments arguments, string map)
    {
        var result = AreaLoadOperation.Execute(1, arguments, default);
        if (result is not { Area: { } area, AreaStepSnapshot: { } steps }) throw new InvalidOperationException("NOT_PUBLISHED");
        var portals = AreaPortals.From(area.Snapshot, area.Plan);
        using var session = ConversationSessionFixture.Create();
        var chart = area.Plan.Chart; var passages = portals.Passages(session);
        var source = new AreaRouteSource(steps, chart, portals: () => passages, crittersPass: () => true);
        var doors = portals.All.Select(p => (Portal: true, X: p.Cell.X, Y: p.Cell.Y));
        var boxes = area.Snapshot.Objects.Where(o => o.Scope == AreaScope.Core && o.Type == ContainerType && o.WorldX is not null).Select(o => (Portal: false, X: o.WorldX!.Value, Y: o.WorldY!.Value));
        foreach (var (portal, x, y) in doors.Concat(boxes).ToArray())
        {
            if (!steps.IsAdmitted(new(x, y))) continue;
            var target = chart.ToChart(new(x, y)); var range = portal ? AiExecutorRules.HeroUseRange : AiExecutorRules.HeroContainerUseRange;
            var stand = AreaRouteApproachPlanner.Candidates(target, target, range).Where(c => source.Contains(c) && Enters(source, c)).ToArray();
            yield return new(map, portal, x, y, stand.Length,
                stand.Count(c => source.RangeStepClear(c, target, passesDoors: true, blockedGround: false)),
                stand.Count(c => source.RangeStepClear(c, target, portal && AiExecutorRules.Distance(c, target) <= 1, blockedGround: false)),
                steps.Terrain(new(x, y))?.Disposition != CardinalTraversalDisposition.Open);
        }
    }

    private static bool Enters(AreaRouteSource source, CellCoord cell) => Enum.GetValues<NeighborDirection>().Any(direction =>
        RoutePlanner.Neighbor(cell, (NeighborDirection)(((int)direction + 4) & 7)) is var from && source.Contains(from) && source.Assess(from, direction) == RouteStepVerdict.Open);
}
