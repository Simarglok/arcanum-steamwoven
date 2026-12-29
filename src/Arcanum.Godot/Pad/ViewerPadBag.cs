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
    // What the script of the thing in focus printed, until it is told: the answer to an act comes first. And whether what is told now came so: that goes when the focus goes to another thing.
    private string? _words;
    private bool _toldOfLook;
    // The act asked how many; what came of it is told when the question is gone.
    private bool _asked;

    /// <summary>A running clock.</summary>
    public required Func<double> Seconds { get; init; }

    public AreaInventoryView? View
    {
        get
        {
            if (client.Bag?.CurrentView is not { Holder: null } view) { (_looked, _words, _asked) = (default, null, false); return null; }
            if (_asked && client.Bag is { Asking: false } answered) { _asked = false; frame.Tell(answered.Told); }
            if (Seconds() < _until && client.MessageLog.LastPosted is { } posted && !ReferenceEquals(posted, _before)) { (_until, _toldOfLook) = (0, false); frame.Tell(posted.Title); }
            if (_words is { } words && Seconds() >= _until && frame.Notice is null) { (_words, _toldOfLook) = (null, true); frame.Tell(words); }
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
            LookAway();
            var last = client.MessageLog.LastPosted;
            _looked = (item, opening, client.HeroItems.Describe(item, examine: true) is not null);
            var posted = client.MessageLog.LastPosted;
            _words = ReferenceEquals(posted, last) ? null : posted?.Title;
            // The words of a look are no answer to the act before it.
            if (_words is not null && ReferenceEquals(_before, last)) _before = posted;
        }
        return focused && !_looked.Told ? null : Facts(item).Told;
    }

    public void LookAway()
    {
        if (_toldOfLook) frame.Tell(string.Empty);
        (_looked, _words, _toldOfLook) = (default, null, false);
    }

    public AreaItemUseFacts? UseFacts(string item) => Facts(item).Use;

    public SessionRepairForecast? RepairForecast(string item)
    {
        Fresh();
        if (!_forecasts.TryGetValue(item, out var forecast)) _forecasts[item] = forecast = client.HeroItems.RepairForecast(item);
        return forecast;
    }

    public bool Fits(string item) => client.HeroItems.Fits(item);

    public void Order(PadBagOrder order, string item, EquipmentSlot? slot = null, int? cell = null)
    {
        if (client.Bag is not { } window) return;
        (_before, _until, _toldOfLook, _words) = (client.MessageLog.LastPosted, Seconds() + Answers, false, null);
        var chooses = order == PadBagOrder.Choose;
        if (chooses) client.HeroItems.ForgetChoiceNotice();
        var told = window.Order(order, item, slot, cell);
        // The window's line names the layout and counts the things.
        if (order == PadBagOrder.Arrange && told.Length > 0 && client.Arranged is { } arranged) told = PadBagPage.WordsOf(arranged);
        // The question stands there itself.
        if (_asked = window.IsOpen && window.Asking) told = string.Empty;
        // A choice that still waits was refused; its cursor notes why.
        if (window.IsOpen) frame.Tell(told.Length == 0 && chooses && client.HeroItems.Choosing ? client.HeroItems.ChoiceNotice : told);
    }

    public void CancelChoice() => client.Bag?.CancelPick();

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
