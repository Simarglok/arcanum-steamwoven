namespace Arcanum.Presentation.Pad;

/// <summary>The words of a plate with two texts (<see cref="PadElement.Under"/>): the heavy one from the top on, and under it the quiet one in smaller letters. Each takes as many lines as it needs.</summary>
internal static class PadPlateText
{
    private const double Side = 14, Top = 18, Between = 2, Under = 14;

    private static IReadOnlyList<string> Lines(string text, double width, double size, bool heavy, PadMeasure measure) => PadPicture.Lines(text, width, size, heavy, int.MaxValue, measure);

    public static IEnumerable<PadMark> Draw(PadElement element, PadColour ink, PadColour quiet, PadColour? edge, PadMeasure measure)
    {
        var (x, y, width) = (element.Box.X + Side, element.Box.Y + Top, element.Box.Width - 2 * Side);
        foreach (var (text, size, heavy, colour) in new[] { (element.Text, element.TextSize, true, ink), (element.Under, element.UnderSize, false, quiet) })
        {
            var pitch = size * PadPicture.LinePitch;
            foreach (var line in Lines(text, width, size, heavy, measure))
            {
                yield return new(PadMarkKind.Text, new(x, y + (pitch - size) / 2, measure(line, size, heavy), size), colour, size, line, heavy) { Edge = edge };
                y += pitch;
            }
            y += Between;
        }
    }

    /// <summary>The plate in the player's size of the text, smaller only where a word has no room, and how high it has to be.</summary>
    public static (PadElement Plate, double Height) Grown(PadElement element, PadType type)
    {
        var (width, larger) = (element.Box.Width - 2 * Side, type.Look.Text);
        double Longest(string text, double size, bool heavy) => text.Split(' ').Max(word => type.Measure(word, size, heavy));
        while (larger > 1 && Math.Max(Longest(element.Text, element.TextSize * larger, true), Longest(element.Under, element.UnderSize * larger, false)) > width) larger = Math.Max(1, larger - .05);
        var plate = element with { TextSize = element.TextSize * larger, UnderSize = element.UnderSize * larger, Larger = type.Look.Text };
        var lines = Lines(plate.Text, width, plate.TextSize, true, type.Measure).Count * plate.TextSize + Lines(plate.Under, width, plate.UnderSize, false, type.Measure).Count * plate.UnderSize;
        return (plate, Math.Max(element.Box.Height, Top + lines * PadPicture.LinePitch + Between + Under));
    }
}
