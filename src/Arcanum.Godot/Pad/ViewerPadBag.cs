using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>The bag for its page on the pad: what its window shows and tells, and orders that go the way of the window's own requests.</summary>
internal sealed class ViewerPadBag(IViewerPadPagesHost client, PadPageFrame frame) : ViewerPadThings(client, frame), IPadBagPort
{
    private readonly Dictionary<string, SessionRepairForecast?> _forecasts = new(StringComparer.Ordinal);

    /// <summary>What the hero's turn knows of a throw.</summary>
    public required Func<PadTurnFromHere> ThrowNow { get; init; }

    public PadTurnFromHere Throw => ThrowNow();

    /// <summary>What the hero's turn knows of giving a thing to what waits for one.</summary>
    public required Func<string, PadTurnFromHere> GivingNow { get; init; }

    public PadTurnFromHere Giving(string item) => GivingNow(item);

    protected override IPadThingsWindow? Window => Client.Bag is { CurrentView.Holder: null } window ? window : null;

    public AreaItemUseFacts? UseFacts(string item) => Facts(item).Use;

    public SessionRepairForecast? RepairForecast(string item)
    {
        Fresh();
        if (!_forecasts.TryGetValue(item, out var forecast)) _forecasts[item] = forecast = Client.HeroItems.RepairForecast(item);
        return forecast;
    }

    public bool Fits(string item) => Client.HeroItems.Fits(item);

    public void Order(PadBagOrder order, string item, EquipmentSlot? slot = null, int? cell = null, Func<AreaInventoryView, AreaMoveAnswers, string>? words = null)
    {
        if (Client.Bag is not { } window) return;
        var answers = Client.HeroItems.Answers;
        answers.Begin();
        Repairs = order == PadBagOrder.Repair;
        Act(window, () => window.Order(order, item, slot, cell), words is null ? null : () => PadExchangeWords.WithPrinted(window.CurrentView is { } after ? words(after, answers) : PadUseWords.Closed(answers), answers));
        if (!Repairs) return;
        // The words above say more than the game's own line for it.
        Repairs = false;
        Answered();
    }

    /// <summary>A repair this page ordered is being made: the page tells what comes of it, so nothing else has to.</summary>
    internal bool Repairs { get; private set; }

    public void CancelChoice() => Client.Bag?.CancelPick();

    protected override string Posted(string message) => PadExchangeWords.WithPrinted(message, Client.HeroItems.Answers);

    protected override void Forget() => _forecasts.Clear();
}
