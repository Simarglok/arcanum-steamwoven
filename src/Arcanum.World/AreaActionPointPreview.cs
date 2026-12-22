using Arcanum.Simulation.Movement;
using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// ARC-UI-1114 (ledger CH4 and CH14): the action-point cost the combat interface previews for the action under the pointer. In a
/// turn-based round the original's hover handler (0x557370) runs the action-point check of the action the cursor would start,
/// which stores its cost as the pending one the lamps show: moving to a tile (0x4B7830), using an object (0x4B79A0), picking an
/// item up (0x4B7A20), attacking a critter (0x4B78D0), casting (0x4B7AA0). The viewer's hover actions stand for the original's
/// pointer, object-type and key tests. The move part is the path request's answer over the hero's map (<see cref="PathSteps">ARC-UI-1950</see>: at most 8 steps,
/// 0 for a failed path); the straight-line cells count only where no map exists, capped the same.
/// </summary>
public static class AreaActionPointPreview
{
    /// <summary>
    /// ARC-UI-1950 (VC51 to VC54): the most steps the original's path request (0x41F3C0) returns, so the most the preview's move part
    /// counts for a far target (16 points walking, 8 running). A failed path adds 0 (<see cref="PathSteps"/>).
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
    /// <param name="pathSteps">ARC-UI-1950: the steps the original's path request returns for the action's move (option 0 to the tile for a walk
    /// and a pick-up, option 1 to the cell next to the target for a use and an attack; 0 for a failed path), asked of the map by
    /// <see cref="AreaHeroCombatHost"/>; null counts the straight-line distance instead (no map to ask). Capped at <see cref="PathRequestMaxSteps"/>.</param>
    /// <param name="heroPolymorphed">ARC-RES-2599 (VC63): the hero carries spell flag 0x20000 (polymorphed); the preview then runs no check, as the click
    /// refuses, for a container (use or Alt attack alike), an item to pick up, and the plain use of a wall, portal or scenery (an Alt attack on those stays).</param>
    /// <param name="targetType">The object type under the pointer (2 = container), or -1 when none is known; read only with <paramref name="heroPolymorphed"/>.</param>
    /// <param name="heroHeld">ARC-RES-2599: the hero is stoned (spell flag 0x10000) or stunned or paralysed (critter flags 0x60); the original returns before any check.</param>
    [OriginalFunction(0x557370, OriginalFunctionScope.Partial)]
    public static int? Cost(AreaHoverAction action, int distance, int attackCost, int weaponRange, bool alwaysRun, int? pathSteps = null,
        bool heroPolymorphed = false, int targetType = -1, bool heroHeld = false)
    {
        if (heroHeld) return null;
        if (heroPolymorphed && PolymorphRefuses(action, targetType)) return null;
        ArgumentOutOfRangeException.ThrowIfNegative(distance);
        ArgumentOutOfRangeException.ThrowIfNegative(attackCost);
        // Without the map's answer: the straight-line steps. A walk and a pick-up go to the tile itself; a use and an attack to a cell next
        // to the target, one step less (none when already adjacent or on it). The path request drops the last step (flag 0x1) and then returns
        // at most 8 steps, so a farther target counts as 8 on both counts.
        var tileSteps = Math.Min(distance, PathRequestMaxSteps);
        var adjacentSteps = Math.Min(PathRequestMaxSteps, (int)Math.Min(Math.Max(0L, (long)distance - 1), int.MaxValue));
        if (pathSteps is { } asked)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(asked);
            tileSteps = adjacentSteps = Math.Min(asked, PathRequestMaxSteps);
        }
        return action switch
        {
            AreaHoverAction.Walk => TurnBasedRules.MoveCost(tileSteps, alwaysRun),
            AreaHoverAction.Use or AreaHoverAction.WalkToUse or AreaHoverAction.Loot or AreaHoverAction.WalkToLoot =>
                TurnBasedRules.UseObjectActionCost(distance == 0, adjacentSteps, alwaysRun),
            AreaHoverAction.PickUp or AreaHoverAction.WalkToPickUp => TurnBasedRules.PickUpActionCost(distance == 0, tileSteps, alwaysRun),
            AreaHoverAction.Attack or AreaHoverAction.WalkToAttack =>
                TurnBasedRules.AttackActionCost(attackCost, weaponRange <= 1, distance, adjacentSteps, alwaysRun),
            // The spell cursor's check (0x4B7AA0) runs for whatever is under it, whether the spell's area passes it or not.
            AreaHoverAction.Cast or AreaHoverAction.CastNoTarget => TurnBasedRules.CastSpellCost,
            _ => null,
        };
    }

    /// <summary>ARC-RES-2599: the hover actions the preview function leaves unchecked for a polymorphed hero (spell flag 0x20000 tested per target type).</summary>
    private static bool PolymorphRefuses(AreaHoverAction action, int targetType) => action switch
    {
        AreaHoverAction.PickUp or AreaHoverAction.WalkToPickUp => true,
        AreaHoverAction.Use or AreaHoverAction.WalkToUse => true,
        AreaHoverAction.Attack or AreaHoverAction.WalkToAttack or AreaHoverAction.Loot or AreaHoverAction.WalkToLoot => targetType == ContainerType,
        _ => false,
    };

    private const int ContainerType = 2;

    /// <summary>
    /// ARC-UI-1950 (VC51 to VC54): the steps the original's path request returns for the preview's move (the request is the planner's, `OriginalPathRequest`): option 0 (<paramref name="approach"/>
    /// false) to the tile itself, option 1 (true: the goal's gate skipped, one step short of it) to the cell next to the target; at most
    /// <see cref="PathRequestMaxSteps"/>, and 0 for a failed path (a blocked destination, no route within the walk's budget, a target the request cannot reach).
    /// </summary>
    public static int PathSteps(IRouteStepSource source, CellCoord from, CellCoord goal, bool approach)
    {
        ArgumentNullException.ThrowIfNull(source);
        var plan = approach
            ? RoutePlanner.PlanApproach(source, from, goal)
            : RoutePlanner.Plan(source, from, goal, new RouteLimits().WithBudget(RouteLimits.WalkBudget(from, goal)));
        return plan.Outcome == RouteOutcome.Found ? Math.Min(plan.Steps.Count, PathRequestMaxSteps) : 0;
    }
}
