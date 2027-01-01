using Arcanum.Simulation.Character;
using Arcanum.Simulation;

namespace Arcanum.Session;

/// <summary>The hero's stats as the script command get stat (action 33, ARC-DEV-157, ledger GS1–GS4) reads them by the original's stat number.</summary>
public sealed partial class GameSessionOwner
{
    /// <summary>The original's stat numbers get stat reads (CS4–CS7 of the character ledger): the eight primary stats, the level,
    /// the alignment, the magickal-technological aptitude, since ARC-SCRIPT-3894 the gender (0 female, 1 male) and the race, and since ARC-SCRIPT-3974 the damage bonus.</summary>
    public const int ScriptStatDamageBonus = 9, ScriptStatLevel = 17, ScriptStatAlignment = 19, ScriptStatAptitude = 16, ScriptStatGender = 26, ScriptStatRace = 27;

    /// <summary>ARC-SCRIPT-3894 (GS5): the range tables' (0x5B5194, 0x5B5204) entries for the gender and the race; neither has a race case.</summary>
    private const int MaxGender = 1, MaxRace = 11;

    /// <summary>
    /// The hero's stat <paramref name="stat"/> by the original's number as the stat getter (0x4B0490) gives it, or null without a hero or for a
    /// stat the session does not hold yet (GS3: the secondary stats but the damage bonus, experience, fate and the rest). Strength to charisma (0..7), the
    /// damage bonus (9, derived from the effective strength, GS8) and the aptitude (16) are the effective values with the life's poison and crippled legs (<c>HeroEffectiveStat</c>); the level (17), the
    /// alignment (19), the gender (26) and the race (27) are the stored values with the changes of that stat in the effect list laid over them (<see cref="HeroStoredStat"/>).
    /// </summary>
    public int? QueryHeroScriptStat(int stat)
    {
        ThrowIfDisposed();
        if (_hero is not { } hero) return null;
        if (EffectiveScriptStat(stat) is { } effective) return HeroEffectiveStat(effective);
        return IsStoredScriptStat(stat) ? HeroStoredStat(stat, _effects.Entries, _effects.Definitions) : null;
    }

    // The stats the getter gives from the character rules' snapshot: strength to charisma (the same numbers as the character stats), the damage bonus and the aptitude
    // (whose character stats have other numbers); null for every other script stat.
    private static CharacterStat? EffectiveScriptStat(int stat) => stat switch
    {
        >= 0 and <= 7 => (CharacterStat)stat,
        ScriptStatDamageBonus => CharacterStat.DamageBonus,
        ScriptStatAptitude => CharacterStat.MagickTechAptitude,
        _ => null,
    };

    // The stats the getter gives as the stored value with the effect list's changes, clamped: no situational branch (GS5, AP5).
    private static bool IsStoredScriptStat(int stat) => stat is ScriptStatLevel or ScriptStatAlignment or ScriptStatGender or ScriptStatRace;

    // ARC-WORLD-5079: an NPC's stored level, alignment or race under its effect list (the getter's path for the stats with no case of their own, GS5, AP5): shared by the NPC script stat and the kill log.
    private static int NpcStoredStatUnder(int stat, int stored, IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions) =>
        ClampStoredScriptStat(stat, stored, EffectDomain.StatChanges(entries, definitions, stat));

    // An NPC's intelligence as the getter gives it: the raw stored value (0x4B0740 clamps nothing; installed dwarves store 0), the list's changes, then the clamp. Neither poison nor crippled legs touch it, and an NPC has no background.
    private static int NpcIntelligenceUnder(CharacterRace race, int stored, IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions)
    {
        var range = CharacterStatRules.Range(race, CharacterStat.Intelligence);
        return Math.Clamp(EffectModifiers.Apply(stored, EffectDomain.StatChanges(entries, definitions, (int)CharacterStat.Intelligence)), range.Minimum, range.Maximum);
    }

    // The stored value with the changes of the stat laid over it, clamped to the stat's range.
    private static int ClampStoredScriptStat(int stat, int stored, IReadOnlyList<EffectModifier> changes)
    {
        var (minimum, maximum) = stat switch
        {
            ScriptStatLevel => (SessionHeroLimits.MinLevel, SessionHeroLimits.MaxLevel),
            ScriptStatAlignment => (SessionHeroLimits.MinAlignment, SessionHeroLimits.MaxAlignment),
            ScriptStatGender => (0, MaxGender),
            _ => (0, MaxRace),
        };
        return Math.Clamp(EffectModifiers.Apply(stored, changes), minimum, maximum);
    }

    /// <summary>
    /// ARC-AI-2750 (exe read of the stat getter for stats 17 and 19, the PC included, ledger AP5), ARC-SCRIPT-3894 (26 and 27, ledger GS5): the hero's level (17), alignment (19), gender (26) or race (27) as the
    /// getter gives it: the stored value, then every change of that stat in the effect list as <see cref="EffectModifiers.Apply"/> aggregates them (the innate entries of
    /// the race and gender stand first, then the entries of <paramref name="entries"/>), clamped to the stat's range. A number without a rule has no changes.
    /// Null without a hero or for another stat.
    /// </summary>
    private int? HeroStoredStat(int stat, IReadOnlyList<SessionEffect> entries, IReadOnlyDictionary<int, SessionEffectDefinition> definitions)
    {
        if (_hero is not { } hero || !IsStoredScriptStat(stat)) return null;
        var stored = stat switch
        {
            ScriptStatLevel => hero.State.Level,
            ScriptStatAlignment => hero.State.Alignment,
            ScriptStatGender => (int)hero.State.Gender,
            _ => (int)hero.State.Race,
        };
        return ClampStoredScriptStat(stat, stored, EffectDomain.StatChanges(entries, definitions, stat, HeroInnateRules()));
    }

    /// <summary>Whether the hero's background makes the dumb test (0x45FC00, ledger BG5) pass without a low intelligence: background 55, 74 or 75;
    /// false without a hero.</summary>
    [OriginalFunction(0x45FC00, OriginalFunctionScope.Partial)]
    public bool QueryHeroDumbBackground()
    {
        ThrowIfDisposed();
        return _hero is { HasDumbBackground: true };
    }
}
