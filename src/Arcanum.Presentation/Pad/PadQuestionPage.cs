using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>A question or a notice of the game with its two answers. B gives the second.</summary>
public sealed record PadQuestion(string Title, string Text, string First, string Second);

/// <summary>
/// One of the game's own questions as a layer over everything else: the text and two answers. The question, and what an answer does, stay the game's. The focus
/// cannot leave the box, and the Menu button does nothing.
/// </summary>
/// <param name="name">Tells this question from the others.</param>
/// <param name="firstLoses">The first answer loses something of the player's (a save, play that is not saved): the box then opens with the focus on the second, so no press by habit gives it.</param>
/// <param name="asked">What the game asks now; null when it asks nothing.</param>
/// <param name="answer">Gives the game the first answer (true) or the second.</param>
/// <param name="again">The button that opened the question: a new press of it, not sooner than <see cref="PadStack.QuietAfterA"/>, gives the first answer. None for a question of the game.</param>
public sealed class PadQuestionPage(string name, bool firstLoses, Func<PadQuestion?> asked, Action<bool> answer, ControllerButtons again = ControllerButtons.None) : IPadPage
{
    public const string Choose = "choose", First = "first", Second = "second", Again = "again";

    private double _open;

    private const double Width = 1000, Side = 50, TextSize = 26, TitleTop = 24, TitleHeight = 52, TextTop = 92, ButtonHeight = 80, Gap = 16, Bottom = 32;
    // The narrowest guess of how many letters a line holds: a box that is a little too high does no harm.
    private const double Letters = 58;
    private const int MostLines = 14;

    public PadLayer Layer { get; } = new("question " + name, [PadLayer.Row(Choose, "Choose", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B),
        .. again == ControllerButtons.None ? Array.Empty<PromptEntry>() : [PadLayer.Row(Again, "Again", again)]])
    {
        FirstFocus = firstLoses ? Second : First, StopsWorld = true, MenuActs = false,
    };

    /// <summary>The first answer loses something: only a press that chose it may give it.</summary>
    public bool FirstLoses { get; } = firstLoses;

    /// <summary>The game asks this question now.</summary>
    public bool Asked => asked() is not null;

    public IReadOnlyList<PadElement> Elements()
    {
        if (asked() is not { } question) return [];
        var lines = Math.Min(MostLines, question.Text.ReplaceLineEndings("\n").Split('\n').Sum(line => Math.Max(1, (int)Math.Ceiling(line.Length / Letters))));
        var text = Math.Ceiling(lines * TextSize * PadPicture.LinePitch) + 12;
        var height = TextTop + text + 24 + ButtonHeight + Bottom;
        var (x, y, button) = ((PadPicture.Width - Width) / 2, Math.Round((PadPicture.Height - height) / 2), (Width - 2 * Side - Gap) / 2);
        PadElement Button(string id, string word, double left) => new(id, PadElementKind.Entry, new(left, y + TextTop + text + 24, button, ButtonHeight), word, TextSize, "answers") { Centred = true };
        return
        [
            new("box", PadElementKind.Panel, new(x, y, Width, height)),
            new("title", PadElementKind.Title, new(x + Side, y + TitleTop, Width - 2 * Side, TitleHeight), question.Title, 34) { Centred = true },
            new("text", PadElementKind.Label, new(x + Side, y + TextTop, Width - 2 * Side, text), question.Text, TextSize) { Centred = true },
            Button(First, question.First, x + Side), Button(Second, question.Second, x + Side + button + Gap),
        ];
    }

    public bool Can(string action, string? focus) => Asked && (action != Again || _open >= PadStack.QuietAfterA);
    public string Word(PromptEntry row, string? focus) => asked() is not { } question ? row.Text : row.Id switch { PadLayer.Back => question.Second, Again => question.First, _ => row.Text };
    public void Do(string action, string? focus) { if (Asked) answer(action == Again || focus != Second); }
    public void Watch(PadFrame frame, double seconds) => _open += seconds;
    public void OnTop() => _open = 0;
    public bool GoBack() { if (Asked) answer(false); return true; }
}
