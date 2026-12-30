using System.Globalization;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>The open window of trade with a merchant: its panel, its model and what it says.</summary>
internal sealed record ViewerOpenTrade(AreaBarterPanel Panel, AreaBarter Model, AreaBarterText Text);

/// <summary>The trade screen's side of the client, with a merchant in the world or in the shop before a new game: his prices and words from the model of the open window, deals and stakes as that window's own releases.</summary>
internal sealed class ViewerPadTrade(IViewerPadPagesHost client, PadPageFrame frame, bool shop) : ViewerPadExchange(client, frame, companions: false), IPadTradePort
{
    private AreaBarterView? _view;
    // Another merchant can stand there in the same state of the game.
    private int _viewed;
    // Where the focus rested last, and the count of all rests then: a rest of the mouse in between has changed his words.
    private (string? Item, int Opening, int Rests)? _rested;
    // The act that waits for its answer.
    private (string Name, string Item, PadExchangeOrder Order, AreaBarterTrade? Trade, AreaBarterGambleResult? Bet) _act;

    private ViewerOpenTrade? Open => Client.TradeWith(shop);

    protected override IPadExchangeWindow? Window => Open?.Panel;
    protected override IViewerThingFacts Items => shop ? Client.ShopItems : base.Items;

    public override string Partner => Open?.Model.Merchant.Name ?? string.Empty;
    public string Words => Open?.Text.Quote ?? string.Empty;
    public bool Dealt => Open?.Text.Dealt == true;

    public AreaBarterView? Trade
    {
        get
        {
            Fresh();
            if (_viewed != Opening) (_view, _viewed) = (null, Opening);
            return _view ??= Open?.Model.View();
        }
    }

    /// <summary>The price of one in the question how many; null when the question is not a deal's.</summary>
    public int? Each(string item, bool sell) => Open is null || Trade is not { } view ? null
        : (sell ? view.Hero : view.Wares).FirstOrDefault(line => line.Entity == item) is { Quote.Price: > 0 and var price } ? sell ? Math.Min(price, view.MerchantGold) : price : null;

    public void Rest(string? item)
    {
        if (Open is not { } open || _rested == (item, Opening, open.Panel.Rests)) return;
        open.Panel.Rest(open.Model, open.Text, item);
        _rested = (item, Opening, open.Panel.Rests);
    }

    public (bool Allowed, string Words, string? Chance) AskStake(string item)
    {
        if (Open is not { } open) return (false, string.Empty, null);
        var check = open.Panel.AskBet(open.Model, open.Text, item);
        return (check.Allowed, check.Text, check.Allowed && open.Model.StakeChance() is { Chance: { } chance } ? PadChanceWords.Of(chance) : null);
    }

    public override void Order(PadExchangeOrder order, string item, Func<AreaInventoryView, AreaMoveAnswers, string> words, EquipmentSlot? slot = null)
    {
        if (order == PadExchangeOrder.Arrange || Open is not { } open) { base.Order(order, item, words, slot); return; }
        _act = (Facts(item).Told?.Name ?? string.Empty, item, order, open.Text.Trade, open.Text.Bet);
        Act(open.Panel, () => ((IPadExchangeWindow)open.Panel).Exchange(order, item, slot), words: () => Outcome(open));
    }

    public void LeaveShop(bool start) => Client.RunMenu(() => Client.Menu is not { } menu ? Arcanum.Presentation.AreaMenuCommand.Nothing : start ? menu.Accept() : menu.GoBack());

    // What a merchant wears is his own, also where he sells out of a chest.
    protected override string HolderOf(string item, string shown) => Trade?.WornWares.Any(line => line.Entity == item) == true ? Open!.Model.Merchant.Entity : shown;

    protected override void Forget() { base.Forget(); _view = null; }

    // What the act did, for a player: the window's own text is a report for the log.
    private string Outcome(ViewerOpenTrade open)
    {
        if (open.Text.Bet is { } bet && !ReferenceEquals(bet, _act.Bet))
            return bet is { Settled: false } ? bet.Line ?? "You cannot take it, so nothing was staked" : Joined(bet.Line, bet.Won ? $"You won {_act.Name}" : $"You lost {Number(bet.Paid)} coins");
        if (open.Text.Trade is not { } trade || ReferenceEquals(trade, _act.Trade)) return _act.Order == PadExchangeOrder.Wear ? $"{_act.Name} stays there: you cannot wear it" : string.Empty;
        var sells = _act.Order == PadExchangeOrder.Give;
        if (!trade.Moved) return trade.Result.Failure switch
        {
            // Before anything moved the merchant himself said no.
            GameSessionFailure.None => trade.Line ?? string.Empty,
            GameSessionFailure.GoldShort => sells ? "There are not enough coins to pay for so many" : trade.Line ?? string.Empty,
            _ => "It cannot change hands",
        };
        var worn = _act.Order == PadExchangeOrder.Wear && ((IPadThingsWindow)open.Panel).CurrentView?.Doll.Any(slot => slot.Entity == _act.Item) == true;
        return $"You {(sells ? "sold" : "bought")} {_act.Name}{(trade.Count > 1 ? $" ({Number(trade.Count)})" : string.Empty)} for {Number(trade.Total)}{(worn ? " and wear it" : trade.Result.OnTile ? ": it lies on the ground" : string.Empty)}";
    }

    private static string Joined(string? words, string outcome) => string.IsNullOrEmpty(words) ? outcome : $"{words} {outcome}";
    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);
}
