using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>A colour of the pad's interface.</summary>
public readonly record struct PadColour(byte R, byte G, byte B, byte A = 255);

/// <summary>What a mark is: the whole view in one colour, a filled box, its frame, one line of text, the sign of a button, a filled triangle that
/// points down, the picture of a thing by its name in <see cref="PadMark.Text"/>, as large as its box allows, in its own proportions and tinted by the colour,
/// a ring that lies on the ground and is open at the back, where the thing it goes around stands, a part of the ground: the rhomb that touches the middle of each side of its box, filled or as a line,
/// a part of the original's map, a line from the corner of the box to the opposite one (its sizes may be negative), many cells of the ground around the one in the box as one shape,
/// a part of the circle its box holds, from an angle on and so far round (<see cref="PadMark.From"/>, <see cref="PadMark.Sweep"/>),
/// and a part of the kit (<see cref="PadMark.Part"/>) over its box, or over the whole view where the box is empty, tinted by any colour but white.</summary>
public enum PadMarkKind { Cover, Fill, Frame, Text, Sign, Tail, Picture, Ring, Ground, GroundLine, Land, Line, Part, Arc }

/// <summary>One thing the canvas draws, in units of 1920 × 1080.</summary>
/// <param name="Size">Of a text and a sign the height of the letters from the top of a tall one to the bottom of a hanging one; of a frame, a ring and a line on the ground the width of its line.</param>
/// <param name="Radius">How round the corners of a box are.</param>
public sealed record PadMark(PadMarkKind Kind, PadBox Box, PadColour Colour, double Size = 0, string Text = "", bool Heavy = false, double Radius = 0)
{
    /// <summary>The part of the original's map a <see cref="PadMarkKind.Land"/> shows, in pixels of its picture.</summary>
    public PadBox Source { get; init; }
    /// <summary>The part of the kit, for a <see cref="PadMarkKind.Part"/>.</summary>
    public PadPart? Part { get; init; }
    /// <summary>Only what lies in here of a part shows; null: all.</summary>
    public PadBox? Seen { get; init; }
    /// <summary>The row a picture stands at the head of: as far from its upper, lower and left edge in whole pixels of the screen (<see cref="PadPicture.Seat"/>), with a soft dark edge; null: it stands in its box.</summary>
    public PadBox? Row { get; init; }
    /// <summary>The picture lies on the focus, where its edge is half as dark and a shade goes on softly into the metal.</summary>
    public bool Lit { get; init; }
    /// <summary>The triangle points to the right.</summary>
    public bool Turned { get; init; }
    /// <summary>The triangle points up.</summary>
    public bool Raised { get; init; }
    /// <summary>The units one pixel of a picture has at the most; 0: it is as large as its box allows.</summary>
    public double Natural { get; init; }
    /// <summary>What the inside of a part is filled with, within its thin line, in place of its own picture; null: that.</summary>
    public PadColour? Ground { get; init; }
    /// <summary>A sign without its own outline: a part lies under it.</summary>
    public bool Bare { get; init; }
    /// <summary>A text between the usual and the heavy weight.</summary>
    public bool Firm { get; init; }
    /// <summary>A text in the letters that stand for an attribute (<see cref="PadRowSign"/>).</summary>
    public bool Lettered { get; init; }
    /// <summary>How far a part is turned around the middle of its lower edge, in degrees.</summary>
    public double Turn { get; init; }
    /// <summary>It goes away little by little: the canvas draws it with the strength it is told.</summary>
    public bool Fades { get; init; }
    /// <summary>How strongly it is drawn, 0 to 1 (<see cref="PadElement.Strength"/>).</summary>
    public double Strength { get; init; } = 1;
    /// <summary>Of an arc: where it begins and how far it goes, in radians from the right, with the clock.</summary>
    public double From { get; init; }
    public double Sweep { get; init; }
    /// <summary>The light lower edge of letters cut into metal.</summary>
    public PadColour? Edge { get; init; }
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
    /// <summary>How high what the pad tells beside the prompts reaches with its most lines: two, and more where the text is larger.</summary>
    public static double NoticeTop(PadLook look, double raise = 0) { ArgumentNullException.ThrowIfNull(look); return PromptLine.Y - raise - (NoticeLines(look) - 1) * PromptText * look.Text * LinePitch; }
    private static int NoticeLines(PadLook look) => look.Text > 1 ? 4 : 2;
    /// <summary>The free space beside the text of an entry or a plate.</summary>
    public const double Padding = 18;

    public static readonly PadColour Page = new(0x26, 0x26, 0x26), Plate = new(0x20, 0x20, 0x20), Border = new(0x6a, 0x6a, 0x6a), Light = new(0xf2, 0xf2, 0xf2), Dark = new(0x11, 0x11, 0x11),
        White = new(255, 255, 255), Faint = new(255, 255, 255, 70), Dimmed = new(255, 255, 255, 96), Paled = new(255, 255, 255, 115), Ground = new(0x1b, 0x1b, 0x1b), Line = new(0x44, 0x44, 0x44),
        Dim = new(0xc4, 0xc4, 0xc4), Off = new(0xa6, 0xa6, 0xa6), OffDark = new(0x50, 0x50, 0x50), Shade = new(0, 0, 0, 115), Veil = new(0, 0, 0, 158), Lit = new(0xf2, 0xf2, 0xf2, 70),
        Well = new(0x08, 0x08, 0x08), Occupied = new(0xff, 0x6a, 0x35), Taken = new(0xff, 0x8f, 0x45), Blue = new(0x9c, 0xc4, 0xff), Green = new(0x8c, 0xd9, 0x9a), Red = new(0xff, 0xa5, 0x9c);

    private const double FocusGap = 4, FocusLine = 4, PromptText = 22, SignHeight = 40, PromptGap = 12, PromptGives = 4, PictureWidth = 88, NoticeWidth = 800, RingLine = 5, GroundLine = 3, ThingText = 22;
    internal const double Margin = 4, DetailGap = 14, ThenGap = 26;
    /// <summary>The free space around what stands on a slot, how far the sign on its corner stands out of it, and where its texts begin.</summary>
    internal const double SlotSide = 6, SignOut = 4, SlotText = SlotSide + PictureWidth + 8;
    private const string Cut = "…";

    // How far inside the edge of a cell the number of a pile begins, clear of the inner line of every frame, and the least size it gets where the cell is narrow; how far a thing in hand is lifted.
    private const double Inside = 7, LeastCount = 18, Lift = 12, FieldSide = 5, WordSide = 14, KeyScale = .82;

    // The gap around a square picture, its largest size, and the gap to the words behind it.
    private const double SeatGap = 10, SeatMost = 64, SeatName = 12, FoldText = 48, TickText = 62, TickSize = 24;

    /// <summary>The gap around the square picture at the head of a row of this height, above it, below it and at its left, and how large the picture is.</summary>
    public static (double Gap, double Size) Seat(double height) { var gap = Math.Max(SeatGap, (height - SeatMost) / 2); return (gap, height - 2 * gap); }

    /// <summary>Where the 1920 × 1080 of the layers lie in a view: as large as they fit, in its middle. A view of 16:10 has a free strip above and below.</summary>
    public static (double Scale, double X, double Y) Place(double width, double height)
    {
        var scale = Math.Min(width / Width, height / Height);
        return (scale, (width - Width * scale) / 2, (height - Height * scale) / 2);
    }

    /// <summary>The marks of the layers that show now, in the order they are drawn. Empty while the original's screen is on top.</summary>
    /// <param name="kit">The parts the layers are drawn with that the kit names (<see cref="PadKit.Dresses"/>); null: everything is drawn plainly.</param>
    public static IReadOnlyList<PadMark> Draw(PadStack stack, GlyphFamily family, PadHoldMode holds, PadMeasure measure, PadKit? kit = null)
    {
        ArgumentNullException.ThrowIfNull(stack);
        ArgumentNullException.ThrowIfNull(measure);
        var (marks, look) = (new List<PadMark>(), stack.Type?.Invoke().Look ?? PadLook.Usual);
        if (stack.LeavesInputToOriginal) return marks;
        var layers = stack.Layers;
        var from = layers.Count - 1;
        while (from > 0 && !layers[from].Layer.CoversWorld) from--;
        for (var i = from; i < layers.Count; i++)
        {
            var page = layers[i];
            var dress = Of(kit, page.Layer.Id);
            if (page.Layer.CoversWorld) { marks.Add(new(PadMarkKind.Cover, default, Page)); PadDress.Page(marks, dress); }
            else if (page.Layer.StopsWorld) marks.Add(new(PadMarkKind.Cover, default, i > from && layers[from].Layer.CoversWorld ? Veil : Shade));
            var elements = stack.Elements(page);
            var focus = stack.FocusOn(page);
            // The focus is drawn last, so its frame lies over the neighbours.
            foreach (var element in elements) if (element.Id != focus && !element.Hidden && (focus is null || element.On != focus)) { var of = marks.Count; Element(marks, element, false, false, Plated(page.Layer.CoversWorld, elements, element), family, measure, dress, Free(element)); Weaken(marks, of, element); }
            if (elements.FirstOrDefault(element => element.Id == focus) is { Hidden: false } held) Element(marks, held, true, ReferenceEquals(page, stack.Top), true, family, measure, dress, Free(held));
            if (focus is not null) foreach (var element in elements.Where(element => element.On == focus && !element.Hidden)) Element(marks, ReferenceEquals(page, stack.Top) ? PadRowSign.InFocus(element, dress) : element, false, false, false, family, measure, dress, false);
            bool Free(PadElement element) => dress is not null && !page.Layer.CoversWorld && OnOwnPlate(elements, element);
        }
        var top = Of(kit, stack.Top.Layer.Id);
        var free = Prompts(marks, stack.Prompts(family, holds), measure, look, stack.LineFrom, stack.LineRaise, stack.LineRoom, top);
        if (stack.Notice?.Invoke() is { Length: > 0 } notice) Notice(marks, notice, Math.Max(PromptLine.X, stack.LineFrom), free, measure, look, stack.LineRaise, top);
        return marks;
    }

    private static PadKit? Of(PadKit? kit, string layer) => kit is not null && kit.Dresses(layer) ? kit : null;

    /// <summary>The mark lies on the ground: it is drawn under every plate, word and prompt, those of the HUD too.</summary>
    public static bool OnGround(PadMark mark) { ArgumentNullException.ThrowIfNull(mark); return mark.Kind is PadMarkKind.Ground or PadMarkKind.GroundLine or PadMarkKind.Ring; }

    /// <summary>The marks of the HUD, which lies over the world on a canvas of its own and never has the focus.</summary>
    public static IReadOnlyList<PadMark> DrawHud(IReadOnlyList<PadElement> elements, PadMeasure measure, GlyphFamily family = GlyphFamily.Xbox, PadLook? look = null, PadKit? kit = null)
    {
        ArgumentNullException.ThrowIfNull(elements);
        ArgumentNullException.ThrowIfNull(measure);
        if (look is { Text: > 1 }) elements = [.. PadGrowth.Sized(elements, false, new(look, measure, family))];
        var (marks, dress) = (new List<PadMark>(), Of(kit, PadLayer.World));
        foreach (var element in elements)
        {
            var (own, from) = (OnOwnPlate(elements, element), marks.Count);
            Element(marks, element, false, false, own, family, measure, dress, own);
            Weaken(marks, from, element);
        }
        return marks;
    }

    // What fades or opens is drawn with the strength of its element.
    private static void Weaken(List<PadMark> marks, int from, PadElement element)
    {
        for (var i = from; (element.Fades || element.Strength < 1) && i < marks.Count; i++) marks[i] = marks[i] with { Fades = element.Fades, Strength = element.Strength };
    }

    // Text over the world or over another layer lies on a plate of its own when no panel is under it.
    internal static bool Plated(bool covers, IReadOnlyList<PadElement> elements, PadElement element) => element.Kind == PadElementKind.Entry
        || !covers && OnOwnPlate(elements, element);

    private static bool OnOwnPlate(IReadOnlyList<PadElement> elements, PadElement element) => element.Kind != PadElementKind.Panel && !element.OnPlate && HasText(element) && !elements.Any(panel => panel.Kind == PadElementKind.Panel && Holds(panel.Box, element.Box));

    private static bool HasText(PadElement element) => element.Text.Length > 0 || element.Detail.Length > 0;

    private static bool HasSign(PadElement element) => element.Button != ControllerButtons.None || element.Trigger != PromptTrigger.None;

    internal static bool Holds(PadBox outer, PadBox inner) => outer.X <= inner.X && outer.Y <= inner.Y && outer.Right >= inner.Right && outer.Bottom >= inner.Bottom;

    private static PadBox Around(PadBox box, double by) => new(box.X - by, box.Y - by, box.Width + 2 * by, box.Height + 2 * by);

    /// <param name="focus">The element has the focus of its layer.</param>
    /// <param name="top">Its layer is the top one. The focus of a layer below stays marked by a light border alone.</param>
    private static void Element(List<PadMark> marks, PadElement element, bool focus, bool top, bool plated, GlyphFamily family, PadMeasure measure, PadKit? kit, bool free)
    {
        var box = element.Box;
        if (element.Kind == PadElementKind.Scroll)
        {
            if (PadDress.Scroll(marks, kit, element)) return;
            marks.Add(new(PadMarkKind.Fill, box, Dark));
            marks.Add(new(PadMarkKind.Fill, element.Thumb, Dim));
            return;
        }
        if (element.Kind == PadElementKind.Gauge)
        {
            if (PadDress.Gauge(marks, kit, element)) return;
            marks.Add(new(PadMarkKind.Fill, box, Dark));
            if (element.Part > 0) marks.Add(new(PadMarkKind.Fill, box with { Width = box.Width * element.Part }, element.Colour));
            marks.Add(new(PadMarkKind.Frame, box, Border, 1));
            return;
        }
        if (element.Kind == PadElementKind.Art)
        {
            if (element.Picture is { Length: > 0 } art) marks.Add(new(PadMarkKind.Picture, box, White, Text: art));
            return;
        }
        if (element.Kind == PadElementKind.Block)
        {
            if (element.Colour.A > 0) marks.Add(new(PadMarkKind.Fill, box, element.Colour));
            return;
        }
        if (element.Kind == PadElementKind.Dial) { PadRestClock.Draw(marks, element, kit); return; }
        if (element.Kind == PadElementKind.Picture)
        {
            if (element.Picture is { Length: > 0 } alone) marks.Add(new(PadMarkKind.Picture, box, element.Grey ? Paled : White, Text: alone) { Natural = element.Natural });
            return;
        }
        if (element.Role == PadThingPanel.Change)
        {
            // Up where the number grows; the colour tells whether that is good.
            var (shade, wide, up) = (kit?.Of(element.Ink ?? Light) ?? element.Ink ?? Light, measure(element.Detail, element.TextSize, true), element.Detail.StartsWith('+'));
            marks.Add(new(PadMarkKind.Tail, new(box.X + 10, box.CentreY - 6, 14, 11), shade) { Raised = up });
            marks.Add(new(PadMarkKind.Text, new(box.Right - wide, box.CentreY - element.TextSize / 2, wide, element.TextSize), shade, element.TextSize, element.Detail, true));
            return;
        }
        if (element.Kind == PadElementKind.Face)
        {
            // In focus the light of a thing in focus lies around it.
            var laid = element.Role == PadActiveRow.Role && PadDress.Lay(marks, kit, "thing", focus && top ? ".focus" : "", box);
            if (laid)
            {
                if (element.Picture is { } own) marks.Add(new(PadMarkKind.Picture, Around(box, -3), White, Text: own));
                if (element.Marked) marks.Add(new(PadMarkKind.Frame, box, element.Colour, 3));
                return;
            }
            if (focus && top)
            {
                marks.Add(new(PadMarkKind.Fill, Around(box, FocusGap + FocusLine + 2), Plate));
                marks.Add(new(PadMarkKind.Frame, Around(box, FocusGap + FocusLine), Light, FocusLine));
            }
            marks.Add(new(PadMarkKind.Fill, box, Dark));
            if (element.Picture is { } face) marks.Add(new(PadMarkKind.Picture, box, White, Text: face));
            marks.Add(new(PadMarkKind.Frame, box, element.Colour, element.Marked ? 3 : 2));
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
            if (PadDress.Grid(marks, kit, element)) return;
            marks.Add(new(PadMarkKind.Fill, box, Ground));
            for (var i = 0; i <= element.Cells.Columns; i++) marks.Add(new(PadMarkKind.Fill, new(box.X + i * box.Width / element.Cells.Columns - 1, box.Y, 2, box.Height), Line));
            var whole = element.WholeGrid ?? box;
            for (var i = 0; i <= element.Cells.Rows; i++)
                if (whole.Y + i * whole.Height / element.Cells.Rows is var row && row >= box.Y && row <= box.Bottom) marks.Add(new(PadMarkKind.Fill, new(box.X, row - 1, box.Width, 2), Line));
            return;
        }
        if (element.Kind == PadElementKind.Ground)
        {
            marks.Add(new(PadMarkKind.Ground, box, Lit));
            marks.Add(new(PadMarkKind.GroundLine, box, Dark, GroundLine + 4));
            marks.Add(new(PadMarkKind.GroundLine, box, kit?.Mark("ring", Light) ?? Light, GroundLine));
            return;
        }
        var on = focus && top;
        if (element.Kind == PadElementKind.Thing) { Thing(marks, element, focus, on, family, measure, kit); return; }
        // The frame of the focus lies on a dark ground of its own, so it stands out from a light world as well.
        const double outside = FocusGap + FocusLine;
        var first = marks.Count;
        var dressed = PadDress.Plate(marks, kit, element, focus, on, plated, free, out var bare);
        if (element.Turn != 0) for (var i = first; i < marks.Count; i++) marks[i] = marks[i] with { Turn = element.Turn };
        if (bare) return;
        if (!dressed) kit = null;
        if (on && !dressed) marks.Add(new(PadMarkKind.Fill, Around(box, outside + 2), Plate));
        if (!dressed && (plated || element.Kind == PadElementKind.Panel))
        {
            marks.Add(new(PadMarkKind.Fill, box, on ? element.Grey ? Off : Light : Plate));
            if (element.Part > 0) marks.Add(new(PadMarkKind.Fill, box with { Width = box.Width * element.Part }, on ? Off : OffDark));
            // What cannot act now has a weak frame, and in focus a dull plate.
            marks.Add(new(PadMarkKind.Frame, box, on ? element.Grey ? Off : Light : focus || element.Marked ? Light : element.Grey ? Line : Border, 2));
        }
        if (on && !dressed) marks.Add(new(PadMarkKind.Frame, Around(box, outside), element.Grey ? Off : Light, FocusLine));
        if (!HasText(element) && !HasSign(element) && element.Picture is null) return;
        var (ink, second) = kit is not null ? PadDress.Inks(kit, element, on) : on ? (Dark, Dark) : element.Grey ? (Off, Off) : (element.Ink ?? Light, element.ValueInk ?? element.Ink ?? Dim);
        // Only the bright plate of the focus is metal; an answer of the talk stands on a dark ground.
        var edge = on && !element.Grey && element.Role is not ("answer" or "answer.asked") ? kit?.Edge : null;
        if (element.Under.Length > 0) { marks.AddRange(PadPlateText.Draw(element, ink, second, edge, measure)); return; }
        var (left, right) = Room(element, plated, family, measure);
        if (element.SignOnPicture) SlotHead(marks, element, on, ink, family, measure, kit);
        else if (HasSign(element))
        {
            var (sign, width) = Sign(Label(element, family), Side(element, plated) + box.X, box.CentreY, ink, measure, element.Larger);
            // Alone it may stand in the middle, as at the ends of a line of tabs.
            if (element.Centred && !HasText(element)) sign = sign with { Box = sign.Box with { X = box.CentreX - width / 2 } };
            marks.Add(PadDress.Sign(marks, kit, sign, element.Grey));
        }
        if (element.Head != PadHead.None) Head(marks, element, ink, kit);
        if (PadRowSign.Draw(marks, kit, element, on, ink)) { }
        else if (element is { Square: true, Picture.Length: > 0 })
        {
            var (gap, side) = Seat(box.Height);
            marks.Add(new(PadMarkKind.Picture, new(box.X + gap, box.Y + gap, side, side), element.Grey ? Paled : White, Text: element.Picture) { Row = box, Lit = on });
        }
        else if (element is { Seat: > 0, Picture.Length: > 0 })
        {
            var (gap, side) = Seat(box.Height);
            marks.Add(new(PadMarkKind.Picture, new(box.X + gap, box.Y + gap, element.Seat, side), element.Grey ? Paled : White, Text: element.Picture));
        }
        else if (!element.SignOnPicture && element.Picture is { Length: > 0 } picture) marks.Add(new(PadMarkKind.Picture, new(left - PictureWidth - 14, box.Y + Margin, PictureWidth, box.Height - 2 * Margin), White, Text: picture));
        var (size, heavy, across) = (element.TextSize, on || element.Heavy, box.CentreY - element.Lift);
        var valued = heavy || element.ValueInk is not null;
        var pitch = size * LinePitch;
        if (element.Then is { Length: > 0 } then)
        {
            var wide = measure(then, size, true);
            marks.Add(new(PadMarkKind.Text, new(right - wide, across - size / 2, wide, size), on ? second : kit?.Of(Taken) ?? Taken, size, then, true) { Edge = edge });
            marks.Add(new(PadMarkKind.Tail, new(right - wide - ThenGap + 7, across - 6, 12, 12), on ? second : kit?.Of(Taken) ?? Taken) { Turned = true });
            right -= wide + ThenGap;
        }
        var most = Math.Max(1, (int)((box.Height - 2 * Margin + pitch - size) / pitch));
        IReadOnlyList<string> below = element.DetailBelow ? Lines(element.Detail, right - left, size, heavy, most, measure) : [];
        if (element.Detail.Length > 0 && !element.DetailBelow)
        {
            var (high, strong) = DetailType(element, valued);
            var detail = Short(element.Detail, right - left, high, strong, measure);
            var width = measure(detail, high, strong);
            marks.Add(new(PadMarkKind.Text, new(right - width, across - high / 2, width, high), second, high, detail, strong) { Edge = edge, Firm = element.Firm });
            right -= width + DetailGap;
        }
        if (element.Text.Length == 0 && below.Count == 0 || right <= left) return;
        // On a slot the note under the name stays, however long the name is.
        var note = element.SignOnPicture && most > 1 ? element.Text.LastIndexOf('\n') : -1;
        var lines = element.Text.Length == 0 ? [] : note > 0 ? [.. Lines(element.Text[..note], right - left, size, heavy, most - 1, measure), .. Lines(element.Text[(note + 1)..], right - left, size, heavy, 1, measure)]
            : Lines(element.Text, right - left, size, heavy, Math.Max(1, most - below.Count), measure);
        // Text to read starts at the top; everything else stands in the middle of its box.
        var y = element.Kind == PadElementKind.Reading ? box.Y + (plated ? Padding / 2 : 0) : across - ((lines.Count + below.Count - 1) * pitch + size) / 2;
        foreach (var line in lines)
        {
            var width = measure(line, size, heavy);
            var from = element.Centred ? (left + right - width) / 2 : left;
            marks.Add(new(PadMarkKind.Text, new(from, y, width, size), ink, size, line, heavy) { Edge = edge, Firm = element.Firm });
            if (element.Struck && line.Length > 0) marks.Add(new(PadMarkKind.Fill, new(from, y + size * .58, width, 2), ink));
            y += pitch;
        }
        foreach (var line in below)
        {
            var width = measure(line, size, valued);
            marks.Add(new(PadMarkKind.Text, new(element.Centred ? (left + right - width) / 2 : right - width, y, width, size), second, size, line, valued) { Edge = edge, Firm = element.Firm });
            y += pitch;
        }

        // Dark around light, so it is seen on snow and at night.
        void Edged(PadMarkKind kind, PadBox at, double line, double radius)
        {
            marks.Add(new(kind, at, Dark, line + 4, Radius: radius));
            marks.Add(new(kind, at, kit?.Mark("ring", Light) ?? Light, line, Radius: radius));
        }
    }

    // The picture as large as the slot, and the sign over the corner of the slot on a ground of its own, so that it is read over any picture and hides little of it. Without a picture the sign stands in the middle of its place.
    private static void SlotHead(List<PadMark> marks, PadElement element, bool on, PadColour ink, GlyphFamily family, PadMeasure measure, PadKit? kit)
    {
        var place = new PadBox(element.Box.X + SlotSide, element.Box.Y + SlotSide, PictureWidth, element.Box.Height - 2 * SlotSide);
        if (element.Picture is { Length: > 0 } && PadDress.Lay(marks, kit, "slot.picture", "", place)) place = Around(place, -3);
        if (element.Picture is { Length: > 0 } picture) marks.Add(new(PadMarkKind.Picture, place, element.Grey ? Dimmed : White, Text: picture));
        if (!HasSign(element)) return;
        var (sign, width) = Sign(Label(element, family), element.Box.X - SignOut, element.Box.Y - SignOut + SignHeight / 2, ink, measure, element.Larger);
        if (element.Picture is not { Length: > 0 }) sign = sign with { Box = sign.Box with { X = place.CentreX - width / 2, Y = place.CentreY - SignHeight / 2 } };
        var laid = PadDress.Sign(marks, kit, sign, element.Grey);
        if (!laid.Bare && element.Picture is { Length: > 0 }) marks.Add(new(PadMarkKind.Fill, sign.Box, on ? Light : Dark, Radius: sign.Radius));
        marks.Add(laid);
    }

    // A triangle that points down at the rows of its group, or to the right when they are folded away; or a box with its tick.
    private static void Head(List<PadMark> marks, PadElement element, PadColour ink, PadKit? kit)
    {
        var (x, y) = (element.Box.X + 26, element.Box.CentreY);
        switch (element.Head)
        {
            case PadHead.Open: marks.Add(new(PadMarkKind.Tail, new(x - 9, y - 6, 18, 14), ink)); return;
            case PadHead.Folded: marks.Add(new(PadMarkKind.Tail, new(x - 6, y - 9, 14, 18), ink) { Turned = true }); return;
        }
        var (place, on) = (new PadBox(element.Box.X + Padding, y - TickSize / 2, TickSize, TickSize), element.Head == PadHead.On);
        if (PadDress.Lay(marks, kit, "mark", on ? ".on" : "", place)) return;
        marks.Add(new(PadMarkKind.Frame, place, ink, 2));
        if (on) marks.Add(new(PadMarkKind.Fill, Around(place, -6), ink));
    }

    private static double Side(PadElement element, bool plated) => element.Inset is { } own ? own : element.Role == PadThingPanel.Field ? element.Detail.Length > 0 ? FieldSide : WordSide : plated || element.Kind == PadElementKind.Panel ? Padding : 0;

    private static string Label(PadElement element, GlyphFamily family) => PromptStrip.PadInputLabel(family, new(element.Id, PromptContext.Modal, string.Empty, element.Button, element.Trigger));

    /// <summary>From where to where the texts of an element go, beside its sign and its picture.</summary>
    internal static (double Left, double Right) Room(PadElement element, bool plated, GlyphFamily family, PadMeasure measure)
    {
        if (element.SignOnPicture) return (element.Box.X + SlotText, element.Box.Right - SlotSide);
        if (PadRowSign.Width(element) is { } sign) return (element.Box.X + sign, element.Box.Right - Side(element, plated));
        if (element is { Square: true, Picture: not null }) { var (gap, size) = Seat(element.Box.Height); return (element.Box.X + gap + size + SeatName, element.Box.Right - Side(element, plated)); }
        if (element is { Seat: > 0, Picture: not null }) return (element.Box.X + Seat(element.Box.Height).Gap + element.Seat + SeatName, element.Box.Right - Side(element, plated));
        if (element.Head != PadHead.None) return (element.Box.X + (element.Head is PadHead.Open or PadHead.Folded ? FoldText : TickText), element.Box.Right - Side(element, plated));
        var side = Side(element, plated);
        return (element.Box.X + side + (HasSign(element) ? Sign(Label(element, family), 0, 0, Light, measure, element.Larger).Width + 10 : 0) + (element.Picture is null ? 0 : PictureWidth + 14), element.Box.Right - side);
    }

    /// <summary>How high so many lines are.</summary>
    internal static double HeightOf(int lines, double size) => (Math.Max(1, lines) - 1) * size * LinePitch + size;

    private static (double Size, bool Heavy) DetailType(PadElement element, bool heavy) => element.DetailSize > 0 ? (element.DetailSize, false) : (element.TextSize, heavy || element.Role == PadThingPanel.Figure);

    /// <summary>The texts of an element are drawn whole, in focus too.</summary>
    internal static bool Fits(PadElement element, bool plated, GlyphFamily family, PadMeasure measure)
    {
        var ((left, right), size, heavy) = (Room(element, plated, family, measure), element.TextSize, element.Heavy || element.Kind == PadElementKind.Entry || element.Role == PadThingPanel.Figure);
        var (high, strong) = DetailType(element, heavy || element.ValueInk is not null);
        var detail = element.Detail.Length == 0 ? 0 : measure(element.Detail, high, strong);
        if (element.Then is { Length: > 0 } then) detail += ThenGap + measure(then, size, true);
        if (detail > right - left || size > element.Box.Height) return false;
        if (element.Text.Length == 0) return true;
        var room = right - left - (detail > 0 ? detail + DetailGap : 0);
        return room > 0 && element.Text.Split((char[])[' ', '\n']).All(word => measure(word, size, heavy) <= room)
            && HeightOf(Lines(element.Text, room, size, heavy, int.MaxValue, measure).Count, size) <= Math.Max(size, element.Box.Height - 2 * Margin);
    }

    // A thing in hand over the cells, which are lit, or red where another one lies: it is lifted off them, with its shadow beside it.
    private static void InHand(List<PadMark> marks, PadElement element, PadMeasure measure, PadKit? kit)
    {
        var box = element.Box;
        var shade = element.Grey ? Occupied : kit?.Mark("ring", Light) ?? Light;
        marks.Add(new(PadMarkKind.Fill, box, shade with { A = 87 }));
        if (!PadDress.Lay(marks, kit, "cells", "", box)) marks.Add(new(PadMarkKind.Frame, box, shade, 2));
        if (element.Picture is not { Length: > 0 } picture) return;
        var lifted = new PadBox(box.X - Lift * .4, box.Y - Lift, box.Width + Lift * .5, box.Height + Lift * .5);
        marks.Add(new(PadMarkKind.Picture, lifted with { X = lifted.X + Lift * 1.2, Y = lifted.Y + Lift * 1.4 }, new(0, 0, 0, 150), Text: picture));
        marks.Add(new(PadMarkKind.Picture, lifted, White, Text: picture));
        if (element.Text.Length > 0) Count(marks, element, lifted, measure, kit);
    }

    // How many there are, at the lower right inside the inner line of any frame, on the ground of the cells, so it is read over any picture. It gets smaller where the cell is too narrow for it.
    private static void Count(List<PadMark> marks, PadElement element, PadBox box, PadMeasure measure, PadKit? kit)
    {
        var size = element.TextSize;
        while (size > LeastCount && measure(element.Text, size, true) + 10 > box.Width - 2 * Inside) size--;
        var wide = measure(element.Text, size, true);
        var ground = new PadBox(box.Right - Inside - wide - 10, box.Bottom - Inside - size - 6, wide + 10, size + 6);
        marks.Add(new(PadMarkKind.Fill, ground, Well with { A = 200 }));
        marks.Add(new(PadMarkKind.Text, new(ground.X + 5, ground.Y + 3, wide, size), kit?.Ink(element.Grey ? "off" : "count") ?? (element.Grey ? Off : Light), size, element.Text, true));
    }

    // A thing in its cells or in its place on the body. In focus and grey it cannot be used now: the plate of the focus is dull.
    private static void Thing(List<PadMark> marks, PadElement element, bool focus, bool on, GlyphFamily family, PadMeasure measure, PadKit? kit)
    {
        if (element.Role == PadBagMovePage.InHand) { InHand(marks, element, measure, kit); return; }
        var box = element.Box;
        const double outside = FocusGap + FocusLine;
        if (!element.OnPlate && !PadDress.Thing(marks, kit, element, focus, on))
        {
            kit = null;
            if (on) marks.Add(new(PadMarkKind.Fill, Around(box, outside + 2), Plate));
            marks.Add(new(PadMarkKind.Fill, box, on ? Light : Plate));
            marks.Add(new(PadMarkKind.Frame, box, on || focus || element.Marked ? Light : element.Grey ? Line : Border, 2));
            if (on) marks.Add(new(PadMarkKind.Frame, Around(box, outside), element.Grey ? Off : Light, FocusLine));
        }
        var state = element.Grey ? "off" : on ? "focus" : null;
        var inside = Around(box, -Margin);
        if (element.Detail.Length > 0)
        {
            // As large as its place is wide.
            var size = ThingText * element.Larger;
            while (size > ThingText && measure(element.Detail, size, true) > inside.Width) size = Math.Max(ThingText, size - 1);
            var name = Short(element.Detail, inside.Width, size, on, measure);
            var width = measure(name, size, on);
            marks.Add(new(PadMarkKind.Text, new(box.CentreX - width / 2, inside.Y, width, size), kit?.Ink(state ?? "dim") ?? (on ? Dark : element.Grey ? Off : Dim), size, name, on));
            inside = inside with { Y = inside.Y + size + 4, Height = inside.Height - size - 4 };
        }
        if (element.Picture is { Length: > 0 } picture) marks.Add(new(PadMarkKind.Picture, inside, element.Faint ? White with { A = (byte)(on ? 255 : 230) } : element.Grey ? Paled : element.Ink ?? White, Text: picture) { Natural = element.Natural });
        if (element.Text.Length > 0) Count(marks, element, box, measure, kit);
        if (HasSign(element)) OnCorner(marks, element, family, measure, kit);
    }

    // The signs of the quick button a thing of its kind lies on, small on the upper left corner.
    private static void OnCorner(List<PadMark> marks, PadElement element, GlyphFamily family, PadMeasure measure, PadKit? kit)
    {
        var x = element.Box.X + Inside + 1;
        foreach (var input in new[] { element with { Button = ControllerButtons.None }, element with { Trigger = PromptTrigger.None } }.Where(HasSign))
        {
            var (sign, width) = Sign(Label(input, family), x, element.Box.Y + Inside + 1 + SignHeight * KeyScale / 2, Light, measure);
            sign = sign with { Box = new(x, element.Box.Y + Inside + 1, width * KeyScale, SignHeight * KeyScale), Size = sign.Size * KeyScale, Radius = sign.Radius * KeyScale };
            marks.Add(PadDress.Sign(marks, kit, sign, grey: false));
            x += width * KeyScale + 2;
        }
    }

    // The left end of the prompts comes back: what is before it is free.
    private static double Prompts(List<PadMark> marks, IReadOnlyList<PadPrompt> prompts, PadMeasure measure, PadLook look, double from, double raise, PadBox? room, PadKit? kit)
    {
        var pills = Pills(prompts, measure, look, from, raise, room);
        var size = PromptSize(prompts, measure, look, from, room);
        for (var i = 0; i < prompts.Count; i++)
        {
            var (prompt, pill, words) = pills[i];
            var dressed = PadDress.Prompt(marks, kit, pill, prompt.Held);
            if (!dressed)
            {
                marks.Add(new(PadMarkKind.Fill, pill, Plate, Radius: pill.Height / 2));
                // How far the hold is: the pill fills from the left.
                if (prompt.Held > 0) marks.Add(new(PadMarkKind.Fill, pill with { Width = Math.Max(pill.Height, pill.Width * Math.Min(1, prompt.Held)) }, OffDark, Radius: pill.Height / 2));
                marks.Add(new(PadMarkKind.Frame, pill, Border, 2, Radius: pill.Height / 2));
            }
            var ink = dressed ? kit!.Ink("text") : Light;
            var (sign, width) = Sign(prompt.Sign, pill.X + 4, pill.CentreY, ink, measure, size / PromptText);
            marks.Add(PadDress.Sign(marks, dressed ? kit : null, sign, false));
            marks.Add(new(PadMarkKind.Text, new(pill.X + 4 + width + 8, pill.CentreY - size / 2, measure(words, size, false), size), ink, size, words));
        }
        return (pills.Count > 0 ? pills[0].Box.X : PromptLine.Right) - PromptGap;
    }

    /// <summary>Where the prompts stand in their line, each with its words.</summary>
    /// <param name="from">Where the line is free from.</param>
    /// <param name="raise">How much higher than usual it stands.</param>
    /// <param name="room">They stand in the middle of this box instead (<see cref="PadStack.LineRoom"/>).</param>
    public static IReadOnlyList<(PadPrompt Prompt, PadBox Box, string Words)> Pills(IReadOnlyList<PadPrompt> prompts, PadMeasure measure, PadLook? look = null, double from = 0, double raise = 0, PadBox? room = null)
    {
        ArgumentNullException.ThrowIfNull(prompts);
        ArgumentNullException.ThrowIfNull(measure);
        var widths = Widths(prompts, measure, PromptSize(prompts, measure, look ?? PadLook.Usual, from, room));
        // At the smallest text the letters, a whole number of pixels high, can be some units too wide for the line: then each prompt ends a little closer behind its words.
        var closer = Math.Clamp((Long(widths) - Free(from, room)) / Math.Max(1, widths.Length), 0, PromptGives);
        for (var i = 0; i < widths.Length; i++) widths[i] -= closer;
        var line = room ?? PromptLine with { Y = PromptLine.Y - raise };
        var x = Math.Max(line.X, room is null ? line.Right - Long(widths) : line.CentreX - Long(widths) / 2);
        var pills = new List<(PadPrompt, PadBox, string)>();
        for (var i = 0; i < prompts.Count; x += widths[i] + PromptGap, i++) pills.Add((prompts[i], new(x, line.Y, widths[i], line.Height), Words(prompts[i])));
        return pills;
    }

    private static string Words(PadPrompt prompt) => prompt.Text.Length == 0 ? "Hold: " + prompt.HeldText
        : (prompt.Lasts ? "Hold: " : "") + prompt.Text + (prompt.HeldText is null ? "" : $", hold: {prompt.HeldText}");

    private static double[] Widths(IReadOnlyList<PadPrompt> prompts, PadMeasure measure, double size) =>
        [.. prompts.Select(prompt => 4 + Sign(prompt.Sign, 0, 0, Light, measure, size / PromptText).Width + 8 + measure(Words(prompt), size, false) + 16)];

    private static double Long(double[] widths) => widths.Sum() + PromptGap * Math.Max(0, widths.Length - 1);

    private static double Free(double from, PadBox? room) => room?.Width ?? PromptLine.Right - Math.Max(PromptLine.X, from);

    // They stay in one line: their text grows as far as all of them fit there.
    private static double PromptSize(IReadOnlyList<PadPrompt> prompts, PadMeasure measure, PadLook look, double from, PadBox? room)
    {
        var free = Free(from, room);
        var size = PromptText * look.Text;
        while (size > PromptText && Long(Widths(prompts, measure, size)) > free) size = Math.Max(PromptText, size - .5);
        return size;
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

    // What the pad tells stands at the left end of the line of prompts, in lines that grow upwards.
    private static void Notice(List<PadMark> marks, string text, double from, double free, PadMeasure measure, PadLook look, double raise, PadKit? kit)
    {
        var (line, size) = (PromptLine, PromptText * look.Text);
        var width = Math.Min(NoticeWidth * look.Text, free - from);
        if (width < 4 * Padding) return;
        IReadOnlyList<string> Cut() => Lines(text, width - 2 * Padding, size, false, NoticeLines(look), measure);
        var lines = Cut();
        // Beside many prompts a long message has its whole text before the full size.
        while (size > PromptText && lines[^1].EndsWith('…') && !text.EndsWith('…')) { size = Math.Max(PromptText, size - 1); lines = Cut(); }
        var pitch = size * LinePitch;
        var height = line.Height + (lines.Count - 1) * pitch;
        var box = new PadBox(from, line.Bottom - raise - height, lines.Max(part => measure(part, size, false)) + 2 * Padding, height);
        var dressed = PadDress.Lay(marks, kit, "notice", "", box);
        if (!dressed)
        {
            marks.Add(new(PadMarkKind.Fill, box, Plate));
            marks.Add(new(PadMarkKind.Frame, box, Border, 2));
        }
        for (var i = 0; i < lines.Count; i++) marks.Add(new(PadMarkKind.Text, new(box.X + Padding, box.Y + (line.Height - size) / 2 + i * pitch, measure(lines[i], size, false), size), dressed ? kit!.Ink("text") : Light, size, lines[i]));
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
    private static (PadMark Mark, double Width) Sign(string label, double x, double middle, PadColour ink, PadMeasure measure, double larger = 1)
    {
        var round = label.Length <= 1 || PadSigns.Of(label) != PadSign.Letters;
        var width = round ? SignHeight : Math.Max(56, measure(label, PromptText * larger, true) + 20);
        return (new(PadMarkKind.Sign, new(x, middle - SignHeight / 2, width, SignHeight), ink, PromptText * larger, label, true, round ? SignHeight / 2 : 9), width);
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
public enum PadSign { Letters, Dpad, DpadUp, DpadDown, DpadLeft, DpadRight, View, Menu, Cross, Circle, Square, Triangle, Create, Minus, Plus }

/// <summary>The drawn signs, by the label <see cref="ControllerGlyphs"/> gives a button.</summary>
public static class PadSigns
{
    public static PadSign Of(string label) => label switch
    {
        "D-pad" => PadSign.Dpad, "D-pad Up" => PadSign.DpadUp, "D-pad Down" => PadSign.DpadDown, "D-pad Left" => PadSign.DpadLeft, "D-pad Right" => PadSign.DpadRight,
        "View" => PadSign.View, "Menu" or "Options" => PadSign.Menu,
        "Create" => PadSign.Create, "-" => PadSign.Minus, "+" => PadSign.Plus,
        "Cross" => PadSign.Cross, "Circle" => PadSign.Circle, "Square" => PadSign.Square, "Triangle" => PadSign.Triangle,
        _ => PadSign.Letters
    };

    /// <summary>The kind of the style for the cross of the D-pad: the arm that is meant is light and the others dark, or all are light. Null: the sign is another one.</summary>
    public static string? Cross(PadSign sign) => sign switch
    {
        PadSign.Dpad => "sign.pad", PadSign.DpadUp => "sign.pad.up", PadSign.DpadRight => "sign.pad.right", PadSign.DpadDown => "sign.pad.down", PadSign.DpadLeft => "sign.pad.left", _ => null
    };
}
