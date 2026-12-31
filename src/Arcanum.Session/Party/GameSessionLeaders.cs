using Arcanum.Simulation;
using Arcanum.Simulation.Party;

namespace Arcanum.Session;

/// <summary>
/// ARC-WORLD-1840 (#1322, owner decision 2026-11-13: an NPC leads followers as in the original). In the original every critter has a leader handle (field 0x119, read by 0x45DE00) and a follower
/// array (field 0xF1); the join (0x45DE90) and the leave (0x45DFC0, the removal 0x45E040) work under any leader, and the chain query 0x45DDA0 walks the leaders up to a player character. The session
/// keeps the hero's party as it was (<see cref="SessionCompanion"/>, the hero's array) and beside it the followers of leaders that are not the hero (<see cref="SessionNpcFollower"/>); a critter has
/// one leader, so a join under one leader first leaves the other, the hero included.
/// </summary>
public sealed partial class GameSessionOwner : IRaisedFollowerPort
{
    /// <summary>ARC-WORLD-1840: the bound of followers of NPC leaders the session holds (the summons of NPC casters and the scripts' NPC groups; the census counts a few dozen at most).</summary>
    public const int MaxNpcFollowers = 256;

    /// <summary>How often the hero's party or an NPC's followers changed in this session object: the same number twice says that no join, leave or change of standing lies between. Not saved.</summary>
    public long PartyRevision { get { ThrowIfDisposed(); return _party.Revision; } }

    /// <summary>
    /// The leader of <paramref name="critter"/> (0x45DE00): the hero (<see cref="SessionEventKinds.PlayerEntity"/>) for an NPC the hero leads (following or waiting), the NPC leader of a follower
    /// of an NPC, else null; the hero has none. An invalid id throws.
    /// </summary>
    [OriginalFunction(0x45DE00, OriginalFunctionScope.Full)]
    public string? QueryLeader(string critter)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(critter)) throw new ArgumentException("Invalid entity id.", nameof(critter));
        return LeaderOf(critter);
    }

    /// <summary>
    /// The player character at the top of <paramref name="critter"/>'s chain of leaders (0x45DDA0): the hero when the chain reaches it, else null. Like the original it starts from the leader, so
    /// the hero itself answers null. The session never holds a cycle (a join that would close one is refused), so the walk ends. An invalid id throws.
    /// </summary>
    [OriginalFunction(0x45DDA0, OriginalFunctionScope.Full)]
    public string? QueryPcLeader(string critter)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(critter)) throw new ArgumentException("Invalid entity id.", nameof(critter));
        return PcLeaderOf(critter);
    }

    /// <summary>ARC-WORLD-2130: the NPC-leader link of <paramref name="critter"/> (its leader and the forced bit, field 0x118 bit 0x400), or null when no NPC leads it (the hero's followers are in <see cref="QueryParty"/>). An invalid id throws.</summary>
    public SessionNpcFollower? QueryNpcLink(string critter)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(critter)) throw new ArgumentException("Invalid entity id.", nameof(critter));
        return _party.NpcLed.TryGetValue(critter, out var link) ? link : null;
    }

    /// <summary>The follower array of <paramref name="leader"/> in order (field 0xF1): the hero's party array for the hero, the NPC followers of an NPC leader; empty for a critter that leads no one. An invalid id throws.</summary>
    public IReadOnlyList<string> QueryFollowers(string leader)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(leader)) throw new ArgumentException("Invalid entity id.", nameof(leader));
        return FollowersOf(leader);
    }

    /// <summary>The follower tree of <paramref name="leader"/> as the original's tree walk builds it (ARC-WORLD-2119): its direct followers in array order, then each follower's own tree after them. An invalid id throws.</summary>
    public IReadOnlyList<string> QueryFollowerTree(string leader)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(leader)) throw new ArgumentException("Invalid entity id.", nameof(leader));
        return FollowerTreeOf(leader);
    }

    /// <summary>
    /// The forced join (0x45DE90 with force 1, no follow check) of <paramref name="entity"/> under <paramref name="leader"/>, any critter: the hero's is <see cref="ForceJoinParty"/>. Under an NPC
    /// leader the joiner first leaves the leader it has (0x45DFC0 with force 1: a follower or waiting NPC of the hero leaves the hero's party with the leave's side effects; a follower of another NPC
    /// leaves that array), then it is appended at the end of the leader's array, forced, jilted cleared (the NPC flag 0x20 the join clears), the leader's concealment taken (0x45EE30) and the
    /// leader's Tempus Fugit flag copied (TF3). Already the last follower of that leader is NoChange. The hero follows no one, a critter does not lead itself, and a join that would close a cycle of
    /// leaders (the original's chain query would never end) is <see cref="GameSessionFailure.InvalidCompanion"/>; a full bound is <see cref="GameSessionFailure.BudgetExceeded"/> with nothing changed.
    /// </summary>
    public PartyMutationResult ForceJoinLeader(GameSessionVersion expected, string entity, string leader)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity) || !SessionValidation.Entity(leader) || entity == SessionEventKinds.PlayerEntity) return RejectParty(GameSessionFailure.InvalidCompanion);
        if (leader == SessionEventKinds.PlayerEntity) return ForceJoinParty(expected, entity);
        if (!IsCurrent(expected)) return RejectParty(GameSessionFailure.StaleVersion);
        if (entity == leader || LeadsUpTo(leader, entity)) return RejectParty(GameSessionFailure.InvalidCompanion);
        var linked = _party.NpcLed.TryGetValue(entity, out var current);
        if (linked && current.Leader == leader && current.Forced && FollowersOf(leader).LastOrDefault() == entity)
            return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, new(_identity, _revision));
        if (!linked && _party.NpcLed.Count >= MaxNpcFollowers) return RejectParty(GameSessionFailure.BudgetExceeded);
        var copyTempus = _followerFlags.JoinCopiesTempusFugit(entity, leader);
        if (_followerFlags.JoinOverflows(entity, leader)) return RejectParty(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return RejectParty(GameSessionFailure.RevisionExhausted);
        var hero = _party.Get(entity);
        if (hero.Standing != CompanionStanding.Free) LeaveHero(hero);
        else if (linked) LeaveNpcLeader(entity);
        // The join clears the NPC flag 0x20 (jilted); the WAIT bit it does not touch (CF9), and like the hero's join the session drops the timer of a free NPC that joins with it.
        // ARC-WORLD-2116: the flag on a follower of an NPC means it waits outside the leader's array, so a free NPC that carries it (CF9 keeps it in the original, in the array) joins an NPC without it.
        var record = _party.Get(entity);
        if (record.Jilted || record.WaitFlag) _party.Put(record with { Jilted = false, WaitFlag = false }, false);
        if (hero.WaitBit) CancelWaitTimers(entity);
        _party.PutNpcLed(new(entity, leader, true));
        if (copyTempus) _followerFlags.WriteTempusFugitOnJoin(entity);
        // 0x45EE30 gives the joiner (and its own followers) its leader's concealment (ARC-WORLD-2118): a companion's summon sneaks with the hero, and a leader outside the hero's chain conceals no one.
        TakeLeaderConcealment(entity, leader);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, null, new(_identity, _revision));
    }

    private string? LeaderOf(string critter) =>
        critter == SessionEventKinds.PlayerEntity ? null
        : _party.Get(critter).LedByPc ? SessionEventKinds.PlayerEntity
        : _party.NpcLed.TryGetValue(critter, out var led) ? led.Leader : null;

    private string? PcLeaderOf(string critter)
    {
        var at = critter;
        // Each step climbs one leader; the session holds no cycle, so the chain is at most every NPC-led follower long and then reaches the hero or a critter with no leader.
        for (var step = 0; step <= _party.NpcLed.Count + 1; step++)
        {
            if (LeaderOf(at) is not { } next) return null;
            if (next == SessionEventKinds.PlayerEntity) return next;
            at = next;
        }
        return null;
    }

    // ARC-WORLD-1864: whether the chain of leaders of `critter` reaches the hero (0x45DDA0 not null), the test of the original's "PC leader" sites; LedByPc is the direct test (0x45DE00 names the hero).
    internal bool PcLeads(string critter) => PcLeaderOf(critter) is not null;

    // The follower tree of `leader` as 0x441260 builds it: its direct followers in array order, then each follower's own tree (recursively, in the same order) after them.
    private List<string> FollowerTreeOf(string leader)
    {
        var tree = FollowersOf(leader).ToList();
        foreach (var follower in tree.ToArray()) tree.AddRange(FollowerTreeOf(follower));
        return tree;
    }

    // ARC-WORLD-2116: a follower that waits under its NPC leader (the wait flag on its record) has left the leader's array (0x4AA7A0's forced leave) and kept the leader handle.
    private IReadOnlyList<string> FollowersOf(string leader) =>
        leader == SessionEventKinds.PlayerEntity ? _party.Order.ToArray()
        : _party.NpcFollowersOf(leader) is { } array ? array.Where(entity => !_party.Get(entity).WaitFlag).ToArray() : [];

    // Whether the critter waits under an NPC leader: the wait flag with an NPC leader kept (the hero's waiting NPC is a standing, a leaderless one has no leader).
    private bool WaitsUnderNpcLeader(string entity) => _party.NpcLed.ContainsKey(entity) && _party.Get(entity).WaitFlag;

    // The forced unwait of a follower waiting under an NPC leader (0x4AA8C0 with force 1, then the join 0x45DE90 with force 1): the flag and the timers go, the leader is joined again, appended at the end of
    // its array, forced, jilted cleared, the leader's Tempus Fugit flag copied. The caller has checked the wait and has the revision room.
    private void RejoinNpcLeader(string entity, bool forced = true)
    {
        var led = _party.NpcLed[entity];
        var record = _party.Get(entity);
        _party.Put(record with { WaitFlag = false, Jilted = false }, false);
        CancelWaitTimers(entity);
        _party.RemoveNpcLed(entity);
        _party.PutNpcLed(new(entity, led.Leader, forced));
        _followerFlags.ClearTempusFugit(entity);
        if (_followerFlags.JoinCopiesTempusFugit(entity, led.Leader) && !_followerFlags.JoinOverflows(entity, led.Leader)) _followerFlags.WriteTempusFugitOnJoin(entity);
        // ARC-COMBAT-4112 (ATB37): a join like any other, so the leader's concealment is taken with its 0x45EE30 call.
        TakeLeaderConcealment(entity, led.Leader);
    }

    private PartyMutationResult UnwaitUnderNpcLeader(string entity)
    {
        // The join's Tempus Fugit copy needs room in the written-flags bound: a full bound refuses before anything changes, as every join does (the death's forced unwait alone leaves the copy out).
        if (_followerFlags.JoinOverflows(entity, _party.NpcLed[entity].Leader)) return RejectParty(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return RejectParty(GameSessionFailure.RevisionExhausted);
        RejoinNpcLeader(entity);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, null, new(_identity, _revision));
    }

    /// <summary>
    /// ARC-WORLD-2127: the unforced unwait of a follower waiting under an NPC leader L (see the ledger rows NLD5 and AP3): the follow check with L as the player runs first, a refusal changes nothing (no line,
    /// no reaction change: it keeps waiting); an acceptance clears the WAIT bit, the handle and the timers and the unforced join runs the check again with the handle cleared: a refusal there
    /// leaves the follower with no leader, not waiting and not jilted (<see cref="PartyMutationResult.Consent"/> then carries that refusal, the disposition stays Changed), else it is appended at the end of
    /// L's array, not forced, jilted cleared, L's Tempus Fugit flag copied. L's side comes from the caller (<see cref="NpcLeaderUnwaitFacts"/>: the session holds no NPC's stats); the session owns the reaction
    /// (0 when L is on the follower's enemy list, else the fixed 50 of a leader that is no player character), the forced flag (cleared by the wait's leave), the charisma limit (never ignored) and the
    /// count of L's array without forced entries (the waiting follower is out of the array in both checks). Refused, in order: the entity, the training, the version, a follower not waiting under an NPC leader
    /// (<see cref="GameSessionFailure.NotWaiting"/>), the outer check, the first check (<see cref="GameSessionFailure.ConsentRefused"/>), the written-flags bound for the Tempus Fugit copy, the revision.
    /// ARC-WORLD-2148: <paramref name="outer"/> is the dialog UW's own check (0x415BA0 case 0x15 calls 0x4AD950(NPC, dialog PC, argument) before 0x4AA8C0): the follow check with the HERO as the player, run
    /// unchanged for a speaker an NPC leads. Its facts are the hero-side ones of the dialog host; the session fills in the hero's own values as for every hero check, and sets the other leader to L, whatever the facts name (the dialog host names the same charisma since ARC-WORLD-2135; the direct
    /// leader 0x45DE00 is L, whose charisma <see cref="NpcLeaderUnwaitFacts.LeaderCharisma"/> compares with the hero's: not greater, and the speaker is refused as already in a group, unless the check
    /// exits earlier through the charm step or the hero's Persuasion Master). The speaker is not forced (the wait's leave cleared the bit), the hero's follower limit applies unless
    /// <paramref name="force"/> (the UW argument is not 0, ARC-SCRIPT-5410): then 0x4AA8C0 and the join under L check nothing more and the follower is L's forced one. A refusal changes nothing and is the same <see cref="GameSessionFailure.ConsentRefused"/> (the dialog says the refusal line and does not unwait). Null: no outer check (a caller that is
    /// no dialog).
    /// </summary>
    public PartyMutationResult UnwaitNpcLed(GameSessionVersion expected, string entity, NpcLeaderUnwaitFacts facts, PartyConsentFacts? outer = null, bool force = false)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(facts);
        if (!SessionValidation.Entity(entity)) return RejectParty(GameSessionFailure.InvalidCompanion);
        if (!Enum.IsDefined(facts.LeaderPersuasion)) return RejectParty(GameSessionFailure.InvalidConsentFacts);
        if (!IsCurrent(expected)) return RejectParty(GameSessionFailure.StaleVersion);
        if (!WaitsUnderNpcLeader(entity)) return RejectParty(GameSessionFailure.NotWaiting);
        var leader = _party.NpcLed[entity].Leader;
        if (outer is not null)
        {
            if (!ValidFacts(outer)) return RejectParty(GameSessionFailure.InvalidConsentFacts);
            var hero = Consent(outer with { OtherLeaderCharisma = facts.LeaderCharisma }, false, force);
            if (hero != FollowConsent.Accepted) return RejectParty(GameSessionFailure.ConsentRefused, hero);
        }
        if (force) return UnwaitUnderNpcLeader(entity);
        var first = NpcLeaderConsent(entity, leader, facts, facts.MindControlAccepted);
        if (first != FollowConsent.Accepted) return RejectParty(GameSessionFailure.ConsentRefused, first);
        var second = NpcLeaderConsent(entity, leader, facts, facts.MindControlAcceptedAfterUnlink);
        if (second == FollowConsent.Accepted && _followerFlags.JoinOverflows(entity, leader))
            return RejectParty(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return RejectParty(GameSessionFailure.RevisionExhausted);
        if (second == FollowConsent.Accepted) RejoinNpcLeader(entity, false);
        else
        {
            _party.Put(_party.Get(entity) with { WaitFlag = false }, false);
            CancelWaitTimers(entity);
            _party.RemoveNpcLed(entity);
            // ARC-COMBAT-4118 (ledger ATB38): the join refuses before any leave, so the former waiter's runs go on.
            NoteLeaderCleared(entity);
        }
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, second, new(_identity, _revision));
    }

    // One follow check of the unwait or its join with an NPC leader as the player (the step "another leader" is skipped: the follower's leader is L itself, or none).
    private FollowConsent NpcLeaderConsent(string entity, string leader, NpcLeaderUnwaitFacts facts, bool mindControlAccepted, string? except = null)
    {
        var onEnemyList = _danger.Get(entity).Enemies.Contains(SessionCombatant.Critter(leader));
        var nonForced = _party.NpcFollowersOf(leader) is { } array
            ? array.Count(member => member != except && !NpcDead(member) && !_party.NpcLed[member].Forced && !_party.Get(member).WaitFlag) : 0;
        return FollowConsentRules.Evaluate(new(mindControlAccepted, facts.LeaderPersuasion, 0, facts.LeaderAlignment, facts.LeaderLevel, null, false,
            onEnemyList ? 0 : NpcLeaderFixedReaction, facts.Thresholds, facts.NpcAlignment, facts.NpcLevel, facts.MaxFollowers, nonForced, false));
    }

    /// <summary>ARC-WORLD-2127 (0x4C0D00): the reaction toward a leader that is no player character, when it is not on the follower's enemy list.</summary>
    private const int NpcLeaderFixedReaction = 50;

    // Whether `critter`'s chain of leaders reaches `ancestor` (a join of `ancestor` under `critter` would close a cycle).
    private bool LeadsUpTo(string critter, string ancestor)
    {
        var at = critter;
        for (var step = 0; step <= _party.NpcLed.Count + 1; step++)
        {
            if (LeaderOf(at) is not { } next) return false;
            if (next == ancestor) return true;
            at = next;
        }
        return false;
    }

    // The leave half of a join under another leader for a critter the hero leads (0x45DFC0 with force 1, the forced unwait 0x4AA8C0 first): the record goes free (forced and the WAIT bit cleared),
    // its concealment ends, the hero's no-attack order goes with it, the Tempus Fugit flag is cleared and a waiting NPC's wait timer is removed (OL25). The caller's revision covers the writes.
    private void LeaveHero(SessionCompanion current)
    {
        _party.Put(current with { Standing = CompanionStanding.Free, Forced = false, WaitFlag = false }, false);
        LeaveConcealment(current.Entity);
        ClearNoAttackOnLeave(current.Entity);
        _followerFlags.Leave(current.Entity, SessionSpellCaster.Hero);
        if (current.WaitBit) CancelWaitTimers(current.Entity);
    }

    // The leave of a follower of an NPC (0x45DFC0 → the forced unwait 0x4AA8C0 → 0x45E040): the WAIT bit cleared and its timer removed, out of the leader's array (the gap closed), the forced bit
    // with the record, the Tempus Fugit flag cleared (0x459EA0) and the concealment ended (0x45EE30 with 0). The caller's revision covers the writes.
    private void LeaveNpcLeader(string entity)
    {
        var record = _party.Get(entity);
        if (record.WaitFlag)
        {
            _party.Put(record with { WaitFlag = false }, false);
            CancelWaitTimers(entity);
        }
        LeaveConcealment(entity);
        LeaveFlagsOfLeader(entity);
        _party.RemoveNpcLed(entity);
    }

    // The flags of a leave (0x459EA0) for one that still names its leader. A death (0x45DA20 → 0x45DFC0 with force 1) writes no more than these here: the dead one keeps its place in the party order, and the readers leave it out.
    private void LeaveFlagsOfLeader(string entity)
    {
        if (LeaderOf(entity) is { } leader) _followerFlags.Leave(entity, leader);
    }

    private void MendFamiliarsOfRestore() => _followerFlags.MendFamiliars(_inventory.Objects.Created, FollowersOf, NpcDead);

    // The forced leave of a follower of an NPC (LeaveParty for a critter the hero does not lead): NoChange without an NPC leader; an unforced leave is refused under an extraordinary-charisma leader
    // or a mind-controlled follower, as the hero's (the caller supplies both for an NPC leader).
    private GameSessionMutationResult LeaveNpcLeader(string entity, PartyLeave leave)
    {
        if (!_party.NpcLed.ContainsKey(entity)) return NoChange();
        if (!leave.Force && !FollowConsentRules.MayLeaveUnforced(leave.LeaderCharisma, leave.MindControlled)) return Reject(GameSessionFailure.LeaveRefused);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        // ARC-WORLD-2130 (0x4AC380 after a leave that went through): the JILTED bit goes with the record the leave leaves behind.
        if (leave.Jilt && !_party.Records.ContainsKey(entity) && _party.Records.Count >= _limits.MaxCompanions) return Reject(GameSessionFailure.BudgetExceeded);
        LeaveNpcLeader(entity);
        if (leave.Jilt) _party.Put(_party.Get(entity) with { Jilted = true }, false);
        return Changed();
    }

    // ARC-WORLD-1840: a destroyed critter (DestroyObject) leaves its NPC leader (0x45E180 → 0x45E040), and the followers it led lose their leader without a leave of their own (the original
    // touches them not at all: their handle names an object that no longer resolves, so they answer no leader, and they keep their flags). The caller's revision covers the writes.
    private void DisbandNpcLinks(string entity)
    {
        if (_party.NpcLed.ContainsKey(entity)) LeaveNpcLeader(entity);
        if (_party.NpcFollowersOf(entity) is not { } array) return;
        foreach (var follower in array.ToArray())
        {
            DropConcealmentOfSubtree(follower);
            _party.RemoveNpcLed(follower);
        }
    }

    /// <summary>The followers that count against the hero's max followers: neither a forced one nor a dead one, which the party order keeps and the original's array does not (ledger CW12).</summary>
    [OriginalFunction(0x45E3F0, OriginalFunctionScope.Partial)]
    public int QueryCountedFollowers(string? except = null) => _party.Order.Count(entity => entity != except && !_party.Records[entity].Forced && !NpcDead(entity));

    Arcanum.Simulation.Reaction.ReactionNpcFacts IRaisedFollowerPort.Listed(string entity, Arcanum.Simulation.Reaction.ReactionNpcFacts npc) => Listed(entity, npc);
    bool IRaisedFollowerPort.PcLeads(string entity) => PcLeads(entity);
    FollowConsent IRaisedFollowerPort.Asks(string entity, PartyConsentFacts hero) => Consent(hero, false, false, entity);
    FollowConsent IRaisedFollowerPort.Asks(string entity, string leader, NpcLeaderUnwaitFacts facts) => NpcLeaderConsent(entity, leader, facts, facts.MindControlAccepted, entity);
    // The join of a raised one leaves the leader it still names first (0x45DE90 → 0x45DFC0).
    void IRaisedFollowerPort.JoinHeroAgain(string entity) { LeaveFlagsOfLeader(entity); JoinHeroAgain(_party.Get(entity), forced: false); }
    void IRaisedFollowerPort.JoinNpcLeaderAgain(string entity) { LeaveFlagsOfLeader(entity); RejoinNpcLeader(entity, forced: false); }
    void IRaisedFollowerPort.LoseLeader(string entity)
    {
        var current = _party.Get(entity);
        if (current.WaitBit) CancelWaitTimers(entity);
        _party.Put(current with { Standing = CompanionStanding.Free, Forced = false, WaitFlag = false }, false);
        _party.RemoveNpcLed(entity);
        DropConcealmentOfSubtree(entity); ClearNoAttackOnLeave(entity); _followerFlags.ClearTempusFugit(entity); // What the leave at its death took.
        NoteLeaderCleared(entity);
    }
}
