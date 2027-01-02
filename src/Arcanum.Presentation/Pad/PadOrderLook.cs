namespace Arcanum.Presentation.Pad;

/// <summary>The picture of one who has a turn: where it stands in its plate and how far the name is from it, in units of the world at its usual zoom.</summary>
public sealed record PadOrderPicture(double Size, double Gap, double At = 0, double Number = 0);

/// <summary>Order 36: a line of plates, the larger one of who acts with a line under his name.</summary>
public sealed record PadTurnLineLook(PadFightMotion Motion, double Slide, double Height, double FirstHeight, double Gap, double Text, double Line, double LineAt, double TextAt, double FirstTextAt, double LineFrom, double Pad,
    PadOrderPicture Picture, PadOrderPicture Small);

/// <summary>Order 37: a board with a row for each, the upper one lit.</summary>
public sealed record PadBoardLook(PadFightMotion Motion, double Rise, double Width, double Height, double Text, double FirstText, double[] Rows, double NameUp, double NowDown, double Rule, string Light, double LightOpacity, double LightFrom,
    PadOrderPicture Picture, PadOrderPicture Small);

/// <summary>
/// The order of the turns as elements of the HUD, in its two styles. The one who acts has his picture, his name in the accent and, in 36, a line under it; there is no lamp (owner, 2027-01-01). Names and pictures stand at their place
/// in the first frame, only the plates behind them and the light of the first one take the time.
/// </summary>
internal static class PadOrderLook
{
    private static readonly PadFightTable Table = PadFightTable.Standard;
    private static readonly PadTurnLineLook Line = Table.Part<PadTurnLineLook>("order", "36");
    private static readonly PadBoardLook Board = Table.Part<PadBoardLook>("order", "37");
    private static readonly PadFaceLook Face = PadFaceLook.Standard;

    /// <summary>The most who stand in the order at once.</summary>
    public static int Shown { get; } = Table.Part<int>("order", "shown");

    public static PadFightMotion MotionOf(string style) => style == "37" ? Board.Motion : Line.Motion;

    private const double Middle = 960;

    // A name that is cut keeps so much; where that has no room, one stands less in the line and counts among the others.
    private const double LeastName = 165;

    /// <summary>The units of the HUD for one of the world at its usual zoom.</summary>
    internal const double Unit = 1.5;

    /// <summary>The size of a text of the prototype as the HUD counts it, by the height of its letters; never under the smallest text of the gamepad.</summary>
    internal static double Letters(double text) => Math.Max(22, Math.Round(text * 4 / 3));

    /// <param name="room">Where the line of 36 may stand, from left to right: in the middle of the screen where it can.</param>
    /// <param name="left">The left edge of the board.</param>
    /// <returns>The elements, and where what stands below them at the left may begin.</returns>
    public static (IReadOnlyList<PadElement> Elements, double Bottom) Elements(PadOrderShown order, PadHudRound round, (double From, double Until) room, double left, double top, PadMeasure measure, PadLook look) =>
        round.OrderStyle == "37" ? OnBoard(order, round, left, top, look) : InLine(order, round, room, top, measure, look);

    private static string NameOf(PadOrderShown order, int place, bool board) => !order.Turns[place].Hero ? order.Turns[place].Name : place > 0 || board || !order.Acts ? "You" : "Your turn";

    private static IEnumerable<PadElement> Pictured(PadFightTurn who, int place, PadBox box, PadHudRound round) =>
        [new($"order {place + 1} picture", PadElementKind.Face, box) { Picture = who.Picture is { } name ? PadFaces.Sized(name, (int)box.Width) : null, Colour = round.Ink(Face.Frame), OnPlate = true }];

    private static (IReadOnlyList<PadElement>, double) InLine(PadOrderShown order, PadHudRound round, (double From, double Until) room, double top, PadMeasure measure, PadLook look)
    {
        var (size, pad, gap, high, first) = (Letters(Line.Text), Line.Pad * Unit, Line.Gap * Unit, Math.Round(Line.Height * Unit), Line.FirstHeight * Unit);
        var (picture, small, number) = (Line.Picture.Size * Unit, Line.Small.Size * Unit, Line.Small.Number * Unit * look.Text);
        // What stands before a name in its plate. Every name is measured at the weight it is drawn with.
        double Before(int i) => i == 0 ? (Line.Picture.At + Line.Picture.Gap) * Unit + picture : pad + number + (round.AllPictured ? small + Line.Small.Gap * Unit : 4 * Unit);
        string[] names = [.. order.Turns.Select((_, i) => NameOf(order, i, false))];
        double[] wide = [.. names.Select(name => Math.Ceiling(measure(name, size, true)) + 2)];
        var more = order.More > 0 ? $"+{order.More}" : string.Empty;
        var last = more.Length > 0 ? Math.Ceiling(measure(more, size, false)) + 2 * pad + 2 + gap : 0;
        var fixedPart = names.Select((_, i) => Before(i) + pad).Sum() + gap * (names.Length - 1) + last;
        var most = Longest(wide, room.Until - room.From - fixedPart);
        if (most < LeastName && most < wide.Max() && names.Length > 2) return InLine(order with { Turns = [.. order.Turns.SkipLast(1)], More = order.More + 1 }, round, room, top, measure, look);
        var whole = fixedPart + wide.Sum(width => Math.Min(width, most));
        var x = Math.Round(Math.Max(room.From, Math.Min(Middle - whole / 2, room.Until - whole)));
        var (elements, slide, lit) = (new List<PadElement>(), Math.Round((1 - round.Order.Change) * Line.Slide * Unit), order.Acts ? Lit(round, Line.LineFrom) : 0);
        for (var i = 0; i < names.Length; i++)
        {
            var (room1, name) = (Math.Min(wide[i], most), x + Before(i));
            var width = Before(i) + room1 + pad;
            elements.Add(new("order " + (i + 1), PadElementKind.Panel, new(x + slide, top, width, i == 0 ? first : high)) { Strength = round.Order.Opacity });
            if (i == 0)
            {
                elements.AddRange(Pictured(order.Turns[i], i, new(x + Line.Picture.At * Unit, top + Line.Picture.At * Unit, picture, picture), round));
                if (order.Acts) elements.Add(new("order line", PadElementKind.Block, new(name, top + (Line.LineAt - Line.Line / 2) * Unit, room1, Line.Line * Unit)) { Colour = round.Ink("gold", lit) });
                elements.Add(Words(i, names[i], name, room1, top + Line.FirstTextAt * Unit, size) with { Marked = order.Acts, Role = order.Acts ? null : "value" });
            }
            else
            {
                elements.Add(Quiet($"order {i + 1} number", $"{i + 1}", x + pad, number, top + Line.TextAt * Unit, size));
                if (round.AllPictured) elements.AddRange(Pictured(order.Turns[i], i, new(x + pad + number, top + Line.Small.At * Unit, small, small), round));
                elements.Add(Words(i, names[i], name, room1, top + Line.TextAt * Unit, size));
            }
            x += width + gap;
        }
        if (more.Length > 0)
        {
            elements.Add(new("order more", PadElementKind.Panel, new(x + slide, top, last - gap, high)) { Strength = round.Order.Opacity });
            elements.Add(Quiet("order more number", more, x + pad, last - gap - 2 * pad, top + Line.TextAt * Unit, size));
        }
        return (elements, top + first);
    }

    private static (IReadOnlyList<PadElement>, double) OnBoard(PadOrderShown order, PadHudRound round, double left, double top, PadLook look)
    {
        var (width, high) = (Math.Round(Board.Width * Unit * look.Text), Board.Height * Unit);
        var (size, firstSize, rise) = (Letters(Board.Text), Letters(Board.FirstText), Math.Round((1 - round.Order.Change) * Board.Rise * Unit));
        var (picture, small, right) = (Board.Picture.Size * Unit, Board.Small.Size * Unit, left + width - 21);
        var (words, first) = (left + (Board.Picture.At + Board.Picture.Gap) * Unit + picture, top + Board.Rows[0] * Unit);
        var elements = new List<PadElement>
        {
            new("order", PadElementKind.Panel, new(left, top + rise, width, high)) { Strength = round.Order.Opacity },
            new("order light", PadElementKind.Block, new(left + 7.5, top + 7.5 + rise, width - 15, (Board.Rule - 7) * Unit)) { Colour = round.Ink(Board.Light, order.Acts ? Board.LightOpacity * Lit(round, Board.LightFrom) : 0) },
            new("order rule", PadElementKind.Block, new(left + 18, top + Board.Rule * Unit, width - 36, Unit)) { Colour = round.Ink("brass") },
        };
        elements.AddRange(Pictured(order.Turns[0], 0, new(left + Board.Picture.At * Unit, top + Board.Picture.At * Unit, picture, picture), round));
        // Larger words need more room between the two lines.
        var apart = 6 * (look.Text - 1);
        elements.Add(Words(0, NameOf(order, 0, true), words, right - words, first - (Board.NameUp + apart) * Unit, firstSize) with { Marked = order.Acts, Role = order.Acts ? null : "value" });
        if (order.Acts) elements.Add(Words(0, "Now", words, 60 * look.Text, first + (Board.NowDown + apart) * Unit, size) with { Id = "order now" });
        if (order.More > 0) elements.Add(Quiet("order more", $"+{order.More}", right - 60 * look.Text, 60 * look.Text, first + (Board.NowDown + apart) * Unit, size, atRight: true));
        for (var i = 1; i < order.Turns.Count; i++)
        {
            var (middle, next) = (top + Board.Rows[i] * Unit, 54 * look.Text);
            elements.Add(Quiet($"order {i + 1} number", i == 1 ? "Next" : $"{i + 1}", left + 21, next, middle, size));
            if (round.AllPictured) elements.AddRange(Pictured(order.Turns[i], i, new(right - small, middle - small / 2, small, small), round));
            var until = right - (round.AllPictured ? small + Board.Small.Gap * Unit : 0);
            elements.Add(Words(i, "", left + 21 + next, until - left - 21 - next, middle, size) with { Detail = NameOf(order, i, true) });
        }
        return (elements, top + high);
    }

    // How strong the light of the one who acts is: it begins dim when he gets the turn.
    private static double Lit(PadHudRound round, double from) => (from + (1 - from) * Math.Min(round.Order.Open, round.Order.Change)) * round.Order.Opacity;

    private static PadElement Words(int place, string text, double x, double width, double middle, double size) =>
        new($"order {place + 1} name", PadElementKind.Label, new(x, middle - 24, width, 48), text, size) { Role = "value", OnPlate = true };

    private static PadElement Quiet(string id, string text, double x, double width, double middle, double size, bool atRight = false) =>
        new(id, PadElementKind.Label, new(x, middle - 24, width, 48), atRight ? "" : text, size) { Detail = atRight ? text : "", Ink = PadPicture.Dim, OnPlate = true };

    // The longest a name may be so that all of them fit: only the long ones are cut.
    private static double Longest(double[] wide, double room)
    {
        if (wide.Sum() <= room) return wide.Max();
        var (left, rest) = (room, wide.Length);
        foreach (var width in wide.Order())
        {
            if (width * rest > left) return Math.Max(1, Math.Floor(left / rest));
            (left, rest) = (left - width, rest - 1);
        }
        return wide.Max();
    }
}
