using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>Bounds of the experience domain (ARC-WORLD-030; project policy, the source has none).</summary>
public static class SessionExperienceLimits
{
    /// <summary>The largest magnitude of one award and of a quest table value: far above the installed tables (a few
    /// thousand), low enough that the difficulty and effect changes never overflow (the effect aggregation saturates at
    /// ±1,000,000,000).</summary>
    public const int MaxAward = 100_000_000;
    /// <summary>The largest experience worth or pool of an NPC.</summary>
    public const int MaxWorth = 100_000_000;
}

/// <summary>
/// The experience data a session awards with (ARC-WORLD-030), built by the host from the data tables (Data
/// <c>ExperienceTables</c>): the level thresholds, the quest experience of each experience level (<c>rules\xp_quest.mes</c>;
/// a level without an entry gives 0) and each quest's experience level (<c>rules\gamequest.mes</c>; a quest without an entry
/// is level 1). Data, not state: never saved.
/// </summary>
public sealed class SessionExperienceRules
{
    private readonly ReadOnlyDictionary<int, int> _questExperience;
    private readonly ReadOnlyDictionary<int, int> _questLevels;
    private readonly ReadOnlyDictionary<int, int> _questAlignments;

    private SessionExperienceRules(ExperienceTable levels, Dictionary<int, int> questExperience, Dictionary<int, int> questLevels, Dictionary<int, int> questAlignments)
    {
        Levels = levels;
        _questExperience = new(questExperience);
        _questLevels = new(questLevels);
        _questAlignments = new(questAlignments);
    }

    public ExperienceTable Levels { get; }

    /// <summary>The rules, or null when a table is missing, a quest experience value is beyond
    /// <see cref="SessionExperienceLimits.MaxAward"/> or a quest level is listed for a number outside 1000..1999.</summary>
    public static SessionExperienceRules? Create(ExperienceTable? levels, IReadOnlyDictionary<int, int>? questExperience,
        IReadOnlyDictionary<int, int>? questLevels, IReadOnlyDictionary<int, int>? questAlignments = null)
    {
        if (levels is null || questExperience is null || questLevels is null) return null;
        var experience = questExperience.ToDictionary(pair => pair.Key, pair => pair.Value);
        var quests = questLevels.ToDictionary(pair => pair.Key, pair => pair.Value);
        if (experience.Values.Any(value => Math.Abs((long)value) > SessionExperienceLimits.MaxAward) ||
            quests.Keys.Any(quest => !SessionStoryLimits.IsQuest(quest))) return null;
        var alignments = (questAlignments ?? new Dictionary<int, int>()).ToDictionary(pair => pair.Key, pair => pair.Value);
        if (alignments.Keys.Any(quest => !SessionStoryLimits.IsQuest(quest)) || alignments.Values.Any(value => Math.Abs((long)value) > SessionExperienceLimits.MaxAward)) return null;
        return new(levels, experience, quests, alignments);
    }

    /// <summary>The experience of a quest experience level (0x4C53C0): its table value, 0 without an entry.</summary>
    [OriginalFunction(0x4C53C0, OriginalFunctionScope.Full)]
    public int QuestExperience(int experienceLevel) => _questExperience.GetValueOrDefault(experienceLevel);

    /// <summary>ARC-SCRIPT-2956: the alignment change a quest's completion gives the PC (the second number of its <c>rules\gamequest.mes</c> entry), 0 without an entry.</summary>
    public int QuestAlignment(int quest) => _questAlignments.GetValueOrDefault(quest);

    /// <summary>A quest's experience level: its <c>rules\gamequest.mes</c> value, 1 without an entry.</summary>
    public int QuestLevel(int quest) => _questLevels.GetValueOrDefault(quest, 1);
}

/// <summary>
/// The hero's experience: level, experience and unspent points as saved, and, with experience data, what the next level
/// still needs (<see cref="ExperienceRules.ToNextLevel"/>) and the progress toward it in thousandths
/// (<see cref="ExperienceRules.Progress"/>); both are null without data.
/// </summary>
public sealed record SessionExperienceView(int Level, int Experience, int UnspentPoints, int? ToNextLevel, int? Progress);

/// <summary>
/// One NPC's experience values (OBJ_F_NPC_EXPERIENCE_WORTH and _POOL): as its map data loads them (the host's input) or as
/// the session saved them after it changed them. <see cref="Worth"/> is what a kill and each hit are measured against,
/// <see cref="Pool"/> what hits can still give.
/// </summary>
public readonly record struct SessionNpcExperience(string Entity, int Worth, int Pool);

/// <summary>Saved experience records of the NPCs the session changed, in ordinal entity order (snapshot schema 14).</summary>
public sealed class SessionExperienceState
{
    internal SessionExperienceState(SessionNpcExperience[] npcs) => Npcs = Array.AsReadOnly(npcs);

    public static SessionExperienceState Empty { get; } = new([]);

    public IReadOnlyList<SessionNpcExperience> Npcs { get; }
}

/// <summary>
/// What one award gave the hero: <see cref="Award"/> is the experience added after the difficulty and the hero's experience
/// effects (before the 0..2,000,000,000 clamp), <see cref="LevelsGained"/> and <see cref="PointsGained"/> the levels written
/// and their points (before the unspent cap), and <see cref="Followers"/> the PC level step the source passes to its followers
/// and nearby waiting followers (<see cref="ExperienceRules.FollowerLevel"/>), null when the recalculation stopped before it.
/// The host passes the step to <see cref="GameSessionOwner.LevelFollower"/> for each follower and nearby waiting follower,
/// also when the result is NoChange (at the last level an award can leave the hero unchanged and still step the followers, as
/// the source does). <see cref="Purchases"/> are what the hero's auto-level scheme bought at each level written (ARC-WORLD-036),
/// in order; null when it bought nothing. <see cref="LevelUps"/> are the level-up messages of the levels written (ARC-UI-046),
/// in order; null when no level was written.
/// </summary>
public sealed record SessionExperienceAward(int Award, int LevelsGained, int PointsGained, FollowerLevelStep? Followers,
    IReadOnlyList<AdvancementPurchase>? Purchases = null, IReadOnlyList<SessionLevelUp>? LevelUps = null);

/// <summary>
/// The level-up message of one level the hero's recalculation writes in its normal branch (ARC-UI-046, ledger OL27, 0x4A69C0):
/// the new level, then either the points line (<see cref="Points"/>, for a hero without an auto-level scheme; the active
/// <see cref="ExperienceRuleProfile.LevelMessagePointsBeforeCap"/> decides it, OL28) or the scheme's text (<see cref="Scheme"/>).
/// The source posts one per level for the local PC only: the last-level branch and a follower's level update post none.
/// </summary>
public sealed record SessionLevelUp(int Level, int Points, SessionLevelUpScheme? Scheme);

/// <summary>
/// What a level's scheme text names (0x4A7030): a scheme number without a rule (<see cref="HasRule"/> false: message 4), or the
/// purchases of this level in order (none: message 3) and whether the rule completed (a space and message 1 follow).
/// </summary>
public sealed record SessionLevelUpScheme(bool HasRule, IReadOnlyList<AdvancementPurchase> Purchases, bool Completed);

/// <summary>An experience call: the hero's award (null when none was given: refused, a zero amount, a dead hero, an award
/// to nobody; set also for NoChange when an award left the hero unchanged, such as a negative one at 0 or the last-level
/// branch, whose follower step still applies) and the NPC's record after the call (null for a hero-only call or a refusal).</summary>
public sealed record SessionExperienceResult(GameSessionDisposition Disposition, GameSessionFailure Failure,
    SessionExperienceAward? Award, SessionNpcExperience? Npc, GameSessionVersion Version);

/// <summary>ARC-DEV-295: the awards of one <see cref="GameSessionOwner.RecordDamageExperience"/> call (the pool share and the kill
/// award, each null when it gave the hero nothing) and its failure, <see cref="GameSessionFailure.None"/> unless a step was refused.</summary>
public sealed record SessionDamageExperience(SessionExperienceAward? Hit, SessionExperienceAward? Kill, GameSessionFailure Failure);

/// <summary>The experience domain of one owner: its data and the NPC records it changed. Everybody reads them, only the methods here change them.</summary>
internal sealed class ExperienceDomain(SessionExperienceRules? rules)
{
    internal SessionExperienceRules? Rules { get; } = rules;
    private readonly Dictionary<string, SessionNpcExperience> _npcs = new(StringComparer.Ordinal);

    internal IReadOnlyDictionary<string, SessionNpcExperience> Npcs => _npcs;

    /// <summary>What an NPC is still worth to those who fight it changes: a hit drew from its pool, or its death paid out.</summary>
    internal void ChangeWorth(SessionNpcExperience npc) => _npcs[npc.Entity] = npc;

    internal SessionExperienceState Capture() =>
        new(_npcs.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value).ToArray());

    internal static bool Valid(SessionNpcExperience npc) => SessionValidation.Entity(npc.Entity) &&
        npc.Worth is >= 0 and <= SessionExperienceLimits.MaxWorth && npc.Pool is >= 0 and <= SessionExperienceLimits.MaxWorth;

    // NPC records are valid, unique, in ordinal order and within the caller's budget. The hero's experience is the hero's import.
    internal static GameSessionFailure Restore(SessionExperienceState saved, SessionExperienceRules? rules, GameSessionLimits limits,
        out ExperienceDomain experience)
    {
        experience = new(rules);
        if (saved.Npcs.Count > limits.MaxExperienceRecords) return GameSessionFailure.BudgetExceeded;
        string? previous = null;
        foreach (var npc in saved.Npcs)
        {
            if (!Valid(npc)) return GameSessionFailure.InvalidExperienceTarget;
            if (previous is not null && string.CompareOrdinal(previous, npc.Entity) >= 0) return GameSessionFailure.InvalidSnapshot;
            previous = npc.Entity;
            experience._npcs.Add(npc.Entity, npc);
        }
        return GameSessionFailure.None;
    }
}

/// <summary>A computed award: the hero after it and what it gave.</summary>
internal sealed record HeroAward(SessionHeroState Hero, SessionExperienceAward Award)
{
    /// <summary>ARC-SCRIPT-4036: the hero's sheet as each magick or tech point write of the scheme left it, in order; each rewields the hero when the award is committed.</summary>
    internal ImmutableArray<AdvancementSheet> PointWrites { get; init; } = [];

    internal bool Changed(SessionHeroState before) =>
        Hero.Experience != before.Experience || Hero.Level != before.Level || Hero.UnspentPoints != before.UnspentPoints ||
        !Hero.Stats.SequenceEqual(before.Stats) || Hero.Advancement != before.Advancement;
}

public sealed partial class GameSessionOwner
{
    /// <summary>The game difficulty awards follow (the player's setting, not saved; ARC-WORLD-030).</summary>
    public GameDifficulty Difficulty { get { ThrowIfDisposed(); return _difficulty; } }

    /// <summary>
    /// Switches the difficulty at once, like <see cref="SelectRules"/>: no revision, not saved. The same difficulty is
    /// <see cref="GameSessionDisposition.NoChange"/>; an undefined value is <see cref="GameSessionDisposition.Rejected"/>.
    /// </summary>
    public GameSessionDisposition SelectDifficulty(GameDifficulty difficulty)
    {
        ThrowIfDisposed();
        if (!Enum.IsDefined(difficulty)) return GameSessionDisposition.Rejected;
        if (difficulty == _difficulty) return GameSessionDisposition.NoChange;
        _difficulty = difficulty;
        return GameSessionDisposition.Changed;
    }

    /// <summary>The session's experience data, or null when it awards no experience.</summary>
    public SessionExperienceRules? Experience { get { ThrowIfDisposed(); return _experience.Rules; } }

    /// <summary>The hero's experience, or null for a session without a hero.</summary>
    public SessionExperienceView? QueryHeroExperience()
    {
        ThrowIfDisposed();
        if (_hero is null) return null;
        var hero = _hero.State;
        var table = _experience.Rules?.Levels;
        return new(hero.Level, hero.Experience, hero.UnspentPoints,
            table is null ? null : Simulation.Character.ExperienceRules.ToNextLevel(table, hero.Level, hero.Experience),
            table is null ? null : Simulation.Character.ExperienceRules.Progress(table, hero.Level, hero.Experience, _rules.Experience));
    }

    /// <summary>An NPC's saved experience record, or null while the session never changed it. An invalid entity id throws.</summary>
    internal SessionNpcExperience? QueryNpcExperience(string entity)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) throw new ArgumentException("Invalid entity id.", nameof(entity));
        return _experience.Npcs.TryGetValue(entity, out var record) ? record : null;
    }

    /// <summary>
    /// Gives the hero experience as 0x45F110 does: a zero amount changes nothing; otherwise the
    /// difficulty changes it (<see cref="Simulation.Character.ExperienceRules.AdjustForDifficulty"/>), a dead hero gets
    /// nothing, the hero's experience effects (<c>xpgain</c>) change it, the sum is clamped to 0..2,000,000,000 and the level is
    /// recalculated (<see cref="Simulation.Character.ExperienceRules.Advance"/>): every level reached is written with its
    /// points, unspent points stay at most 56, and the hero stays at level 50 (ledger XP5). With scheme data the hero's auto-level
    /// scheme spends each level's points as it is written (ARC-WORLD-036; a run past the pool bound buys nothing). Refused, in order: no hero or no experience data
    /// (<see cref="GameSessionFailure.ExperienceUnavailable"/>), an amount beyond <see cref="SessionExperienceLimits.MaxAward"/>
    /// (<see cref="GameSessionFailure.InvalidExperience"/>), the version, the revision. One revision when the hero changed.
    /// </summary>
    public SessionExperienceResult AwardHeroExperience(GameSessionVersion expected, int amount)
    {
        ThrowIfDisposed();
        if (_hero is null || _experience.Rules is null) return RejectExperience(GameSessionFailure.ExperienceUnavailable);
        if (Math.Abs((long)amount) > SessionExperienceLimits.MaxAward) return RejectExperience(GameSessionFailure.InvalidExperience);
        if (!IsCurrent(expected)) return RejectExperience(GameSessionFailure.StaleVersion);
        return CommitExperience(Give(amount), null, null);
    }

    /// <summary>
    /// The experience of a quest experience level (<see cref="SessionExperienceRules.QuestExperience"/>) given as
    /// <see cref="AwardHeroExperience"/>: the dialog <c>XP</c> action and the script action that gives quest experience. Any
    /// level is looked up; one without an entry gives 0, which changes nothing.
    /// </summary>
    public SessionExperienceResult AwardQuestExperience(GameSessionVersion expected, int experienceLevel)
    {
        ThrowIfDisposed();
        if (_hero is null || _experience.Rules is null) return RejectExperience(GameSessionFailure.ExperienceUnavailable);
        return AwardHeroExperience(expected, _experience.Rules.QuestExperience(experienceLevel));
    }

    /// <summary>
    /// One hit on an NPC with an attacker (0x4B4390): while the NPC's pool holds experience, the hit takes its
    /// share (<see cref="Simulation.Character.ExperienceRules.DamageShare"/>) from the pool, and the hero gets it as
    /// <see cref="AwardHeroExperience"/> when <paramref name="byHero"/>: another attacker (a follower included) empties the pool
    /// for nothing. <paramref name="loaded"/> is the NPC's map data, read only while the session has no record of it;
    /// <paramref name="damage"/> is the hit's hit-point damage (<see cref="LifeOutcome.HitPointDamage"/>) and
    /// <paramref name="maxHitPoints"/> the NPC's maximum. The host calls this only for an NPC that is not turned to stone, as the
    /// source does. Refused, in order: no experience data, or no hero for <paramref name="byHero"/>
    /// (<see cref="GameSessionFailure.ExperienceUnavailable"/>); an invalid entity, worth or pool
    /// (<see cref="GameSessionFailure.InvalidExperienceTarget"/>); a damage outside 0..1,000,000 or a maximum outside
    /// 1..1,000,000 (<see cref="GameSessionFailure.InvalidExperience"/>); the version; a new record beyond the budget; the
    /// revision.
    /// </summary>
    public SessionExperienceResult RecordNpcDamage(GameSessionVersion expected, SessionNpcExperience loaded, int damage, int maxHitPoints,
        bool byHero)
    {
        ThrowIfDisposed();
        if (_experience.Rules is null || (byHero && _hero is null)) return RejectExperience(GameSessionFailure.ExperienceUnavailable);
        if (!ExperienceDomain.Valid(loaded)) return RejectExperience(GameSessionFailure.InvalidExperienceTarget);
        if (damage is < 0 or > LifeLimits.MaxAmount || maxHitPoints is < 1 or > LifeLimits.MaxAmount)
            return RejectExperience(GameSessionFailure.InvalidExperience);
        if (!IsCurrent(expected)) return RejectExperience(GameSessionFailure.StaleVersion);
        var record = _experience.Npcs.TryGetValue(loaded.Entity, out var saved) ? saved : loaded;
        if (record.Pool <= 0) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, record, Version);
        var (award, pool) = Simulation.Character.ExperienceRules.DamageShare(record.Worth, record.Pool, damage, maxHitPoints);
        return CommitExperience(byHero ? Give(award) : null, record, record with { Pool = pool });
    }

    /// <summary>
    /// An NPC's death (0x45DA20): when <paramref name="creditsHero"/> (the killer is the hero or a
    /// critter whose leader is the hero), the hero gets a fifth of the NPC's worth
    /// (<see cref="Simulation.Character.ExperienceRules.KillAward"/>) as <see cref="AwardHeroExperience"/> and the worth becomes 0,
    /// so the same NPC never pays twice; any other death changes nothing. The host calls this after the dying script and only
    /// for an NPC. Refused as <see cref="RecordNpcDamage"/>; a credited kill needs a hero.
    /// </summary>
    public SessionExperienceResult RecordNpcKill(GameSessionVersion expected, SessionNpcExperience loaded, bool creditsHero)
    {
        ThrowIfDisposed();
        if (_experience.Rules is null || (creditsHero && _hero is null)) return RejectExperience(GameSessionFailure.ExperienceUnavailable);
        if (!ExperienceDomain.Valid(loaded)) return RejectExperience(GameSessionFailure.InvalidExperienceTarget);
        if (!IsCurrent(expected)) return RejectExperience(GameSessionFailure.StaleVersion);
        var record = _experience.Npcs.TryGetValue(loaded.Entity, out var saved) ? saved : loaded;
        if (!creditsHero) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, record, Version);
        return CommitExperience(Give(Simulation.Character.ExperienceRules.KillAward(record.Worth)), record, record with { Worth = 0 });
    }

    /// <summary>
    /// ARC-COMBAT-2873 (0x45DA20 calls 0x45DC90 with flag 1 right after the experience award): the killer's PC leader, the hero, moves its stored alignment toward the dead NPC's (<see cref="Simulation.Skills.PickPocketRules.AlignmentAfterKill"/>:
    /// the victim's alignment as the getter 0x4B0490 reads it (<see cref="KillAlignment"/>: a script's write and the effect list, ARC-WORLD-5086), the hero's through the same getter for the "no better than the victim" test (<see cref="HeroStepAlignment"/>, ARC-WORLD-5093) and the stored one for the change), the followers armed as for any alignment change, in a revision of its own. A victim the hero summoned
    /// (the step's one early exit: the spell flag 0x4000 held by a run the hero cast, 0x459040) changes nothing, and neither does a session without a hero. The caller tests the kill, the dying script's veto and the PC leader.
    /// Returns the failure of a refused write (none otherwise).
    /// </summary>
    internal GameSessionFailure RunKillAlignment(SessionCritterCombat victim)
    {
        if (_hero is not { } hero) return GameSessionFailure.None;
        if (_inventory.Objects.CreatedObject(victim.Entity) is { Summoner: SessionEventKinds.PlayerEntity } made && (made.SpellFlags & SessionCreatedObject.SummonedFlag) != 0) return GameSessionFailure.None;
        if (Simulation.Skills.PickPocketRules.AlignmentAfterKill(KillAlignment(victim), HeroStepAlignment(), hero.State.Alignment) is not { } next) return GameSessionFailure.None;
        var changed = ChangeHeroAlignment(Version, next);
        return changed.Disposition == GameSessionDisposition.Rejected ? changed.Failure : GameSessionFailure.None;
    }

    /// <summary>
    /// ARC-SCRIPT-2859 (0x45DA20, the loop after the award, the alignment step and the kill log): the leader-killing script (point 20) of each direct follower of the hero, for an NPC that died with a PC leader behind its killer
    /// (the hero, or a critter the hero leads: the same test as the kill award). The followers are taken first and asked in array order, as the original copies the list before it runs the scripts; the answers are ignored. A host that
    /// throws ends the loop (the death is committed). Without a host nothing runs.
    /// </summary>
    internal void RunLeaderKilling(string victim)
    {
        if (LeaderKillingScript is not { } script) return;
        var map = _actor.Map.RuntimeMap;
        // The original's array holds the living only (a follower that died earlier left it in its own kill step, 0x45DFC0); the session keeps a dead follower in its party order, so one with a death time is left out. The victim itself
        // is still in the array when the loop runs (its party leave follows), so it is asked too.
        foreach (var follower in FollowersOf(SessionEventKinds.PlayerEntity).Where(entity => entity == victim || !(_life.Critters.TryGetValue(entity, out var record) && record.DeathTimeMs is not null)).ToArray())
        {
            try { script(new(victim, map, follower)); }
            catch (Exception error) when (SessionHostErrors.Caught(error, nameof(LeaderKillingScript))) { return; }
        }
    }

    /// <summary>
    /// ARC-DEV-295 (B39): the experience steps of one damage step that did not come from a weapon swing or shot, such as a spell's or a
    /// PC-placed trap's. In the original they sit inside the damage function (0x4B4390, XP10) and its death notification (0x45DA20, XP9),
    /// so every damage step with a source object (the packet's +0x30: a spell run's other object, else its parent, DH1) pays them, whoever
    /// called it; a step with no source (burn, a script's damage) pays nothing. The pool share leaves the NPC's pool whatever the source
    /// is, and the hero gets it only when <paramref name="source"/> is the hero; a death gives the kill award to a source that is the
    /// hero or led by the hero. <paramref name="outcome"/> is the life step that was just applied to <paramref name="victim"/>,
    /// <paramref name="maxHitPoints"/> the victim's maximum before the step; <paramref name="deathStopped"/> (ARC-DEV-312: the step's <see cref="SessionLifeResult.DeathStopped"/>) leaves the kill award out. A missing source, a victim that is no NPC or no experience
    /// data changes nothing. A refused pool step stops before the kill step, as the attack paths do.
    /// </summary>
    public SessionDamageExperience RecordDamageExperience(GameSessionVersion expected, SessionCritterCombat victim, LifeOutcome outcome,
        int maxHitPoints, SessionCombatant? source, bool deathStopped = false)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(victim);
        ArgumentNullException.ThrowIfNull(outcome);
        if (source is null) return new(null, null, GameSessionFailure.None);
        // ARC-COMBAT-2874: the kill log (0x4F5330) follows the alignment step and precedes the loop, as on the attack paths.
        // ARC-SCRIPT-2859: the kill step's leader-killing loop follows the award (and runs without experience data, which only leaves the award out).
        bool LeaderKills() => outcome.Events.HasFlag(LifeEvents.Died) && !deathStopped && (source.IsHero || PcLeads(source.Entity!));
        if (_experience.Rules is null)
        {
            // ARC-COMBAT-2873: the alignment step (0x45DC90) between the award and the loop; a refused alignment write ends the step as a refused kill award does.
            if (LeaderKills())
            {
                var failure = RunKillAlignment(victim);
                if (failure == GameSessionFailure.None) failure = RecordKillLog(Levelled(victim));
                if (failure != GameSessionFailure.None) return new(null, null, failure);
                RunLeaderKilling(victim.Entity);
            }
            return new(null, null, GameSessionFailure.None);
        }
        SessionExperienceAward? hitAward = null, killAward = null;
        // ARC-DEV-302: a stone the spells wrote counts as the data's.
        if (outcome.HitPointDamage > 0 && !WithWrittenHolds(victim.Entity, victim.Facts, victim.StoredEffects).Traits.HasFlag(LifeTraits.Stoned))
        {
            var hit = RecordNpcDamage(expected, victim.Experience, Math.Min(outcome.HitPointDamage, LifeLimits.MaxAmount),
                Math.Clamp(maxHitPoints, 1, LifeLimits.MaxAmount), byHero: source.IsHero);
            hitAward = hit.Award;
            if (hit.Disposition == GameSessionDisposition.Rejected) return new(hitAward, null, hit.Failure);
        }
        // ARC-DEV-312: a death the dying script stopped pays no kill award (the kill function ends before it).
        if (outcome.Events.HasFlag(LifeEvents.Died) && !deathStopped)
        {
            var kill = RecordNpcKill(Version, victim.Experience, creditsHero: source.IsHero || PcLeads(source.Entity!));
            killAward = kill.Award;
            if (kill.Disposition == GameSessionDisposition.Rejected) return new(hitAward, killAward, kill.Failure);
            if (LeaderKills())
            {
                var failure = RunKillAlignment(victim);
                if (failure == GameSessionFailure.None) failure = RecordKillLog(Levelled(victim));
                if (failure != GameSessionFailure.None) return new(hitAward, killAward, failure);
                RunLeaderKilling(victim.Entity);
            }
        }
        return new(hitAward, killAward, GameSessionFailure.None);
    }

    /// <summary>
    /// The hero after an award, or null when the source gives nothing: a zero amount (before any change) or a dead hero
    /// (after the difficulty, as in the source). Needs a hero and experience data.
    /// </summary>
    internal HeroAward? Give(long amount) => Gain(amount, _effects.Maximum(EffectSpecial.XpGain, HeroInnateRules())) is { } gain ? GiveGain(gain) : null;

    /// <summary>ARC-SCRIPT-2410: the experience an award of <paramref name="amount"/> gives under the hero's experience gain <paramref name="modifiers"/> (the difficulty first, as the award of <see cref="AwardHeroExperience"/> does), or null when the source gives nothing: a zero amount or a dead hero.</summary>
    internal int? Gain(long amount, IReadOnlyList<EffectModifier> modifiers)
    {
        if (amount == 0) return null;
        var adjusted = Simulation.Character.ExperienceRules.AdjustForDifficulty(amount, _difficulty);
        var life = _life.Hero!.Value.State;
        if (LifeRules.Evaluate(life, HeroLifeFacts(life)).IsDead) return null;
        return EffectModifiers.Apply(adjusted, modifiers);
    }

    /// <summary>ARC-SCRIPT-2410: the hero after an award whose experience <paramref name="gain"/> is already computed (<see cref="Gain"/>), over the hero as it is now or over <paramref name="from"/> (a move that gives several awards plans each over the hero as the one before left it).</summary>
    internal HeroAward GiveGain(int gain, SessionHeroState? from = null)
    {
        var hero = from ?? _hero!.State;
        var experience = (int)Math.Clamp(hero.Experience + (long)gain, SessionHeroLimits.MinExperience, SessionHeroLimits.MaxExperience);
        return RecalculateHero(experience, gain, from);
    }

    /// <summary>The hero's level recalculation over a stored <paramref name="experience"/>: the hero after it and what it gave, <paramref name="award"/> being the amount the award reports.</summary>
    /// <remarks>The recalculation 0x4A69C0 (ledger XP5): the award (0x45F110) and the stat setter's experience case (ARC-MAGIC-1628) both end here. Needs a hero and experience data.</remarks>
    internal HeroAward RecalculateHero(int experience, int award, SessionHeroState? from = null)
    {
        var hero = from ?? _hero!.State;
        var life = _life.Hero!.Value.State;
        // The hero's scheme spends each level's points as the level is written (ARC-WORLD-036), over a running copy of its sheet.
        var sheet = AdvancementDomain.HeroSheet(hero);
        var purchases = new List<AdvancementPurchase>();
        // ARC-UI-046: one message per level written; a hero with a scheme number gets its scheme's text instead of the points.
        var levelUps = new List<SessionLevelUp>();
        var writes = ImmutableArray.CreateBuilder<AdvancementSheet>();
        var schemeNumber = hero.Advancement.AutoLevelScheme;
        Func<int, int, int>? spend = null;
        if (_advancement.Rules is { } rules && rules.Scheme(schemeNumber) is { } scheme)
        {
            var modifiers = AdvancementDomain.HeroModifiers(_hero!, _effects, life.PoisonLevel, HeroInnateRules());
            spend = (level, unspent) =>
            {
                var outcome = AutoLevelRules.Apply(sheet with { Level = level, UnspentPoints = unspent }, modifiers, scheme, null, npc: false,
                    rules.SpellWillpower);
                // A run past the pools' bound buys nothing; the level's points stay unspent.
                if (!AdvancementDomain.HeroBounded(outcome.Sheet)) return unspent;
                sheet = outcome.Sheet;
                writes.AddRange(outcome.PointWrites);
                purchases.AddRange(outcome.Purchases);
                levelUps[^1] = levelUps[^1] with { Scheme = new(true, outcome.Purchases.ToArray(), outcome.Completed) };
                return sheet.UnspentPoints;
            };
        }
        var noRule = schemeNumber == 0 ? null : new SessionLevelUpScheme(false, [], false);
        var withRule = new SessionLevelUpScheme(true, [], false);
        void Written(Simulation.Character.ExperienceLevelWritten level) => levelUps.Add(new(level.Level,
            Simulation.Character.ExperienceRules.LevelMessagePoints(level, _rules.Experience), spend is null ? noRule : withRule));
        var advance = Simulation.Character.ExperienceRules.Advance(_experience.Rules!.Levels, hero.Level, experience, hero.UnspentPoints, spend,
            Written);
        sheet = sheet with { Level = advance.Level, UnspentPoints = advance.UnspentPoints };
        return new(AdvancementDomain.WithSheet(hero, sheet, advance.Experience),
            new(award, advance.LevelsGained, advance.PointsGained, advance.Followers, purchases.Count == 0 ? null : purchases.AsReadOnly(),
                levelUps.Count == 0 ? null : levelUps.AsReadOnly()))
        { PointWrites = writes.ToImmutable() };
    }

    // Every experience call commits here after its own checks: NoChange when neither the hero nor the NPC record changes, else
    // the record budget and the revision, then one revision for both.
    private SessionExperienceResult CommitExperience(HeroAward? award, SessionNpcExperience? before, SessionNpcExperience? after)
    {
        var heroChanged = award is not null && award.Changed(_hero!.State);
        var npcChanged = after is { } next && next != before;
        if (!heroChanged && !npcChanged) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, award?.Award, after, Version);
        if (npcChanged && !_experience.Npcs.ContainsKey(after!.Value.Entity) && _experience.Npcs.Count >= _limits.MaxExperienceRecords)
            return RejectExperience(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return RejectExperience(GameSessionFailure.RevisionExhausted);
        if (heroChanged) _hero!.Apply(award!.Hero);
        if (npcChanged) _experience.ChangeWorth(after!.Value);
        if (heroChanged) RewieldHeroPointWrites(award!.PointWrites);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, award?.Award, after, Version);
    }

    private SessionExperienceResult RejectExperience(GameSessionFailure failure) =>
        new(GameSessionDisposition.Rejected, failure, null, null, new(_identity, _revision));
}
