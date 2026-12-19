using Arcanum.Simulation;
using Arcanum.Simulation.Combat;

namespace Arcanum.World;

/// <summary>
/// ARC-UI-1114 (ledger CH4 and CH14): the action-point cost the combat interface previews for the action under the pointer. In a
/// turn-based round the original's hover handler (0x557370) runs the action-point check of the action the cursor would start,
/// which stores its cost as the pending one the lamps show: moving to a tile (0x4B7830), using an object (0x4B79A0), picking an
/// item up (0x4B7A20), attacking a critter (0x4B78D0), casting (0x4B7AA0). The viewer's hover actions stand for the original's
/// pointer, object-type and key tests. Distances are straight-line cells capped at the path request's 8 steps (the original asks its pathfinder and adds 0 for a
/// failed path: the preview here does not search, the charge of each step stays exact).
/// </summary>
public static class AreaActionPointPreview
{
    /// <summary>
    /// ARC-UI-1950 (VC51 to VC54): the most steps the original's path request (0x41F3C0) returns, so the most the preview's move part
    /// counts for a far target (16 points walking, 8 running). The failed-path 0 is not mirrored: no search runs here.
    /// </summary>
    public const int PathRequestMaxSteps = 8;

    /// <summary>
    /// The cost the action under the pointer previews, or null when it runs no action-point check (nothing under the pointer, no
    /// route, a talk).
    /// </summary>
    /// <param name="action">The viewer's hover action.</param>
    /// <param name="distance">The cells between the hero and the target (Chebyshev), at least 0.</param>
    /// <param name="attackCost">The cost of one attack with the weapon in hand (<see cref="TurnBasedRules.AttackCost"/>).</param>
    /// <param name="weaponRange">The weapon's reach in cells; an attacker that reaches one cell or less first walks to an adjacent cell.</param>
    /// <param name="alwaysRun">The PC always runs (a step costs 1 instead of 2).</param>
    [OriginalFunction(0x557370, OriginalFunctionScope.Partial)]
    public static int? Cost(AreaHoverAction action, int distance, int attackCost, int weaponRange, bool alwaysRun)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(distance);
        ArgumentOutOfRangeException.ThrowIfNegative(attackCost);
        // The steps to a cell next to the target: none when already adjacent or on it. The path request drops the last step (flag 0x1)
        // and then returns at most 8 steps, so a farther target counts as 8 on both counts.
        var adjacentSteps = Math.Min(PathRequestMaxSteps, (int)Math.Min(Math.Max(0L, (long)distance - 1), int.MaxValue));
        distance = Math.Min(distance, PathRequestMaxSteps);
        return action switch
        {
            AreaHoverAction.Walk => TurnBasedRules.MoveCost(distance, alwaysRun),
            AreaHoverAction.Use or AreaHoverAction.WalkToUse or AreaHoverAction.Loot or AreaHoverAction.WalkToLoot =>
                TurnBasedRules.UseObjectActionCost(distance == 0, adjacentSteps, alwaysRun),
            AreaHoverAction.PickUp or AreaHoverAction.WalkToPickUp => TurnBasedRules.PickUpActionCost(distance == 0, distance, alwaysRun),
            AreaHoverAction.Attack or AreaHoverAction.WalkToAttack =>
                TurnBasedRules.AttackActionCost(attackCost, weaponRange <= 1, distance, adjacentSteps, alwaysRun),
            // The spell cursor's check (0x4B7AA0) runs for whatever is under it, whether the spell's area passes it or not.
            AreaHoverAction.Cast or AreaHoverAction.CastNoTarget => TurnBasedRules.CastSpellCost,
            _ => null,
        };
    }
}
