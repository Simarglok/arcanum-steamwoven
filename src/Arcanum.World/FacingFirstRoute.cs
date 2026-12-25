using System.Collections.Immutable;
using Arcanum.Simulation;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// ARC-RENDER-5384, ARC-WORLD-5698 (0x426560, ledger WO6): the route of a walker off its tile's centre, for the NPCs' walks (<see cref="AreaAiHost"/>) and the hero's own (<see cref="HeroAdapter"/>). The first step is the tile along its
/// facing and the route is searched from there; a tile that does not let it pass refuses the plan, and so does the goal's own tile there. The original counts the route without the forced step, so the last step falls off and the goal plans
/// again one tile short, from the tile's centre.
/// </summary>
internal static class FacingFirstRoute
{
    /// <summary>The steps from <paramref name="from"/> to <paramref name="to"/>, or null when the plan is refused. <paramref name="open"/> answers whether the step onto the tile ahead is open, <paramref name="route"/> the steps from that tile to the goal (null: none).</summary>
    [OriginalFunction(0x426560, OriginalFunctionScope.Partial)]
    public static ImmutableArray<CellCoord>? Steps(CellCoord from, CellCoord to, NeighborDirection facing, Func<CellCoord, bool> open, Func<CellCoord, ImmutableArray<CellCoord>?> route)
    {
        var ahead = RoutePlanner.Neighbor(from, facing);
        if (ahead == to || !open(ahead)) return null;
        return route(ahead) is { IsDefaultOrEmpty: false } steps ? [ahead, .. steps[..^1]] : null;
    }
}
