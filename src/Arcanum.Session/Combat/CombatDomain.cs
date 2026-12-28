using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>
/// Combat mode, the turn-based round and who sneaks, of one session. Only this class changes them: the session asks for a change by the methods below and reads the rest.
/// None of them takes a revision: the session's call that asks does, after its last change.
/// </summary>
internal sealed class CombatDomain
{
    private readonly SortedSet<string> _critters = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _concealed = new(StringComparer.Ordinal);
    private CombatRound? _round;

    /// <summary>The active round to read, or null; a step plans on a <see cref="ICombatRound.Clone"/> of it and hands that to <see cref="MoveRoundOn"/>.</summary>
    internal ICombatRound? Round => _round;
    /// <summary>What the animation callbacks saw of the participant whose subturn it is. Not saved.</summary>
    internal TurnBasedStall<SessionCombatant> Stall { get; private set; }
    /// <summary>How many subturns started, so a host sees each start whoever began it. Saved with the round, so a load resumes the count (GR19).</summary>
    internal long SubturnStarts { get; private set; }
    /// <summary>The round is the one a restore brought and no round call has moved it yet; the load rule of the mode active then still has to be applied (GR19). Not saved.</summary>
    internal bool LoadedRoundPending { get; private set; }

    /// <summary>Whether the hero is in combat mode.</summary>
    internal bool HeroCombatMode { get; private set; }
    /// <summary>The NPCs in combat mode.</summary>
    internal IReadOnlySet<string> Critters => _critters;

    /// <summary>Whether the hero is concealed (the original's critter flags 0x1 and 0x2, set and cleared together).</summary>
    internal bool HeroConcealed { get; private set; }
    /// <summary>The concealed NPCs.</summary>
    internal IReadOnlySet<string> Concealed => _concealed;

    // ---- the round ----

    /// <summary>A round call commits what it planned: the round as it is now (null: it ended), the stall check with it, and the subturns the step started.</summary>
    internal void MoveRoundOn(CombatRound? round, TurnBasedStall<SessionCombatant> stall, int startedSubturns)
    {
        _round = round;
        Stall = stall;
        LoadedRoundPending = false;
        SubturnStarts += startedSubturns;
    }

    /// <summary>The round is over; its stall check goes with it.</summary>
    internal void EndRound()
    {
        _round = null;
        Stall = default;
        LoadedRoundPending = false;
    }

    /// <summary>The loaded round goes on exactly as it was saved.</summary>
    internal void ResumeLoadedRound() => LoadedRoundPending = false;

    /// <summary>A critter joins the active round: the order is made again with the hero's party last, and whose subturn it is stays.</summary>
    internal void JoinRound(SessionCombatant combatant, Func<SessionCombatant, bool> inPcParty)
    {
        var round = _round!;
        var actor = round.Actor;
        round.Participants = [.. TurnBasedRules.Order([.. round.Participants, combatant], inPcParty)];
        round.Current = round.Participants.IndexOf(actor);
        LoadedRoundPending = false;
    }

    /// <summary>The participant can no longer act: when it is its subturn, the rest of its action points is lost.</summary>
    internal void LoseActionPoints(SessionCombatant combatant)
    {
        if (_round is { } round && round.Actor == combatant) round.ActionPoints = 0;
    }

    /// <summary>All animations ended while the round waits: the stall check looks at the participant whose subturn it is.</summary>
    internal void WatchForStall(bool keepPreviousActionPoints)
    {
        if (_round is { } round) Stall = Stall.Observe(round.Actor, round.ActionPoints, keepPreviousActionPoints);
    }

    // ---- combat mode ----

    internal void EnterCombatMode(SessionCombatant combatant)
    {
        if (combatant.IsHero) HeroCombatMode = true;
        else EnterCombatMode(combatant.Entity!);
    }

    internal void EnterCombatMode(string critter) => _critters.Add(critter);

    internal void LeaveCombatMode(SessionCombatant combatant)
    {
        if (combatant.IsHero) HeroCombatMode = false;
        else LeaveCombatMode(combatant.Entity!);
    }

    /// <summary>The NPC leaves combat mode; false when it was not in it.</summary>
    internal bool LeaveCombatMode(string critter) => _critters.Remove(critter);

    // ---- stealth ----

    /// <summary>Whether the NPC is concealed already or there is room for one more: the set never grows past what a restore accepts (ARC-COMBAT-4129).</summary>
    internal bool HasRoomToConceal(string npc) => _concealed.Contains(npc) || _concealed.Count < SessionConcealmentState.MaxNpcs;

    /// <summary>The NPC is concealed; with a full set it stays as it is.</summary>
    internal void Conceal(string npc)
    {
        if (HasRoomToConceal(npc)) _concealed.Add(npc);
    }

    /// <summary>The NPC is no longer concealed.</summary>
    internal void Reveal(string npc) => _concealed.Remove(npc);

    /// <summary>The hero starts to sneak and these of its follower tree with it, in the order of the tree; without <paramref name="hero"/> only they do (a hero whose body cannot).</summary>
    internal void ConcealHeroWith(bool hero, IReadOnlyList<string> followers)
    {
        HeroConcealed |= hero;
        foreach (var follower in followers) Conceal(follower);
    }

    /// <summary>The hero stands up and everyone in its follower tree with it.</summary>
    internal void RevealHeroWith(IReadOnlyList<string> followers)
    {
        HeroConcealed = false;
        foreach (var follower in followers) Reveal(follower);
    }

    // ---- restore ----

    /// <summary>The state of a save, refused at the first part that no session could have written: the round, then combat mode, then concealment.</summary>
    internal static GameSessionFailure Restore(SessionCombatRound? round, SessionCombatModeState? mode, SessionConcealmentState? concealment, bool hero, out CombatDomain combat)
    {
        combat = new();
        var failure = combat.RestoreRound(round, hero);
        if (failure == GameSessionFailure.None) failure = combat.RestoreCombatMode(mode, hero);
        if (failure == GameSessionFailure.None) failure = combat.RestoreConcealment(concealment, hero);
        return failure;
    }

    // A saved round needs the hero, which takes part exactly once; participants are unique and valid, the index, action points
    // and subturn starts in range. The stalled-actor check starts empty, as after the source's load; the round waits for
    // ResumeLoadedCombatRound (GR19).
    private GameSessionFailure RestoreRound(SessionCombatRound? saved, bool hero)
    {
        if (saved is null) return GameSessionFailure.None;
        if (!hero) return GameSessionFailure.InvalidCombatRound;
        var participants = saved.Participants;
        if (participants.Count is < 1 or > SessionCombatLimits.MaxParticipants) return GameSessionFailure.InvalidCombatRound;
        if (participants.Any(p => p is null || !p.IsHero && !SessionValidation.Entity(p.Entity)) ||
            participants.Distinct().Count() != participants.Count || participants.Count(p => p.IsHero) != 1)
            return GameSessionFailure.InvalidCombatRound;
        if (saved.Turn < 1 || saved.Current < 0 || saved.Current >= participants.Count ||
            saved.ActionPoints is < 0 or > TurnBasedRules.MaxActionPoints || saved.SubturnStarts < 0) return GameSessionFailure.InvalidCombatRound;
        _round = new(saved.Turn, [.. participants], saved.Current, saved.ActionPoints);
        SubturnStarts = saved.SubturnStarts;
        LoadedRoundPending = true;
        return GameSessionFailure.None;
    }

    // The hero's flag needs a hero; NPC ids are valid, unique, in ordinal order and within the bound.
    private GameSessionFailure RestoreCombatMode(SessionCombatModeState? saved, bool hero)
    {
        if (saved?.Critters is not { } critters) return GameSessionFailure.InvalidSnapshot;
        if (saved.Hero && !hero) return GameSessionFailure.InvalidCombatMode;
        if (critters.Count > SessionCombatModeLimits.MaxCritters) return GameSessionFailure.BudgetExceeded;
        for (var i = 0; i < critters.Count; i++)
            if (!SessionValidation.Entity(critters[i]) || i > 0 && string.CompareOrdinal(critters[i - 1], critters[i]) >= 0)
                return GameSessionFailure.InvalidCombatMode;
        HeroCombatMode = saved.Hero;
        foreach (var entity in critters) _critters.Add(entity);
        return GameSessionFailure.None;
    }

    // The hero's flag needs a hero; NPC ids are valid, unique and in ordinal order. No party link is asked (ARC-COMBAT-4126): a leader handle cleared without a leave (ATB38) keeps the critter's and
    // its followers' bit, and such a critter may hold no party record at all.
    private GameSessionFailure RestoreConcealment(SessionConcealmentState? saved, bool hero)
    {
        if (saved?.Npcs is not { } npcs) return GameSessionFailure.InvalidSnapshot;
        if ((saved.Hero || npcs.Count > 0) && !hero) return GameSessionFailure.InvalidConcealment;
        if (npcs.Count > SessionConcealmentState.MaxNpcs) return GameSessionFailure.BudgetExceeded;
        for (var i = 0; i < npcs.Count; i++)
            if (!SessionValidation.Entity(npcs[i]) || i > 0 && string.CompareOrdinal(npcs[i - 1], npcs[i]) >= 0)
                return GameSessionFailure.InvalidConcealment;
        HeroConcealed = saved.Hero;
        foreach (var entity in npcs) _concealed.Add(entity);
        return GameSessionFailure.None;
    }
}

/// <summary>The active round as others see it: to read, or to copy for a plan.</summary>
internal interface ICombatRound
{
    int Turn { get; }
    IReadOnlyList<SessionCombatant> Participants { get; }
    int Current { get; }
    int ActionPoints { get; }
    /// <summary>The participant whose subturn it is.</summary>
    SessionCombatant Actor { get; }

    /// <summary>A copy a step may change while it plans.</summary>
    CombatRound Clone();
    SessionCombatRound Capture(long subturnStarts);
}

/// <summary>A round that can be changed: the one <see cref="CombatDomain"/> keeps to itself, or the copy a step plans on.</summary>
internal sealed class CombatRound(int turn, List<SessionCombatant> participants, int current, int actionPoints) : ICombatRound
{
    public int Turn { get; } = turn;
    internal List<SessionCombatant> Participants { get; set; } = participants;
    IReadOnlyList<SessionCombatant> ICombatRound.Participants => Participants;
    public int Current { get; set; } = current;
    public int ActionPoints { get; set; } = actionPoints;
    public SessionCombatant Actor => Participants[Current];

    public CombatRound Clone() => new(Turn, [.. Participants], Current, ActionPoints);

    internal bool SameAs(ICombatRound? other) => other is not null && other.Turn == Turn && other.Current == Current &&
        other.ActionPoints == ActionPoints && other.Participants.SequenceEqual(Participants);

    public SessionCombatRound Capture(long subturnStarts) => new(Turn, [.. Participants], Current, ActionPoints, subturnStarts);
}
