using System.Collections.Immutable;
using Arcanum.Scripting.Dialog;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

/// <summary>
/// Stored ranges of the hero's non-stat fields, as the source's stat tables bound them (the stat
/// minimum and maximum tables; ledger XP2 checks level, experience and points: level 0..51, experience 0..2,000,000,000, alignment −1000..1000, unspent
/// points 0..56).
/// </summary>
public static class SessionHeroLimits
{
    public const int MinLevel = 0, MaxLevel = 51;
    public const int MinExperience = 0, MaxExperience = ExperienceRules.MaxExperience;
    public const int MinAlignment = -1000, MaxAlignment = 1000;
    /// <summary>ARC-MAGIC-1658: the entries of the stored resistance array (normal, fire, electrical, poison, magic).</summary>
    public const int ResistanceCount = 5;
    /// <summary>The stored resistances of a hero that has none written.</summary>
    public static readonly ImmutableArray<int> NoResistances = [0, 0, 0, 0, 0];
    public const int MinUnspentPoints = 0, MaxUnspentPoints = 56;
    /// <summary>ARC-WORLD-069: background ids (<c>rules\backgrnd.mes</c> blocks; 0 none). The installed file has fewer than 100.</summary>
    public const int MinBackground = 0, MaxBackground = 999;
    /// <summary>ARC-UI-033: the stored player name's length bound (the original's string field 0x10E has none; the new-character window
    /// stores at most what its field holds, <see cref="CharacterNameRules"/>). A project bound for other writers, such as a pre-made
    /// prototype's name.</summary>
    public const int MaxPlayerNameBytes = 64;

    /// <summary>ARC-UI-033: whether a player name may be stored: at most <see cref="MaxPlayerNameBytes"/> bytes, none of them NUL (the
    /// field is a C string).</summary>
    public static bool ValidPlayerName(IReadOnlyList<byte> name) => name is not null && name.Count <= MaxPlayerNameBytes && !name.Contains((byte)0);

    /// <summary>The stats the session stores for the hero, in this order: the eight primary stats, then magick and tech
    /// points. Derived stats are formulas of <see cref="CharacterStatsOwner"/> and are never stored.</summary>
    public static ImmutableArray<CharacterStat> StoredStats { get; } =
    [
        CharacterStat.Strength, CharacterStat.Dexterity, CharacterStat.Constitution, CharacterStat.Beauty,
        CharacterStat.Intelligence, CharacterStat.Perception, CharacterStat.Willpower, CharacterStat.Charisma,
        CharacterStat.MagickPoints, CharacterStat.TechPoints,
    ];
}

/// <summary>
/// One item of the hero's starting kit: its saved kind (type, prototype wire number, numeric name class, description
/// number). Only types a transfer admits are kit items (weapon, ammunition, armour, food, scroll, written, generic); gold is
/// <see cref="SessionHeroDefinition.Gold"/>, not an item.
/// </summary>
public sealed record SessionHeroKitItem(SessionItemKind Kind)
{
    /// <summary>ARC-WORLD-085: the item's weight facts (its prototype's in a pre-made hero's kit); none weighs 0.</summary>
    public SessionItemWeight Weight { get; init; }

    /// <summary>The item starts identified (item flag 0x1), as the original marks what a new character's background gives (0x4C26F0); the session keeps it as
    /// its identified mark (<see cref="GameSessionOwner.QueryItemIdentified"/>).</summary>
    public bool Identified { get; init; }

    /// <summary>The units of an ammunition item; null for any other.</summary>
    public SessionKitAmmunition? Ammunition { get; init; }

    /// <summary>An item enters the kit as the original's insertion puts it into the hero's list (ledger AM1): ammunition grows the
    /// pile of its prototype that is there, anything else comes last. False, with the kit as it was, for a pile past an int.</summary>
    public static bool Add(List<SessionHeroKitItem> kit, SessionHeroKitItem item)
    {
        ArgumentNullException.ThrowIfNull(kit);
        ArgumentNullException.ThrowIfNull(item);
        var at = item.Ammunition is null ? -1 : kit.FindIndex(held => held.Ammunition is not null && held.Kind.Prototype == item.Kind.Prototype);
        if (at < 0) { kit.Add(item); return true; }
        var (pile, units) = (kit[at].Ammunition!.Value, item.Ammunition!.Value.Units);
        if ((long)pile.Units + units > int.MaxValue) return false;
        kit[at] = kit[at] with { Ammunition = pile with { Units = pile.Units + units } };
        return true;
    }
}

/// <summary>The ammunition type (0..3, <see cref="SessionAmmoRecord"/>) and the units of a kit's ammunition pile.</summary>
public readonly record struct SessionKitAmmunition(int AmmoType, int Units)
{
    public bool IsValid => AmmoType is >= 0 and < SessionAmmoRecord.AmmoTypes && Units >= 0;
}

/// <summary>
/// New-game input for the player character (ARC-WORLD-015), built by the host from its data: for a pre-made hero the PC
/// prototype, its stored race and female effects and its inventory source set (ARC-RES-027). <see cref="Stats"/> are
/// the stored base values in <see cref="SessionHeroLimits.StoredStats"/> order; <see cref="RaceEffect"/> and
/// <see cref="GenderEffect"/> are the innate effects already reduced to the stats the character owner models (null: no
/// modelled change). <see cref="Kit"/> enters the PC's list in order, before any item the PC takes from the world.
/// <see cref="Experience"/> (ARC-WORLD-030) is the stored experience; a pre-made hero has none. <see cref="Advancement"/>
/// (ARC-WORLD-036) holds its skills, colleges, degrees, bought points and auto-level scheme (null: none bought, no scheme); with
/// scheme data the session runs that scheme at creation, as a new PC's level set does. <see cref="InnateSkills"/>
/// (ARC-SKILLS-002) are the skill changes of the same race and gender effects (null: none), applied whenever a skill level is
/// read and never written into the stored points.
/// </summary>
public sealed record SessionHeroDefinition(int Prototype, CharacterRace Race, CharacterGender Gender, IReadOnlyList<int> Stats,
    int Level, int UnspentPoints, int Alignment, StatEffectDefinition? RaceEffect, StatEffectDefinition? GenderEffect, int Gold,
    IReadOnlyList<SessionHeroKitItem> Kit, int Experience = 0, SessionHeroAdvancement? Advancement = null,
    IReadOnlyList<SessionInnateSkillChange>? InnateSkills = null, int Background = 0)
{
    /// <summary>ARC-UI-033: the PC's portrait (the original's field 0xE7): a pre-made prototype's, or the one the new-character window
    /// chose; 0 for none (the portrait code then draws 1000, ledger PO2). Negative is refused.</summary>
    public int Portrait { get; init; }
    /// <summary>ARC-UI-068: the background's description number (the original's field 0x102, ledger MW19): a pre-made prototype's
    /// story (1039..1050 installed), 0 for none (the background texts then read 1000). Any number is kept, as the saved hero's is.</summary>
    public int BackgroundDescription { get; init; }
    /// <summary>ARC-UI-069: the PC's player name (the original's string field 0x10E, ledger MW21), its bytes without the terminating NUL: a
    /// pre-made prototype's name, empty for none (a new character's comes from its window's Accept, NW6). A name the session refuses
    /// (<see cref="SessionHeroLimits.ValidPlayerName"/>) refuses the hero.</summary>
    public IReadOnlyList<byte> PlayerName { get; init; } = [];
    /// <summary>ARC-MAGIC-1658: the PC's stored age (base stat 25, ledger CS5): a pre-made prototype's; null for none read. A negative one is refused.</summary>
    public int? Age { get; init; }
}

/// <summary>
/// Saved hero state: prototype, race, gender, stored stats in <see cref="SessionHeroLimits.StoredStats"/> order, level,
/// experience (ARC-WORLD-030), unspent points, alignment, the advancement fields (ARC-WORLD-036) and the applied innate effects with their modifiers (race first, then gender; an innate
/// effect without a modelled change is not listed), the innate effects' skill changes (ARC-SKILLS-002) and the fate points with
/// the armed fates (ARC-WORLD-054). Gold and the kit items live in <see cref="SessionInventoryState"/>.
/// </summary>
public sealed class SessionHeroState
{
    internal SessionHeroState(int prototype, CharacterRace race, CharacterGender gender, int[] stats, int level, int unspentPoints,
        int alignment, StatEffectDefinition? raceEffect, StatEffectDefinition? genderEffect, int experience = 0,
        SessionHeroAdvancement? advancement = null, ImmutableArray<SessionInnateSkillChange> innateSkills = default, FateState fate = default,
        int background = 0, int backgroundDescription = 0, ImmutableArray<byte> playerName = default, int portrait = 0,
        ImmutableArray<int> resistances = default, int? age = null, bool itemStolen = false)
    {
        ItemStolen = itemStolen;
        Resistances = resistances.IsDefault ? SessionHeroLimits.NoResistances : resistances; Age = age;
        Background = background; BackgroundDescription = backgroundDescription;
        PlayerName = playerName.IsDefault ? [] : playerName; Portrait = portrait;
        Prototype = prototype; Race = race; Gender = gender; Stats = Array.AsReadOnly(stats); Level = level;
        UnspentPoints = unspentPoints; Alignment = alignment; RaceEffect = raceEffect; GenderEffect = genderEffect;
        Experience = experience; Advancement = advancement ?? SessionHeroAdvancement.None;
        InnateSkills = innateSkills.IsDefault ? [] : innateSkills;
        Fate = fate;
    }

    public int Prototype { get; }
    public CharacterRace Race { get; }
    public CharacterGender Gender { get; }
    public IReadOnlyList<int> Stats { get; }
    public int Level { get; }
    /// <summary>The stored experience (ARC-WORLD-030).</summary>
    public int Experience { get; }
    public int UnspentPoints { get; }
    public int Alignment { get; }
    public StatEffectDefinition? RaceEffect { get; }
    public StatEffectDefinition? GenderEffect { get; }
    /// <summary>The skills, colleges, degrees, bought points and auto-level scheme (ARC-WORLD-036).</summary>
    public SessionHeroAdvancement Advancement { get; }
    /// <summary>The race and gender effects' skill changes (ARC-SKILLS-002), race first, in the effects' order.</summary>
    public ImmutableArray<SessionInnateSkillChange> InnateSkills { get; }
    /// <summary>The fate points (0..100) and the armed fates (ARC-WORLD-054).</summary>
    public FateState Fate { get; }
    /// <summary>ARC-WORLD-069: the PC's background id (the original's PC field 0x101, written by character creation; a pre-made hero's
    /// comes from its prototype); 0 for none.</summary>
    public int Background { get; }
    /// <summary>ARC-WORLD-097: the description number stored with the background (the original's PC field 0x102, written by
    /// <c>background_set</c> 0x4C25E0 and zeroed by its clear 0x4C2650); 0 for none. A pre-made hero's is 0 (not read yet).</summary>
    public int BackgroundDescription { get; }
    /// <summary>ARC-UI-033: the PC's player name (the original's string field 0x10E), its bytes without the terminating NUL as the game
    /// stores them; empty for none, which every hero starts with (the new-character window's Accept writes it, ledger NW6).</summary>
    public ImmutableArray<byte> PlayerName { get; }
    /// <summary>ARC-UI-033: the PC's portrait id (the original's field 0xE7, ledger PO9); 0 for none.</summary>
    public int Portrait { get; }
    /// <summary>ARC-MAGIC-1658: the PC's stored resistance array (the original's field 31, <c>obj_f_resistance_idx</c>): normal, fire, electrical, poison, magic, the base the worn armour and the effects are laid over.
    /// Zero for a new hero (a PC prototype stores none) and written by the TraitIdx component alone, unclamped as the indexed write 0x407340 stores it. Always <see cref="SessionHeroLimits.ResistanceCount"/> entries.</summary>
    public ImmutableArray<int> Resistances { get; }
    /// <summary>ARC-MAGIC-1658: the PC's stored age (base stat 25, which only the character window shows): a pre-made hero's from its prototype; null for a hero whose age the session has not read (a save of schema 98 or before: the
    /// TraitIdx component adds to a stored value, so it is not ready for it).</summary>
    public int? Age { get; }
    /// <summary>ARC-AI-5088 (ledger PP6): critter flags 2 bit 0x01 of the PC, "item stolen", set by an NPC thief's steal that moved something and cleared by the PC's own inventory open</summary>
    public bool ItemStolen { get; }
    /// <summary>The same hero with the "item stolen" mark set or cleared (ARC-AI-5088).</summary>
    internal SessionHeroState WithItemStolen(bool itemStolen) =>
        new(Prototype, Race, Gender, [.. Stats], Level, UnspentPoints, Alignment, RaceEffect, GenderEffect, Experience, Advancement, InnateSkills, Fate, Background, BackgroundDescription, PlayerName, Portrait, Resistances, Age, itemStolen);

    /// <summary>The same hero with a new level, experience and unspent points (an experience award).</summary>
    internal SessionHeroState WithExperience(int level, int experience, int unspentPoints) =>
        new(Prototype, Race, Gender, [.. Stats], level, unspentPoints, Alignment, RaceEffect, GenderEffect, experience, Advancement, InnateSkills, Fate, Background, BackgroundDescription, PlayerName, Portrait, Resistances, Age, ItemStolen);

    /// <summary>The same hero with new stored stats, level, experience, unspent points and advancement (a scheme's purchases).</summary>
    internal SessionHeroState With(int[] stats, int level, int experience, int unspentPoints, SessionHeroAdvancement advancement) =>
        new(Prototype, Race, Gender, stats, level, unspentPoints, Alignment, RaceEffect, GenderEffect, experience, advancement, InnateSkills, Fate, Background, BackgroundDescription, PlayerName, Portrait, Resistances, Age, ItemStolen);

    /// <summary>The same hero with a new stored alignment (ARC-WORLD-067).</summary>
    internal SessionHeroState WithAlignment(int alignment) =>
        new(Prototype, Race, Gender, [.. Stats], Level, UnspentPoints, alignment, RaceEffect, GenderEffect, Experience, Advancement, InnateSkills, Fate, Background, BackgroundDescription, PlayerName, Portrait, Resistances, Age, ItemStolen);

    /// <summary>The same hero with new fate points and armed fates (ARC-WORLD-054).</summary>
    internal SessionHeroState WithFate(FateState fate) =>
        new(Prototype, Race, Gender, [.. Stats], Level, UnspentPoints, Alignment, RaceEffect, GenderEffect, Experience, Advancement, InnateSkills, fate, Background, BackgroundDescription, PlayerName, Portrait, Resistances, Age, ItemStolen);

    /// <summary>The same hero with a new background and description number (ARC-WORLD-097).</summary>
    internal SessionHeroState WithBackground(int background, int description) =>
        new(Prototype, Race, Gender, [.. Stats], Level, UnspentPoints, Alignment, RaceEffect, GenderEffect, Experience, Advancement, InnateSkills, Fate, background, description, PlayerName, Portrait, Resistances, Age, ItemStolen);

    /// <summary>The same hero with a new stored resistance array (ARC-MAGIC-1658).</summary>
    internal SessionHeroState WithResistances(ImmutableArray<int> resistances) =>
        new(Prototype, Race, Gender, [.. Stats], Level, UnspentPoints, Alignment, RaceEffect, GenderEffect, Experience, Advancement, InnateSkills, Fate, Background, BackgroundDescription, PlayerName, Portrait, resistances, Age, ItemStolen);

    /// <summary>The same hero with a new stored age (ARC-MAGIC-1658).</summary>
    internal SessionHeroState WithAge(int age) =>
        new(Prototype, Race, Gender, [.. Stats], Level, UnspentPoints, Alignment, RaceEffect, GenderEffect, Experience, Advancement, InnateSkills, Fate, Background, BackgroundDescription, PlayerName, Portrait, Resistances, age, ItemStolen);

    /// <summary>The same hero with another race, gender, their innate stat effects and their innate skill changes (ARC-MAGIC-1658: the race and gender cases of the stat setter).</summary>
    internal SessionHeroState WithInnate(CharacterRace race, CharacterGender gender, StatEffectDefinition? raceEffect, StatEffectDefinition? genderEffect, ImmutableArray<SessionInnateSkillChange> innateSkills) =>
        new(Prototype, race, gender, [.. Stats], Level, UnspentPoints, Alignment, raceEffect, genderEffect, Experience, Advancement, innateSkills, Fate, Background, BackgroundDescription, PlayerName, Portrait, Resistances, Age, ItemStolen);

    /// <summary>The same hero with a new player name (ARC-UI-033).</summary>
    internal SessionHeroState WithPlayerName(ImmutableArray<byte> name) =>
        new(Prototype, Race, Gender, [.. Stats], Level, UnspentPoints, Alignment, RaceEffect, GenderEffect, Experience, Advancement, InnateSkills, Fate, Background, BackgroundDescription, name, Portrait, Resistances, Age, ItemStolen);
}

/// <summary>The hero domain of one owner: its saved fields and the character owner built from them.</summary>
internal sealed class HeroDomain
{
    /// <summary>Entity ids of kit items: <c>kit:1</c>, <c>kit:2</c>, … in kit order. A seed item with such an id would be
    /// an <see cref="GameSessionFailure.InventoryMismatch"/> like any other item the PC already holds.</summary>
    internal const string KitPrefix = "kit:";

    private HeroDomain(SessionHeroState state, CharacterStatsOwner stats)
    {
        State = state;
        Stats = stats;
    }

    /// <summary>Replaced by <see cref="Apply"/> (an experience award, ARC-WORLD-030, or a scheme's purchases, ARC-WORLD-036).</summary>
    internal SessionHeroState State { get; private set; }
    internal CharacterStatsOwner Stats { get; private set; }

    /// <summary>ARC-DEV-266 (MIG8 leftover, SA14): the PC's flag elements and variables, fields 272 and 273 of the PC object, kept on the hero
    /// that owns them (a session without a hero has none) and saved with it (the <c>hero</c> section's <c>scripts</c>, schema 79). Sparse: a
    /// zero element is not kept (<see cref="ScriptStores.Write"/>).</summary>
    private readonly Dictionary<int, int> _pcFlags = [], _pcVariables = [];

    /// <summary>The value a script left in the PC's variable, 0 until one did.</summary>
    internal int PcVariable(int index) => ScriptStores.Read(_pcVariables, index);

    /// <summary>A script stores a value in the PC's variable.</summary>
    internal void SetPcVariable(int index, int value) => ScriptStores.Write(_pcVariables, index, value);

    /// <summary>Whether a script set the PC's flag: bit flag mod 32 of element flag / 32.</summary>
    internal bool PcFlag(int flag) => (ScriptStores.Read(_pcFlags, flag >> 5) >> (flag & 31) & 1) != 0;

    /// <summary>A script sets or clears the PC's flag; the other 31 of its element stay.</summary>
    internal void SetPcFlag(int flag, bool value)
    {
        var word = ScriptStores.Read(_pcFlags, flag >> 5);
        ScriptStores.Write(_pcFlags, flag >> 5, value ? word | 1 << (flag & 31) : word & ~(1 << (flag & 31)));
    }

    /// <summary>What the scripts left in the PC's flags and variables, as a save holds it.</summary>
    internal (SessionScriptCell[] Flags, SessionScriptCell[] Variables) CaptureScriptValues() => (ScriptStores.Cells(_pcFlags), ScriptStores.Cells(_pcVariables));

    /// <summary>The PC's flags and variables of a save, the flags first; refused at the first cell no save could hold.</summary>
    internal GameSessionFailure RestoreScriptValues(SessionScriptState saved) =>
        ScriptStores.Fill(saved.PcFlags, SessionScriptLimits.PcFlagElements, _pcFlags) is var flags and not GameSessionFailure.None ? flags
            : ScriptStores.Fill(saved.PcVariables, SessionScriptLimits.PcIndexes, _pcVariables);

    /// <summary>Takes a new state of the same hero: the character owner's stored stats follow it. The caller has built the
    /// state from admitted values, so a refused stat is a broken invariant.</summary>
    internal void Apply(SessionHeroState next)
    {
        for (var index = 0; index < next.Stats.Count; index++)
            if (next.Stats[index] != State.Stats[index] &&
                Stats.SetBase(SessionHeroLimits.StoredStats[index], next.Stats[index]).Disposition == CharacterStatsDisposition.Rejected)
                throw new InvalidOperationException("Hero stat refused after admission.");
        State = next;
    }

    /// <summary>ARC-MAGIC-1658: takes a new state whose race, gender or innate effects changed together with the character owner built from it (<see cref="BuildFrom"/>); the caller re-applies the durable effects to the owner.</summary>
    internal void Replace(HeroDomain next)
    {
        State = next.State;
        Stats = next.Stats;
    }

    /// <summary>The hero built from a state's own fields (null as <see cref="Build"/> is).</summary>
    internal static HeroDomain? BuildFrom(SessionHeroState state) =>
        Build(state.Prototype, state.Race, state.Gender, state.Stats, state.Level, state.UnspentPoints, state.Alignment, state.RaceEffect, state.GenderEffect, state.Experience,
            state.Advancement, state.InnateSkills, state.Fate, state.Background, state.BackgroundDescription, state.PlayerName, state.Portrait, state.Resistances, state.Age, state.ItemStolen);

    internal static string KitEntity(int index) => KitPrefix + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The number n of a kit entity <c>kit:n</c> (1-based), or null for any other entity.</summary>
    internal static int? KitNumber(string entity) =>
        entity.StartsWith(KitPrefix, StringComparison.Ordinal) && int.TryParse(entity.AsSpan(KitPrefix.Length), System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture, out var n) && n >= 1 && entity == KitEntity(n - 1) ? n : null;

    /// <summary>
    /// Builds the hero from saved or new fields; null when any field is outside its range or an effect is not one the
    /// character owner admits (no modifiers, an unknown stat or operator, a magnitude above its limit), or an innate skill change
    /// is not one <see cref="SessionInnateSkillChange.IsValid"/> admits, more than <see cref="SessionInnateSkillChange.MaxPerEffect"/> of
    /// one cause, or a race change after a gender change (the effects' order, which the aggregation of bounds reads), or a fate state
    /// outside 0..100 points and the eleven armed bits.
    /// The character owner holds only this hero's race and gender effects; the session never calls its race or gender setters.
    /// </summary>
    internal static HeroDomain? Build(int prototype, CharacterRace race, CharacterGender gender, IReadOnlyList<int>? stats,
        int level, int unspentPoints, int alignment, StatEffectDefinition? raceEffect, StatEffectDefinition? genderEffect, int experience,
        SessionHeroAdvancement? advancement, IReadOnlyList<SessionInnateSkillChange>? innateSkills, FateState fate = default, int background = 0,
        int backgroundDescription = 0, IReadOnlyList<byte>? playerName = null, int portrait = 0, ImmutableArray<int> resistances = default, int? age = null, bool itemStolen = false)
    {
        if (!resistances.IsDefault && resistances.Length != SessionHeroLimits.ResistanceCount || age < 0) return null;
        if (background is < SessionHeroLimits.MinBackground or > SessionHeroLimits.MaxBackground) return null;
        if (portrait < 0 || !SessionHeroLimits.ValidPlayerName(playerName ?? [])) return null;
        advancement ??= SessionHeroAdvancement.None;
        if (!fate.IsValid) return null;
        if (!advancement.IsValid()) return null;
        ImmutableArray<SessionInnateSkillChange> skills = [.. innateSkills ?? []];
        if (skills.Length > SessionInnateSkillChange.MaxChanges || !skills.All(SessionInnateSkillChange.IsValid)) return null;
        var raceSkills = skills.Count(change => change.Cause == EffectCause.Race);
        if (raceSkills > SessionInnateSkillChange.MaxPerEffect || skills.Length - raceSkills > SessionInnateSkillChange.MaxPerEffect ||
            skills.Skip(raceSkills).Any(change => change.Cause == EffectCause.Race)) return null;
        // Checked on the copy, so a list whose count and contents disagree cannot pass.
        var values = stats?.ToArray();
        if (prototype < 1 || values is null || values.Length != SessionHeroLimits.StoredStats.Length) return null;
        if (level is < SessionHeroLimits.MinLevel or > SessionHeroLimits.MaxLevel ||
            unspentPoints is < SessionHeroLimits.MinUnspentPoints or > SessionHeroLimits.MaxUnspentPoints ||
            experience is < SessionHeroLimits.MinExperience or > SessionHeroLimits.MaxExperience ||
            alignment is < SessionHeroLimits.MinAlignment or > SessionHeroLimits.MaxAlignment) return null;
        var races = raceEffect is null ? ImmutableDictionary<CharacterRace, StatEffectDefinition>.Empty
            : ImmutableDictionary<CharacterRace, StatEffectDefinition>.Empty.Add(race, raceEffect);
        var genders = genderEffect is null ? ImmutableDictionary<CharacterGender, StatEffectDefinition>.Empty
            : ImmutableDictionary<CharacterGender, StatEffectDefinition>.Empty.Add(gender, genderEffect);
        var created = CharacterStatsOwner.Create(new(race, gender, new(races, genders),
            // ARC-DEV-366: the owner holds as many applied effects as the session's list admits (the character owner's default 64 would refuse the 65th stat effect after the session admitted it).
            CharacterStatLimits.Default with { MaxAppliedEffects = SessionEffectLimits.MaxHeroEffects }));
        if (created.Owner is not { } owner) return null;
        for (var index = 0; index < values.Length; index++)
            if (owner.SetBase(SessionHeroLimits.StoredStats[index], values[index]).Disposition == CharacterStatsDisposition.Rejected) return null;
        return new(new(prototype, race, gender, values, level, unspentPoints, alignment, raceEffect, genderEffect, experience, advancement, skills, fate, background, backgroundDescription, [.. playerName ?? []], portrait, resistances, age, itemStolen), owner);
    }

    /// <summary>The DLG reply-eligibility facts of this hero (see <see cref="GameSessionOwner.QueryHeroDialogFacts"/>).</summary>
    internal DialogPcFacts DialogFacts(CharacterStatsSnapshot snapshot)
    {
        var gender = State.Gender == CharacterGender.Female ? DialogPcGender.Female : DialogPcGender.Male;
        return new(gender, snapshot.GetEffective(CharacterStat.Intelligence), HasDumbBackground, SourceRace(State.Race));
    }

    /// <summary>Whether the background makes the dumb test (0x45FC00, ledger BG5) pass at any intelligence: 55, 74 or 75.</summary>
    internal bool HasDumbBackground => State.Background is 55 or 74 or 75;

    /// <summary>The source's zero-based race index (human 0 .. ogre 10), the value DLG race selectors compare.</summary>
    internal static int SourceRace(CharacterRace race) => race switch
    {
        CharacterRace.Human => 0, CharacterRace.Dwarf => 1, CharacterRace.Elf => 2, CharacterRace.HalfElf => 3,
        CharacterRace.Gnome => 4, CharacterRace.Halfling => 5, CharacterRace.HalfOrc => 6, CharacterRace.HalfOgre => 7,
        CharacterRace.DarkElf => 8, CharacterRace.Ogre => 9, CharacterRace.Orc => 10,
        _ => throw new ArgumentOutOfRangeException(nameof(race)),
    };
}
