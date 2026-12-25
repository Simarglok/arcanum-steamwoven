using System.Collections.Immutable;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;

namespace Arcanum.Simulation.Ai;

/// <summary>
/// ARC-COMBAT-5524, ARC-COMBAT-5628 (0x42E9B0 with 0x4B8040, GT230): the original's row of tiles of a fast walk, one rule for the hero, an NPC and a follower, and the NPC's jump over it.
/// </summary>
public static partial class AiExecutorRules
{
    /// <summary>The row a jump covered: the tile it ends on, the one before it, the path index after it and whether its last payment passed.</summary>
    private readonly record struct FastRow(CellCoord Before, CellCoord At, int Index, bool Paid);

    // For each tile: points left (the walk node asked for the first tile's), the step's payment (0x430FC0), then the tests of the tile (0x427110), so a refused tile is paid. The row ends at the path's end, at 0 points, at a
    // failed payment, at a refused tile, or where the payment's fatigue knocked the mover out (fixed in both modes: the original's slides on unpaid).
    private static FastRow CoverRow(ImmutableArray<CellCoord> path, int first, CellCoord start, Func<int> points, Func<bool> pay, Func<bool> down, Func<CellCoord, CellCoord, bool, bool> refuses)
    {
        var (before, at, index, paid) = (start, start, first, true);
        while (index < path.Length && (index == first || points() > 0))
        {
            paid = pay();
            if (!paid || down()) break;
            var next = path[index];
            if (refuses(at, next, index == path.Length - 1)) break;
            (before, at) = (at, next);
            index++;
        }
        return new(before, at, index, paid);
    }

    /// <summary>
    /// ARC-COMBAT-5628 (Original): the jump of an NPC or a follower. After it goals 5 and 80 end the whole run, which costs 2 action points at node 10 (0x433270) and the last asked step again at the end step (0x423560,
    /// <see cref="CombatAnomalyProfile.EndStepRechargesPendingCost"/>); goal 61 pays the 2 and goes back to the goal that planned it. The run near (goal 56) walks with goal 5 in the original, so its walk ends as goal 5's does. A failed payment
    /// ends the run at once with neither charge, and the next participant decides with the mover on its old tile. A row of no tile turns nobody (fixed in both modes).
    /// </summary>
    [OriginalFunction(0x42E9B0, OriginalFunctionScope.Partial)]
    private static Transition NpcJump(string owner, GoalFrame goal, CellCoord start, ImmutableArray<GoalFrame>.Builder frames, GoalRunFlags flags, IAiGoalWorld world)
    {
        var count = goal.RunSteps;
        bool Pay()
        {
            if (world.Mover(owner).Fatigue < 1) flags &= ~GoalRunFlags.Running;
            var running = Running(world, owner, flags);
            var cost = TurnBasedRules.StepCost(running, world.Mover(owner).Fatigue);
            var paid = world.RoundActor == owner && world.ActionPoints(owner) >= cost;
            Consume(world, owner, cost);
            if (paid && running) count = world.CountRunStep(owner, count, replan: true);
            return paid;
        }
        var flight = (flags & GoalRunFlags.Flight) != 0;
        var row = CoverRow(goal.Path, goal.PathIndex, start, () => world.ActionPoints(owner), Pay, () => world.Mover(owner).CannotTurn,
            (at, next, last) => flight && !world.JumpStepOpen(owner, at, next) || last && world.LivingCritterAt(owner, next) || world.SpotsTrap(owner, next));
        if (!row.Paid) world.NextTurnDecides();
        if (row.At != start) world.JumpTo(owner, row.Before, row.At);
        if (!row.Paid) return new(Move.Kill, Reason: AiExecutorReason.Unpaid);
        if (world.Mover(owner).CannotTurn) return new(Move.Kill, Reason: AiExecutorReason.StepBlocked);
        ChargeSmall(world, owner);
        var plansAgain = goal.Goal == GoalType.MeleeApproach && (frames.Count < 2 || frames[^2].Goal != GoalType.RunNear);
        if (!plansAgain) return End(AiExecutorReason.StepBlocked);
        // The charge may have passed the turn: the goal that plans again waits for the next pass, which sees it.
        if (frames.Count > 1) frames[^2] = frames[^2] with { RunSteps = count };
        return new(Move.Pop, Delay: 1, Reason: AiExecutorReason.StepBlocked, Flags: flags);
    }
}
