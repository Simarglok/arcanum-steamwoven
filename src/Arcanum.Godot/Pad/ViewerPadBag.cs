using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>
/// The bag for its page on the pad: what its window shows and tells, and orders that go the way of the window's own requests. What the game answers stands beside the prompts: its own message
/// where it posts one, else what the act wrote into the window's status line.
/// </summary>
internal sealed class ViewerPadBag(IViewerPadPagesHost client, PadPageFrame frame) : IPadBagPort
{
    // How long a message of the game counts as its answer; it is posted some frames after the act.
    private const double Answers = 1;

    private readonly Dictionary<string, SessionItemType?> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (AreaItemDescription? Told, AreaItemUseFacts? Use)> _facts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SessionRepairForecast?> _forecasts = new(StringComparer.Ordinal);
    private (GameSessionVersion, GameRules)? _factsOf;
    private (string? Item, int Opening, bool Told) _looked;
    private AreaMessageEntry? _before;
    private double _until;

    /// <summary>A running clock.</summary>
    public required Func<double> Seconds { get; init; }

    public AreaInventoryView? View
    {
        get
        {
            if (client.Bag?.CurrentView is not { Holder: null } view) { _looked = default; return null; }
            if (Seconds() < _until && client.MessageLog.LastPosted is { } posted && !ReferenceEquals(posted, _before)) { _until = 0; frame.Tell(posted.Title); }
            return view;
        }
    }

    public AreaInventoryTexts Texts => client.Bag!.Texts;

    public SessionItemType? TypeOf(string item)
    {
        Fresh();
        if (!_types.TryGetValue(item, out var type)) _types[item] = type = client.HeroItems.KindOf(item)?.Type;
        return type;
    }

    public AreaItemDescription? Describe(string item, bool focused)
    {
        if (focused && client.Bag is { Openings: var opening } && (_looked.Item, _looked.Opening) != (item, opening))
        {
            // The examine script of a thing runs once when the focus comes to it, anew after each opening of the bag, and what it prints is told.
            Await();
            _looked = (item, opening, client.HeroItems.Describe(item, examine: true) is not null);
        }
        return focused && !_looked.Told ? null : Facts(item).Told;
    }

    public AreaItemUseFacts? UseFacts(string item) => Facts(item).Use;

    public SessionRepairForecast? RepairForecast(string item)
    {
        Fresh();
        if (!_forecasts.TryGetValue(item, out var forecast)) _forecasts[item] = forecast = client.HeroItems.RepairForecast(item);
        return forecast;
    }

    public bool Fits(string item) => client.HeroItems.Fits(item);

    public void Order(PadBagOrder order, string item, EquipmentSlot? slot = null)
    {
        if (client.Bag is not { } window) return;
        Await();
        var chooses = order == PadBagOrder.Choose;
        if (chooses) client.HeroItems.ChoiceNotice = string.Empty;
        var told = window.Order(order, item, slot);
        // A choice that still waits was refused; its cursor notes why.
        if (window.IsOpen) frame.Tell(told.Length == 0 && chooses && client.HeroItems.Choosing ? client.HeroItems.ChoiceNotice : told);
    }

    public void CancelChoice() => client.Bag?.CancelPick();

    private void Await() => (_before, _until) = (client.MessageLog.LastPosted, Seconds() + Answers);

    private (AreaItemDescription? Told, AreaItemUseFacts? Use) Facts(string item)
    {
        Fresh();
        if (!_facts.TryGetValue(item, out var facts)) _facts[item] = facts = (client.HeroItems.Describe(item, examine: false), client.HeroItems.UseFacts(item));
        return facts;
    }

    // The answers of one state of the game.
    private void Fresh()
    {
        if (_factsOf == client.HeroItems.Version) return;
        _factsOf = client.HeroItems.Version;
        _facts.Clear(); _types.Clear(); _forecasts.Clear();
    }
}
