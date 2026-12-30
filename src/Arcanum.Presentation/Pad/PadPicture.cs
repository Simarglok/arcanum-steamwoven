using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>A colour of the pad's interface.</summary>
public readonly record struct PadColour(byte R, byte G, byte B, byte A = 255);

/// <summary>What a mark is: the whole view in one colour, a filled box, its frame, a frame of dashes, one line of text, the sign of a button, a filled triangle that
/// points down, the picture of a thing by its name in <see cref="PadMark.Text"/>, as large as its box allows, in its own proportions and tinted by the colour,
/// a ring that lies on the ground and is open at the back, where the thing it goes around stands, a part of the ground: the rhomb that touches the middle of each side of its box, filled or as a line,
/// a part of the original's map, a line from the corner of the box to the opposite one (its sizes may be negative), and many cells of the ground around the one in the box as one shape.</summary>
public enum PadMarkKind { Cover, Fill, Frame, Dashes, Text, Sign, Tail, Picture, Ring, Ground, GroundLine, Land, Line, Reach }

/// <summary>One thing the canvas draws, in units of 1920 × 1080.</summary>
/// <param name="Size">Of a text and a sign the height of the letters from the top of a tall one to the bottom of a hanging one; of a frame, a ring and a line on the ground the width of its line.</param>
/// <param name="Radius">How round the corners of a box are.</param>
public sealed record PadMark(PadMarkKind Kind, PadBox Box, PadColour Colour, double Size = 0, string Text = "", bool Heavy = false, double Radius = 0)
{
    public PadGroundArea? Reach { get; init; }
    /// <summary>The part of the original's map a <see cref="PadMarkKind.Land"/> shows, in pixels of its picture.</summary>
    public PadBox Source { get; init; }
}

/// <summary>How wide a text is in units of 1920 × 1080, by the font that draws it.</summary>
public delegate double PadMeasure(string text, double size, bool heavy);

/// <summary>
/// The picture of the pad's layers as a list of marks, from the elements and prompts the pad acts by. All looks of the pad's interface are here: the colours, the two
/// signs of the focus (a light fill with heavy dark text, and a frame around it), the plate under a text over the world. No Godot, so a test can read the picture.
/// </summary>
public static class PadPicture
{
    public const double Width = 1920, Height = 1080;
    /// <summary>The line of prompts, in the same place on every layer; it is right-aligned.</summary>
    public static PadBox PromptLine { get; } = new(96, 978, 1728, 48);
    /// <summary>The distance from one line of a text to the next, as a part of its height.</summary>
    public const double LinePitch = 1.45;
    /// <summary>How high what the pad tells beside the prompts reaches with its two lines.</summary>
    public static double NoticeTop => PromptLine.Y - PromptText * LinePitch;
    /// <summary>The free space beside the text of an entry or a plate.</summary>
    public const double Padding = 18;
    /// <summary>How far the tail of a plate reaches down.</summary>
    public const double Tail = 26;

    public static readonly PadColour Page = new(0x26, 0x26, 0x26), Plate = new(0x20, 0x20, 0x20), Border = new(0x6a, 0x6a, 0x6a), Light = new(0xf2, 0xf2, 0xf2), Dark = new(0x11, 0x11, 0x11),
        White = new(255, 255, 255), Faint = new(255, 255, 255, 70), Ground = new(0x1b, 0x1b, 0x1b), Line = new(0x44, 0x44, 0x44),
        Dim = new(0xc4, 0xc4, 0xc4), Off = new(0xa6, 0xa6, 0xa6), OffDark = new(0x50, 0x50, 0x50), Shade = new(0, 0, 0, 115), Lit = new(0xf2, 0xf2, 0xf2, 70), Reached = new(0x9c, 0xc4, 0xff, 44),
        Blue = new(0x9c, 0xc4, 0xff), Green = new(0x8c, 0xd9, 0x9a), Red = new(0xff, 0xa5, 0x9c);

    private const double FocusGap = 4, FocusLine = 4, Margin = 4, PromptText = 22, SignHeight = 40, PromptGap = 12, PictureWidth = 88, NoticeWidth = 800, RingLine = 5, GroundLine = 3, ThingText = 22;
    private const string Cut = "…";

    /// <summary>Where the 1920 × 1080 of the layers lie in a view: as large as they fit, in its middle. A view of 16:10 has a free strip above and below.</summary>
    public static (double Scale, double X, double Y) Place(double width, double height)
    {
        var scale = Math.Min(width / Width, height / Height);
        return (scale, (width - Width * scale) / 2, (height - Height * scale) / 2);
    }

    /// <summary>The marks of the layers that show now, in the order they are drawn. Empty while the original's screen is on top.</summary>
    /// <param name="lineFrom">Where the line of prompts is free from; what the pad tells there begins behind it.</param>
    public static IReadOnlyList<PadMark> Draw(PadStack stack, GlyphFamily family, PadHoldMode holds, PadMeasure measure, double lineFrom = 0)
    {
        ArgumentNullException.ThrowIfNull(stack);
        ArgumentNullException.ThrowIfNull(measure);
        var marks = new List<PadMark>();
        if (stack.LeavesInputToOriginal) return marks;
        var layers = stack.Layers;
        var from = layers.Count - 1;
        while (from > 0 && !layers[from].Layer.CoversWorld) from--;
        for (var i = from; i < layers.Count; i++)
        {
            var page = layers[i];
            if (page.Layer.CoversWorld) marks.Add(new(PadMarkKind.Cover, default, Page));
            else if (page.Layer.StopsWorld) marks.Add(new(PadMarkKind.Cover, default, Shade));
            var elements = page.Elements();
            var focus = stack.FocusOn(page);
            // The focus is drawn last, so its frame lies over the neighbours.
            foreach (var element in elements) if (element.Id != focus && !element.Hidden) Element(marks, element, false, false, Plated(page, elements, element), family, measure);
            if (elements.FirstOrDefault(element => element.Id == focus) is { } held) Element(marks, held, true, ReferenceEquals(page, stack.Top), true, family, measure);
        }
        var free = Prompts(marks, stack.Prompts(family, holds), measure);
        if (stack.Notice?.Invoke() is { Length: > 0 } notice) Notice(marks, notice, Math.Max(PromptLine.X, lineFrom), free, measure);
        return marks;
    }

    /// <summary>The marks of the HUD, which lies over the world on a canvas of its own and never has the focus.</summary>
    public static IReadOnlyList<PadMark> DrawHud(IReadOnlyList<PadElement> elements, PadMeasure measure, GlyphFamily family = GlyphFamily.Xbox)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(measure);
        var marks = new List<PadMark>();
        foreach (var element in elements) Element(marks, element, false, false, OnOwnPlate(elements, element), family, measure);
        return marks;
    }

    // Text over the world or over another layer lies on a plate of its own when no panel is under it.
    private static bool Plated(IPadPage page, IReadOnlyList<PadElement> elements, PadElement element) => element.Kind == PadElementKind.Entry
        || !page.Layer.CoversWorld && OnOwnPlate(elements, element);

    private static bool OnOwnPlate(IReadOnlyList<PadElement> elements, PadElement element) => element.Kind != PadElementKind.Panel && HasText(element) && !elements.Any(panel => panel.Kind == PadElementKind.Panel && Holds(panel.Box, element.Box));

    private static bool HasText(PadElement element) => element.Text.Length > 0 || element.Detail.Length > 0;

    private static bool HasSign(PadElement element) => element.Button != ControllerButtons.None || element.Trigger != PromptTrigger.None;

    private static bool Holds(PadBox outer, PadBox inner) => outer.X <= inner.X && outer.Y <= inner.Y && outer.Right >= inner.Right && outer.Bottom >= inner.Bottom;

    private static PadBox Around(PadBox box, double by) => new(box.X - by, box.Y - by, box.Width + 2 * by, box.Height + 2 * by);

    /// <param name="focus">The element has the focus of its layer.</param>
    /// <param name="top">Its layer is the top one. The focus of a layer below stays marked by a light border alone.</param>
    private static void Element(List<PadMark> marks, PadElement element, bool focus, bool top, bool plated, GlyphFamily family, PadMeasure measure)
    {
        var box = element.Box;
        if (element.Kind == PadElementKind.Scroll)
        {
            marks.Add(new(PadMarkKind.Fill, box, Dark));
            marks.Add(new(PadMarkKind.Fill, element.Thumb, Dim));
            return;
        }
        if (element.Kind == PadElementKind.Gauge)
        {
            marks.Add(new(PadMarkKind.Fill, box, Dark));
            if (element.Part > 0) marks.Add(new(PadMarkKind.Fill, box with { Width = box.Width * element.Part }, element.Colour));
            marks.Add(new(PadMarkKind.Frame, box, Border, 1));
            return;
        }
        if (element.Kind == PadElementKind.Ring)
        {
            Edged(PadMarkKind.Ring, box, RingLine, 0);
            return;
        }
        if (element.Kind == PadElementKind.Land)
        {
            marks.Add(new(PadMarkKind.Fill, box, Dark));
            marks.Add(new(PadMarkKind.Land, box, Light) { Source = element.Source });
            marks.Add(new(PadMarkKind.Frame, box, Border, 2));
            return;
        }
        if (element.Kind == PadElementKind.Line) { Edged(PadMarkKind.Line, box, 4, 0); return; }
        if (element.Kind == PadElementKind.Cursor)
        {
            var (middle, level, half) = (box.CentreX, box.CentreY, box.Width / 2);
            Edged(PadMarkKind.Frame, box, 4, half);
            foreach (var arm in new PadBox[] { new(middle - half, level, half - 8, 0), new(middle + 8, level, half - 8, 0), new(middle, level - half, 0, half - 8), new(middle, level + 8, 0, half - 8) }) Edged(PadMarkKind.Line, arm, 4, 0);
            return;
        }
        if (element.Kind == PadElementKind.Spot)
        {
            // The hero is a wedge that points down at the place; everything else is round.
            if (element.Tail is not null)
            {
                marks.Add(new(PadMarkKind.Tail, new(box.X - 5, box.Y - 4, box.Width + 10, box.Height + 7), Dark));
                marks.Add(new(PadMarkKind.Tail, box, Light));
                return;
            }
            marks.Add(new(PadMarkKind.Fill, box, element.Marked ? Light : Dark, Radius: box.Width / 2));
            marks.Add(new(PadMarkKind.Frame, box, element.Marked ? Dark : Light, 3, Radius: box.Width / 2));
            if (element.Text.Length == 0) return;
            var wide = measure(element.Text, element.TextSize, true);
            marks.Add(new(PadMarkKind.Text, new(box.CentreX - wide / 2, box.CentreY - element.TextSize / 2, wide, element.TextSize), element.Marked ? Dark : Light, element.TextSize, element.Text, true));
            return;
        }
        if (element.Kind == PadElementKind.Grid)
        {
            marks.Add(new(PadMarkKind.Fill, box, Ground));
            for (var i = 0; i <= element.Cells.Columns; i++) marks.Add(new(PadMarkKind.Fill, new(box.X + i * box.Width / element.Cells.Columns - 1, box.Y, 2, box.Height), Line));
            for (var i = 0; i <= element.Cells.Rows; i++) marks.Add(new(PadMarkKind.Fill, new(box.X, box.Y + i * box.Height / element.Cells.Rows - 1, box.Width, 2), Line));
            return;
        }
        if (element.Kind == PadElementKind.Reach)
        {
            marks.Add(new(PadMarkKind.Reach, box, Reached, 2) { Reach = element.Reach });
            return;
        }
        if (element.Kind == PadElementKind.Ground)
        {
            // A cell that is meant and not reached is dark, with a thin line.
            if (element.Grey)
            {
                marks.Add(new(PadMarkKind.Ground, box, Shade));
                marks.Add(new(PadMarkKind.GroundLine, box, Off, GroundLine - 1));
                return;
            }
            marks.Add(new(PadMarkKind.Ground, box, Lit));
            marks.Add(new(PadMarkKind.GroundLine, box, Dark, GroundLine + 4));
            marks.Add(new(PadMarkKind.GroundLine, box, Light, GroundLine));
            return;
        }
        var on = focus && top;
        if (element.Kind == PadElementKind.Thing) { Thing(marks, element, focus, on, measure); return; }
        // The frame of the focus lies on a dark ground of its own, so it stands out from a light world as well.
        const double outside = FocusGap + FocusLine;
        if (on) marks.Add(new(PadMarkKind.Fill, Around(box, outside + 2), Plate));
        if (plated || element.Kind == PadElementKind.Panel)
        {
            marks.Add(new(PadMarkKind.Fill, box, on ? Light : Plate));
            if (element.Part > 0) marks.Add(new(PadMarkKind.Fill, box with { Width = box.Width * element.Part }, on ? Off : OffDark));
            // What cannot act now is told by its dashes as well as by its grey.
            marks.Add(new(element.Grey ? PadMarkKind.Dashes : PadMarkKind.Frame, box, on ? element.Grey ? OffDark : Light : focus || element.Marked ? Light : Border, 2));
        }
        // It begins inside the lower border, so the plate and its tail are one shape.
        if (element.Tail is { } tail) marks.Add(new(PadMarkKind.Tail, new(tail - 22, box.Bottom - 2, 44, Tail), Plate));
        if (on) marks.Add(new(PadMarkKind.Frame, Around(box, outside), Light, FocusLine));
        if (!HasText(element) && !HasSign(element) && element.Picture is null) return;
        var ink = on ? element.Grey ? OffDark : Dark : element.Grey ? Off : element.Ink ?? Light;
        var side = plated || element.Kind == PadElementKind.Panel ? Padding : 0;
        var (left, right) = (box.X + side, box.Right - side);
        if (HasSign(element))
        {
            var (sign, width) = Sign(PromptStrip.PadInputLabel(family, new(element.Id, PromptContext.Modal, string.Empty, element.Button, element.Trigger)), left, box.CentreY, ink, measure);
            marks.Add(sign);
            left += width + 10;
        }
        if (element.Picture is { } picture)
        {
            if (picture.Length > 0) marks.Add(new(PadMarkKind.Picture, new(left, box.Y + Margin, PictureWidth, box.Height - 2 * Margin), White, Text: picture));
            left += PictureWidth + 14;
        }
        var (size, heavy) = (element.TextSize, on || element.Kind == PadElementKind.Title || element.Marked);
        if (element.Detail.Length > 0)
        {
            var detail = Short(element.Detail, right - left, size, heavy, measure);
            var width = measure(detail, size, heavy);
            marks.Add(new(PadMarkKind.Text, new(right - width, box.CentreY - size / 2, width, size), on ? ink : element.Grey ? Off : element.Ink ?? Dim, size, detail, heavy));
            right -= width + 14;
        }
        if (element.Text.Length == 0 || right <= left) return;
        var pitch = size * LinePitch;
        var lines = Lines(element.Text, right - left, size, heavy, Math.Max(1, (int)((box.Height - 2 * Margin + pitch - size) / pitch)), measure);
        // Text to read starts at the top; everything else stands in the middle of its box.
        var y = element.Kind == PadElementKind.Reading ? box.Y + (plated ? Padding / 2 : 0) : box.CentreY - ((lines.Count - 1) * pitch + size) / 2;
        foreach (var line in lines)
        {
            var width = measure(line, size, heavy);
            var from = element.Centred ? (left + right - width) / 2 : left;
            marks.Add(new(PadMarkKind.Text, new(from, y, width, size), ink, size, line, heavy));
            if (element.Struck && line.Length > 0) marks.Add(new(PadMarkKind.Fill, new(from, y + size * .58, width, 2), ink));
            y += pitch;
        }

        // Dark around light, so it is seen on snow and at night.
        void Edged(PadMarkKind kind, PadBox at, double line, double radius)
        {
            marks.Add(new(kind, at, Dark, line + 4, Radius: radius));
            marks.Add(new(kind, at, Light, line, Radius: radius));
        }
    }

    // A thing in its cells or in its place on the body. In focus and grey it is in hand over cells that are taken: its outline is red and of dashes. Out of focus its count stands on a dark ground, so it is read over any picture.
    private static void Thing(List<PadMark> marks, PadElement element, bool focus, bool on, PadMeasure measure)
    {
        var box = element.Box;
        const double outside = FocusGap + FocusLine;
        if (on) marks.Add(new(PadMarkKind.Fill, Around(box, outside + 2), Plate));
        marks.Add(new(PadMarkKind.Fill, box, on ? Light : Plate));
        marks.Add(new(PadMarkKind.Frame, box, on || focus || element.Marked ? Light : element.Grey ? Line : Border, 2));
        if (on) marks.Add(new(element.Grey ? PadMarkKind.Dashes : PadMarkKind.Frame, Around(box, outside), element.Grey ? Red : Light, FocusLine));
        var inside = Around(box, -Margin);
        if (element.Detail.Length > 0)
        {
            var name = Short(element.Detail, inside.Width, ThingText, on, measure);
            var width = measure(name, ThingText, on);
            marks.Add(new(PadMarkKind.Text, new(box.CentreX - width / 2, inside.Y, width, ThingText), on ? Dark : element.Grey ? Off : Dim, ThingText, name, on));
            inside = inside with { Y = inside.Y + ThingText + 4, Height = inside.Height - ThingText - 4 };
        }
        if (element.Picture is { Length: > 0 } picture) marks.Add(new(PadMarkKind.Picture, inside, element.Grey && !on ? Faint : element.Ink ?? White, Text: picture));
        if (element.Text.Length == 0) return;
        var wide = measure(element.Text, element.TextSize, true);
        var count = new PadBox(inside.Right - wide - 4, inside.Bottom - element.TextSize - 4, wide + 4, element.TextSize + 4);
        marks.Add(new(PadMarkKind.Fill, count, on ? Light : Plate));
        marks.Add(new(PadMarkKind.Text, new(count.X + 2, count.Y + 2, wide, element.TextSize), on ? Dark : element.Grey ? Off : Light, element.TextSize, element.Text, true));
    }

    // The left end of the prompts comes back: what is before it is free.
    private static double Prompts(List<PadMark> marks, IReadOnlyList<PadPrompt> prompts, PadMeasure measure)
    {
        var pills = Pills(prompts, measure);
        for (var i = 0; i < prompts.Count; i++)
        {
            var (prompt, pill, words) = pills[i];
            marks.Add(new(PadMarkKind.Fill, pill, Plate, Radius: pill.Height / 2));
            // How far the hold is: the pill fills from the left.
            if (prompt.Held > 0) marks.Add(new(PadMarkKind.Fill, pill with { Width = Math.Max(pill.Height, pill.Width * Math.Min(1, prompt.Held)) }, OffDark, Radius: pill.Height / 2));
            marks.Add(new(PadMarkKind.Frame, pill, Border, 2, Radius: pill.Height / 2));
            var (sign, width) = Sign(prompt.Sign, pill.X + 4, pill.CentreY, Light, measure);
            marks.Add(sign);
            marks.Add(new(PadMarkKind.Text, new(pill.X + 4 + width + 8, pill.CentreY - PromptText / 2, pill.Width - width - 28, PromptText), Light, PromptText, words));
        }
        return (pills.Count > 0 ? pills[0].Box.X : PromptLine.Right) - PromptGap;
    }

    /// <summary>Where the prompts stand in their line, each with its words.</summary>
    public static IReadOnlyList<(PadPrompt Prompt, PadBox Box, string Words)> Pills(IReadOnlyList<PadPrompt> prompts, PadMeasure measure)
    {
        ArgumentNullException.ThrowIfNull(prompts);
        ArgumentNullException.ThrowIfNull(measure);
        var words = prompts.Select(prompt => prompt.Text.Length == 0 ? "Hold: " + prompt.HeldText
            : (prompt.Lasts ? "Hold: " : "") + prompt.Text + (prompt.HeldText is null ? "" : $", hold: {prompt.HeldText}")).ToArray();
        var widths = prompts.Select((prompt, i) => 4 + Sign(prompt.Sign, 0, 0, Light, measure).Width + 8 + measure(words[i], PromptText, false) + 16).ToArray();
        var line = PromptLine;
        var x = Math.Max(line.X, line.Right - widths.Sum() - PromptGap * Math.Max(0, widths.Length - 1));
        var pills = new List<(PadPrompt, PadBox, string)>();
        for (var i = 0; i < prompts.Count; x += widths[i] + PromptGap, i++) pills.Add((prompts[i], new(x, line.Y, widths[i], line.Height), words[i]));
        return pills;
    }

    /// <summary>The part of a line that lies in a box; null when none does.</summary>
    internal static PadBox? Clip((double X, double Y) from, (double X, double Y) to, PadBox box)
    {
        var (dx, dy, first, last) = (to.X - from.X, to.Y - from.Y, 0d, 1d);
        foreach (var (along, room) in new[] { (-dx, from.X - box.X), (dx, box.Right - from.X), (-dy, from.Y - box.Y), (dy, box.Bottom - from.Y) })
        {
            if (along == 0) { if (room < 0) return null; continue; }
            if (along < 0) first = Math.Max(first, room / along); else last = Math.Min(last, room / along);
        }
        return first >= last ? null : new(from.X + dx * first, from.Y + dy * first, dx * (last - first), dy * (last - first));
    }

    // What the pad tells stands at the left end of the line of prompts, in one or two lines that grow upwards.
    private static void Notice(List<PadMark> marks, string text, double from, double free, PadMeasure measure)
    {
        var line = PromptLine;
        var width = Math.Min(NoticeWidth, free - from);
        if (width < 4 * Padding) return;
        var lines = Lines(text, width - 2 * Padding, PromptText, false, 2, measure);
        var pitch = PromptText * LinePitch;
        var height = line.Height + (lines.Count - 1) * pitch;
        var box = new PadBox(from, line.Bottom - height, lines.Max(part => measure(part, PromptText, false)) + 2 * Padding, height);
        marks.Add(new(PadMarkKind.Fill, box, Plate));
        marks.Add(new(PadMarkKind.Frame, box, Border, 2));
        for (var i = 0; i < lines.Count; i++) marks.Add(new(PadMarkKind.Text, new(box.X + Padding, box.Y + (line.Height - PromptText) / 2 + i * pitch, measure(lines[i], PromptText, false), PromptText), Light, PromptText, lines[i]));
    }

    /// <summary>How wide the plate of a text is that a button's sign stands before; without a button only its text.</summary>
    public static double PlateWidth(string text, double size, ControllerButtons button, GlyphFamily family, PadMeasure measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        return Math.Ceiling(2 * Padding + (button == ControllerButtons.None ? 0 : Sign(ControllerGlyphs.Label(family, button), 0, 0, Light, measure).Width + 10) + measure(text, size, false)) + 1;
    }

    /// <summary>The same for a trigger.</summary>
    public static double PlateWidth(string text, double size, PromptTrigger trigger, GlyphFamily family, PadMeasure measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        return Math.Ceiling(2 * Padding + SignWidth(ControllerButtons.None, trigger, family, measure) + 10 + measure(text, size, false)) + 1;
    }

    /// <summary>How wide the sign of a button or a trigger is.</summary>
    public static double SignWidth(ControllerButtons button, PromptTrigger trigger, GlyphFamily family, PadMeasure measure) =>
        Sign(PromptStrip.PadInputLabel(family, new("sign", PromptContext.Modal, string.Empty, button, trigger)), 0, 0, Light, measure).Width;

    // One letter stands in a circle, a longer name in a round box as wide as it needs; a drawn sign takes the place of a circle.
    private static (PadMark Mark, double Width) Sign(string label, double x, double middle, PadColour ink, PadMeasure measure)
    {
        var round = label.Length <= 1 || PadSigns.Of(label) != PadSign.Letters;
        var width = round ? SignHeight : Math.Max(56, measure(label, PromptText, true) + 20);
        return (new(PadMarkKind.Sign, new(x, middle - SignHeight / 2, width, SignHeight), ink, PromptText, label, true, round ? SignHeight / 2 : 9), width);
    }

    /// <summary>The height of a text that is broken between words at a width.</summary>
    public static double TextHeight(string text, double width, double size, bool heavy, PadMeasure measure) => (Lines(text, width, size, heavy, int.MaxValue, measure).Count - 1) * size * LinePitch + size;

    /// <summary>The lines of a text in a box, broken between words, a word that is wider than the box inside it. What does not fit ends in three dots.</summary>
    internal static IReadOnlyList<string> Lines(string text, double width, double size, bool heavy, int most, PadMeasure measure)
    {
        var lines = new List<string>();
        foreach (var paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = string.Empty;
            foreach (var whole in paragraph.Split(' '))
            {
                var word = whole;
                // A word that is wider than the box goes on in the next line.
                while (word.Length > 1 && measure(word, size, heavy) > width)
                {
                    if (line.Length > 0) { lines.Add(line); line = string.Empty; }
                    var part = Fitting(word, width, size, heavy, measure, string.Empty);
                    lines.Add(word[..part]);
                    word = word[part..];
                }
                var longer = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && measure(longer, size, heavy) > width) { lines.Add(line); line = word; }
                else line = longer;
            }
            lines.Add(line);
        }
        if (lines.Count > most) { lines[most - 1] += Cut; lines.RemoveRange(most, lines.Count - most); }
        for (var i = 0; i < lines.Count; i++) lines[i] = Short(lines[i], width, size, heavy, measure);
        return lines;
    }

    private static string Short(string text, double width, double size, bool heavy, PadMeasure measure)
    {
        if (measure(text, size, heavy) <= width) return text;
        var stem = text.EndsWith(Cut, StringComparison.Ordinal) ? text[..^Cut.Length] : text;
        return stem[..Fitting(stem, width, size, heavy, measure, Cut)].TrimEnd() + Cut;
    }

    // How many letters fit with the end behind them, at least one.
    private static int Fitting(string text, double width, double size, bool heavy, PadMeasure measure, string end)
    {
        var (low, high) = (Math.Min(1, text.Length), text.Length);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (measure(text[..middle].TrimEnd() + end, size, heavy) <= width) low = middle; else high = middle - 1;
        }
        return low;
    }
}

/// <summary>How the sign of a button is drawn: by its letters or as a shape.</summary>
public enum PadSign { Letters, DpadUp, DpadDown, DpadLeft, DpadRight, View, Menu, Cross, Circle, Square, Triangle }

/// <summary>The drawn signs, by the label <see cref="ControllerGlyphs"/> gives a button.</summary>
public static class PadSigns
{
    public static PadSign Of(string label) => label switch
    {
        "D-pad Up" => PadSign.DpadUp, "D-pad Down" => PadSign.DpadDown, "D-pad Left" => PadSign.DpadLeft, "D-pad Right" => PadSign.DpadRight,
        "View" => PadSign.View, "Menu" or "Options" => PadSign.Menu,
        "Cross" => PadSign.Cross, "Circle" => PadSign.Circle, "Square" => PadSign.Square, "Triangle" => PadSign.Triangle,
        _ => PadSign.Letters
    };
}
