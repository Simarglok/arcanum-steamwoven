using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation;

namespace Arcanum.Session;

/// <summary>
/// Saved concealment (ARC-SKILLS-008; the source's critter flags 0x1 "concealed" and 0x2 "moving silently", always set together):
/// the hero's (false without a hero) and its concealed followers, in ordinal entity order.
/// </summary>
public sealed class SessionConcealmentState
{
    /// <summary>At most this many concealed NPCs, at the write and at restore (ARC-COMBAT-4129): the life records' bound, room for every installed NPC (3,792). The party's bound is no
    /// bound of the set: it holds the followers of NPC leaders and critters whose leader handle was cleared without a leave (ATB38).</summary>
    public const int MaxNpcs = GameSessionLimits.PolicyMaxLifeRecords;

    internal SessionConcealmentState(bool hero, string[] npcs)
    {
        Hero = hero;
        Npcs = Array.AsReadOnly(npcs);
    }

    public static SessionConcealmentState Empty { get; } = new(false, []);

    public bool Hero { get; }
    public IReadOnlyList<string> Npcs { get; }
}

/// <summary>ARC-COMBAT-4112 (ledger ATB36, ATB37): one concealment call the session made, as the host answers it: 0x45EE90 on <paramref name="Entity"/> (<see cref="SessionEventKinds.PlayerEntity"/>
/// or an NPC) with <paramref name="Concealed"/> as the state it was called with (a body without a crouch ART may keep its flag clear: ask <see cref="GameSessionOwner.IsConcealed"/>), or, with null, a bare level-5 interrupt of the critter's runs (the leave's own, 0x45E040). ARC-COMBAT-4118: with
/// <paramref name="LeaderCleared"/> it is no concealment call and no interrupt at all: the NPC's leader handle was cleared without a leave (0x45DE50: a wait that ran out under the hero or an NPC, 0x4AA990, or an
/// unwait under an NPC leader whose join refused, 0x4AA8C0 → 0x45DE90, or a raise whose join refused, 0x4B58C0), so the host only forgets the leader it saw; <paramref name="Concealed"/> is then null.</summary>
public sealed record SessionConcealmentCall(string Entity, bool? Concealed, bool LeaderCleared = false);

/// <summary>A prowling margin over one observer (ARC-SKILLS-008, AW4): the margin (0 while the hero is not concealed), the
/// prowler's effectiveness and the check's difficulty it came from (null while not concealed).</summary>
public sealed record SessionProwlingMargin(int Margin, int? Effectiveness, SkillDifficulty? Difficulty);

/// <summary>ARC-AI-1560: a follower as a prowler: the combat build the host reads its light and worn armour from, the advancement sheet
/// its map data loads (the session's levelled one wins) and the modifiers of its effects, as <see cref="GameSessionOwner.QueryNpcSkills(SessionNpcAdvancement, AdvancementModifiers)"/> takes them.</summary>
public sealed record SessionNpcProwler(SessionCritterCombat Critter, SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers);

public sealed partial class GameSessionOwner
{
    private readonly List<SessionConcealmentCall> _concealmentCalls = [];

    /// <summary>
    /// ARC-COMBAT-4112 (ledger ATB36, ATB37): where the host takes the concealment calls of a change at the change itself, in the original's order (a group's critter first, then its follower tree):
    /// a toggle, a dialog's start, the attack event, the unconceal goal's end node, a join and a leave. They are told once the state they wrote is committed (the revision that covers it), so before
    /// whatever the same event starts after the call, and the host runs inside the commit: it may write the session. While the spell-run rules hold the goal table the calls wait for the next commit. A
    /// host that throws counts as none. None set: nothing is kept. Never saved; a restore tells nothing.
    /// </summary>
    public Action<IReadOnlyList<SessionConcealmentCall>>? ConcealmentNotice
    {
        get => _concealmentNotice;
        // Calls still waiting for the goal table were meant for the host that is replaced.
        set { _concealmentNotice = value; _concealmentCalls.Clear(); }
    }

    private Action<IReadOnlyList<SessionConcealmentCall>>? _concealmentNotice;

    private Func<string, bool>? _crouchArt;

    /// <summary>Who tells whether the body of a critter (<see cref="SessionEventKinds.PlayerEntity"/> or an NPC) has a crouch ART, asked at each concealment under
    /// <see cref="StealthRuleProfile.MissingCrouchArtPreventsConcealment"/>. Null, and a host that throws: every body has one. Never saved.</summary>
    public void AskCrouchArt(Func<string, bool>? has) => _crouchArt = has;

    // 0x45EE90 with 1 returns before it writes the flags when the crouch ART is missing: the critter keeps the flag it has, whether or not it can act.
    private bool MayConceal(string entity)
    {
        if (!Rules.Stealth.MissingCrouchArtPreventsConcealment || _crouchArt is not { } has) return true;
        try { return has(entity); }
        catch (Exception error) when (SessionHostErrors.CaughtAny(error, nameof(AskCrouchArt))) { return true; }
    }

    private void NoteConcealment(string entity, bool? concealed)
    {
        if (ConcealmentNotice is not null) _concealmentCalls.Add(new(entity, concealed));
    }

    // ARC-COMBAT-4118 (ledger ATB38): the leader handle of an NPC cleared without a leave, told in the calls' order.
    private void NoteLeaderCleared(string entity)
    {
        if (ConcealmentNotice is not null) _concealmentCalls.Add(new(entity, null, true));
    }

    // 0x45EE30 as told to the host: the critter, then every critter of its follower tree, each with the same state.
    private void NoteConcealmentOfGroup(string critter, bool concealed)
    {
        if (ConcealmentNotice is null) return;
        NoteConcealment(critter, concealed);
        foreach (var entity in _followers.TreeOf(critter)) NoteConcealment(entity, concealed);
    }

    private void TellConcealment()
    {
        if (_concealmentCalls.Count == 0 || TableBusy()) return;
        var calls = _concealmentCalls.ToArray();
        // Cleared first: the host's writes commit revisions of their own, which tell only what they changed.
        _concealmentCalls.Clear();
        if (ConcealmentNotice is not { } tell) return;
        try { tell(Array.AsReadOnly(calls)); }
        catch (Exception error) when (SessionHostErrors.CaughtAny(error, nameof(ConcealmentNotice))) { }
    }
    /// <summary>The hero's and its followers' concealment.</summary>
    public SessionConcealmentState QueryConcealment() { ThrowIfDisposed(); return CaptureConcealment(); }

    /// <summary>Whether the critter is concealed: <see cref="SessionCombatant.Hero"/> or a follower's entity.</summary>
    public bool IsConcealed(SessionCombatant critter)
    {
        ThrowIfDisposed();
        return critter.IsHero ? _hero is not null && _combat.HeroConcealed : critter.Entity is { } entity && _combat.Concealed.Contains(entity);
    }

    /// <summary>The critters but the hero that are concealed now.</summary>
    public IReadOnlyCollection<string> ConcealedCritters => _combat.Concealed;

    /// <summary>
    /// The skill bar's prowling button (0x579FA0 → 0x57A0A0 → 0x45EE30, ledger ST1): the hero's concealment turns to the opposite
    /// and every follower in the follower list takes the hero's new state; a waiting NPC has left that list (HK2) and is not touched. No check, no action points, no fate, no experience.
    /// Refused without a hero or for a dead or unconscious one (<see cref="GameSessionFailure.ConcealmentUnavailable"/>). The
    /// crouch animation and its art are the host's. Under the Original rules a critter whose crouch art is missing gets no flag (<see cref="AskCrouchArt"/>), each asked for itself: the followers of a
    /// hero without one start to sneak and the hero does not. One revision.
    /// </summary>
    [OriginalFunction(0x45EE90, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x45EE30, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x579FA0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x57A0A0, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult ToggleHeroConcealment(GameSessionVersion expected)
    {
        ThrowIfDisposed();
        if (_hero is null || HeroDead() || _life.Hero is { } life && LifeRules.IsUnconscious(life.State, HeroLifeFacts(life.State)))
            return Reject(GameSessionFailure.ConcealmentUnavailable);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        var on = !_combat.HeroConcealed;
        // 0x45EE30 forces the state on the PC and its recursive follower list (0x441260): the followers of followers too (ARC-WORLD-2118).
        if (on) _combat.ConcealHeroWith(MayConceal(SessionEventKinds.PlayerEntity), [.. _followers.TreeOf(SessionEventKinds.PlayerEntity).Where(MayConceal)]);
        else _combat.RevealHeroWith(_followers.TreeOf(SessionEventKinds.PlayerEntity));
        NoteConcealmentOfGroup(SessionEventKinds.PlayerEntity, on);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    /// <summary>
    /// The hero's prowling margin over one observer in a sight or hearing check (AW4, AW5): 0 while the hero is not concealed;
    /// otherwise <see cref="StealthRules.Margin"/> of the shared check's prowling effectiveness (opposed by the observer's
    /// perception, <paramref name="observerPerception"/>) and its difficulty for <paramref name="observer"/> (the host's facts of
    /// the observer, the light at the hero, cover and the worn armour's silent-move adjustments; the sight or hearing flag is
    /// set here). The source computes it at every check and stores nothing; the awareness checks (Ai.AwarenessRules, slice I2) take it as an input, called by the AI from slice I4 on.
    /// </summary>
    public SessionProwlingMargin HeroProwlingMargin(int observerPerception, SkillDifficultyFacts observer, bool seeing)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(observer);
        if (_hero is null || !_combat.HeroConcealed) return new(0, null, null);
        var request = HeroSkillRequest(Skill.Prowling, null);
        // ARC-AI-1518: the prowler's own light and worn armour (AW4), the hero's whatever the observer facts say.
        return ProwlingMargin(request, observerPerception, observer, seeing, QueryHeroLight(),
            EquipmentRules.SilentMoves(_equipment.Items().Values, HeroAptitude()), request.Difficulty.SourceInjuries);
    }

    /// <summary>
    /// ARC-AI-1560 (VBG7, the original's prowling flag of any critter, a follower as the prowler): the prowling margin of a concealed follower over one
    /// observer in a sight or hearing check, as <see cref="HeroProwlingMargin"/> gives the hero's: 0 while the NPC is not in the session's
    /// concealed set (<see cref="IsConcealed"/>), a refused life record, or invalid input; otherwise <see cref="StealthRules.Margin"/> of
    /// the NPC's own prowling level and training (<see cref="QueryNpcSkills(SessionNpcAdvancement, AdvancementModifiers)"/>: the sheet the session levelled it to, else its map data's),
    /// opposed by <paramref name="observerPerception"/>, under the check's difficulty for <paramref name="observer"/> with the NPC's own
    /// light and worn armour's silent-move terms (the build the host reads its attack from) and its blindness and crippled limbs. The
    /// effectiveness is not the local PC's (as the other NPC skill checks read it). Stores nothing, so no revision.
    /// </summary>
    public SessionProwlingMargin NpcProwlingMargin(SessionNpcProwler prowler, int observerPerception, SkillDifficultyFacts observer, bool seeing)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(prowler);
        ArgumentNullException.ThrowIfNull(prowler.Critter);
        ArgumentNullException.ThrowIfNull(prowler.Loaded);
        ArgumentNullException.ThrowIfNull(prowler.Modifiers);
        ArgumentNullException.ThrowIfNull(observer);
        var entity = prowler.Critter.Entity;
        if (!_combat.Concealed.Contains(entity) || prowler.Loaded.Entity != entity || !AutoLevelRules.IsValid(prowler.Loaded.Sheet) || !AutoLevelRules.IsValid(prowler.Modifiers) ||
            Resolve(prowler.Critter.Target, out var record, out _, out _) != GameSessionFailure.None)
            return new(0, null, null);
        var sheet = _advancement.Npcs.TryGetValue(entity, out var levelled) ? levelled.Sheet : prowler.Loaded.Sheet;
        var skill = QueryNpcSkills(prowler.Loaded, prowler.Modifiers)[Skill.Prowling];
        var aptitude = Math.Clamp(AutoLevelRules.DerivedStat(sheet, prowler.Modifiers, CharacterStat.MagickTechAptitude, sectorAptitude: NpcSectorAptitude?.Invoke(entity) ?? 0), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude);
        var request = new SkillCheckRequest
        {
            Skill = Skill.Prowling,
            Level = skill.Level,
            Training = skill.Training,
            Effectiveness = new()
            {
                ExtraordinaryIntelligence = AutoLevelRules.EffectiveStat(sheet, prowler.Modifiers, CharacterStat.Intelligence) >= CharacterStatRules.ExtraordinaryThreshold,
                Difficulty = _difficulty,
            },
        };
        return ProwlingMargin(request, observerPerception, observer, seeing, prowler.Critter.OwnLight,
            EquipmentRules.SilentMoves(prowler.Critter.WornItems.Values, aptitude), SourceInjuries(record.State.Conditions));
    }

    // The margin of a prowler's effectiveness (opposed by the observer's perception) and the check's difficulty for the observer (AW4).
    private static SessionProwlingMargin ProwlingMargin(SkillCheckRequest request, int observerPerception, SkillDifficultyFacts observer, bool seeing,
        LightEmission light, IReadOnlyList<int> silentMoves, SkillSourceInjuries injuries)
    {
        var effectiveness = SkillCheckRules.Effectiveness(Skill.Prowling, request.Level, request.Effectiveness with { OpponentValue = observerPerception });
        var difficulty = SkillCheckRules.Difficulty(Skill.Prowling, request.Training, effectiveness, observer with
        {
            // The observer is the check's target critter, so its paralysed, unconscious, stunned and sleeping terms count (AW4).
            Target = true,
            TargetCritter = true,
            SeeingCheck = seeing,
            HearingCheck = !seeing,
            SourceLight = light,
            ArmorSilentMoves = silentMoves,
            SourceInjuries = injuries,
        });
        return new(StealthRules.Margin(effectiveness, difficulty.Total), effectiveness, difficulty);
    }

    /// <summary>
    /// A dialog opens (0x567460 at 0x567784..0x5677BC, ST4): each side is gated by its own flag (0x45EDE0) and then runs 0x45EE30 with 0 on the object and its recursive follower list (0x441260, followers of
    /// followers included, no filter): a concealed hero stands up with its whole follower tree, a concealed talk partner with its own; the sides are independent (a partner outside the party counts), and a hero that is
    /// not concealed leaves its concealed followers alone (ARC-SKILLS-2142). The caller asks it after the talk's start and not at all for a talk that ended there (state 4): that one leaves everybody hidden.
    /// </summary>
    [OriginalFunction(0x567460, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult EndConcealmentForDialog(GameSessionVersion expected, string entity)
    {
        ThrowIfDisposed();
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (!_combat.HeroConcealed && !_combat.Concealed.Contains(entity)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        if (_combat.HeroConcealed)
        {
            _combat.RevealHeroWith(_followers.TreeOf(SessionEventKinds.PlayerEntity));
            NoteConcealmentOfGroup(SessionEventKinds.PlayerEntity, false);
        }
        // The partner's own flag is tested after the hero's clear (0x5677AF): a partner in the hero's tree is already up.
        if (_combat.Concealed.Contains(entity)) SetConcealment(entity, false);
        Revise();
        TellConcealment();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    // The attack event (0x4A9650, ST4): when the victim is the hero or a critter the hero leads (following or waiting, or through a chain of leaders) and the hero is
    // concealed, the hero and the followers in its follower list are no longer concealed; a waiting victim is not in that list and keeps its state. Under a hero that is
    // not concealed nothing changes, concealed followers and a concealed victim included (ARC-COMBAT-4117). The attacker is not touched as the attacker: the hero
    // attacking its own follower is in the victim's party and loses it too. True when that changed anything.
    private bool EndConcealmentForAttackOn(SessionCombatant victim)
    {
        // 0x4A9650 takes the victim's PC-chain head (0x45DDA0, else the victim itself), a victim the hero leads directly or through a chain of leaders (ARC-WORLD-2118),
        // and calls 0x45EE30 with 0 on it only when 0x45EDE0 says the head is concealed (0x4A9816..0x4A982E).
        if (!_combat.HeroConcealed || !victim.IsHero && (victim.Entity is not { } entity || !PcLeads(entity)))
            return false;
        _combat.RevealHeroWith(_followers.TreeOf(SessionEventKinds.PlayerEntity));
        NoteConcealmentOfGroup(SessionEventKinds.PlayerEntity, false);
        return true;
    }

    /// <summary>
    /// ARC-AI-1517 (attack event 0x4A9650 → 0x45EE30, VBG6): the attack event's concealment step for any attacker. When the victim is the
    /// hero or an NPC the hero leads and the hero is concealed, the hero and the followers in its follower list stop prowling
    /// (<see cref="EndConcealmentForAttackOn"/>); a victim the hero does not lead is no group of the session's. One revision of its own; no change (the hero not concealed, or not the
    /// hero's group) is <see cref="GameSessionDisposition.NoChange"/>. The host calls it for the plan's
    /// <see cref="Arcanum.Simulation.Ai.AttackEventPlan.LosesConcealment"/>, which is set only while the group's head is concealed.
    /// </summary>
    public GameSessionMutationResult EndConcealmentForAttackEvent(GameSessionVersion expected, SessionCombatant victim)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(victim);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (!_combat.HeroConcealed) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        if (!EndConcealmentForAttackOn(victim)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    /// <summary>
    /// ARC-AI-1653 (the unconceal goal's end node 0x42AFB0 → 0x45EE30, ledger VBG19): the NPC's own goal run stood it up and, unless its leader is
    /// concealed, ends its concealment. The leader is the hero while the NPC is led by it (following or waiting, HK2 keeps the leader); a
    /// follower of a sneaking hero therefore stays concealed (it only stands up), while a concealed NPC whose hero is not concealed, or that has
    /// no leader, stops prowling. One revision of its
    /// own; no change (not concealed, or its leader is) is <see cref="GameSessionDisposition.NoChange"/>. The hero's own concealment is never touched here.
    /// ARC-WORLD-2118: the leader is the hero or an NPC (<see cref="LeaderConcealed"/>), and the NPC's own followers stand up with it.
    /// </summary>
    [OriginalFunction(0x42AFB0, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult EndNpcConcealmentForUnconceal(GameSessionVersion expected, string entity)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return Reject(GameSessionFailure.InvalidCompanion);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (!_combat.Concealed.Contains(entity) || LeaderConcealed(entity))
            return new(GameSessionDisposition.NoChange, GameSessionFailure.None, Version);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        // 0x45EE30 with 0 reaches the NPC's own followers too (ARC-WORLD-2118); its level-5 interrupt marks the run the end node was reached in.
        SetConcealment(entity, false);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, Version);
    }

    // ARC-WORLD-2118: 0x45EE30 (critter, state): the state on the critter (0x45EE90) and on every critter of its recursive follower list (0x441260). The session adds a concealment only to the critters
    // whose chain of leaders reaches the hero, so a critter outside the chain is never added.
    private void SetConcealment(string critter, bool on)
    {
        foreach (var entity in _followers.TreeOf(critter).Prepend(critter))
            if (!on || !PcLeads(entity)) _combat.Reveal(entity); else if (MayConceal(entity)) _combat.Conceal(entity);
        NoteConcealmentOfGroup(critter, on);
    }

    // The join's concealment (0x45DE90 → 0x45EE30 with the leader's 0x45EDE0 answer): the joiner and its own followers take the state of the leader they join; the hero's is its flag, an NPC's the set.
    private void TakeLeaderConcealment(string joiner, string leader) =>
        SetConcealment(joiner, leader == SessionEventKinds.PlayerEntity ? _combat.HeroConcealed : _combat.Concealed.Contains(leader));

    // Whether the critter's leader (0x45DE00) is concealed (0x45EDE0): the hero's flag or an NPC leader's entry.
    private bool LeaderConcealed(string critter) => _followers.LeaderOf(critter) switch
    {
        null => false,
        SessionEventKinds.PlayerEntity => _combat.HeroConcealed,
        var leader => _combat.Concealed.Contains(leader),
    };

    // A critter leaves its leader or loses it (0x45E040: a concealed leaver is revealed with 0x45EE30, its followers with it). The session adds a concealment only in the hero's chain, so a leave drops the
    // leaver's whole follower tree, concealed or not (the original leaves a follower of a leaver concealed that has stood up on its own). Call before the links change.
    private void DropConcealmentOfSubtree(string critter)
    {
        _combat.Reveal(critter);
        foreach (var entity in _followers.TreeOf(critter)) _combat.Reveal(entity);
    }

    // The leave's concealment (0x45E040): a level-5 interrupt of the leaver, concealed or not, then, for a concealed leaver only, 0x45EE30 with 0 on it and its followers. Call before the links change.
    private void LeaveConcealment(string critter)
    {
        var concealed = _combat.Concealed.Contains(critter);
        DropConcealmentOfSubtree(critter);
        NoteConcealment(critter, null);
        if (concealed) NoteConcealmentOfGroup(critter, false);
    }

    // The death's forced leave (0x45DA20, 0x45E040): the flags it shares with its leader go, and a concealed one is hidden no more, nor is who follows it. The array is FollowerArrays' matter, the leader stays, and the kill has ended the runs, so no interrupt is told.
    private void LeaveOnDeath(string entity)
    {
        if (_followers.LeaderOf(entity) is null) return;
        LeaveFlagsOfLeader(entity);
        if (!_combat.Concealed.Contains(entity)) return;
        DropConcealmentOfSubtree(entity);
        foreach (var follower in _followers.TreeOf(entity)) NoteConcealment(follower, false);
    }

    private SessionConcealmentState CaptureConcealment() =>
        new(_hero is not null && _combat.HeroConcealed, _combat.Concealed.ToArray());
}
