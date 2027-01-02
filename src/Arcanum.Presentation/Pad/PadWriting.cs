namespace Arcanum.Presentation.Pad;

/// <summary>
/// A writing set on its pages: where its sheet stands and which words and lines each page has, as marks that take the ink of the sheet. The places are those of the accepted prototype (tools/pad_prototype/scenes/reading/kinds.js). What is
/// printed on a sheet, such as the head of a newspaper, keeps its size; the words grow with the text of the interface.
/// </summary>
/// <param name="Pages">Of a book each of its pages, two of which are open.</param>
/// <param name="Picture">The name of the picture that is all there is of this writing.</param>
public sealed record PadWriting(PadWritingKind Kind, PadBox Box, IReadOnlyList<IReadOnlyList<PadMark>> Pages, string? Picture = null)
{
    private const double Words = 28, NameSize = 34, PlaceSize = 26, FootSize = 22;
    /// <summary>The cover round the pages of a book, the place of the stack of their edges at each side, and its least and most.</summary>
    public const double Rim = 15, Slot = 46, Thin = 13, Thick = 42;
    /// <summary>The lines of a plaque's border, which its words keep off.</summary>
    public const double PlaqueSide = 150;

    /// <summary>Where the pictures stand, and the sheet of each kind.</summary>
    public static PadBox BoxOf(PadWritingKind kind) => kind switch
    {
        PadWritingKind.Book => new(110, 42, 1700, 846), PadWritingKind.Note => new(630, 42, 660, 846), PadWritingKind.Newspaper or PadWritingKind.OldNewspaper => new(180, 42, 1548, 846),
        PadWritingKind.Telegram => new(590, 42, 740, 846), PadWritingKind.Plaque => new(330, 42, 1260, 846), _ => new(180, 42, 1560, 846)
    };

    /// <summary>How many times there is something else to see: the pairs of a book, the sheets of the others.</summary>
    public int Count => Kind == PadWritingKind.Book ? (Pages.Count + 1) / 2 : Math.Max(1, Pages.Count);

    /// <summary>The pages of an open book.</summary>
    public PadBox Left => new(Box.X + Rim + Slot, Box.Y + Rim, Box.Width / 2 - Rim - Slot, Box.Height - 2 * Rim);
    public PadBox Right => Left with { X = Box.CentreX };

    private readonly record struct Line(string Text, PadLetter Letter, bool Centred, bool Heads, bool Dim);

    /// <summary>Sets a text on the pages of its kind.</summary>
    /// <param name="name">The name of the thing, which only a book of ours shows.</param>
    /// <param name="grown">How much larger the player wants the words (<see cref="PadLook.Text"/>).</param>
    public static PadWriting Of(PadReadingText text, string name, double grown, PadLetterMeasure measure)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(measure);
        var (kind, box) = (text.Kind, BoxOf(text.Kind));
        return new(kind, box, kind switch
        {
            PadWritingKind.Book => Book(text, name, box, grown, measure), PadWritingKind.Newspaper or PadWritingKind.OldNewspaper => News(text, box, grown, measure), PadWritingKind.Telegram => Telegram(text, box, grown, measure),
            PadWritingKind.Plaque => Loose(text, box, (PlaqueSide, 92, 92), 30 * grown, PadLetter.Stone, measure), _ => Loose(text, box, (50, 48, 48), Words * grown, PadLetter.Hand, measure),
        });
    }

    // A line of a text by its middle.
    private static PadMark Text(string text, double x, double middle, double size, PadLetter letter, PadLetterMeasure measure, double align = 0, double most = double.PositiveInfinity)
    {
        // What is printed in a place of its own gets smaller before it leaves it.
        while (size > 12 && measure(text, size, letter) > most) size--;
        var wide = measure(text, size, letter);
        return new(PadMarkKind.Text, new(x - wide * align, middle - .43 * size, wide, size), PadPicture.White, size, text) { Letter = letter };
    }

    private static PadMark Rule(double x, double y, double width, double height) => new(PadMarkKind.Fill, new(x, y, width, height), PadPicture.White) { Strength = .86 };

    private static List<Line> Broken(IReadOnlyList<PadReadingPart> parts, double width, double size, PadLetterMeasure measure) =>
        [.. parts.SelectMany(part => PadPicture.Lines(part.Text, width, size, false, int.MaxValue, (words, high, _) => measure(words, high, part.Letter)).Select(line => new Line(line, part.Letter, part.Centred, part.Heads, part.Picture)))];

    // No page begins with a free line or ends with a heading.
    private static List<List<Line>> Paged(List<Line> lines, int most)
    {
        List<List<Line>> pages = [[]];
        for (var i = 0; i < lines.Count; i++)
        {
            if (pages[^1].Count == most) pages.Add([]);
            if (pages[^1].Count == 0 && lines[i].Text.Length == 0) continue;
            var heads = lines.Skip(i).TakeWhile(line => line.Heads).Count();
            if (heads > 0 && pages[^1].Count > 0 && (i == 0 || !lines[i - 1].Heads) && pages[^1].Count + heads + 2 > most) pages.Add([]);
            pages[^1].Add(lines[i]);
        }
        if (pages.Count > 1 && pages[^1].Count == 0) pages.RemoveAt(pages.Count - 1);
        return pages;
    }

    private static IEnumerable<PadMark> Set(List<Line> lines, double x, double y, double width, double size, double pitch, PadLetterMeasure measure) => lines.Select((line, i) => (line, i)).Where(set => set.line.Text.Length > 0)
        .Select(set => Text(set.line.Text, set.line.Centred ? x + width / 2 : x, y + pitch * (set.i + .5), size, set.line.Letter, measure, set.line.Centred ? .5 : 0) with { Strength = set.line.Dim ? .8 : 1 });

    private static IReadOnlyList<IReadOnlyList<PadMark>> Book(PadReadingText text, string name, PadBox box, double grown, PadLetterMeasure measure)
    {
        const double near = 60, far = 50, head = 52, top = 96, foot = 44;
        var sheet = new PadWriting(PadWritingKind.Book, box, []);
        var (size, width) = (Words * grown, sheet.Left.Width - near - far);
        var pitch = size * PadLetters.Pitch(PadLetter.Book);
        var pages = Paged(Broken(text.Parts, width, size, measure), (int)((sheet.Left.Height - top - foot) / pitch));
        // The last pair is whole, so its right page says where the reader is.
        return [.. Enumerable.Range(0, (pages.Count + 1) / 2 * 2).Select(number =>
        {
            var (left, at) = (number % 2 == 0, number % 2 == 0 ? sheet.Left : sheet.Right);
            var x = at.X + (left ? far : near);
            var marks = new List<PadMark>();
            if (left && name.Length > 0) marks.AddRange(Name(name, x, at.Y + head, width, grown, measure));
            if (!left && pages.Count > 1) marks.Add(Text(number < pages.Count ? $"{number} and {number + 1} of {pages.Count}" : $"{number} of {pages.Count}", x + width, at.Y + head, PlaceSize * grown, PadLetter.Interface, measure, 1));
            if (number < pages.Count) marks.AddRange(Set(pages[number], x, at.Y + top, width, size, pitch, measure));
            return (IReadOnlyList<PadMark>)marks;
        })];
    }

    // In one line, smaller where it is long, or in two.
    private static IEnumerable<PadMark> Name(string name, double x, double middle, double width, double grown, PadLetterMeasure measure)
    {
        var size = NameSize * grown;
        while (size > PlaceSize && measure(name, size, PadLetter.Name) > width) size--;
        var lines = PadPicture.Lines(name, width, size, true, 2, (words, high, _) => measure(words, high, PadLetter.Name));
        return lines.Select((line, i) => Text(line, x, middle + (i - (lines.Count - 1) / 2d) * size * 1.15, size, PadLetter.Name, measure));
    }

    private static IReadOnlyList<IReadOnlyList<PadMark>> Loose(PadReadingText text, PadBox box, (double Side, double Top, double Foot) free, double size, PadLetter letter, PadLetterMeasure measure, IReadOnlyList<PadMark>? printed = null)
    {
        var (width, pitch) = (box.Width - 2 * free.Side, size * PadLetters.Pitch(letter));
        var most = (int)((box.Height - free.Top - free.Foot) / pitch);
        var pages = Paged(Broken(text.Parts, width, size, measure), most);
        return [.. pages.Select((lines, page) =>
        {
            // The words of a plaque stand in the middle of it.
            var down = text.Kind == PadWritingKind.Plaque && pages.Count == 1 ? (most - lines.Count) * pitch / 2 : 0;
            return (IReadOnlyList<PadMark>)[.. printed ?? [], .. Set(lines, box.X + free.Side, box.Y + free.Top + down, width, size, pitch, measure),
                .. pages.Count > 1 ? [Text($"{page + 1} of {pages.Count}", box.CentreX, box.Bottom - 32, FootSize, PadLetter.Interface, measure, .5)] : Array.Empty<PadMark>()];
        })];
    }

    /// <summary>The two small frames in the head of a telegram, in its box.</summary>
    public static (PadBox Left, PadBox Right) TelegramFrames(PadBox box) => (new(box.X + 24, box.Y + 18, 136, 134), new(box.Right - 160, box.Y + 18, 136, 134));

    // The form: the class of the service at the left, the signs at the right, the office and its service between them, and the small print under these.
    private static IReadOnlyList<IReadOnlyList<PadMark>> Telegram(PadReadingText text, PadBox box, double grown, PadLetterMeasure measure)
    {
        const double words = 18;
        var (left, right) = TelegramFrames(box);
        var (printed, form) = (new List<PadMark>(), (Func<int, string>)(line => text.Header.ElementAtOrDefault(line) ?? string.Empty));
        foreach (var (frame, heads, rows) in new[] { (left, new[] { 0, 1 }, new[] { 2, 3, 4 }), (right, [7], [8, 9, 10]) })
        {
            var (pitch, head) = ((frame.Height - 5) / 5, 2 * (frame.Height - 5) / 5);
            for (var i = 0; i < heads.Length; i++) printed.Add(Text(form(heads[i]), frame.CentreX, frame.Y + head * (i + .5) / heads.Length + 1, words, PadLetter.News, measure, .5, frame.Width - 14));
            for (var i = 0; i < rows.Length; i++)
            {
                printed.Add(Rule(frame.X + 6, frame.Y + head + i * pitch, frame.Width - 12, 1.2));
                printed.Add(Text(form(rows[i]), frame.X + 12, frame.Y + head + (i + .5) * pitch + 1, words, PadLetter.News, measure, 0, frame.Width - 28));
            }
        }
        for (var i = 0; i < 2; i++) printed.Add(Text(form(5 + i), box.CentreX, box.Y + 106 + i * 34, 32, PadLetter.Office, measure, .5, right.X - left.Right - 16));
        // The game's own small print is long: the rule and the message go down with it.
        var small = Broken([new(form(11), Centred: true, PadLetter.News)], box.Width - 88, words, measure);
        for (var i = 0; i < small.Count; i++) printed.Add(Text(small[i].Text, box.CentreX, box.Y + 182 + i * 21, words, PadLetter.News, measure, .5));
        var down = (small.Count - 1) * 21;
        printed.AddRange(Double(box.X + 44, box.Y + 204 + down, box.Width - 88));
        printed.RemoveAll(mark => mark.Kind == PadMarkKind.Text && mark.Text.Length == 0);
        return Loose(text, box, (50, 226 + down, 54), 26 * grown, PadLetter.Wire, measure, printed);
    }

    private static PadMark[] Double(double x, double y, double width) => [Rule(x, y, width, 2.4), Rule(x, y + 5, width, 1.4)];

    // The first news stands over two columns, the others one under the other down all of them. Larger letters have fewer columns, or a line would hold two words.
    private static IReadOnlyList<IReadOnlyList<PadMark>> News(PadReadingText text, PadBox box, double grown, PadLetterMeasure measure)
    {
        const double side = 50, gap = 40, top = 150, foot = 118, upper = 24, lower = 94, line = 120, least = 11, small = 20;
        var (size, inner, x) = (24 * grown, box.Width - 2 * side, box.X + side);
        var (pitch, columns, room) = (size * PadPicture.LinePitch * .9, Math.Clamp((int)((inner + gap) / (least * size + gap)), 2, 4), box.Height - top - foot);
        var width = (inner - (columns - 1) * gap) / columns;
        var (wide, pages, first) = (2 * width + gap, new List<List<PadMark>> { new() }, new List<PadMark>());
        var high = 0d;
        foreach (var part in text.Headline)
        {
            var large = part.Letter == PadLetter.Headline ? 46 * grown : size;
            var step = large * PadPicture.LinePitch * (part.Letter == PadLetter.Headline ? .84 : .9);
            foreach (var words in Broken([part], wide - 20, large, measure)) { if (words.Text.Length > 0) first.Add(Text(words.Text, x + wide / 2, box.Y + top + high + step / 2, large, part.Letter, measure, .5)); high += step; }
        }
        // A headline that is taller than its page goes on as news does.
        var (body, over) = (text.Parts, high > room / 2);
        if (over) (body, high, first) = ([.. text.Headline, new(string.Empty), .. text.Parts], 0, []);
        else if (high > 0) high += 22;
        var (page, column) = (0, 0);
        double Start() => page == 0 && column < 2 ? high : 0;
        var y = Start();
        void Next() { if (++column == columns) { (column, page) = (0, page + 1); pages.Add([]); } y = Start(); }
        double Left() => x + column * (width + gap);
        foreach (var part in body) Lay(part);
        // Old news fill what is left of the last page, as many as stand there whole.
        foreach (var filler in text.Fillers)
        {
            var (at, number, marks) = ((page, column, y), pages.Count, pages[page].Count);
            if (y > Start()) Lay(new(string.Empty));
            foreach (var part in filler) Lay(part);
            if (pages.Count == number) continue;
            pages.RemoveRange(number, pages.Count - number);
            (page, column, y) = at;
            pages[page].RemoveRange(marks, pages[page].Count - marks);
            break;
        }

        void Lay(PadReadingPart part)
        {
            if (part.Text.Length == 0) { if (y > Start()) y += pitch * .4; return; }
            var lines = Broken([part], part.Centred ? width - 20 : width, size, measure);
            if (y + (part.Heads ? lines.Count * pitch + 32 + 3 * pitch : pitch) > room && y > Start()) Next();
            if (part.Heads) { pages[page].Add(Rule(Left() + width * .2, box.Y + top + y + 4, width * .6, 1.6)); y += 12; }
            foreach (var words in lines)
            {
                if (y + pitch > room) Next();
                pages[page].Add(Text(words.Text, part.Centred ? Left() + width / 2 : Left(), box.Y + top + y + pitch / 2, size, part.Letter, measure, part.Centred ? .5 : 0) with { Strength = part.Picture ? .8 : 1 });
                y += pitch;
            }
            if (part.Heads) { y += 4; pages[page].Add(Rule(Left() + width * .2, box.Y + top + y + 4, width * .6, 1.6)); y += 16 - pitch * .4; }
        }
        if (pages.Count > 1 && pages[^1].Count == 0) pages.RemoveAt(pages.Count - 1);
        string Head(int place) => text.Header.ElementAtOrDefault(place) ?? string.Empty;
        return [.. pages.Select((marks, number) =>
        {
            var (middle, under) = (box.Y + (upper + lower) / 2 + 3, box.Y + (lower + line + 25) / 2);
            // The right box tells the page where there are more than one.
            var (place, mast) = (pages.Count > 1 ? $"{number + 1} of {pages.Count}" : Head(2), text.Kind == PadWritingKind.OldNewspaper ? PadLetter.OldMasthead : PadLetter.Masthead);
            List<PadMark> all = [.. Double(x, box.Y + upper, inner), .. Double(x, box.Y + lower, inner), .. Double(x, box.Y + line + 20, inner),
                Text(Head(1), box.CentreX, middle, 48, mast, measure, .5, inner - 290), Text(Head(0), x + 64, middle, 24, PadLetter.Narrow, measure, .5, 112),
                Text(place, x + inner - 64, middle, 24, pages.Count > 1 ? PadLetter.Interface : PadLetter.Narrow, measure, .5, 112), Text(Head(3), x + 6, under, small, PadLetter.News, measure, 0, inner / 4),
                Text(Head(4), box.CentreX, under, small, PadLetter.News, measure, .5, inner / 2 - 20), Text(Head(5), x + inner - 6, under, small, PadLetter.News, measure, 1, inner / 4)];
            foreach (var at in new[] { x, x + inner - 128 }) all.Add(new(PadMarkKind.Frame, new(at, box.Y + upper + 14, 128, lower - upper - 22), PadPicture.White, 2) { Strength = .86 });
            for (var i = 1; i < columns; i++) { var from = number == 0 && i == 1 ? high : 0; all.Add(Rule(x + i * (width + gap) - gap / 2 - 1, box.Y + top + from, 2, room - from)); }
            all.RemoveAll(mark => mark.Kind == PadMarkKind.Text && mark.Text.Length == 0);
            return (IReadOnlyList<PadMark>)[.. all, .. number == 0 ? first : [], .. marks];
        })];
    }
}
