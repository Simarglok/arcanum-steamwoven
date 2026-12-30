using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Skills;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>An attempt that was made, by the pad or the mouse.</summary>
internal sealed record ViewerPocketAttempt(SessionPickPocketResult Result, string Item, bool Plant);

/// <summary>What the client holds of a picked pocket.</summary>
/// <param name="Chances">What the running game answers of an attempt ahead; another game has another one.</param>
/// <param name="Victim">Whose pocket the open window shows; null while none is open.</param>
/// <param name="Trying">An attempt was ordered and is not made yet.</param>
/// <param name="Last">The last attempt that was made.</param>
internal readonly record struct ViewerPocket(ActionChances? Chances, string? Victim, bool Trying, ViewerPocketAttempt? Last, bool InRound);

/// <summary>The pocket page's side of the client: the chances of the open window's things, attempts that are that window's own right releases, and what came of one, also when its window is gone by then.</summary>
internal sealed class ViewerPadPocket(IViewerPadPagesHost client, PadPageFrame frame) : ViewerPadExchange(client, frame, companions: false), IPadPocketPort
{
    private readonly PadPageFrame _frame = frame;
    private readonly Dictionary<(string Item, PickPocketDirection Direction), SessionActionChance?> _chances = [];
    private (string Npc, SessionPickPocketVictim? Facts)? _victim;
    // The attempt whose outcome was not told yet, and the answer that stood there before it.
    private (ActionChances Game, SessionPickPocketResult? Before, string Item, bool Plant, string Name, string Victim)? _attempt;

    protected override IPadExchangeWindow? Window => Client.Bag is { CurrentView: { Holder: not null, Steal: true } } window ? window : null;

    public bool Trying => Client.Pocket.Trying;

    public int? Points => Client.Pocket.InRound ? TurnBasedRules.UseItemCost : null;

    public SessionActionChance? Chance(string item, PickPocketDirection direction)
    {
        Fresh();
        if (Client.Pocket is not { Chances: { } chances, Victim: { } npc }) return null;
        if (_victim?.Npc != npc) { _chances.Clear(); _victim = (npc, Client.PocketVictim(npc)); }
        if (_victim is not { Facts: { } victim }) return null;
        if (!_chances.TryGetValue((item, direction), out var chance)) _chances[(item, direction)] = chance = chances.PickPocket(victim, direction, item, open: true);
        return chance;
    }

    public override void Order(PadExchangeOrder order, string item, Func<AreaInventoryView, AreaMoveAnswers, string> words, EquipmentSlot? slot = null)
    {
        if (order is not (PadExchangeOrder.Take or PadExchangeOrder.Plant)) { base.Order(order, item, words, slot); return; }
        if (Trying || Window is not { } window || Client.Pocket is not { Chances: { } game } pocket) return;
        var (plant, name) = (order == PadExchangeOrder.Plant, Facts(item).Told?.Name ?? string.Empty);
        _attempt = (game, pocket.Last?.Result, item, plant, name, Partner);
        // The window refuses at once what has no weight or room left; that is told now, and anything else when the attempt is made.
        Act(window, () => window.Exchange(order, item, slot), words: () => Trying ? string.Empty : PadPocketWords.Outcome(null, plant, name, Partner));
        if (Trying) Answered(); else if (ReferenceEquals(Client.Pocket.Last?.Result, pocket.Last?.Result)) _attempt = null;
    }

    /// <summary>Settles who tells what came of the attempt just made: <see cref="Follow"/>, when the pad ordered it and is still in hand; else its order is forgotten, so that whoever tells it now is the only one.</summary>
    public bool Tells(string item, bool plant, bool inHand)
    {
        if (_attempt is not { } attempt || (attempt.Item, attempt.Plant) != (item, plant) || !ReferenceEquals(Client.Pocket.Chances, attempt.Game)) return false;
        if (!inHand) _attempt = null;
        return inHand;
    }

    /// <summary>Tells what came of the attempt once it was made or given up; asked each frame.</summary>
    public void Follow()
    {
        if (_attempt is not { } attempt) return;
        var now = Client.Pocket;
        // Another game was loaded over it.
        if (!ReferenceEquals(now.Chances, attempt.Game)) { _attempt = null; return; }
        if (now.Trying) return;
        _attempt = null;
        var made = ReferenceEquals(now.Last?.Result, attempt.Before) ? null : now.Last;
        // The mouse ordered another attempt in its place, which the original's window tells.
        if (made is not null && (made.Item, made.Plant) != (attempt.Item, attempt.Plant)) return;
        _frame.Tell(PadPocketWords.Outcome(made?.Result, attempt.Plant, attempt.Name, attempt.Victim));
    }

    protected override void Forget() { base.Forget(); _chances.Clear(); _victim = null; }
}
