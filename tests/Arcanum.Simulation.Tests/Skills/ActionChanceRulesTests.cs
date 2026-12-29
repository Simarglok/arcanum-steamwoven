using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Tests.Combat;
using Arcanum.Simulation.Traps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Skills;

// Each answer against the share of successes when the attempt's own rules are played with every value of every roll, one after another.
[TestClass]
public sealed class ActionChanceRulesTests
{
    private sealed record Rolls(int Check, int Critical) : ISkillCheckRolls
    {
        public int D100(SkillCheckRoll roll) => roll == SkillCheckRoll.Check ? Check : Critical;
    }

    private sealed record SpellRolls(int Resistance, int Save) : ISpellRollSource
    {
        public int Roll(SpellRollPurpose purpose, int min, int max) => purpose switch
        {
            SpellRollPurpose.ResistanceD100 when (min, max) == (1, 100) => Resistance,
            SpellRollPurpose.SaveD20 when (min, max) == (1, 20) => Save,
            _ => throw new AssertFailedException($"{purpose} {min}..{max}"),
        };
    }

    private static void AssertShare(double share, ActionChanceWord every, ActionChanceWord none, ActionChance answer, string what)
    {
        if (share is 0 or 1)
        {
            Assert.AreEqual((share == 1 ? every : none, (int?)null), (answer.Word, answer.Percent), $"{what}: a word alone at the end");
            return;
        }
        Assert.AreEqual(ActionChanceWord.Percent, answer.Word, $"{what}: share {share}");
        Assert.AreEqual(Math.Clamp(share * 100, 1, 99), answer.Percent!.Value, 0.5 + 1e-9, what);
    }

    private static SkillCheckRequest Request(Skill skill, int level, SkillTraining training, SkillDifficultyFacts difficulty, int? opponent = null) =>
        new() { Skill = skill, Level = level, Training = training, Effectiveness = new() { OpponentValue = opponent }, Difficulty = difficulty };

    private static IEnumerable<bool> Modes => [CombatAnomalyProfile.Steamwoven.InvocationModifierCountedTwice, CombatAnomalyProfile.Original.InvocationModifierCountedTwice];

    [TestMethod]
    [DataRow(10, 0, 0, 60, DisplayName = "plain: 6 x 10")]
    [DataRow(10, 0, 25, 85, DisplayName = "a bonus of the lockpicks")]
    [DataRow(10, 35, 0, 25, DisplayName = "a penalty of the lock")]
    [DataRow(10, 59, 0, 1, DisplayName = "one roll of a hundred")]
    [DataRow(10, 60, 0, 0, DisplayName = "the end 0")]
    [DataRow(10, 0, 39, 99, DisplayName = "all rolls but one")]
    [DataRow(10, 0, 40, 100, DisplayName = "the end 100")]
    public void A_lock_is_the_share_of_its_one_roll(int level, int lockDifficulty, int bonus, int expected)
    {
        Assert.AreEqual(2, Modes.Distinct().Count(), "the two modes count the modifier differently");
        foreach (var twice in Modes)
        {
            var request = Request(Skill.PickLocks, level, SkillTraining.None, new() { TargetLockable = true, LockDifficulty = lockDifficulty, LockpickBonus = bonus });
            var hits = Enumerable.Range(1, 100).Count(roll => SkillCheckRules.Run(request, new Rolls(roll, 1), twice).Check.Success);
            Assert.AreEqual(expected, hits);
            AssertShare(hits / 100.0, ActionChanceWord.Sure, ActionChanceWord.TooHard, ActionChanceRules.OfCheck(request, twice), $"twice={twice}");
        }
    }

    [TestMethod]
    public void The_invocation_modifier_counts_as_often_as_the_mode_counts_it()
    {
        var request = Request(Skill.PickLocks, 10, SkillTraining.None, new() { TargetLockable = true, Modifier = 10 });
        Assert.AreEqual((50, 40), (ActionChanceRules.OfCheck(request, false).Percent, ActionChanceRules.OfCheck(request, true).Percent));
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(8, 0)]
    [DataRow(20, 0)]
    [DataRow(0, 20)]
    public void A_stake_and_healing_are_the_share_of_their_roll_and_the_stakes_saved_roll_changes_nothing(int level, int opponent)
    {
        foreach (var twice in Modes)
        {
            var stake = Request(Skill.Gambling, level, SkillTraining.None, new(), opponent);
            var hits = Enumerable.Range(1, 100).Count(roll => SkillCheckRules.Run(stake with { GamblingRoll = roll }, new Rolls(50, 1), twice).Check.Success);
            var answer = ActionChanceRules.OfCheck(stake, twice);
            AssertShare(hits / 100.0, ActionChanceWord.Sure, ActionChanceWord.TooHard, answer, "stake");
            foreach (var saved in new[] { 1, 50, 100 }) Assert.AreEqual(answer, ActionChanceRules.OfCheck(stake with { GamblingRoll = saved }, twice), "no hint of the saved roll");

            var heal = Request(Skill.Heal, level, SkillTraining.None, new() { Target = true, TargetCritter = true, HealingItem = true, HealingItemBonus = 10 });
            hits = Enumerable.Range(1, 100).Count(roll => SkillCheckRules.Run(heal, new Rolls(roll, 1), twice).Check.Success);
            AssertShare(hits / 100.0, ActionChanceWord.Sure, ActionChanceWord.TooHard, ActionChanceRules.OfCheck(heal, twice), "heal");
        }
    }

    [TestMethod]
    [DataRow(0, SkillTraining.None, 0)]
    [DataRow(10, SkillTraining.None, 0)]
    [DataRow(10, SkillTraining.Expert, 30)]
    [DataRow(10, SkillTraining.Master, 0)]
    [DataRow(10, SkillTraining.Master, 40)]
    [DataRow(20, SkillTraining.Master, -30)]
    [DataRow(18, SkillTraining.Master, 200)]
    public void A_trap_counts_the_masters_second_roll_and_the_critical_failure_that_denies_it(int level, SkillTraining training, int trap)
    {
        foreach (var twice in Modes)
        {
            var request = Request(Skill.DisarmTraps, level, training, new() { TargetTrap = true, TrapDifficulty = trap });
            long hits = 0;
            for (var roll = 1; roll <= 100; roll++)
                for (var critical = 1; critical <= 100; critical++)
                {
                    var check = SkillCheckRules.Run(request, new Rolls(roll, critical), twice).Check;
                    for (var second = 1; second <= 100; second++)
                        if (TrapRules.DisarmCase(check.Success, check.Critical, training, check.Effectiveness, check.Difficulty, () => second).Success) hits++;
                }
            AssertShare(hits / 1e6, ActionChanceWord.Sure, ActionChanceWord.TooHard, ActionChanceRules.OfDisarm(request, twice), $"{level} {training} {trap}");
        }
        var plain = Request(Skill.DisarmTraps, 10, SkillTraining.Expert, new() { TargetTrap = true, TrapDifficulty = 40 });
        Assert.IsTrue(ActionChanceRules.OfDisarm(plain with { Training = SkillTraining.Master }, false).Percent > ActionChanceRules.OfDisarm(plain, false).Percent, "the second roll shows");
    }

    [TestMethod]
    [DataRow(PickPocketDirection.Steal, 5, SkillTraining.None, 8, 1)]
    [DataRow(PickPocketDirection.Steal, 5, SkillTraining.None, 20, 1)]
    [DataRow(PickPocketDirection.Steal, 5, SkillTraining.None, 0, 6)]
    [DataRow(PickPocketDirection.Plant, 5, SkillTraining.Apprentice, 8, 2)]
    [DataRow(PickPocketDirection.Steal, 18, SkillTraining.Master, 12, 4)]
    [DataRow(PickPocketDirection.Plant, 18, SkillTraining.Master, 12, 4)]
    [DataRow(PickPocketDirection.Steal, 0, SkillTraining.None, 20, 64)]
    public void A_pocket_has_the_chance_to_succeed_and_the_chance_to_be_noticed(PickPocketDirection direction, int level, SkillTraining training, int perception, int size)
    {
        foreach (var twice in Modes)
        {
            var request = Request(Skill.PickPocket, level, training, new() { Target = true, TargetCritter = true, ItemWidth = size, ItemHeight = 1 }, perception);
            long hits = 0, seen = 0;
            for (var roll = 1; roll <= 100; roll++)
                for (var critical = 1; critical <= 100; critical++)
                {
                    var check = SkillCheckRules.Run(request, new Rolls(roll, critical), twice).Check;
                    if (check.Success) hits++;
                    var detection = PickPocketRules.Detection(direction, training, check.Success, check.Critical);
                    for (var die = 1; die <= 20; die++)
                        if (detection == PickPocketDetection.Noticed || detection == PickPocketDetection.PerceptionRoll && die <= perception) seen++;
                }
            var (success, noticed) = ActionChanceRules.OfPocket(request, direction, perception, twice);
            AssertShare(hits / 1e4, ActionChanceWord.Sure, ActionChanceWord.TooHard, success, "success");
            AssertShare(seen / 2e5, ActionChanceWord.Always, ActionChanceWord.Never, noticed, "noticed");
            if (direction == PickPocketDirection.Plant && training == SkillTraining.Master) Assert.AreEqual(ActionChanceWord.Never, noticed.Word, "a master who plants is never noticed");
        }
    }

    [TestMethod]
    public void An_armed_fate_point_answers_with_its_word_and_no_percentage()
    {
        var sure = new ActionChance(ActionChanceWord.SureWithFate);
        Assert.IsNull(sure.Percent);
        var request = Request(Skill.PickPocket, 0, SkillTraining.None, new() { Target = true, TargetCritter = true }, 20) with { FateArmed = true };
        Assert.AreEqual((sure, new ActionChance(ActionChanceWord.Never)), ActionChanceRules.OfPocket(request, PickPocketDirection.Steal, 20, false));
        foreach (var skill in new[] { Skill.PickLocks, Skill.Heal, Skill.Gambling }) Assert.AreEqual(sure, ActionChanceRules.OfCheck(request with { Skill = skill }, false));
        Assert.AreEqual(sure, ActionChanceRules.OfDisarm(request with { Skill = Skill.DisarmTraps }, false));
        var blow = CombatFixtures.Melee();
        Assert.AreEqual(sure, ActionChanceRules.OfStrike(blow with { Attacker = blow.Attacker with { IsPc = true, CriticalHitFateArmed = true } }));
        Assert.AreNotEqual(sure, ActionChanceRules.OfStrike(blow with { Attacker = blow.Attacker with { IsPc = false, CriticalHitFateArmed = true } }), "the fate is the player's only");
    }

    [TestMethod]
    [DataRow(10, 0, null, false)]
    [DataRow(10, 30, null, false)]
    [DataRow(10, 30, HitLocation.Head, false)]
    [DataRow(10, 0, HitLocation.Arm, false)]
    [DataRow(20, 0, null, false)]
    [DataRow(0, 0, HitLocation.Head, false)]
    [DataRow(10, 0, null, true)]
    public void A_blow_is_the_share_of_its_check_with_the_aimed_part(int level, int armour, HitLocation? aim, bool place)
    {
        foreach (var twice in Modes)
        {
            var melee = CombatFixtures.Melee();
            var request = melee with { SkillLevel = level, AimedLocation = aim, NoDefender = place, Target = melee.Target with { ArmorClass = armour } };
            var hits = Enumerable.Range(1, 100).Count(roll => SkillCheckRules.Run(AttackResolver.AttackCheckRequest(request, magicCancelled: false), new Rolls(roll, 1), twice).Check.Success);
            var answer = ActionChanceRules.OfStrike(request)!;
            AssertShare(hits / 100.0, ActionChanceWord.Sure, ActionChanceWord.TooHard, answer, $"{level} {armour} {aim}");
            if (aim is null) Assert.AreEqual(Math.Clamp(AttackChanceRules.Preview(request).Percent, 0, 100), answer.Percent ?? (answer.Word == ActionChanceWord.Sure ? 100 : 0), "the panel's number");
        }
    }

    [TestMethod]
    public void A_blow_at_a_thing_has_no_chance_and_the_panel_still_counts_no_aim()
    {
        var melee = CombatFixtures.Melee();
        foreach (var kind in Enum.GetValues<AttackTargetKind>().Where(kind => kind != AttackTargetKind.Critter)) Assert.IsNull(ActionChanceRules.OfStrike(melee with { TargetKind = kind }));
        var aimed = melee with { AimedLocation = HitLocation.Head };
        Assert.AreEqual(AttackChanceRules.Preview(melee), AttackChanceRules.Preview(aimed));
        Assert.IsTrue(AttackChanceRules.Aimed(aimed).Percent < AttackChanceRules.Preview(aimed).Percent);
    }

    [TestMethod]
    public void A_weapon_whose_magic_may_be_cancelled_is_never_sure_though_the_panel_shows_more()
    {
        var melee = CombatFixtures.Melee();
        var bow = melee with { Skill = CombatSkill.Bow, SkillLevel = 20, Weapon = CombatFixtures.Sword() with { Range = 20, ToHitBonus = 100, MagickTechComplexity = 50 }, Target = melee.Target with { MagickTechAptitude = -40 } };
        Assert.IsTrue(AttackRules.MagickCancelChance(50, bow.Attacker.MagickTechAptitude, -40) > 0);
        Assert.IsTrue(AttackChanceRules.Preview(bow).Percent > 100);
        Assert.AreEqual(new ActionChance(ActionChanceWord.Percent, 99), ActionChanceRules.OfStrike(bow));
    }

    [TestMethod]
    [DataRow(false, 0, SpellResistanceRules.NoSave, 0, 30, 0, 0, DisplayName = "no save: the d100 alone")]
    [DataRow(false, 0, 2, 0, 30, 0, 9, DisplayName = "a save under the resistance")]
    [DataRow(false, 0, 2, 5, 0, 0, 9, DisplayName = "a bonus on the save")]
    [DataRow(false, 0, 2, -5, 80, 0, 9, DisplayName = "a penalty on the save")]
    [DataRow(true, 0, 2, 0, 30, 0, 9, DisplayName = "damage: resisted in part")]
    [DataRow(false, 10, 2, 0, 30, 0, 9, DisplayName = "kept up: resisted in part")]
    [DataRow(false, 0, 2, 0, 40, -50, 9, DisplayName = "a technologist")]
    [DataRow(false, 0, 2, 20, 0, 0, 9, DisplayName = "always")]
    [DataRow(false, 0, SpellResistanceRules.NoSave, 0, 0, 0, 0, DisplayName = "never")]
    public void A_spell_is_resisted_on_the_share_of_both_rolls(bool damaging, int maintained, int stat, int modifier, int resistance, int aptitude, int value)
    {
        var record = new SpellResistRecord(10, false, damaging, true, maintained, stat, modifier);
        var target = new SpellResistTarget(false, SpellTargetKind.Npc, false, resistance, aptitude, value, false);
        var run = new SpellResistRun(true, false, false);
        foreach (var profile in new[] { MagicAnomalyProfile.Steamwoven, MagicAnomalyProfile.Original })
        {
            int resisted = 0, through = 0;
            for (var d100 = 1; d100 <= 100; d100++)
                for (var d20 = 1; d20 <= 20; d20++)
                {
                    var answer = SpellResistanceRules.Resist(record, target, run, new SpellRolls(d100, d20), SpellFateSave.None, profile);
                    if (!answer.Applies) resisted++;
                    else if ((damaging || maintained > 0) && answer.Margin > 0) through++;
                }
            var chance = ActionChanceRules.OfResistance(record, target, run, profile);
            AssertShare((resisted + through) / 2000.0, ActionChanceWord.Always, ActionChanceWord.Never, chance, profile.Name);
            Assert.AreEqual(through > 0, chance.InPart, "the spell still works");
            Assert.AreEqual((damaging || maintained > 0) && resistance + value > 0, chance.InPart);
        }
    }

    [TestMethod]
    public void A_spell_nobody_can_resist_is_never_resisted()
    {
        var record = new SpellResistRecord(10, false, false, true, 0, 2, 20);
        var target = new SpellResistTarget(false, SpellTargetKind.Npc, false, 100, 0, 20, false);
        var never = new ActionChance(ActionChanceWord.Never);
        Assert.AreEqual(never, ActionChanceRules.OfResistance(record, target, new(true, true, false), MagicAnomalyProfile.Steamwoven));
        Assert.AreEqual(never, ActionChanceRules.OfResistance(record with { Technology = true }, target, new(true, false, false), MagicAnomalyProfile.Steamwoven));
    }
}
