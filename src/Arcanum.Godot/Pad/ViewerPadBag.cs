using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>The bag for its page on the pad: what its window shows and tells, and orders that go the way of the window's own requests.</summary>
internal sealed class ViewerPadBag(IViewerPadPagesHost client, PadPageFrame frame) : ViewerPadThings(client, frame), IPadBagPort
{
    private readonly Dictionary<string, SessionRepairForecast?> _forecasts = new(StringComparer.Ordinal);

    protected override IPadThingsWindow? Window => Client.Bag is { CurrentView.Holder: null } window ? window : null;

    public AreaItemUseFacts? UseFacts(string item) => Facts(item).Use;

    public SessionRepairForecast? RepairForecast(string item)
    {
        Fresh();
        if (!_forecasts.TryGetValue(item, out var forecast)) _forecasts[item] = forecast = Client.HeroItems.RepairForecast(item);
        return forecast;
    }

    public bool Fits(string item) => Client.HeroItems.Fits(item);

    public void Order(PadBagOrder order, string item, EquipmentSlot? slot = null, int? cell = null)
    {
        if (Client.Bag is not { } window) return;
        if (order == PadBagOrder.Choose) Client.HeroItems.ForgetChoiceNotice();
        // The window's line names the layout and counts the things.
        string Did() => window.Order(order, item, slot, cell) is var told && order == PadBagOrder.Arrange && told.Length > 0 && Client.Arranged is { } arranged ? PadBagPage.WordsOf(arranged) : told;
        // A choice that still waits was refused; its cursor notes why.
        Act(window, Did, order != PadBagOrder.Choose ? null : () => Client.HeroItems.Choosing ? Client.HeroItems.ChoiceNotice : string.Empty);
    }

    public void CancelChoice() => Client.Bag?.CancelPick();

    protected override void Forget() => _forecasts.Clear();
}
