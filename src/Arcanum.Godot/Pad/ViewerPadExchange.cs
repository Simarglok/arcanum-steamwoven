using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>The exchange screen's side of the client, for a search or for a companion's belongings: what the open window shows, what a move would meet, and orders that are the window's own requests.</summary>
/// <param name="companions">The window of trade on a companion of the hero; else the one of a search.</param>
internal sealed class ViewerPadExchange(IViewerPadPagesHost client, PadPageFrame frame, bool companions) : ViewerPadThings(client, frame), IPadExchangePort
{
    private readonly Dictionary<(string Holder, string Item, bool Take), AreaExchangeForecast?> _forecasts = [];
    private readonly Dictionary<string, IReadOnlyList<EquipmentSlot>> _slots = new(StringComparer.Ordinal);
    private IReadOnlyList<PadExchangeCompanion>? _companions;

    // Picking a pocket has its own window of the original yet, on the same panel.
    protected override IPadThingsWindow? Window => companions ? Client.Belongings : Client.Bag is { CurrentView: { Holder: not null, Steal: false } } window ? window : null;

    public int Opening => Window?.Openings ?? 0;

    public string Partner => companions ? Client.Belongings?.View?.Merchant.Name ?? string.Empty : Client.Bag?.CurrentView?.HolderTitle ?? string.Empty;

    public IReadOnlyList<PadExchangeCompanion> Companions
    {
        get { Fresh(); return _companions ??= companions ? Client.Companions : []; }
    }

    public AreaExchangeForecast? Forecast(string item, bool take)
    {
        Fresh();
        // The next companion can stand there in the same state of the game.
        if (Window?.CurrentView?.Holder is not { } holder) return null;
        if (!_forecasts.TryGetValue((holder, item, take), out var forecast)) _forecasts[(holder, item, take)] = forecast = Client.HeroItems.ExchangeForecast(holder, item, take);
        return forecast;
    }

    public IReadOnlyList<EquipmentSlot> WearSlots(string item)
    {
        Fresh();
        if (!_slots.TryGetValue(item, out var slots)) _slots[item] = slots = Client.HeroItems.HolderWearSlots(item);
        return slots;
    }

    public void Order(PadExchangeOrder order, string item, Func<AreaInventoryView, string> words, EquipmentSlot? slot = null)
    {
        if (Window is not { } window) return;
        Act(window, () => window.Exchange(order, item, slot), words: told => window.CurrentView is not { } after ? string.Empty
            // What the script of a thing printed stands behind the window's own line.
            : words(after) + (order is PadExchangeOrder.Take or PadExchangeOrder.Give or PadExchangeOrder.Wear && TypeOf(item) is not (SessionItemType.Gold or SessionItemType.Ammo) ? AreaInventoryHost.PrintedIn(told) : string.Empty));
        // The page itself tells what was taken and what stays; a line of the game about one of the things does not take its place.
        if (order == PadExchangeOrder.TakeAll) Answered();
    }

    public void Turn(bool next) { _companions = null; Client.TurnCompanion(next); }

    public void Leave() => Window?.Leave();

    protected override void Forget() { _forecasts.Clear(); _slots.Clear(); _companions = null; }
}
