using System.Reflection;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Settings;

/// <summary>The list of the balance options: names, ranges, and that the standard value plays as the original formula does.</summary>
[TestClass]
public sealed class RuleOptionsTests
{
    private static readonly TradeItem Sword = new(200, 200, 0, new(10, 0, 0, false));
    private static readonly TradeParties Smith = new(100, 0, SkillTraining.None);

    // Arguments for a function that applies an option: numbers by their place, every value of an enumeration, one of each other type.
    private static readonly int[] Numbers = [1900, 1700, 10, 30];
    private static readonly object[] Others = [Sword, Smith];

    private static IEnumerable<object[]> Samples(IReadOnlyList<Type> types)
    {
        IEnumerable<object[]> samples = [[]];
        for (var place = 0; place < types.Count; place++)
        {
            var (type, number) = (types[place], Numbers[place % Numbers.Length]);
            var values = type == typeof(int) ? [number] : type.IsEnum ? Enum.GetValues(type).Cast<object>().ToArray() : Others.Where(type.IsInstanceOfType).ToArray();
            Assert.IsTrue(values.Length > 0, $"no sample of {type.Name}: add one");
            samples = samples.SelectMany(sample => values.Select(value => (object[])[.. sample, value])).ToList();
        }
        return samples;
    }

    // Every function that applies an option, with its result under some options and as the formula alone gives it (a function without a formula scales its first argument).
    private static IEnumerable<(RuleOption Option, string Function, IReadOnlyList<(Func<RuleOptions, string> Tuned, string Plain)> Samples)> Effects() =>
        from type in typeof(RuleOptions).Assembly.GetTypes()
        from function in type.GetMethods()
        from mark in function.GetCustomAttributes<AppliesRuleOptionAttribute>()
        let option = (RuleOption)typeof(RuleOptions).GetProperty(mark.Option)!.GetValue(null)!
        let formula = mark.Formula is null ? null : type.GetMethod(mark.Formula)!
        select (option, function.Name, (IReadOnlyList<(Func<RuleOptions, string>, string)>)Samples(function.GetParameters().Select(given => given.ParameterType).Where(given => given != typeof(RuleOptions)).ToList())
            .Select(sample => ((Func<RuleOptions, string>)(options => $"{function.Invoke(null, [.. sample, options])}"), $"{(formula is null ? sample[0] : formula.Invoke(null, sample))}")).ToList());

    [TestMethod]
    public void EveryNameStandsForOneOptionAndEveryStandardIsAllowed()
    {
        CollectionAssert.AllItemsAreUnique(RuleOptions.All.Select(option => option.Name).ToArray());
        foreach (var option in RuleOptions.All)
        {
            Assert.IsTrue(option.Least < option.Greatest && option.Allows(option.Standard), option.Name);
            Assert.IsTrue(option.Explanation.Length > 0, option.Name);
            Assert.AreSame(option, RuleOptions.Find(option.Name));
        }
        Assert.IsNull(RuleOptions.Find("Kill-Experience"));
    }

    [TestMethod]
    public void TheStandardValueOfEveryOptionPlaysAsTheFormulaAlone()
    {
        var effects = Effects().ToList();
        CollectionAssert.AreEquivalent(RuleOptions.All.ToArray(), effects.Select(effect => effect.Option).Distinct().ToArray(), "every option changes something");
        foreach (var (option, function, samples) in effects)
        {
            foreach (var (tuned, plain) in samples)
            {
                Assert.AreEqual(plain, tuned(RuleOptions.Standard), function);
                foreach (var other in RuleOptions.All.Where(other => other != option))
                    Assert.AreEqual(plain, tuned(RuleOptions.Standard.With(other, other.Greatest)), $"{other.Name} leaves {function} alone");
            }
            foreach (var end in new[] { option.Least, option.Greatest })
                Assert.IsTrue(samples.Any(sample => sample.Tuned(RuleOptions.Standard.With(option, end)) != sample.Plain), $"{function} {option.Name} {end}");
        }
    }

    [TestMethod]
    public void OptionsAreEqualByWhatTheyChange()
    {
        var doubled = RuleOptions.Standard.With(RuleOptions.KillExperience, 200);
        Assert.AreEqual(200, doubled[RuleOptions.KillExperience]);
        Assert.AreEqual(100, doubled[RuleOptions.QuestExperience]);
        Assert.AreEqual(doubled, RuleOptions.Standard.With(RuleOptions.KillExperience, 200));
        Assert.AreEqual(doubled.GetHashCode(), RuleOptions.Standard.With(RuleOptions.KillExperience, 200).GetHashCode());
        Assert.AreNotEqual(doubled, RuleOptions.Standard.With(RuleOptions.QuestExperience, 200));
        Assert.AreEqual(RuleOptions.Standard, doubled.With(RuleOptions.KillExperience, 100));
        Assert.AreEqual("buy-price 50, kill-experience 200", doubled.With(RuleOptions.BuyPrice, 50).ToString());
        Assert.AreEqual("standard", RuleOptions.Standard.ToString());
        foreach (var option in RuleOptions.All)
            foreach (var outside in new[] { option.Least - 1, option.Greatest + 1 })
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => RuleOptions.Standard.With(option, outside), option.Name);
    }

    [TestMethod]
    public void AHitTakesTheSameFromThePoolWhateverItPays()
    {
        Assert.AreEqual((0, 670), ExperienceRules.TunedDamageShare(1000, 1000, 10, 30, RuleOptions.Standard.With(RuleOptions.KillExperience, 0)));
        Assert.AreEqual((3300, 670), ExperienceRules.TunedDamageShare(1000, 1000, 10, 30, RuleOptions.Standard.With(RuleOptions.KillExperience, 1000)));
    }

    // What the hits of a whole fight pay together, and what the last one leaves in the pool. The option of a hit is the one that holds when it falls.
    private static (long Paid, int Pool) Fight(int worth, int damage, int maxHitPoints, int hits, Func<int, int> percent)
    {
        var (paid, pool) = (0L, worth);
        for (var hit = 0; hit < hits; hit++)
        {
            (var award, pool) = ExperienceRules.TunedDamageShare(worth, pool, damage, maxHitPoints, RuleOptions.Standard.With(RuleOptions.KillExperience, percent(hit)));
            Assert.IsTrue(award >= 0, $"hit {hit} pays {award}");
            paid += award;
        }
        return (paid, pool);
    }

    [TestMethod]
    [DataRow(60, 3, 60, 20, 50, 30L, DisplayName = "twenty small hits at half")]
    [DataRow(60, 3, 60, 20, 10, 6L, DisplayName = "twenty small hits at a tenth")]
    [DataRow(100, 1, 100, 100, 99, 99L, DisplayName = "a hundred hits just below the standard")]
    [DataRow(100, 1, 100, 1, 99, 0L, DisplayName = "the first of them")]
    public void SmallHitsPayThePercentageOfTheWholeFight(int worth, int damage, int maxHitPoints, int hits, int percent, long paid) =>
        Assert.AreEqual(paid, Fight(worth, damage, maxHitPoints, hits, _ => percent).Paid);

    [TestMethod]
    public void TheHitsPayThePercentageOfWhatThePoolLostWhateverTheirSize()
    {
        foreach (var worth in new[] { 0, 1, 7, 60, 100, 1999, 100_000_000 })
            foreach (var percent in new[] { 0, 1, 10, 33, 50, 99, 100, 101, 250, 1000 })
                foreach (var damage in new[] { 1, 3, 7, 40, 150 })
                    foreach (var hits in new[] { 1, 2, 5, 40, 120 })
                    {
                        var (paid, pool) = Fight(worth, damage, 100, hits, _ => percent);
                        Assert.AreEqual((long)(worth - pool) * percent / 100, paid, $"worth {worth} at {percent} %, {hits} hits of {damage}");
                    }
    }

    [TestMethod]
    public void AtTheStandardEveryHitPaysItsShareFromAnyPool()
    {
        foreach (var worth in new[] { 0, 1, 60, 1999, 100_000_000 })
            foreach (var pool in new[] { 0, 1, 59, 60, 2500, 100_000_000 })
                foreach (var damage in new[] { 0, 1, 3, 40, 100, 1_000_000 })
                    Assert.AreEqual(ExperienceRules.DamageShare(worth, pool, damage, 60), ExperienceRules.TunedDamageShare(worth, pool, damage, 60, RuleOptions.Standard));
    }

    [TestMethod]
    public void AChangeDuringAFightCountsForTheHitsToComeOnly()
    {
        // Ten hits of 3 take 30 from the pool, the other ten the rest: each half pays at its own percentage.
        Assert.AreEqual((15 + 60L, 0), Fight(60, 3, 60, 20, hit => hit < 10 ? 50 : 200));
        Assert.AreEqual((60 + 15L, 0), Fight(60, 3, 60, 20, hit => hit < 10 ? 200 : 50));
        Assert.AreEqual((0 + 30L, 0), Fight(60, 3, 60, 20, hit => hit < 10 ? 0 : 100));
        // Changed to and fro at every hit: the ten hits at half pay 1 each, for a change cuts once more.
        Assert.AreEqual((40L, 0), Fight(60, 3, 60, 20, hit => hit % 2 == 0 ? 50 : 100));
    }

    [TestMethod]
    public void BuyingAndSellingBackNeverMakesMoneyAtTheLowestPrice()
    {
        var lowest = RuleOptions.Standard.With(RuleOptions.BuyPrice, RuleOptions.BuyPrice.Least);
        foreach (var worth in new[] { 2, 3, 10, 99, 200, 5000, 100_000 })
            foreach (var multiplier in new[] { 0, 50, 100, 150, 300 })
                foreach (var haggle in Enumerable.Range(0, 11).Select(step => 10 * step))
                    foreach (var reaction in new[] { -10, 0, 50, 100, 150 })
                    {
                        var (item, parties) = (Sword with { Worth = worth, StoredWorth = worth }, new TradeParties(multiplier, haggle, SkillTraining.Master, reaction));
                        var bought = TradeRules.TunedPrice(TradeDirection.PcBuys, item, parties, lowest).Price;
                        var sold = TradeRules.TunedPrice(TradeDirection.PcSells, item, parties, lowest).Price;
                        Assert.IsTrue(bought > worth, $"worth {worth} asked {bought}");
                        Assert.IsTrue(sold < bought, $"worth {worth} multiplier {multiplier} haggle {haggle} reaction {reaction}: bought {bought}, sold {sold}");
                    }
    }

    [TestMethod]
    public void TheBuyPriceLeavesSalesAndRefusalsAlone()
    {
        var highest = RuleOptions.Standard.With(RuleOptions.BuyPrice, RuleOptions.BuyPrice.Greatest);
        Assert.AreEqual(TradeRules.Price(TradeDirection.PcSells, Sword, Smith), TradeRules.TunedPrice(TradeDirection.PcSells, Sword, Smith, highest));
        Assert.AreEqual(new TradeQuote(0, TradeRefusal.WontSell), TradeRules.TunedPrice(TradeDirection.PcBuys, Sword with { Flags = TradeRules.WontSellFlag }, Smith, highest));
        Assert.AreEqual(new TradeQuote(0, TradeRefusal.Gold), TradeRules.TunedPrice(TradeDirection.PcBuys, Sword with { Gold = true }, Smith, highest));
    }
}
