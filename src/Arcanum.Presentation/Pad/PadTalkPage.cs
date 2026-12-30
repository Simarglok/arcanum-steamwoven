using Arcanum.Input;
using Arcanum.Scripting.Dialog;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of a talk asks of the game and orders it.</summary>
public interface IPadTalkPort
{
    /// <summary>What the other says; null when no talk could start.</summary>
    DialogNpcLine? Line { get; }
    /// <summary>Why no talk could start; empty in a talk.</summary>
    string Notice { get; }
    /// <summary>The answers the talk offers, in its order.</summary>
    IReadOnlyList<DialogOption> Answers { get; }
    /// <summary>The window can be closed without an answer: the talk is over, never began or offers nothing that can be given.</summary>
    bool CanLeave { get; }
    /// <summary>The place just over the speaker's head, in units of 1920 × 1080; null when they are not on the shown map.</summary>
    (double X, double Y)? Speaker { get; }
    /// <summary>A running clock.</summary>
    double Seconds { get; }
    /// <summary>For so many seconds after a new line, and after a menu or a question over the talk closed, no answer is taken.</summary>
    double AnswersWait { get; }
    double Measure(string text, double size, bool heavy);
    void Choose(int number);
    void Leave();
}

/// <summary>
/// The talk: the line over the speaker, the answers in a list below. The conversation is the game's; no answer says what it needs or costs, since the original does
/// not either. Only an answer ends a talk, so B moves the focus to the one that ends it and A gives it.
/// </summary>
/// <param name="focus">Puts the focus of the layer on an element.</param>
public sealed class PadTalkPage(IPadTalkPort talk, Action<string> focus) : IPadPage
{
    public const string Answer = "answer";
    private const double TextSize = 26, Top = 40, Bottom = 962, Side = 40, Gap = 12, LowestAnswer = 72, WithoutSpeaker = 90;
    // As far as the view goes up in a talk: the feet of the lower speaker come this far over five short answers, and a line of three rows still fits over the head.
    private const double Feet = 24, LineRoom = 150, MostLift = 260;
    // The widths of the line and of the answers. The next pair is taken when the talk does not fit in height.
    private static readonly (double Line, double Answers)[] Widths = [(800, 1120), (1120, 1440), (1440, 1728)];

    // What is said and answered now: when it came, and its number, by which its answers are other elements than those before. The talk also offers new answers
    // to the same line, when a condition changed while it was open. The wait also starts again when the talk is on top again.
    private object? _line;
    private IReadOnlyList<DialogOption>? _answers;
    private int _lines;
    private double _since;
    private (object? Line, IReadOnlyList<DialogOption> Answers, (double, double)? Speaker, bool CanLeave, double Width) _laidOutFor;
    private IReadOnlyList<PadElement> _elements = [];

    public PadLayer Layer { get; } = new(PadPages.Of(InterfaceMode.Dialog),
        PadLayer.Row(Answer, "Answer", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "To the last answer", ControllerButtons.B));

    public IReadOnlyList<PadElement> Elements()
    {
        Follow();
        var text = Text;
        // The width of the text changes with the size of the view, and the layout with it.
        var now = (_line, talk.Answers, talk.Speaker, talk.CanLeave, talk.Measure(text.Length > 0 ? text : Answer, TextSize, false));
        if (_elements.Count == 0 || now != _laidOutFor) (_laidOutFor, _elements) = (now, LayOut(text));
        return _elements;
    }

    public bool Can(string action, string? focus)
    {
        Follow();
        if (action == PadLayer.Back) return talk.CanLeave || (Last() is { } last && Id(last) != focus);
        return talk.Seconds - _since >= talk.AnswersWait && (focus == Close ? talk.CanLeave : Find(focus) is { Block: null });
    }

    public void Do(string action, string? focus)
    {
        if (focus == Close) talk.Leave();
        else if (Find(focus) is { } answer) talk.Choose(answer.Number);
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
    /// <param name="overHead">The place just over the head of the one who speaks.</param>
    /// <param name="room">How far the view can go before the ground ends.</param>
    public static double Lift(double feet, double overHead, double room)
    {
        const double answers = Bottom - 5 * LowestAnswer - 4 * Gap;
        return Math.Max(0, new[] { feet + Feet - answers, overHead - Top - LineRoom, room, MostLift }.Min());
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

    private void Follow()
    {
        var line = (object?)talk.Line ?? talk.Notice;
        var answers = talk.Answers;
        if (ReferenceEquals(line, _line) && ReferenceEquals(answers, _answers)) return;
        (_line, _answers, _since) = (line, answers, talk.Seconds);
        _lines++;
    }

    private IReadOnlyList<PadElement> LayOut(string text)
    {
        var rows = talk.Answers.Select(answer => (Id: Id(answer), Text: AreaConversationText.OptionText(answer, numbered: false), Grey: answer.Block is not null)).ToList();
        if (talk.CanLeave) rows.Add((Close, "Close", false));
        foreach (var (lineWidth, answerWidth) in Widths)
        {
            // The answer in focus is written heavy, which is wider.
            var heights = rows.Select(row => Math.Max(LowestAnswer, Height(row.Text, answerWidth, true) + 32)).ToArray();
            var top = Bottom - heights.Sum() - Gap * Math.Max(0, heights.Length - 1);
            var height = text.Length == 0 ? 0 : Height(text, lineWidth, false) + PadPicture.Padding;
            var lowest = top - PadPicture.Tail - Gap - height;
            if (lowest < Top && lineWidth != Widths[^1].Line) continue;
            var elements = new List<PadElement>();
            if (text.Length > 0) elements.Add(Line(text, lineWidth, height, Math.Max(Top, lowest)));
            for (var i = 0; i < rows.Count; i++)
            {
                elements.Add(new(rows[i].Id, PadElementKind.Entry, new((PadPicture.Width - answerWidth) / 2, top, answerWidth, heights[i]), rows[i].Text, TextSize, List) { Grey = rows[i].Grey });
                top += heights[i] + Gap;
            }
            return elements;
        }
        return [];
    }

    // Over the head of the speaker, as far as the edges and the answers let it.
    private PadElement Line(string text, double width, double height, double lowest)
    {
        var (x, y) = talk.Speaker ?? (PadPicture.Width / 2, WithoutSpeaker + height + PadPicture.Tail);
        var box = new PadBox(Math.Clamp(x - width / 2, Side, PadPicture.Width - Side - width), Math.Clamp(y - PadPicture.Tail - height, Top, lowest), width, height);
        return new("line", PadElementKind.Reading, box, text, TextSize) { Tail = talk.Speaker is null || y < box.Bottom ? null : Math.Clamp(x, box.X + Side, box.Right - Side) };
    }

    private double Height(string text, double width, bool heavy) => PadPicture.TextHeight(text, width - 2 * PadPicture.Padding, TextSize, heavy, talk.Measure);
}
