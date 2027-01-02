namespace Arcanum.Presentation.Pad;

/// <summary>The values of a line of the options.</summary>
/// <param name="All">Every value it can have.</param>
/// <param name="At">The one it has.</param>
public sealed record PadValues(IReadOnlyList<string> All, int At)
{
    /// <summary>How far a slider is, 0 to 1; its value is then the only word.</summary>
    public double? Part { get; init; }

    public bool Equals(PadValues? other) => other is not null && At == other.At && Part == other.Part && All.SequenceEqual(other.All);
    public override int GetHashCode() => HashCode.Combine(At, Part, All.Count);
}

/// <summary>Draws the values at the right of their line, as in the prototype: all in sight and the chosen one on a plate; where they have no room the chosen one alone between two arrows; a slider as a bar with its value.</summary>
internal static class PadValueLook
{
    private const double End = 18, Around = 20, Between = 60, Alone = 420, Larger = 110, Arrow = 8, Bar = 10;

    /// <summary>Where the values begin: the name of the line has the room before it.</summary>
    public static double Draw(List<PadMark> marks, PadElement element, PadValues values, bool on, PadColour ink, PadColour second, PadMeasure measure, PadKit? kit)
    {
        var (box, size) = (element.Box, element.TextSize);
        var (right, middle) = (box.Right - End, box.CentreY);
        var (accent, ground) = (kit?.Mark("ring", PadPicture.Light) ?? PadPicture.Light, kit?.Mark("dial.ground", PadPicture.Dark) ?? PadPicture.Dark);
        void Word(string text, double x, PadColour colour, bool heavy) => marks.Add(new(PadMarkKind.Text, new(x, middle - size / 2, measure(text, size, heavy), size), colour, size, text, heavy));
        double[] widths = [.. values.All.Select(value => measure(value, size, true) + 2 * Around)];
        if (values.Part is null && widths.Sum() < box.Width - measure(element.Text, size, true) - Between)
        {
            var x = right + End - 10 - widths.Sum();
            var from = x;
            for (var i = 0; i < widths.Length; x += widths[i++])
            {
                var (chosen, text) = (i == values.At, values.All[i]);
                var plate = new PadBox(x, box.Y + 8, widths[i], box.Height - 16);
                if (chosen && (on || !PadDress.Lay(marks, kit, "tab", ".marked", plate))) marks.Add(new(PadMarkKind.Fill, plate, on ? ground : PadPicture.Plate, Radius: 6));
                Word(text, x + (widths[i] - measure(text, size, chosen)) / 2, !chosen ? on ? ink : second : on ? kit?.Ink("text") ?? PadPicture.Light : kit?.Ink("tab.marked") ?? PadPicture.Light, chosen);
            }
            return from;
        }
        var left = right - (Alone + Larger * 2 * (element.Larger - 1));
        var word = values.All[Math.Clamp(values.At, 0, values.All.Count - 1)];
        if (on)
        {
            Chevron(left + Arrow, -1, values.Part is null or > 0);
            Chevron(right - Arrow, 1, values.Part is null or < 1);
        }
        if (values.Part is not { } part) { Word(word, (left + right - measure(word, size, true)) / 2, on ? ink : kit?.Ink("tab.marked") ?? PadPicture.Light, true); return left; }
        var bar = new PadBox(left + 34, middle - Bar / 2, right - left - 68 - measure("10 of 10", size, true) - 20, Bar);
        marks.Add(new(PadMarkKind.Fill, bar, ground, Radius: Bar / 2));
        if (part > 0) marks.Add(new(PadMarkKind.Fill, bar with { Width = Math.Max(Bar, bar.Width * part) }, accent, Radius: Bar / 2));
        marks.Add(new(PadMarkKind.Frame, bar, on ? ink : second, 1, Radius: Bar / 2));
        Word(word, right - 34 - measure(word, size, true), ink, true);
        return left;

        void Chevron(double x, int by, bool can)
        {
            var colour = can ? ink : ink with { A = 80 };
            foreach (var up in new[] { -10, 10 }) marks.Add(new(PadMarkKind.Line, new(x + by * 5, middle, -by * 11, up), colour, 4));
        }
    }
}
