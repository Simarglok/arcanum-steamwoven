using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// A question of the pad's own over the page that asks it: a text and its answers side by side. An answer closes the question and then does what it says; one that does nothing stays on the
/// page, as B does. A question of the game is a <see cref="PadQuestionPage"/>.
/// </summary>
public sealed class PadAnswersPage(string name, string title, string text, IPadLayers layers, params IReadOnlyList<(string Word, Action? Do)> answers) : IPadPage
{
    public const string Choose = "choose";
    private const double Width = 1000, Side = 50, Height = 300, ButtonHeight = 80, Gap = 16, TextSize = 26;

    public PadLayer Layer { get; } = new("answers " + name, PadLayer.Row(Choose, "Choose", ControllerButtons.A), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B))
    {
        StopsWorld = true, MenuActs = false,
    };

    /// <summary>The element of an answer.</summary>
    public static string Answer(int index) => $"answer {index}";

    /// <summary>Lays the question over the page, always with the focus on this answer.</summary>
    public void Ask(int first = 0) { layers.Open(this); layers.SetFocus(Layer.Id, Answer(first)); }

    public IReadOnlyList<PadElement> Elements()
    {
        var (x, y, inside) = ((PadPicture.Width - Width) / 2, (PadPicture.Height - Height) / 2, Width - 2 * Side);
        var button = (inside - Gap * (answers.Count - 1)) / answers.Count;
        return
        [
            new("box", PadElementKind.Panel, new(x, y, Width, Height)),
            new("title", PadElementKind.Title, new(x + Side, y + 24, inside, 52), title, 34) { Centred = true },
            new("text", PadElementKind.Label, new(x + Side, y + 92, inside, 80), text, TextSize) { Centred = true },
            .. answers.Select((answer, i) => new PadElement(Answer(i), PadElementKind.Entry, new(x + Side + i * (button + Gap), y + Height - 32 - ButtonHeight, button, ButtonHeight), answer.Word, TextSize, "answers") { Centred = true }),
        ];
    }

    public bool Can(string action, string? focus) => true;

    public void Do(string action, string? focus)
    {
        var chosen = Enumerable.Range(0, answers.Count).FirstOrDefault(i => Answer(i) == focus, -1);
        if (chosen < 0) return;
        layers.Close(Layer.Id);
        answers[chosen].Do?.Invoke();
    }
}
