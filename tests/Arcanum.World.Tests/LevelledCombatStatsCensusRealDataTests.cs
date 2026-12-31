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

    /// <summary>ARC-COMBAT-5721 (0x4AD950, 0x4ADB50): the companions whose AI row can refuse or warn a hero for its alignment, and the stored alignments of the hero at which the worn helmet 8224 changes the
    /// answer of the follow check. Its wield adds effect 216 (alignment -50) up to four times, by the wearer's power ratio (ledger IV115). Numbers only.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(1, 24)]
    [DataRow(2, 24)]
    [DataRow(4, 24)]
    public void The_companions_the_helmets_alignment_moves_are_listed(int entries, int moved)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var installed = InstalledCompanions.Read(root);
        using var stack = Arcanum.Data.Content.ContentStack.Open(Arcanum.Data.Content.ContentMountPlan.Discover(root).Plan!).Stack!;
        var table = Arcanum.Data.Characters.AiParameterTable.Open(stack).Table!;
        var helmet = installed.Hero.Effects!(216)!.Changes.Single(change => change.Attribute == GameSessionOwner.ScriptStatAlignment).Value;
        Assert.AreEqual(-50, helmet);
        helmet *= entries;
        var lines = new List<string>();
        foreach (var companion in installed.All)
        {
            if (companion.Fields is not { Critter: { } critter, Npc: { } npc } || table.Lookup(npc.AiData).Row is not { } row) continue;
            var own = critter.BaseStats[GameSessionOwner.ScriptStatAlignment];
            bool Refuses(int hero) => own < hero ? row.FollowAlignmentAbove < hero - own : row.FollowAlignmentBelow < own - hero;
            var refused = Enumerable.Range(-1000, 2001).Where(hero => !Refuses(hero) && Refuses(Math.Max(-1000, hero + helmet))).ToArray();
            var admitted = Enumerable.Range(-1000, 2001).Where(hero => Refuses(hero) && !Refuses(Math.Max(-1000, hero + helmet))).ToArray();
            if (refused.Length + admitted.Length == 0) continue;
            static string Range(int[] of) => of.Length == 0 ? "-" : $"{of[0]}..{of[^1]}";
            lines.Add($"{companion.Who} own={own} refused={Range(refused)} admitted={Range(admitted)}");
        }
        foreach (var line in lines) Console.WriteLine($"ARC-COMBAT-5721 entries={entries} {line}");
        Console.WriteLine($"ARC-COMBAT-5721 entries={entries} companions={installed.All.Count} moved={lines.Count}");
        Assert.AreEqual((38, moved), (installed.All.Count, lines.Count));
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
                // The fight and the character sheet read one set of primary stats (the sheet's derived lines: the ARC-COMBAT-5647 census below).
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

    /// <summary>Opt-in ARC-COMBAT-5647 census: every line of the installed companions' character sheets that differs from what the sheet showed before (its own stats under the stored effects, whose changes of derived stats it dropped), as recruited and at levels 10, 25 and 50; the stat lines are the fight's values.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_sheet_lines_that_the_stored_changes_of_derived_stats_move_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var installed = InstalledCompanions.Read(root);
        using var session = InstalledCompanions.Session(root, installed.Hero);
        var derived = new[]
        {
            CharacterStat.CarryWeight, CharacterStat.DamageBonus, CharacterStat.AcAdjustment, CharacterStat.Speed, CharacterStat.HealRate,
            CharacterStat.PoisonRecovery, CharacterStat.ReactionModifier, CharacterStat.MaxFollowers,
        };
        var totals = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var sheets = 0;
        foreach (var (who, recruited, fields, input, _) in installed.All)
        {
            if (recruited is not { } build || fields is null) continue;
            foreach (var target in new[] { 0, 10, 25, 50 })
            {
                if (target > 0 && input.Loaded.Sheet.Level >= target) continue;
                for (var level = session.QueryNpcAdvancement(input.Loaded).Sheet.Level; level < target; level++)
                    if (session.LevelFollower(session.Version, input.Loaded, input.Modifiers, new(level, level + 1)).Disposition != GameSessionDisposition.Changed) break;
                var sheet = session.QueryNpcAdvancement(input.Loaded).Sheet;
                var view = AreaNpcSheet.Build(session, who, fields, input, null, null, null, AreaHoverIndex.TextProfile)!.View;
                var fight = session.Levelled(build);
                var state = session.QueryLife(build.Target).View!.Record.State;
                sheets++;
                void Line(string label, int before, int now)
                {
                    if (before == now) return;
                    var key = $"{(target == 0 ? "recruit" : "level " + target)} {label}";
                    totals[key] = totals.GetValueOrDefault(key) + 1;
                    Console.WriteLine($"ARC-COMBAT-5647 {(target == 0 ? "recruit" : "level=" + target)} {who} {label} {before} -> {now}");
                }
                for (var i = 0; i < derived.Length; i++)
                {
                    // Max followers has the getter's Persuasion bonus over the plain stat (ledger AP4).
                    if (derived[i] != CharacterStat.MaxFollowers) Assert.AreEqual(fight.EffectiveStat(derived[i], state), view.Secondary[i].Value, $"{who} {target} {derived[i]}");
                    Line(derived[i].ToString(), AutoLevelRules.DerivedStat(sheet, input.Modifiers, derived[i]), view.Secondary[i].Value);
                }
                for (var i = 0; i < AreaStatsPage.StatOrder.Count; i++) Line(AreaStatsPage.StatOrder[i].ToString(), AutoLevelRules.EffectiveStat(sheet, input.Modifiers, AreaStatsPage.StatOrder[i]), view.Stats[i].Value);
                Line("Aptitude", AutoLevelRules.DerivedStat(sheet, input.Modifiers, CharacterStat.MagickTechAptitude), view.MagickAptitude - view.TechAptitude);
            }
        }
        foreach (var (key, count) in totals) Console.WriteLine($"ARC-COMBAT-5647 total {key} sheets={count}");
        Assert.IsTrue(sheets > 0, "the installed companions give sheets");
    }

    /// <summary>Opt-in ARC-COMBAT-5703 census: the skill levels of the installed companions under one entry of each effect an installed spell adds, or under poison 250: before (the stored list) and now (the session's), as recruited and at level 25;
    /// and what their schemes buy in the step to level 11 taken under it, against the same step without it, then at level 25. Effect and prototype numbers only.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_skills_the_sessions_effects_move_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var installed = InstalledCompanions.Read(root);
        var records = AreaSpellCasting.Records(AreaSpellsPage.LoadData(Path.Combine(root, "modules", "Arcanum.dat"), Arcanum.Data.Fixes.DataFixProfile.Steamwoven).Data!);
        var spells = records.SelectMany((record, number) => record.Data.Components.Select(c => c.Data).OfType<Arcanum.Data.Magic.EffectData>().Where(e => e.Add).Select(e => (Effect: e.Effect, Spell: number)))
            .Distinct().ToLookup(e => e.Effect, e => e.Spell);
        var rules = spells.Select(group => installed.Hero.Effects!(group.Key)).OfType<Arcanum.Data.Characters.EffectRule>().Select(SessionEffectDefinition.FromRule)
            .Where(rule => SessionEffectDefinition.Modifiers([rule], 0) is var m && (m.Stats.Length > 0 || m.BasicSkills.Length > 0 || m.TechSkills.Length > 0 || m.MaxHitPoints.Length > 0 || m.MaxFatigue.Length > 0)).OrderBy(rule => rule.Number).ToArray();
        var cases = rules.Select(rule => (Name: $"effect {rule.Number} (spells {string.Join(',', spells[rule.Number])})", Rule: (SessionEffectDefinition?)rule)).Append(("poison 250", null)).ToArray();
        foreach (var (name, rule) in cases)
        {
            int companions = 0, moved = 0, bought = 0, later = 0;
            var lines = new List<string>();
            using var session = InstalledCompanions.Session(root, installed.Hero);
            foreach (var (who, recruited, fields, input, _) in installed.All)
            {
                if (recruited is null || fields is null) continue;
                var entity = $"oid:census:{companions++}";
                (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers) Now(string id) => AreaAdvancement.Npc(session, id, fields, installed.Hero.Effects!)!.Value;
                void Put(string id, bool on)
                {
                    var target = SessionCritterCombat.From(id, fields).Combat!.Target;
                    var failure = rule is null ? session.SetPoisonLevel(session.Version, target, on ? 250 : 0).Failure
                        : on ? session.AddNpcEffect(session.Version, target, rule, EffectCause.Spell).Failure : session.RemoveNpcEffect(session.Version, target, rule.Number).Failure;
                    Assert.AreEqual(GameSessionFailure.None, failure, $"{who} {name}");
                }
                void To(string id, int target)
                {
                    for (var level = session.QueryNpcAdvancement(Now(id).Loaded).Sheet.Level; level < target; level++)
                    {
                        var (loaded, modifiers) = Now(id);
                        Assert.AreEqual(GameSessionDisposition.Changed, session.LevelFollower(session.Version, loaded, modifiers, new(level, level + 1)).Disposition);
                    }
                }
                string? Moved(int level)
                {
                    var before = session.QueryNpcSkills(Now(entity).Loaded, Now(entity).Modifiers);
                    Put(entity, true);
                    var (loaded, modifiers) = Now(entity);
                    var after = session.QueryNpcSkills(loaded, modifiers);
                    var build = SessionCritterCombat.From(entity, fields).Combat!;
                    var state = session.QueryLife(build.Target).View!.Record.State;
                    foreach (var skill in Enum.GetValues<CombatSkill>()) Assert.AreEqual(session.Levelled(build).SkillValues(skill, state).Level, after[SkillRules.Of(skill)].Level, $"{who} {name} {skill}");
                    Put(entity, false);
                    var changes = Enum.GetValues<Skill>().Where(skill => before[skill].Level != after[skill].Level).Select(skill => $"{skill} {before[skill].Level}->{after[skill].Level}").ToArray();
                    return changes.Length == 0 ? null : $"level={level} {string.Join(' ', changes)}";
                }
                var recruit = Moved(input.Loaded.Sheet.Level);
                var (with, without) = (entity + ":with", entity + ":without");
                if (input.Loaded.Sheet.Level <= 10)
                {
                    To(with, 10); To(without, 10);
                    Put(with, true); To(with, 11); Put(with, false); To(without, 11);
                    AdvancementSheet Sheet(string id) => session.QueryNpcAdvancement(Now(id).Loaded).Sheet;
                    static string Key(AdvancementSheet s) => $"st[{string.Join(',', s.Stats)}] basic[{string.Join(',', s.BasicSkills.Select(v => v & 63))}] tech[{string.Join(',', s.TechSkills.Select(v => v & 63))}] col[{string.Join(',', s.Colleges)}] deg[{string.Join(',', s.TechDegrees)}] hp{s.HitPointPoints} ft{s.FatiguePoints} left{s.UnspentPoints}";
                    var (a, b) = (Key(Sheet(without)), Key(Sheet(with)));
                    if (a != b) { bought++; lines.Add($"step 11 {who} without {a} with {b}"); }
                    To(with, 25); To(without, 25);
                    (a, b) = (Key(Sheet(without)), Key(Sheet(with)));
                    if (a != b) { later++; lines.Add($"at 25 {who} without {a} with {b}"); }
                }
                if (input.Loaded.Sheet.Level < 25) To(entity, 25);
                var levelled = Moved(25);
                if (recruit is null && levelled is null) continue;
                moved++;
                lines.Add($"skills {who} {recruit} | {levelled}");
            }
            Console.WriteLine($"ARC-COMBAT-5703 total {name}: companions={companions} skills-moved={moved} step-buys-otherwise={bought} still-at-25={later}");
            foreach (var line in lines) Console.WriteLine($"ARC-COMBAT-5703 {name} {line}");
        }
        // The purchases read the unspent points (stat 21) and the level (stat 17) through the effective getter too: it matters only if an installed effect changes them.
        Assert.IsFalse(Enumerable.Range(0, 400).Select(number => installed.Hero.Effects!(number)).OfType<Arcanum.Data.Characters.EffectRule>()
            .Any(rule => rule.Changes.Any(c => c.Kind == Arcanum.Data.Characters.EffectAttributeKind.Stat && c.Attribute is 17 or 21)), "no installed effect changes the level or the unspent points");
        Assert.IsTrue(rules.Length > 0, "the installed spells add effects");
    }

    /// <summary>Opt-in ARC-COMBAT-5649 census: the installed companions' entries of effect 158 (encumbrance) and speed, level by level up to 50 under their own schemes: with the items they are placed with, and loaded by the hero to half of the
    /// recruit's carry weight (level 3, with the three entries the original's insertion gives); the numbers of the PR and the docs.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(false)]
    [DataRow(true)]
    public void The_encumbrance_a_levelled_companion_loses_is_counted(bool loaded)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var installed = InstalledCompanions.Read(root);
        using var session = InstalledCompanions.Session(root, installed.Hero);
        var map = session.QueryActor().Map;
        var known = installed.All.Where(companion => companion.Fields is not null).Select((companion, index) =>
        {
            var entity = $"oid:companion:{index}";
            var build = SessionCritterCombat.From(entity, companion.Fields!).Combat!;
            var half = session.Levelled(build).EffectiveStat(CharacterStat.CarryWeight, LifeState.Unharmed) / 2;
            IReadOnlyList<SessionSeedItem> load = loaded ? [new($"oid:pack:{index}", new(new(SessionItemType.Generic, 0, 0, 0), half, 0, 0, null, []), null)] : companion.Load;
            return (companion.Who, Fields: companion.Fields!, Load: load, Entity: entity, Build: build);
        }).ToArray();
        Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(map, new(
            [.. known.Select(c => new SessionSeedHolder(c.Entity, SessionHolderKind.Npc, false, false, [], [.. c.Load.Select(item => item.Entity)]))], [.. known.SelectMany(c => c.Load)])).Failure);
        var kind = loaded ? "loaded" : "placed";
        int stored = 0, changed = 0, points = 0;
        foreach (var (who, fields, _, entity, build) in known)
        {
            var input = AreaAdvancement.Npc(entity, fields, installed.Hero.Effects!)!.Value;
            var wield = new SessionNpcWieldScripts(new AreaAiShotTests.PickupScripts(), build.Target, fields.Critter!.BaseStats);
            if (session.QueryNpcEffects(build.Target)!.Count(158) > 0) stored++;
            (int Entries, int Speed, int Strength, SessionNpcCarry Carry) Read()
            {
                var strength = session.QueryNpcAdvancement(input.Loaded).Sheet.Stats[0];
                return (session.QueryNpcEffects(build.Target)!.Count(158), session.Levelled(build).EffectiveStat(CharacterStat.Speed, LifeState.Unharmed), strength,
                    session.QueryNpcCarry(map, build.Target, session.NpcStatsOverSheet(entity, fields.Critter.BaseStats), strength)!);
            }
            var last = Read();
            if (loaded)
            {
                Assert.AreEqual(3, last.Carry.Level, who);
                Assert.AreNotEqual(GameSessionDisposition.Rejected, session.RecalculateNpcEncumbrance(build.Target, map, session.EncumbranceRule()!, 3).Disposition, who);
                last = Read();
            }
            Console.WriteLine($"ARC-COMBAT-5649 {kind} recruit {who} level={input.Loaded.Sheet.Level} st={last.Strength} load={last.Carry.Weight}/{last.Carry.CarryWeight} encumbrance={last.Carry.Level} entries={last.Entries} speed={last.Speed}");
            var any = false;
            for (var level = input.Loaded.Sheet.Level; level < 50; level++)
            {
                var up = session.LevelFollower(session.Version, input.Loaded, input.Modifiers, new(level, level + 1), wield);
                if (up.Disposition != GameSessionDisposition.Changed) break;
                Assert.AreEqual(GameSessionFailure.None, up.EncumbranceFailure, who);
                points += up.Scheme!.Writes.Count(write => write.StrengthBefore is not null);
                var now = Read();
                Assert.AreEqual(now.Carry.Level == last.Carry.Level ? last.Entries : Arcanum.Simulation.Items.CarryRules.EffectEntries(now.Carry.Level), now.Entries, $"{who} {level + 1}");
                if (now.Entries != last.Entries)
                {
                    any = true;
                    Console.WriteLine($"ARC-COMBAT-5649 {kind} level={level + 1} {who} st {last.Strength} -> {now.Strength} load {now.Carry.Weight}/{now.Carry.CarryWeight} entries {last.Entries} -> {now.Entries} speed {last.Speed} -> {now.Speed}");
                }
                last = now;
            }
            if (any) changed++;
        }
        Console.WriteLine($"ARC-COMBAT-5649 {kind} total companions={known.Length} stored-entries={stored} changed={changed} strength-points={points}");
        // Placed: two companions store one entry each at level 0, and the original keeps it too, since their level does not change.
        Assert.AreEqual((2, true, loaded), (stored, points > 0, changed > 0));
    }

    /// <summary>Opt-in ARC-COMBAT-5707 census: the installed companions as recruited, with the items they are placed with, picking up weights of a fiftieth of their carry weight one by one: the load at which each encumbrance level begins and the speed it leaves.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_load_that_slows_a_companion_is_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var installed = InstalledCompanions.Read(root);
        using var measure = InstalledCompanions.Session(root, installed.Hero);
        const int Weights = 50;
        var known = installed.All.Where(companion => companion.Fields is not null).Select((companion, index) =>
        {
            var entity = $"oid:companion:{index}";
            var build = SessionCritterCombat.From(entity, companion.Fields!).Combat!;
            var carry = measure.Levelled(build).EffectiveStat(CharacterStat.CarryWeight, LifeState.Unharmed);
            var ground = Enumerable.Range(0, Weights).Select(n => new SessionSeedItem($"oid:weight:{index}:{n}", new(new(SessionItemType.Generic, 0, 0, 0), carry / Weights, 0, 0, null, []), new(100, 200))).ToArray();
            return (companion.Who, Fields: companion.Fields!, companion.Load, Ground: ground, Entity: entity, Build: build);
        }).ToArray();
        var facts = known.ToDictionary(c => c.Entity, c => new SessionNpcLoadFacts(c.Build.Target, c.Fields.Critter!.BaseStats));
        var asked = 0;
        var picks = 0;
        // A seed holds 2048 items, so the companions come a few to a session.
        foreach (var part in known.Chunk(20))
        {
            using var session = InstalledCompanions.Session(root, installed.Hero);
            var map = session.QueryActor().Map;
            session.NpcLoadFacts = npc => { asked++; return facts.GetValueOrDefault(npc); };
            Assert.AreEqual(GameSessionFailure.None, session.AttachMapInventory(map, new([.. part.Select(c => new SessionSeedHolder(c.Entity, SessionHolderKind.Npc, false, false, [], [.. c.Load.Select(item => item.Entity)]))],
                [.. part.SelectMany(c => c.Load.Concat(c.Ground))])).Failure);
            foreach (var (who, fields, _, ground, entity, build) in part)
            {
                SessionNpcCarry Carry() => session.QueryNpcCarry(map, build.Target, fields.Critter!.BaseStats, fields.Critter.BaseStats[0])!;
                int Entries() => session.QueryNpcEffects(build.Target)!.Count(158);
                int Speed() => session.Levelled(build).EffectiveStat(CharacterStat.Speed, LifeState.Unharmed);
                var last = Carry();
                var steps = new List<string> { $"level {last.Level} at {last.Weight} speed {Speed()}" };
                foreach (var weight in ground)
                {
                    Assert.AreEqual(GameSessionFailure.None, session.PickUpItemByNpc(session.Version, entity, weight.Entity, _ => SessionInsertVerdict.Accepted).Failure, who);
                    picks++;
                    var now = Carry();
                    if (now.Level == last.Level) continue;
                    Assert.AreEqual(Arcanum.Simulation.Items.CarryRules.EffectEntries(now.Level), Entries(), who);
                    steps.Add($"level {now.Level} from {Arcanum.Simulation.Items.CarryRules.Threshold(now.Level - 1, now.CarryWeight)} speed {Speed()}");
                    last = now;
                }
                Assert.AreEqual(6, last.Level, who);
                Console.WriteLine($"ARC-COMBAT-5707 {who} carries {last.CarryWeight}: {string.Join("; ", steps)}");
            }
        }
        Console.WriteLine($"ARC-COMBAT-5707 companions={known.Length} pickups={picks} host-reads={asked}");
        Assert.AreEqual(picks, asked, "one read of the host a pickup");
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
