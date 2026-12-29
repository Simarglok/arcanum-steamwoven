using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

/// <summary>
/// What a player is told of an attempt before it is made: its chance, or why it cannot be made (<see cref="Cannot"/>, then without a chance). <see cref="Noticed"/> is the chance that the victim of a picked pocket or
/// a planted thing notices it.
/// </summary>
public sealed record SessionActionChance(ActionChance? Chance, GameSessionFailure Cannot = GameSessionFailure.None)
{
    public ActionChance? Noticed { get; init; }
}

/// <summary>
/// What a repair with the skill will do, which always succeeds: the damage it takes away, the hit points the thing loses for good, and whether an armed fate point is used (it takes away all damage).
/// <see cref="Cannot"/> says why it cannot be made; <see cref="Status"/> tells a thing that needs none.
/// </summary>
public sealed record SessionRepairForecast(GameSessionFailure Cannot, ItemRepairStatus? Status = null, int Mends = 0, int Loses = 0, bool TakesFate = false);

/// <summary>The check an attempt would make now, or why it is refused.</summary>
internal readonly record struct SessionAttemptCheck(GameSessionFailure Failure, SkillCheckRequest? Request = null);

/// <summary>The strike a blow or a throw would make now, or why it is refused.</summary>
internal readonly record struct SessionAttemptStrike(GameSessionFailure Failure, AttackRequest? Request = null);

/// <summary>The requests of the attempts, each built by the same code the attempt itself uses. None draws, spends or writes anything.</summary>
internal interface IActionChancePort
{
    SessionAttemptCheck PickLock(SessionNpcSkillUser? user, SessionPickLockTarget target, SessionLockpick? lockpick);
    /// <summary>Null when the party knows of no trap there.</summary>
    SessionAttemptCheck? DisarmTrap(SessionNpcSkillUser? user, SessionTrapped trapped, SessionTrapBaseline baseline, int trapDifficulty, int light);
    SessionAttemptCheck PickPocket(SessionPickPocketVictim victim, PickPocketDirection direction, string item);
    SessionAttemptCheck Heal(SessionLifeTarget target, SessionHealingItem item);
    SessionAttemptCheck Stake(int merchantLevel);
    SessionAttemptStrike Blow(SessionAttack attack);
    /// <summary>Null for a throw at a thing, which always hits.</summary>
    SessionAttemptStrike? Throw(SessionHeroThrow request);
    SessionRepairForecast Repair(string entity, ItemCondition baseline);
    /// <summary>The number of the original's combat panel.</summary>
    AttackChance? PanelChance(SessionAttack attack);
}

/// <summary>
/// The one place that answers how likely an action is, before it is made (docs/ui/console-interface/game-plan.md, "Chances"). Each answer is counted by running the rule of the attempt over all its rolls
/// (<see cref="ActionChanceRules"/>) on the request the attempt would make. Nothing is drawn, spent or revised, and the saved roll of a stake is not read. Null: there is nothing to tell, which is always so under the
/// Original rules (<see cref="InterfaceRuleProfile.ActionChancesHidden"/>) except for a blow, whose number the original's combat panel shows. A user of null is the hero; a companion is asked with the lockpicks he himself uses.
/// </summary>
public sealed class ActionChances
{
    private readonly SessionCore _core;
    private readonly IActionChancePort _session;

    internal ActionChances(SessionCore core, IActionChancePort session) => (_core, _session) = (core, session);

    public SessionActionChance? PickLock(SessionNpcSkillUser? user, SessionPickLockTarget target, SessionLockpick? lockpick)
    {
        ArgumentNullException.ThrowIfNull(target);
        return Hidden() ? null : Of(_session.PickLock(user, target, lockpick), ActionChanceRules.OfCheck);
    }

    /// <summary>The chance to disarm a trap; null also when the party has not found one there.</summary>
    public SessionActionChance? DisarmTrap(SessionNpcSkillUser? user, SessionTrapped trapped, SessionTrapBaseline baseline, int trapDifficulty = 0, int light = SessionPickLockTarget.FullLight) =>
        Hidden() || _session.DisarmTrap(user, trapped, baseline, trapDifficulty, light) is not { } attempt ? null : Of(attempt, ActionChanceRules.OfDisarm);

    /// <summary>The chance to take a thing out of a pocket or to plant one, and to be noticed at it. <paramref name="open"/>: the hero sees into the pocket; before that nothing is told.</summary>
    public SessionActionChance? PickPocket(SessionPickPocketVictim victim, PickPocketDirection direction, string item, bool open)
    {
        ArgumentNullException.ThrowIfNull(victim);
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (Hidden() || !open) return null;
        var (failure, request) = _session.PickPocket(victim, direction, item);
        if (request is null) return new(null, failure);
        var (success, noticed) = ActionChanceRules.OfPocket(request, direction, victim.Perception, CountedTwice);
        return new(success) { Noticed = noticed };
    }

    public SessionActionChance? Heal(SessionLifeTarget target, SessionHealingItem item)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(item);
        return Hidden() ? null : Of(_session.Heal(target, item), ActionChanceRules.OfCheck);
    }

    /// <summary>The chance to win a stake against a merchant of this Gambling level. The roll that will decide the next stake exists already; it is neither read nor hinted at.</summary>
    public SessionActionChance? Stake(int merchantLevel) => Hidden() ? null : Of(_session.Stake(merchantLevel), ActionChanceRules.OfCheck);

    /// <summary>The chance of the wielded weapon against a creature, with the aimed part; under the Original rules the number of its combat panel, which counts no aim.</summary>
    public SessionActionChance? Blow(SessionAttack attack)
    {
        ArgumentNullException.ThrowIfNull(attack);
        if (Hidden()) return _session.PanelChance(attack) is { } panel ? new(new(ActionChanceWord.Percent, panel.Percent)) : null;
        return Of(_session.Blow(attack));
    }

    /// <summary>The chance of a throw at a creature or a place; null for a thing, which is always hit.</summary>
    public SessionActionChance? Throw(SessionHeroThrow request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Facts);
        return Hidden() || _session.Throw(request) is not { } attempt ? null : Of(attempt);
    }

    public SessionRepairForecast? Repair(string entity, ItemCondition baseline) => Hidden() ? null : _session.Repair(entity, baseline);

    private bool CountedTwice => _core.Rules.Combat.InvocationModifierCountedTwice;

    private bool Hidden()
    {
        _core.ThrowIfDisposed();
        return _core.Rules.Interface.ActionChancesHidden;
    }

    private SessionActionChance Of(SessionAttemptCheck attempt, Func<SkillCheckRequest, bool, ActionChance> count) =>
        attempt.Request is { } request ? new(count(request, CountedTwice)) : new(null, attempt.Failure);

    private static SessionActionChance? Of(SessionAttemptStrike attempt)
    {
        if (attempt.Request is not { } request) return new(null, attempt.Failure);
        try { return ActionChanceRules.OfStrike(request) is { } chance ? new(chance) : null; }
        catch (ArgumentException) { return new(null, GameSessionFailure.InvalidAttack); }
    }
}
