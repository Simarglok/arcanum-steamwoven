using Arcanum.Simulation.Party;

namespace Arcanum.Session;

/// <summary>
/// An NPC's link to the session PC (ARC-RES-024 state model). <see cref="Waiting"/> keeps the PC as leader but is
/// outside the follower array; a dead NPC is not modelled.
/// </summary>
public enum CompanionStanding { Free = 0, Following = 1, Waiting = 2 }

/// <summary>
/// One NPC's party record. <see cref="Forced"/> only while following; <see cref="Jilted"/> only while free (a join
/// clears it); <see cref="SpreadOut"/> in any standing. <see cref="Loyalty"/> (ARC-WORLD-045) are the follower's loyalty marks
/// in any standing: a reaction change arms them while the PC leads it, the loyalty step clears them, and marks armed just
/// before the leader is cleared stay until the NPC follows again (OL22). An NPC without a record is free with no flags.
/// <see cref="WaitFlag"/> (ARC-SCRIPT-1136, ledger CF8 to CF10) is the WAIT bit (0x8) of the NPC's flag word while the standing does not imply it: the dialog <c>wa</c> of an NPC with no leader sets it
/// (a free NPC, the original does not test the leader), and a join keeps it (0x45DE90 never touches that bit), so a follower in the array can carry it. A waiting standing is that bit with the PC as leader and the NPC
/// outside the array, so <see cref="WaitFlag"/> is never set with it.
/// </summary>
public readonly record struct SessionCompanion(string Entity, CompanionStanding Standing, bool Forced, bool SpreadOut, bool Jilted,
    CompanionLoyalty Loyalty = CompanionLoyalty.None, bool WaitFlag = false)
{
    /// <summary>The source's "leader is this PC" (dialog FO, SCR FOLLOWING): true while waiting too.</summary>
    public bool LedByPc => Standing != CompanionStanding.Free;

    /// <summary>The source's WAIT bit (0x8): a waiting standing, or the flag on a free or following NPC (the dialog <c>wa</c> condition reads this bit alone, CF9).</summary>
    public bool WaitBit => Standing == CompanionStanding.Waiting || WaitFlag;

    /// <summary>A wait timer can be pending for it: a waiting standing, or a free NPC with the flag (CF8 queues the timer; at its expiry nothing happens without a leader, CF9).</summary>
    internal bool HoldsWaitTimer => Standing == CompanionStanding.Waiting || (Standing == CompanionStanding.Free && WaitFlag);

    internal bool IsBaseline => Standing == CompanionStanding.Free && !SpreadOut && !Jilted && Loyalty == CompanionLoyalty.None && !WaitFlag;
}

/// <summary>
/// ARC-WORLD-1840 (#1322): a follower of a leader that is not the hero (the original's leader handle, field 0x119, and the leader's follower array, field 0xF1, which any critter has).
/// <see cref="Forced"/> is the NPC flag 0x400 (<c>ONF_FORCED_FOLLOWER</c>) the forced join sets. Its record in the hero's party (<see cref="SessionCompanion"/>) stands free: a critter has one leader.
/// </summary>
public readonly record struct SessionNpcFollower(string Entity, string Leader, bool Forced);

/// <summary>
/// Saved party state: the PC's followers in order, the dead included, then the other recorded NPCs (waiting, or free with a flag)
/// in ordinal entity order, then (ARC-WORLD-1840) the followers of leaders that are not the hero: grouped by leader in ordinal leader order, each leader's array in its order.
/// </summary>
public class SessionPartyState
{
    internal SessionPartyState(SessionCompanion[] followersWithDead, SessionCompanion[] others, SessionNpcFollower[]? npcLed = null)
    {
        FollowersWithDead = Array.AsReadOnly(followersWithDead);
        Others = Array.AsReadOnly(others);
        NpcLed = Array.AsReadOnly(npcLed ?? []);
    }

    /// <summary>
    /// The followers in join order with the dead among them: the death takes one out of the original's array and leaves it only its leader (0x45DA20, ledger CW12), and the session remembers that leader by the place it keeps here.
    /// For what means the dead too: a save, the raise, the bodies. Who is in the party is <see cref="SessionParty.Followers"/>.
    /// </summary>
    public IReadOnlyList<SessionCompanion> FollowersWithDead { get; }
    public IReadOnlyList<SessionCompanion> Others { get; }

    /// <summary>ARC-WORLD-1840: the followers of NPC leaders (see the class).</summary>
    public IReadOnlyList<SessionNpcFollower> NpcLed { get; }

    /// <summary>The followers in the order that are not forced, the dead ones included; what counts against the max followers is <see cref="GameSessionOwner.QueryCountedFollowers"/>.</summary>
    public int NonForcedFollowers => FollowersWithDead.Count(companion => !companion.Forced);
}

/// <summary>The party as the session holds it now (<see cref="GameSessionOwner.QueryParty"/>).</summary>
public sealed class SessionParty : SessionPartyState
{
    internal SessionParty(SessionPartyState state, Func<string, bool> dead) : base([.. state.FollowersWithDead], [.. state.Others], [.. state.NpcLed]) =>
        Followers = Array.AsReadOnly(state.FollowersWithDead.Where(companion => !dead(companion.Entity)).ToArray());

    /// <summary>The hero's follower array as the original has it (field 0xF1, read by 0x4411C0): the direct followers in join order, without the waiting ones and without the dead.</summary>
    public IReadOnlyList<SessionCompanion> Followers { get; }
}

/// <summary>
/// Caller-supplied facts of one follow check (see <see cref="FollowConsentInput"/>). The session adds what it owns:
/// the NPC's forced flag, the PC's non-forced follower count and whether the charisma limit is ignored, and with a hero
/// (ARC-SKILLS-002) the PC's persuasion training, effective charisma, level and max followers in place of
/// <see cref="PcPersuasion"/>, <see cref="PcCharisma"/>, <see cref="PcLevel"/> and <see cref="MaxFollowers"/>.
/// ARC-WORLD-2543 (0x4AD950, 0x45DFC0): <see cref="MindControlledByPc"/> is the follow check's mind-control acceptance (the controller record names the PC, or none is found
/// and a PC leads the NPC); <see cref="MindControllerFound"/> is the controller record itself, whoever it names, which alone refuses an unforced leave.
/// </summary>
public sealed record PartyConsentFacts(
    bool MindControlledByPc,
    PersuasionTraining PcPersuasion,
    int PcCharisma,
    int PcAlignment,
    int PcLevel,
    int? OtherLeaderCharisma,
    int Reaction,
    FollowThresholds Thresholds,
    int NpcAlignment,
    int NpcLevel,
    int MaxFollowers,
    bool MindControllerFound = false);

/// <summary>
/// ARC-WORLD-2127: the facts of the unforced unwait of a follower waiting under an NPC leader L (<see cref="GameSessionOwner.UnwaitNpcLed"/>), read by the caller where the NPCs' stats are: L's Persuasion
/// training, alignment, level and max followers (stat 15 under L's effects), the follower's alignment, level and the thresholds of its AI row, and whether a mind-controlled follower is accepted by the
/// first check (its controller is L, or no controller is found and the chain of leaders from the follower reaches a player character) and by the join's second check (the handle is then cleared, so only
/// a controller equal to L accepts). Both are false for a follower that is not mind controlled. <paramref name="LeaderCharisma"/> is L's effective charisma: the dialog's outer check (ARC-WORLD-2148) compares it with the hero's.
/// </summary>
public sealed record NpcLeaderUnwaitFacts(
    PersuasionTraining LeaderPersuasion,
    int LeaderAlignment,
    int LeaderLevel,
    int MaxFollowers,
    FollowThresholds Thresholds,
    int NpcAlignment,
    int NpcLevel,
    bool MindControlAccepted,
    bool MindControlAcceptedAfterUnlink,
    int LeaderCharisma);

/// <summary>
/// An unforced leave is refused while <paramref name="LeaderCharisma"/> is extraordinary or the NPC is mind
/// controlled; a forced one (dialog LV, script disband) always applies. <paramref name="Jilt"/> marks the NPC jilted
/// (the loyalty and wait-timeout paths of the source).
/// </summary>
public sealed record PartyLeave(bool Force, int LeaderCharisma = 0, bool MindControlled = false, bool Jilt = false, bool UnwaitRefused = false);

/// <summary>
/// Outcome of a checked party change. <see cref="Consent"/> is the follow check's result when one ran (also on a
/// <see cref="GameSessionFailure.ConsentRefused"/> refusal), else null.
/// </summary>
public readonly record struct PartyMutationResult(GameSessionDisposition Disposition, GameSessionFailure Failure,
    FollowConsent? Consent, GameSessionVersion Version);

/// <summary>The party domain of one owner. Everybody reads it, only the methods here change it.</summary>
internal sealed class PartyDomain
{
    private readonly List<string> _order = [];
    private readonly Dictionary<string, SessionCompanion> _records = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _npcArrays = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SessionNpcFollower> _npcLed = new(StringComparer.Ordinal);

    /// <summary>The hero's followers in join order, the dead among them (<see cref="SessionPartyState.FollowersWithDead"/>); the original's array is <see cref="GameSessionOwner.QueryFollowers"/>.</summary>
    internal IReadOnlyList<string> OrderWithDead => _order;
    internal IReadOnlyDictionary<string, SessionCompanion> Records => _records;
    /// <summary>Counts the changes of the party, for a reader that asks each frame whether it changed; it is no state of the game and is not saved.</summary>
    internal long Revision { get; private set; }

    internal SessionCompanion Get(string entity) =>
        _records.TryGetValue(entity, out var record) ? record : new(entity, CompanionStanding.Free, false, false, false);

    /// <summary>Stores a record, keeping the follower array: a follower is (re)appended at the end, others leave it.</summary>
    internal void Put(SessionCompanion record, bool append)
    {
        Revision++;
        if (append || record.Standing != CompanionStanding.Following) _order.Remove(record.Entity);
        if (append) _order.Add(record.Entity);
        if (record.IsBaseline) _records.Remove(record.Entity);
        else _records[record.Entity] = record;
    }

    internal SessionPartyState Capture() => new(
        _order.Select(entity => _records[entity]).ToArray(),
        _records.Values.Where(record => record.Standing != CompanionStanding.Following)
            .OrderBy(record => record.Entity, StringComparer.Ordinal).ToArray(),
        _npcArrays.OrderBy(pair => pair.Key, StringComparer.Ordinal).SelectMany(pair => pair.Value.Select(entity => _npcLed[entity])).ToArray());

    /// <summary>ARC-WORLD-1840: the followers of a leader that is not the hero, in join order, the dead and the waiting among them; null for one that leads nobody.</summary>
    internal IReadOnlyList<string>? NpcFollowersOf(string leader) => _npcArrays.GetValueOrDefault(leader);
    /// <summary>The record of each follower whose leader is not the hero.</summary>
    internal IReadOnlyDictionary<string, SessionNpcFollower> NpcLed => _npcLed;

    /// <summary>Appends a follower at the end of its NPC leader's array (the caller has removed any earlier link).</summary>
    internal void PutNpcLed(SessionNpcFollower record)
    {
        Revision++;
        if (!_npcArrays.TryGetValue(record.Leader, out var array)) _npcArrays[record.Leader] = array = [];
        array.Add(record.Entity);
        _npcLed[record.Entity] = record;
    }

    /// <summary>Takes a follower out of its NPC leader's array (the original's removal closes the gap); false when it has no NPC leader.</summary>
    internal bool RemoveNpcLed(string entity)
    {
        if (!_npcLed.Remove(entity, out var record)) return false;
        Revision++;
        var array = _npcArrays[record.Leader];
        array.Remove(entity);
        if (array.Count == 0) _npcArrays.Remove(record.Leader);
        return true;
    }
}
