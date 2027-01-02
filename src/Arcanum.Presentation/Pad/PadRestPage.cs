using Arcanum.Input;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>The open window of the rest.</summary>
/// <param name="Lengths">The words of its buttons, one for each length it has.</param>
/// <param name="Run">What it runs: whether the hero can only wait, and the hours that are left once a length was chosen.</param>
/// <param name="InBed">The hero lies in a bed.</param>
/// <param name="GameMs">The time of the game now, and the year it counts from.</param>
public sealed record PadRest(IReadOnlyList<string> Lengths, AreaRestRun Run, bool InBed, long GameMs, long StartYear)
{
    /// <summary>The health and the fatigue of the hero now.</summary>
    public AreaLife Life { get; init; }
    /// <summary>How much of the hour that comes next the hand of the clock has gone, 0 to 1; 0 where nothing moves. The game itself goes on by whole hours.</summary>
    public double Coming { get; init; }
    /// <summary>The time of this game, also after the window is closed; null once another game took its place.</summary>
    public required Func<long?> Now { get; init; }
}

/// <summary>What the page of the rest asks of the game and orders it.</summary>
public interface IPadRestPort
{
    /// <summary>Null while the window is closed.</summary>
    PadRest? Rest { get; }
    /// <summary>A press on the button of a length.</summary>
    void PressLength(int length);
    /// <summary>A running clock.</summary>
    double Seconds { get; }
    /// <summary>The player wants things to move.</summary>
    bool Moves { get; }
}

/// <summary>
/// The rest: the lengths of the game's window as plates with the hour each ends, and the clock of the day with the hours that go by. It foretells no health: things happen in a rest. While one is under way
/// <see cref="PadRestPassing"/> lies over it, where only B acts: it stops the rest as closing the window does.
/// </summary>
public sealed class PadRestPage(IPadRestPort port, PadPageFrame frame, Func<IPadLayers> layers) : IPadPage
{
    public const string Choose = "choose";
    private const string Length = "length ";
    private const int First = 3, InRow = 4;
    private const double DialX = 400, DialY = 550, DialRadius = 270, Left = 760, Width = 1064, PlateTop = 198, PlateWide = 260, PlateHigh = 166, StepX = 268, StepY = 176, ArcSeconds = .16;
    private const double Side = 30, TextSize = 24, Line = TextSize * PadPicture.LinePitch, Fact = Line + 2;
    private static readonly PadBox Panel = new(Left, 566, Width, 250);

    private PadRestPassing? _passing;
    // The hours that go by now: the run they belong to, when they began, and the clock of their game.
    private (AreaRestRun Run, long From, Func<long?> Now)? _goes;
    // The arc goes from the hours of the length before to those of the chosen one.
    private (int Chosen, double From, double Since)? _arc;

    // Not the page stops the world but the open window, and that only until a rest is under way: the rest is the passing of time.
    public PadLayer Layer { get; } = new(PadPageFrame.ScreenOf(PadTab.Rest),
        [PadLayer.Row(Choose, "Rest", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B), .. PadPageFrame.Rows])
    {
        CoversWorld = true, FirstFocus = Length + First, Unnamed = [.. PadPageFrame.Rows.Select(row => row.Id)],
    };

    /// <summary>The rest that is under way, the hours it has gone and those that are left; these are null until healed, which no clock tells. Null without one.</summary>
    internal (PadRest Now, int Done, int? Left)? Passing => port.Rest is { Run.Pending: true } rest
        ? (rest, _goes is { } goes && ReferenceEquals(goes.Run, rest.Run) ? Gone(goes.From, rest.GameMs) : 0, AreaRestRules.HoursOf(rest.Run.Code, (int)HourOf(rest.GameMs))) : null;

    public IReadOnlyList<PadElement> Elements()
    {
        if (port.Rest is not { } rest) return [];
        var (wait, chosen) = (rest.Run.Wait, Math.Min(Of(layers().Held(Layer.Id)) ?? First, rest.Lengths.Count - 1));
        var hours = rest.Run.Pending ? AreaRestRules.HoursOf(rest.Run.Code, (int)HourOf(rest.GameMs)) : HoursOf(rest, chosen);
        var note = wait ? "Here you can only wait. That heals no wounds of yours or your companions." : rest.InBed ? "In a bed wounds and fatigue heal twice as fast as on the ground." : "You rest on the ground.";
        var (x, width, y) = (Panel.X + Side, Panel.Width - 2 * Side, Panel.Y + 24);
        return
        [
            .. frame.Elements(PadTab.Rest, [], 0),
            .. PadRestClock.Elements(DialX, DialY, DialRadius, new(HourOf(rest.GameMs), Arc(rest, chosen, hours ?? 0)), Time(rest, 0), hours is { } all ? Hours(all) : "until healed"),
            new("date", PadElementKind.Label, new(DialX - 260, DialY + DialRadius + 39, 520, 46), Date(rest, 0).Split(',')[0], TextSize) { Centred = true, Ink = PadPicture.Dim },
            new("title", PadElementKind.Title, new(Left, 124, Width, 52), wait ? "How long do you want to wait?" : "How long do you want to rest?", 34),
            .. rest.Lengths.Select((text, i) => new PadElement(Length + i, PadElementKind.Entry, new(Left + i % InRow * StepX, PlateTop + i / InRow * StepY, PlateWide, PlateHigh), text, 26, "lengths") { Under = Ends(rest, i), UnderSize = 22 }),
            new("panel", PadElementKind.Panel, Panel),
            .. PadFacts.Row("end", "At the end", hours is { } last ? Date(rest, last) : "when your wounds are healed", x, y, width, TextSize),
            new("note", PadElementKind.Reading, new(x, y + Fact + 13 + (Line - TextSize) / 2, width, TextSize + 2 * PadPicture.Margin), note, TextSize),
            .. Bars(rest.Life, x, y + Fact + 13 + Line + 14, width),
        ];
    }

    /// <summary>Health and fatigue beside each other: the word, the number and the bar.</summary>
    internal static IEnumerable<PadElement> Bars(AreaLife life, double x, double y, double width)
    {
        const double between = 40;
        var one = (width - between) / 2;
        foreach (var (id, word, now, most, colour, at) in new[] { ("health", "Health", life.Health, life.MaxHealth, PadHud.Health, x), ("fatigue", "Fatigue", life.Fatigue, life.MaxFatigue, PadHud.Fatigue, x + one + between) })
        {
            // As high as the largest text needs over the dark of the passing hours, where nothing moves down.
            var box = new PadBox(at, y + Fact / 2 - 23, one, 46);
            yield return new(id + " word", PadElementKind.Label, box, word, TextSize) { Ink = PadPicture.Dim, OnPlate = true };
            yield return new(id, PadElementKind.Label, box, string.Empty, TextSize) { Detail = $"{now}/{most}", Role = PadFacts.Value, OnPlate = true };
            yield return new(id + " bar", PadElementKind.Gauge, new(at, y + Fact + 4, one, 7)) { Part = most <= 0 ? 0 : Math.Clamp((double)now / most, 0, 1), Colour = colour };
        }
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

    /// <summary>The passing hours lie over the page as long as the game rests, whoever began it.</summary>
    public void Watch(PadFrame pad, double seconds)
    {
        Follow();
        if (port.Rest is { Run.Pending: true }) layers().Open(_passing ??= new(this)); else layers().Close(PadRestPassing.Id);
    }

    /// <summary>Once a frame, on every screen: the hours that go by are counted, and when they are over the page says how many they were.</summary>
    public void Follow()
    {
        if (port.Rest is { Run.Pending: true } rest) { if (_goes is not { } goes || !ReferenceEquals(goes.Run, rest.Run)) _goes = (rest.Run, rest.GameMs, rest.Now); }
        else if (_goes is { } over)
        {
            _goes = null;
            if (over.Now() is { } now && Gone(over.From, now) is > 0 and var hours) frame.Tell($"You {(over.Run.Wait ? "waited" : "rested")} {Hours(hours)}");
        }
    }

    public bool GoBack()
    {
        var gone = Passing?.Done;
        _goes = null;
        frame.Leave();
        if (gone is { } hours) frame.Tell(hours > 0 ? $"You stopped after {Hours(hours)}" : "You got up again");
        return true;
    }

    internal static string Hours(int hours) => hours == 1 ? "1 hour" : $"{hours} hours";
    internal static double HourOf(long gameMs) => gameMs / (double)AreaRestRules.StepGameMs % 24;
    /// <summary>The time of the day in so many hours.</summary>
    internal static string Time(PadRest rest, int hours) => Date(rest, hours).Split(' ')[^1];

    private static string Date(PadRest rest, int hours) => AreaLogbook.Date(rest.GameMs + hours * AreaRestRules.StepGameMs, rest.StartYear).Trim();
    private static int Gone(long from, long now) => (int)((now - from) / AreaRestRules.StepGameMs);
    private static int? HoursOf(PadRest rest, int length) => AreaRestRules.CodeOf(length, rest.Run.Wait) is { } code ? AreaRestRules.HoursOf(code, (int)HourOf(rest.GameMs)) : null;

    private static string Ends(PadRest rest, int length)
    {
        if (HoursOf(rest, length) is not { } hours) return "when healed";
        var days = (int)((HourOf(rest.GameMs) + hours) / 24);
        return Time(rest, hours) + (days > 0 ? ", next day" : string.Empty);
    }

    // The hours the arc shows now: it follows another choice in a moment.
    private double Arc(PadRest rest, int chosen, int hours)
    {
        if (!port.Moves || _arc is null) { _arc = (chosen, hours, double.NegativeInfinity); return hours; }
        var (before, from, since) = _arc.Value;
        if (before != chosen) { (from, since) = (HoursOf(rest, before) ?? 0, port.Seconds); _arc = (chosen, from, since); }
        return from + (hours - from) * Math.Clamp((port.Seconds - since) / ArcSeconds, 0, 1);
    }

    private static int? Of(string? id) => id is not null && id.StartsWith(Length, StringComparison.Ordinal) && int.TryParse(id.AsSpan(Length.Length), out var length) ? length : null;
}
