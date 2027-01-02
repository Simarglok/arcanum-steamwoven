using System.Globalization;
using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>A text the game lets the player type. Which letters it takes, how many, and what the end of the typing does is the rule of the field's owner.</summary>
public interface IPadTextField
{
    /// <summary>The game types into this field now.</summary>
    bool Asked { get; }
    string Title { get; }
    string Text { get; }
    /// <summary>Where the next letter goes, 0 to the length of the text.</summary>
    int Caret { get; }
    /// <summary>The most letters that can be typed.</summary>
    int Most { get; }
    /// <summary>No letter fits any more.</summary>
    bool Full { get; }
    /// <summary>The field knows this letter.</summary>
    bool Takes(char letter);
    void Type(char letter);
    /// <summary>Takes away the letter before the caret.</summary>
    void Delete();
    void Clear();
    /// <summary>What the end of the typing is called: "Done", or "Save" where it saves.</summary>
    string DoneWord { get; }
    /// <summary>Whole texts that are ready to take in place of what is typed.</summary>
    IReadOnlyList<string> Ready => [];
    void Take(string text) { }
    /// <summary>Ends the typing as Enter does.</summary>
    void Done();
    /// <summary>One step back, as the field is left without Enter.</summary>
    void Leave();
}

/// <summary>
/// The letters of the pad: a layer over whatever asked for a text. It keeps no text of its own, so a keyboard types into the same field at any time. The Cyrillic letters are offered where the field takes them.
/// </summary>
public sealed class PadTypingPage(params IReadOnlyList<IPadTextField> fields) : IPadPage
{
    public const string Press = "press", Delete = "delete", Clear = "clear", Space = "space", Done = "done", Capitals = "capitals", Alphabet = "alphabet";

    /// <summary>One set of letters: the name on the key that chooses it, and its rows of twelve.</summary>
    private sealed record Letters(string Name, string[] Rows);

    private static readonly Letters[] Alphabets =
    [
        new("English", ["qwertyuiop()", "asdfghjkl;:\"", "zxcvbnm,.!'&"]),
        new("Русский", ["йцукенгшщзхъ", "фывапролджэё", "ячсмитьбю.,!"]),
    ];
    private const string Digits = "1234567890-?";

    private const string ReadyText = "ready ";
    private const double ReadyHeight = 76, ReadyRoom = 92, LowKey = 76;
    /// <summary>The list of the ready texts: their plates stay as high as one another at every size of the text, so the keys under them keep their rows.</summary>
    internal const string ReadyList = "ready";

    private enum Case { Small, Once, All }

    private const int Columns = 12;
    private const double Key = 88, Gap = 12, Side = 36, Width = Columns * (Key + Gap) - Gap + 2 * Side, Height = 734, X = (PadPicture.Width - Width) / 2, Y = 130,
        KeyText = 30, TextTop = 84, TextHeight = 100, KeysTop = TextTop + TextHeight + 26;

    private int _alphabet;
    private Case _case;

    public PadLayer Layer { get; } = new("typing", PadLayer.Row(Press, "Type", ControllerButtons.A), PadLayer.Row(Delete, "Delete", ControllerButtons.X, Clear, "Delete all"),
        PadLayer.Row(Space, "Space", ControllerButtons.Y), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B), PadLayer.Row(Done, "Done", PromptTrigger.Right))
    {
        FirstFocus = Place(2, 5), StopsWorld = true, MenuActs = false,
    };

    /// <summary>The game waits for a text now.</summary>
    public bool Asked => Field is not null;

    private IPadTextField? Field => fields.FirstOrDefault(one => one.Asked);

    // The sets whose letters the field knows; the digits and signs beside them are there in every one.
    private static Letters[] Offered(IPadTextField field) => [.. Alphabets.Where(letters => letters.Rows.All(row => row.Where(char.IsLetter).All(field.Takes)))];
    private Letters Chosen(IPadTextField field) => Offered(field) is { Length: > 0 } offered ? offered[Math.Min(_alphabet, offered.Length - 1)] : Alphabets[0];

    /// <summary>A key by its row, the digits first, and its column.</summary>
    public static string Place(int row, int column) => string.Create(CultureInfo.InvariantCulture, $"key {row} {column}");

    private IEnumerable<(string Id, char Letter)> Keys(IPadTextField field)
    {
        string[] rows = [Digits, .. Chosen(field).Rows];
        for (var row = 0; row < rows.Length; row++)
            for (var column = 0; column < Columns; column++)
                yield return (Place(row, column), _case == Case.Small ? rows[row][column] : char.ToUpperInvariant(rows[row][column]));
    }

    private char? Letter(IPadTextField field, string? id) => id == Space ? ' ' : Keys(field).Where(key => key.Id == id).Select(key => (char?)key.Letter).FirstOrDefault();

    /// <summary>A new field: a text begins with a capital.</summary>
    public void OnTop() { _case = Case.Small; Begin(); }

    private void Begin() { if (_case == Case.Small && Field is { Text.Length: 0 }) _case = Case.Once; }

    public IReadOnlyList<PadElement> Elements()
    {
        if (Field is not { } field) return [];
        var ready = field.Ready;
        // The row of ready texts makes the keys lower, so that all of them stay in sight with the largest letters; the box grows by the rest, most of it upwards.
        var (room, high) = ready.Count > 0 ? (ReadyRoom, LowKey) : (0, Key);
        var more = room - 5 * (Key - high);
        var top = Y - Math.Round(more * .7);
        var elements = new List<PadElement>
        {
            new("box", PadElementKind.Panel, new(X, top, Width, Height + more)),
            new("title", PadElementKind.Title, new(X + Side, top + 20, Width - 2 * Side - 240, 50), field.Title, 34),
            new("count", PadElementKind.Label, new(X + Width - Side - 230, top + 20, 230, 50), TextSize: 26) { Detail = string.Create(CultureInfo.InvariantCulture, $"{field.Text.Length} of {field.Most}") },
            new("text", PadElementKind.Panel, new(X + Side, top + TextTop, Width - 2 * Side, TextHeight), field.Text.Insert(field.Caret, "|"), KeyText),
        };
        var wide = (Width - 2 * Side - Gap * (ready.Count - 1)) / Math.Max(1, ready.Count);
        for (var i = 0; i < ready.Count; i++) elements.Add(new(Place(i), PadElementKind.Entry, new(X + Side + i * (wide + Gap), top + TextTop + TextHeight + 16, wide, ReadyHeight), Together(ready[i]), 24, ReadyList) { Centred = true });
        PadBox Box(int row, int column, int columns) => new(X + Side + column * (Key + Gap), top + room + KeysTop + row * (high + Gap), columns * (Key + Gap) - Gap, high);
        var at = 0;
        foreach (var (id, letter) in Keys(field))
        {
            elements.Add(new(id, PadElementKind.Entry, Box(at / Columns, at % Columns, 1), letter.ToString(), KeyText) { Centred = true, Grey = field.Full || !field.Takes(letter) });
            at++;
        }
        var sets = Offered(field);
        var left = 0;
        void Wide(string id, string text, int columns, bool grey = false) { elements.Add(new(id, PadElementKind.Entry, Box(4, left, columns), text, 26) { Centred = true, Grey = grey }); left += columns; }
        Wide(Capitals, _case switch { Case.Small => "abc", Case.Once => "Abc", _ => "ABC" }, 2);
        // The key names the set it leads to.
        if (sets.Length > 1) Wide(Alphabet, sets[(Array.IndexOf(sets, Chosen(field)) + 1) % sets.Length].Name, 2);
        Wide(Space, "Space", 8 - left, field.Full);
        Wide(Delete, "Delete", 2, field.Caret == 0);
        Wide(Done, field.DoneWord, 2);
        return elements;
    }

    // A short last word, as the number of a level, never stands alone on a line.
    private static string Together(string text) => text.LastIndexOf(' ') is > 0 and var at && text.Length - at <= 4 ? $"{text[..at]}\u00a0{text[(at + 1)..]}" : text;

    private static string Place(int ready) => string.Create(CultureInfo.InvariantCulture, $"{ReadyText}{ready}");
    private static string? Taken(IPadTextField field, string? id) => field.Ready.Where((_, i) => Place(i) == id).FirstOrDefault();

    public bool Can(string action, string? focus) => Field is { } field && action switch
    {
        Press => focus switch { Capitals or Alphabet or Done => true, Delete => field.Caret > 0, _ when Taken(field, focus) is not null => true, _ => Letter(field, focus) is { } letter && !field.Full && field.Takes(letter) },
        Delete => field.Caret > 0, Clear => field.Text.Length > 0, Space => !field.Full, _ => true
    };

    public string Word(PromptEntry row, string? focus) => row.Id switch
    {
        Press when focus is Capitals or Alphabet or Done or Delete => "Choose", Press when focus?.StartsWith(ReadyText, StringComparison.Ordinal) == true => "Take", Done => Field?.DoneWord ?? row.Text, _ => row.Text
    };

    public bool Quick(string action, string? focus) => action == Press && focus != Done;

    public void Do(string action, string? focus)
    {
        if (Field is not { } field) return;
        switch (action == Press ? focus : action)
        {
            case Capitals: _case = _case == Case.All ? Case.Small : _case + 1; break;
            case Alphabet: _alphabet = (Array.IndexOf(Offered(field), Chosen(field)) + 1) % Offered(field).Length; break;
            case Delete: field.Delete(); Begin(); break;
            case Clear: field.Clear(); Begin(); break;
            case Done: field.Done(); break;
            case var id when Taken(field, id) is { } text: field.Take(text); _case = Case.Small; break;
            case var key when Letter(field, key) is { } letter:
                field.Type(letter);
                if (_case == Case.Once && char.IsLetter(letter)) _case = Case.Small;
                break;
        }
    }

    public bool GoBack() { Field?.Leave(); return true; }
}
