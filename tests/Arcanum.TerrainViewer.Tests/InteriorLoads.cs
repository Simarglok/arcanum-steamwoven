using System.Collections.Concurrent;
using Arcanum.Data.Area;
using Arcanum.Data.Maps;
using Arcanum.Data.Traversal;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Tests;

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

    /// <summary>The interior as map mode loads it, or null when the load publishes no area. A load that throws throws the same exception to every census that asks for the map.</summary>
    internal static InteriorLoad? Load(string root, string map) =>
        Loads.GetOrAdd((root, map.ToLowerInvariant()), _ => new(() => Execute(root, map))).Value;

    private static InteriorLoad? Execute(string root, string map)
    {
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area",
            "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
            "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", map]), default);
        return result.Area is { } area ? new(area.Snapshot, result.AreaStepSnapshot, area.Plan.Chart, result.MapTransitions, result.MapDestinations) : null;
    }
}
