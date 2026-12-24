using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-COMBAT-5590 census (DAT_ROOT = the game folder): for the installed companions (<see cref="InstalledCompanions"/>) under the scheme their data names, at levels 10, 25 and 50, what the fight reads now against what it read before
/// (the recruit's stats, points and level; the bought skills were read already): damage bonus, speed, the skill check's difficulty with the weapon of its own it needs most strength for and with the installed weapon that needs most (one tile, a percent each), armour class, maximum hit points and
/// fatigue. Unharmed, no worn items. Prints prototype numbers and script file names, no original text.</summary>
[TestClass]
public sealed class LevelledCombatStatsCensusRealDataTests
{
    private readonly record struct Values(int DamageBonus, int Speed, int HitChance, int HeavyHitChance, int ArmorClass, int HitPoints, int Fatigue)
    {
        internal Values Minus(Values o) => new(DamageBonus - o.DamageBonus, Speed - o.Speed, HitChance - o.HitChance, HeavyHitChance - o.HeavyHitChance, ArmorClass - o.ArmorClass, HitPoints - o.HitPoints, Fatigue - o.Fatigue);
        internal Values Plus(Values o) => new(DamageBonus + o.DamageBonus, Speed + o.Speed, HitChance + o.HitChance, HeavyHitChance + o.HeavyHitChance, ArmorClass + o.ArmorClass, HitPoints + o.HitPoints, Fatigue + o.Fatigue);
        public override string ToString() => $"damage{DamageBonus:+0;-0;+0} speed{Speed:+0;-0;+0} hit{HitChance:+0;-0;+0} heavy{HeavyHitChance:+0;-0;+0} ac{ArmorClass:+0;-0;+0} hp{HitPoints:+0;-0;+0} fatigue{Fatigue:+0;-0;+0}";
    }

    [TestMethod, TestCategory("RealData")]
    public void What_the_bought_stats_points_and_levels_move_in_the_fight_is_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var installed = InstalledCompanions.Read(root);
        using var session = InstalledCompanions.Session(root, installed.Hero);
        var totals = new SortedDictionary<int, (int Companions, int Damage, int Speed, int Hit, int Life, Values Sum)>();
        var changed = new List<(string Who, int Level, Values By)>();
        var heavy = installed.Weapons.OrderByDescending(w => w.Value.Item.Weapon?.MinimumStrength ?? 0).ThenBy(w => w.Key).First().Value.Item;
        foreach (var (who, recruited, _, input, own) in installed.All)
        {
            if (recruited is not { } build) continue;
            var weapon = own.Select(number => installed.Weapons[number].Item).OrderByDescending(item => item.Weapon?.MinimumStrength ?? 0).FirstOrDefault();
            Values Read(SessionCritterCombat npc, LifeStatus life)
            {
                var combatant = npc.Combatant(life, LifeState.Unharmed, session.Rules.Combat);
                int Chance(EquipmentItem? item) => item?.Weapon is not { } held ? 0 : -SkillCheckRules.Difficulty(SkillRules.Of(held.Skill), SkillTraining.None, 100, new()
                {
                    Weapon = true, WeaponMinimumStrength = held.MinimumStrength, SourceStrength = combatant.Strength, SourcePerception = combatant.Perception, Distance = 1, Range = Math.Max(1, held.Range),
                }).Total;
                return new(combatant.DamageBonus, npc.EffectiveStat(CharacterStat.Speed, LifeState.Unharmed), Chance(weapon), Chance(heavy), combatant.ArmorClass, life.MaxHitPoints, life.MaxFatigue);
            }
            var recruit = Read(session.WithNpcEffects(build), session.QueryLife(build.Target).View!.Status);
            foreach (var target in new[] { 10, 25, 50 })
            {
                if (input.Loaded.Sheet.Level >= target) continue;
                for (var level = session.QueryNpcAdvancement(input.Loaded).Sheet.Level; level < target; level++)
                    if (session.LevelFollower(session.Version, input.Loaded, input.Modifiers, new(level, level + 1)).Disposition != GameSessionDisposition.Changed) break;
                var record = session.QueryNpcAdvancement(input.Loaded);
                Assert.AreEqual(target, record.Sheet.Level, who);
                var levelled = session.Levelled(build);
                var life = session.QueryLife(build.Target).View!.Status;
                // The fight and the character sheet read one set of primary stats (the sheet's derived lines miss stored changes of a derived stat, as encumbrance's of the speed).
                for (var stat = CharacterStat.Strength; stat <= CharacterStat.Charisma; stat++)
                    Assert.AreEqual(AutoLevelRules.EffectiveStat(record.Sheet, input.Modifiers, stat), levelled.EffectiveStat(stat, LifeState.Unharmed), $"{who} {target} {stat}");
                Assert.AreEqual((life.MaxHitPoints, life.MaxFatigue), (session.QueryLife(levelled.Target).View!.Status.MaxHitPoints, session.QueryLife(levelled.Target).View!.Status.MaxFatigue), who);
                var by = Read(levelled, life).Minus(recruit);
                changed.Add((who, target, by));
                var t = totals.GetValueOrDefault(target);
                totals[target] = (t.Companions + 1, t.Damage + (by.DamageBonus != 0 ? 1 : 0), t.Speed + (by.Speed != 0 ? 1 : 0), t.Hit + (by.HitChance != 0 ? 1 : 0), t.Life + (by.HitPoints != 0 || by.Fatigue != 0 ? 1 : 0), t.Sum.Plus(by));
            }
        }
        foreach (var (who, level, by) in changed.OrderBy(c => c.Level).ThenByDescending(c => Math.Abs(c.By.DamageBonus) + Math.Abs(c.By.Speed) + Math.Abs(c.By.HitChance) + Math.Abs(c.By.HitPoints) + Math.Abs(c.By.Fatigue)))
            Console.WriteLine($"ARC-COMBAT-5590 level={level} {who} {by}");
        foreach (var (level, t) in totals) Console.WriteLine($"ARC-COMBAT-5590 total level={level} companions={t.Companions} damage={t.Damage} speed={t.Speed} hit={t.Hit} life={t.Life} sum {t.Sum}");
        Assert.IsTrue(changed.TrueForAll(c => c.By is { HitPoints: >= 0, Fatigue: >= 0 }), "a level lowers no maximum");
    }

    private readonly record struct Shown(int Damage, int Armour, int Dodge, int Level, int Aptitude, int Intelligence, int Constitution, int Willpower)
    {
        public override string ToString() => $"doll {Damage}/{Armour} dodge {Dodge} level {Level} aptitude {Aptitude} int {Intelligence} con {Constitution} will {Willpower}";
    }

    /// <summary>Opt-in ARC-COMBAT-5591 census: what the loot window's doll shows (damage and armour rating, wielding the weapon of its own that needs most strength, else bare hands) and what a spell meets in the target (dodge, level, aptitude, the save's stats), the recruit's and the saved sheet's at levels 10, 25 and 50.</summary>
    [TestMethod, TestCategory("RealData")]
    public void What_the_doll_shows_and_a_spell_meets_of_a_levelled_companion_is_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var installed = InstalledCompanions.Read(root);
        using var session = InstalledCompanions.Session(root, installed.Hero);
        var totals = new SortedDictionary<int, (int Companions, int Damage, int Armour, int Dodge, int LostDamage)>();
        var dumb = 0;
        foreach (var (who, recruited, fields, input, own) in installed.All)
        {
            if (recruited is null || fields is null) continue;
            var weapon = own.OrderByDescending(number => installed.Weapons[number].Item.Weapon?.MinimumStrength ?? 0).ThenBy(number => number).FirstOrDefault();
            var build = SessionCritterCombat.FromWorn(who, fields, weapon == 0 ? [] : [KeyValuePair.Create(EquipmentSlot.Weapon, installed.WeaponFields[weapon])]).Combat!;
            Shown Read(SessionCritterCombat npc)
            {
                var life = session.QueryLife(build.Target).View!.Status;
                var doll = npc.DollValues(life, LifeState.Unharmed, session.Rules.Combat, fields.Object.Resistances is { Count: > 4 } stored ? stored[4] : 0, _ => true);
                var target = npc.Combatant(life, LifeState.Unharmed, session.Rules.Combat);
                int Stat(CharacterStat stat) => npc.EffectiveStat(stat, LifeState.Unharmed);
                return new(doll.Damage, doll.Armour, target.DodgeLevel, target.Level, Stat(CharacterStat.MagickTechAptitude), Stat(CharacterStat.Intelligence), Stat(CharacterStat.Constitution), Stat(CharacterStat.Willpower));
            }
            var recruit = Read(session.WithNpcEffects(build));
            Console.WriteLine($"ARC-COMBAT-5591 recruit {who} weapon={weapon} {recruit}");
            foreach (var target in new[] { 10, 25, 50 })
            {
                if (input.Loaded.Sheet.Level >= target) continue;
                for (var level = session.QueryNpcAdvancement(input.Loaded).Sheet.Level; level < target; level++)
                    if (session.LevelFollower(session.Version, input.Loaded, input.Modifiers, new(level, level + 1)).Disposition != GameSessionDisposition.Changed) break;
                var now = Read(session.Levelled(build));
                Assert.AreEqual(target, now.Level, who);
                Console.WriteLine($"ARC-COMBAT-5591 level={target} {who} {now}");
                var t = totals.GetValueOrDefault(target);
                totals[target] = (t.Companions + 1, t.Damage + (now.Damage != recruit.Damage ? 1 : 0), t.Armour + (now.Armour != recruit.Armour ? 1 : 0), t.Dodge + (now.Dodge != recruit.Dodge ? 1 : 0), t.LostDamage + (now.Damage < recruit.Damage ? 1 : 0));
                if (target == 50 && recruit.Intelligence <= 4 && now.Intelligence > 4) dumb++;
            }
        }
        foreach (var (level, t) in totals) Console.WriteLine($"ARC-COMBAT-5591 total level={level} companions={t.Companions} damage={t.Damage} armour={t.Armour} dodge={t.Dodge} lower-damage={t.LostDamage}");
        Console.WriteLine($"ARC-COMBAT-5591 companions whose intelligence leaves the dumb speech range (4) by level 50: {dumb}");
        Assert.IsTrue(totals.Values.All(t => t.LostDamage == 0), "a level lowers no damage rating");
    }
}
