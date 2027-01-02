using System.Globalization;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// The instruments of the character's sheet: the dial of the alignment, the ruler of the aptitude and the glass tube of a skill. Where their pieces stand is in units of the kit's parts, to the numbers <c>tools/pad_kit/instruments.py</c> draws
/// them by and the prototype has (<c>tools/pad_prototype/library/sheet.js</c>).
/// </summary>
internal static class PadInstruments
{
    /// <summary>The names of the two signs at the ends of the ruler, which are the game's own pictures.</summary>
    public const string Magick = "aptitude magick", Technology = "aptitude technology";

    // The dial: its side, the middle of its ring and hub, how far the needle leans at 100, the needle, the middle of the window and the height of its number.
    private const double Side = 300, Hub = 150, Lean = 90, NeedleWidth = 30, NeedleHeight = 150, Window = 218, Number = 32, SmallestNumber = 22;
    // The ruler: its size, the places of -100 and 100, the signs at its ends, the pointer and its tip.
    private const double Long = 528, High = 90, From = 84, To = 444, Sign = 60, SignAt = 42, SignMiddle = 45, PointerWidth = 30, PointerHeight = 54, Tip = 46, PointerTop = 30;

    /// <param name="value">-100 evil to 100 good.</param>
    public static IEnumerable<PadElement> Dial(PadBox box, int value)
    {
        var k = box.Width / Side;
        yield return new("dial", PadElementKind.Panel, box) { Settled = true, Role = "dial" };
        yield return new("dial needle", PadElementKind.Panel, new(box.X + (Hub - NeedleWidth / 2) * k, box.Y + (Hub - NeedleHeight) * k, NeedleWidth * k, NeedleHeight * k)) { Settled = true, Role = "dial.needle", Turn = Math.Clamp(value, -100, 100) / 100d * Lean };
        yield return new("dial number", PadElementKind.Label, new(box.X + box.Width / 4, box.Y + Window * k - 18, box.Width / 2, 36), (value > 0 ? "+" : "") + value.ToString(CultureInfo.InvariantCulture), Math.Max(SmallestNumber, Number * k))
            { Settled = true, Centred = true, Strong = true, Inset = 0 };
    }

    /// <param name="value">-100 technology to 100 magick.</param>
    public static IEnumerable<PadElement> Scale(double x, double y, double width, int value)
    {
        var k = width / Long;
        yield return new("scale", PadElementKind.Panel, new(x, y, width, High * k)) { Settled = true, Role = "scale" };
        foreach (var (name, at) in new[] { (Technology, SignAt), (Magick, Long - SignAt) })
            yield return new(name, PadElementKind.Art, new(x + (at - Sign / 2) * k, y + (SignMiddle - Sign / 2) * k, Sign * k, Sign * k)) { Settled = true, Picture = name };
        yield return new("scale pointer", PadElementKind.Panel, new(x + (From + (To - From) * (Math.Clamp(value, -100, 100) + 100) / 200d - PointerWidth / 2) * k, y + (PointerTop - Tip) * k, PointerWidth * k, PointerHeight * k)) { Settled = true, Role = "scale.pointer" };
    }

    /// <summary>A tube of so many steps in a row: red so far as they are kept, orange where they are bought and not kept.</summary>
    /// <param name="fresh">How far the last one has filled.</param>
    public static IEnumerable<PadElement> Tube(string row, PadBox box, int steps, int kept, int bought, double fresh)
    {
        // The ends of a gauge that lies (PadDress.Gauge).
        const double end = 6;
        yield return new($"{row} tube", PadElementKind.Gauge, box) { Settled = true, On = row, Role = "tube", Part = bought <= 0 ? 0 : Math.Min(.9999, (kept + bought - 1 + fresh) / steps), Colour = PadPicture.Taken };
        if (kept > 0) yield return new($"{row} tube kept", PadElementKind.Gauge, box) { Settled = true, On = row, Role = "tube.had", Part = Math.Min(.9999, (double)kept / steps), Colour = PadHud.Health };
        var one = (box.Width - 2 * end) / steps;
        for (var i = 1; i < steps; i++) yield return new($"{row} tube {i}", PadElementKind.Block, new(box.X + end + i * one - 1, box.Y + 4, 2, box.Height - 8)) { Settled = true, On = row, Colour = PadPicture.Dark with { A = 190 } };
    }
}
