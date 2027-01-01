using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Arcanum.World.Tests;

namespace Arcanum.Presentation.Tests;

/// <summary>ARC-UI-088: the NPC's character sheet of the dialog action c-e (ledger WN1, WN2, CHW24) over an invented follower: human, every primary stat 8,
/// level 1, effect 300 (strength +1, intelligence −1), stored resistances, fire rank 1.</summary>
[TestClass]
public sealed class AreaNpcSheetTests
{
    private static GameSessionOwner Session() => ConversationSessionFixture.CreateWithHero();

    private static CombatFields Npc(uint flags = 0, int gender = 0, int experience = 40, int alignment = -250)
    {
        var stats = new int[28];
        for (var i = 0; i < 8; i++) stats[i] = 8;
        stats[17] = 1; stats[18] = experience; stats[19] = alignment; stats[26] = gender; stats[27] = 0;
        var spellTech = new int[25];
        spellTech[12] = 1; spellTech[16] = -1;
        // The stored resistances: normal, fire, electrical, poison, magic.
        return new(CombatFieldOrigin.AreaObject, new CombatObjectFields(16, 17102, 0, 0, 0, 0, 0, 1, 2, 0, 4, [10, 5, 0, 0, 20], 0),
            null, null, null, null, null,
            new CombatCritterFields(flags, 0, stats, new int[12], new int[4], spellTech, 0, 0, 0, 1, 0, 62, [new(300, 1)]), null);
    }

    private static EffectRule? Effect(int number) => number == 300
        ? new(300, true, [new(EffectAttributeKind.Stat, 0, EffectChangeOperator.Add, 1), new(EffectAttributeKind.Stat, 4, EffectChangeOperator.Add, -1)]) : null;

    private static AreaNpcSheetPages Build(GameSessionOwner session, CombatFields fields, AreaLife? life = null)
    {
        var loaded = AreaAdvancement.Npc("virgil", fields, Effect)!.Value;
        return AreaNpcSheet.Build(session, "Virgil", fields, loaded, life, null, null, AreaHoverIndex.TextProfile)!;
    }

    /// <summary>The follower's pages for a test of another window over them.</summary>
    internal static AreaNpcSheetPages Virgil() { using var session = Session(); return Build(session, Npc(), new AreaLife(12, 15, 9, 10, 0)); }

    [TestMethod]
    public void The_main_page_shows_the_npcs_own_values()
    {
        using var session = Session();
        var pages = Build(session, Npc(), new AreaLife(12, 15, 9, 10, 0));
        var view = pages.View;
        Assert.AreEqual(("Virgil", 1, 0, -25), (view.Name, view.Level, view.UnspentPoints, view.Alignment), "alignment 1/10 as the sheet prints it");
        Assert.AreEqual((12, 15, 9, 10), (view.HitPoints, view.MaxHitPoints, view.Fatigue, view.MaxFatigue), "the life the host reads");
        // Strength 8 + 1 and intelligence 8 − 1 by the effect, in the sheet's order (strength, constitution, dexterity, beauty, intelligence, willpower, perception, charisma).
        CollectionAssert.AreEqual(new[] { 9, 8, 8, 8, 7, 8, 8, 8 }, view.Stats.Select(stat => stat.Value).ToArray());
        Assert.AreEqual((AreaSheetMark.Raised, AreaSheetMark.None, AreaSheetMark.Lowered), (view.Stats[0].Mark, view.Stats[1].Mark, view.Stats[4].Mark));
        Assert.AreEqual(4500, view.Secondary[0].Value, "carry weight 500 × effective strength");
        Assert.IsTrue(view.ShowRaceGender);
        Assert.IsNull(view.ToNextLevel, "no experience table in this session");
    }

    /// <summary>ARC-WORLD-5002 (AQ3, AQ5): the aptitude line adds the adjustment of the sector the NPC stands in (the viewer's answer), as the stat getter does.</summary>
    [TestMethod]
    public void The_aptitude_line_adds_the_adjustment_of_the_sector_the_npc_stands_in()
    {
        using var session = Session();
        var plain = Build(session, Npc());
        var plainNet = plain.View.MagickAptitude - plain.View.TechAptitude;
        session.NpcSectorAptitude = entity => entity == "virgil" ? 15 : 0;
        var here = Build(session, Npc());
        Assert.AreEqual(plainNet + 15, here.View.MagickAptitude - here.View.TechAptitude);
        session.NpcSectorAptitude = _ => -9;
        var there = Build(session, Npc());
        Assert.AreEqual(plainNet - 9, there.View.MagickAptitude - there.View.TechAptitude);
    }

    /// <summary>ARC-UI-1742 (ledger ALP7): the NPC sheet names the NPC's own scheme (the stored field's, 62 here); a scheme the session saved for it wins.</summary>
    [TestMethod]
    public void The_sheet_carries_the_npcs_own_scheme_and_the_sessions_saved_one_wins()
    {
        using var session = Session();
        var fields = Npc();
        var loaded = AreaAdvancement.Npc("oid:virgil", fields, Effect)!.Value;
        Assert.AreEqual(62, AreaNpcSheet.Build(session, "Virgil", fields, loaded, null, null, null, AreaHoverIndex.TextProfile)!.AutoLevelScheme);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.ForNpc(loaded.Loaded), 70).Disposition);
        Assert.AreEqual(70, AreaNpcSheet.Build(session, "Virgil", fields, loaded, null, null, null, AreaHoverIndex.TextProfile)!.AutoLevelScheme);
    }

    private static int Speed(AreaNpcSheetPages pages) => pages.View.Secondary.Single(value => value.Label == AreaCharacterSheet.Label(CharacterStat.Speed)).Value;

    [TestMethod]
    public void The_speed_line_shows_the_tempus_fugit_change_the_combat_reads()
    {
        // ARC-MAGIC-1190 (TF2): the NPC's speed is dexterity 8 on the sheet; Tempus Fugit's +10 for a holder and -10 for everyone else (the stat range 1..100 clamps) show at once.
        using var session = Session();
        const string entity = "oid:virgil";
        var fields = Npc();
        var loaded = AreaAdvancement.Npc(entity, fields, Effect)!.Value;
        int Shown() => Speed(AreaNpcSheet.Build(session, "Virgil", fields, loaded, null, null, null, AreaHoverIndex.TextProfile)!);
        Assert.AreEqual(8, Shown(), "nobody holds the spell: no shift");
        const int flag = 0x4000000;
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.WriteObjectFlag(session.Version, "pc", SessionObjectFlagField.Spell, flag, true).Disposition);
        Assert.AreEqual(1, Shown(), "the hero holds it, the NPC does not: 8 - 10 is clamped to 1");
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.WriteObjectFlag(session.Version, entity, SessionObjectFlagField.Spell, flag, true).Disposition);
        Assert.AreEqual(18, Shown(), "the NPC holds it (it joined the hero): +10");
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.WriteObjectFlag(session.Version, "pc", SessionObjectFlagField.Spell, flag, false).Disposition);
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.WriteObjectFlag(session.Version, entity, SessionObjectFlagField.Spell, flag, false).Disposition);
        Assert.AreEqual(8, Shown(), "the spell is over");
    }

    /// <summary>ARC-COMBAT-5721 (0x55EC90 through the stat getter 0x4B0490, ledger CS7, AP5): the alignment line reads the effect list, the map data's or the session's, over the stored value.</summary>
    [TestMethod]
    public void The_alignment_line_reads_the_npcs_effects_over_the_stored_value()
    {
        using var session = Session();
        const string entity = "oid:virgil";
        // The combat values need the NPC fields.
        var plain = Npc() with { Npc = new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)]) };
        static EffectChange Align(int value) => new(EffectAttributeKind.Stat, 19, EffectChangeOperator.Add, value);
        EffectRule? Rules(int number) => number == 216 ? new(216, true, [Align(-50)]) : Effect(number);
        AreaSpellCasterHost.AttachNpcEffectRules(session, Rules);
        int Line(string id, CombatFields fields) =>
            AreaNpcSheet.Build(session, "Virgil", fields, AreaAdvancement.Npc(session, id, fields, Rules)!.Value, null, null, null, AreaHoverIndex.TextProfile)!.View.Alignment;
        Assert.AreEqual(-25, Line(entity, plain), "the stored -250");
        Assert.AreEqual(-30, Line("oid:placed", plain with { Critter = plain.Critter! with { Effects = [new(216, 5)] } }), "an effect its map data stores");
        var target = SessionCritterCombat.From(entity, plain).Combat!.Target;
        Assert.AreEqual(GameSessionFailure.None, session.AddNpcEffect(session.Version, target, new SessionEffectDefinition(216, [Align(-50)]), EffectCause.Item).Failure);
        Assert.AreEqual(-30, Line(entity, plain), "an effect the session added");
        Assert.AreEqual(GameSessionFailure.None, session.RemoveNpcEffect(session.Version, target, 216).Failure);
        Assert.AreEqual(-25, Line(entity, plain), "taken off");
    }

    private static readonly CharacterStat[] DerivedLines =
    [
        CharacterStat.CarryWeight, CharacterStat.DamageBonus, CharacterStat.AcAdjustment, CharacterStat.Speed, CharacterStat.HealRate,
        CharacterStat.PoisonRecovery, CharacterStat.ReactionModifier, CharacterStat.MaxFollowers,
    ];

    /// <summary>ARC-COMBAT-5647 (AC1, AC2; the one stat getter 0x4B0490): the stored changes of derived stats (encumbrance's speed among them) are on the sheet's derived lines, which are the fight's values, for the
    /// recruit, for a saved sheet, under an effect the session added and in the NPC's life state.</summary>
    [TestMethod]
    public void The_derived_lines_are_the_fights_values_with_the_stored_changes_of_derived_stats()
    {
        using var session = Session();
        const string entity = "oid:virgil";
        var plain = Npc();
        var fields = plain with
        {
            Npc = new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)]),
            Critter = plain.Critter! with { Effects = [new(300, 1), new(158, 5), new(159, 5)] },
        };
        // The original's stat numbers: the primary stats 0 to 7, the derived ones 8 to 15 in the sheet's order.
        EffectChange Change(CharacterStat stat, int value) => new(EffectAttributeKind.Stat, Array.IndexOf(DerivedLines, stat) is >= 0 and var line ? 8 + line : (int)stat, EffectChangeOperator.Add, value);
        EffectRule? Rules(int number) => number == 158 ? new(158, true, [Change(CharacterStat.CarryWeight, 700), Change(CharacterStat.DamageBonus, 3), Change(CharacterStat.AcAdjustment, 4), Change(CharacterStat.Speed, -2),
            Change(CharacterStat.HealRate, 2), Change(CharacterStat.PoisonRecovery, 5), Change(CharacterStat.ReactionModifier, 6)]) : number == 159 ? new(159, true, [Change(CharacterStat.MaxFollowers, 1)]) : Effect(number);
        AreaSpellCasterHost.AttachNpcEffectRules(session, Rules);
        var loaded = AreaAdvancement.Npc(entity, fields, Rules)!.Value;
        var build = SessionCritterCombat.From(entity, fields).Combat!;
        AreaCharacterSheetView View() => AreaNpcSheet.Build(session, "Virgil", fields, loaded, null, null, null, AreaHoverIndex.TextProfile)!.View;
        void SameAsTheFight(string when)
        {
            var state = session.QueryLife(build.Target).View!.Record.State;
            var fight = session.Levelled(build);
            CollectionAssert.AreEqual(DerivedLines.Select(stat => fight.EffectiveStat(stat, state)).ToArray(), View().Secondary.Select(line => line.Value).ToArray(), when);
            CollectionAssert.AreEqual(AreaStatsPage.StatOrder.Select(stat => fight.EffectiveStat(stat, state)).ToArray(), View().Stats.Select(line => line.Value).ToArray(), when);
        }
        // Strength 9 and the other stats 8 give 4500, 0, -2, 8, 3, 8, the reaction of beauty 8 and 2; the effect adds its changes.
        var bare = AreaNpcSheet.Build(session, "Virgil", plain, AreaAdvancement.Npc("oid:other", plain, Effect)!.Value, null, null, null, AreaHoverIndex.TextProfile)!.View.Secondary.Select(line => line.Value).ToArray();
        CollectionAssert.AreEqual(bare.Zip([700, 3, 4, -2, 2, 5, 6, 1], (value, change) => value + change).ToArray(), View().Secondary.Select(line => line.Value).ToArray());
        Assert.AreEqual(6, View().Secondary[3].Value, "speed 8 - 2");
        SameAsTheFight("the recruit");

        Assert.AreEqual(GameSessionDisposition.Changed, session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.ForNpc(loaded.Loaded with { Sheet = loaded.Loaded.Sheet with { Stats = loaded.Loaded.Sheet.Stats.SetItem((int)CharacterStat.Dexterity, 12) } }), 70).Disposition);
        Assert.AreEqual(10, View().Secondary[3].Value, "the saved sheet's dexterity 12 - 2");
        SameAsTheFight("a saved sheet");

        var target = SessionLifeTarget.Critter(entity, build.Facts, build.Loaded, build.StoredEffects);
        Assert.AreEqual(GameSessionFailure.None, session.AddNpcEffect(session.Version, target, new SessionEffectDefinition(150, [Change(CharacterStat.Speed, 5), Change(CharacterStat.Charisma, -1)]), EffectCause.Spell).Failure);
        Assert.AreEqual((15, 7, AreaSheetMark.Lowered), (View().Secondary[3].Value, View().Stats[7].Value, View().Stats[7].Mark), "the session's list: speed 10 + 5, charisma 8 - 1 in its colour");
        SameAsTheFight("an effect of the session");

        var speed = View().Secondary[3].Value;
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetPoisonLevel(session.Version, target, 250).Disposition);
        Assert.AreEqual(speed - 2, View().Secondary[3].Value, "poison 250 takes 2 from the dexterity the speed reads");
        SameAsTheFight("poisoned");
    }

    /// <summary>ARC-COMBAT-5703 (0x4C5EB0, 0x4C65E0; AC1, AC2): the skills page follows the effects the session adds to and removes from the NPC and the poison of its life state, as the fight does, for a recruit and for a saved sheet.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_skills_page_follows_the_sessions_effects_and_poison_as_the_fight_does(bool saved)
    {
        using var session = Session();
        const string entity = "oid:virgil";
        const int spell = 40, haggle = (int)Skill.Haggle;
        var plain = Npc();
        var basic = new int[12];
        Array.Fill(basic, 1);
        var fields = plain with
        {
            Npc = new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)]),
            Critter = plain.Critter! with { BasicSkills = basic, TechSkills = [1, 1, 1, 1], Effects = [new(300, 1), new(301, 1)] },
        };
        // The stored list: melee + 1 beside the strength and intelligence of effect 300.
        EffectRule? Rules(int number) => number == 301 ? new(301, true, [new(EffectAttributeKind.BasicSkill, (int)Skill.Melee, EffectChangeOperator.Add, 1)]) : Effect(number);
        AreaSpellCasterHost.AttachNpcEffectRules(session, Rules);
        var build = SessionCritterCombat.From(entity, fields).Combat!;
        var target = SessionLifeTarget.Critter(entity, build.Facts, build.Loaded, build.StoredEffects);
        (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers) Loaded() => AreaAdvancement.Npc(session, entity, fields, Rules)!.Value;
        if (saved) Assert.AreEqual(GameSessionDisposition.Changed, session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.ForNpc(Loaded().Loaded), 70).Disposition);
        int[] Levels(string when)
        {
            var page = AreaNpcSheet.Build(session, "Virgil", fields, Loaded(), null, null, null, AreaHoverIndex.TextProfile)!.Skills.Rows.OrderBy(row => row.Skill).Select(row => row.Level).ToArray();
            var state = session.QueryLife(build.Target).View!.Record.State;
            foreach (var skill in Enum.GetValues<CombatSkill>())
                Assert.AreEqual(session.Levelled(build).SkillValues(skill, state).Level, page[(int)SkillRules.Of(skill)], $"{when}: {skill}");
            return page;
        }
        var before = Levels("the stored list");
        Assert.AreEqual((5, 4, 4), (before[(int)Skill.Melee], before[(int)Skill.Throwing], before[haggle]));

        // The spell: throwing, melee and haggle + 2, firearms + 1.
        var rule = new SessionEffectDefinition(spell, [new(EffectAttributeKind.BasicSkill, (int)Skill.Throwing, EffectChangeOperator.Add, 2), new(EffectAttributeKind.BasicSkill, (int)Skill.Melee, EffectChangeOperator.Add, 2),
            new(EffectAttributeKind.BasicSkill, haggle, EffectChangeOperator.Add, 2), new(EffectAttributeKind.TechSkill, 1, EffectChangeOperator.Add, 1)]);
        Assert.AreEqual(GameSessionFailure.None, session.AddNpcEffect(session.Version, target, rule, EffectCause.Spell).Failure);
        var under = Levels("under the spell");
        Assert.AreEqual((7, 6, 6, 5), (under[(int)Skill.Melee], under[(int)Skill.Throwing], under[haggle], under[(int)Skill.Firearms]), "beside the stored change, once");
        Assert.AreEqual(GameSessionFailure.None, session.RemoveNpcEffect(session.Version, target, 301).Failure);
        Assert.AreEqual(6, Levels("the stored effect removed")[(int)Skill.Melee]);
        Assert.AreEqual(GameSessionFailure.None, session.RemoveAllNpcEffects(session.Version, target, spell).Failure);
        var after = Levels("the spell is over");
        Assert.AreEqual((4, 4, 4), (after[(int)Skill.Melee], after[(int)Skill.Throwing], after[haggle]));

        // Poison takes at most 3 from the dexterity 8 the throwing skill is capped by; a stat 24 of the map data does not count over the life record.
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetPoisonLevel(session.Version, target, 500).Disposition);
        Assert.AreEqual(SkillRules.KeyStatCap(5), Levels("poisoned")[(int)Skill.Throwing]);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetPoisonLevel(session.Version, target, 0).Disposition);
        var stats = fields.Critter!.BaseStats.ToArray();
        stats[24] = 500;
        fields = fields with { Critter = fields.Critter with { BaseStats = stats } };
        Assert.AreEqual(0, Loaded().Modifiers.PoisonLevel);
        CollectionAssert.AreEqual(after, Levels("cured"));
    }

    /// <summary>ARC-COMBAT-5647 (0x4B0490, ledger AP4): the getter adds one follower at Persuasion training Expert, and the sheet's Max followers line shows it.</summary>
    [TestMethod]
    public void The_max_followers_line_counts_the_npcs_expert_persuasion()
    {
        using var session = Session();
        var plain = Npc() with { Npc = new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)]) };
        int Line(int storedPersuasion)
        {
            var skills = new int[12];
            skills[11] = storedPersuasion;
            return Build(session, plain with { Critter = plain.Critter! with { BasicSkills = skills } }).View.Secondary[7].Value;
        }
        Assert.AreEqual((2, 2, 3, 3), (Line(4), Line(4 | 1 << 6), Line(4 | 2 << 6), Line(4 | 3 << 6)), "charisma 8 / 4, plus one from Expert on");
    }

    [TestMethod]
    public void The_resistances_of_an_npc_that_wears_nothing_are_the_stored_ones_with_the_constitution_bonus()
    {
        using var session = Session();
        var resist = Build(session, Npc()).View.Resistances;
        CollectionAssert.AreEqual(new[] { "Normal", "Magick", "Fire", "Poison", "Electrical" }, resist.Select(value => value.Label).ToArray(), "the sheet's order");
        CollectionAssert.AreEqual(new[] { 10, 20, 5, 20, 0 }, resist.Select(value => value.Value).ToArray(), "poison has 5 × (8 − 4) from the constitution");
    }

    // An NPC row's NPC record, without which the combat builds no values, and its stored resistances (normal, fire, electrical, poison, magic).
    private static CombatFields Fighter(uint flags, params int[] resistances)
    {
        var fields = Npc(flags) with { Npc = new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)]) };
        return fields with { Object = fields.Object with { Resistances = resistances } };
    }

    private static int[] Lines(GameSessionOwner session, CombatFields fields, params AreaNpcWornItem[] worn) =>
        [.. AreaNpcSheet.Build(session, "Virgil", fields, AreaAdvancement.Npc("oid:virgil", fields, Effect)!.Value, null, worn, null, AreaHoverIndex.TextProfile)!.View.Resistances.Select(value => value.Value)];

    // A body armour of every size; its stored adjustments are 20 normal, 1 fire, 2 electrical, 3 poison, 4 magic, its magic ones 30 each.
    private static AreaNpcWornItem Coat(int complexity, uint itemFlags = 0) => new(EquipmentSlot.Armor, "oid:coat",
        new(CombatFieldOrigin.AreaObject, new CombatObjectFields(7, 8114, 0, 0, 0, 0, 0, 10, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(itemFlags, 1, 1, 0, complexity, 0, (int)EquipmentSlot.Armor, [10000, 10000, 10000, 10000, 10000], 0, 0, CombatItemArt.ItemArtType << 28, 0),
            null, null, new CombatArmorFields(CombatArmorFlags.SizeSmall | CombatArmorFlags.SizeMedium | CombatArmorFlags.SizeLarge, 0, 0, [20, 1, 2, 3, 4], [30, 30, 30, 30, 30], 0, 0, 0), null, null, null), default!);

    /// <summary>0x55B1B0 prints the display form of 0x43D6D0 for whatever critter the sheet shows: the worn armour counts, the magic part of a magickal item only once it is identified.</summary>
    [TestMethod]
    public void The_resistance_lines_count_the_worn_armour_and_hide_the_magic_of_an_unidentified_item()
    {
        using var session = Session();
        var fields = Fighter(0, 10, 5, 0, 0, 20);
        CollectionAssert.AreEqual(new[] { 10, 20, 5, 20, 0 }, Lines(session, fields), "nothing worn: normal, magick, fire, poison, electrical");
        CollectionAssert.AreEqual(new[] { 30, 24, 6, 23, 2 }, Lines(session, fields, Coat(100)), "an unidentified magickal coat gives its stored adjustments alone");
        var known = Lines(session, fields, Coat(100, itemFlags: 0x1));
        for (var i = 0; i < known.Length; i++) Assert.IsTrue(known[i] > Lines(session, fields, Coat(100))[i], $"line {i} of an identified coat has its magic part");
        CollectionAssert.AreEqual(new[] { 60, 54, 36, 53, 32 }, Lines(session, fields, Coat(0)), "a neutral coat shows both parts, identified or not");
    }

    /// <summary>0x43D6D0 cuts to 0..95 everyone but an NPC with one of the critter flags 0x2000800C (0x45F730), whether or not the combat can build it.</summary>
    [TestMethod]
    [DataRow(0x4u)]
    [DataRow(0x8u)]
    [DataRow(0x8000u)]
    [DataRow(0x20000000u)]
    public void The_resistance_lines_of_a_monstrous_npc_are_not_cut(uint flag)
    {
        using var session = Session();
        int[] stored = [-10, 150, 0, 100, 120];
        CollectionAssert.AreEqual(new[] { 0, 95, 95, 95, 0 }, Lines(session, Fighter(0, stored)), "an ordinary NPC: 0 to 95");
        CollectionAssert.AreEqual(new[] { -10, 120, 150, 120, 0 }, Lines(session, Fighter(flag, stored)));
        CollectionAssert.AreEqual(new[] { -10, 120, 150, 120, 0 }, Lines(session, Fighter(flag, stored) with { Npc = null }), "no combat values: the stored lines");
        CollectionAssert.AreEqual(new[] { 10, 124, 151, 123, 2 }, Lines(session, Fighter(flag, stored), Coat(100)), "with a coat");
    }

    /// <summary>ARC-UI-1145 (0x43D6D0, RE2): the lines read the NPC under the effect list the session holds for it, as the combat does: the resistance changes, the Magick line
    /// among them; the poison bonus keeps the sheet's own constitution (its Constitution row). An entity the session knows no mobile NPC for has no list to read.</summary>
    [TestMethod]
    public void The_resistance_lines_follow_the_session_effect_list_of_the_npc()
    {
        using var session = Session();
        // The combat reads an NPC row's NPC record too.
        var fields = Npc() with { Npc = new CombatNpcFields(0, 0, 0, 0, 0, 0, 0, [new(0, 0), new(0, 0), new(0, 0), new(0, 0), new(0, 0)]) };
        var loaded = AreaAdvancement.Npc("oid:virgil", fields, Effect)!.Value;
        List<int> Lines() => [.. AreaNpcSheet.Build(session, "Virgil", fields, loaded, null, null, null, AreaHoverIndex.TextProfile)!.View.Resistances.Select(value => value.Value)];
        CollectionAssert.AreEqual(new[] { 10, 20, 5, 20, 0 }, Lines());
        EffectChange Resist(int attribute, int value) => new(EffectAttributeKind.Resistance, attribute, EffectChangeOperator.Add, value);
        var target = SessionLifeTarget.Critter("oid:virgil", new(), default, [new(300, EffectCause.Spell)]);
        var rule = new SessionEffectDefinition(150, [Resist(0, 30), Resist(3, 10), Resist(4, 25)]);
        Assert.AreEqual(GameSessionFailure.None, session.AddNpcEffect(session.Version, target, rule, EffectCause.Spell).Failure);
        // Normal 10 + 30, magick 20 + 25, fire and electrical as stored, poison 5 x (8 - 4) + 10: the bonus reads the sheet's own constitution (8, as its Constitution row shows).
        CollectionAssert.AreEqual(new[] { 40, 45, 5, 30, 0 }, Lines());
        Assert.AreEqual(GameSessionFailure.None, session.RemoveNpcEffect(session.Version, target, 150).Failure);
        CollectionAssert.AreEqual(new[] { 10, 20, 5, 20, 0 }, Lines(), "the list gone: the stored lines again");
    }

    /// <summary>ARC-MAGIC-1475 (AC1, AC2): the sheet reads the stored fields of the NPC with the entries a TraitIdx spell wrote laid over them: the alignment, experience and
    /// resistance lines (fire 5 becomes 50, the Magick line 20 becomes 60), and the sheet the advancement is built from starts from a written primary stat.</summary>
    [TestMethod]
    public void The_sheet_reads_the_stats_and_resistances_a_spell_wrote_into_the_npc()
    {
        using var session = Session();
        const string entity = "oid:virgil";
        var map = session.QueryActor().Map;
        var fields = Npc();
        var loaded = AreaAdvancement.Npc(entity, fields, Effect)!.Value;
        AreaNpcSheetPages Pages() => AreaNpcSheet.Build(session, "Virgil", fields, loaded, null, null, null, AreaHoverIndex.TextProfile)!;
        Assert.AreEqual((-25, 40), (Pages().View.Alignment, Pages().View.Experience));
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterResistance(session.Version, map, entity, 1, 50).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterResistance(session.Version, map, entity, 4, 60).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterStat(session.Version, map, entity, 19, 300).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterStat(session.Version, map, entity, 18, 90).Disposition);
        var view = Pages().View;
        CollectionAssert.AreEqual(new[] { 10, 60, 50, 20, 0 }, view.Resistances.Select(value => value.Value).ToArray(), "normal, magick, fire, poison, electrical: the written magick 60 and fire 50");
        Assert.AreEqual((30, 90), (view.Alignment, view.Experience), "alignment 300 / 10 and the written experience");
    }

    /// <summary>ARC-MAGIC-1475 (AC1, AC2): the advancement a script reads and a recruit's record is seeded from starts from the written primary stat; the stored one without a session or a write.</summary>
    [TestMethod]
    public void The_advancement_of_an_npc_starts_from_the_stats_a_spell_wrote_and_a_seeded_record_keeps_them()
    {
        using var session = Session();
        const string entity = "oid:virgil";
        var map = session.QueryActor().Map;
        var five = Npc();
        var spellTech = new int[25];
        spellTech[12] = 5; spellTech[16] = -1;
        var fields = five with { Critter = five.Critter! with { SpellTech = spellTech } };
        Assert.AreEqual(8, AreaAdvancement.Npc(session, entity, fields, _ => null)!.Value.Loaded.Sheet.Stats[0], "nothing written: the stored strength");
        Assert.AreEqual(GameSessionDisposition.Changed, session.WriteCritterStat(session.Version, map, entity, 0, 13).Disposition);
        Assert.AreEqual(8, AreaAdvancement.Npc(entity, fields, _ => null)!.Value.Loaded.Sheet.Stats[0], "no session: the stored fields as before");
        var loaded = AreaAdvancement.Npc(session, entity, fields, _ => null)!.Value.Loaded;
        Assert.AreEqual(13, loaded.Sheet.Stats[0], "the written strength");
        // The record a script's mastery write seeds from it keeps the written stat.
        Assert.IsTrue(AreaScriptSpells.GiveMastery(session, loaded, 12));
        Assert.AreEqual(12, session.QueryNpcSpellBook(entity)!.MasteredCollege);
        Assert.AreEqual(13, session.QueryNpcAdvancement(entity)!.Sheet.Stats[0], "the seeded record starts from the written strength");
    }

    [TestMethod]
    public void A_monstrous_npc_shows_neither_race_nor_gender()
    {
        using var session = Session();
        foreach (var flag in new uint[] { 0x4, 0x8, 0x8000, 0x20000000 }) Assert.IsFalse(Build(session, Npc(flags: flag)).View.ShowRaceGender, $"0x{flag:X} (0x45F730)");
        var texts = AreaCharacterSheetArtLayout.Texts(Build(session, Npc(flags: 0x8000)).View, AreaCharacterSheetTexts.Project("t"), (_, text) => text.Length);
        var plain = AreaCharacterSheetArtLayout.Texts(Build(session, Npc()).View, AreaCharacterSheetTexts.Project("t"), (_, text) => text.Length);
        Assert.AreEqual(plain.Count - 2, texts.Count, "the race and the gender lines are left out");
    }

    [TestMethod]
    public void The_pages_are_read_only_views_of_the_npcs_sheet()
    {
        using var session = Session();
        var pages = Build(session, Npc());
        Assert.AreEqual((16, 0, false), (pages.Skills.Rows.Count, pages.Skills.UnspentPoints, pages.Skills.EditorOpen));
        Assert.AreEqual((10, false), (pages.Stats.Rows.Count, pages.Stats.EditorOpen));
        Assert.AreEqual((CharacterStat.Strength, 8, 9), (pages.Stats.Rows[2].Stat!.Value, pages.Stats.Rows[2].Value, pages.Stats.Rows[2].Effective));
        Assert.AreEqual((8, false), (pages.Tech.Rows.Count, pages.Tech.EditorOpen));
        Assert.IsTrue(pages.Tech.Rows.All(row => row.Degree == 0 && row.FloorDegree == row.Degree));
        var spells = pages.Spells(null, 12, AutoLevelRules.DefaultSpellWillpower, false);
        Assert.AreEqual((1, 1, false, false), (spells.Rank, spells.FloorRank, spells.EditorOpen, spells.CanLearn), "a college of the NPC's spell book, no editor");
        Assert.AreEqual(AreaSpellState.Next, spells.Spells[1].State);
    }

    [TestMethod]
    public void The_read_only_spells_page_greys_the_next_spell_and_has_no_buttons()
    {
        using var session = Session();
        var spells = Build(session, Npc()).Spells(null, 12, AutoLevelRules.DefaultSpellWillpower, false);
        Assert.AreEqual(AreaSheetColour.Gold, AreaCharacterSheetSpellsLayout.NameColour(1, 1), "the player's sheet: the next spell is gold");
        Assert.AreEqual(AreaSheetColour.Grey, AreaCharacterSheetSpellsLayout.NameColour(1, 1, readOnly: true), "the NPC's: grey (CHW24)");
        Assert.AreEqual(AreaSheetColour.Grey, AreaCharacterSheetSpellsLayout.LevelColour(1, 1, readOnly: true));
        Assert.AreEqual(AreaSheetColour.White, AreaCharacterSheetSpellsLayout.NameColour(0, 1, readOnly: true), "the known spell stays white");
        var (x, y) = AreaCharacterSheetSpellsLayout.Icon(1);
        static (int, int)? Size(int art) => (32, 32);
        Assert.AreEqual(AreaCharacterSheetSpellsLayout.Part.Plus, AreaCharacterSheetSpellsLayout.HitAt(x + 5, y + 5, spells, Size)!.Value.Part);
        Assert.AreEqual(AreaCharacterSheetSpellsLayout.Part.Row, AreaCharacterSheetSpellsLayout.HitAt(x + 5, y + 5, spells, Size, readOnly: true)!.Value.Part, "no + over the icon");
    }

    /// <summary>ARC-UI-1791 (ledger CHW25, 0x553D10): the NPC's slot icon is the first of the critter flags 0x4, 0x8000, 0x8, 0x20000000 (arts 384, 383, 385, 434), else the race table's by stat 27; no age line.</summary>
    [TestMethod]
    public void The_npcs_slot_icon_follows_the_flag_order_then_the_race_table_and_it_has_no_age()
    {
        using var session = Session();
        var expectedByRace = new[] { 375, 378, 376, 377, 379, 380, 381, 382, 376, 382, 381 };
        for (var race = 0; race < 11; race++)
        {
            var fields = Npc();
            var stats = fields.Critter!.BaseStats.ToArray(); stats[27] = race;
            var shown = Build(session, fields with { Critter = fields.Critter with { BaseStats = stats } }).View;
            Assert.AreEqual(expectedByRace[race], shown.IconArt, "race " + race);
            Assert.IsNull(shown.Age, "an NPC's sheet has no age");
            Assert.IsFalse(shown.LedByHero, "nobody leads this NPC");
        }
        Assert.AreEqual(384, AreaCharacterSheetIcon.NpcArt(0x4 | 0x8000 | 0x8 | 0x20000000, 3));
        Assert.AreEqual(383, AreaCharacterSheetIcon.NpcArt(0x8000 | 0x8 | 0x20000000, 3));
        Assert.AreEqual(385, AreaCharacterSheetIcon.NpcArt(0x8 | 0x20000000, 3));
        Assert.AreEqual(434, AreaCharacterSheetIcon.NpcArt(0x20000000, 3));
        Assert.AreEqual(377, AreaCharacterSheetIcon.NpcArt(0x10, 3), "an unrelated flag keeps the race icon");
        Assert.AreEqual(634, AreaCharacterSheetIcon.NpcArt(0, 11), "race stat 11, which the setter allows, reads the table's twelfth word");
        Assert.IsNull(AreaCharacterSheetIcon.NpcArt(0, 12), "past the table");
        Assert.IsNull(AreaCharacterSheetIcon.NpcArt(0, -1));
        Assert.AreEqual(384, Build(session, Npc(flags: 0x4)).View.IconArt, "a flagged critter shows its flag's icon whatever its race");
    }

    /// <summary>ARC-UI-1791 (ledger CHW25, 0x553D10): an NPC the hero leads, directly or through another leader, shows its stored portrait instead of the icon; an unled NPC with a stored portrait keeps the icon.</summary>
    [TestMethod]
    public void A_led_npc_with_a_stored_portrait_shows_it_instead_of_the_icon()
    {
        using var session = Session();
        const string entity = "oid:virgil";
        var fields = Npc();
        var loaded = AreaAdvancement.Npc(entity, fields, Effect)!.Value;
        AreaNpcSheetPages Pages(int? portrait) => AreaNpcSheet.Build(session, "Virgil", fields, loaded, null, null, null, AreaHoverIndex.TextProfile, portrait)!;
        var unled = Pages(77).View;
        Assert.IsFalse(unled.LedByHero);
        Assert.IsNull(unled.PortraitId, "an unled NPC shows no portrait");
        Assert.AreEqual(375, unled.IconArt);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, entity).Disposition);
        var led = Pages(77).View;
        Assert.IsTrue(led.LedByHero);
        Assert.AreEqual(77, led.PortraitId);
        Assert.IsNull(led.IconArt, "the portrait takes the slot");
        var ledWithout = Pages(null).View;
        Assert.IsTrue(ledWithout.LedByHero);
        Assert.IsNull(ledWithout.PortraitId);
        Assert.AreEqual(375, ledWithout.IconArt, "a led NPC with no portrait shows the icon");
    }
}
