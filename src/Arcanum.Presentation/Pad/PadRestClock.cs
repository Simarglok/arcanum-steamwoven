namespace Arcanum.Presentation.Pad;

/// <summary>What the clock of a day shows.</summary>
/// <param name="Hour">The hour of its hand, 0 to 24.</param>
/// <param name="Hours">The hours of the arc from there on; more than a day goes round once, 0: none.</param>
public readonly record struct PadDial(double Hour, double Hours);

/// <summary>The clock of a day of 24 hours on the page of the rest, as in the prototype: midnight below and noon above, the night from 20 to 7 dark, the hand at the hour, the arc over what will pass.</summary>
internal static class PadRestClock
{
    /// <summary>How far the outer ring reaches beyond the radius the clock is given.</summary>
    private const double Beyond = 16.5;

    /// <summary>The clock with its words.</summary>
    /// <param name="time">The time, over the middle.</param>
    /// <param name="says">How long, under the middle.</param>
    public static IEnumerable<PadElement> Elements(double x, double y, double radius, PadDial dial, string time, string says)
    {
        PadElement Word(string id, string text, double atX, double atY, double width, double height, double size) => new(id, PadElementKind.Label, new(atX - width / 2, atY - height / 2, width, height), text, size) { Centred = true, OnPlate = true, Ink = PadPicture.Dim };
        var (out_, far) = (radius + Beyond, radius - 72);
        yield return new("dial", PadElementKind.Dial, new(x - out_, y - out_, 2 * out_, 2 * out_)) { Dial = dial };
        yield return Word("noon", "noon", x, y - far, 200, 42, 22);
        yield return Word("clock", time, x, y - 62, 240, 54, 30) with { Ink = null, Role = "heading" };
        yield return Word("6am", "6am", x - far + 14, y, 112, 42, 22);
        yield return Word("6pm", "6pm", x + far - 14, y, 112, 42, 22);
        yield return Word("hours", says, x, y + 64, 300, 46, 24);
        yield return Word("midnight", "midnight", x, y + far, 200, 42, 22);
    }

    public static void Draw(List<PadMark> marks, PadElement element, PadKit? kit)
    {
        var (x, y, r, (hour, hours)) = (element.Box.CentreX, element.Box.CentreY, element.Box.Width / 2 - Beyond, element.Dial);
        PadColour Strong(PadColour colour, double alpha) => colour with { A = (byte)Math.Round(255 * alpha) };
        var (line, ground) = (kit?.Mark("dial.line", PadPicture.Border) ?? PadPicture.Border, kit?.Mark("dial.ground", PadPicture.Dark) ?? PadPicture.Dark);
        var (text, accent, bright, black) = (kit?.Ink("text") ?? PadPicture.Light, kit?.Mark("ring", PadPicture.Light) ?? PadPicture.Light, kit?.Ink("tab.marked") ?? PadPicture.White, new PadColour(0, 0, 0));
        static double Angle(double at) => (at / 24 + .25) * 2 * Math.PI;
        void Ring(double radius, double wide, PadColour colour, double from = 0, double over = 24) =>
            marks.Add(new(PadMarkKind.Arc, new(x - radius, y - radius, 2 * radius, 2 * radius), colour, wide) { From = Angle(from), Sweep = over / 24 * 2 * Math.PI });
        // From one distance of the middle to another, in the direction of an hour.
        PadBox Ray(double at, double from, double to) => new(x + from * Math.Cos(Angle(at)), y + from * Math.Sin(Angle(at)), (to - from) * Math.Cos(Angle(at)), (to - from) * Math.Sin(Angle(at)));
        void Dot(double distance, double size, PadColour colour) { var at = Ray(hour, distance, distance); marks.Add(new(PadMarkKind.Arc, new(at.X - size / 4, at.Y - size / 4, size / 2, size / 2), colour, size / 2) { Sweep = 2 * Math.PI }); }

        marks.Add(new(PadMarkKind.Fill, new(x - r - 14, y - r - 14, 2 * r + 28, 2 * r + 28), Strong(ground, .8), Radius: r + 14));
        Ring(r + 14, 5, line);
        Ring(r - 20, 42, Strong(text, .2), 7, 13);
        Ring(r - 20, 42, Strong(black, .42), 20, 11);
        Ring(r - 42, 1.5, Strong(line, .8));
        if (hours > 0) Ring(r - 20, 26, Strong(accent, .72), hour, Math.Min(24, hours));
        for (var at = 0; at < 24; at++) marks.Add(new(PadMarkKind.Line, Ray(at, r + 8, r + 8 - (at % 6 == 0 ? 22 : 10)), line, at % 6 == 0 ? 4 : 2));
        // The hand, with round ends and a shade.
        marks.Add(new(PadMarkKind.Line, Ray(hour, r - 98, r), Strong(black, .45), 11));
        marks.Add(new(PadMarkKind.Line, Ray(hour, r - 96, r - 2), bright, 6));
        Dot(r - 96, 6, bright);
        Dot(r - 2, 6, bright);
    }
}
