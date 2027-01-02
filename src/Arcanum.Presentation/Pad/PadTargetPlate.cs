using Arcanum.Data.Area;
using Arcanum.Input;

namespace Arcanum.Presentation.Pad;

/// <summary>The plate at a target: its name, the word of what A does with it, and under them the lines that tell of it. The world and every choice of a target lay it out by this one class.</summary>
public sealed class PadTargetPlate
{
    /// <summary>What A held does with a written thing, as a line of its plate.</summary>
    public const string TakeAndRead = "Hold: take and read";

    private const double NameSize = 24, LineSize = 22, Row = 48, HoldRow = 46, Gap = 8, LineHeight = 34, Side = 14, Widest = 620;

    /// <summary>Where the values and companions, the clock and signs and the messages of the pad's HUD stand; the plate leaves them free.</summary>
    public static readonly IReadOnlyList<PadBox> HudPlaces = [new(96, 886, 300, 140), new(96, 772, 640, 114), new(1474, 54, 350, 100), new(96, 54, 470, 150)];

    /// <summary>The picture of the blade where it lies in the plate.</summary>
    public const string BladePicture = "fight blade";
    // The place of a picture at the left of the plate.
    private const double PictureWidth = 84, PictureHeight = 92;

    private readonly PadPlate _plate = new();

    /// <summary>Where the plate stood last to the blade of its target.</summary>
    public PadBladeSide Blade { get; private set; }

    private (AreaObjectKey Key, double Chosen)? _placed;
    // How large the plate of this target stands, since it had no room in the player's size; it does not grow back while he is named.
    private double _larger = double.PositiveInfinity;

    /// <summary>Nothing is named now: the next plate chooses its side anew.</summary>
    public void Forget() { (_placed, _larger, Blade) = (null, double.PositiveInfinity, default); _plate.Forget(); }

    /// <param name="button">The sign before the word; none for a word that only tells why A does nothing.</param>
    /// <param name="hold">What the same button does when it is held, under the lines; null: the prompts alone tell it.</param>
    /// <param name="keep">What the plate must not cover besides the target and the HUD.</param>
    public IReadOnlyList<PadElement> Elements(PadWorldTarget target, PadTargetWord word, ControllerButtons button, IReadOnlyList<PadBox> keep, PadBox free, GlyphFamily family, PadMeasure measure, PadLook? look = null, string? hold = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(measure);
        var chosen = (look ?? PadLook.Usual).Text;
        if (_placed != (target.Key, chosen)) { Forget(); _placed = (target.Key, chosen); }
        // What lies there comes before a place that is only kept for the HUD; what the HUD shows now is in the list already.
        PadBox[] kept = target.Shadow is { } shadow ? [.. keep, shadow, .. HudPlaces] : [.. keep, .. HudPlaces];
        // Larger, it gets smaller as far as it must to stand free, at most to the usual size; the text goes with its box.
        for (_larger = Math.Min(_larger, chosen); ; _larger = Math.Max(1, _larger - .125))
        {
            var larger = _larger;
            var elements = At(larger, (text, size, heavy) => measure(text, size * larger / chosen, heavy), out var box);
            if (larger == 1 || !kept.Any(other => PadPlate.Meet(box, other))) return elements;
        }

        IReadOnlyList<PadElement> At(double larger, PadMeasure measure, out PadBox box)
        {
            var (most, pitch) = (Widest * larger, LineHeight * larger);
            var elements = new List<PadElement>();
            double Wide(string text, double size, ControllerButtons sign) => text.Length == 0 ? 0 : PadPicture.PlateWidth(text, size, sign, family, measure);
            var (name, act) = (Math.Min(Wide(target.Name, NameSize, ControllerButtons.None), most), Wide(word.Text, LineSize, button));
            var head = name + act + (name > 0 && act > 0 ? Gap : 0);
            var lines = target.Lines.Count == 0 ? 0 : Math.Min(most, target.Lines.Max(line => 2 * Side + measure(line.Text, LineSize, false) + measure(line.Detail, LineSize, false)
                + (line.Text.Length > 0 && line.Detail.Length > 0 ? 24 : 0) + 2));
            // Inside its panel, so without the edge of a plate of its own.
            var held = hold is null ? 0 : HoldRow;
            if (hold is not null) lines = Math.Max(lines, Math.Min(most, 2 * Side + Wide(hold, LineSize, button) - 2 * PadPicture.Padding));
            if (head == 0 && lines == 0) { box = default; return elements; }
            var top = head > 0 ? Row + (lines > 0 ? Gap : 0) : 0;
            var (wide, high) = (Math.Max(head, lines), top + (lines > 0 ? target.Lines.Count * pitch + 12 + held : 0));
            var (picture, side) = (target.Portrait, default(PadBladeSide));
            if (target.Hilts.Count > 0)
            {
                if (PadPlate.AtBlade(wide, high, target.Body, target.Hilts, kept, free, Blade) is { } beside) { (box, side) = beside; picture = null; }
                else (box, picture) = (default, BladePicture);
            }
            else box = default;
            Blade = side;
            // Beside the texts a picture has a place of its own.
            var aside = picture is null ? 0 : PictureWidth * larger + Gap;
            if (side == PadBladeSide.InPlate) box = _plate.Place(wide + aside, Math.Max(high, picture is null ? 0 : PictureHeight * larger), target.Body, kept, free, target.Shadow);
            if (picture is not null) elements.Add(new("picture", PadElementKind.Thing, new(Math.Round(box.X), Math.Round(box.Y), PictureWidth * larger, PictureHeight * larger)) { Picture = picture, TakesFocus = false });
            var middle = box.CentreX + aside / 2;
            var x = Math.Round(middle - head / 2);
            var y = Math.Round(box.Y);
            if (name > 0) elements.Add(new("name", PadElementKind.Label, new(x, y, name, Row), target.Name, NameSize) { Centred = true, Tap = button == ControllerButtons.None ? null : new(Button: button) });
            if (act > 0) elements.Add(new("word", PadElementKind.Label, new(x + head - act, y, act, Row), word.Text, LineSize) { Button = button, Grey = !word.Acts });
            if (lines > 0)
            {
                var panel = new PadBox(Math.Round(middle - lines / 2), y + top, lines, target.Lines.Count * pitch + 12 + held);
                // A number has the ink of the words. However many lines it has: the corners of a panel would lie under the texts.
                elements.Add(new("look", PadElementKind.Panel, panel) { Role = "plate" });
                for (var i = 0; i < target.Lines.Count; i++)
                    elements.Add(new("line " + (i + 1), PadElementKind.Label, new(panel.X + Side, panel.Y + 6 + i * pitch, lines - 2 * Side, pitch), target.Lines[i].Text, LineSize) { Detail = target.Lines[i].Detail, Role = "number" });
                if (hold is not null) elements.Add(new("hold", PadElementKind.Label, new(panel.X + Side, panel.Bottom - held - 2, lines - 2 * Side, held), hold, LineSize) { Button = button, OnPlate = true });
            }
            return elements;
        }
    }
}
