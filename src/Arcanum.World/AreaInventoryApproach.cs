using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-4551 (viewer rules S3, stage <c>route-barrel</c>): how the hero's click and goals see an inventory target (an item on the ground, a container, a junk pile, a dead NPC): its class for the click
/// rules, the cell and use range of the goal, and the cell the approach walks to. The viewer's hero ports and the headless quest kit call this; the live cell of the target is the caller's.
/// </summary>
public static class AreaInventoryApproach
{
    /// <summary>The click rules' class of a target (ARC-DEV-175); anything that is no inventory target is scenery.</summary>
    public static HeroClickTarget ClickTarget(AreaInventoryTargetKind? kind) => kind switch
    {
        AreaInventoryTargetKind.GroundItem => HeroClickTarget.Item,
        AreaInventoryTargetKind.DeadNpc => HeroClickTarget.Critter,
        AreaInventoryTargetKind.JunkPile or AreaInventoryTargetKind.Container => HeroClickTarget.Container,
        _ => HeroClickTarget.Scenery,
    };

    /// <summary>The goal's target: an item is taken from its tile (range 0, or <see cref="StandTile"/>), anything else is used from within the container reach (goal 81 node 1).</summary>
    public static AiHeroTarget Target(HeroAdapter adapter, AreaGridSession? grid, AreaInventoryTargetKind kind, long x, long y) =>
        kind == AreaInventoryTargetKind.GroundItem
            ? new(StandTile(adapter, grid, x, y), UseRange: AiExecutorRules.HeroUseRange)
            : new(Cell(x, y), UseRange: AiExecutorRules.HeroContainerUseRange);

    /// <summary>The cell the approach walks to for a target on the world cell (<paramref name="x"/>, <paramref name="y"/>), or null when none within <paramref name="range"/> is reachable.</summary>
    public static CellCoord? ApproachTile(HeroAdapter adapter, AreaGridSession? grid, AreaInventoryTargetKind kind, long x, long y, int range)
    {
        // Range 0 (a pickup): the item's own tile, or the standable cell next to it when no hero can stand there (see StandTile).
        if (range <= 0 && kind == AreaInventoryTargetKind.GroundItem) return StandTile(adapter, grid, x, y);
        if (range <= 0) return Cell(x, y);
        return grid is not null && adapter.ApproachCell(grid, x, y, range) is { } near ? HeroAdapter.WorldTile(grid, near) : null;
    }

    // ARC-DEV-175 (GT133): the hero takes an item standing on its tile (goal 15 walks with range 0). An item lying on a cell no hero can stand on (a table's, a counter's) is taken from the standable cell next to it:
    // Steamwoven's rule for the case the original's plan to the exact tile was not read for (the old pickup reached from one cell, so the take stays possible); the goal's "tile" is that cell.
    private static CellCoord StandTile(HeroAdapter adapter, AreaGridSession? grid, long x, long y)
    {
        var own = Cell(x, y);
        if (grid is null) return own;
        var chart = grid.Chart.ToChart(new(x, y));
        if (grid.Snapshot.IsAdmitted(grid.Chart.ToWorld(chart))) return own;
        return adapter.ApproachCell(grid, x, y, AreaInventoryHost.Reach) is { } next ? HeroAdapter.WorldTile(grid, next) : own;
    }

    private static CellCoord Cell(long x, long y) => new(checked((int)x), checked((int)y));
}
