using Arcanum.Input;
using Arcanum.Scripting.Dialog;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of a talk asks of the game and orders it.</summary>
public interface IPadTalkPort : IPadLookPort
{
    /// <summary>What the other says; null when no talk could start.</summary>
    DialogNpcLine? Line { get; }
    /// <summary>Why no talk could start; empty in a talk.</summary>
    string Notice { get; }
    /// <summary>The answers the talk offers, in its order.</summary>
    IReadOnlyList<DialogOption> Answers { get; }
    /// <summary>The window can be closed without an answer: the talk is over, never began or offers nothing that can be given.</summary>
    bool CanLeave { get; }
    /// <summary>What the game calls the one who speaks, as on the map: a stranger by the description of one who was not met. Null: nothing is known.</summary>
    string? Name { get; }
    /// <summary>The place just over the speaker's head, in units of 1920 × 1080; null when they are not on the shown map.</summary>
    (double X, double Y)? Speaker { get; }
    /// <summary>The same for the hero.</summary>
    (double X, double Y)? Hero { get; }
    /// <summary>A running clock.</summary>
    double Seconds { get; }
    /// <summary>For so many seconds after a new line, and after a menu or a question over the talk closed, no answer is taken.</summary>
    double AnswersWait { get; }
    /// <summary>Beside an answer stands what it leads to, and what was asked already is quieter.</summary>
    bool AnswersLead { get; }
    double Measure(string text, double size, bool heavy);
    void Choose(int number);
    void Leave();
}

/// <summary>
/// The talk: the line over the heads of the two on a soft dark ground, with the name of the speaker over it, and the answers on one band along the lower edge. Nothing has a frame. The conversation is the game's; no answer says what it needs or costs, since the original does
/// not either; what it leads to stands beside it only when the player wants that (<see cref="IPadTalkPort.AnswersLead"/>). Only an answer ends a talk, so B moves the focus to the one that ends it and A gives it.
/// </summary>
/// <param name="focus">Puts the focus of the layer on an element.</param>
/// <param name="held">The element that has it, for answers that do not all fit.</param>
public sealed class PadTalkPage(IPadTalkPort talk, Action<string> focus, Func<string?>? held = null) : IPadPage
{
    public const string Answer = "answer";
    private const double TextSize = 26, Bottom = 962, ScrollWidth = 8, ScrollSpeed = 14, Tilt = .25, Gap = 4, LowestAnswer = 52, WithoutSpeaker = 90;
    // The row of the name, and how far the soft ground reaches over what is said: its edge fades out, so the text stands inside of it, without a name as far as the edge goes.
    private const double LeadSize = 22;
    // A new line comes up out of the ground under it; it can be read from the first frame.
    private const double RiseSeconds = .12, RiseFrom = .55, RiseBy = 8;
    private const double NameRow = 44, GroundSide = 60, GroundOver = 32, GroundOverBare = 48, GroundUnder = 30, Air = 10, RowPadding = 26;
    // The band begins this far over the first answer and is as good as clear in its first units, where feet may stand. It reaches over the edges of the 1920 × 1080, as the view may be wider or higher.
    private const double BandOver = 78, BandClear = 20, BandBeyondSide = 960, BandBeyondBottom = 360;
    // As far as the view goes up in a talk: the feet of the lower one stand over the band of five short answers, and the name with three rows still fits over the heads.
    private const double MostLift = 260;
    private const int LiftRows = 3;
    // The widths of the line and of the answers. The next pair is taken when the talk does not fit in height; the line alone is wider too when it then leaves the heads free.
    private const double Widest = 1728;
    private static readonly (double Line, double Answers)[] Widths = [(800, 1360), (1120, 1540), (1440, Widest)];
    // Half as wide as somebody stands.
    private const double Body = 40;
    // What the bar of a long line takes at its right.
    private const double BarRoom = 3 * ScrollWidth;

    private double Top => TopOf(talk.Look);
    private static double TopOf(PadLook look) => look.Television ? look.Edge : 40;
    private double Side => talk.Look.Television ? talk.Look.Side : 40;
    // The lines of the text and the answers that are out of sight above, where not all of them fit.
    private double _said;
    private int _most, _first, _wider;

    // What is said and answered now: when it came, and its number, by which its answers are other elements than those before. The talk also offers new answers
    // to the same line, when a condition changed while it was open. The wait also starts again when the talk is on top again.
    private object? _line;
    private IReadOnlyList<DialogOption>? _answers;
    private int _lines;
    private double _since, _came = double.NegativeInfinity;
    // What was asked in this talk, by the place in the talk and the answer there.
    private Guid _talk;
    private readonly HashSet<(DialogNodeId, DialogResponseId)> _asked = [];
    private (object? Line, IReadOnlyList<DialogOption> Answers, (double, double)? Speaker, (double, double)? Hero, string? Name, bool CanLeave, double Width, PadLook Look, string? Held, int Said, bool Leads, double Risen) _laidOutFor;
    private IReadOnlyList<PadElement> _elements = [];

    public PadLayer Layer { get; } = new(PadPages.Of(InterfaceMode.Dialog),
        PadLayer.Row(Answer, "Answer", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "To the last answer", ControllerButtons.B));

    public IReadOnlyList<PadElement> Elements()
    {
        Follow();
        var text = Text;
        // The shape of a line is chosen anew for another size of the text.
        if (talk.Look != _laidOutFor.Look) _wider = 0;
        // The width of the text changes with the size of the view, and the layout with it.
        var now = (_line, talk.Answers, talk.Speaker, talk.Hero, talk.Name, talk.CanLeave, talk.Measure(text.Length > 0 ? text : Answer, TextSize, false), talk.Look, _most > 0 || _first >= 0 ? held?.Invoke() : null, (int)_said, talk.AnswersLead, Risen);
        if (_elements.Count == 0 || now != _laidOutFor) (_laidOutFor, _elements) = (now, LayOut(text));
        return _elements;
    }

    public bool FitsText => true;

    /// <summary>How far a new line has come up, 0 to 1.</summary>
    private double Risen => 1 - Math.Pow(1 - Math.Clamp((talk.Seconds - _came) / RiseSeconds, 0, 1), 3);

    public string? StickWord => _most > 0 ? "Read on" : null;

    /// <summary>The right stick goes on in a line that is longer than its place.</summary>
    public void Watch(PadFrame frame, double seconds) { if (Math.Abs(frame.RightStick.Y) > Tilt) _said = Math.Clamp(_said + frame.RightStick.Y * ScrollSpeed * seconds, 0, _most); }

    public bool Can(string action, string? focus)
    {
        Follow();
        if (action == PadLayer.Back) return talk.CanLeave || (Last() is { } last && Id(last) != focus);
        return talk.Seconds - _since >= talk.AnswersWait && (focus == Close ? talk.CanLeave : Find(focus) is { Block: null });
    }

    public void Do(string action, string? focus)
    {
        if (focus == Close) talk.Leave();
        else if (Find(focus) is { } answer)
        {
            if (talk.Line is { } line && IsAsked(answer)) _asked.Add((line.Node, answer.ResponseId));
            talk.Choose(answer.Number);
        }
    }

    // The press that closed what lay over the talk is often one of two.
    public void OnTop() => _since = talk.Seconds;

    public string Word(PromptEntry row, string? focus) => (row.Id == PadLayer.Back ? talk.CanLeave : focus == Close) ? "Close" : row.Text;

    public bool GoBack()
    {
        if (talk.CanLeave) talk.Leave();
        else if (Last() is { } last) focus(Id(last));
        return true;
    }

    /// <summary>How far the world moves up behind a talk, so that the answers do not lie over the two who talk. It is the same for every line of the talk, whatever its answers, so the world stands still between them; answers that are
    /// more or longer than five short ones may still cover somebody, and so may any when the two are further apart than people who talk are.</summary>
    /// <param name="feet">Where the lower one of the two stands.</param>
    /// <param name="overHead">The place just over the higher one of the two heads.</param>
    /// <param name="room">How far the view can go before the ground ends.</param>
    /// <param name="look">The size of the text; the answers and the line are as much higher.</param>
    public static double Lift(double feet, double overHead, double room, PadLook? look = null)
    {
        look ??= PadLook.Usual;
        var band = Bottom - 5 * Math.Max(LowestAnswer, TextSize * look.Text + RowPadding) - 4 * Gap - BandOver;
        var line = NameRow * look.Text + RowsHigh(LiftRows, look) + Air + GroundUnder;
        return Math.Max(0, new[] { feet - BandClear - band, overHead - TopOf(look) - line, room, MostLift }.Min());
    }

    private string Text => talk.Line?.Text ?? talk.Notice;
    private string List => "answers " + _lines;
    private string Close => "close " + _lines;
    private string Id(DialogOption answer) => $"answer {_lines}.{answer.Number}";
    private DialogOption? Find(string? id) => talk.Answers.FirstOrDefault(answer => Id(answer) == id);

    // The last answer that is known to end the talk, else the last one. An answer that leads on may end it too; the game does not mark that.
    private DialogOption? Last()
    {
        var open = talk.Answers.Where(answer => answer.Block is null).ToArray();
        return open.LastOrDefault(answer => answer.Transition is DialogOptionTransition.Exit or DialogOptionTransition.ScriptLine or DialogOptionTransition.FinalLine) ?? open.LastOrDefault();
    }

    // Inside a service, such as the list of a trainer, the same answer is another order each time.
    private static bool IsAsked(DialogOption answer) => answer is { TextKind: not DialogOptionTextKind.Fallback, Transition: not (DialogOptionTransition.TrainerStep or DialogOptionTransition.RumorStep or DialogOptionTransition.HealerStep
        or DialogOptionTransition.DirectionsStep or DialogOptionTransition.NewspaperStep) };

    /// <summary>What an answer leads to, as far as the talk says it: an answer that leads to more talk has no word, and may still end it in the end.</summary>
    public static string LeadsTo(DialogOption answer)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return answer.Block is not null ? "not now" : answer.Transition switch
        {
            DialogOptionTransition.Exit or DialogOptionTransition.ScriptLine or DialogOptionTransition.FinalLine => "ends the talk",
            DialogOptionTransition.Barter => "trade",
            DialogOptionTransition.WorldMap => "the map",
            DialogOptionTransition.Trainer or DialogOptionTransition.ExpertTeacher => "training",
            DialogOptionTransition.Healer => "healing",
            DialogOptionTransition.Schematics => "schematics",
            DialogOptionTransition.NpcSheet => "the character",
            DialogOptionTransition.ItemIdentify => "identifying",
            DialogOptionTransition.ItemRepair => "repairs",
            DialogOptionTransition.Rumor => "a rumor",
            DialogOptionTransition.Directions => "directions",
            DialogOptionTransition.Newspaper => "newspapers",
            _ => string.Empty
        };
    }

    private void Follow()
    {
        var line = (object?)talk.Line ?? talk.Notice;
        var answers = talk.Answers;
        if (ReferenceEquals(line, _line) && ReferenceEquals(answers, _answers)) return;
        // The first line of a talk stands there at once.
        if (answers.Count > 0 && answers[0].Token.Conversation is var now && now != _talk) { (_talk, _came) = (now, double.NegativeInfinity); _asked.Clear(); }
        else if (_line is not null && !ReferenceEquals(line, _line)) _came = talk.Seconds;
        (_line, _answers, _since) = (line, answers, talk.Seconds);
        _lines++;
        (_said, _most, _first, _wider) = (0, 0, -1, 0);
    }

    private IReadOnlyList<PadElement> LayOut(string text)
    {
        var rows = talk.Answers.Select(answer => new Given(Id(answer), AreaConversationText.OptionText(answer, numbered: false), answer.Block is not null, talk.AnswersLead ? LeadsTo(answer) : string.Empty,
            talk.AnswersLead && talk.Line is { } line && _asked.Contains((line.Node, answer.ResponseId)))).ToList();
        if (talk.CanLeave) rows.Add(new(Close, "Close", false, string.Empty, false));
        var said = text.Length == 0 ? default : Free(text);
        foreach (var pair in Widths)
        {
            // Larger text has as much wider boxes, so it breaks where the usual one does and the answers stay under the feet of the two (see Lift).
            var answerWidth = Math.Min(pair.Answers * talk.Look.Text, Widest);
            var heights = Heights(rows, answerWidth);
            var top = Bottom - heights.Sum() - Gap * Math.Max(0, heights.Length - 1);
            if (text.Length > 0 && said.Width < pair.Line) said = Broken(text, pair.Line);
            var (height, under) = (OverHeads(said), text.Length == 0 ? 0 : GroundUnder + Air);
            var lowest = top - under - height;
            if (lowest < Top && pair != Widths[^1]) continue;
            _first = -1;
            if (lowest < Top)
            {
                // The line takes at most half of the height, unless the answers leave more.
                var all = Bottom - top;
                var free = Bottom - Top - under;
                height = Math.Min(height, Math.Max(free / 2, free - all));
                (lowest, top) = (Top, Math.Max(top, Top + height + under));
                if (all > Bottom - top + 1) return Scrolled(said with { Height = height }, rows, answerWidth, top);
            }
            var elements = new List<PadElement>();
            if (rows.Count > 0) elements.Add(Band(top));
            if (text.Length > 0) elements.AddRange(Line(said with { Height = height }, lowest));
            for (var i = 0; i < rows.Count; i++)
            {
                elements.Add(Row(rows[i], new((PadPicture.Width - answerWidth) / 2, top, answerWidth, heights[i])));
                top += heights[i] + Gap;
            }
            return elements;
        }
        return [];
    }

    private readonly record struct Given(string Id, string Text, bool Grey, string Leads, bool Asked);

    private PadElement Row(Given row, PadBox box) => new(row.Id, PadElementKind.Entry, box, row.Text, TextSize, List) { Grey = row.Grey, Detail = row.Leads, DetailSize = LeadSize, Role = row.Asked ? "answer.asked" : "answer" };

    private static PadElement Band(double top) => new("band", PadElementKind.Panel, new(-BandBeyondSide, top - BandOver, PadPicture.Width + 2 * BandBeyondSide, PadPicture.Height + BandBeyondBottom - top + BandOver)) { Role = "band" };

    // What is said, broken into rows: as wide as the longest of them, and as high as the name and all rows.
    private readonly record struct Said(IReadOnlyList<string> Rows, double Width, double Wide, double Height);

    private double NameHeight => talk.Name is { Length: > 0 } ? NameRow * talk.Look.Text : 0;

    private Said Broken(string text, double width)
    {
        var most = Math.Min(width * talk.Look.Text, Math.Min(Widest, PadPicture.Width - 2 * Side - BarRoom));
        var rows = PadPicture.Lines(text, most, TextSize, false, int.MaxValue, talk.Measure);
        var wide = Math.Max(rows.Max(row => talk.Measure(row, TextSize, false)), NameHeight > 0 ? talk.Measure(talk.Name!, TextSize, true) : 0);
        return new(rows, width, Math.Min(most, Math.Ceiling(wide) + 2), NameHeight + RowsHigh(rows.Count, talk.Look) + Air);
    }

    // The narrowest shape that stands over the heads; where none does, the lowest one, of which the most is seen at once. While the view moves to the two it only gets wider, so the rows break anew once at most.
    private Said Free(string text)
    {
        var lowest = Broken(text, Widths[_wider].Line);
        for (var i = _wider; i < Widths.Length; i++)
        {
            var said = Broken(text, Widths[i].Line);
            if (talk.Speaker is null || Top + said.Height + GroundUnder <= Head(Left(said), said.Wide)) { _wider = i; return said; }
            if (said.Height < lowest.Height) lowest = said;
        }
        return lowest;
    }

    // So many rows as high as they stand apart, so that half of the gap lies over the first one, as under the name.
    private static double RowsHigh(int rows, PadLook look) => rows * TextSize * PadPicture.LinePitch * look.Text;
    private double HalfGap => TextSize * (PadPicture.LinePitch - 1) / 2 * talk.Look.Text;

    // A line that no shape brings over the heads goes on with the right stick instead of covering them. Three rows stand there in any case.
    private double OverHeads(Said said)
    {
        if (talk.Speaker is null || said.Rows is null) return said.Height;
        double High(int rows) => NameHeight + RowsHigh(rows, talk.Look) + Air;
        var (room, rows) = (Head(Left(said, BarRoom), said.Wide) - GroundUnder - Top, said.Rows.Count);
        while (rows > LiftRows && High(rows) > room) rows--;
        return rows == said.Rows.Count ? said.Height : High(rows);
    }

    private double Left(Said said, double bar = 0) => Math.Clamp((talk.Speaker?.X ?? PadPicture.Width / 2) - said.Wide / 2, Side, PadPicture.Width - Side - bar - said.Wide);

    // The higher one of the heads that would stand under the ground of the line.
    private double Head(double left, double wide)
    {
        var head = talk.Speaker!.Value.Y;
        return talk.Hero is { } hero && hero.X > left - GroundSide - Body && hero.X < left + wide + GroundSide + Body ? Math.Min(head, hero.Y) : head;
    }

    // The answer in focus is written heavy, which is wider.
    private double[] Heights(List<Given> rows, double width) => [.. rows.Select(row => Math.Max(LowestAnswer, PadPicture.TextHeight(row.Text, width - 2 * PadPicture.Padding - (row.Leads.Length > 0 ? talk.Measure(row.Leads, LeadSize, false) + PadPicture.DetailGap : 0), TextSize, true, talk.Measure) * talk.Look.Text + RowPadding))];

    // As many answers as there is room for, by the focus, with a bar beside them. The bar makes them narrower, so one may take a row more than without it.
    private List<PadElement> Scrolled(Said said, List<Given> rows, double width, double top)
    {
        var narrower = width - 2 * ScrollWidth;
        var heights = Heights(rows, narrower);
        var elements = new List<PadElement> { Band(top) };
        if (said.Rows is not null) elements.AddRange(Line(said, Top));
        var now = held?.Invoke();
        var at = Math.Max(0, rows.FindIndex(row => row.Id == now));
        // The last one in sight ends at the lower edge.
        int From(int last) { var room = Bottom - top; var first = last; for (room -= heights[last]; first > 0 && room >= heights[first - 1] + Gap; room -= heights[first] + Gap) first--; return first; }
        _first = Math.Clamp(Math.Max(_first, 0), Math.Min(at, From(at)), Math.Min(at, From(rows.Count - 1)));
        var (left, y) = ((PadPicture.Width - width) / 2, top - heights.Take(_first).Sum(one => one + Gap));
        for (var i = 0; i < rows.Count; y += heights[i++] + Gap)
            elements.Add(Row(rows[i], new(left, y, narrower, heights[i])) with { Hidden = i < _first || y + heights[i] > Bottom + 1 });
        var (track, sum) = (new PadBox(left + width - ScrollWidth, top, ScrollWidth, Bottom - top), heights.Sum(one => one + Gap));
        elements.Add(new("answers scroll", PadElementKind.Scroll, track) { Thumb = track with { Y = top + track.Height * heights.Take(_first).Sum(one => one + Gap) / sum, Height = track.Height * elements.Where(row => row is { TakesFocus: true, Hidden: false }).Sum(row => row.Box.Height + Gap) / sum } });
        return elements;
    }

    // Over the heads, as far as the edges and the answers let it.
    private IEnumerable<PadElement> Line(Said said, double lowest)
    {
        var (size, rows) = (TextSize * talk.Look.Text, said.Rows);
        var fits = Math.Max(1, (int)((said.Height - NameHeight - Air + .5) / (size * PadPicture.LinePitch)));
        _most = Math.Max(0, rows.Count - fits);
        // With more room, or with other rows, the end of the line is nearer.
        _said = Math.Min(_said, _most);
        var left = Left(said, _most > 0 ? BarRoom : 0);
        var y = Math.Clamp(talk.Speaker is null ? WithoutSpeaker : Head(left, said.Wide) - GroundUnder - said.Height, Top, Math.Max(Top, lowest));
        var over = NameHeight > 0 ? GroundOver : GroundOverBare;
        yield return new("line ground", PadElementKind.Panel, new(left - GroundSide, y - over, said.Wide + 2 * GroundSide, said.Height + over + GroundUnder)) { Role = "speech ground" };
        var (risen, strength) = (Risen, RiseFrom + (1 - RiseFrom) * Risen);
        y += (1 - risen) * RiseBy;
        if (NameHeight > 0) yield return new("speaker", PadElementKind.Label, new(left, y, said.Wide, NameHeight), talk.Name!, TextSize) { Centred = true, Role = "speaker", Strength = strength };
        var box = new PadBox(left, y + NameHeight + HalfGap, said.Wide, said.Height - NameHeight - HalfGap);
        var text = _most > 0 ? string.Join('\n', rows.Skip((int)_said).Take(fits)) : Text;
        yield return new("line", PadElementKind.Reading, box, text, TextSize) { Centred = true, Role = "speech", Strength = strength };
        if (_most == 0) yield break;
        var track = new PadBox(box.Right + 2 * ScrollWidth, box.Y, ScrollWidth, box.Height - Air);
        yield return new("line scroll", PadElementKind.Scroll, track) { Thumb = track with { Y = track.Y + track.Height * (int)_said / rows.Count, Height = track.Height * fits / rows.Count } };
    }
}
