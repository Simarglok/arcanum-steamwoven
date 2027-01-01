using Arcanum.Data.Characters;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>The words of a spell's amounts. The numbers are those of the retail records the tests are named after, for a caster of aptitude 50.</summary>
[TestClass]
public sealed class SpellAmountTextTests
{
    private const int Scaled = SpellDamageFlags.Scaled;

    private static string Text(GameDifficulty difficulty, int period, params (SpellAmountTime Time, bool Heals, int Type, int Min, int Max, int Flags, SpellAmountReach Reach)[] parts)
    {
        var mage = new SpellRunObject("mage", SpellObjectFacts.PcType, 50);
        return string.Join(" | ", SpellAmountText.Lines(new SpellAmountForecast([.. parts.Select(part => SpellAmountRules.Of(new(part.Type, part.Min, part.Max, part.Flags), part.Heals, mage)! with { Time = part.Time, Reach = part.Reach })], period, difficulty), _ => null)
            .Select(line => line.Value.Length > 0 ? $"{line.Name}: {line.Value}" : line.Name));
    }

    [TestMethod]
    public void One_that_harms_at_once_tells_the_amount_now_and_the_most_it_can_become()
    {
        Assert.AreEqual("Damage: 21 (max 40)", Text(GameDifficulty.Normal, 0, (SpellAmountTime.AtOnce, false, 0, 3, 40, Scaled, SpellAmountReach.Target)), "Harm");
        Assert.AreEqual("Fire damage: 30 (max 45)", Text(GameDifficulty.Normal, 0, (SpellAmountTime.AtOnce, false, 3, 15, 45, Scaled, SpellAmountReach.AreaSparingParty)), "Fireflash");
        Assert.AreEqual("Damage: 30 to 50", Text(GameDifficulty.Normal, 0, (SpellAmountTime.AtOnce, false, 0, 30, 50, 0, SpellAmountReach.Target)), "a roll is told as its range");
    }

    [TestMethod]
    public void The_difficulty_is_told_for_hit_points_only()
    {
        Assert.AreEqual("Damage: 21 (max 40) | The easy game adds: a half", Text(GameDifficulty.Easy, 0, (SpellAmountTime.AtOnce, false, 0, 3, 40, Scaled, SpellAmountReach.Target)));
        Assert.AreEqual("Damage: 21 (max 40) | The hard game takes off: a quarter", Text(GameDifficulty.Hard, 0, (SpellAmountTime.AtOnce, false, 0, 3, 40, Scaled, SpellAmountReach.Target)));
        Assert.AreEqual("Poison: 32 (max 50)", Text(GameDifficulty.Easy, 0, (SpellAmountTime.AtOnce, false, 1, 15, 50, Scaled, SpellAmountReach.Target)));
        Assert.AreEqual("Heals: 17 (max 30)", Text(GameDifficulty.Hard, 0, (SpellAmountTime.AtOnce, true, 0, 5, 30, Scaled, SpellAmountReach.Target)), "Minor Healing");
    }

    [TestMethod]
    public void The_upkeep_shares_the_line_when_it_does_the_same()
    {
        Assert.AreEqual("Poison: 32 (max 50), also each 10 s | Fatigue damage: 5 (max 8) | Fatigue damage, each 10 s: 4 (max 8)", Text(GameDifficulty.Normal, 10,
            (SpellAmountTime.AtOnce, false, 1, 15, 50, Scaled, SpellAmountReach.Target), (SpellAmountTime.AtOnce, false, 4, 2, 8, Scaled, SpellAmountReach.Target), (SpellAmountTime.Upkeep, false, 1, 15, 50, Scaled, SpellAmountReach.Target), (SpellAmountTime.Upkeep, false, 4, 1, 8, Scaled, SpellAmountReach.Target)), "Poison Vapours");
        Assert.AreEqual("Heals: 4 (max 7), each 10 s", Text(GameDifficulty.Normal, 10, (SpellAmountTime.Upkeep, true, 0, 1, 7, Scaled, SpellAmountReach.Party)), "Regenerate");
        Assert.AreEqual("Damage: 7 (max 12) | Damage, each 10 s: 1", Text(GameDifficulty.Normal, 10, (SpellAmountTime.AtOnce, false, 0, 3, 12, Scaled, SpellAmountReach.Target),
            (SpellAmountTime.Upkeep, false, 0, 1, 1, Scaled, SpellAmountReach.Target)), "Squall of Ice");
        Assert.AreEqual("Damage: 22 to 26 (max 45)", Text(GameDifficulty.Normal, 0,
            (SpellAmountTime.AtOnce, false, 0, 3, 40, Scaled, SpellAmountReach.Area), (SpellAmountTime.AtOnce, false, 0, 1, 5, 0, SpellAmountReach.Area)), "two components that strike together are one amount");
    }

    [TestMethod]
    public void What_is_no_number_is_told_in_words()
    {
        Assert.AreEqual("Effect: kills the target", Text(GameDifficulty.Easy, 0, (SpellAmountTime.AtOnce, false, 2, 30000, 30000, 0, SpellAmountReach.Target)), "Disintegrate");
        Assert.AreEqual("Effect: kills the target", Text(GameDifficulty.Hard, 0, (SpellAmountTime.AtOnce, false, 0, 0, 0, SpellDamageFlags.Death, SpellAmountReach.Target)));
        Assert.AreEqual("Fatigue damage: knocks out", Text(GameDifficulty.Hard, 0, (SpellAmountTime.AtOnce, false, 4, 0, 0, SpellDamageFlags.Full, SpellAmountReach.Target)));
        Assert.AreEqual("Raises: the dead | Cures poison: all of it | At its end: the target dies", Text(GameDifficulty.Normal, 10, (SpellAmountTime.AtOnce, true, 0, 0, 0, SpellDamageFlags.Full | SpellDamageFlags.Raise | SpellDamageFlags.Reanimate, SpellAmountReach.Target),
            (SpellAmountTime.AtOnce, true, 1, 32000, 32000, 0, SpellAmountReach.Target), (SpellAmountTime.End, false, 0, 0, 0, SpellDamageFlags.Full | SpellDamageFlags.Death, SpellAmountReach.Target)), "Create Undead");
        Assert.AreEqual("Brings back: the dead", Text(GameDifficulty.Normal, 0, (SpellAmountTime.AtOnce, true, 0, 0, 0, SpellDamageFlags.Full | SpellDamageFlags.Raise, SpellAmountReach.Target)), "Resurrect");
        Assert.AreEqual("Heals: all hit points", Text(GameDifficulty.Normal, 0, (SpellAmountTime.AtOnce, true, 0, 0, 0, SpellDamageFlags.Full, SpellAmountReach.Target)));
        Assert.IsEmpty(SpellAmountText.Lines(null, _ => null));
    }

    [TestMethod]
    public void The_hint_tells_harm_or_healing_and_a_kill_in_one_word()
    {
        static string Of(int period, params (SpellAmountTime Time, bool Heals, int Type, int Min, int Max, int Flags)[] parts) => SpellAmountText.Headline(new([.. parts.Select(part =>
            SpellAmountRules.Of(new(part.Type, part.Min, part.Max, part.Flags), part.Heals, new("mage", SpellObjectFacts.PcType, 50))! with { Time = part.Time })], period, GameDifficulty.Easy) { Effects = [Stat(0, EffectChangeOperator.Add, 4)] });
        Assert.AreEqual("Damage: 21 (max 40)", Of(0, (SpellAmountTime.AtOnce, false, 0, 3, 40, Scaled)), "Harm: neither the difficulty nor a second effect");
        Assert.AreEqual("Poison: 32 (max 50)", Of(10, (SpellAmountTime.AtOnce, false, 1, 15, 50, Scaled), (SpellAmountTime.AtOnce, false, 4, 2, 8, Scaled), (SpellAmountTime.Upkeep, false, 1, 15, 50, Scaled)), "Poison Vapours: the cast alone");
        Assert.AreEqual("Heals: 4 (max 7), each 10 s", Of(10, (SpellAmountTime.Upkeep, true, 0, 1, 7, Scaled)), "Regenerate heals only while it is kept up");
        Assert.AreEqual("Kills", Of(0, (SpellAmountTime.AtOnce, false, 2, 30000, 30000, 0)), "Disintegrate");
        Assert.AreEqual("", Of(10, (SpellAmountTime.AtOnce, true, 0, 0, 0, SpellDamageFlags.Full | SpellDamageFlags.Raise), (SpellAmountTime.AtOnce, true, 1, 32000, 32000, 0)), "one that raises has its description");
        Assert.AreEqual("", SpellAmountText.Headline(null));
        Assert.AreEqual("", SpellAmountText.Headline(new([], 10, GameDifficulty.Normal) { Summons = new(1, 2), Effects = [Stat(0, EffectChangeOperator.Add, 4)] }), "a creature is no number");
    }

    [TestMethod]
    public void The_hint_tells_the_effect_that_moves_the_most_values_and_then_the_first_gain()
    {
        static string Of(params SpellEffectPart[] parts) => SpellAmountText.Headline(new([], 10, GameDifficulty.Normal) { Effects = [.. parts] });
        SpellEffectPart[] Shield(int now) => [Stat(10, EffectChangeOperator.Add, 10), .. Enumerable.Range(0, 3).Select(which => Resists(which, EffectChangeOperator.Add, now, 50))];
        Assert.AreEqual("Resistances: +33 (max 50)", Of(Shield(33)), "Shield of Protection");
        Assert.AreEqual("Resistances: +50", Of(Shield(50)), "at the most there is no bracket, and it is the same value");
        Assert.AreEqual("Resistances: 0 (max 50)", Of(Shield(0)));
        Assert.AreEqual("Resists damage: -33 (max -50)", Of(Resists(0, EffectChangeOperator.Add, -33, -50), Stat(0, EffectChangeOperator.Add, -5)), "Weaken");
        Assert.AreEqual("Resists damage: at least 50", Of(Stat(11, EffectChangeOperator.Add, -5), Resists(0, EffectChangeOperator.Minimum, 50, 50), Stat(0, EffectChangeOperator.Add, 10)), "Body of Stone: a gain before the lost speed");
        Assert.AreEqual("Damage bonus: no more than 1", Of(Stat(9, EffectChangeOperator.Maximum, 1)), "Polymorph");
        Assert.AreEqual("Unarmed damage: +2", SpellAmountText.Headline(new([], 10, GameDifficulty.Normal) { Unarmed = (DamageType.Normal, 2) }), "Hardened Hands");
    }

    private static string Effects(params SpellEffectPart[] parts) => Joined(SpellAmountText.Lines(new([], 10, GameDifficulty.Normal) { Effects = [.. parts] }, _ => null));
    private static string Joined(IEnumerable<(string Name, string Value)> lines) => string.Join(" | ", lines.Select(line => $"{line.Name}: {line.Value}"));
    private static SpellEffectPart Resists(int which, EffectChangeOperator by, int now, int most) => new(EffectAttributeKind.Resistance, which, by, now, most);
    private static SpellEffectPart Stat(int which, EffectChangeOperator by, int now) => new(EffectAttributeKind.Stat, which, by, now, now);

    [TestMethod]
    public void An_effect_has_a_line_and_two_resistances_that_move_together_share_one()
    {
        Assert.AreEqual("Armor class: +10 | Resists damage, fire: +33 (max +50) | Resists electricity: +33 (max +50)", Effects(Stat(10, EffectChangeOperator.Add, 10), Resists(0, EffectChangeOperator.Add, 33, 50), Resists(1, EffectChangeOperator.Add, 33, 50), Resists(2, EffectChangeOperator.Add, 33, 50)), "Shield of Protection");
        Assert.AreEqual("Resists damage: -33 (max -50) | Strength: -5", Effects(Resists(0, EffectChangeOperator.Add, -33, -50), Stat(0, EffectChangeOperator.Add, -5)), "Weaken");
        Assert.AreEqual("Resists damage: 0 (max -50)", Effects(Resists(0, EffectChangeOperator.Add, 0, -50)), "for a caster wholly of technology");
        Assert.AreEqual("Speed: +10 | Damage bonus: no more than 0 | Resists damage, poison: at least 95 | Resists fire: +7 | Resists electricity: +5", Effects(Stat(11, EffectChangeOperator.Add, 10), Stat(9, EffectChangeOperator.Maximum, 0),
            Resists(0, EffectChangeOperator.Minimum, 95, 95), Resists(1, EffectChangeOperator.Add, 7, 7), Resists(2, EffectChangeOperator.Add, 5, 5), Resists(3, EffectChangeOperator.Minimum, 95, 95)), "Body of Air");
        Assert.AreEqual("Speed: +100 % | Willpower: -50 %", Effects(Stat(11, EffectChangeOperator.Percent, 100), Stat(6, EffectChangeOperator.Percent, -50)), "Hasten, Drain Will");
        Assert.AreEqual("Spot trap: at least 20", Effects(new SpellEffectPart(EffectAttributeKind.BasicSkill, 7, EffectChangeOperator.Minimum, 20, 20)), "Sense Hidden");
        Assert.AreEqual("Pick locks: +1 | Chemistry: +1 | Hit points: +25", Effects(new(EffectAttributeKind.TechSkill, 2, EffectChangeOperator.Add, 1, 1), new(EffectAttributeKind.TechDiscipline, 1, EffectChangeOperator.Add, 1, 1), new(EffectAttributeKind.Special, 0, EffectChangeOperator.Add, 25, 25)));
    }

    /// <summary>Each attribute an effect table can name has a word.</summary>
    [TestMethod]
    public void No_attribute_is_without_a_word()
    {
        foreach (var (kind, count) in new[] { (EffectAttributeKind.Stat, 28), (EffectAttributeKind.BasicSkill, 12), (EffectAttributeKind.TechSkill, 4), (EffectAttributeKind.Resistance, 5), (EffectAttributeKind.TechDiscipline, 8), (EffectAttributeKind.Special, 10) })
            for (var i = 0; i < count; i++) StringAssert.EndsWith(Effects(new SpellEffectPart(kind, i, EffectChangeOperator.Add, 1, 1)), ": +1");
    }

    [TestMethod]
    public void The_bare_hand_the_speed_of_others_and_the_creatures_have_their_lines()
    {
        SpellAmountForecast nothing = new([], 10, GameDifficulty.Normal);
        string Of(SpellAmountForecast forecast) => Joined(SpellAmountText.Lines(forecast, file => file switch { 1 => "Wolf", 2 => "Bunny", _ => null }));
        Assert.AreEqual("Unarmed damage: +2", Of(nothing with { Unarmed = (DamageType.Normal, 2) }), "Hardened Hands");
        Assert.AreEqual("Unarmed fire damage: +15", Of(nothing with { Unarmed = (DamageType.Fire, 15) }), "Body of Fire");
        Assert.AreEqual("Unarmed fatigue damage: +15", Of(nothing with { Unarmed = (DamageType.Fatigue, 15) }), "Body of Water");
        Assert.AreEqual("Speed: +10 | Speed of all others: -10", Of(nothing with { Effects = [Stat(11, EffectChangeOperator.Add, 10)], OthersSpeed = -10 }), "Tempus Fugit");
        Assert.AreEqual("Brings: Wolf | At best: Bunny", Of(nothing with { Summons = new(1, 2) }), "Succour Beast");
        Assert.AreEqual("Brings: Bunny", Of(nothing with { Summons = new(2, 2) }));
        Assert.AreEqual("", Of(nothing with { Summons = new(3, 1) }), "a creature without a name");
    }

    [TestMethod]
    public void What_it_takes_is_fatigue_or_charges()
    {
        string Of(SpellPrice price, int period, int lasts = 0) => Joined(SpellAmountText.PriceLines(new([], period, GameDifficulty.Normal) { Price = price, Lasts = lasts }));
        Assert.AreEqual("Cost: 5 fatigue | While kept up: 1 in 10 seconds", Of(new(5, 1, false), 10));
        Assert.AreEqual("Cost: 1 charge | While kept up: 1 charge in 20 seconds", Of(new(1, 1, true), 20));
        Assert.AreEqual("While kept up: 2 each second", Of(new(0, 2, false), 1));
        Assert.AreEqual("Cost: 10 fatigue | Lasts: 10 seconds", Of(new(10, 0, false), 0, 10), "Flash");
        Assert.AreEqual("", Of(default, 0), "an item that never runs out");
    }
}
