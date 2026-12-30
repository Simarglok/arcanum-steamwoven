using Arcanum.Input;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of the character asks of the game and orders it.</summary>
public interface IPadCharacterPort
{
    /// <summary>Another value whenever the open sheet may have changed; null while none is open.</summary>
    object? Stamp { get; }
    /// <summary>The sheet of the hero or of the draft of a new character; null for another person's.</summary>
    PadHeroPages? Hero { get; }
    /// <summary>What one step more or back would answer now, by the rules of the points; nothing changes. Null for another person's sheet.</summary>
    PointChange? Point(AdvancementTrack track, int index, bool spend);
    /// <summary>Another person's sheet, only to look at.</summary>
    AreaNpcSheetPages? Person { get; }
    AreaCharacterSheetTexts Texts { get; }
    AreaSpellsPageView? College(int college);
    /// <summary>A press on the + or − of a line, by the function the original's button uses.</summary>
    void Press(AreaSheetPage page, int row, bool spend);
    /// <summary>A press on a levelling scheme.</summary>
    void Choose(int scheme);
    /// <summary>Another companion's sheet can take the place of this one, as by the arrows of the original.</summary>
    bool CanTurn { get; }
    void Turn(bool next);
    double Measure(string text, double size, bool heavy);
}

/// <summary>
/// The character sheet in two parts, attributes with skills and crafts with colleges; a panel explains the line in focus. A spends a point, X takes one back down to what stood there when the sheet
/// opened, Y shows the levelling schemes. The same page shows another person, without a button that changes something, and is the editor of a new character. The floor of the points and their
/// rules are the session's; only the question before they are kept is the pad's.
/// </summary>
/// <param name="finish">Of a new character: goes on (true) or back (false), as the two buttons of the original's editor. Null for the sheet in the game.</param>
/// <param name="put">Lays a skill on one of the ten buttons; null where that is not asked.</param>
public sealed class PadCharacterPage(IPadCharacterPort game, PadPageFrame frame, Func<IPadLayers> layers, Action<bool>? finish = null, PadPutPage? put = null) : IPadPage
{
    public const string Add = "add", TakeBack = "take back", ToButton = "to button", Schemes = "schemes", Accept = "accept";
    private const double Left = 96, Width = 1224, Gap = 8, Row = 48, Pitch = 50, HeadingHeight = 36, PanelLeft = Left + Width + 24, Side = 28, TextSize = 24, StepPitch = 35, AcceptHeight = 72, Free = 10;
    private static readonly double[] TextSizes = [26, 24];
    // The skills have the shortest lines.
    private static readonly double[][] Columns = [[324, 276, 276, 324], [402, 403, 403]];
    private static readonly string[] PartNames = ["Attributes and skills", "Crafts and colleges"];
    private static readonly PadBox Panel = new(PanelLeft, PadPageFrame.Top, 1824 - PanelLeft, PadPageFrame.Bottom - PadPageFrame.Top);

    private static readonly PromptEntry[] Rows =
    [
        PadLayer.Row(Add, "Add a point", ControllerButtons.A), PadLayer.Row(TakeBack, "Take back", ControllerButtons.X), PadLayer.Row(ToButton, "To a button", ControllerButtons.X),
        PadLayer.Row(Schemes, "Schemes", ControllerButtons.Y), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B),
    ];

    private PadParts? _parts;
    private object? _stamp;
    private PadCharacterSheet? _sheet;
    private int _part;
    // The line on which X took a point back: there X has no second meaning until the focus has moved, else one press too many would go on to the buttons.
    private string? _returned;

    public PadLayer Layer { get; } = finish is null ? PadPageFrame.Layer(PadTab.Character, parts: true, Rows)
        : new(PadPages.NewCharacter, [.. Rows, .. PadPageFrame.PartRows]) { CoversWorld = true, MenuActs = false, Unnamed = [PadPageFrame.PartBefore, PadPageFrame.PartAfter] };

    /// <summary>The open sheet, read anew when the game changed it.</summary>
    private PadCharacterSheet? Sheet
    {
        get
        {
            if (game.Stamp is var stamp && !Equals(stamp, _stamp)) (_stamp, _sheet) = (stamp, stamp is null ? null : PadCharacterSheet.Of(game));
            return _sheet;
        }
    }

    private PadSheetLine? At(string? focus) => Sheet?.Lines.FirstOrDefault(line => line.Id == focus);

    public IReadOnlyList<PadElement> Elements()
    {
        if (Sheet is not { } sheet) return [];
        var elements = new List<PadElement>([.. Head(), .. frame.Parts(PartNames, _part), new("panel", PadElementKind.Panel, Panel)]);
        var groups = sheet.Groups.Where(group => group.Part == _part).ToArray();
        var top = Array.ConvertAll(Columns[_part], _ => PadPageFrame.Top);
        foreach (var (group, number) in groups.Select((group, number) => (group, number)))
        {
            var column = group.Column;
            var (x, width) = (Left + Columns[_part].Take(column).Sum(before => before + Gap), Columns[_part][column]);
            elements.Add(new($"heading {number}", PadElementKind.Label, new(x, top[column], width, HeadingHeight), group.Heading, TextSize) { Ink = PadPicture.Dim });
            top[column] += HeadingHeight;
            foreach (var line in group.Lines)
            {
                elements.Add(new(line.Id, PadElementKind.Entry, new(x, top[column], width, Row), line.Bought > 0 ? $"{line.Name} +{line.Bought}" : line.Name, TextSize, $"column {column}") { Detail = line.Value, Ink = line.Ink, Marked = line.Bought > 0 });
                top[column] += Pitch;
            }
        }
        var held = layers().Held(Layer.Id);
        var shown = groups.SelectMany(group => group.Lines).ToArray();
        elements.AddRange(Explain(sheet, shown.FirstOrDefault(line => line.Id == held) ?? (held == Accept ? null : shown[0])));
        if (_part == 1 && (shown.FirstOrDefault(line => line.Id == held) ?? shown[0]) is { Steps.Count: > 0 } open)
        {
            var box = new PadBox(Left, top.Max() + 8, Width, PadPageFrame.Bottom - top.Max() - 8);
            elements.Add(new("steps", PadElementKind.Panel, box));
            elements.AddRange(open.Steps.Select((step, i) => new PadElement($"step {i}", PadElementKind.Reading, new(box.X + Side, box.Y + 18 + i * StepPitch, box.Width - 2 * Side, TextSize), step.Name, TextSize)
            {
                Detail = step.Needs, Ink = step.Known ? null : PadPicture.Off,
            }));
        }
        return elements;
    }

    // The tabs of the pages; over another person's sheet the name between the signs that lead to the next companion.
    private IEnumerable<PadElement> Head()
    {
        if (finish is null && game.Person is null) return frame.Tabs(PadTab.Character);
        var title = new PadElement("head", PadElementKind.Title, new(Left + 200, 54, 1328, 56), game.Person?.View.Name ?? "New character", 34) { Centred = true };
        return !game.CanTurn ? [title] : [new("before", PadElementKind.Label, new(Left, 54, 68, 56)) { Button = ControllerButtons.LB }, title, new("after", PadElementKind.Label, new(1756, 54, 68, 56)) { Button = ControllerButtons.RB }];
    }

    // Who it is and how many points are left, then the line in focus: what it does as large as the panel allows, and below it its value, cost and what is missing.
    private IEnumerable<PadElement> Explain(PadCharacterSheet sheet, PadSheetLine? line)
    {
        var view = sheet.View;
        var (x, y, width) = (Panel.X + Side, Panel.Y + 18, Panel.Width - 2 * Side);
        string?[] about = [$"Level {view.Level}", view.ShowRaceGender ? game.Texts.RaceName(view.Race) : null, view.ShowRaceGender ? game.Texts.GenderName(view.Gender) : null, view.Age is { } age ? $"{game.Texts.Line(6)} {age}" : null];
        yield return new("who", PadElementKind.Title, new(x, y, width, 44), view.Name, 34);
        yield return new("about", PadElementKind.Label, new(x, y + 48, width, 34), string.Join(", ", about.OfType<string>()), TextSize) { Ink = PadPicture.Dim };
        yield return new("points", PadElementKind.Label, new(x, y + 86, width, 40), game.Person is null ? $"{view.UnspentPoints} point{(view.UnspentPoints == 1 ? "" : "s")} to spend" : $"{game.Texts.Line(0)}: {view.UnspentPoints}", 28) { Marked = true };
        var bottom = Panel.Bottom - 18;
        if (finish is not null)
        {
            bottom -= AcceptHeight;
            yield return new(Accept, PadElementKind.Entry, new(x, bottom, width, AcceptHeight), "Go on", 26) { Centred = true };
            bottom -= 18;
        }
        if (line is null) yield break;
        var facts = string.Join("\n", line.Facts);
        var height = facts.Length == 0 ? 0 : PadPicture.TextHeight(facts, width, TextSize, false, game.Measure) + Free;
        // A long heading takes two lines.
        var heading = PadPicture.TextHeight(line.Title, width, 34, true, game.Measure) + Free;
        yield return new("title", PadElementKind.Title, new(x, y + 144, width, heading), line.Title, 34);
        if (facts.Length > 0) yield return new("facts", PadElementKind.Reading, new(x, bottom - height, width, height), facts, TextSize);
        var text = new PadBox(x, y + 154 + heading, width, bottom - height - 14 - (y + 154 + heading));
        var size = TextSizes.FirstOrDefault(size => PadPicture.TextHeight(line.Text, width, size, false, game.Measure) + Free <= text.Height, TextSizes[^1]);
        if (line.Text.Length > 0) yield return new("text", PadElementKind.Reading, text, line.Text, size);
    }

    public bool Can(string action, string? focus) => Sheet is { } sheet && action switch
    {
        Add => focus == Accept || At(focus) is { More.Changed: true },
        TakeBack => At(focus) is { Less.Changed: true },
        // Where nothing was spent now, X is free for the skills that are used by a button.
        ToButton => put is not null && finish is null && game.Hero is not null && At(focus) is { Button: not null, Bought: 0 } && focus != _returned,
        Schemes => sheet.Schemes is not null,
        PadPageFrame.Before or PadPageFrame.After => game.Person is null || game.CanTurn,
        _ => true,
    };

    public string Word(PromptEntry row, string? focus) => row.Id == Add && focus == Accept ? "Choose" : row.Text;

    public void Do(string action, string? focus)
    {
        switch (action)
        {
            case Add when focus == Accept: finish?.Invoke(true); break;
            case Add or TakeBack:
                if (action == TakeBack) _returned = focus;
                if (At(focus)?.Points is var (page, row)) game.Press(page, row, action == Add);
                break;
            case ToButton: if (At(focus)?.Button is { } button) put?.Open(HotkeyEntry.ForSkill(button), ControllerButtons.X); break;
            case Schemes: layers().Open(_schemes ??= new("schemes", "Levelling by itself", SchemeRows, layers())); break;
            case PadPageFrame.PartBefore or PadPageFrame.PartAfter:
                _part = (_parts ??= new(() => layers().Held(Layer.Id), id => layers().SetFocus(Layer.Id, id))).Turn(_part, action == PadPageFrame.PartBefore ? -1 : 1, PartNames.Length); break;
            case PadPageFrame.Before or PadPageFrame.After when game.Person is not null: game.Turn(action == PadPageFrame.After); break;
            default: Leave(() => frame.Do(action)); break;
        }
    }

    public void Watch(PadFrame now, double seconds) { if (layers().Held(Layer.Id) != _returned) _returned = null; }

    public bool GoBack()
    {
        if (finish is null) Leave(frame.Leave);
        // The way back from the editor drops the character it made, points and all.
        else if (Sheet is { Spent: > 0 }) new PadAnswersPage("points", "Go back?", "The points you gave are lost.", layers(), ("Stay here", null), ("Go back", () => finish(false))).Ask();
        else finish(false);
        return true;
    }

    // After the sheet closes nothing can be taken back.
    private void Leave(Action go)
    {
        var leave = go;
        go = () => { _returned = null; leave(); };
        if (Sheet is not { Spent: > 0 and var spent }) { go(); return; }
        new PadAnswersPage("points", spent == 1 ? "Keep the point you spent?" : $"Keep the {spent} points you spent?", "After this page nothing can be taken back.", layers(),
            ("Keep", go), ("Stay here", null), ("Take back", () => { TakeAllBack(); go(); })).Ask();
    }

    // What was bought last may hold what was bought before, so the lines are gone through until none gives way. Each step lowers one of them, so it ends.
    private void TakeAllBack()
    {
        while (Sheet?.Lines.FirstOrDefault(line => line.Less is { Changed: true }) is { Points: var (page, row) } line)
        {
            game.Press(page, row, spend: false);
            if (At(line.Id) is { } after && after.Bought >= line.Bought) return;
        }
    }

    private PadShortListPage? _schemes;

    private IReadOnlyList<PadShortListEntry> SchemeRows() => Sheet is not { Schemes: { } schemes } ? []
        : [.. schemes.Entries.Select(entry => new PadShortListEntry(new($"scheme {entry.Number}", entry.Name) { Detail = entry.Number == schemes.Scheme ? "chosen" : string.Empty, Grey = game.Person is not null }, () => game.Choose(entry.Number)))];
}
