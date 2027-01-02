using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of the logbook asks of the game and orders it.</summary>
public interface IPadLogbookPort
{
    /// <summary>The part of the logbook that is open, as the original's window has it; null while there is none.</summary>
    AreaLogbookView? View { get; }
    /// <summary>Opens a part, as a press on its tab does.</summary>
    void Choose(AreaLogbookTab tab);
    /// <summary>The messages the game keeps, the oldest first, and how many it has kept since its start, those that are gone too.</summary>
    IReadOnlyList<AreaMessageEntry> Messages { get; }
    int MessagesKept { get; }
    double Measure(string text, double size, bool heavy);
    /// <summary>How the player looks at the lists, kept among his settings and in no save.</summary>
    LogbookLook Kept { get; }
    void Keep(LogbookLook look);
}

/// <summary>
/// The logbook: its seven parts and the messages of the game, the list at the left and the open entry beside it. The colours and struck lines of the entries are those of <see cref="AreaLogbook"/>; beside each colour stands a word that
/// tells the same. The quests stand in four groups that fold, and the player sorts and filters them (<see cref="LogbookLook"/>); the parts that cannot be sorted keep the order of the game.
/// </summary>
public sealed class PadLogbookPage : IPadPage
{
    /// <summary>The part of the messages, after the seven of the logbook.</summary>
    public const int Messages = 7;
    public const string Open = "open", Sort = "sort", Filter = "filter";
    private const int Parts = Messages + 1;
    private const double ListWidth = 800, PanelLeft = 96 + ListWidth + 40, Side = 56, TitleSize = 28, TitleTop = 44, TextTop = 96, Indent = 28;
    private static readonly double[] TextSizes = [28, 26, 24];
    private static readonly PadBox Panel = new(PanelLeft, PadPageFrame.Top, 1824 - PanelLeft, PadPageFrame.Bottom - PadPageFrame.Top);

    /// <param name="Time">When it was written; a larger one is newer.</param>
    private sealed record Entry(PadListRow Row, string Title, string Text, long Time = 0, LogbookGroups Group = LogbookGroups.None, bool Achieved = false);

    private readonly IPadLogbookPort _logbook;
    private readonly PadPageFrame _frame;
    private readonly Func<IPadLayers> _layers;
    private readonly PadList[] _lists;
    private readonly PadParts _parts;
    // The messages are the pad's own part; the other seven are the game's to know. A part chosen with the mouse meanwhile takes their place.
    private bool _messages;
    private AreaLogbookTab _behind;
    private AreaLogbookView? _view;
    private IReadOnlyList<Entry> _entries = [];
    private PadLogbookFilterPage? _filter;
    private PadLogbookEntryPage? _large;

    public PadLogbookPage(IPadLogbookPort logbook, PadPageFrame frame, Func<IPadLayers> layers)
    {
        (_logbook, _frame, _layers) = (logbook, frame, layers);
        _lists = [.. Enumerable.Range(0, Parts).Select(part => new PadList(ListName(part), new(96, PadPageFrame.Top, ListWidth, PadPageFrame.Bottom - PadPageFrame.Top), "Nothing yet", Held))];
        _parts = new(Held, Focus);
    }

    public PadLayer Layer { get; } = PadPageFrame.Layer(PadTab.Logbook, parts: true, PadLayer.Row(Open, "Read it large", ControllerButtons.A), PadLayer.Row(Filter, "Filter", ControllerButtons.X), PadLayer.Row(Sort, "Sort", ControllerButtons.Y),
        PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B));

    private int Part => _messages ? Messages : (int)(_logbook.View?.Tab ?? AreaLogbookTab.Rumors);
    private bool Quests => Part == (int)AreaLogbookTab.Quests;
    private LogbookLook Look => _logbook.Kept;

    private string? Held() => _layers().Held(Layer.Id);
    private void Focus(string id) => _layers().SetFocus(Layer.Id, id);

    public IReadOnlyList<PadElement> Elements()
    {
        if (_logbook.View is not { } view) return [];
        _messages &= view.Tab == _behind;
        var part = Part;
        var entries = Shown();
        var rows = _lists[part].Elements([.. entries.Select(entry => entry.Row)], Quests && All().Count > 0 ? "The filter leaves nothing" : null);
        string[] names = [.. Enum.GetValues<AreaLogbookTab>().Select(view.HintFor), "Messages"];
        var elements = new List<PadElement>([.. _frame.Elements(PadTab.Logbook, names, part), .. rows, new("panel", PadElementKind.Panel, Panel) { Role = PadPaper.JournalRole, Part = (part + 1d) / (Parts + 1) }]);
        if ((entries.FirstOrDefault(entry => entry.Row.Id == _lists[part].Chosen) ?? entries.FirstOrDefault()) is { } open) elements.AddRange(Beside(open));
        return elements;
    }

    private Entry? At(string? focus) => Shown().FirstOrDefault(entry => entry.Row.Id == focus);

    public bool Can(string action, string? focus) => _logbook.View is not null && action switch
    {
        Open => Quests && At(focus) is not null, Filter => Quests, Sort => Order(Part) is not null, _ => true
    };

    public string Word(PromptEntry row, string? focus) => row.Id switch
    {
        Open when At(focus)?.Row.Head is PadHead.Open => "Fold", Open when At(focus)?.Row.Head is PadHead.Folded => "Unfold",
        Filter when Look.LeftOut != LogbookGroups.None => $"Filter: {PadLogbookQuests.Groups.Count(group => !Look.LeftOut.HasFlag(group.Group))} of {PadLogbookQuests.Groups.Count}",
        Sort when Order(Part) is { } order => "Sort: " + PadLogbookQuests.Short(order),
        _ => row.Text
    };

    public void Do(string action, string? focus)
    {
        if (_frame.Do(action)) return;
        switch (action)
        {
            case Open when At(focus) is { } entry:
                if (entry.Row.Head != PadHead.None) Keep(Look with { Folded = Look.Folded ^ entry.Group });
                else (_large ??= new(_layers(), _logbook.Measure)).Open(string.Join(", ", new[] { entry.Title, entry.Row.Detail }.Where(text => text.Length > 0)), entry.Text, entry.Row.Ink);
                return;
            case Filter: (_filter ??= new(() => Look, Keep, group => All().Count(entry => entry.Group == group), _layers())).Open(); return;
            case Sort when Order(Part) is { } order:
                var next = PadLogbookQuests.Orders[((int)order + 1) % PadLogbookQuests.Orders.Count];
                Keep((AreaLogbookTab)Part switch { AreaLogbookTab.Rumors => Look with { Rumors = next }, AreaLogbookTab.Quests => Look with { Quests = next }, _ => Look with { Messages = next } });
                _frame.Tell(PadLogbookQuests.Word(next));
                return;
            case not (PadPageFrame.PartBefore or PadPageFrame.PartAfter): return;
        }
        var to = _parts.Turn(Part, action == PadPageFrame.PartBefore ? -1 : 1, Parts);
        if (_messages = to == Messages) _behind = _logbook.View!.Tab;
        else _logbook.Choose((AreaLogbookTab)to);
    }

    public bool GoBack() { _frame.Leave(); return true; }

    // A quest whose group was folded or left out leads to the heading of its group, if that is there.
    private void Keep(LogbookLook look)
    {
        var was = At(Held());
        _logbook.Keep(look);
        if (was is not null && At(was.Row.Id) is null && Shown().FirstOrDefault(entry => entry.Group == was.Group && entry.Row.Head != PadHead.None) is { } heading) Focus(heading.Row.Id);
    }

    private LogbookOrder? Order(int part) => part switch { (int)AreaLogbookTab.Rumors => Look.Rumors, (int)AreaLogbookTab.Quests => Look.Quests, Messages => Look.Messages, _ => null };

    private IReadOnlyList<Entry> All() => _messages ? MessageEntries() : _logbook.View is { } view ? EntriesOf(view) : [];

    // The entries of the open part as they stand in its list, the quests under the headings of their groups.
    private IReadOnlyList<Entry> Shown()
    {
        var all = All();
        if (Order(Part) is not { } order) return all;
        Entry[] sorted = [.. PadLogbookQuests.Sorted(all.Where(entry => !Look.LeftOut.HasFlag(entry.Group) || entry.Group == LogbookGroups.None), order, entry => entry.Time, entry => entry.Row.Text)];
        if (!Quests || !Look.Grouped) return sorted;
        return [.. PadLogbookQuests.Groups.SelectMany(group =>
        {
            // What is achieved only waits to be told, so it stands first.
            Entry[] mine = [.. sorted.Where(entry => entry.Group == group.Group).OrderBy(entry => !entry.Achieved)];
            if (mine.Length == 0) return mine;
            var folded = Look.Folded.HasFlag(group.Group);
            var heading = new Entry(new($"{ListName(Part)} group {group.Group}", group.Name) { Detail = $"{mine.Length}", Head = folded ? PadHead.Folded : PadHead.Open }, $"{group.Name}, {mine.Length}", group.Tells, Group: group.Group);
            return [heading, .. folded ? [] : mine.Select(entry => entry with { Row = entry.Row with { Indent = Indent } })];
        })];
    }

    // What has the focus, or had it last: when and in what state, then its text, as large as the panel allows. A quest that is over is struck through in the list, not here, where it is read.
    private IEnumerable<PadElement> Beside(Entry entry)
    {
        var page = PadPaper.Journal(Panel);
        var (left, width) = (page.X + Side, page.Width - 2 * Side);
        var (top, heading) = (page.Y + TitleTop, entry.Row.Head != PadHead.None);
        if (entry.Title.Length > 0)
        {
            yield return new("open title", PadElementKind.Reading, new(left, top, width, TitleSize), entry.Title, TitleSize) { Strong = true, Detail = heading ? string.Empty : entry.Row.Detail, Ink = entry.Row.Ink, Role = PadPaper.InkRole };
            top = page.Y + TextTop;
        }
        var height = page.Bottom - 24 - top;
        var size = TextSizes.FirstOrDefault(size => PadPicture.TextHeight(entry.Text, width, size, false, _logbook.Measure) <= height, TextSizes[^1]);
        yield return new("open text", PadElementKind.Reading, new(left, top, width, height), entry.Text, size) { Ink = entry.Row.Ink, Role = PadPaper.InkRole, Struck = entry.Row.Struck && !Quests };
    }

    private IReadOnlyList<Entry> EntriesOf(AreaLogbookView view)
    {
        if (ReferenceEquals(view, _view)) return _entries;
        var seen = new Dictionary<int, int>();
        // The original's empty line between the kills and the injuries only parts its two columns.
        _entries = [.. view.Entries.Where(entry => AreaLogbook.Line(entry).Trim().Length > 0).Select(entry =>
        {
            var again = seen[entry.Number] = seen.GetValueOrDefault(entry.Number) + 1;
            var date = entry.Date.Trim();
            return new Entry(new($"{ListName((int)view.Tab)} {entry.Number}.{again}", OneLine(entry.Text.Length > 0 ? entry.Text : date))
            {
                Detail = Word(view.Tab, entry), Ink = Ink(entry.Style), Struck = Struck(entry.Style),
            }, date, entry.Text.Trim(), entry.TimestampMs, view.Tab == AreaLogbookTab.Quests ? PadLogbookQuests.Of(entry.Style) : LogbookGroups.None, entry.Achieved);
        })];
        _view = view;
        return _entries;
    }

    private Entry[] MessageEntries()
    {
        var kept = _logbook.Messages;
        return [.. Enumerable.Range(0, kept.Count).Select(age =>
        {
            var (message, number) = (kept[kept.Count - 1 - age], _logbook.MessagesKept - age);
            string[] lines = [.. new[] { message.Title, message.Line, message.Detail, message.SecondLine, message.Value }.Where(line => line.Trim().Length > 0)];
            return new Entry(new($"{ListName(Messages)} {number}", OneLine(string.Join(" ", lines)))
            {
                Detail = message.Kind switch { AreaMessageKind.Curse => "curse", AreaMessageKind.Blessing => "blessing", _ => string.Empty },
                Ink = message.Kind switch { AreaMessageKind.Curse => PadPicture.Red, AreaMessageKind.Blessing => PadPicture.Blue, _ => null },
            }, string.Empty, string.Join("\n", lines), number);
        })];
    }

    private static string ListName(int part) => part == Messages ? "message" : ((AreaLogbookTab)part).ToString();

    private static string OneLine(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>What the colour or the line through an entry tells, in a word. A quest has the game's own.</summary>
    private static string Word(AreaLogbookTab tab, AreaLogbookEntry entry) => entry.State ?? entry.Style switch
    {
        AreaLogbookStyle.Blessing => "blessing", AreaLogbookStyle.Curse => "curse",
        AreaLogbookStyle.Struck => tab == AreaLogbookTab.KillsInjuries ? "healed" : "settled",
        _ => string.Empty
    };

    private static bool Struck(AreaLogbookStyle style) => style is AreaLogbookStyle.Struck or AreaLogbookStyle.Completed or AreaLogbookStyle.Failed;

    private static PadColour? Ink(AreaLogbookStyle style) => style switch
    {
        AreaLogbookStyle.Active or AreaLogbookStyle.Blessing => PadPicture.Blue, AreaLogbookStyle.Completed => PadPicture.Green, AreaLogbookStyle.Failed or AreaLogbookStyle.Curse => PadPicture.Red, _ => null
    };
}
