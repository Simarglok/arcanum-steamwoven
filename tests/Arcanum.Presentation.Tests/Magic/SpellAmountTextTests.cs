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
        return string.Join(" | ", SpellAmountText.Lines(new([.. parts.Select(part => SpellAmountRules.Of(new(part.Type, part.Min, part.Max, part.Flags), part.Heals, mage)! with { Time = part.Time, Reach = part.Reach })], period, difficulty))
            .Select(line => line.Value.Length > 0 ? $"{line.Name}: {line.Value}" : line.Name));
    }

    [TestMethod]
    public void One_that_harms_at_once_tells_the_amount_now_and_its_range()
    {
        Assert.AreEqual($"Damage: 21 of 3 to 40 | {SpellAmountText.Resistance}", Text(GameDifficulty.Normal, 0, (SpellAmountTime.AtOnce, false, 0, 3, 40, Scaled, SpellAmountReach.Target)), "Harm");
        Assert.AreEqual($"Fire damage: 30 of 15 to 45 | Falls on: all in the area but your party | {SpellAmountText.Resistance}", Text(GameDifficulty.Normal, 0, (SpellAmountTime.AtOnce, false, 3, 15, 45, Scaled, SpellAmountReach.AreaSparingParty)), "Fireflash");
        Assert.AreEqual($"Damage: 30 to 50 | {SpellAmountText.Resistance}", Text(GameDifficulty.Normal, 0, (SpellAmountTime.AtOnce, false, 0, 30, 50, 0, SpellAmountReach.Target)), "a roll is told as its range");
    }

    [TestMethod]
    public void The_difficulty_is_told_for_hit_points_only()
    {
        Assert.AreEqual($"Damage: 21 of 3 to 40 | The easy game adds: a half | {SpellAmountText.Resistance}", Text(GameDifficulty.Easy, 0, (SpellAmountTime.AtOnce, false, 0, 3, 40, Scaled, SpellAmountReach.Target)));
        Assert.AreEqual($"Damage: 21 of 3 to 40 | The hard game takes off: a quarter | {SpellAmountText.Resistance}", Text(GameDifficulty.Hard, 0, (SpellAmountTime.AtOnce, false, 0, 3, 40, Scaled, SpellAmountReach.Target)));
        Assert.AreEqual($"Poison: 32 of 15 to 50 | {SpellAmountText.Resistance}", Text(GameDifficulty.Easy, 0, (SpellAmountTime.AtOnce, false, 1, 15, 50, Scaled, SpellAmountReach.Target)));
        Assert.AreEqual("Heals: 17 of 5 to 30", Text(GameDifficulty.Hard, 0, (SpellAmountTime.AtOnce, true, 0, 5, 30, Scaled, SpellAmountReach.Target)), "Minor Healing");
    }

    [TestMethod]
    public void The_upkeep_shares_the_line_when_it_does_the_same()
    {
        Assert.AreEqual($"Poison: 32 of 15 to 50, also each 10 s | Fatigue damage: 5 of 2 to 8 | Fatigue damage, each 10 s: 4 of 1 to 8 | {SpellAmountText.Resistance}", Text(GameDifficulty.Normal, 10,
            (SpellAmountTime.AtOnce, false, 1, 15, 50, Scaled, SpellAmountReach.Target), (SpellAmountTime.AtOnce, false, 4, 2, 8, Scaled, SpellAmountReach.Target), (SpellAmountTime.Upkeep, false, 1, 15, 50, Scaled, SpellAmountReach.Target), (SpellAmountTime.Upkeep, false, 4, 1, 8, Scaled, SpellAmountReach.Target)), "Poison Vapours");
        Assert.AreEqual("Heals: 4 of 1 to 7, each 10 s | Falls on: your whole party", Text(GameDifficulty.Normal, 10, (SpellAmountTime.Upkeep, true, 0, 1, 7, Scaled, SpellAmountReach.Party)), "Regenerate");
        Assert.AreEqual($"Damage: 7 of 3 to 12 | Damage, each 10 s: 1 | {SpellAmountText.Resistance}", Text(GameDifficulty.Normal, 10, (SpellAmountTime.AtOnce, false, 0, 3, 12, Scaled, SpellAmountReach.Target),
            (SpellAmountTime.Upkeep, false, 0, 1, 1, Scaled, SpellAmountReach.Target)), "Squall of Ice");
        Assert.AreEqual($"Damage: 22 to 26 of 4 to 45 | Falls on: all in the area | {SpellAmountText.Resistance}", Text(GameDifficulty.Normal, 0,
            (SpellAmountTime.AtOnce, false, 0, 3, 40, Scaled, SpellAmountReach.Area), (SpellAmountTime.AtOnce, false, 0, 1, 5, 0, SpellAmountReach.Area)), "two components that strike together are one amount");
    }

    [TestMethod]
    public void What_is_no_number_is_told_in_words()
    {
        Assert.AreEqual("Damage: kills outright", Text(GameDifficulty.Easy, 0, (SpellAmountTime.AtOnce, false, 2, 30000, 30000, 0, SpellAmountReach.Target)), "Disintegrate");
        Assert.AreEqual("Damage: kills outright", Text(GameDifficulty.Hard, 0, (SpellAmountTime.AtOnce, false, 0, 0, 0, SpellDamageFlags.Death, SpellAmountReach.Target)));
        Assert.AreEqual("Fatigue damage: knocks out", Text(GameDifficulty.Hard, 0, (SpellAmountTime.AtOnce, false, 4, 0, 0, SpellDamageFlags.Full, SpellAmountReach.Target)));
        Assert.AreEqual("Raises: the dead | Cures poison: all of it | At its end: the target dies", Text(GameDifficulty.Normal, 10, (SpellAmountTime.AtOnce, true, 0, 0, 0, SpellDamageFlags.Full | SpellDamageFlags.Raise | SpellDamageFlags.Reanimate, SpellAmountReach.Target),
            (SpellAmountTime.AtOnce, true, 1, 32000, 32000, 0, SpellAmountReach.Target), (SpellAmountTime.End, false, 0, 0, 0, SpellDamageFlags.Full | SpellDamageFlags.Death, SpellAmountReach.Target)), "Create Undead");
        Assert.AreEqual("Brings back: the dead", Text(GameDifficulty.Normal, 0, (SpellAmountTime.AtOnce, true, 0, 0, 0, SpellDamageFlags.Full | SpellDamageFlags.Raise, SpellAmountReach.Target)), "Resurrect");
        Assert.AreEqual("Heals: all hit points", Text(GameDifficulty.Normal, 0, (SpellAmountTime.AtOnce, true, 0, 0, 0, SpellDamageFlags.Full, SpellAmountReach.Target)));
        Assert.IsEmpty(SpellAmountText.Lines(null));
    }
}
