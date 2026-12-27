using System.Globalization;
using System.Text;
using Arcanum.Simulation.Combat;

namespace Arcanum.Simulation.Items;

/// <summary>One generated merchant line of a quote: its range in the plain NPC files (<c>gd_npc_*</c>) and the numbers its <c>%d</c>s take, in order.</summary>
public sealed record TradeLine(int First, params int[] Numbers)
{
    /// <summary>Every range has 100 numbers.</summary>
    public int Last => First + 99;
}

/// <summary>
/// Which of its generated lines a merchant says of an item in the barter window: the hover quote 0x578330 and its line pickers 0x413490 to 0x413880 (ledger ARC-SCRIPT-5756, R5756-1 to R5756-8). The lines are the
/// player's own files, read by the caller; only their numbers are here. Not here: the line 1300 of a purchase script (point 17) that answers 0, which no installed script reaches.
/// </summary>
public static class TradeLineRules
{
    public const int BuyPrice = 800, BuyRefused = 900, NotForSale = 1000, SalePrice = 1100, SaleRefused = 1200, MerchantShort = 1400, Stolen = 4600;

    /// <summary>The group of the merchant's class line for a hero who cannot pay (0x413910).</summary>
    public const int NoMoneyGroup = 2000;

    /// <summary>The lines for a merchant's item at the unit price <paramref name="price"/>, 0 for a refused one. An item with the "won't sell" flag or a worn one has a price only for a Master of haggle, and a line of its own before it.</summary>
    public static IReadOnlyList<TradeLine> Buy(int price, uint itemFlags, bool worn) =>
        price == 0 ? [new(BuyRefused)]
        : worn || (itemFlags & TradeRules.WontSellFlag) != 0 ? [new(NotForSale), new(BuyPrice, price)]
        : [new(BuyPrice, price)];

    /// <summary>The line for a hero's item at the unit price <paramref name="price"/>, 0 for a refused one. The stolen flag alone picks the refusal, whatever the reason was. A merchant with fewer coins than the price names both.</summary>
    public static TradeLine Sale(int price, uint itemFlags, int merchantCoins) =>
        price == 0 ? new((itemFlags & TradeRules.StolenFlag) != 0 ? Stolen : SaleRefused)
        : price > merchantCoins ? new(MerchantShort, price, merchantCoins)
        : new(SalePrice, price);

    /// <summary>The markup a hero with any haggle training sees after a buy price: the percent of the worth that the price is above it, truncated, 1 for 0; null without the training.</summary>
    public static int? Markup(int price, int worth, SkillTraining haggle)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(worth, 1);
        if (haggle < SkillTraining.Apprentice) return null;
        var percent = unchecked((price - worth) * 100) / worth;
        return percent == 0 ? 1 : percent;
    }

    /// <summary>A line with its numbers, as the original's C formatter prints it: each <c>%d</c> takes the next number, <c>%%</c> is a percent sign. A <c>%d</c> without a number stays.</summary>
    public static string Format(string line, params ReadOnlySpan<int> numbers)
    {
        ArgumentNullException.ThrowIfNull(line);
        var text = new StringBuilder(line.Length);
        var next = 0;
        for (var at = 0; at < line.Length; at++)
        {
            var follows = line[at] == '%' && at + 1 < line.Length ? line[at + 1] : '\0';
            if (follows == '%') { text.Append('%'); at++; }
            else if (follows == 'd' && next < numbers.Length) { text.Append(numbers[next++].ToString(CultureInfo.InvariantCulture)); at++; }
            else text.Append(line[at]);
        }
        return text.ToString();
    }

    /// <summary>The parts of a quote as one text (<see cref="ItemRuleProfile.QuotePartsRunTogether"/>); an empty part leaves no trace.</summary>
    public static string Join(IEnumerable<string> parts, ItemRuleProfile profile)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(profile);
        return string.Join(profile.QuotePartsRunTogether ? "" : " ", parts.Where(part => part.Length > 0));
    }
}
