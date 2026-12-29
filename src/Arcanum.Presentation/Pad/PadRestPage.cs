using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The open window of the rest.</summary>
/// <param name="Lengths">The words of its buttons, one for each length it has.</param>
/// <param name="Run">What it runs: whether the hero can only wait, and the hours that are left once a length was chosen.</param>
/// <param name="InBed">The hero lies in a bed.</param>
/// <param name="GameMs">The time of the game now, and the year it counts from.</param>
public sealed record PadRest(IReadOnlyList<string> Lengths, AreaRestRun Run, bool InBed, long GameMs, long StartYear);

/// <summary>What the page of the rest asks of the game and orders it.</summary>
public interface IPadRestPort
{
    /// <summary>Null while the window is closed.</summary>
    PadRest? Rest { get; }
    /// <summary>A press on the button of a length.</summary>
    void PressLength(int length);
}

/// <summary>
/// The rest: the lengths of the game's window, with the hour now and at the end. It foretells no health: things happen in a rest. While one is under way the screen
/// goes dark and only B acts: it stops the rest as closing the window does.
/// </summary>
public sealed class PadRestPage(IPadRestPort port, PadPageFrame frame, Func<string?> held) : IPadPage
{
    public const string Choose = "choose";
    private const string Length = "length ";
    private const double ListWidth = 700, PanelLeft = 96 + ListWidth + 40, Side = 32, TitleSize = 34, TextSize = 28, Row = 56;
    private static readonly PadBox Panel = new(PanelLeft, PadPageFrame.PartsTop + 68, 1824 - PanelLeft, 300);

    private readonly PadList _list = new("lengths", new(96, Panel.Y, ListWidth, PadPageFrame.Bottom - Panel.Y), "No length to choose", held);

    // Not the page stops the world but the open window, and that only until a rest is under way: the rest is the passing of time.
    public PadLayer Layer { get; } = new(PadPageFrame.ScreenOf(PadTab.Rest),
        [PadLayer.Row(Choose, "Rest", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B), .. PadPageFrame.Rows])
    {
        CoversWorld = true, FirstFocus = Length + 3, Unnamed = [.. PadPageFrame.Rows.Select(row => row.Id)],
    };

    public IReadOnlyList<PadElement> Elements()
    {
        if (port.Rest is not { } rest) return [];
        var (wait, underWay) = (rest.Run.Wait, rest.Run.Pending);
        var rows = _list.Elements([.. rest.Lengths.Select((text, i) => new PadListRow(Length + i, text) { Grey = underWay })]);
        var hour = (int)(rest.GameMs / AreaRestRules.StepGameMs % 24);
        var code = underWay ? rest.Run.Code : AreaRestRules.CodeOf(Of(_list.Chosen) ?? 0, wait) ?? 1;
        var end = AreaRestRules.HoursOf(code, hour) is { } hours ? Clock(rest, hours) : "when your wounds are healed";
        var note = wait ? "Here you can only wait. That heals no wounds of yours or your companions." : rest.InBed ? "In a bed wounds and fatigue heal twice as fast as on the ground." : "You rest on the ground.";
        PadElement Fact(string id, int row, string name, string value) => new(id, PadElementKind.Label, new(Panel.X + Side, Panel.Y + 20 + row * Row, Panel.Width - 2 * Side, Row), name, TextSize) { Detail = value };
        return
        [
            .. frame.Elements(PadTab.Rest, [], 0),
            new("title", PadElementKind.Title, new(96, PadPageFrame.PartsTop, 1728, 52), underWay ? wait ? "You wait" : "You rest" : wait ? "How long do you want to wait?" : "How long do you want to rest?", TitleSize),
            .. rows,
            new("panel", PadElementKind.Panel, Panel), Fact("now", 0, "Now", Clock(rest, 0)), Fact("end", 1, "At the end", end),
            new("note", PadElementKind.Reading, new(Panel.X + Side, Panel.Y + 20 + 2 * Row + 20, Panel.Width - 2 * Side, 120), note, TextSize),
        ];
    }

    public bool Can(string action, string? focus) => port.Rest is { } rest && (action == PadLayer.Back || !rest.Run.Pending) && (action != Choose || Of(focus) is { } length && length < rest.Lengths.Count);

    public string Word(PromptEntry row, string? focus)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Id switch { Choose when port.Rest is { Run.Wait: true } => "Wait", PadLayer.Back when port.Rest is { Run.Pending: true } => "Stop", _ => row.Text };
    }

    public void Do(string action, string? focus)
    {
        if (!frame.Do(action) && Of(focus) is { } length) port.PressLength(length);
    }

    public bool GoBack() { frame.Leave(); return true; }

    private static int? Of(string? id) => id is not null && id.StartsWith(Length, StringComparison.Ordinal) && int.TryParse(id.AsSpan(Length.Length), out var length) ? length : null;

    private static string Clock(PadRest rest, int hours) => AreaLogbook.Date(rest.GameMs + hours * AreaRestRules.StepGameMs, rest.StartYear).Trim();
}
