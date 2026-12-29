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

    /// <summary>The game menu with its options, and the list of saves. They lie outside the interface's modes.</summary>
    public const string Menu = "game menu", Saves = "saves";

    /// <summary>The main menu's other windows and the other panels that are no mode of the interface. What B does differs between them, so no prompt names it.</summary>
    public const string OutsidePanel = "panel";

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
/// The page of a screen that is not built yet, the world among them: the original's picture stands there and takes the presses as it always did, B too. A choice
/// of a target is no window and knew no way back on the pad, so its page is given one.
/// </summary>
/// <param name="canLeave">Whether the window lets B out now; null when it always does.</param>
/// <param name="leave">Goes back where the original's window does not do it itself.</param>
/// <param name="rows">What the pad does here beside the original's window.</param>
public class PadOriginalPage(string screen, Func<bool>? canLeave = null, Action? leave = null, params IReadOnlyList<PromptEntry> rows) : IPadPage
{
    public PadLayer Layer { get; } = new(screen, rows) { OriginalWindow = true, StickMovesFocus = false, MenuActs = screen != PadPages.OutsidePanel };
    public bool TakesBack => leave is not null;
    public IReadOnlyList<PadElement> Elements() => [];
    public virtual bool Can(string action, string? focus) => canLeave?.Invoke() ?? true;
    public virtual void Do(string action, string? focus) { }
    public bool GoBack() { leave?.Invoke(); return true; }

    /// <summary>The registry with the original's picture for every screen that is not in <paramref name="pages"/>.</summary>
    /// <param name="leaveChoice">Drops the choice of a target.</param>
    public static PadPages Pages(Action leaveChoice, params IEnumerable<IPadPage> pages)
    {
        string[] choices = [.. new[] { InterfaceMode.SpellTarget, InterfaceMode.SkillTarget, InterfaceMode.ItemTarget, InterfaceMode.FollowerOrder }.Select(PadPages.Of)];
        return new(screen => new PadOriginalPage(screen, screen == PadPages.OutsidePanel ? () => false : null, choices.Contains(screen) ? leaveChoice : null), pages);
    }
}
