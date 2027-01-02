using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// The page of each screen, by the id of its layer: the world, a mode of the interface (<see cref="Of"/>) or a panel outside its stack. A new page or another
/// layout of one is one entry here. A screen without an entry shows the original's window.
/// </summary>
public sealed class PadPages
{
    private readonly Dictionary<string, IPadPage> _pages = new(StringComparer.Ordinal);
    private readonly Func<string, IPadPage> _original;

    /// <param name="original">Makes the page of a screen that has none.</param>
    public PadPages(Func<string, IPadPage> original, params IEnumerable<IPadPage> pages)
    {
        _original = original ?? throw new ArgumentNullException(nameof(original));
        ArgumentNullException.ThrowIfNull(pages);
        foreach (var page in pages) if (!_pages.TryAdd(page.Layer.Id, page)) throw new ArgumentException($"two pages for '{page.Layer.Id}'", nameof(pages));
    }

    /// <summary>The main menu, the menu in play, the options and the list of saves. They lie outside the interface's modes.</summary>
    public const string Menu = "game menu", PlayMenu = "menu in play", Options = "options", Saves = "saves";

    /// <summary>A movie, and the slides of the hero's death, of the end of the game and of the credits (<see cref="PadShowPage"/>).</summary>
    public const string Movie = "movie", Slides = "slides";

    /// <summary>The panels that are no mode of the interface and no page. What B does differs between them, so no prompt names it.</summary>
    public const string OutsidePanel = "panel";

    /// <summary>The pages the game knows no mode for: the Fate Points window, and the pane of spells while the pad opened it as a page.</summary>
    public const string Fate = "fate", Spells = "spells";

    /// <summary>The bag while a spell or an item waits for a thing in it.</summary>
    public const string BagChoice = "bag choice";

    /// <summary>The window of trade while it shows the belongings of a companion of the hero, where nothing has a price.</summary>
    public const string Belongings = "belongings";

    /// <summary>The window of trade in the shop before a new game, over the main menu.</summary>
    public const string Shop = "opening shop";

    /// <summary>A window with things that shows its list for developers, because the art of the original does not read. It takes the presses itself.</summary>
    public const string PlainWindow = "plain window";

    /// <summary>The map while it shows the town the hero stands in: the same window of the game as the map of the land.</summary>
    public const string TownMap = "town map";

    /// <summary>The choice of a target in the world, whatever it is for: a spell, an item, a skill, an order or the thing in the hand (<see cref="PadChoicePage"/>).</summary>
    public const string Choice = "choice";

    /// <summary>The editor of a new character, a window of the main menu.</summary>
    public const string NewCharacter = "new character";

    /// <summary>The world while a round of a turn-based fight runs (<see cref="PadTurnPage"/>).</summary>
    public const string Turn = "turn";

    /// <summary>The id of a mode's screen.</summary>
    public static string Of(InterfaceMode mode) => mode == InterfaceMode.Game ? PadLayer.World : "mode " + mode;

    public IPadPage this[string screen]
    {
        get
        {
            if (!_pages.TryGetValue(screen, out var page)) _pages[screen] = page = _original(screen);
            return page;
        }
    }

    public IReadOnlyCollection<IPadPage> All => _pages.Values;
}

/// <summary>
/// The page of a screen that is not built yet: the original's picture stands there and takes the presses as it always did, B too. A choice
/// of a target is no window and knew no way back on the pad, so its page is given one.
/// </summary>
/// <param name="canLeave">Whether the window lets B out now; null when it always does.</param>
/// <param name="leave">Goes back where the original's window does not do it itself.</param>
/// <param name="frame">The frame of the pages when the screen is one of them: LB, RB and View act over the original's window too.</param>
public sealed class PadOriginalPage(string screen, Func<bool>? canLeave = null, Action? leave = null, PadPageFrame? frame = null) : IPadPage
{
    public PadLayer Layer { get; } = new(screen, frame is null ? [] : PadPageFrame.Rows)
    {
        OriginalWindow = true, StickMovesFocus = false, MenuActs = screen != PadPages.OutsidePanel, StopsWorld = screen == PadPages.Spells,
        // The choice of a target lies in the world; the pages of the frame need the original's strips or cover the world.
        ShowsHud = leave is not null && frame is null,
    };
    public bool TakesBack => leave is not null;
    public IReadOnlyList<PadElement> Elements() => [];
    public bool Can(string action, string? focus) => canLeave?.Invoke() ?? true;
    public void Do(string action, string? focus) => frame?.Do(action);
    public bool GoBack() { leave?.Invoke(); return true; }

    /// <summary>The registry with the original's picture for every screen that is not in <paramref name="pages"/>.</summary>
    /// <param name="leaveChoice">Drops the choice of a target.</param>
    /// <param name="frame">The frame of the pages; null where there is none.</param>
    public static PadPages Pages(Action leaveChoice, PadPageFrame? frame, params IEnumerable<IPadPage> pages)
    {
        string[] choices = [.. new[] { InterfaceMode.SpellTarget, InterfaceMode.SkillTarget, InterfaceMode.ItemTarget, InterfaceMode.FollowerOrder }.Select(PadPages.Of)];
        // The Fate Points window and the pane of spells do not hear B themselves.
        return new(screen => new PadOriginalPage(screen, screen == PadPages.OutsidePanel ? () => false : null,
            choices.Contains(screen) ? leaveChoice : screen is PadPages.Fate or PadPages.Spells ? frame is null ? null : frame.Leave : null, PadPageFrame.TabOf(screen) is null ? null : frame), pages);
    }
}
