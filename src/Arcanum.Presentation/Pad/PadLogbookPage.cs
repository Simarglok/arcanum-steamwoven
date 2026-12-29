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
}

/// <summary>
/// The logbook: its seven parts and the messages of the game, the list at the left and the open entry beside it. The entries, their order, colours and struck lines are
/// those of <see cref="AreaLogbook"/>; beside each colour stands a word that tells the same.
/// </summary>
/// <param name="held">The element that has the focus of the page now.</param>
/// <param name="focus">Puts the focus of the page on an element.</param>
public sealed class PadLogbookPage(IPadLogbookPort logbook, PadPageFrame frame, Func<string?> held, Action<string> focus) : IPadPage
{
    /// <summary>The part of the messages, after the seven of the logbook.</summary>
    public const int Messages = 7;
    private const int Parts = Messages + 1;
    private const double ListWidth = 800, PanelLeft = 96 + ListWidth + 40, Side = 32, TitleSize = 34, TextTop = 96;
    private static readonly double[] TextSizes = [28, 26, 24];
    private static readonly PadBox Panel = new(PanelLeft, PadPageFrame.Top, 1824 - PanelLeft, PadPageFrame.Bottom - PadPageFrame.Top);

    private sealed record Entry(PadListRow Row, string Title, string Text);

    private readonly PadList[] _lists = [.. Enumerable.Range(0, Parts).Select(part => new PadList(ListName(part), new(96, PadPageFrame.Top, ListWidth, PadPageFrame.Bottom - PadPageFrame.Top), "Nothing yet", held))];
    private readonly PadParts _parts = new(held, focus);
    // The messages are the pad's own part; the other seven are the game's to know. A part chosen with the mouse meanwhile takes their place.
    private bool _messages;
    private AreaLogbookTab _behind;
    private AreaLogbookView? _view;
    private IReadOnlyList<Entry> _entries = [];

    public PadLayer Layer { get; } = PadPageFrame.Layer(PadTab.Logbook, parts: true, PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B));

    private int Part => _messages ? Messages : (int)(logbook.View?.Tab ?? AreaLogbookTab.Rumors);

    public IReadOnlyList<PadElement> Elements()
    {
        if (logbook.View is not { } view) return [];
        _messages &= view.Tab == _behind;
        var part = Part;
        var entries = _messages ? MessageEntries() : EntriesOf(view);
        var rows = _lists[part].Elements([.. entries.Select(entry => entry.Row)]);
        string[] names = [.. Enum.GetValues<AreaLogbookTab>().Select(view.HintFor), "Messages"];
        var elements = new List<PadElement>([.. frame.Elements(PadTab.Logbook, names, part), .. rows, new("panel", PadElementKind.Panel, Panel)]);
        if ((entries.FirstOrDefault(entry => entry.Row.Id == _lists[part].Chosen) ?? entries.FirstOrDefault()) is { } open) elements.AddRange(Open(open));
        return elements;
    }

    public bool Can(string action, string? focus) => logbook.View is not null;

    public void Do(string action, string? focus)
    {
        if (frame.Do(action)) return;
        var to = _parts.Turn(Part, action == PadPageFrame.PartBefore ? -1 : 1, Parts);
        if (_messages = to == Messages) _behind = logbook.View!.Tab;
        else logbook.Choose((AreaLogbookTab)to);
    }

    public bool GoBack() { frame.Leave(); return true; }

    // The open entry: when and in what state, then its text, as large as the panel allows.
    private IEnumerable<PadElement> Open(Entry entry)
    {
        var width = Panel.Width - 2 * Side;
        var top = Panel.Y + 24;
        if (entry.Title.Length > 0)
        {
            yield return new("open title", PadElementKind.Title, new(Panel.X + Side, top, width, 48), entry.Title, TitleSize) { Detail = entry.Row.Detail, Ink = entry.Row.Ink };
            top = Panel.Y + TextTop;
        }
        var height = Panel.Bottom - 24 - top;
        var size = TextSizes.FirstOrDefault(size => PadPicture.TextHeight(entry.Text, width, size, false, logbook.Measure) <= height, TextSizes[^1]);
        yield return new("open text", PadElementKind.Reading, new(Panel.X + Side, top, width, height), entry.Text, size) { Ink = entry.Row.Ink, Struck = entry.Row.Struck };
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
            }, date, entry.Text.Trim());
        })];
        _view = view;
        return _entries;
    }

    // The newest first, as the window of messages opens on it.
    private Entry[] MessageEntries()
    {
        var kept = logbook.Messages;
        return [.. Enumerable.Range(0, kept.Count).Select(age =>
        {
            var message = kept[kept.Count - 1 - age];
            string[] lines = [.. new[] { message.Title, message.Line, message.Detail, message.SecondLine, message.Value }.Where(line => line.Trim().Length > 0)];
            return new Entry(new($"{ListName(Messages)} {logbook.MessagesKept - age}", OneLine(string.Join(" ", lines)))
            {
                Detail = message.Kind switch { AreaMessageKind.Curse => "curse", AreaMessageKind.Blessing => "blessing", _ => string.Empty },
                Ink = message.Kind switch { AreaMessageKind.Curse => PadPicture.Red, AreaMessageKind.Blessing => PadPicture.Blue, _ => null },
            }, string.Empty, string.Join("\n", lines));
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
