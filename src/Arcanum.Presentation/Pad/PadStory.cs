using System.Globalization;

namespace Arcanum.Presentation.Pad;

/// <summary>The panel that tells of what has the focus on the page Character, one line under the other from its upper edge: a head with its sign, texts, and names with their values.</summary>
internal sealed class PadStory
{
    private const double Inside = 30, Text = 22, Reading = 24, Title = 34, Room = 10, Foot = 20;

    private readonly List<PadElement> _out;
    private readonly PadMeasure _measure;
    private readonly PadBox _panel;
    private int _facts, _texts;

    /// <param name="measure">As the page measures, in the player's size.</param>
    /// <param name="text">That size. The story is laid out for the usual one, and <see cref="PadGrowth"/> makes the room for it.</param>
    public PadStory(PadBox panel, PadMeasure measure, double text)
    {
        (_panel, _measure, X, Y, Width) = (panel, Usual(measure, text), panel.X + Inside, panel.Y + 32, panel.Width - 2 * Inside);
        _out = [new("panel", PadElementKind.Panel, panel)];
    }

    /// <summary>What a page measures in the player's size, as at the usual one.</summary>
    public static PadMeasure Usual(PadMeasure measure, double text) => text == 1 ? measure : (words, size, heavy) => measure(words, size / text, heavy);

    public double X { get; }
    public double Width { get; }
    /// <summary>Where the next line begins.</summary>
    public double Y { get; set; }
    /// <summary>So much is left above the lower edge of the panel.</summary>
    public double Left => _panel.Bottom - Foot - Y;
    public IReadOnlyList<PadElement> Elements => _out;

    public void Add(PadElement element) => _out.Add(element);

    public double HeightOf(string text, double size = Text, bool strong = false, double? width = null) => PadPicture.TextHeight(text, width ?? Width, size, strong, _measure) + Room;

    /// <param name="sign">The picture before the title, which gets its name and its place; null: none.</param>
    public void Head(PadElement? sign, string title, string under)
    {
        var aside = sign is null ? 0 : 76;
        if (sign is not null) _out.Add(sign.Box == default ? sign with { Box = new(X - 10, Y - 10, 82, 82) } : sign);
        var (from, high) = (Y, HeightOf(title, Title, true, Width - aside));
        _out.Add(new("title", PadElementKind.Title, new(X + aside, Y, Width - aside, high), title, Title));
        Y += high;
        if (under.Length > 0)
        {
            high = HeightOf(under, width: Width - aside);
            _out.Add(new("under", PadElementKind.Label, new(X + aside, Y, Width - aside, high), under, Text) { Ink = PadPicture.Dim });
            Y += high;
        }
        Y = Math.Max(Y, aside > 0 ? from + 62 : 0) + 12;
    }

    /// <summary>A text to read.</summary>
    /// <param name="most">It gets no more lines than this, and the last one ends with dots then.</param>
    public void Read(string text, PadColour? ink = null, int most = int.MaxValue)
    {
        if (text.Length == 0) return;
        if (PadPicture.Lines(text, Width, Reading, false, int.MaxValue, _measure).Count > most) text = string.Join('\n', PadPicture.Lines(text, Width, Reading, false, most, _measure));
        var high = HeightOf(text, Reading);
        _out.Add(new(_texts++ == 0 ? "text" : $"text {_texts}", PadElementKind.Reading, new(X, Y, Width, high), text, Reading) { Ink = ink });
        Y += high + 10;
    }

    /// <summary>Names with their values, and words. What begins with a strong line is a group of its own, and so is what begins at <paramref name="group"/>.</summary>
    public void Notes(IReadOnlyList<PadSheetNote> notes, int group = -1)
    {
        for (var i = 0; i < notes.Count; i++)
        {
            var (note, id) = (notes[i], $"fact {_facts++}");
            if ((note.Strong || i == group) && i > 0) Y += Room;
            if (note.Detail.Length > 0)
            {
                // What is too long for one line stands in two.
                var wide = _measure(note.Text, Text, false) + _measure(note.Detail, Text, true) + PadPicture.DetailGap + (note.Then is null ? 0 : PadPicture.ThenGap + _measure(note.Then, Text, true));
                var high = wide > Width ? HeightOf(note.Text) + HeightOf(note.Detail, strong: true) - Room : 34;
                _out.Add(new(id, PadElementKind.Label, new(X, Y, Width, high), note.Text, Text) { Detail = note.Detail, Then = note.Then, Ink = PadPicture.Dim, ValueInk = note.Ink ?? PadPicture.Light, DetailBelow = wide > Width });
                _out.Add(new(id + " rule", PadElementKind.Label, new(X, Y + high, Width, 6)) { Role = "rule" });
                Y += high + Room;
                continue;
            }
            var height = HeightOf(note.Text, strong: note.Strong);
            _out.Add(new(id, PadElementKind.Label, new(X, Y, Width, height), note.Text, Text) { Strong = note.Strong, Ink = note.Ink });
            Y += height;
        }
    }

    /// <summary>The steps of a college or a craft as a row of bars: those that are kept, those bought since, and those that are not there.</summary>
    public void Steps(int all, int kept, int bought)
    {
        const double gap = 5;
        var one = (Width - 8 - gap * (all - 1)) / all;
        for (var i = 0; i < all; i++)
            _out.Add(new($"steps {i + 1}", PadElementKind.Gauge, new(X + 4 + i * (one + gap), Y, one, 9)) { Part = i < kept + bought ? 1 : 0, Colour = i < kept ? PadPicture.Light : PadPicture.Taken });
        Y += 24;
    }

    /// <summary>What the steps are, by number, each with what it is now or what it asks for.</summary>
    public void Names(IEnumerable<(string Name, string Says, bool Had, PadColour? Ink)> steps)
    {
        foreach (var ((name, says, had, ink), i) in steps.Select((step, i) => (step, i)))
        {
            var words = string.Create(CultureInfo.InvariantCulture, $"{i + 1}. {name}");
            var wide = _measure(words, Text, false) + PadPicture.DetailGap + _measure(says, Text, true) > Width;
            var high = wide ? HeightOf(words) + HeightOf(says) - Room : 34;
            _out.Add(new($"step {i}", PadElementKind.Label, new(X, Y, Width, high), words, Text) { Detail = says, Ink = had ? PadPicture.Light : PadPicture.Dim, ValueInk = ink, DetailBelow = wide });
            Y += high;
        }
        Y += Room;
    }
}
