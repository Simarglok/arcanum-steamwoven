using System.Globalization;
using Arcanum.Presentation.Hud;
using Arcanum.Simulation.Items;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>Money and ammunition as the original's window has them, a picture and its number in a field for each in its order, and under them the load and the speed. What there is none of is dim.</summary>
public static class PadSums
{
    private const double Gap = 6, Beside = 3, Edge = 5, Least = 18, Least2 = 20, Inset = 28;
    // Gold has room for seven digits, the others for four.
    private static readonly (string Id, int? Ammo, int Digits)[] Kinds = [("gold", null, 7), ("arrows", 0, 4), ("bullets", 1, 4), ("charges", 2, 4), ("fuel", 3, 4)];

    /// <summary>One line of fields over the whole width.</summary>
    /// <param name="size">The size of the numbers; they get smaller where the line has no room for all of them.</param>
    public static IEnumerable<PadElement> Fields(AreaInventoryView view, PadBox line, double size, double icon, PadMeasure measure)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(measure);
        double Digits(int count) => measure(new string('0', count), size, true) + 2 * Edge;
        double Room() => Kinds.Sum(kind => icon + Beside + Digits(kind.Digits)) + (Kinds.Length - 1) * Gap;
        while (size > Least && Room() > line.Width) size -= .5;
        var (x, more) = (line.X, (line.Width - Room()) / Kinds.Length);
        foreach (var (id, ammo, digits) in Kinds)
        {
            var (have, wide) = (ammo is { } type ? type < view.Ammo.Count ? view.Ammo[type] : 0 : view.Gold, Digits(digits) + more);
            yield return new("sign " + id, PadElementKind.Picture, new(x, line.Y, icon, line.Height)) { Picture = PadThingNames.Sum(ammo), Grey = have == 0 };
            yield return new("sum " + id, PadElementKind.Label, new(x + icon + Beside, line.Y, wide, line.Height), TextSize: size) { Detail = have.ToString(CultureInfo.InvariantCulture), Role = PadThingPanel.Field, Grey = have == 0, Strong = true, FitsPlace = true };
            x += icon + Beside + wide + Gap;
        }
    }

    /// <summary>The load with what it may be before the next level, and the speed; empty where the game does not tell them.</summary>
    public static (string Load, string Speed) Words(AreaInventoryView view, AreaInventoryTexts texts)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(texts);
        return (view.Carry is { } carry ? string.Create(CultureInfo.InvariantCulture, $"Weight {carry.Weight} of {CarryRules.Threshold(carry.Level, carry.CarryWeight)} {texts.Line(AreaInventoryTexts.UnitLine)}, {(carry.Level == 0 ? "not encumbered" : texts.LevelName(carry.Level).ToLowerInvariant())}") : string.Empty,
            view.Speed is { } speed ? string.Create(CultureInfo.InvariantCulture, $"{texts.Line(AreaInventoryTexts.SpeedLine)} {speed}") : string.Empty);
    }

    /// <summary>The load and the speed in two fields.</summary>
    public static IEnumerable<PadElement> Load(AreaInventoryView view, AreaInventoryTexts texts, PadBox line, double size, PadMeasure measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        var (load, speed) = Words(view, texts);
        const double gap = 8;
        while (size > Least2 && measure(load, size, false) + measure(speed, size, false) + 2 * Inset + gap > line.Width) size -= .5;
        var right = Math.Ceiling(measure(speed, size, false) + Inset);
        yield return new("load", PadElementKind.Label, line with { Width = line.Width - right - gap }, load, size) { Role = PadThingPanel.Field, FitsPlace = true };
        yield return new("speed", PadElementKind.Label, line with { X = line.Right - right, Width = right }, speed, size) { Role = PadThingPanel.Field, FitsPlace = true };
    }

    /// <summary>The height of <see cref="InPanel"/>.</summary>
    public const double PanelHeight = 36 + 10 + 32;

    /// <summary>The same at the foot of a panel: the fields, and under them the load and the speed in quiet words.</summary>
    public static IEnumerable<PadElement> InPanel(AreaInventoryView view, AreaInventoryTexts texts, double x, double y, double width, PadMeasure measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        foreach (var field in Fields(view, new(x, y, width, 36), PadThingPanel.Small, 30, measure)) yield return field;
        var (load, speed) = Words(view, texts);
        var right = Math.Ceiling(measure(speed, PadThingPanel.Small, false)) + 1;
        yield return new("load", PadElementKind.Label, new(x, y + 46, width - right - 12, 32), load, PadThingPanel.Small) { Ink = PadPicture.Dim, FitsPlace = true };
        yield return new("speed", PadElementKind.Label, new(x + width - right, y + 46, right, 32), speed, PadThingPanel.Small) { Ink = PadPicture.Dim, FitsPlace = true };
    }
}
