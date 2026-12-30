using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>What the pad asks of the notes of one map and orders them. Every order goes the way of a press with the game's quill.</summary>
public interface IPadMapNotesPort
{
    IReadOnlyList<AreaTownNote> Notes { get; }
    /// <summary>The rules give the player a quill; without one the notes are only read.</summary>
    bool WritesNotes { get; }
    /// <summary>The note a press at a pixel of the picture hits; null for none.</summary>
    AreaTownNote? At(long x, long y);
    /// <summary>The game lets the player change the note; one that a thing of the town made, it does not.</summary>
    bool Changes(AreaTownNote note);
    /// <summary>Opens the game's entry for the note there, or for a new one; it answers with the refusal in words, null when there is none.</summary>
    string? Write(long x, long y);
    /// <summary>Removes the note as an emptied text does.</summary>
    void Remove(int id);
}

/// <summary>
/// The notes of a map on the page Map: their rows and marks, and the one button for them. Where no note is it writes one (<see cref="PadTypingPage"/> types its text);
/// at a note of the player's it asks whether to change or remove it. Where the rules give no quill the button is not there.
/// </summary>
internal sealed class PadMapNotes
{
    public const string Act = "note";
    private const string Change = "change";
    public static readonly PromptEntry Row = PadLayer.Row(Act, "Write a note", ControllerButtons.R3);

    private readonly IPadMapNotesPort _port;
    private readonly PadPageFrame _frame;
    private readonly Func<IPadLayers> _layers;
    private readonly Func<bool> _writes;
    private readonly PadShortListPage _menu;
    private int _open;

    /// <param name="writes">Whether the map takes notes now, where the rules let the player write any.</param>
    public PadMapNotes(string name, IPadMapNotesPort port, PadPageFrame frame, Func<IPadLayers> layers, Func<bool> writes)
    {
        (_port, _frame, _layers, _writes) = (port, frame, layers, writes);
        _menu = new(name + " note", "The note", Choices, new Late(layers));
    }

    // The layers are made after the pages.
    private sealed class Late(Func<IPadLayers> layers) : IPadLayers
    {
        public string? Held(string layer) => layers().Held(layer);
        public void SetFocus(string layer, string id) => layers().SetFocus(layer, id);
        public void Open(IPadPage page) => layers().Open(page);
        public double Filled(string row) => layers().Filled(row);
        public void Close(string id) => layers().Close(id);
        public bool IsOpen(string id) => layers().IsOpen(id);
    }

    public bool Writes => _port.WritesNotes && _writes();

    public AreaTownNote? At(long x, long y) => _port.At(x, y);

    public static string Id(int note) => $"note {note}";
    public AreaTownNote? Of(string? focus) => _port.Notes.FirstOrDefault(note => Id(note.Id) == focus);

    public static string Word(AreaTownNote? note) => note is null ? "Write a note" : "Note";

    public IEnumerable<PadListRow> Rows() => _port.Notes.OrderBy(note => note.Text, StringComparer.InvariantCultureIgnoreCase).ThenBy(note => note.Id)
        .Select(note => new PadListRow(Id(note.Id), note.Text) { Detail = _port.Changes(note) ? "your note" : "note", Ink = PadPicture.Green });

    // The game marks its own notes with a question mark too.
    public IEnumerable<PadMapName> Names(int? chosen) => _port.Notes.Select(note => new PadMapName(Id(note.Id), note.PixelX, note.PixelY, note.Text, note.Type == AreaTownNotes.QuestionType ? "?" : "!", note.Id == chosen));

    /// <summary>The button of the notes at a place, over a note or none.</summary>
    public void Do(AreaTownNote? note, long x, long y)
    {
        if (note is null || !_port.Changes(note)) { _frame.Tell(_port.Write(x, y) ?? string.Empty); return; }
        _open = note.Id;
        _layers().Open(_menu);
        // Never on the entry that was chosen for another note, which may have removed it.
        _layers().SetFocus(_menu.Layer.Id, Change);
    }

    private IReadOnlyList<PadShortListEntry> Choices() => !Writes || _port.Notes.FirstOrDefault(note => note.Id == _open) is not { } note ? [] :
    [
        new(new(Change, "Change the text"), () => _frame.Tell(_port.Write(note.PixelX, note.PixelY) ?? string.Empty)),
        new(new("remove", "Remove the note"), () => { _port.Remove(note.Id); _frame.Tell(string.Empty); }),
    ];
}
