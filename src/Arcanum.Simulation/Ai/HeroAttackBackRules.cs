using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;

namespace Arcanum.Simulation.Ai;

/// <summary>
/// ARC-COMBAT-3609 (the PC victim's response 0x4A9AD0, ledger ATB1–ATB6): whether an attacked hero attacks back, once the dialog has ended and the hero is in combat mode. The attack itself (goal 18, not
/// aimed, the start gate of 0x434B00) is the host's.
/// </summary>
public static class HeroAttackBackRules
{
    /// <summary>
    /// ATB3–ATB4: no turn-based round and the "auto attack" option on (0x4B8230), and the hero's goals allow it: it has no main run (0x423300), or its first run is idle (0x423470,
    /// <see cref="GoalRunTable.IsIdle"/>; <paramref name="artAnimationIsIdle"/>: the hero's art is in animation 0). The original also refuses while a first run attacks (goal 19 or an alias), which no
    /// hero that passed the goal test can hold, so nothing here reads it.
    /// </summary>
    [OriginalFunction(0x4A9AD0, OriginalFunctionScope.Partial)]
    public static bool AttacksBack(GoalRunTable goals, bool artAnimationIsIdle, bool autoAttackOption, bool inRound)
    {
        ArgumentNullException.ThrowIfNull(goals);
        const string hero = AiSchedulerRules.Pc;
        return !inRound && autoAttackOption && (goals.MainRunOf(hero) is null || goals.IsIdle(hero, artAnimationIsIdle));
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
