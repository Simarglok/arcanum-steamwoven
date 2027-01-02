using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// The plate that names a written thing the hero was just given, in a talk or by a script, and the button that reads it. It looks for the free place nearest to the middle above, stays there as long as that is free, and is not shown while
/// there is none; the message beside the HUD tells of the thing all the same.
/// </summary>
public sealed class PadGivenPlate
{
    private const double Left = 96, Right = 1824, Top = 54, Bottom = 940, Middle = 960, Step = 24, Space = 14, Least = 2, Side = 16, Text = 22, Name = 24, SignHigh = 48;
    public const string Words = "You received a paper", Reads = "Hold: read";

    private (string Name, double X, double Y)? _at;

    public void Forget() => _at = null;

    /// <param name="name">What was given; empty: it has no name; null: nothing.</param>
    /// <param name="keep">What it does not cover.</param>
    public IReadOnlyList<PadElement> Elements(string? name, IReadOnlyList<PadBox> keep, GlyphFamily family, PadMeasure measure, PadLook look)
    {
        ArgumentNullException.ThrowIfNull(keep);
        ArgumentNullException.ThrowIfNull(measure);
        ArgumentNullException.ThrowIfNull(look);
        if (name is null) { _at = null; return []; }
        var line = PadPicture.LinePitch * look.Text;
        var width = Math.Ceiling(Math.Max(Math.Max(measure(name, Name, true), measure(Words, Text, false)) + 2 * Side + 2, PadPicture.PlateWidth(Reads, Text, ControllerButtons.Menu, family, measure)));
        var (words, title) = (Math.Ceiling(Text * line), name.Length == 0 ? 0 : Math.Ceiling(Name * line));
        var high = 8 + words + title + SignHigh;
        bool Free(double x, double y, double space) => x >= Left && x + width <= Right && y >= Top && y + high <= Bottom - look.Raise
            && !keep.Any(other => other.X < x + width + space && other.Right > x - space && other.Y < y + high + space && other.Bottom > y - space);
        if (_at is not { } at || at.Name != name || !Free(at.X, at.Y, Least))
        {
            _at = null;
            var nearest = double.PositiveInfinity;
            for (var y = Top; y + high <= Bottom; y += Step)
                for (var x = Middle - width / 2 - Math.Floor((Middle - width / 2 - Left) / Step) * Step; x + width <= Right; x += Step)
                    if (Math.Pow(x + width / 2 - Middle, 2) + Math.Pow((y - Top) * 1.5, 2) is var away && away < nearest && Free(x, y, Space)) (nearest, _at) = (away, (name, x, y));
            if (_at is null) return [];
        }
        var (_, left, top) = _at!.Value;
        return [new("given", PadElementKind.Panel, new(left, top, width, high)) { Role = "plate", Tap = new(Action: PadWorldPage.ReadGiven) },
            new("given words", PadElementKind.Label, new(left + Side, top + 8, width - 2 * Side, words), Words, Text) { Ink = PadPicture.Dim },
            .. name.Length == 0 ? Array.Empty<PadElement>() : [new("given name", PadElementKind.Label, new(left + Side, top + 8 + words, width - 2 * Side, title), name, Name) { Role = "heading" }],
            new("given read", PadElementKind.Label, new(left + Side - 2, top + high - SignHigh, width - 2 * Side, SignHigh), Reads, Text) { Button = ControllerButtons.Menu, OnPlate = true, Tap = new(Action: PadWorldPage.ReadGiven) }];
    }
}
