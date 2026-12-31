using System.Collections.Concurrent;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;
using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>What a census reads of one loaded interior: its published objects, step evidence, chart and transitions, and none of its pixels (a whole load keeps several times more).</summary>
internal sealed record InteriorLoad(AreaSnapshot Snapshot, AreaStepSnapshot? Steps, AreaChart Chart, MapTransitionSet? Transitions, IReadOnlyDictionary<int, AreaMapDestination>? Destinations);

/// <summary>
/// ARC-DEV-2404: the opt-in censuses over every interior of the installation share one viewer load of each map per test run. A load takes over a second in a Debug build and a census
/// walks about 79 maps, so each census that loaded for itself added about two minutes to the real-data run. The first census to ask for a map pays for it; a filtered run of one census
/// costs what it did before. A test that needs the plan, the frames or its own arguments (a sector, data rules) calls <see cref="AreaLoadOperation.Execute"/> itself.
/// The loads stay in memory until the test process ends (about 2 GB for all interiors).
/// </summary>
internal static class InteriorLoads
{
    private static readonly ConcurrentDictionary<(string Root, string Map), Lazy<InteriorLoad?>> Loads = new();

    /// <summary>The interior as map mode loads it, or all of it where map mode shows a window (K'na Tha, T'sen-Ang), or null when the load publishes no area. A load that throws throws the same exception to every census that asks for the map.</summary>
    internal static InteriorLoad? Load(string root, string map) =>
        Loads.GetOrAdd((root, map.ToLowerInvariant()), _ => new(() => Execute(root, map))).Value;

    private static InteriorLoad? Execute(string root, string map)
    {
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area",
            "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
            "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", map]), default);
        if (result.Area is not { } area) return null;
        return (area.Snapshot.Window is null ? null : Whole(root, map, result)) ?? new(area.Snapshot, result.AreaStepSnapshot, area.Plan.Chart, result.MapTransitions, result.MapDestinations);
    }

    // A census counts every sector file of the map, not the nine sectors around its start. Null for the main map, which no plan reads whole.
    private static InteriorLoad? Whole(string root, string map, TerrainLoadResult window)
    {
        using var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack!;
        var plan = AreaMapPlans.Create(stack, WorldCatalog.Open(stack), map, Arcanum.Data.Fixes.DataFixProfile.Steamwoven).Plan;
        if (plan is null) return null;
        using var owner = plan.Open();
        var snapshot = owner.LoadStrict(default); var shown = window.Area!.Plan.Chart; var chart = AreaMapLoadOperation.Chart(snapshot);
        return new(snapshot, AreaStepInspector.InspectWholeMap(snapshot, stack, plan.Map.AggregatePath, 1), chart with { Spawn = chart.ToChart(shown.ToWorld(shown.Spawn)) },
            window.MapTransitions, window.MapDestinations);
    }
}
