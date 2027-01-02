namespace Arcanum.Presentation.Pad;

/// <summary>
/// What the writings lie on, as marks of the parts of the kit and of shades: the cover of a book with the stacks of its page edges, a page of it, a page of a journal, a plaque, and the torn or cut outline of a loose sheet.
/// The places and numbers are those of the accepted prototype (tools/pad_prototype/library/paper.js).
/// </summary>
public static class PadPaper
{
    /// <summary>The kinds of the style without which a writing is drawn plainly.</summary>
    private static readonly string[] Needed = ["paper", "paper.sheet", "book.cover", "book.band", "book.stack.left", "book.stack.right", "book.leaf.left", "book.leaf.right", "paper.old", "plaque", "plaque.band"];

    /// <summary>The paper of the sheets that lie inside a newspaper, the uppermost first, and of the back of a corner.</summary>
    public static readonly PadColour Back = new(0xb9, 0xb0, 0xa0);
    private static readonly PadColour[] Inside = [Back, new(0xa5, 0x9c, 0x8c), new(0x8f, 0x87, 0x78)];
    private const double Gutter = 26;
    /// <summary>The roles of a panel that is a page of a journal (<see cref="PadElement.Part"/>: how much of it lies before the page) or a loose sheet, and of the words on them.</summary>
    internal const string JournalRole = "journal", SheetRole = "paper.sheet", InkRole = "ink";

    public static bool Dresses(PadKit? kit) => kit is not null && Needed.All(kind => kit.For(kind) is not null);

    private static PadColour Dark(double strength) => new(0, 0, 0, Alpha(strength));
    private static PadColour Soot(double strength) => new(10, 8, 6, Alpha(strength));
    private static byte Alpha(double strength) => (byte)Math.Round(255 * strength);

    /// <summary>A box whose colour goes over into another, from the left to the right or down.</summary>
    public static PadMark Grade(PadBox box, PadColour from, PadColour to, bool down = false) => new(PadMarkKind.Grade, box, from) { Edge = to, Turned = down };

    /// <summary>An open book without its pages.</summary>
    /// <param name="part">How much of it lies at the left, 0 to 1.</param>
    public static void Cover(List<PadMark> marks, PadKit kit, PadWriting book, double part)
    {
        ArgumentNullException.ThrowIfNull(book);
        var (left, right) = (book.Left, book.Right);
        PadDress.Lay(marks, kit, "book.cover", "", book.Box);
        foreach (var y in new[] { book.Box.Y + 3, book.Box.Bottom - 15 }) PadDress.Lay(marks, kit, "book.band", "", new(left.Right - 48, y, 96, 12));
        Stack(marks, kit, left.X, left, part, false);
        Stack(marks, kit, right.Right, left, 1 - part, true);
    }

    // The edges of the pages beside the open one: their shade on the cover, they themselves, and the shade of the page on them.
    private static void Stack(List<PadMark> marks, PadKit kit, double x, PadBox page, double part, bool right)
    {
        var thick = PadLeaves.Mix(PadWriting.Thin, PadWriting.Thick, Math.Clamp(part, 0, 1));
        var (y, high) = (page.Y, page.Height);
        marks.Add(right ? Grade(new(x + thick, y + 2, 9, high), Dark(.55), Dark(0)) : Grade(new(x - thick - 9, y + 2, 9, high), Dark(0), Dark(.55)));
        PadDress.Lay(marks, kit, right ? "book.stack.right" : "book.stack.left", "", new(right ? x : x - thick, y, thick, high));
        marks.Add(right ? Grade(new(x, y, 7, high), Dark(.5), Dark(0)) : Grade(new(x - 5, y, 5, high), Dark(0), Dark(.5)));
    }

    /// <summary>A page of a book from the spine to its open side.</summary>
    /// <param name="seen">Only what lies in here shows.</param>
    public static void Leaf(List<PadMark> marks, PadKit kit, PadBox box, bool right, PadBox? seen = null)
    {
        ArgumentNullException.ThrowIfNull(marks);
        PadDress.Lay(marks, kit, right ? "book.leaf.right" : "book.leaf.left", "", box, seen: seen);
        if (seen is not null) return;
        marks.Add(new(PadMarkKind.Fill, new(box.X, box.Y, box.Width, 1), PadPicture.White with { A = 128 }));
        marks.Add(new(PadMarkKind.Fill, new(right ? box.Right - 1 : box.X, box.Y, 1, box.Height), PadPicture.White with { A = 76 }));
    }

    /// <summary>Where the page of a journal lies in the box of its cover.</summary>
    public static PadBox Journal(PadBox box) => new(box.X + Gutter, box.Y + PadWriting.Rim, box.Width - Gutter - PadWriting.Rim - PadWriting.Slot, box.Height - 2 * PadWriting.Rim);

    /// <summary>The right page of a journal, with the last of the left one going into the spine; false when the kit has not all of it.</summary>
    /// <param name="part">How much of the journal lies before it.</param>
    public static bool Journal(List<PadMark> marks, PadKit? kit, PadBox box, double part)
    {
        if (!Dresses(kit)) return false;
        var page = Journal(box);
        PadDress.Lay(marks, kit, "book.cover", "", box);
        Stack(marks, kit!, page.Right, page, 1 - part, true);
        Leaf(marks, kit!, page with { X = page.X - page.Width }, false, new(box.X, page.Y, Gutter, page.Height));
        Leaf(marks, kit!, page, true);
        return true;
    }

    /// <summary>The stone of a plaque with its carved border.</summary>
    public static void Plaque(List<PadMark> marks, PadKit kit, PadBox box)
    {
        PadDress.Lay(marks, kit, "plaque", "", box);
        foreach (var x in new[] { box.X + 34, box.Right - 98 }) PadDress.Lay(marks, kit, "plaque.band", "", new(x, box.Y + 34, 64, box.Height - 68));
    }

    /// <summary>The sheets inside a newspaper, which show at its right side, the lowest first.</summary>
    public static IEnumerable<PadMark> Under(PadWritingKind kind, PadBox box) => !News(kind) ? [] : Enumerable.Range(1, 3).Reverse().SelectMany(i =>
    {
        var edge = new PadBox(box.Right - 12, box.Y + 5 + i * 3, 12 + i * 4, box.Height - 9 - i * 5);
        return new[] { Grade(new(edge.Right, edge.Y + 2, 5, edge.Height), Dark(.35), Dark(0)), new(PadMarkKind.Fill, edge, Inside[i - 1]) };
    });

    private static bool News(PadWritingKind kind) => kind is PadWritingKind.Newspaper or PadWritingKind.OldNewspaper;

    /// <summary>The paper of a loose sheet, its folds and the marks of its years, for what lies inside its outline.</summary>
    public static void Sheet(List<PadMark> marks, PadKit kit, PadWritingKind kind, PadBox box)
    {
        ArgumentNullException.ThrowIfNull(marks);
        PadDress.Lay(marks, kit, "paper", "", new(box.X - 2, box.Y - 2, box.Width + 13, box.Height + 4));
        if (kind == PadWritingKind.OldNewspaper) PadDress.Lay(marks, kit, "paper.old", "", box);
        if (News(kind))
        {
            // The round fold at the foot, and the right side, where the sheets inside lie.
            var (fold, high, from) = (box.Bottom - .13 * box.Height, .13 * box.Height, 0d);
            var last = 0d;
            foreach (var (until, strength) in new[] { (.45, .13), (.8, .42), (1, .72) }) { marks.Add(Grade(new(box.X - 2, fold + from * high, box.Width + 4, (until - from) * high), Soot(last), Soot(strength), down: true)); (from, last) = (until, strength); }
            marks.Add(Grade(new(box.X + .965 * box.Width, box.Y, .035 * box.Width, box.Height), Soot(0), Soot(.2)));
        }
        if (kind != PadWritingKind.Telegram) return;
        foreach (var part in new[] { .378, .8 })
        {
            var y = box.Y + part * box.Height;
            foreach (var (top, high, colour) in new (double, double, PadColour)[] { (-8, 8, new(40, 26, 10, 11)), (1, 9, new(255, 250, 238, 41)), (-1.5, 1.5, new(40, 26, 10, 15)), (.2, 1.6, new(255, 250, 238, 178)) })
                marks.Add(new(PadMarkKind.Fill, new(box.X, y + top, box.Width, high), colour));
        }
    }

    // How far nicks reach in from above, the right, below and the left; the teeth a newspaper is cut with; how far the lower right corner stands out.
    private static (int Seed, double[] Rough, double Saw, double Lean) Edges(PadWritingKind kind) => kind switch
    {
        PadWritingKind.Newspaper => (487, [0, 1, 0, 1], 6, 0), PadWritingKind.OldNewspaper => (817, [22, 2, 0, 3], 0, 0), PadWritingKind.Telegram => (491, [1, 1, 1, 1], 0, 0), _ => (489, [5, 6, 5, 6], 0, 9)
    };

    /// <summary>The outline of a loose sheet, which its kind alone decides, so it is the same each time.</summary>
    public static IReadOnlyList<(double X, double Y)> Outline(PadWritingKind kind, PadBox box)
    {
        var (number, rough, saw, lean) = Edges(kind);
        var (seed, points) = (number * 7919L, new List<(double X, double Y)>());
        double Random() => (seed = seed * 48271 % 2147483647) / 2147483647d;
        void Side(double length, double far, Action<double, double> at)
        {
            var (count, slow) = ((int)(length / 12), 0d);
            for (var i = 0; i <= count; i++)
            {
                slow = slow * .82 + (Random() - .5) * far * .5;
                var nick = far > 2 && Random() < .05 ? far * (.5 + Random()) : 0;
                at((double)i / count, Math.Max(0, slow * .5 + far * .12 + nick));
            }
        }
        // A torn side: a few far bites with soft flanks, and the fibres of the tear on them.
        void Torn(double length, double far, Action<double, double> at)
        {
            (double Middle, double Wide, double Deep)[] bites = [.. Enumerable.Range(0, 9).Select(i => ((i + .2 + Random() * .6) / 9, .012 + Random() * .04, (.25 + Random() * .75) * far))];
            var (count, slow) = ((int)(length / 4), 0d);
            for (var i = 0; i <= count; i++)
            {
                var part = (double)i / count;
                slow = slow * .7 + (Random() - .5) * 2.4;
                at(part, Math.Max(0, 3 + slow + bites.Max(bite => bite.Deep * Math.Exp(-Math.Pow((part - bite.Middle) / bite.Wide, 4)))));
            }
        }
        void Above(double part, double deep) => points.Add((box.X + part * box.Width, box.Y + deep));
        if (saw > 0) for (var x = 0d; x < box.Width; x += saw) { points.Add((box.X + x, box.Y + 3)); points.Add((box.X + x + saw / 2, box.Y)); }
        else if (rough[0] > 20) Torn(box.Width, rough[0], Above);
        else Side(box.Width, rough[0], Above);
        // Each side begins behind the end of the one before it, so the outline never crosses itself at a corner.
        var (start, end) = (points[0], points[^1]);
        Side(box.Height, rough[1], (part, deep) => { if (box.Y + part * box.Height > end.Y + 1) points.Add((box.Right - deep + lean * part * part, box.Y + part * box.Height)); });
        end = points[^1];
        Side(box.Width, rough[2], (part, deep) => { if (box.Right - part * box.Width + lean * Math.Pow(1 - part, 4) is var x && x < end.X - 1) points.Add((x, box.Bottom - deep)); });
        end = points[^1];
        Side(box.Height, rough[3], (part, deep) => { if (box.Bottom - part * box.Height is var y && y < end.Y - 1 && y > start.Y + 1) points.Add((box.X + deep, y)); });
        return points;
    }
}
