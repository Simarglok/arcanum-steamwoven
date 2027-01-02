using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>The groups the quests of the logbook stand in, by what the game knows of one: its state.</summary>
internal static class PadLogbookQuests
{
    /// <summary>In the order of the page.</summary>
    /// <param name="Tells">What the group is, beside the list while its heading has the focus.</param>
    public static IReadOnlyList<(LogbookGroups Group, string Name, string Tells)> Groups { get; } =
    [
        (LogbookGroups.Active, "Active", "What you have taken on. What is achieved stands first: it only waits to be told."),
        (LogbookGroups.Heard, "Heard of", "You know of these. Nobody counts on you yet."),
        (LogbookGroups.Completed, "Completed", "Done, and told to those who asked."),
        (LogbookGroups.Failed, "Failed", "Botched, or done by someone else."),
    ];

    public static LogbookGroups Of(AreaLogbookStyle style) => style switch
    {
        AreaLogbookStyle.Active => LogbookGroups.Active, AreaLogbookStyle.Completed => LogbookGroups.Completed, AreaLogbookStyle.Failed => LogbookGroups.Failed, _ => LogbookGroups.Heard
    };

    public static IReadOnlyList<LogbookOrder> Orders { get; } = Enum.GetValues<LogbookOrder>();

    /// <summary>The order in one word, for the prompt.</summary>
    public static string Short(LogbookOrder order) => order.ToString().ToLowerInvariant();

    public static string Word(LogbookOrder order) => order switch { LogbookOrder.Oldest => "Oldest first", LogbookOrder.Name => "By name", _ => "Newest first" };

    /// <summary>The entries in this order; those of one time or name keep the order they have.</summary>
    public static IEnumerable<T> Sorted<T>(IEnumerable<T> entries, LogbookOrder order, Func<T, long> time, Func<T, string> name) => order switch
    {
        LogbookOrder.Oldest => entries.OrderBy(time), LogbookOrder.Name => entries.OrderBy(name, StringComparer.InvariantCultureIgnoreCase), _ => entries.OrderByDescending(time)
    };
}

/// <summary>The filter of the quests over the logbook: a tick for each group, and one for the groups themselves. What is changed counts at once.</summary>
/// <param name="counts">How many quests each group has now.</param>
internal sealed class PadLogbookFilterPage(Func<LogbookLook> look, Action<LogbookLook> keep, Func<LogbookGroups, int> counts, IPadLayers layers) : IPadPage
{
    public const string Id = "logbook filter", Change = "change";
    private const string Grouped = "tick groups";
    private const double X = 560, Width = 800, Side = 40, First = 100, Pitch = 68, LowHeight = 44, Under = 16;

    public PadLayer Layer { get; } = new(Id, PadLayer.Row(Change, "Change", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Close", ControllerButtons.B)) { StopsWorld = true, FirstFocus = Tick(LogbookGroups.Active) };

    public static string Tick(LogbookGroups group) => "tick " + group;

    public IReadOnlyList<PadElement> Elements()
    {
        var (now, groups) = (look(), PadLogbookQuests.Groups);
        var last = First + groups.Count * Pitch + 14;
        var height = last + PadList.RowHeight + 16 + LowHeight + Under;
        var (top, left, inside) = (Math.Round((1000 - height) / 2), X + Side, Width - 2 * Side);
        PadElement Row(string id, double y, string name, string detail, bool on) => new(id, PadElementKind.Entry, new(left, top + y, inside, PadList.RowHeight), name, PadList.TextSize, "filter") { Detail = detail, Head = on ? PadHead.On : PadHead.Off };
        var gone = groups.Where(group => now.LeftOut.HasFlag(group.Group)).Sum(group => counts(group.Group));
        return
        [
            new("box", PadElementKind.Panel, new(X, top, Width, height)),
            new("title", PadElementKind.Title, new(left, top + 24, inside, 60), "Which quests are shown", 34) { Centred = true },
            .. groups.Select((group, i) =>
            {
                var (shown, count) = (!now.LeftOut.HasFlag(group.Group), counts(group.Group));
                return Row(Tick(group.Group), First + i * Pitch, group.Name, shown ? $"{count}" : $"{count}, left out", shown);
            }),
            new("rule", PadElementKind.Label, new(left, top + last - 14, inside, 6)) { Role = "rule" },
            Row(Grouped, last, "In groups", now.Grouped ? "on" : "off", now.Grouped),
            new("low", PadElementKind.Label, new(left, top + height - Under - LowHeight, inside, LowHeight), gone == 0 ? "All quests are shown" : gone == 1 ? "1 quest is not shown" : $"{gone} quests are not shown", PadList.TextSize) { Centred = true, Ink = PadPicture.Dim },
        ];
    }

    public bool Can(string action, string? focus) => true;

    public void Do(string action, string? focus)
    {
        var now = look();
        if (focus == Grouped) keep(now with { Grouped = !now.Grouped });
        else if (PadLogbookQuests.Groups.FirstOrDefault(group => Tick(group.Group) == focus) is { Name: not null } chosen) keep(now with { LeftOut = now.LeftOut ^ chosen.Group });
    }

    public void Open() { layers.Open(this); layers.SetFocus(Id, Tick(LogbookGroups.Active)); }
}

/// <summary>One quest in large letters over the logbook.</summary>
internal sealed class PadLogbookEntryPage(IPadLayers layers, PadMeasure measure) : IPadPage
{
    public const string Id = "logbook entry", Close = "close";
    private const double X = 410, Width = 1100, Side = 60, TextTop = 120, Foot = 70, ButtonHeight = 72, Under = 14, Highest = 40, Lowest = 946;
    private static readonly double[] Sizes = [34, 32, 30, 28, 26, 24];
    private (string Title, string Text, PadColour? Ink) _shown;

    public PadLayer Layer { get; } = new(Id, PadLayer.Row(Close, "Close", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B)) { StopsWorld = true };

    public void Open(string title, string text, PadColour? ink) { _shown = (title, text, ink); layers.Open(this); }

    public IReadOnlyList<PadElement> Elements()
    {
        var (title, text, ink) = _shown;
        const double inside = Width - 2 * Side, around = TextTop + Foot + Under + ButtonHeight;
        // No text of the game is as long that it is cut here; the real ones are checked (PadLogbookPageTests).
        double High(double size) => Math.Min(Lowest - Highest - around, Whole(size));
        double Whole(double size) => PadPicture.TextHeight(text, inside, size, false, measure);
        var size = Sizes.FirstOrDefault(size => around + Whole(size) <= Lowest - Highest, Sizes[^1]);
        var height = TextTop + High(size) + Foot;
        var top = Math.Max(Highest, Math.Round((Lowest - 46 - height) / 2));
        return
        [
            new("box", PadElementKind.Panel, new(X, top, Width, height)) { Role = PadPaper.SheetRole },
            new("title", PadElementKind.Reading, new(X + Side, top + 50, inside, 28), title, 28) { Strong = true, Centred = true, Ink = ink, Role = PadPaper.InkRole },
            new("text", PadElementKind.Reading, new(X + Side, top + TextTop, inside, High(size)), text, size) { Role = PadPaper.InkRole },
            new("ok", PadElementKind.Entry, new(810, top + height + Under, 300, ButtonHeight), "Close", 26, "answers") { Centred = true },
        ];
    }

    public bool Can(string action, string? focus) => true;
    public void Do(string action, string? focus) => layers.Close(Id);
}
