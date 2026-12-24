using System.Runtime.CompilerServices;
using Arcanum.World;

namespace Arcanum.Presentation;

/// <summary>ARC-RENDER-5115: what a published map plan's first view needs besides the plan itself: the upright body order with its visibility
/// grid, and the flat (non-upright) commands with theirs. They depend on the plan alone, so the load worker builds them
/// (<see cref="Prepare"/>) and the main thread's publication takes them (<see cref="For"/>) instead of building them in the frame of the swap.
/// They are keyed by the plan's command list, not the plan: a window move re-spawns the plan (<c>WithSpawn</c>: same commands, another spawn cell) after
/// the load, and only the chart's origin (not its spawn) enters the indexes.
/// The grids keep per-call scratch state, so one instance is only ever used by the main thread after the hand-over.</summary>
public sealed class AreaPlanIndexes
{
    private static readonly ConditionalWeakTable<IReadOnlyList<AreaDrawCommand>, AreaPlanIndexes> Prepared = new();

    private AreaPlanIndexes(AreaChart chart, AreaUprightOrder upright, AreaVisibilityIndex bodyIndex, AreaDrawCommand[] flat, AreaVisibilityIndex flatIndex)
        => (_chart, Upright, BodyIndex, Flat, FlatIndex) = (chart, upright, bodyIndex, flat, flatIndex);

    private readonly AreaChart _chart;

    public AreaUprightOrder Upright { get; }
    public AreaVisibilityIndex BodyIndex { get; }
    public AreaDrawCommand[] Flat { get; }
    public AreaVisibilityIndex FlatIndex { get; }

    public static AreaPlanIndexes Build(AreaScenePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var upright = new AreaUprightOrder(plan.Commands, plan.Chart);
        var flat = SizedFilter.Kept(plan.Commands, command => command.Phase < 4);
        return new(plan.Chart, upright, new AreaVisibilityIndex(upright.BodyDestinations), flat, new AreaVisibilityIndex(flat.Select(command => command.Destination).ToArray()));
    }

    /// <summary>Builds the indexes of <paramref name="plan"/> on the calling (worker) thread and keeps them for its publication. A repeated call
    /// builds nothing; the indexes live as long as the plan.</summary>
    public static void Prepare(AreaScenePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (!Prepared.TryGetValue(plan.Commands, out _)) Prepared.TryAdd(plan.Commands, Build(plan));
    }

    /// <summary>The indexes of <paramref name="plan"/>: the prepared ones (handed over once, so the next publication of the same plan builds its
    /// own), or built now.</summary>
    public static AreaPlanIndexes For(AreaScenePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (Prepared.TryGetValue(plan.Commands, out var ready))
        {
            Prepared.Remove(plan.Commands);
            if (ready._chart.OriginX == plan.Chart.OriginX && ready._chart.OriginY == plan.Chart.OriginY) return ready;
        }
        return Build(plan);
    }
}
