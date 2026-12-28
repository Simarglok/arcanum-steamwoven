using Arcanum.Simulation.Party;
using Arcanum.Simulation.Reaction;

namespace Arcanum.Session;

/// <summary>
/// What the host reads of a raised NPC for its return to its leader (ledger R6500-1): the reaction facts toward the hero (null where they do not read), the hero-side follow facts of one the hero leads
/// (<see cref="PartyConsentFacts.Reaction"/> is replaced by the session's reading after the lift) and the facts of an NPC leader. A side the host cannot read is null.
/// </summary>
public sealed record RaisedFollowerFacts((ReactionNpcFacts Npc, ReactionPcFacts Pc)? Reaction, PartyConsentFacts? Hero, NpcLeaderUnwaitFacts? NpcLeader);

/// <summary>What the return of a raised NPC asks of the session.</summary>
internal interface IRaisedFollowerPort
{
    /// <summary>The NPC's facts with the session's enemy list.</summary>
    ReactionNpcFacts Listed(string entity, ReactionNpcFacts npc);
    /// <summary>Whether the hero stands at the top of the NPC's chain of leaders.</summary>
    bool PcLeads(string entity);
    /// <summary>The unforced follow check with the follower limit, the NPC itself and the dead not counted: under the hero, and under its NPC leader.</summary>
    FollowConsent Asks(string entity, PartyConsentFacts hero);
    FollowConsent Asks(string entity, string leader, NpcLeaderUnwaitFacts facts);
    /// <summary>The unforced join under the leader it has, and the loss of that leader. The caller counts the change.</summary>
    void JoinHeroAgain(string entity);
    void JoinNpcLeaderAgain(string entity);
    void LoseHero(string entity);
    void LoseNpcLeader(string entity);
}

/// <summary>
/// The end of a raise for an NPC (0x4B58C0, ledger R6500-1): a player character's healing lifts a reaction of 1 to 69 to 70, then an NPC with a leader joins it again unforced, by the follow check with the follower limit.
/// Accepted it is the last of the leader's array, neither forced, jilted nor waiting; refused it has no leader. The original does it before it heals the hit points, which the check does not read.
/// </summary>
public sealed class RaisedFollowers
{
    private const int HealedReaction = 70;

    private readonly SessionCore _core;
    private readonly PartyDomain _party;
    private readonly ReactionDomain _reactions;
    private readonly int _maxReactions;
    private readonly IRaisedFollowerPort _session;
    private Func<string, RaisedFollowerFacts?>? _facts;
    private Action<string, FollowConsent>? _refused;

    internal RaisedFollowers(SessionCore core, PartyDomain party, ReactionDomain reactions, int maxReactions, IRaisedFollowerPort session) =>
        (_core, _party, _reactions, _maxReactions, _session) = (core, party, reactions, maxReactions, session);

    /// <summary>
    /// The host's side. <paramref name="facts"/> is asked once per raise and must not write the session; none bound, a throw or null: the NPC keeps its leader and its place as they were.
    /// <paramref name="refused"/> is told, after the change, which follower of the hero did not pass and why; whether anything is said is the host's matter (<see cref="CompanionOrderRuleProfile.RaisedRefusalIsSilent"/>).
    /// </summary>
    public void Bind(Func<string, RaisedFollowerFacts?>? facts, Action<string, FollowConsent>? refused) => (_facts, _refused) = (facts, refused);

    internal void Return(string entity, bool healedByHero)
    {
        RaisedFollowerFacts? facts = null;
        try { facts = _facts?.Invoke(entity); }
        catch (Exception error) when (SessionHostErrors.Caught(error, nameof(RaisedFollowers))) { }
        if (facts is null || _core.Revision == long.MaxValue) return;
        var changed = false;
        int? reaction = null;
        if (facts.Reaction is { } sides && ReactionRules.IsValid(sides.Npc) && ReactionRules.IsValid(sides.Pc))
        {
            var npc = _session.Listed(entity, sides.Npc);
            changed = healedByHero && Lift(entity, npc, sides.Pc);
            reaction = ReactionRules.Effective(_reactions.Get(entity).Stored(npc.BaseReaction), npc, sides.Pc);
        }
        FollowConsent? asked = null;
        var ledByHero = _party.Get(entity).LedByPc;
        if (ledByHero)
        {
            if (facts.Hero is { } hero && Enum.IsDefined(hero.PcPersuasion)) asked = _session.Asks(entity, hero with { Reaction = reaction ?? hero.Reaction, OtherLeaderCharisma = null });
        }
        else if (_party.NpcLed.TryGetValue(entity, out var link) && facts.NpcLeader is { } side && Enum.IsDefined(side.LeaderPersuasion)) asked = _session.Asks(entity, link.Leader, side);
        switch (asked == FollowConsent.Accepted, ledByHero)
        {
            case (true, true): _session.JoinHeroAgain(entity); break;
            case (true, false): _session.JoinNpcLeaderAgain(entity); break;
            case (false, true) when asked is not null: _session.LoseHero(entity); break;
            case (false, false) when asked is not null: _session.LoseNpcLeader(entity); break;
        }
        if (changed || asked is not null) _core.Revise();
        if (!ledByHero || asked is not { } reason || reason == FollowConsent.Accepted) return;
        try { _refused?.Invoke(entity, reason); }
        catch (Exception error) when (SessionHostErrors.CaughtAny(error, nameof(RaisedFollowers))) { }
    }

    // The lift (0x4C0CC0, 0x4C0DE0): from an effective reaction of 1 to 69 by what is missing to 70. True when a value was written.
    private bool Lift(string entity, ReactionNpcFacts npc, ReactionPcFacts pc)
    {
        var record = _reactions.Get(entity);
        var stored = record.Stored(npc.BaseReaction);
        var effective = ReactionRules.Effective(stored, npc, pc);
        if (effective is <= 0 or >= HealedReaction) return false;
        var failure = GameSessionOwner.PlanReaction(record, stored, HealedReaction - effective, npc, pc, _party.Get(entity).LedByPc, _session.PcLeads(entity), out var adjustment, out var lifted);
        if (failure != GameSessionFailure.None || !adjustment.Applies || lifted == record) return false;
        if (!_reactions.Records.ContainsKey(entity) && _reactions.Records.Count >= _maxReactions) return false;
        _reactions.Remember(lifted);
        return true;
    }
}
