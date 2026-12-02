using Arcanum.Simulation.Ai;

namespace Arcanum.Session.Tests;

/// <summary>The danger writes the tests need, each through the entry play uses (ARC-DEV-3588).</summary>
internal static class DangerEntries
{
    /// <summary>The attack event's team add: the attacker's team onto the victim's enemy list.</summary>
    internal static SessionDangerResult AttackAddsTeam(this GameSessionOwner owner, GameSessionVersion expected, string victim, SessionCombatant attacker) =>
        owner.ApplyAttackEvent(expected, new() { Attacker = attacker, Victim = victim, Plan = new() { AddsAttackerTeam = true } });

    /// <summary>The attack event's who-hit-me-last write.</summary>
    internal static SessionDangerResult AttackWritesHitBy(this GameSessionOwner owner, GameSessionVersion expected, string victim, SessionCombatant attacker) =>
        owner.ApplyAttackEvent(expected, new() { Attacker = attacker, Victim = victim, Plan = new() { WritesHitBy = true } });

    /// <summary>The follower rule's target lock for the request's entity.</summary>
    internal static SessionDangerResult FollowerLock(this GameSessionOwner owner, GameSessionVersion expected, SessionDangerRequest request) =>
        owner.ApplyFollowerRule(expected, new()
        {
            Outcome = new(request.Entity, FollowerRuleStep.Lock), Leader = SessionCombatant.Hero, Target = request.Target!,
            Setter = request.Facts, Reaction = request.Reaction,
        });
}
