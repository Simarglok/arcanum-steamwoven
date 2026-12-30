using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Goals;

namespace Arcanum.Simulation.Ai;

/// <summary>How the attack starter ended for the hero (<see cref="HeroAttackBackRules.Start"/>).</summary>
public enum HeroAttackStart
{
    /// <summary>The start gate (0x4348E0) refused: nothing happened.</summary>
    GateRefused,
    /// <summary>Refused behind the gate: the critters on the hero's tile were asked to step apart.</summary>
    Refused,
    /// <summary>A critter sharing the hero's tile was asked to step aside: no attack.</summary>
    TileSharer,
    /// <summary>The attack run started.</summary>
    Started,
}

/// <summary>
/// ARC-COMBAT-3609 (the PC victim's response 0x4A9AD0, ledger ATB1–ATB6): whether an attacked hero attacks back, once the dialog has ended and the hero is in combat mode. The attack itself (goal 18, not
/// aimed) goes through <see cref="Start"/>, the order of the attack starter 0x434B00.
/// </summary>
public static class HeroAttackBackRules
{
    /// <summary>
    /// ATB3–ATB4: no turn-based round and the "auto attack" option on (0x4B8230), and the hero's goals allow it: it has no main run (0x423300), or its first run (in Steamwoven the main run, <see cref="CombatAnomalyProfile.OverlayHidesRun"/>) is idle (0x423470,
    /// <see cref="GoalRunTable.IsIdle"/>; <paramref name="artAnimationIsIdle"/>: the hero's art is in animation 0). The original also refuses while a first run attacks (goal 19 or an alias), which no
    /// hero that passed the goal test can hold, so nothing here reads it.
    /// </summary>
    public static bool AttacksBack(CombatAnomalyProfile profile, GoalRunTable goals, bool artAnimationIsIdle, bool autoAttackOption, bool inRound) =>
        CritterAttacksBack(profile, goals, AiSchedulerRules.Pc, artAnimationIsIdle, autoAttackOption, inRound);

    /// <summary>
    /// ATB20, ATB24 (ARC-COMBAT-3861): the art test the idle test is given. Animation 0 is idle. In the original nothing else is, so a critter attacked while the timed random fidget plays animation 23
    /// on it under a Wine run (<see cref="TimedFidgetRules"/>) keeps that art in combat mode and is refused its response (<see cref="CombatAnomalyProfile.WineFidgetRefusesAttackBack"/>);
    /// in Steamwoven animation 23 under a run that is the fidget (goal 2) counts as idle too. The stun goal (57) is not idle in either setting.
    /// </summary>
    public static bool ArtCountsAsIdle(CombatAnomalyProfile profile, GoalRunTable goals, string owner, int artAnimation)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(owner);
        if (artAnimation == TimedFidgetRules.StandAnimation) return true;
        return !profile.WineFidgetRefusesAttackBack && artAnimation == AiExecutorRules.StunAnimation && goals.ReadRunOf(owner, profile.OverlayHidesRun) is { Bottom.Goal: GoalType.Fidget };
    }

    /// <summary>ARC-COMBAT-3848: the same tests (type-neutral, BR9) for any critter <paramref name="owner"/> whose boomerang is back.</summary>
    [OriginalFunction(0x4A9AD0, OriginalFunctionScope.Partial)]
    public static bool CritterAttacksBack(CombatAnomalyProfile profile, GoalRunTable goals, string owner, bool artAnimationIsIdle, bool autoAttackOption, bool inRound)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(goals);
        ArgumentNullException.ThrowIfNull(owner);
        return !inRound && autoAttackOption && (goals.MainRunOf(owner) is null || goals.IsIdle(owner, artAnimationIsIdle, profile.OverlayHidesRun));
    }

    /// <summary>
    /// ARC-COMBAT-3862 (0x434B00, ledger ATB5, TA2, EQ3): whether the attack starter takes its default-throw branch: the weapon "default throws" (<paramref name="weaponDefaultThrows"/>) and the remove
    /// check (0x466DA0) lets the wielded item go. The branch answers what the throw starter answers, so a throw that does not start leaves no attack behind; only a starter that does not take the branch goes
    /// on to the attack goal (<see cref="Start"/>).
    /// </summary>
    public static bool TakesDefaultThrow(bool weaponDefaultThrows, EquipmentItem? wielded) =>
        weaponDefaultThrows && wielded is not null && EquipmentRules.CheckRemove(wielded) == EquipmentRefusal.None;

    /// <summary>
    /// ARC-COMBAT-3667 (0x434B00 with the hero as the attacker, ledger ATB9, ATB11, ATB12): the part of the attack starter behind its default-throw branch. A refused start gate
    /// (<paramref name="gate"/> false) returns with nothing else. A hero in Body of Air (<paramref name="bodyOfAir"/>) or with an equal attack goal queued
    /// (<paramref name="equalQueued"/>) is refused and the critters on its tile step apart (0x4364D0). Then the tile-sharer finder (0x436720) with the hero as the source: a
    /// blocker it names is asked to step aside (0x4363E0), no attack starts and no step apart follows; a busy hero, one that holds its fidget run (ATB10), finds none.
    /// Then <paramref name="startRun"/>, the level-3 interrupt and the run start: a refusal steps apart (its interrupt has ended a held fidget).
    /// </summary>
    public static HeroAttackStart Start(IAiPerformWorld world, bool gate, bool bodyOfAir, bool equalQueued, Func<bool> startRun)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(startRun);
        if (!gate) return HeroAttackStart.GateRefused;
        if (!bodyOfAir && !equalQueued)
        {
            if (AiTileSharerRules.AskBlocker(world, AiSchedulerRules.Pc)) return HeroAttackStart.TileSharer;
            if (startRun()) return HeroAttackStart.Started;
        }
        // A run start that was asked has interrupted the hero's runs, its fidget among them; a refusal before it leaves the fidget held.
        AiTileSharerRules.StepApart(world, AiSchedulerRules.Pc);
        return HeroAttackStart.Refused;
    }

    /// <summary>
    /// ATB6: whether the hero lets an attack by its own follower pass without attacking back. In the original nothing but the event's no-fan-out bit stops the response, so an idle hero turns on its own
    /// follower who hit it, by a stray shot or an area spell (<see cref="CombatAnomalyProfile.HeroAttacksBackAtOwnFollowers"/>); Steamwoven never attacks back at an own follower.
    /// </summary>
    public static bool LetsFollowerPass(CombatAnomalyProfile profile, bool attackerIsOwnFollower)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return attackerIsOwnFollower && !profile.HeroAttacksBackAtOwnFollowers;
    }
}
