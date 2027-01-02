using Arcanum.Input;
using Arcanum.Session.Launcher;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of a document asks of the game and orders it.</summary>
public interface IPadReadingPort : IPadLookPort
{
    /// <summary>The open document; null while none is open.</summary>
    AreaReadingView? View { get; }
    /// <summary>Another object each time the window opens.</summary>
    object? Opened { get; }
    /// <summary>The name of the thing that is read; empty when a script opened the window.</summary>
    string Title { get; }
    /// <summary>The hero's own bag was open, and the game closed it for the document. A thing read from a quick slot or beside a chest leads back to the world.</summary>
    bool FromBag { get; }
    /// <summary>How many filler messages the original's picture of a newspaper has room for.</summary>
    int Fillers { get; }
    /// <summary>Whether the original's picture has a page before (−1) or after (1) the open one.</summary>
    bool CanTurn(int by);
    void Turn(int by);
    void Close();
    /// <summary>The name under which the canvas has a picture of the game by its number; null when it cannot be read.</summary>
    string? PictureOf(int art);
    /// <summary>How wide a text is at the size it is drawn, whatever size the player chose.</summary>
    double Measure(string text, double size, PadLetter letter);
    /// <summary>The clock the turns of the pages go by.</summary>
    double Seconds { get; }
    FightMarksMotion Motion { get; }
}

/// <summary>
/// Reading: each kind of writing in the build its window has in the original (<see cref="PadWriting"/>), or that window itself, which X changes. The document, its picture, its pages there and its end are the game's; which page
/// of ours is open is the page's own.
/// </summary>
/// <param name="toBag">Opens the bag again.</param>
public sealed class PadReadingPage(IPadReadingPort reading, Action toBag) : IPadPage
{
    public const string Close = "close", Other = "other", Before = "page before", After = "page after";
    private static readonly PadBox Button = new(810, 904, 300, 56);

    private static readonly PromptEntry[] Rows =
    [
        PadLayer.Row(Close, "Close", ControllerButtons.A), PadLayer.Row(Other, "Picture", ControllerButtons.X), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B),
        PadLayer.Row(Before, "Page back", PromptTrigger.Left), PadLayer.Row(After, "Page on", PromptTrigger.Right),
    ];
    private static readonly PadLayer Plain = new(PadPages.Of(InterfaceMode.Book), Rows) { StopsWorld = true }, Original = new(PadPages.Of(InterfaceMode.Book), Rows);

    private object? _opened;
    private PadReadingText _text = PadReadingText.Empty;
    private PadWriting? _writing;
    private bool _original;
    private (int Fillers, double Text, double Width) _setFor;
    private int _page;
    private IReadOnlyList<PadLeaf> _turns = [];

    /// <summary>Over the original's window the layer draws its prompts alone.</summary>
    public PadLayer Layer => ShowsPicture ? Original : Plain;

    public bool FitsText => true;

    /// <summary>The original's window is shown, not our sheet.</summary>
    public bool ShowsPicture { get { Follow(); return _original || _writing is null; } }

    public IReadOnlyList<PadElement> Elements()
    {
        if (reading.View is null || ShowsPicture) return [];
        return
        [
            new("sheet", PadElementKind.Sheet, _writing!.Box) { Sheet = PadSheet.At(_writing, _page, _turns, reading.Motion, reading.Seconds) },
            new("ok", PadElementKind.Entry, Button, "Close", 26) { Centred = true },
        ];
    }

    public bool Can(string action, string? focus) => reading.View is not null && action switch
    {
        Other => !ShowsPicture || _writing is not null,
        Before => ShowsPicture ? reading.CanTurn(-1) : _page > 0,
        After => ShowsPicture ? reading.CanTurn(1) : _page < _writing!.Count - 1,
        _ => true
    };

    public string Word(PromptEntry row, string? focus) => row.Id == Other && ShowsPicture ? _writing?.Picture is null ? "Text" : "Large" : row.Id == Other && _writing?.Picture is not null ? "Window" : row.Text;

    public void Do(string action, string? focus)
    {
        switch (action)
        {
            case Close: GoBack(); break;
            case Other: _original = !_original; break;
            case Before: Turn(-1); break;
            case After: Turn(1); break;
        }
    }

    public bool GoBack()
    {
        var bag = reading.FromBag;
        reading.Close();
        if (bag) toBag();
        return true;
    }

    // Every direction turns a page. A held one does not go on by itself: each page is read.
    public bool Move(PadDirection direction, bool again)
    {
        if (!again) Turn(direction is PadDirection.Up or PadDirection.Left ? -1 : 1);
        return true;
    }

    private void Turn(int by)
    {
        if (ShowsPicture) { if (reading.CanTurn(by)) reading.Turn(by); return; }
        if (_page + by < 0 || _page + by >= _writing!.Count) return;
        _turns = PadLeaves.Turn(_turns, _page, by, reading.Seconds);
        _page += by;
    }

    // Each opening begins with our sheet at its first page. Letters of another size break the lines anew, and the place in the text stays.
    private void Follow()
    {
        if (reading.View is not { } view) return;
        var (again, now) = (ReferenceEquals(_opened, reading.Opened), (reading.Fillers, reading.Look.Text, reading.Measure("The quick brown fox", 100, PadLetter.Interface)));
        if (again && _setFor == now) return;
        if (!again) (_original, _page, _writing) = (false, 0, null);
        if (!again || _setFor.Fillers != now.Fillers) _text = view.Art is { } document ? PadReadingText.Of(document, reading.Fillers) : PadReadingText.Empty;
        var share = _writing is { Count: > 1 } old ? _page / (double)old.Count : 0;
        (_opened, _setFor, _turns) = (reading.Opened, now, []);
        _writing = _text.Kind == PadWritingKind.Picture ? reading.PictureOf(view.Art!.BackgroundArt) is { } picture ? new(_text.Kind, PadWriting.BoxOf(_text.Kind), [[]], picture) : null
            : _text.Parts.Count + _text.Headline.Count == 0 ? null : PadWriting.Of(_text, reading.Title, reading.Look.Text, reading.Measure);
        _page = Math.Clamp((int)Math.Round(share * (_writing?.Count ?? 1)), 0, (_writing?.Count ?? 1) - 1);
    }
}
