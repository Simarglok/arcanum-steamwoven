using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Simulation.Tests.Items;

// The merchant's line of each quote and refusal of the barter window (0x578330, ledger R5756-1 to R5756-8).
[TestClass]
public sealed class TradeLineRulesTests
{
    private static string Text(params IEnumerable<TradeLine> lines) => string.Join(" ", lines.Select(line => $"{line.First}-{line.Last}({string.Join(",", line.Numbers)})"));

    [TestMethod]
    public void A_ware_has_a_price_line_a_refusal_or_a_not_for_sale_line_before_the_price()
    {
        Assert.AreEqual("800-899(12)", Text(TradeLineRules.Buy(12, 0, worn: false)));
        Assert.AreEqual("900-999()", Text(TradeLineRules.Buy(0, 0, worn: false)));
        Assert.AreEqual("900-999()", Text(TradeLineRules.Buy(0, TradeRules.WontSellFlag, worn: true)), "a refused one has no line before it");
        Assert.AreEqual("1000-1099() 800-899(12)", Text(TradeLineRules.Buy(12, TradeRules.WontSellFlag, worn: false)));
        Assert.AreEqual("1000-1099() 800-899(12)", Text(TradeLineRules.Buy(12, 0, worn: true)));
    }

    [TestMethod]
    public void A_heros_item_has_a_price_line_a_refusal_or_the_line_of_a_merchant_short_of_coins()
    {
        Assert.AreEqual("1100-1199(55)", Text(TradeLineRules.Sale(55, 0, 55)), "the coins just reach");
        Assert.AreEqual("1400-1499(55,54)", Text(TradeLineRules.Sale(55, 0, 54)), "the full price, then the coins");
        Assert.AreEqual("1200-1299()", Text(TradeLineRules.Sale(0, 0, 100)));
        Assert.AreEqual("4600-4699()", Text(TradeLineRules.Sale(0, TradeRules.StolenFlag, 100)));
        Assert.AreEqual("1100-1199(55)", Text(TradeLineRules.Sale(55, TradeRules.StolenFlag, 100)), "a fence quotes it as any item");
    }

    [TestMethod]
    [DataRow(150, 100, 50)]
    [DataRow(199, 150, 32)]
    [DataRow(1001, 1000, 1)]
    [DataRow(100, 100, 1)]
    [DataRow(80, 100, -20)]
    public void The_markup_is_the_percent_above_the_worth_and_never_zero(int price, int worth, int percent)
    {
        Assert.AreEqual(percent, TradeLineRules.Markup(price, worth, SkillTraining.Apprentice));
        Assert.AreEqual(percent, TradeLineRules.Markup(price, worth, SkillTraining.Master));
        Assert.IsNull(TradeLineRules.Markup(price, worth, SkillTraining.None));
    }

    [TestMethod]
    public void The_numbers_fill_the_line_in_order()
    {
        Assert.AreEqual("55 is much, I have 7", TradeLineRules.Format("%d is much, I have %d", 55, 7));
        Assert.AreEqual("no number", TradeLineRules.Format("no number", 55));
        Assert.AreEqual("10% of 5 %d", TradeLineRules.Format("10%% of %d %d", 5));
        Assert.AreEqual("%", TradeLineRules.Format("%"));
    }

    [TestMethod]
    public void The_parts_run_together_under_the_original_rules_only()
    {
        Assert.AreEqual("Mine.12 coins.(9%)", TradeLineRules.Join(["Mine.", "12 coins.", "(9%)"], ItemRuleProfile.Original));
        Assert.AreEqual("Mine. 12 coins. (9%)", TradeLineRules.Join(["Mine.", "12 coins.", "(9%)"], ItemRuleProfile.Steamwoven));
        Assert.AreEqual("(9%)", TradeLineRules.Join(["", "(9%)"], ItemRuleProfile.Steamwoven));
    }
}
