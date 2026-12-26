using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

/// <summary>What the hero's response attack did.</summary>
public enum AreaHeroAttackBackKind
{
    /// <summary>A "default throws" weapon that may not throw now (Body of Air, the cursor holding another item): nothing started.</summary>
    Nothing,
    /// <summary>The default throw took the response: it started, or said why not.</summary>
    Threw,
    /// <summary>The default throw took the response and had nothing to start; no attack goal either.</summary>
    ThrowNotStarted,
    /// <summary>The attack starter was asked; <see cref="AreaHeroAttackBack.Start"/> tells what it did.</summary>
    Attack,
}

public sealed record AreaHeroAttackBack(AreaHeroAttackBackKind Kind, HeroAttackStart? Start = null)
{
    /// <summary>
    /// The response's attack (0x4A9AD0 → 0x434AE0 → 0x434B00) of an attacked hero and, ARC-COMBAT-3666, of a hero whose boomerang is back (ARC-DEV-4774: the viewer's and the headless tests' one decision). The starter's
    /// default-throw branch comes before its gate (ATB5), and once taken the starter never goes on to the attack (ARC-COMBAT-3862); behind it the start goes through
    /// <see cref="HeroAttackBackRules.Start"/>: a refused start asks the critters on the hero's tile to step apart (0x4364D0) and a tile sharer the finder names to step aside (0x4363E0).
    /// <paramref name="throwStart"/> makes the default throw; <paramref name="startGoal"/> the attack goal on <paramref name="target"/> (false when the goal table refused it).
    /// </summary>
    public static AreaHeroAttackBack Respond(AreaAiHost ai, AreaHeroRunsHost runs, string target, bool bodyOfAir, bool takesDefaultThrow, bool cursorBusy, Func<bool> throwStart, Func<bool> startGoal)
    {
        ArgumentNullException.ThrowIfNull(ai);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(throwStart);
        ArgumentNullException.ThrowIfNull(startGoal);
        if (takesDefaultThrow)
            return bodyOfAir || cursorBusy ? new(AreaHeroAttackBackKind.Nothing) : new(throwStart() ? AreaHeroAttackBackKind.Threw : AreaHeroAttackBackKind.ThrowNotStarted);
        var equal = runs.StartContext(HeroClickGoal.Attack, target).EqualGoalQueued;
        return new(AreaHeroAttackBackKind.Attack, ai.HeroStartsAttack(runs.MayTalk, bodyOfAir, equal, startGoal));
    }
}
