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
    private static readonly ConditionalWeakTable<AreaSnapshot, AreaPublishCoverage> Prepared = new();

    private readonly object _commands;
    private readonly object _coverage;

    private AreaPublishCoverage(object commands, object coverage, int drawnTerrain, int suppressed, string? failure)
        => (_commands, _coverage, DrawnTerrain, Suppressed, Failure) = (commands, coverage, drawnTerrain, suppressed, failure);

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
        return Build(area.Snapshot.Terrain, area.Snapshot.Objects.Count, area.Plan, area.Generation);
    }

    /// <summary>The checks over the loaded terrain records, the object count of the snapshot and the plan.</summary>
    public static AreaPublishCoverage Build(IReadOnlyList<AreaTerrainRecord> terrain, int objectCount, AreaScenePlan plan, long generation)
    {
        ArgumentNullException.ThrowIfNull(terrain);
        ArgumentNullException.ThrowIfNull(plan);
        var core = terrain.Where(record => record.Scope == AreaScope.Core).Select(record => record.Key).ToHashSet();
        var drawn = plan.Commands.Where(command => command.Identity is null).Select(command => command.Visual).ToArray();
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
            var objectRows = plan.Coverage.Where(row => row.Identity is not null).ToArray();
            if (objectRows.Length != objectCount || objectRows.Select(row => row.Identity).Distinct().Count() != objectRows.Length)
                failure = "AREA_OBJECT_COVERAGE";
        }
        return new(plan.Commands, plan.Coverage, drawn.Length, suppressed, failure);
    }

    /// <summary>Runs the checks of <paramref name="area"/> on the calling (worker) thread and keeps the verdict for its publication. A repeated call checks nothing.</summary>
    public static void Prepare(AreaLoadResult area)
    {
        ArgumentNullException.ThrowIfNull(area);
        if (!Prepared.TryGetValue(area.Snapshot, out var ready) || !ready.Matches(area)) Prepared.AddOrUpdate(area.Snapshot, Build(area));
    }

    /// <summary>The verdict of <paramref name="area"/>: the prepared one, or one made now.</summary>
    public static AreaPublishCoverage For(AreaLoadResult area)
    {
        ArgumentNullException.ThrowIfNull(area);
        return Prepared.TryGetValue(area.Snapshot, out var ready) && ready.Matches(area) ? ready : Build(area);
    }

    private bool Matches(AreaLoadResult area) => ReferenceEquals(_commands, area.Plan.Commands) && ReferenceEquals(_coverage, area.Plan.Coverage);
}
