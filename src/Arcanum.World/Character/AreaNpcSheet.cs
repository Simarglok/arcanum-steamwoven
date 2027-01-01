using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Magic;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Skills;

namespace Arcanum.World;

/// <summary>
/// ARC-UI-088: an NPC's character sheet for the dialog action <c>ce</c> (the original's window mode 2, ledger CHW24): the main page's view, the
/// skills, tech and stats pages and the sheet the spells page is built from, and the NPC's auto-level scheme (ARC-UI-1742: the scheme page names it and
/// lists the schemes without a press, ledger ALP7). Read-only: no + or − button anywhere.
/// </summary>
public sealed record AreaNpcSheetPages(string Entity, AreaCharacterSheetView View, AreaSkillsPageView Skills, AreaStatsPageView Stats, AreaTechPageView Tech,
    AdvancementSheet Sheet, AdvancementModifiers Modifiers, int AutoLevelScheme = 0)
{
    /// <summary>The spells page of <paramref name="college"/> (0..15) from the NPC's spell book; <paramref name="costToldShort"/> as in <see cref="AreaSpellsPage.BuildFor"/>.</summary>
    public AreaSpellsPageView Spells(SpellData? data, int college, System.Collections.Immutable.ImmutableArray<int> willpower, bool costToldShort) =>
        AreaSpellsPage.BuildFor(data, college, Sheet.Colleges, Sheet.MasteredCollege, Sheet.Race, willpower, null, Sheet.UnspentPoints, costToldShort);
}

/// <summary>
/// ARC-UI-088: builds an NPC's sheet from what the viewer has of it: its stored fields (<see cref="CombatFields"/>: the name's critter record,
/// experience, alignment, gender, stored resistances), its sheet as the session saved it or its map data loads it (level, points, stats, skills,
/// spell book, degrees; <see cref="AreaAdvancement.Npc"/>) with its effects' changes, and its life. What the original's
/// sheet of an NPC shows is in the ledger (CHW24). Godot-free.
/// </summary>
public static class AreaNpcSheet
{
    // The original's stat numbers of the stored base stats (obj_f_critter_stat_base_idx).
    private const int ExperienceStat = 18, GenderStat = 26;

    /// <summary>The name the sheet prints: the NPC's own description, whether the hero has met it or not. The original's sheet asks the name with the shown critter as its own viewer (0x55A240 calls 0x441B60),
    /// and a critter always knows itself (0x45F970). Null when the description is empty.</summary>
    public static string? NameOf(AreaObjectRecord row, ObjectDescriptionCatalog? catalog) => AreaHoverIndex.Text(row, catalog, CritterRecognition.Recognized);

    /// <summary>The sheet of an NPC, or null when its fields give no admissible sheet.</summary>
    /// <param name="loaded">The NPC's sheet and effects as <see cref="AreaAdvancement.Npc(GameSessionOwner, string, CombatFields, Func{int, Arcanum.Data.Characters.EffectRule})"/> reads them now (ARC-COMBAT-5703: under the effect list and poison the session holds, so the skills page shows the fight's levels); the session's saved record replaces the sheet.</param>
    /// <param name="life">The NPC's current and maximum hit points and fatigue (null: its hit and fatigue points show 0).</param>
    /// <param name="worn">The items the NPC wears now (<see cref="AreaCombatHost.Worn(GameSessionOwner, string)"/>), which the resistance lines count; null when no host lists it.</param>
    /// <param name="storedPortrait">ARC-UI-1791: the NPC's stored portrait number (null none); the slot shows it only when the local PC leads the NPC, else the icon (ledger CHW25).</param>
    public static AreaNpcSheetPages? Build(GameSessionOwner session, string name, CombatFields fields, (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers) loaded,
        AreaLife? life, IReadOnlyList<AreaNpcWornItem>? worn, SkillTexts? skillTexts, MesTextProfile profile, int? storedPortrait = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(fields);
        var entity = loaded.Loaded.Entity;
        // ARC-MAGIC-1475: the base stats and resistances a spell wrote into the NPC lie over its stored fields (experience, alignment, gender, the resistance lines).
        fields = session.QueryCritterIndexedWrites(entity).Apply(fields);
        if (fields.Critter is not { } critter) return null;
        // ARC-UI-1742: the scheme the sheet's scheme page names is the NPC's own, the session's saved record's over its map data's.
        var record = session.QueryNpcAdvancement(loaded.Loaded);
        var sheet = record.Sheet;
        var modifiers = loaded.Modifiers;
        var stored = critter.BaseStats;
        int Stored(int index) => index < stored.Count ? stored[index] : 0;
        var experience = Stored(ExperienceStat);
        var table = session.Experience?.Levels;
        // ARC-COMBAT-5647: the stat lines are the fight's own read (the original has one stat getter, 0x4B0490): the saved sheet under the session's effect list, else the stored one, with every change of a derived stat
        // (encumbrance's speed), in the NPC's life state now (poison, crippled legs), sector and Tempus Fugit's change. A critter the combat cannot build keeps its sheet under the loaded changes.
        // A worn item the combat refuses leaves the NPC without its armour, never without its other lines.
        worn ??= [];
        var fighter = (SessionCritterCombat.FromWorn(entity, fields, worn.Select(item => KeyValuePair.Create(item.Slot, item.Fields))).Combat ?? SessionCritterCombat.From(entity, fields).Combat) is { } built
            ? session.Levelled(built) : null;
        var state = fighter is null ? default : session.QueryLife(fighter.Target).View?.Record.State ?? fighter.Loaded;
        var stats = fighter?.Stats(state);
        int Effective(CharacterStat stat) => stats?.GetEffective(stat) ?? AutoLevelRules.EffectiveStat(sheet, modifiers, stat);
        var npcSkills = session.QueryNpcSkills(new SessionNpcAdvancement(entity, sheet, loaded.Loaded.AutoLevelScheme), modifiers);
        // ARC-MAGIC-1190 (TF2): Tempus Fugit's change for a critter without combat values.
        var speedShift = session.TempusFugitShiftOf(entity, unchecked((int)fields.Object.SpellFlags));
        var primary = AreaStatsPage.StatOrder.Select(stat => new AreaSheetValue(AreaCharacterSheet.Label(stat), Effective(stat),
            stats is null ? Mark(sheet, modifiers, stat) : AreaCharacterSheet.Mark(stats, stat))).ToArray();
        var secondary = new[]
        {
            CharacterStat.CarryWeight, CharacterStat.DamageBonus, CharacterStat.AcAdjustment, CharacterStat.Speed, CharacterStat.HealRate,
            CharacterStat.PoisonRecovery, CharacterStat.ReactionModifier, CharacterStat.MaxFollowers,
        }.Select(stat => new AreaSheetValue(AreaCharacterSheet.Label(stat), Derived(stat))).ToArray();
        // Ledger AP4: the getter adds one follower at Persuasion training Expert or Master.
        int Derived(CharacterStat stat) => fighter is null || stats is null ? AutoLevelRules.DerivedStat(sheet, modifiers, stat, speedShift)
            : stat == CharacterStat.MaxFollowers ? fighter.MaxFollowers(state, (PersuasionTraining)(int)npcSkills[Skill.Persuasion].Training) : stats.GetEffective(stat);
        // ARC-WORLD-5002 (AQ3, AQ5): the aptitude line adds the adjustment of the sector the NPC stands in (the getter does; read once, as the sheet opens).
        var aptitude = stats?.GetEffective(CharacterStat.MagickTechAptitude) ?? AutoLevelRules.DerivedStat(sheet, modifiers, CharacterStat.MagickTechAptitude, sectorAptitude: session.NpcSectorAptitude?.Invoke(entity) ?? 0);
        // ARC-COMBAT-5721 (0x55EC90, ledger CS7, AP5): the value the follow checks read, the NPC's effect list over its stored alignment.
        var alignment = AreaAiHost.AlignmentUnder(critter, fighter is null ? null : session.QueryNpcEffects(fighter.Target));
        // The resistances in their display form (0x43D6D0), the same read as the doll's armour rating, 0 to 95 but for a monstrous NPC. A critter the combat cannot build shows its stored ones
        // (normal, fire, electrical, poison, magic) with the constitution bonus.
        var resist = fields.Object.Resistances;
        int Resist(int index) => index < resist.Count ? Math.Clamp(resist[index], -CombatantRules.MaxValue, CombatantRules.MaxValue) : 0;
        var (shown, magick) = fighter is not null
            ? fighter.DisplayResistances(state, Resist(4), AreaWornIdentity.Of(session, worn))
            : (CombatantRules.Resistances(new(Resist(0), Resist(3), Resist(2), Resist(1)), EquipmentResistances.None, Effective(CharacterStat.Constitution), sheet.Monstrous),
                CombatantRules.MagicResistance(Resist(4), 0, sheet.Monstrous, []));
        AreaSheetValue Resistance(string label, int value) => new(label, value);
        var resistances = new[]
        {
            Resistance("Normal", shown.Normal), Resistance("Magick", magick), Resistance("Fire", shown.Fire),
            Resistance("Poison", shown.Poison), Resistance("Electrical", shown.Electrical),
        };
        var led = session.QueryPcLeader(entity) is not null;
        var view = new AreaCharacterSheetView(name, sheet.Race, Stored(GenderStat) == 0 ? CharacterGender.Female : CharacterGender.Male, sheet.Level, experience,
            table is null ? null : ExperienceRules.ToNextLevel(table, Math.Clamp(sheet.Level, 1, ExperienceRules.MaxLevel), experience), sheet.UnspentPoints,
            alignment / 10, Math.Max(0, aptitude), Math.Max(0, -aptitude), life?.Health ?? 0, life?.MaxHealth ?? 0, life?.Fatigue ?? 0, life?.MaxFatigue ?? 0,
            primary, secondary, resistances)
        {
            ShowRaceGender = !sheet.Monstrous,
            // ARC-UI-1791 (ledger CHW25): the NPC has no age line; its slot shows its portrait when the local PC leads it and it stores one, else the icon of 0x553D10 by its flags, then its race
            // (the race the sheet's text names, so both agree).
            LedByHero = led,
            PortraitId = led ? storedPortrait : null,
            IconArt = led && storedPortrait is not null ? null : AreaCharacterSheetIcon.NpcArt(critter.Flags, (int)sheet.Race),
        };
        var skills = AreaSkillsPage.BuildFor(npcSkills, skillTexts, profile,
            sheet.UnspentPoints, null);
        var rows = new AreaStatRow[AreaStatsPage.Rows];
        rows[0] = new(0, AdvancementTrack.HitPoints, null, "Hit points", sheet.HitPointPoints, life?.MaxHealth ?? 0, CharacterPointRules.PoolPointCost, sheet.HitPointPoints);
        rows[1] = new(1, AdvancementTrack.Fatigue, null, "Fatigue", sheet.FatiguePoints, life?.MaxFatigue ?? 0, CharacterPointRules.PoolPointCost, sheet.FatiguePoints);
        for (var row = 2; row < AreaStatsPage.Rows; row++)
        {
            var stat = AreaStatsPage.StatOrder[row - 2];
            rows[row] = new(row, AdvancementTrack.Stat, stat, stat.ToString(), sheet.Stats[(int)stat], primary[row - 2].Value, CharacterPointRules.NextStatCost(sheet, stat),
                sheet.Stats[(int)stat]);
        }
        var statsPage = new AreaStatsPageView(rows, sheet.UnspentPoints, false);
        var intelligence = Effective(CharacterStat.Intelligence);
        var tech = new AreaTechPageView([.. Enumerable.Range(0, AreaCharacterSheetPagesLayout.Disciplines).Select(discipline =>
        {
            var degree = TechDegreeRules.Degree(sheet, discipline);
            return new AreaTechRow(discipline, degree, TechDegreeRules.CountingDegree(degree, intelligence),
                TechDegreeRules.EffectiveExpertise(degree, intelligence, []), degree);
        })], false);
        return new(entity, view, skills, statsPage, tech, sheet, modifiers, record.AutoLevelScheme);
    }

    /// <summary>The mark of a stat's colour (0x55B2A0): the effects' changes of the base value, green above it, red below.</summary>
    private static AreaSheetMark Mark(AdvancementSheet sheet, AdvancementModifiers modifiers, CharacterStat stat)
    {
        var value = sheet.Stats[(int)stat];
        var adjusted = EffectModifiers.Apply(value, modifiers.Stats.Where(m => m.Stat == stat).Select(m => new EffectModifier(m.Operator, m.Value)).ToArray());
        return adjusted > value ? AreaSheetMark.Raised : adjusted < value ? AreaSheetMark.Lowered : AreaSheetMark.None;
    }
}
