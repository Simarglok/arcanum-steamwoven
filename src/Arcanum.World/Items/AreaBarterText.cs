using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// What the open barter window says, in two texts: the quote line of the original look (<see cref="Quote"/>), and the project's own last text for the
/// diagnostic window (<see cref="Message"/>). The original holds only the merchant's words there: a finished or refused trade (0x578EA0, ledger R5756-7), the
/// questions around it, the arrange button and the wear moves of the hero's doll (ledger R6261-3) change the second one alone.
/// </summary>
public sealed class AreaBarterText
{
    public string Quote { get; private set; } = "";

    public string Message { get; private set; } = "";

    /// <summary>The last trade and the last bet of this window, for whoever tells of them in other words; null before the first.</summary>
    public AreaBarterTrade? Trade { get; private set; }

    /// <inheritdoc cref="Trade"/>
    public AreaBarterGambleResult? Bet { get; private set; }

    /// <summary>Something was bought, sold or staked in this window.</summary>
    public bool Dealt { get; private set; }

    /// <summary>A text of the quote line; the diagnostic window shows it too.</summary>
    public void Say(string text) => Quote = Message = text;

    /// <summary>A text of the project's alone: the quote line stays.</summary>
    public void Note(string text) => Message = text;

    /// <summary>A trade's outcome: its report, and the quote line when the trade has one for it.</summary>
    public void Take(AreaBarterTrade trade)
    {
        ArgumentNullException.ThrowIfNull(trade);
        (Trade, Dealt) = (trade, Dealt || trade.Moved);
        Take(trade.Text, trade.Line);
    }

    /// <summary>A bet's outcome, as a trade's.</summary>
    public void Take(AreaBarterGambleResult bet)
    {
        ArgumentNullException.ThrowIfNull(bet);
        (Bet, Dealt) = (bet, Dealt || bet.Settled);
        Take(bet.Text, bet.Line);
    }

    private void Take(string text, string? line) => (Message, Quote) = (text, line ?? Quote);
}
