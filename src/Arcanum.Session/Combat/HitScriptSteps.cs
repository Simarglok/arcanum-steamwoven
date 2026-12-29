using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

/// <summary>What the scripts of a hit left of the critter it struck.</summary>
internal enum HitTargetLeft { Standing, Dead, Destroyed }

/// <summary>The scripts around the damage step of a hit: which combat points a resolved attack runs, the armour's critical-hit scripts, and what the hit's scripts left for the damage step to strike.</summary>
internal static class HitScriptSteps
{
    /// <summary>
    /// ARC-SCRIPT-2841 (0x4B3170 → 0x4B6410 → 0x4B3770, ranged without projectile art 0x4B2F60): the combat-point event of a resolved attack, or null when none runs. A hit or critical hit runs when <paramref name="hitLands"/> (a shot that flies asks at its strike instead);
    /// a critical miss turned on the attacker runs for its self-hit when <paramref name="atOnce"/>: the original's self-hit has a hit step only where the attack is resolved at once (a swing, a shot with no projectile art); a projectile that flies, a throw included,
    /// ends at once on the attacker's own tile and runs no hit step at all (ARC-SCRIPT-2841 exe read), so those callers pass false. The event's <see cref="SessionHitScriptEvent.Critical"/> is the self-hit's critical flag (point 34).
    /// ARC-SCRIPT-4204: a miss (a dodge included) of a weapon item runs the miss event when <paramref name="atOnce"/> too; a flying shot's miss runs at its range end (<see cref="SessionShotEndScripts"/>). A refusal and a miss with no weapon item run nothing.
    /// </summary>
    public static SessionHitScriptEvent? HitScriptEventOf(AttackResolution resolution, bool hitLands, bool atOnce, SessionHitScriptEvent hit)
    {
        if (resolution.Refusal != AttackRefusal.None) return null;
        return resolution.Outcome switch
        {
            AttackOutcome.Hit or AttackOutcome.CriticalHit when hitLands => hit with { Critical = resolution.Outcome == AttackOutcome.CriticalHit },
            AttackOutcome.CriticalMiss when atOnce && resolution.Damage is { Recipient: DamageRecipient.Attacker } => hit with { Critical = resolution.CriticalSelfHit, SelfHit = true },
            AttackOutcome.Miss when atOnce && hit.Weapon is not null => hit with { Miss = true },
            _ => null,
        };
    }

    /// <summary>
    /// ARC-SCRIPT-2828 (0x4B4390, the loop at 0x4B47F8, GT201): tells <paramref name="scripts"/> of the armour a critical damage step reaches, right after the victim's taking-damage script let the damage go on. The step is critical when
    /// the damage is a critical hit's on the target or a critical self-hit's on the attacker (context flag 4); it runs for a living victim only (hit points above 0 before the damage: the original returns for a dead critter before the loop) and
    /// whatever its worn slots hold (<paramref name="worn"/>, null or empty: nothing). A prevented damage never gets here (the gates before the loop returned).
    /// </summary>
    public static void NotifyArmourCritical(Action<SessionArmourCriticalEvent>? scripts, AttackResolution resolution, IReadOnlyDictionary<EquipmentSlot, SessionWearItem>? worn, LifeStatus? status)
    {
        if (scripts is null || resolution.Damage is not { } damage || worn is not { Count: > 0 } || status is not { HitPoints: > 0 }) return;
        var critical = damage.Recipient == DamageRecipient.Target ? resolution.Outcome == AttackOutcome.CriticalHit : resolution.CriticalSelfHit;
        if (!critical) return;
        scripts(new(damage.Recipient, worn.OrderBy(pair => pair.Key).Select(pair => pair.Value.Entity).ToArray()));
    }

    /// <summary>
    /// What the critter <paramref name="target"/> is when the damage step of <paramref name="resolution"/> begins (0x4B2F60 and 0x4B3770 run the hit's scripts before 0x4B4390, which reads the target again; ledger R6517-2): a dead one leaves the step before
    /// every write and shows its blood, a destroyed one (a script's destroy or transform) takes nothing. Standing for a damage that falls on the attacker.
    /// </summary>
    public static HitTargetLeft TargetLeft(GameSessionOwner session, SessionLifeTarget target, AttackResolution resolution) =>
        resolution.Damage is not { Recipient: DamageRecipient.Target } ? HitTargetLeft.Standing
        : !target.IsHero && session.ScriptDestroyed(target.Entity!) ? HitTargetLeft.Destroyed
        : session.QueryLife(target).View is { Status.IsDead: true } ? HitTargetLeft.Dead : HitTargetLeft.Standing;

    /// <summary>
    /// Whether the damage step asks the taking-damage script (23) of a target the hit's scripts left dead or destroyed (ledger R6517-3): the original does, for its dead and destroyed tests come after the script
    /// (<see cref="CombatAnomalyProfile.GoneTargetAsksDamageScript"/>); Steamwoven asks a standing target only.
    /// </summary>
    public static bool AsksDamageScript(GameSessionOwner session, bool standing) => standing || session.Rules.Combat.GoneTargetAsksDamageScript;
}
