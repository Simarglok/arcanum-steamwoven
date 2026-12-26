using Arcanum.Session;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

/// <summary>ARC-DEV-4422: the facts an object click hands the click rules for a thing to take or loot and for a dialog NPC, composed once for the viewer's click and the quest kit's.</summary>
public static class AreaHeroClickFacts
{
    /// <summary>A thing to pick up or loot: an item, a container (a chest, a junk pile) or a dead creature. A body with the spoken-with-dead spell flag goes on to the talk, not the loot (ARC-DEV-304, GT115).</summary>
    public static HeroClickFacts Inventory(bool acting, bool combatMode, AreaInventoryTarget? target, Func<string, bool> spokenWithDead, bool alt, bool shift)
    {
        var dead = target?.Kind == AreaInventoryTargetKind.DeadNpc;
        return new(acting, false, false, false, combatMode, AreaInventoryApproach.ClickTarget(target?.Kind), TargetDead: dead,
            TargetTalksDead: dead && target is { } body && spokenWithDead(body.Entity), Alt: alt, Shift: shift);
    }

    /// <summary>A dialog NPC: a dead one is present only through the spoken-with-dead flag, so the click on it goes on to the talk (ARC-DEV-304, GT115); a silent one is no speaker.</summary>
    public static HeroClickFacts Speaker(bool acting, bool combatMode, bool present, bool dead, bool alt, bool shift)
    {
        var talksDead = present && dead;
        return new(acting, false, false, false, combatMode, present ? HeroClickTarget.Critter : HeroClickTarget.Other, TargetDead: talksDead, TargetTalksDead: talksDead, Alt: alt, Shift: shift);
    }

    /// <summary>ARC-DEV-181: the attack the hero decided on (a creature, or with Alt an object or, ARC-COMBAT-1941, a wall) is an attack for the click rules, in combat mode.</summary>
    public static HeroClickFacts Attack(bool acting, AreaHeroAttackGoal? goal, bool alt, bool shift) =>
        new(acting, false, false, false, true, goal is { Wall: true } ? HeroClickTarget.Wall : goal is { Object: not null } ? HeroClickTarget.Scenery : HeroClickTarget.Critter, Alt: alt, Shift: shift);

    /// <summary>Whether the object carries the spoken-with-dead spell flag (<c>OSF_SPOKEN_WITH_DEAD</c>): the session's writes over the data's own spell flags.</summary>
    public static bool SpokenWithDead(GameSessionOwner session, AreaCombatHost? combat, string entity) =>
        (session.QueryObjectFlags(entity).Spell(unchecked((int)(combat?.Fields(entity)?.Object.SpellFlags ?? 0))) & SessionSpellCaster.SpokenWithDeadSpellFlag) != 0;
}
