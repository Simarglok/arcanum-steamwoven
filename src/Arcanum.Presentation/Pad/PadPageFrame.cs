using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The pages of the pad in the order LB and RB go through them. Spells and schematics stand under the tab of the character (<see cref="PadPageFrame.TabNames"/>).</summary>
public enum PadTab { Inventory, Character, Spells, Schematics, Logbook, Map, Rest, Fate }

/// <summary>What became of the wish to open a page.</summary>
public enum PadOpening
{
    Opened,
    /// <summary>The game opens it by itself in a moment, such as the map when the hero has ended the step.</summary>
    Waits,
    Refused,
}

/// <summary>What the frame of the pages asks of the game and orders it.</summary>
public interface IPadPagesPort
{
    /// <summary>Opens the page's window through the opener its key uses; no other page is open then.</summary>
    /// <returns>With a refusal, or a page that waits, the reason in words; empty when there is none to tell.</returns>
    (PadOpening Opening, string Why) Open(PadTab tab);
    /// <summary>Closes the page's window as its key does.</summary>
    void Close(PadTab tab);
    /// <summary>Why no page can be opened now, whichever it is, such as the turn of another; null when one can.</summary>
    string? Refusal { get; }
    /// <summary>The pane of spells is shown. It is no mode of the interface, so the frame asks.</summary>
    bool SpellsShown { get; }
    /// <summary>A running clock.</summary>
    double Seconds { get; }
    double Measure(string text, double size, bool heavy);
}

/// <summary>
/// The frame of the pages: the tabs, LB and RB through them, View to leave. Which page is open is the game's to know (<see cref="Screen"/>); the frame remembers only
/// the last one for the next time. A page that refuses says why, and the frame goes on to the next one.
/// </summary>
public sealed class PadPageFrame(IPadPagesPort game)
{
    public const string Before = "page before", After = "page after", Close = "close", PartBefore = "part before", PartAfter = "part after";
    // The action of a finger on a tab, with its number.
    private const string Tab = "tab ";

    /// <summary>The text of the tabs and of the parts.</summary>
    public const double TabText = 24;
    /// <summary>Where the parts of a page and the page itself begin; the line of prompts is below <see cref="Bottom"/>.</summary>
    public const double PartsTop = 130, Top = 208, Bottom = 946;
    private const double Left = 96, Width = 1728, TabsTop = 54, TabHeight = 56, SignWidth = 68, NoticeSeconds = 5;
    private const int PageCount = 8;
    private static readonly PadTab[] Upper = [PadTab.Inventory, PadTab.Character, PadTab.Logbook, PadTab.Map, PadTab.Rest, PadTab.Fate];
    /// <summary>The role of the line between two names.</summary>
    public const string Divider = "divider";
    private const double DividerWidth = 9, DividerShorter = 12;

    private static readonly string[] Screens =
    [
        PadPages.Of(InterfaceMode.Inventory), PadPages.Of(InterfaceMode.Character), PadPages.Spells, PadPages.Of(InterfaceMode.Schematic), PadPages.Of(InterfaceMode.Logbook),
        PadPages.Of(InterfaceMode.WorldMap), PadPages.Of(InterfaceMode.Sleep), PadPages.Fate,
    ];

    private PadTab _last;
    private bool _spells;
    private string _notice = string.Empty;
    private double _until;

    /// <summary>The rows of every page: LB, RB and View.</summary>
    public static IReadOnlyList<PromptEntry> Rows { get; } =
        [PadLayer.Row(Before, "Previous page", ControllerButtons.LB), PadLayer.Row(After, "Next page", ControllerButtons.RB), PadLayer.Row(Close, "Close", ControllerButtons.View)];

    /// <summary>The rows of a page with parts: LT and RT.</summary>
    public static IReadOnlyList<PromptEntry> PartRows { get; } =
        [PadLayer.Row(PartBefore, "Previous part", PromptTrigger.Left), PadLayer.Row(PartAfter, "Next part", PromptTrigger.Right)];

    /// <summary>The layer of a page the pad draws. The signs of the frame stand at its tabs, so no prompt names them.</summary>
    public static PadLayer Layer(PadTab tab, bool parts, params IReadOnlyList<PromptEntry> rows) => new(ScreenOf(tab), [.. rows, .. Rows, .. parts ? PartRows : []])
    {
        // A journey over the map is the passing of time itself: there the game's own window tells whether the world stands (AreaPadPause).
        CoversWorld = true, StopsWorld = tab != PadTab.Map, Unnamed = [Before, After, Close, PartBefore, PartAfter],
    };

    public static string ScreenOf(PadTab tab) => Screens[(int)tab];

    /// <summary>The page a screen is; null when it is none.</summary>
    public static PadTab? TabOf(string screen) => screen == PadPages.TownMap ? PadTab.Map : Array.IndexOf(Screens, screen) is >= 0 and var at ? (PadTab)at : null;

    /// <summary>The page that is open, else the last one that was.</summary>
    public PadTab Last => _last;

    /// <summary>What the last page that refused said, for some seconds; null when nothing.</summary>
    public string? Notice => _notice.Length > 0 && game.Seconds < _until ? _notice : null;

    /// <summary>The screen the pad shows for the one of the game. The pane of spells lies in the world, so only the frame knows that it is a page now; any window over it ends that.</summary>
    public string Screen(string screen)
    {
        _spells &= game.SpellsShown && screen is PadLayer.World or PadPages.Menu or PadPages.PlayMenu or PadPages.Options or PadPages.Saves or PadPages.OutsidePanel;
        if (_spells && screen == PadLayer.World) screen = PadPages.Spells;
        if (TabOf(screen) is { } tab) _last = tab;
        return screen;
    }

    /// <summary>View in the world: the last page.</summary>
    public void Open() { if (!Refused()) Go(_last, 1, PageCount); }

    /// <summary>Back to a page that the game closed for a window of its own, such as the bag for a letter. When it refuses, the world stays with the reason.</summary>
    public void Return(PadTab tab) { if (!Refused()) Go(tab, 1, 1); }

    /// <summary>View and B on a page: back to the world.</summary>
    public void Leave() => Shut(_last);

    /// <summary>The action leaves the page: a button of the frame, or a finger on a tab.</summary>
    public static bool Leads(string action) { ArgumentNullException.ThrowIfNull(action); return action is Before or After or Close || action.StartsWith(Tab, StringComparison.Ordinal); }

    /// <summary>The buttons of the frame on an open page; false when the action is not one of them.</summary>
    public bool Do(string action)
    {
        switch (action)
        {
            case Before: Turn(-1); return true;
            case After: Turn(1); return true;
            case Close: Leave(); return true;
            default:
                if (!action.StartsWith(Tab, StringComparison.Ordinal) || !int.TryParse(action.AsSpan(Tab.Length), out var tab)) return false;
                To((PadTab)tab);
                return true;
        }
    }

    private void Turn(int step)
    {
        // Asked before the page is closed: it could not be opened again either.
        if (Refused()) return;
        Shut(_last);
        // When every other page refuses, the last try is the page that was open.
        Go(Next(_last, step), step, PageCount);
    }

    // A finger on a tab: that page and no other. When it refuses, the open one stays with the reason.
    private void To(PadTab tab)
    {
        if (tab == _last || Refused()) return;
        var before = _last;
        Shut(before);
        if (Go(tab, 1, 1)) return;
        var why = _notice;
        Go(before, 1, 1);
        Tell(why);
    }

    private static PadTab Next(PadTab tab, int step) => (PadTab)(((int)tab + step + PageCount) % PageCount);

    private void Shut(PadTab tab)
    {
        if (tab == PadTab.Spells) _spells = false;
        game.Close(tab);
    }

    private bool Go(PadTab tab, int step, int tries)
    {
        var refusals = new List<string>();
        for (; tries > 0; tries--, tab = Next(tab, step))
        {
            var (opening, why) = game.Open(tab);
            if (opening == PadOpening.Refused) { refusals.Add($"{tab}: {(why.Length > 0 ? why : "cannot be opened now")}"); continue; }
            if (why.Length > 0) refusals.Add($"{tab}: {why}");
            _last = tab;
            _spells = tab == PadTab.Spells && opening == PadOpening.Opened;
            break;
        }
        // No more than the line can hold; with eight refusals the first two tell enough.
        Tell(string.Join(" · ", refusals.Take(2)));
        return tries > 0;
    }

    private bool Refused()
    {
        if (game.Refusal is not { } why) return false;
        Tell(why);
        return true;
    }

    /// <summary>What a page tells beside the prompts for some seconds, such as why the game refused; empty takes the last away.</summary>
    public void Tell(string text) => (_notice, _until) = (text, game.Seconds + NoticeSeconds);

    /// <summary>The line of the tabs with LB and RB at its ends and, for a page with parts, their line with LT and RT.</summary>
    /// <param name="parts">The names of the parts; empty for a page without.</param>
    /// <param name="part">The part that is open.</param>
    public IReadOnlyList<PadElement> Elements(PadTab tab, IReadOnlyList<string> parts, int part)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return [.. Tabs(tab), .. parts.Count == 0 ? [] : Parts(parts, part)];
    }

    // Until they are parts of the character's page (#7034), the spells and the schematics are pages of their own under its tab, which then has their name.
    private static PadTab HeadOf(PadTab tab) => tab is PadTab.Spells or PadTab.Schematics ? PadTab.Character : tab;

    /// <summary>The names of the six tabs while this page is open, and which of them is the open one.</summary>
    public static (IReadOnlyList<string> Names, int Open) TabNames(PadTab tab) => ([.. Upper.Select(page => (page == HeadOf(tab) ? tab : page).ToString())], Array.IndexOf(Upper, HeadOf(tab)));

    /// <summary>The line of the tabs alone.</summary>
    public IEnumerable<PadElement> Tabs(PadTab tab)
    {
        var (names, open) = TabNames(tab);
        // The tab of the three has the width of the longest name, so no tab moves when one of the others is open.
        double Wide(string text, double size, bool heavy) => HeadOf(Enum.Parse<PadTab>(text)) == PadTab.Character
            ? Enum.GetValues<PadTab>().Where(page => HeadOf(page) == PadTab.Character).Max(page => game.Measure(page.ToString(), size, heavy)) : game.Measure(text, size, heavy);
        return Strip("tab", new(Left, TabsTop, Width, TabHeight), names, open, ControllerButtons.LB, ControllerButtons.RB, PromptTrigger.None, PromptTrigger.None, Wide)
            .Select((element, i) => i == 0 || i > Upper.Length ? element : element with { Tap = new(Action: Tab + (int)Upper[i - 1]) });
    }

    /// <summary>The line of the parts alone.</summary>
    public IEnumerable<PadElement> Parts(IReadOnlyList<string> parts, int part) => Strip("part", new(Left, PartsTop, Width, TabHeight), parts, part, ControllerButtons.None, ControllerButtons.None, PromptTrigger.Left, PromptTrigger.Right, game.Measure);

    /// <summary>Names in one line where the parts of a page stand, with LB and RB at its ends, for a page that is no tab.</summary>
    /// <param name="open">The one that is shown.</param>
    public IReadOnlyList<PadElement> Names(IReadOnlyList<(string Name, bool Grey)> names, int open) =>
        [.. Strip("name", new(Left, PartsTop, Width, TabHeight), [.. names.Select(one => one.Name)], open, ControllerButtons.LB, ControllerButtons.RB, PromptTrigger.None, PromptTrigger.None, game.Measure, i => names[i].Grey)];

    // One line of names with a button at each end; a finger on a name is as many presses of its button as it is away, those that cannot be opened being passed over. The names share the width by their length. The open one is a plate, heavy and with a light border.
    internal static IEnumerable<PadElement> Strip(string id, PadBox line, IReadOnlyList<string> names, int open, ControllerButtons before, ControllerButtons after, PromptTrigger left, PromptTrigger right, PadMeasure measure, Func<int, bool>? grey = null)
    {
        const double gap = 6;
        var widths = names.Select(name => measure(name, TabText, true) + 2 * PadPicture.Padding).ToArray();
        var free = (line.Width - 2 * SignWidth - gap * (names.Count + 1) - widths.Sum()) / names.Count;
        var x = line.X;
        yield return Sign(id + " before", x, before, left);
        x += SignWidth + gap;
        var entries = new List<PadElement>(names.Count);
        for (var i = 0; i < names.Count; i++)
        {
            var width = widths[i] + free;
            var (off, back) = (grey?.Invoke(i) == true, i < open);
            var times = off ? 0 : Enumerable.Range(Math.Min(i, open), Math.Abs(i - open)).Select(at => back ? at : at + 1).Count(at => grey?.Invoke(at) != true);
            entries.Add(new($"{id} {i}", i == open ? PadElementKind.Entry : PadElementKind.Label, new(x, line.Y, width, line.Height), names[i], TabText) { Strip = id, Centred = true, TakesFocus = false, Marked = i == open, Grey = off, Tap = times == 0 ? null : new(Button: back ? before : after, Trigger: back ? left : right, Times: times) });
            yield return entries[i];
            x += width + gap;
        }
        yield return Sign(id + " after", x, after, right);
        foreach (var divider in Dividers(id, entries)) yield return divider;

        PadElement Sign(string name, double at, ControllerButtons button, PromptTrigger trigger) => new(name, PadElementKind.Label, new(at, line.Y, SignWidth, line.Height)) { Button = button, Trigger = trigger, Strip = id, Centred = true };
    }

    /// <summary>The thin upright lines of one line of names: in the middle of the gap between two neighbours, shorter than they are above and below, and none beside the open one. The one rule for them at every size of the text (<see cref="PadGrowth"/>).</summary>
    /// <param name="names">The names alone, from left to right.</param>
    internal static IEnumerable<PadElement> Dividers(string id, IReadOnlyList<PadElement> names) => names.Zip(names.Skip(1), (left, right) => (Left: left, Right: right)).Select((pair, i) => (pair.Left, pair.Right, At: i)).Where(pair => !pair.Left.Marked && !pair.Right.Marked)
        .Select(pair => new PadElement($"{id} divider {pair.At}", PadElementKind.Label, new((pair.Left.Box.Right + pair.Right.Box.X - DividerWidth) / 2, pair.Left.Box.Y + DividerShorter, DividerWidth, pair.Left.Box.Height - 2 * DividerShorter)) { Strip = id, Role = Divider });
}

/// <summary>The parts of a page on LT and RT: each keeps its own focus.</summary>
/// <param name="held">The element that has the focus of the page now.</param>
/// <param name="focus">Puts the focus of the page on an element.</param>
public sealed class PadParts(Func<string?> held, Action<string> focus)
{
    private readonly Dictionary<int, string> _held = [];

    /// <summary>The part <paramref name="step"/> after one of <paramref name="count"/>, round at the ends. Its focus is where it was left.</summary>
    public int Turn(int from, int step, int count)
    {
        if (held() is { } now) _held[from] = now;
        var to = (from + step + count) % count;
        if (_held.TryGetValue(to, out var then)) focus(then);
        return to;
    }
}
