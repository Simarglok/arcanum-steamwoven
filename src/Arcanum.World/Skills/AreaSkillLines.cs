using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Traps;

namespace Arcanum.World;

/// <summary>
/// Which line of the skill messages tells how a repair, an attempt at a lock or the work on a trap ended (<see cref="SkillResultLines"/>), or null when nothing is told: a start that was refused is silent. The skill run
/// 0x4C7160 calls one callback for each after the change, its witnesses and its trap (ledger ARC-UI-6770); the line stands in the message window as a hover text and floats over the one who acted.
/// </summary>
public static class AreaSkillLines
{
    /// <summary>
    /// The hero's own repair. The roll decides nothing: a thing that was worked on is a success, also when a part of the damage stays, and only a repair that restores nothing is a failure. (A master who mends a broken thing
    /// is a success at any amount, but no master's amount is 0.) A smith's repair tells nothing.
    /// </summary>
    [OriginalFunction(0x57AA90, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x57AB10, OriginalFunctionScope.Partial)]
    public static int? Repair(SessionRepairResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Disposition == GameSessionDisposition.Rejected || result.Repair is not { } repair) return null;
        return repair == ItemRepairStatus.NothingToRepair ? SkillResultLines.NothingToRepair : result.Amount > 0 ? SkillResultLines.Success : SkillResultLines.Failure;
    }

    /// <summary>
    /// An attempt at a lock by the hero or by an NPC he leads himself (<paramref name="hero"/> false). On a locked one each end is told, a jam as any failure. On an open one only the hero's success is, which locks it.
    /// </summary>
    [OriginalFunction(0x57AB70, OriginalFunctionScope.Partial)]
    public static int? PickLock(SessionPickLockResult result, bool hero)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Disposition == GameSessionDisposition.Rejected || result.Outcome is not { } outcome) return null;
        return outcome.Result switch
        {
            PickLockResult.Unlocked => SkillResultLines.LockSuccess,
            PickLockResult.Locked => hero ? SkillResultLines.LockSuccess : null,
            PickLockResult.Jammed => SkillResultLines.LockFailure,
            // Only a locked one has witnesses (PL1): without them the lock was open, and a failure there is not told.
            _ => outcome.WitnessesCalled ? SkillResultLines.LockFailure : null,
        };
    }

    /// <summary>The hero's press on a thing without a trap he knows: the failure, unless he may not act now or could not pay for the work, which the original refuses before all else (ledger R6770-4). Nothing is rolled or paid.</summary>
    public static int? NoKnownTrap(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.QueryCombatActionGate(SessionCombatant.Hero, TurnBasedRules.UseSkillCost) == SessionCombatGate.Allowed && session.QueryActionPointCheck(SessionCombatant.Hero, TurnBasedRules.UseSkillCost)
            ? SkillResultLines.TrapFailure : null;
    }

    /// <summary>The work on a trap by the hero or the follower who does it for him: a removed trap is a success, all else a failure, also when no trap is there or none the party knows.</summary>
    [OriginalFunction(0x57AA10, OriginalFunctionScope.Partial)]
    public static int? Disarm(SessionDisarmRoll roll)
    {
        ArgumentNullException.ThrowIfNull(roll);
        if (roll.Disposition == GameSessionDisposition.Rejected) return null;
        return roll.Disarm?.Outcome is TrapDisarm.Removed or TrapDisarm.RemovedWithDevice ? SkillResultLines.TrapSuccess : SkillResultLines.TrapFailure;
    }
}
