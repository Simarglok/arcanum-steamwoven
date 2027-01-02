using Arcanum.Presentation.Pad;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>The exchange screen's side of the client, for a search or for a companion's belongings: what the open window shows, what a move would meet, and orders that are the window's own requests.</summary>
/// <param name="companions">The window of trade on a companion of the hero; else the one of a search.</param>
internal class ViewerPadExchange(IViewerPadPagesHost client, PadPageFrame frame, bool companions) : ViewerPadThings(client, frame), IPadExchangePort
{
    private readonly Dictionary<(string Holder, string Item, bool Take), AreaExchangeForecast?> _forecasts = [];
    private readonly Dictionary<string, IReadOnlyList<EquipmentSlot>> _slots = new(StringComparer.Ordinal);
    private IReadOnlyList<PadExchangeCompanion>? _companions;

    // A picked pocket stands on the same panel and has its own page.
    protected override IPadExchangeWindow? Window => companions ? Client.Belongings : Client.Bag is { CurrentView: { Holder: not null, Steal: false } } window ? window : null;

    public int Opening => Window?.Openings ?? 0;

    public virtual string Partner => companions ? Client.Belongings?.View?.Merchant.Name ?? string.Empty : Client.Bag?.CurrentView?.HolderTitle ?? string.Empty;

    public IReadOnlyList<PadExchangeCompanion> Companions
    {
        get { Fresh(); return _companions ??= companions ? Client.Companions : []; }
    }

    public AreaExchangeForecast? Forecast(string item, bool take)
    {
        Fresh();
        // The next companion can stand there in the same state of the game.
        if (Window?.CurrentView?.Holder is not { } shown) return null;
        var holder = take ? HolderOf(item, shown) : shown;
        if (!_forecasts.TryGetValue((holder, item, take), out var forecast)) _forecasts[(holder, item, take)] = forecast = Items.ExchangeForecast(holder, item, take);
        return forecast;
    }

    /// <summary>Who has a thing of the other side; not always the holder the window shows.</summary>
    protected virtual string HolderOf(string item, string shown) => shown;

    public IReadOnlyList<EquipmentSlot> WearSlots(string item)
    {
        Fresh();
        if (!_slots.TryGetValue(item, out var slots)) _slots[item] = slots = Items.HolderWearSlots(item);
        return slots;
    }

    public virtual void Order(PadExchangeOrder order, string item, Func<AreaInventoryView, AreaMoveAnswers, string> words, EquipmentSlot? slot = null)
    {
        if (Window is not { } window) return;
        var answers = Client.HeroItems.Answers;
        answers.Begin();
        // In the window of trade the game posts what a script printed; in a search it stands nowhere else.
        Act(window, () => order == PadExchangeOrder.TakeAndRead ? TakeAndRead(window, item) : window.Exchange(order, item, slot), words: () => window.CurrentView is not { } after ? companions ? string.Empty : PadExchangeWords.WithPrinted(string.Empty, answers) : companions ? words(after, answers) : PadExchangeWords.WithPrinted(words(after, answers), answers));
        // The page itself tells what was taken and what stays; a line of the game about one of the things does not take its place.
        if (order == PadExchangeOrder.TakeAll) Answered();
    }

    // What came into the bag is read as a thing of the bag is; a refusal to take it says why.
    private string TakeAndRead(IPadExchangeWindow window, string item)
    {
        var told = window.Exchange(PadExchangeOrder.Take, item, null);
        return window.CurrentView?.Pc.Any(line => line.Entity == item) == true && Client.Bag is { } bag ? bag.Order(PadBagOrder.Read, item, null) : told;
    }

    public void Turn(bool next) { _companions = null; Client.TurnCompanion(next); }

    public void Leave() => Window?.Leave();

    protected override void Forget() { _forecasts.Clear(); _slots.Clear(); _companions = null; }
}
