using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;

namespace Arcanum.World;

/// <summary>
/// ARC-COMBAT-1944 (VC62): out of combat mode, a press on a living NPC whose first run (in Steamwoven the main run, <see cref="CombatAnomalyProfile.OverlayHidesRun"/>) is an attack aimed at the hero or, through the leader chain, a follower puts the hero into combat mode before the click resolves (0x54ED30, before the
/// type switch of its click decision). The viewer and the headless quest kit call the same test; the hero's own refusals (stoned, stunned, dead) are part of the click rules' answer (<see cref="HeroClickRules.Decide"/>).
/// </summary>
public static class AreaHeroAttackerClick
{
    /// <summary>What the NPC does is an attack on the hero, or a creature whose chain of PC leaders ends at the hero (the goal table's first-run-attacks test).</summary>
    public static bool AttacksHero(GameSessionOwner session, string npc)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.QueryGoals().FirstRunAttacks(npc, AreaHeroRunsHost.Hero, session.Rules.Combat.OverlayHidesRun, id =>
        {
            try { return session.QueryPcLeader(id); }
            catch (ArgumentException) { return null; } // an id that is no session entity has no leader
        }) is not null;
    }

    /// <summary>Whether a press on the NPC <paramref name="npc"/> enters combat mode. <paramref name="heroActing"/> is the hero's ability to act.</summary>
    public static bool EntersCombatMode(GameSessionOwner session, bool heroActing, string npc, bool targetDead, bool alt, bool shift) =>
        HeroClickRules.Decide(new HeroClickFacts(heroActing, false, false, false, false, HeroClickTarget.Critter, TargetDead: targetDead,
            TargetAttacksHero: AttacksHero(session, npc), Alt: alt, Shift: shift)).EntersCombatMode;
}
