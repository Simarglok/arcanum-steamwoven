using Arcanum.Presentation;
using Arcanum.Presentation.Pad;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

/// <summary>What the pad asks of a window with things and orders in it, the one of the bag and of a search or the one of trade.</summary>
internal interface IPadThingsWindow
{
    bool IsOpen { get; }
    /// <summary>The window asks how many of a pile go.</summary>
    bool Asking { get; }
    /// <summary>What the open window shows; null while it is closed.</summary>
    AreaInventoryView? CurrentView { get; }
    /// <summary>The texts of the window's lines.</summary>
    AreaInventoryTexts Texts { get; }
    /// <summary>How often the window was opened.</summary>
    int Openings { get; }
    /// <summary>What stands in the status line.</summary>
    string Told { get; }
    /// <summary>The press on the window's own way out.</summary>
    void Leave();
}

/// <summary>A window two sides exchange things in.</summary>
internal interface IPadExchangeWindow : IPadThingsWindow
{
    /// <summary>An order of the exchange screen: the request the same act makes with the mouse.</summary>
    /// <returns>What the act wrote into the status line; empty when it wrote nothing.</returns>
    string Exchange(PadExchangeOrder order, string item, Arcanum.Simulation.Equipment.EquipmentSlot? slot);
}

/// <summary>
/// What the game tells of the things in an open window, for a page of the pad, and how the answers to its orders stand beside the prompts: the game's own message where it posts one, else what the
/// act wrote into the window's status line.
/// </summary>
internal abstract class ViewerPadThings(IViewerPadPagesHost client, PadPageFrame frame) : IPadThingsPort
{
    // How long a message of the game counts as its answer; it is posted some frames after the act.
    private const double Answers = 1;

    private readonly Dictionary<string, SessionItemType?> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (AreaItemDescription? Told, AreaItemUseFacts? Use)> _facts = new(StringComparer.Ordinal);
    private (GameSessionVersion, GameRules)? _factsOf;
    private (string? Item, int Opening, bool Told) _looked;
    private AreaMessageEntry? _before;
    private double _until;
    // What the script of the thing in focus printed, until it is told: the answer to an act comes first. And whether what is told now came so: that goes when the focus goes to another thing.
    private string? _words;
    private bool _toldOfLook;
    // The act asked how many; what came of it is told when the question is gone.
    private bool _asked;
    // What the player is told of the last act in place of the status line.
    private Func<string>? _telling;

    protected IViewerPadPagesHost Client { get; } = client;

    /// <summary>A running clock.</summary>
    public required Func<double> Seconds { get; init; }

    /// <summary>The window while it is this page's; else null.</summary>
    protected abstract IPadThingsWindow? Window { get; }

    /// <summary>What answers about the things in the window.</summary>
    protected virtual IViewerThingFacts Items => Client.HeroItems;

    public AreaInventoryView? View
    {
        get
        {
            if (Window is not { CurrentView: { } view } window) { (_looked, _words, _asked, _telling) = (default, null, false, null); return null; }
            // What the game posts while the question stands is no answer to it; what it posts once it is answered is.
            if (_asked && window.Asking) _before = Client.MessageLog.LastPosted;
            else if (_asked) { (_asked, _until) = (false, Seconds() + Answers); frame.Tell(_telling?.Invoke() ?? window.Told); _telling = null; }
            if (Seconds() < _until && Client.MessageLog.LastPosted is { } posted && !ReferenceEquals(posted, _before)) { (_until, _toldOfLook) = (0, false); frame.Tell(Posted(posted.Title)); }
            if (_words is { } words && Seconds() >= _until && frame.Notice is null) { (_words, _toldOfLook) = (null, true); frame.Tell(words); }
            return view;
        }
    }

    public AreaInventoryTexts Texts => Window!.Texts;

    public SessionItemType? TypeOf(string item)
    {
        Fresh();
        if (!_types.TryGetValue(item, out var type)) _types[item] = type = Items.KindOf(item)?.Type;
        return type;
    }

    public AreaItemDescription? Describe(string item, bool focused)
    {
        if (focused && Window is { Openings: var opening } && (_looked.Item, _looked.Opening) != (item, opening))
        {
            // The examine script of a thing runs once when the focus comes to it, anew after each opening of the window, and what it prints is told.
            LookAway();
            var last = Client.MessageLog.LastPosted;
            _looked = (item, opening, Items.Describe(item, examine: true) is not null);
            var posted = Client.MessageLog.LastPosted;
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

    /// <summary>An order to the window, and the answer to it.</summary>
    /// <param name="words">What is told in place of the line the act wrote.</param>
    protected void Act(IPadThingsWindow window, Func<string> act, Func<string>? words = null)
    {
        (_before, _until, _toldOfLook, _words) = (Client.MessageLog.LastPosted, Seconds() + Answers, false, null);
        var told = act();
        // The question stands there itself.
        if (_asked = window.IsOpen && window.Asking) told = string.Empty;
        // Kept no longer than the question: the words may hold the window's game.
        _telling = _asked ? words : null;
        if (window.IsOpen) frame.Tell(_asked ? string.Empty : words?.Invoke() ?? told);
        // An act that closed the window is told over what comes then, unless the game posted its own message, which stands there itself.
        else if (ReferenceEquals(Client.MessageLog.LastPosted, _before) && words?.Invoke() is { Length: > 0 } last) frame.Tell(last);
    }

    /// <summary>What is told when the game posted a message about the last act.</summary>
    protected virtual string Posted(string message) => message;

    /// <summary>What was told of the last act is the answer: no message of the game is awaited for it.</summary>
    protected void Answered() => _until = 0;

    protected (AreaItemDescription? Told, AreaItemUseFacts? Use) Facts(string item)
    {
        Fresh();
        if (!_facts.TryGetValue(item, out var facts)) _facts[item] = facts = (Items.Describe(item, examine: false), Items.UseFacts(item));
        return facts;
    }

    // The answers of one state of the game.
    protected void Fresh()
    {
        if (_factsOf == Items.Version) return;
        _factsOf = Items.Version;
        _facts.Clear(); _types.Clear();
        Forget();
    }

    /// <summary>The state of the game changed: answers kept for the last one go.</summary>
    protected abstract void Forget();
}
