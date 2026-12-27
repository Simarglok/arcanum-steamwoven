using System.Runtime.CompilerServices;
using Arcanum.Data.Area;

namespace Arcanum.World;

/// <summary>ARC-RENDER-5116: the publication's coverage checks of a loaded map (every core terrain record is drawn exactly once, every object has one
/// coverage row) and the counts it reports. They read the loaded snapshot and plan alone, so the load worker runs them (<see cref="Prepare"/>) and the main
/// thread's publication only reads the verdict (<see cref="For"/>) instead of building a hash set of every terrain key in the frame of the swap (about 10-16 ms,
/// 30 MB of garbage on the main map's window). The verdict is keyed by the snapshot and kept with the plan's lists it was made for, so a plan that was
/// replaced (not re-spawned) is checked again.</summary>
public sealed class AreaPublishCoverage
{
    private static readonly ConditionalWeakTable<object, AreaPublishCoverage> Prepared = new();

    // Weak, on purpose: the plan's Commands list is also the key of AreaTerrainChunks.Prepared, whose value holds the frames, so a strong reference from here
    // (key: the snapshot) kept a retired generation alive (the resources smoke stage's RETIRED_GENERATION_ALIVE). Do not make these strong because the lists look small.
    private readonly WeakReference _commands;
    private readonly WeakReference _coverage;

    private AreaPublishCoverage(object commands, object coverage, int drawnTerrain, int suppressed, string? failure)
        => (_commands, _coverage, DrawnTerrain, Suppressed, Failure) = (new WeakReference(commands), new WeakReference(coverage), drawnTerrain, suppressed, failure);

    /// <summary>The number of drawn terrain commands (the ones that carry no object identity).</summary>
    public int DrawnTerrain { get; }

    /// <summary>The number of coverage rows the plan suppresses (counted once per publication; the status line is rebuilt every frame).</summary>
    public int Suppressed { get; }

    /// <summary>The failure code of the check (the text the publication throws), or null when the coverage holds.</summary>
    public string? Failure { get; }

    /// <summary>Runs the checks of <paramref name="area"/> on the calling thread.</summary>
    public static AreaPublishCoverage Build(AreaLoadResult area)
    {
        ArgumentNullException.ThrowIfNull(area);
        return Build(area.Snapshot.DrawnTerrain, area.Snapshot.Objects.Count, area.Plan, area.Generation);
    }

    /// <summary>The checks over the loaded terrain records, the object count of the snapshot and the plan.</summary>
    public static AreaPublishCoverage Build(IReadOnlyList<AreaTerrainRecord> terrain, int objectCount, AreaScenePlan plan, long generation)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(plan);
        var core = terrain.Where(record => record.Scope == AreaScope.Core).Select(record => record.Key).ToHashSet();
        var drawn = SizedFilter.Kept(plan.Commands, command => command.Identity is null, command => command.Visual);
        var suppressed = plan.Coverage.Count(row => row.Disposition == AreaDisposition.Suppressed);
        string? failure = null;
        if (drawn.Length != core.Count || !core.SetEquals(drawn))
        {
            var drawnSet = drawn.ToHashSet();
            // ARC-DEV-1454: the counts say which side differs, as the failure line is all a flaky run leaves.
            failure = $"AREA_TERRAIN_COVERAGE drawn={drawn.Length} distinct={drawnSet.Count} core={core.Count} terrain={terrain.Count} commands={plan.Commands.Count} " +
                $"drawnNotCore={drawnSet.Count(key => !core.Contains(key))} coreNotDrawn={core.Count(key => !drawnSet.Contains(key))} generation={generation}";
        }
        else
        {
            var objectRows = SizedFilter.Kept(plan.Coverage, row => row.Identity is not null);
            if (objectRows.Length != objectCount || objectRows.Select(row => row.Identity).Distinct().Count() != objectRows.Length)
                failure = "AREA_OBJECT_COVERAGE";
        }
        return new(plan.Commands, plan.Coverage, drawn.Length, suppressed, failure);
    }

    /// <summary>Runs the checks of <paramref name="area"/> on the calling (worker) thread and keeps the verdict for its publication. A repeated call checks nothing.</summary>
    public static void Prepare(AreaLoadResult area)
    {
        ArgumentNullException.ThrowIfNull(area);
        Prepare(area.Snapshot, area.Snapshot.DrawnTerrain, area.Snapshot.Objects.Count, area.Plan, area.Generation);
    }

    /// <summary>The same for a load held by <paramref name="key"/> (the loaded snapshot): the verdict lives as long as the key.</summary>
    public static void Prepare(object key, IReadOnlyList<AreaTerrainRecord> terrain, int objectCount, AreaScenePlan plan, long generation)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!Prepared.TryGetValue(key, out var ready) || !ready.Matches(plan)) Prepared.AddOrUpdate(key, Build(terrain, objectCount, plan, generation));
    }

    /// <summary>The verdict of <paramref name="area"/>: the prepared one, or one made now.</summary>
    public static AreaPublishCoverage For(AreaLoadResult area)
    {
        ArgumentNullException.ThrowIfNull(area);
        return For(area.Snapshot, area.Snapshot.DrawnTerrain, area.Snapshot.Objects.Count, area.Plan, area.Generation);
    }

    /// <summary>The verdict of the load held by <paramref name="key"/>: the prepared one while the plan's lists are the ones it was made for, or one made now.</summary>
    public static AreaPublishCoverage For(object key, IReadOnlyList<AreaTerrainRecord> terrain, int objectCount, AreaScenePlan plan, long generation)
    {
        ArgumentNullException.ThrowIfNull(key);
        return Prepared.TryGetValue(key, out var ready) && ready.Matches(plan) ? ready : Build(terrain, objectCount, plan, generation);
    }

    private bool Matches(AreaScenePlan plan) => ReferenceEquals(_commands.Target, plan.Commands) && ReferenceEquals(_coverage.Target, plan.Coverage);
}
