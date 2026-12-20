using Arcanum.Data.Combat;
using Arcanum.Data.Magic;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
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
    /// <summary>The spells page of <paramref name="college"/> (0..15) from the NPC's spell book.</summary>
    public AreaSpellsPageView Spells(SpellData? data, int college, System.Collections.Immutable.ImmutableArray<int> willpower) =>
        AreaSpellsPage.BuildFor(data, college, Sheet.Colleges, Sheet.MasteredCollege, Sheet.Race, willpower, null, Sheet.UnspentPoints);
}

/// <summary>
/// ARC-UI-088: builds an NPC's sheet from what the viewer has of it: its stored fields (<see cref="CombatFields"/>: the name's critter record,
/// experience, alignment, gender, stored resistances), its sheet as the session saved it or its map data loads it (level, points, stats, skills,
/// spell book, degrees; <see cref="AreaAdvancement.Npc"/>) with its effects' changes, and its life. Every mismatch with the original's sheet
/// (the worn armour's resistances, the portrait) is listed in the ledger (CHW24). Godot-free.
/// </summary>
public static class AreaNpcSheet
{
    // The original's stat numbers of the stored base stats (obj_f_critter_stat_base_idx).
    private const int ExperienceStat = 18, AlignmentStat = 19, GenderStat = 26;

    /// <summary>The sheet of an NPC, or null when its fields give no admissible sheet.</summary>
    /// <param name="loaded">The NPC's sheet and effects as its map data loads them (<see cref="AreaAdvancement.Npc"/>); the session's saved record replaces the sheet.</param>
    /// <param name="life">The NPC's current and maximum hit points and fatigue (null: its hit and fatigue points show 0).</param>
    /// <param name="storedPortrait">ARC-UI-1791: the NPC's stored portrait number (null none); the slot shows it only when the local PC leads the NPC, else the icon (ledger CHW25).</param>
    public static AreaNpcSheetPages? Build(GameSessionOwner session, string name, CombatFields fields, (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers) loaded,
        AreaLife? life, SkillTexts? skillTexts, MesTextProfile profile, int? storedPortrait = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(fields);
        var entity = loaded.Loaded.Entity;
        // ARC-MAGIC-1475: the base stats and resistances a spell wrote into the NPC lie over its stored fields (experience, alignment, gender, the resistance lines).
        fields = session.QueryCritterIndexedWrites(entity).Apply(fields);
        if (fields.Critter is not { } critter) return null;
        // ARC-UI-1742: the scheme the sheet's scheme page names is the NPC's own, the session's saved record's over its map data's.
        var record = session.QueryNpcAdvancement(entity) ?? loaded.Loaded;
        var sheet = record.Sheet;
        var modifiers = loaded.Modifiers;
        var stored = critter.BaseStats;
        int Stored(int index) => index < stored.Count ? stored[index] : 0;
        var experience = Stored(ExperienceStat);
        var table = session.Experience?.Levels;
        // ARC-MAGIC-1190 (TF2): the speed line shows Tempus Fugit's change as the combat reads it (the session's written spell flags over the NPC's stored ones).
        var speedShift = session.TempusFugitShiftOf(entity, unchecked((int)fields.Object.SpellFlags));
        var primary = AreaStatsPage.StatOrder.Select(stat => new AreaSheetValue(AreaCharacterSheet.Label(stat), AutoLevelRules.EffectiveStat(sheet, modifiers, stat),
            Mark(sheet, modifiers, stat))).ToArray();
        var secondary = new[]
        {
            CharacterStat.CarryWeight, CharacterStat.DamageBonus, CharacterStat.AcAdjustment, CharacterStat.Speed, CharacterStat.HealRate,
            CharacterStat.PoisonRecovery, CharacterStat.ReactionModifier, CharacterStat.MaxFollowers,
        }.Select(stat => new AreaSheetValue(AreaCharacterSheet.Label(stat), AutoLevelRules.DerivedStat(sheet, modifiers, stat, speedShift))).ToArray();
        // ARC-WORLD-5002 (AQ3, AQ5): the aptitude line adds the adjustment of the sector the NPC stands in (the getter does; read once, as the sheet opens).
        var aptitude = AutoLevelRules.DerivedStat(sheet, modifiers, CharacterStat.MagickTechAptitude, sectorAptitude: session.NpcSectorAptitude?.Invoke(entity) ?? 0);
        // The stored resistances (normal, fire, electrical, poison, magic) and the constitution bonus, as 0x43D6D0 shows them; the worn armour of an NPC is not read (CHW24).
        var resist = fields.Object.Resistances;
        int Resist(int index) => index < resist.Count ? resist[index] : 0;
        // ARC-UI-1145: under the NPC's effect list as the combat reads it (the session's, else the map data's when the host gave the rules, GameSessionOwner.WithNpcEffects): the resistance
        // changes. The poison bonus reads the sheet's own effective constitution, the one its Constitution row shows. A critter the combat cannot build keeps the stored lines.
        var constitution = AutoLevelRules.EffectiveStat(sheet, modifiers, CharacterStat.Constitution);
        var (shown, magick) = SessionCritterCombat.From(entity, fields).Combat is { } built
            ? session.WithNpcEffects(built).SheetResistances(constitution, Resist(4))
            : (CombatantRules.Resistances(new(Resist(0), Resist(3), Resist(2), Resist(1)), EquipmentResistances.None, constitution, sheet.Monstrous), Resist(4));
        AreaSheetValue Resistance(string label, int value) => new(label, Math.Clamp(value, 0, AreaCharacterSheet.MaxResistance));
        var resistances = new[]
        {
            Resistance("Normal", shown.Normal), Resistance("Magick", magick), Resistance("Fire", shown.Fire),
            Resistance("Poison", shown.Poison), Resistance("Electrical", shown.Electrical),
        };
        var led = session.QueryPcLeader(entity) is not null;
        var view = new AreaCharacterSheetView(name, sheet.Race, Stored(GenderStat) == 0 ? CharacterGender.Female : CharacterGender.Male, sheet.Level, experience,
            table is null ? null : ExperienceRules.ToNextLevel(table, Math.Clamp(sheet.Level, 1, ExperienceRules.MaxLevel), experience), sheet.UnspentPoints,
            Stored(AlignmentStat) / 10, Math.Max(0, aptitude), Math.Max(0, -aptitude), life?.Health ?? 0, life?.MaxHealth ?? 0, life?.Fatigue ?? 0, life?.MaxFatigue ?? 0,
            primary, secondary, resistances)
        {
            ShowRaceGender = !sheet.Monstrous,
            // ARC-UI-1791 (ledger CHW25): the NPC has no age line; its slot shows its portrait when the local PC leads it and it stores one, else the icon of 0x553D10 by its flags, then its race
            // (the race the sheet's text names, so both agree).
            LedByHero = led,
            PortraitId = led ? storedPortrait : null,
            IconArt = led && storedPortrait is not null ? null : AreaCharacterSheetIcon.NpcArt(critter.Flags, (int)sheet.Race),
        };
        var skills = AreaSkillsPage.BuildFor(session.QueryNpcSkills(new SessionNpcAdvancement(entity, sheet, loaded.Loaded.AutoLevelScheme), modifiers), skillTexts, profile,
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
        var stats = new AreaStatsPageView(rows, sheet.UnspentPoints, false);
        var intelligence = AutoLevelRules.EffectiveStat(sheet, modifiers, CharacterStat.Intelligence);
        var tech = new AreaTechPageView([.. Enumerable.Range(0, AreaCharacterSheetPagesLayout.Disciplines).Select(discipline =>
        {
            var degree = TechDegreeRules.Degree(sheet, discipline);
            return new AreaTechRow(discipline, degree, TechDegreeRules.CountingDegree(degree, intelligence),
                TechDegreeRules.EffectiveExpertise(degree, intelligence, []), degree);
        })], false);
        return new(entity, view, skills, stats, tech, sheet, modifiers, record.AutoLevelScheme);
    }

    /// <summary>The mark of a stat's colour (0x55B2A0): the effects' changes of the base value, green above it, red below.</summary>
    private static AreaSheetMark Mark(AdvancementSheet sheet, AdvancementModifiers modifiers, CharacterStat stat)
    {
        var value = sheet.Stats[(int)stat];
        var adjusted = EffectModifiers.Apply(value, modifiers.Stats.Where(m => m.Stat == stat).Select(m => new EffectModifier(m.Operator, m.Value)).ToArray());
        return adjusted > value ? AreaSheetMark.Raised : adjusted < value ? AreaSheetMark.Lowered : AreaSheetMark.None;
    }
}
