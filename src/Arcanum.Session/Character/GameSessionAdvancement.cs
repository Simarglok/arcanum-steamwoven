using System.Collections.Immutable;
using System.Collections.ObjectModel;
using Arcanum.Data.Characters;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

/// <summary>Bounds of the advancement domain (ARC-WORLD-036; project policy, the source has none).</summary>
public static class SessionAdvancementLimits
{
    /// <summary>The largest hit or fatigue points the hero holds: above what a pre-made hero's points can buy (5 at the start and
    /// 59 for levels 2..50), low enough that the effect bounds of the hero's maxima keep holding. A scheme run that would take the
    /// hero past it buys nothing (a project guard; no installed hero comes near it).</summary>
    public const int MaxHeroPoolPoints = 100;
    /// <summary>The scheme numbers the source looks up (1..49 the user file, 50..199 the game file); 0 is none.</summary>
    public const int MaxScheme = 199;
}

/// <summary>
/// The hero's purchasable fields besides its stats (ARC-WORLD-036): the stored basic and tech skill fields (points in bits
/// 0..5, training in bits 6..7), the sixteen college levels, the eight tech degrees, the bought hit and fatigue points, and
/// the auto-level scheme (0: none), and the mastered college (−1 none, ARC-MAGIC-004, snapshot schema 25). A pre-made hero starts
/// with none of them bought, no mastery and its prototype's scheme.
/// </summary>
public sealed record SessionHeroAdvancement(ImmutableArray<int> BasicSkills, ImmutableArray<int> TechSkills, ImmutableArray<int> Colleges,
    ImmutableArray<int> TechDegrees, int HitPointPoints, int FatiguePoints, int AutoLevelScheme, int MasteredCollege = SpellBookRules.NoMastery)
{
    /// <summary>Equality compares the arrays' values.</summary>
    public bool Equals(SessionHeroAdvancement? other) => other is not null && Same(BasicSkills, other.BasicSkills) &&
        Same(TechSkills, other.TechSkills) && Same(Colleges, other.Colleges) && Same(TechDegrees, other.TechDegrees) &&
        HitPointPoints == other.HitPointPoints && FatiguePoints == other.FatiguePoints && AutoLevelScheme == other.AutoLevelScheme &&
        MasteredCollege == other.MasteredCollege;

    public override int GetHashCode() => HashCode.Combine(HitPointPoints, FatiguePoints, AutoLevelScheme, Hash(BasicSkills), Hash(Colleges));

    private static bool Same(ImmutableArray<int> a, ImmutableArray<int> b) => a.IsDefault ? b.IsDefault : !b.IsDefault && a.SequenceEqual(b);

    private static int Hash(ImmutableArray<int> values)
    {
        var hash = new HashCode();
        if (!values.IsDefault) foreach (var value in values) hash.Add(value);
        return hash.ToHashCode();
    }

    public static SessionHeroAdvancement None { get; } = new([.. new int[AutoLevelRules.BasicSkills]], [.. new int[AutoLevelRules.TechSkills]],
        [.. new int[AutoLevelRules.Colleges]], [.. new int[AutoLevelRules.TechDisciplines]], 0, 0, 0);

    /// <summary>The same fields with only the scheme set (a new hero).</summary>
    public static SessionHeroAdvancement WithScheme(int scheme) => None with { AutoLevelScheme = scheme };

    internal bool IsValid() =>
        Length(BasicSkills, AutoLevelRules.BasicSkills, 255) && Length(TechSkills, AutoLevelRules.TechSkills, 255) &&
        Length(Colleges, AutoLevelRules.Colleges, AutoLevelRules.SpellsPerCollege) &&
        Length(TechDegrees, AutoLevelRules.TechDisciplines, AutoLevelRules.MaxDegree) &&
        HitPointPoints is >= 0 and <= SessionAdvancementLimits.MaxHeroPoolPoints &&
        FatiguePoints is >= 0 and <= SessionAdvancementLimits.MaxHeroPoolPoints && AutoLevelScheme is >= 0 and <= SessionAdvancementLimits.MaxScheme &&
        MasteredCollege is >= SpellBookRules.NoMastery and < SpellBookRules.Colleges;

    private static bool Length(ImmutableArray<int> values, int length, int max) =>
        !values.IsDefault && values.Length == length && values.All(v => v >= 0 && v <= max);
}

/// <summary>
/// The scheme data a session buys with (ARC-WORLD-036), built by the host from the data (<see cref="AutoLevelTables"/> and
/// <see cref="AutoLevelRules.Parse"/>): the parsed rule of each scheme number that has one, and the willpower each of the 80
/// spells needs. Data, not state: never saved.
/// </summary>
public sealed class SessionAutoLevelRules
{
    private readonly ReadOnlyDictionary<int, AutoLevelScheme> _schemes;

    private SessionAutoLevelRules(Dictionary<int, AutoLevelScheme> schemes, ImmutableArray<int> spellWillpower)
    {
        _schemes = new(schemes);
        SpellWillpower = spellWillpower;
    }

    public ImmutableArray<int> SpellWillpower { get; }

    /// <summary>The rules, or null when a scheme number is outside 1..199, a rule is missing, or the willpower minima are not 80.</summary>
    public static SessionAutoLevelRules? Create(IReadOnlyDictionary<int, AutoLevelScheme>? schemes, IReadOnlyList<int>? spellWillpower)
    {
        if (schemes is null || spellWillpower is null || spellWillpower.Count != AutoLevelRules.Spells) return null;
        var copy = new Dictionary<int, AutoLevelScheme>();
        foreach (var (number, scheme) in schemes)
        {
            if (number is < 1 or > SessionAdvancementLimits.MaxScheme || scheme is null || scheme.Steps.IsDefault) return null;
            copy.Add(number, scheme);
        }
        return new(copy, [.. spellWillpower]);
    }

    /// <summary>The rule of a scheme number, or null for 0, another number or one without a rule (the source then buys nothing).</summary>
    public AutoLevelScheme? Scheme(int number) => _schemes.GetValueOrDefault(number);
}

/// <summary>
/// One NPC's advancement (ARC-WORLD-036): its sheet (level, points, stats, skills, colleges, degrees, pools) and its auto-level
/// scheme, as its map data loads them (the host's input) or as the session saved them after a level update.
/// </summary>
public sealed record SessionNpcAdvancement(string Entity, AdvancementSheet Sheet, int AutoLevelScheme);

/// <summary>
/// Whose auto-level scheme a script sets (SCR action 139, ARC-SCRIPT-016): the hero, or an NPC with its map data (sheet and scheme,
/// read only while the session has no record of it).
/// </summary>
public sealed class SessionSchemeTarget
{
    private SessionSchemeTarget(SessionNpcAdvancement? npc) => Npc = npc;

    public static SessionSchemeTarget Hero { get; } = new(null);

    public static SessionSchemeTarget ForNpc(SessionNpcAdvancement loaded) => new(loaded ?? throw new ArgumentNullException(nameof(loaded)));

    /// <summary>The NPC's loaded record, or null for the hero.</summary>
    public SessionNpcAdvancement? Npc { get; }
}

/// <summary>A scheme change: the scheme the target holds after the call (null for a refusal).</summary>
public sealed record SessionSchemeResult(GameSessionDisposition Disposition, GameSessionFailure Failure, int? Scheme, GameSessionVersion Version);

/// <summary>The PC level steps a waiting follower missed while its sheet could not be read (ARC-WORLD-047), in order.</summary>
public sealed record SessionMissedLevelSteps(string Entity, IReadOnlyList<MissedLevelStep> Steps);

/// <summary>Saved advancement records of the NPCs the session levelled, in ordinal entity order (snapshot schema 20), and the waiting
/// followers' missed level steps, in ordinal entity order (snapshot schema 33).</summary>
public sealed class SessionAdvancementState
{
    internal SessionAdvancementState(SessionNpcAdvancement[] npcs, SessionMissedLevelSteps[] missed)
    {
        Npcs = Array.AsReadOnly(npcs);
        Missed = Array.AsReadOnly(missed);
    }

    public static SessionAdvancementState Empty { get; } = new([], []);

    public IReadOnlyList<SessionNpcAdvancement> Npcs { get; }
    public IReadOnlyList<SessionMissedLevelSteps> Missed { get; }
}

/// <summary>A deferred level step: the follower's missed steps after the call (null for a refusal).</summary>
public sealed record SessionDeferLevelResult(GameSessionDisposition Disposition, GameSessionFailure Failure, IReadOnlyList<MissedLevelStep>? Steps,
    GameSessionVersion Version);

/// <summary>
/// A follower's level update: its level after the step and the points it gained, the scheme run (null when the level stayed:
/// the source runs the scheme only after a rise), the record after the call (null for a refusal).
/// </summary>
public sealed record SessionFollowerLevelResult(GameSessionDisposition Disposition, GameSessionFailure Failure, FollowerLevelUp? Level,
    AutoLevelOutcome? Scheme, SessionNpcAdvancement? Record, GameSessionVersion Version)
{
    /// <summary>ARC-SCRIPT-4021: the first rewield (0x465530) of the scheme's magick and tech point writes that could not run (None when every one ran or there were none); the level stands either way.</summary>
    public GameSessionFailure RewieldFailure { get; init; }
    /// <summary>ARC-COMBAT-5649: the first strength write of the scheme whose encumbrance recalculation (0x45F820) could not run whole, although the original's cannot fail (EventConflict: the entries follow the level, its fatigue timer could not be set; None when every one ran, none changed the level or there were none); the level stands either way.</summary>
    public GameSessionFailure EncumbranceFailure { get; init; }
    /// <summary>ARC-SCRIPT-4021: the lines the rewielded items' wield scripts printed, in order (the NPC triggerer's reading).</summary>
    public IReadOnlyList<SessionScriptMessage> Messages { get; init; } = [];
    /// <summary>ARC-SCRIPT-4021: the eye candy the same scripts made, in order.</summary>
    public IReadOnlyList<ScrEyeCandy> EyeCandies { get; init; } = [];
}

/// <summary>The advancement domain of one owner: its scheme data and the NPC records it changed. Everybody reads them, only the methods here change them.</summary>
internal sealed class AdvancementDomain(SessionAutoLevelRules? rules)
{
    internal SessionAutoLevelRules? Rules { get; } = rules;
    private readonly Dictionary<string, SessionNpcAdvancement> _npcs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<MissedLevelStep>> _missed = new(StringComparer.Ordinal);

    internal IReadOnlyDictionary<string, SessionNpcAdvancement> Npcs => _npcs;
    /// <summary>The level steps of the hero that a waiting follower missed, by follower.</summary>
    internal IReadOnlyDictionary<string, IReadOnlyList<MissedLevelStep>> Missed => _missed;

    /// <summary>The NPC's saved record, else <paramref name="loaded"/>; whether it is monstrous always comes from <paramref name="loaded"/>.</summary>
    internal SessionNpcAdvancement SavedOver(SessionNpcAdvancement loaded)
    {
        if (!_npcs.TryGetValue(loaded.Entity, out var saved)) return loaded;
        var sheet = saved.Sheet.WithMonstrous(loaded.Sheet.Monstrous);
        return ReferenceEquals(sheet, saved.Sheet) ? saved : saved with { Sheet = sheet };
    }

    /// <summary>An NPC advances: a level with what its scheme bought, or one point of that scheme on the way there.</summary>
    internal void Advance(SessionNpcAdvancement npc) => _npcs[npc.Entity] = npc;

    /// <summary>An NPC follows another auto-level scheme from now on.</summary>
    internal void FollowScheme(SessionNpcAdvancement npc, int scheme) => _npcs[npc.Entity] = npc with { AutoLevelScheme = scheme };

    /// <summary>An NPC masters a college.</summary>
    internal void MasterCollege(SessionNpcAdvancement npc, int college) => _npcs[npc.Entity] = npc with { Sheet = npc.Sheet with { MasteredCollege = college } };

    /// <summary>A stat of a levelled NPC is written, or put back when the rest of that write is refused.</summary>
    internal void WriteSheet(SessionNpcAdvancement npc, AdvancementSheet sheet) => _npcs[npc.Entity] = npc with { Sheet = sheet };

    /// <summary>A waiting follower misses a level step of the hero: all the steps it has to make up for now.</summary>
    internal void MissLevels(string follower, IReadOnlyList<MissedLevelStep> steps) => _missed[follower] = steps;

    /// <summary>A follower made up for the levels it missed: they are forgotten. <paramref name="levelled"/> is the follower after them, null when they changed nothing.</summary>
    internal void MakeUpLevels(string follower, SessionNpcAdvancement? levelled)
    {
        if (levelled is not null) Advance(levelled);
        _missed.Remove(follower);
    }

    internal SessionAdvancementState Capture() =>
        new(_npcs.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value).ToArray(),
            _missed.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new SessionMissedLevelSteps(pair.Key, pair.Value)).ToArray());

    /// <summary>A missed-step list a session may hold: 1..<see cref="ExperienceRules.MaxMissedStepEntries"/> entries, each a step
    /// between levels 0..51 that rises, counted 1..51 times.</summary>
    internal static bool ValidMissed(IReadOnlyList<MissedLevelStep>? steps) => steps is { Count: > 0 and <= ExperienceRules.MaxMissedStepEntries } &&
        steps.All(s => ValidStep(s.Step) && s.Step.NewPcLevel > s.Step.OldPcLevel && s.Times is >= 1 and <= ExperienceRules.MaxLevel);

    internal static bool ValidStep(FollowerLevelStep step) =>
        step.OldPcLevel is >= 0 and <= ExperienceRules.MaxLevel && step.NewPcLevel is >= 0 and <= ExperienceRules.MaxLevel;

    /// <summary>A scheme run's sheet the hero may hold: its bought pools within <see cref="SessionAdvancementLimits.MaxHeroPoolPoints"/>.</summary>
    internal static bool HeroBounded(AdvancementSheet sheet) =>
        sheet.HitPointPoints <= SessionAdvancementLimits.MaxHeroPoolPoints && sheet.FatiguePoints <= SessionAdvancementLimits.MaxHeroPoolPoints;

    internal static bool Valid(SessionNpcAdvancement? npc) => npc is not null && SessionValidation.Entity(npc.Entity) &&
        AutoLevelRules.IsValid(npc.Sheet) && npc.AutoLevelScheme is >= 0 and <= SessionAdvancementLimits.MaxScheme;

    /// <summary>The hero's sheet: its stored stats, magick and tech points, level and points, and its advancement fields
    /// (a PC has no hit-point or fatigue adjustment and is never monstrous).</summary>
    internal static AdvancementSheet HeroSheet(SessionHeroState hero) => new(hero.Race, false, [.. hero.Stats.Take(AutoLevelRules.PrimaryStats)],
        hero.Stats[8], hero.Stats[9], hero.Level, hero.UnspentPoints, hero.Advancement.BasicSkills, hero.Advancement.TechSkills,
        hero.Advancement.Colleges, hero.Advancement.TechDegrees, hero.Advancement.HitPointPoints, 0, hero.Advancement.FatiguePoints, 0,
        hero.Advancement.MasteredCollege);

    /// <summary>
    /// ARC-SCRIPT-4395: the sheet of the hero after the rewield runs of one replayed point write, laid back to the writes still to come: each value (each element of a list) the later writes changed, <paramref name="final"/> against
    /// <paramref name="intermediate"/> (the sheet the runs read), is the final one; a value the runs themselves changed, and the later writes did not, is kept.
    /// </summary>
    internal static AdvancementSheet LayBack(AdvancementSheet intermediate, AdvancementSheet afterRuns, AdvancementSheet final)
    {
        static int One(int was, int now, int last) => last != was ? last : now;
        static ImmutableArray<int> Many(ImmutableArray<int> was, ImmutableArray<int> now, ImmutableArray<int> last) =>
            was.Length == now.Length && now.Length == last.Length ? [.. now.Select((value, index) => One(was[index], value, last[index]))] : last;
        return afterRuns with
        {
            Stats = Many(intermediate.Stats, afterRuns.Stats, final.Stats), MagickPoints = One(intermediate.MagickPoints, afterRuns.MagickPoints, final.MagickPoints),
            TechPoints = One(intermediate.TechPoints, afterRuns.TechPoints, final.TechPoints), Level = One(intermediate.Level, afterRuns.Level, final.Level),
            UnspentPoints = One(intermediate.UnspentPoints, afterRuns.UnspentPoints, final.UnspentPoints),
            BasicSkills = Many(intermediate.BasicSkills, afterRuns.BasicSkills, final.BasicSkills), TechSkills = Many(intermediate.TechSkills, afterRuns.TechSkills, final.TechSkills),
            Colleges = Many(intermediate.Colleges, afterRuns.Colleges, final.Colleges), TechDegrees = Many(intermediate.TechDegrees, afterRuns.TechDegrees, final.TechDegrees),
            HitPointPoints = One(intermediate.HitPointPoints, afterRuns.HitPointPoints, final.HitPointPoints), FatiguePoints = One(intermediate.FatiguePoints, afterRuns.FatiguePoints, final.FatiguePoints),
            MasteredCollege = One(intermediate.MasteredCollege, afterRuns.MasteredCollege, final.MasteredCollege),
        };
    }

    /// <summary>The hero after a sheet: its stats, points, level and advancement fields from the sheet, everything else kept.</summary>
    internal static SessionHeroState WithSheet(SessionHeroState hero, AdvancementSheet sheet, int experience) => hero.With(
        [.. sheet.Stats, sheet.MagickPoints, sheet.TechPoints], sheet.Level, experience, sheet.UnspentPoints,
        hero.Advancement with
        {
            BasicSkills = sheet.BasicSkills, TechSkills = sheet.TechSkills, Colleges = sheet.Colleges, TechDegrees = sheet.TechDegrees,
            HitPointPoints = sheet.HitPointPoints, FatiguePoints = sheet.FatiguePoints, MasteredCollege = sheet.MasteredCollege,
        });

    /// <summary>
    /// The changes the hero's purchases and skill levels read: the stat changes of every effect its character owner holds
    /// (innate ones included), the skill changes of its race and gender effects (ARC-SKILLS-002) and of its durable effects, the
    /// maxima changes of its durable effects, and the place it stands in with its poison level (<see cref="HeroStatDomain.Context(LifeState)"/>).
    /// </summary>
    internal static AdvancementModifiers HeroModifiers(HeroDomain hero, EffectDomain effects, CharacterStatContext place, IEnumerable<SessionEffectDefinition>? innate = null)
    {
        var applied = hero.Stats.Query(place).Snapshot!.AppliedEffects;
        var changes = effects.Entries.SelectMany(entry => effects.Definitions[entry.Number].Changes).ToArray();
        SkillModifier[] Skills(EffectAttributeKind kind, bool tech) =>
        [
            .. hero.State.InnateSkills.Where(c => SkillRules.IsTech(c.Skill) == tech)
                .Select(c => new SkillModifier(SkillRules.FamilyIndex(c.Skill), c.Operator, c.Value)),
            .. EffectDomain.Skills(changes, kind),
        ];
        return new([.. applied.SelectMany(effect => effect.Definition.Modifiers)], [.. Skills(EffectAttributeKind.BasicSkill, false)],
            [.. Skills(EffectAttributeKind.TechSkill, true)], effects.Maximum(EffectSpecial.MaxHitPoints, innate), effects.Maximum(EffectSpecial.MaxFatigue, innate),
            place.PoisonLevel) { Place = place };
    }

    // NPC records are valid, unique, in ordinal order and within the caller's budget.
    internal static GameSessionFailure Restore(SessionAdvancementState saved, SessionAutoLevelRules? rules, GameSessionLimits limits,
        out AdvancementDomain advancement)
    {
        advancement = new(rules);
        if (saved.Npcs.Count > limits.MaxAdvancementRecords) return GameSessionFailure.BudgetExceeded;
        string? previous = null;
        foreach (var npc in saved.Npcs)
        {
            if (!Valid(npc)) return GameSessionFailure.InvalidAdvancement;
            if (previous is not null && string.CompareOrdinal(previous, npc.Entity) >= 0) return GameSessionFailure.InvalidSnapshot;
            previous = npc.Entity;
            advancement._npcs.Add(npc.Entity, npc);
        }
        if (saved.Missed.Count > limits.MaxAdvancementRecords) return GameSessionFailure.BudgetExceeded;
        previous = null;
        foreach (var missed in saved.Missed)
        {
            if (missed is null || !SessionValidation.Entity(missed.Entity) || !ValidMissed(missed.Steps)) return GameSessionFailure.InvalidAdvancement;
            if (previous is not null && string.CompareOrdinal(previous, missed.Entity) >= 0) return GameSessionFailure.InvalidSnapshot;
            previous = missed.Entity;
            advancement._missed.Add(missed.Entity, Array.AsReadOnly(missed.Steps.ToArray()));
        }
        return GameSessionFailure.None;
    }
}

public sealed partial class GameSessionOwner
{
    /// <summary>The session's scheme data, or null when no scheme runs (ARC-WORLD-036).</summary>
    public SessionAutoLevelRules? AutoLevel { get { ThrowIfDisposed(); return _advancement.Rules; } }

    /// <summary>An NPC's saved advancement record, or null while the session never levelled it. An invalid entity id throws.</summary>
    public SessionNpcAdvancement? QueryNpcAdvancement(string entity)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) throw new ArgumentException("Invalid entity id.", nameof(entity));
        return _advancement.Npcs.TryGetValue(entity, out var record) ? record : null;
    }

    /// <summary>
    /// The NPC's advancement now: the session's saved record, else <paramref name="loaded"/> (its map data's). ARC-WORLD-5507: whether the NPC is monstrous (its critter flags) is no part of what a level changes, the original tests the
    /// critter flags at every use, so it always comes from <paramref name="loaded"/>. A record saved by a build that tested the monster bit only is read right this way, and is stored right by its next change.
    /// </summary>
    public SessionNpcAdvancement QueryNpcAdvancement(SessionNpcAdvancement loaded)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(loaded);
        return SavedOver(loaded);
    }

    private SessionNpcAdvancement SavedOver(SessionNpcAdvancement loaded) => _advancement.SavedOver(loaded);

    /// <summary>
    /// A follower's level update after the hero's level step (0x4A6CB0; the step is an award's
    /// <see cref="SessionExperienceAward.Followers"/>): the follower's new level and points
    /// (<see cref="ExperienceRules.FollowerLevel"/>), then its scheme (0x4A7030, rule 70 after it completes). The host calls it
    /// for every follower and every waiting follower near the hero, as the source does. <paramref name="loaded"/> is the NPC's map
    /// data (sheet and scheme), read only while the session has no record of it; <paramref name="modifiers"/> are its effects'
    /// changes and poison now. A level that would not rise changes nothing. Refused, in order: no scheme data
    /// (<see cref="GameSessionFailure.AdvancementUnavailable"/>); an invalid entity, sheet, scheme, modifiers or step
    /// (<see cref="GameSessionFailure.InvalidAdvancement"/>); the version; a new record beyond the budget; the revision.
    /// ARC-SCRIPT-4021: each magick or tech point write of the scheme rewields the NPC through <paramref name="wield"/> (its scripts run on the shown map over the list of the map that lists it, ARC-SCRIPT-5708), and each strength write that changes its encumbrance level recalculates it (ARC-COMBAT-5649; <see cref="RunAutoLevelWrites"/>).
    /// </summary>
    public SessionFollowerLevelResult LevelFollower(GameSessionVersion expected, SessionNpcAdvancement loaded, AdvancementModifiers modifiers,
        FollowerLevelStep step, SessionNpcWieldScripts? wield = null)
    {
        ThrowIfDisposed();
        if (_advancement.Rules is not { } rules) return RejectFollower(GameSessionFailure.AdvancementUnavailable);
        if (!AdvancementDomain.Valid(loaded) || !AutoLevelRules.IsValid(modifiers) || !AdvancementDomain.ValidStep(step))
            return RejectFollower(GameSessionFailure.InvalidAdvancement);
        if (!IsCurrent(expected)) return RejectFollower(GameSessionFailure.StaleVersion);
        var record = SavedOver(loaded);
        var (up, outcome, next) = StepFollower(rules, record, modifiers, step);
        if (up.Level == record.Sheet.Level) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, up, null, record, Version);
        if (!_advancement.Npcs.ContainsKey(next.Entity) && _advancement.Npcs.Count >= _limits.MaxAdvancementRecords)
            return RejectFollower(GameSessionFailure.BudgetExceeded);
        var writes = outcome?.Writes ?? [];
        if (!RevisionsLeft(writes.Length)) return RejectFollower(GameSessionFailure.RevisionExhausted);
        var ran = RunAutoLevelWrites(record, writes, wield);
        _advancement.Advance(next);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, up, outcome, next, Version)
        { RewieldFailure = ran.Failure, Messages = ran.Messages, EyeCandies = ran.EyeCandies, EncumbranceFailure = ran.Encumbrance };
    }

    // One follower update (0x4A6CB0): the new level and points, then the NPC's scheme after a rise (rule 70 after it completes).
    private static (FollowerLevelUp Up, AutoLevelOutcome? Outcome, SessionNpcAdvancement Next) StepFollower(SessionAutoLevelRules rules,
        SessionNpcAdvancement record, AdvancementModifiers modifiers, FollowerLevelStep step)
    {
        var up = ExperienceRules.FollowerLevel(record.Sheet.Level, step);
        if (up.Level == record.Sheet.Level) return (up, null, record);
        var sheet = record.Sheet with
        {
            Level = up.Level, UnspentPoints = Math.Min(ExperienceRules.MaxUnspentPoints, record.Sheet.UnspentPoints + up.PointsGained),
        };
        var outcome = AutoLevelRules.Apply(sheet, modifiers, rules.Scheme(record.AutoLevelScheme), rules.Scheme(AutoLevelRules.StandardNpcScheme),
            npc: true, rules.SpellWillpower);
        return (up, outcome, record with { Sheet = outcome.Sheet });
    }

    // The revisions of a level update: one, and two for each write of the scheme (a point write and its rewield's changes; a strength write's removal and add of effect 158).
    private bool RevisionsLeft(int writes) => _revision <= long.MaxValue - 1 - 2L * writes;

    // ARC-SCRIPT-4021 (0x4B0980 cases 22 and 23, then 0x465530): the rewields of an NPC's auto-level, one after each magick or tech point write of its scheme, planned and applied in order on the shown map with the record's
    // sheet as that write left it. One that cannot be planned (no host, an NPC no attached map lists, a script the session cannot apply) changes nothing and is reported; the level stands. The caller writes the final record.
    // ARC-COMBAT-5649 (0x4B0980 case 0, then 0x45F820): a strength write among them recalculates the NPC's encumbrance the same way, at its place in the run, with the level read before and after that one point (PlanNpcStrengthWrite, as a spell's write).
    // It belongs to the writes of this step only: a load restores the record and the effect list and writes nothing.
    private (GameSessionFailure Failure, GameSessionFailure Encumbrance, IReadOnlyList<SessionScriptMessage> Messages, IReadOnlyList<ScrEyeCandy> EyeCandies) RunAutoLevelWrites(SessionNpcAdvancement record,
        IReadOnlyList<AutoLevelWrite> writes, SessionNpcWieldScripts? wield)
    {
        var (failure, encumbrance) = (GameSessionFailure.None, GameSessionFailure.None);
        var messages = new List<SessionScriptMessage>();
        var candies = new List<ScrEyeCandy>();
        foreach (var (sheet, strengthBefore) in writes)
        {
            if (strengthBefore is { } strength)
            {
                var refused = WriteAutoLevelStrength(record with { Sheet = sheet }, strength, wield);
                if (encumbrance == GameSessionFailure.None) encumbrance = refused;
                continue;
            }
            _advancement.Advance(record with { Sheet = sheet });
            Revise();
            var map = QueryActor().Map;
            // ARC-SCRIPT-4411 (IAT36, ARC-SCRIPT-4611): the sheet came first (above) and the rewield runs at its lines over it, as the original's write does, whatever map is shown; the printed lines and eye candy are kept.
            // Without a context only the check runs: it answers whether there is anything to run (an NPC the session does not list, or a wield script and no host, is reported).
            var ran = CheckNpcRewieldAtLine(map, record.Entity, wield?.Host) is var check and not GameSessionFailure.None ? (Failure: check, Runs: (ItemScriptRuns?)null)
                : wield is null ? (Failure: GameSessionFailure.None, Runs: (ItemScriptRuns?)null)
                : RewieldNpcAtLine(map, wield.Target, record.Entity, NpcStatsOverSheet(record.Entity, wield.Stored), wield.Host);
            if (ran.Failure != GameSessionFailure.None && failure == GameSessionFailure.None) failure = ran.Failure;
            if (ran.Runs is not { } done) continue;
            messages.AddRange(done.Messages);
            candies.AddRange(done.EyeCandies);
        }
        return (failure, encumbrance, messages.AsReadOnly(), candies.AsReadOnly());
    }

    // ARC-COMBAT-5649: one strength point of a scheme: the level before the store, the store, the recalculation when the level changed. Without the NPC's combat values (no wield context) its load cannot be read.
    private GameSessionFailure WriteAutoLevelStrength(SessionNpcAdvancement written, int before, SessionNpcWieldScripts? wield)
    {
        _advancement.Advance(written);
        if (wield is null) return GameSessionFailure.InventoryUnavailable;
        var map = QueryActor().Map;
        var (failure, change) = PlanNpcStrengthWrite(wield.Target, map, NpcStatsOverSheet(written.Entity, wield.Stored), before, written.Sheet.Stats[0]);
        if (change is null) return failure;
        // ARC-COMBAT-5710 (0x45E820 knows the object only, no map): the timer lies on the map the follower stands on, a waiting one's own.
        // A level that drains needs its fatigue timer: one that cannot be set (a full queue or life record budget, the NPC's other timers on another map) is reported, and the entries still follow the level.
        var stands = NpcTimerMap(written.Entity, NpcCarryMap(map, written.Entity));
        var timer = Simulation.Items.CarryRules.DrainIntervalMs(change.Level) is null || CanScheduleNpcEncumbrance(wield.Target, stands);
        var result = RecalculateNpcEncumbrance(wield.Target, stands, change.Rule, change.Level);
        return result.Disposition == GameSessionDisposition.Rejected ? result.Failure : timer ? GameSessionFailure.None : GameSessionFailure.EventConflict;
    }

    /// <summary>A waiting follower's missed level steps, or null when it has none (ARC-WORLD-047). An invalid entity id throws.</summary>
    internal IReadOnlyList<MissedLevelStep>? QueryMissedLevelSteps(string entity)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) throw new ArgumentException("Invalid entity id.", nameof(entity));
        return _advancement.Missed.GetValueOrDefault(entity);
    }

    /// <summary>The NPCs the session holds missed level steps for, in ordinal entity order (ARC-WORLD-047).</summary>
    public IReadOnlyList<string> QueryMissedLevelEntities()
    {
        ThrowIfDisposed();
        return _advancement.Missed.Keys.OrderBy(entity => entity, StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// ARC-WORLD-047 (Steamwoven, owner decision D7): records a PC level step a waiting follower missed because the host cannot read its
    /// sheet now (its map is not loaded); <see cref="ApplyMissedFollowerLevels"/> applies the steps when it can
    /// (<see cref="ExperienceRules.AppendMissedStep"/>). Refused, in order: no scheme data
    /// (<see cref="GameSessionFailure.AdvancementUnavailable"/>); an invalid entity or step (<see cref="GameSessionFailure.InvalidAdvancement"/>);
    /// an NPC that is not waiting for the PC (<see cref="GameSessionFailure.NotInParty"/>); the version; a list past its bound or a new
    /// one beyond the advancement records' budget (<see cref="GameSessionFailure.BudgetExceeded"/>); the revision.
    /// </summary>
    public SessionDeferLevelResult DeferFollowerLevel(GameSessionVersion expected, string entity, FollowerLevelStep step)
    {
        ThrowIfDisposed();
        if (_advancement.Rules is null) return RejectDefer(GameSessionFailure.AdvancementUnavailable);
        if (!SessionValidation.Entity(entity) || !AdvancementDomain.ValidStep(step) || step.NewPcLevel <= step.OldPcLevel)
            return RejectDefer(GameSessionFailure.InvalidAdvancement);
        if (_party.Get(entity).Standing != CompanionStanding.Waiting) return RejectDefer(GameSessionFailure.NotInParty);
        if (!IsCurrent(expected)) return RejectDefer(GameSessionFailure.StaleVersion);
        var before = _advancement.Missed.GetValueOrDefault(entity);
        if (ExperienceRules.AppendMissedStep(before ?? [], step) is not { } steps
            || (before is null && _advancement.Missed.Count >= _limits.MaxAdvancementRecords)) return RejectDefer(GameSessionFailure.BudgetExceeded);
        // The repeat count at its cap: one more step changes nothing.
        if (before is not null && before.SequenceEqual(steps)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, before, Version);
        if (_revision == long.MaxValue) return RejectDefer(GameSessionFailure.RevisionExhausted);
        _advancement.MissLevels(entity, steps);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, steps, Version);
    }

    /// <summary>
    /// ARC-WORLD-047: applies a waiting follower's missed level steps in order (each as often as it came, through the follower update
    /// of <see cref="LevelFollower"/>) and forgets them, in one revision (ARC-SCRIPT-4021: and one or two more for each rewield). <see cref="GameSessionDisposition.NoChange"/> when it has none.
    /// The result names the last step's level and scheme run and the record after all of them. Refused as <see cref="LevelFollower"/>.
    /// </summary>
    public SessionFollowerLevelResult ApplyMissedFollowerLevels(GameSessionVersion expected, SessionNpcAdvancement loaded, AdvancementModifiers modifiers,
        SessionNpcWieldScripts? wield = null)
    {
        ThrowIfDisposed();
        if (_advancement.Rules is not { } rules) return RejectFollower(GameSessionFailure.AdvancementUnavailable);
        if (!AdvancementDomain.Valid(loaded) || !AutoLevelRules.IsValid(modifiers)) return RejectFollower(GameSessionFailure.InvalidAdvancement);
        if (!IsCurrent(expected)) return RejectFollower(GameSessionFailure.StaleVersion);
        var record = SavedOver(loaded);
        if (!_advancement.Missed.TryGetValue(loaded.Entity, out var steps)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, null, record, Version);
        FollowerLevelUp? last = null;
        AutoLevelOutcome? lastOutcome = null;
        var now = record;
        var writes = new List<AutoLevelWrite>();
        foreach (var entry in steps)
            for (var i = 0; i < entry.Times; i++)
            {
                var (up, outcome, next) = StepFollower(rules, now, modifiers, entry.Step);
                last = up;
                if (outcome is not null) { lastOutcome = outcome; writes.AddRange(outcome.Writes); }
                now = next;
            }
        var levelled = !ReferenceEquals(now, record);
        if (levelled && !_advancement.Npcs.ContainsKey(now.Entity) && _advancement.Npcs.Count >= _limits.MaxAdvancementRecords)
            return RejectFollower(GameSessionFailure.BudgetExceeded);
        if (!RevisionsLeft(writes.Count)) return RejectFollower(GameSessionFailure.RevisionExhausted);
        var ran = RunAutoLevelWrites(record, writes, wield);
        _advancement.MakeUpLevels(loaded.Entity, levelled ? now : null);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, last, lastOutcome, now, Version)
        { RewieldFailure = ran.Failure, Messages = ran.Messages, EyeCandies = ran.EyeCandies, EncumbranceFailure = ran.Encumbrance };
    }

    private SessionDeferLevelResult RejectDefer(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, new(_identity, _revision));

    /// <summary>
    /// SCR action 139 (ARC-SCRIPT-016, ledger OL30): the target's auto-level scheme becomes <paramref name="scheme"/> (0x4A6D90 writes
    /// a PC's or an NPC's scheme field). Nothing is bought now: the hero's scheme runs at its next level step, an NPC's when its level
    /// rises (AL12), and a number without a rule then buys nothing, so the hero's points stay unspent. An NPC without a record gets one
    /// from its loaded sheet. The original stores any number; the session keeps schemes within 0..199 (its snapshot bound, the numbers
    /// the source looks up), so a number outside is refused here, a documented deviation that no installed script reaches. Refused, in
    /// order: no hero for a hero target (<see cref="GameSessionFailure.AdvancementUnavailable"/>); a number outside 0..199 or an
    /// invalid loaded record (<see cref="GameSessionFailure.InvalidAdvancement"/>); the version; a new record beyond the budget; the
    /// revision. The same scheme is <see cref="GameSessionDisposition.NoChange"/>.
    /// </summary>
    [Simulation.OriginalFunction(0x4A6D90, Simulation.OriginalFunctionScope.Partial)]
    public SessionSchemeResult SetAutoLevelScheme(GameSessionVersion expected, SessionSchemeTarget target, int scheme)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(target);
        if (target.Npc is null && _hero is null) return RejectScheme(GameSessionFailure.AdvancementUnavailable);
        if (scheme is < 0 or > SessionAdvancementLimits.MaxScheme || (target.Npc is { } loaded && !AdvancementDomain.Valid(loaded)))
            return RejectScheme(GameSessionFailure.InvalidAdvancement);
        if (!IsCurrent(expected)) return RejectScheme(GameSessionFailure.StaleVersion);
        if (target.Npc is not { } npc)
        {
            var hero = _hero!.State;
            if (hero.Advancement.AutoLevelScheme == scheme) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, scheme, Version);
            if (_revision == long.MaxValue) return RejectScheme(GameSessionFailure.RevisionExhausted);
            _hero.Apply(hero.With([.. hero.Stats], hero.Level, hero.Experience, hero.UnspentPoints, hero.Advancement with { AutoLevelScheme = scheme }));
        }
        else
        {
            var saved = _advancement.Npcs.ContainsKey(npc.Entity);
            var record = SavedOver(npc);
            if (record.AutoLevelScheme == scheme) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, scheme, Version);
            if (!saved && _advancement.Npcs.Count >= _limits.MaxAdvancementRecords) return RejectScheme(GameSessionFailure.BudgetExceeded);
            if (_revision == long.MaxValue) return RejectScheme(GameSessionFailure.RevisionExhausted);
            _advancement.FollowScheme(record, scheme);
        }
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, scheme, Version);
    }

    private SessionSchemeResult RejectScheme(GameSessionFailure failure) => new(GameSessionDisposition.Rejected, failure, null, new(_identity, _revision));

    private SessionFollowerLevelResult RejectFollower(GameSessionFailure failure) =>
        new(GameSessionDisposition.Rejected, failure, null, null, null, new(_identity, _revision));

    /// <summary>
    /// The hero's scheme at creation (0x4A6F00 runs it after the level's points): its purchases from the starting unspent
    /// points, with only its innate effects. Null when there is no scheme data, no rule for the hero's scheme, or the run would
    /// take the hero's bought pools past their bound.
    /// </summary>
    [Simulation.OriginalFunction(0x4A6F00, Simulation.OriginalFunctionScope.Partial)]
    internal static AutoLevelOutcome? CreationScheme(HeroDomain hero, SessionAutoLevelRules? rules)
    {
        if (rules?.Scheme(hero.State.Advancement.AutoLevelScheme) is not { } scheme) return null;
        var modifiers = AdvancementDomain.HeroModifiers(hero, new EffectDomain(), new(0));
        var outcome = AutoLevelRules.Apply(AdvancementDomain.HeroSheet(hero.State), modifiers, scheme, null, npc: false, rules.SpellWillpower);
        return AdvancementDomain.HeroBounded(outcome.Sheet) ? outcome : null;
    }
}
