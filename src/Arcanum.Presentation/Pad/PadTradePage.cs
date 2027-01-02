using System.Globalization;
using Arcanum.Input;
using Arcanum.Simulation.Items;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the trade screen asks of the game besides what the exchange screen does. What came of a deal the port tells itself, from the deal: only that knows what was paid.</summary>
public interface IPadTradePort : IPadExchangePort
{
    /// <summary>The prices of both sides; null while no trade is open.</summary>
    AreaBarterView? Trade { get; }
    /// <summary>What the merchant said last.</summary>
    string Words { get; }
    /// <summary>The focus came to a thing, or to none, as the pointer comes to rest there: the merchant names his price once.</summary>
    void Rest(string? item);
    /// <summary>The merchant's answer to the wish to stake coins for a thing, in his words, and the chance to win; no chance where the rules tell none.</summary>
    (bool Allowed, string Words, string? Chance) AskStake(string item);
    /// <summary>Something changed hands since the shop opened.</summary>
    bool Dealt { get; }
    /// <summary>The way out of the opening shop: the game starts, or the character is made anew and with it all that was bought.</summary>
    void LeaveShop(bool start);
}

/// <summary>
/// The trade screen: the exchange screen with the price in each row of theirs, and in the middle the price of the thing in focus and the merchant's own line. What he wears stands at the end of his list. A buys or sells
/// at once; ammunition asks how many, by the game's question. A sale for less than the price, because he has no more, and a stake ask first, with the harmless answer in focus. Prices, refusals and words are the game's.
/// </summary>
/// <param name="shop">The shop before a new game: Y starts the game, B goes back to the character.</param>
public sealed class PadTradePage(IPadTradePort trade, PadPageFrame frame, bool shop, Func<IPadLayers> layers) : PadExchangePage(trade, frame, companions: false, layers, LayerOf(shop))
{
    public const string Start = "start", Price = "price", Said = "said", Ask = "ask trade";

    private const double PriceSize = 28;

    private static PadLayer LayerOf(bool shop) => new(shop ? PadPages.Shop : PadPages.Of(InterfaceMode.Barter),
        [
            PadLayer.Row(Main, "Buy", ControllerButtons.A), PadLayer.Row(More, "More", ControllerButtons.X), .. shop ? [PadLayer.Row(Start, "Start the game", ControllerButtons.Y)] : Array.Empty<PromptEntry>(),
            PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B), PadLayer.Row(Theirs, "Their side", PromptTrigger.Left), PadLayer.Row(Mine, "Your side", PromptTrigger.Right), HeldMore,
        ])
    {
        CoversWorld = true, StopsWorld = true, MenuActs = !shop, Unnamed = [Theirs, Mine],
    };

    protected override bool WearsOnEmptyPlace => true;
    protected override bool ReadsPapers => false;

    protected override string MoveWord(bool mine) => mine ? "Sell" : "Buy";

    protected override (string Title, string Theirs, string Mine) Names(AreaInventoryView view) => (shop ? "Before you leave" : "Trade", "For sale, price of one", "What you carry");

    public override bool Can(string action, string? focus) => action == Start ? trade.View is not null : base.Can(action, focus);

    public override void Do(string action, string? focus)
    {
        if (action != Start) { base.Do(action, focus); return; }
        Question("Start the game", "The shop closes for good.", "Start", "Stay here", loses: false, () => trade.LeaveShop(start: true));
    }

    public override bool GoBack()
    {
        if (!shop) return base.GoBack();
        if (trade.Dealt) Question("Back to your character", "What you bought and sold here is undone.", "Go back", "Stay here", loses: true, () => Leave(false)); else Leave(false);
        return true;

        void Leave(bool start) { trade.LookAway(); trade.LeaveShop(start); }
    }

    protected override void LookAt(string? item) => trade.Rest(item);

    // What he wears hangs on him and not in his stock, which can be a chest beside him.
    protected override IReadOnlyList<AreaInventoryLine> ListOf(AreaInventoryView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        var worn = view.BodyDoll.Select(slot => slot.Entity).OfType<string>().ToArray();
        return worn.Length == 0 ? view.Loot
            : [.. view.Loot.Where(line => !worn.Contains(line.Entity)), .. worn.Select(item => view.Loot.FirstOrDefault(line => line.Entity == item) ?? new(item, view.BodyDoll.First(slot => slot.Entity == item).Name ?? string.Empty))];
    }

    private AreaBarterLine? LineOf(string item, bool mine) => trade.Trade is not { } view ? null
        : (mine ? view.Hero : view.Wares.Concat(view.WornWares)).FirstOrDefault(line => line.Entity == item);

    // The word of a row: no price, then what keeps the thing from changing hands now.
    protected override string? WhyNot(string item, bool mine) => LineOf(item, mine) is not { Quote.Price: > 0 } line ? mine ? "not bought" : "not for sale"
        : !mine && trade.Trade!.HeroGold < line.Quote.Price ? "too dear" : base.WhyNot(item, mine);

    // The price stands there also when the thing cannot go; the reason is in the middle.
    protected override string DetailOf(AreaInventoryView view, AreaInventoryLine line, string? refused)
    {
        ArgumentNullException.ThrowIfNull(line);
        var worn = view.BodyDoll.Any(slot => slot.Entity == line.Entity);
        return LineOf(line.Entity, mine: false) is { Quote.Price: > 0 and var price } ? (worn ? "worn, " : string.Empty) + Number(price) : worn ? "worn" : "not for sale";
    }

    protected override IEnumerable<PadElement> Terms(AreaInventoryView view, string item, bool mine, PadBox room)
    {
        var (price, words, top) = (PriceOf(item, mine), trade.Words, room.Bottom);
        if (words.Length > 0)
        {
            var high = PadPicture.TextHeight(words, room.Width, Text, false, trade.Measure) + 8;
            top -= high;
            yield return new(Said, PadElementKind.Reading, new(room.X, top, room.Width, high), words, Text) { Ink = PadPicture.Dim };
        }
        var tall = PadPicture.TextHeight(price, room.Width, PriceSize, true, trade.Measure) + 10;
        yield return new(Price, PadElementKind.Label, new(room.X, top - tall, room.Width, tall), price, PriceSize) { Strong = true };
    }

    private string PriceOf(string item, bool mine)
    {
        if (LineOf(item, mine) is not { Quote.Price: > 0 and var price } line) return mine ? "Not bought here" : "Not for sale";
        var one = line.Count > 1 ? " each" : string.Empty;
        if (mine) return Pays(price) is var pays && pays < price ? $"You get {Number(pays)} of {Number(price)}{one}: no more coins" : $"You get {Number(price)}{one}";
        // The number of the merchant's own line, which only a hero with training in haggling sees.
        return $"Price {Number(price)}{one}" + (TradeLineRules.Markup(price, line.Worth, trade.Trade!.Training) switch { null => string.Empty, < 0 and var less => $", {Number(-less)} % below its worth", var more => $", {Number(more.Value)} % over its worth" });
    }

    private int Pays(int price) => TradeRules.SalePayment(price, trade.Trade!.MerchantGold);

    protected override (string Words, bool Good) Answers(string item, bool mine, AreaExchangeForecast? forecast) => LineOf(item, mine) is not { Quote.Price: > 0 } line ? (string.Empty, false)
        : !mine && trade.Trade!.HeroGold < line.Quote.Price ? ($"You have only {Number(trade.Trade.HeroGold)} coins", false) : base.Answers(item, mine, forecast);

    protected override void Move(AreaInventoryView before, string item, bool mine)
    {
        if (mine && LineOf(item, mine: true) is { Quote.Price: var price } && Pays(price) is var pays && pays < price)
            Question("Sell it for less?", $"The price is {Number(price)}, but {(pays == 0 ? "there are no coins to pay with: it goes for nothing." : $"there {(pays == 1 ? "is only 1 coin" : $"are only {Number(pays)} coins")} to pay with.")}", "Sell", "Keep it", loses: true, () => base.Move(before, item, mine));
        else base.Move(before, item, mine);
    }

    protected override IEnumerable<PadShortListEntry> Besides(string item) => [new(new("do stake", "Stake coins for it"), () => AskStake(item))];

    private void AskStake(string item)
    {
        var (allowed, words, chance) = trade.AskStake(item);
        // A refusal is his line in the middle; it is told beside the prompts too, where the eye is after a press.
        if (!allowed) { Frame.Tell(words); return; }
        Question("Stake coins for it?", words + (chance is null ? string.Empty : $"\nThe chance to win: {chance}"), "Stake", "Not now", loses: true, () => trade.Order(PadExchangeOrder.Stake, item, (_, _) => string.Empty));
    }

    private void Question(string title, string text, string first, string second, bool loses, Action yes)
    {
        var page = new PadQuestionPage(Ask, loses, () => new(title, text, first, second), answer => { Layers.Close("question " + Ask); if (answer) yes(); });
        Layers.Open(page);
        Layers.SetFocus(page.Layer.Id, loses ? PadQuestionPage.Second : PadQuestionPage.First);
    }

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);
}
