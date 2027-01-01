using Arcanum.Input;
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
    double Measure(string text, double size, bool heavy);
}

/// <summary>
/// Reading: the document's text on a plain sheet, or the original's picture of it, which X changes. A document without text is its picture alone. The document, its picture, its pages and its
/// end are the game's; how far the sheet is scrolled is the page's own.
/// </summary>
/// <param name="toBag">Opens the bag again.</param>
public sealed class PadReadingPage(IPadReadingPort reading, Action toBag) : IPadPage
{
    public const string Close = "close", Other = "other", Before = "page before", After = "page after";
    public const double TextSize = 28;
    private const double TitleSize = 34, ScrollWidth = 8;
    private const int Step = 3;
    private static readonly PadBox Sheet = new(460, 130, 1000, 820), Title = new(510, 160, 900, 50), Text = new(510, 236, 900, 590), Button = new(810, 828, 300, 88);
    private double Size => TextSize * reading.Look.Text;
    private double Pitch => Size * PadPicture.LinePitch;
    private int Shown => (int)((Text.Height + Pitch - Size) / Pitch);

    private sealed record Line(string Text, PadReadingPart Part, int Number);

    private static readonly PromptEntry[] Rows =
    [
        PadLayer.Row(Close, "Close", ControllerButtons.A), PadLayer.Row(Other, "Picture", ControllerButtons.X), PadLayer.Row(PadLayer.Back, "Back", ControllerButtons.B),
        PadLayer.Row(Before, "Page back", PromptTrigger.Left), PadLayer.Row(After, "Page on", PromptTrigger.Right),
    ];
    private static readonly PadLayer Plain = new(PadPages.Of(InterfaceMode.Book), Rows) { StopsWorld = true }, Original = new(PadPages.Of(InterfaceMode.Book), Rows);

    private object? _opened;
    private PadReadingText _text = PadReadingText.Empty;
    private bool _picture;
    private (int Fillers, double Width) _brokenFor;
    private IReadOnlyList<Line> _lines = [];
    private int _top;

    /// <summary>Over the original's picture the layer draws its prompts alone.</summary>
    public PadLayer Layer => ShowsPicture ? Original : Plain;

    public bool FitsText => true;

    /// <summary>The original's picture is shown, not the sheet.</summary>
    public bool ShowsPicture { get { Follow(); return _picture || _text.Parts.Count == 0; } }

    public IReadOnlyList<PadElement> Elements()
    {
        if (reading.View is null || ShowsPicture) return [];
        var elements = new List<PadElement> { new("sheet", PadElementKind.Panel, Sheet) };
        var last = Last;
        _top = Math.Min(_top, last);
        var title = _text.Heading.Length > 0 ? _text.Heading : reading.Title;
        var pages = (_lines.Count + Shown - 1) / Shown;
        // At the end of the text the page is the last one, though it shows lines of the one before.
        var page = last > 0 ? $"{(_top == last ? pages : _top / Shown + 1)} / {pages}" : string.Empty;
        if (title.Length + page.Length > 0) elements.Add(new("title", PadElementKind.Title, Title with { Height = Math.Max(Title.Height, TitleSize * reading.Look.Text + 4) }, title, TitleSize) { Detail = page });
        for (var i = _top; i < Math.Min(_lines.Count, _top + Shown); i++)
        {
            var (text, part, _) = _lines[i];
            if (text.Length > 0) elements.Add(new("line " + i, PadElementKind.Reading, new(Text.X, Text.Y + (i - _top) * Pitch, Text.Width, Size), text, TextSize) { Centred = part.Centred, Marked = part.Heavy, Ink = part.Picture ? PadPicture.Dim : null });
        }
        if (last > 0)
        {
            var track = new PadBox(Sheet.Right - 28, Text.Y, ScrollWidth, Text.Height);
            var height = track.Height * Shown / _lines.Count;
            elements.Add(new("scroll", PadElementKind.Scroll, track) { Thumb = track with { Y = track.Y + (track.Height - height) * _top / last, Height = height } });
        }
        elements.Add(new("ok", PadElementKind.Entry, Button, "Close", 26) { Centred = true });
        return elements;
    }

    public bool Can(string action, string? focus) => reading.View is not null && action switch
    {
        Other => !ShowsPicture || _text.Parts.Count > 0,
        Before => ShowsPicture ? reading.CanTurn(-1) : _top > 0,
        After => ShowsPicture ? reading.CanTurn(1) : _top < Last,
        _ => true
    };

    public string Word(PromptEntry row, string? focus) => row.Id == Other && ShowsPicture ? "Text" : row.Text;

    public void Do(string action, string? focus)
    {
        switch (action)
        {
            case Close: GoBack(); break;
            case Other: _picture = !_picture; break;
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

    // Up and down scroll the sheet, left and right turn a page. A held direction scrolls line by line.
    public bool Move(PadDirection direction, bool again)
    {
        switch (direction)
        {
            case PadDirection.Up: Scroll(again ? -1 : -Step); break;
            case PadDirection.Down: Scroll(again ? 1 : Step); break;
            case PadDirection.Left: Turn(-1); break;
            case PadDirection.Right: Turn(1); break;
        }
        return true;
    }

    private void Turn(int by)
    {
        if (!ShowsPicture) Scroll(by * Shown);
        else if (reading.CanTurn(by)) reading.Turn(by);
    }

    private void Scroll(int lines) { if (!ShowsPicture) _top = Math.Clamp(_top + lines, 0, Last); }

    private int Last { get { Break(); return Math.Max(0, _lines.Count - Shown); } }

    // Each opening begins with the text at its start.
    private void Follow()
    {
        if (reading.View is not { } view || ReferenceEquals(_opened, reading.Opened) && _brokenFor.Fillers == reading.Fillers) return;
        if (!ReferenceEquals(_opened, reading.Opened)) (_picture, _top) = (false, 0);
        (_opened, _brokenFor) = (reading.Opened, (reading.Fillers, 0));
        _text = view.Art is { } document ? PadReadingText.Of(document, reading.Fillers) : PadReadingText.Empty;
    }

    // The width of the letters changes with the size of the view, and the lines with it. The first line in sight keeps its place in the paragraph it belongs to.
    private void Break()
    {
        Follow();
        var width = reading.Measure("The quick brown fox", TextSize, false);
        if (_brokenFor.Width == width) return;
        var (held, share) = _brokenFor.Width > 0 && _top > 0 && _top < _lines.Count && PlaceOf(_lines[_top].Number) is var (first, count) ? (_lines[_top].Number, (_top - first) / (double)count) : (-1, 0);
        _brokenFor.Width = width;
        _lines = [.. _text.Parts.SelectMany((part, number) => PadPicture.Lines(part.Text, Text.Width, TextSize, part.Heavy, int.MaxValue, reading.Measure).Select(line => new Line(line, part, number)))];
        if (held >= 0 && PlaceOf(held) is var (from, lines)) _top = from + (int)(share * lines);
    }

    private (int First, int Count) PlaceOf(int number) => (_lines.TakeWhile(line => line.Number != number).Count(), _lines.Count(line => line.Number == number));
}
