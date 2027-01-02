using System.Globalization;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What a page with things asks of the game about them.</summary>
public interface IPadThingsPort
{
    /// <summary>What the window of the page shows; null while it is closed.</summary>
    AreaInventoryView? View { get; }
    /// <summary>The texts of the window's lines.</summary>
    AreaInventoryTexts Texts { get; }
    /// <summary>The kind of a thing; null when it is not known.</summary>
    SessionItemType? TypeOf(string item);
    /// <summary>What the game says of a thing; null when it says nothing.</summary>
    /// <param name="focused">The thing has the focus, which counts as the pointer at rest on it.</param>
    AreaItemDescription? Describe(string item, bool focused);
    /// <summary>The focus is on no thing.</summary>
    void LookAway();
    /// <summary>How wide a text is in the letters of the pad.</summary>
    double Measure(string text, double size, bool heavy);
}

/// <summary>
/// The details of the thing in focus, the same on every page with things: its name, kind and picture, its numbers row by row, and beside each how it differs from what is worn where the thing would go. The numbers are
/// those of the original's window (<see cref="AreaItemFigures"/>); none is worked out here but the difference.
/// </summary>
public sealed class PadThingPanel(IPadThingsPort things)
{
    /// <summary>The roles of what stands here and nowhere else: a row with a number, the difference beside it, and a field with a number of its own.</summary>
    public const string Figure = "figure", Change = "change", Field = "field";

    internal const double Small = 22, Side = 24, Foot = 28;
    private const double Text = 24, TitleText = 34, Row = 40, TightRow = 34, KindHeight = 32;
    private static readonly double[] Pictures = [150, 96, 60, 0];

    private sealed record Fact(string Word, string Value, string Change = "", bool Better = false, bool Bad = false);

    /// <param name="slots">The places on the body the thing can be worn on; empty for one that is worn.</param>
    /// <param name="panel">The part of the page they stand in; its plate is the page's.</param>
    /// <param name="foot">How much of its lower end is kept for what the page says there.</param>
    /// <param name="note">What the page adds to the kind, such as the place it is worn on.</param>
    public IEnumerable<PadElement> Details(AreaInventoryView view, string item, IReadOnlyList<EquipmentSlot> slots, PadBox panel, double foot = 0, string note = "")
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(slots);
        var (x, width) = (panel.X + Side, panel.Width - 2 * Side);
        var told = things.Describe(item, focused: true);
        var beside = slots.Select(slot => view.Doll.FirstOrDefault(worn => worn.Slot == slot)?.Entity).OfType<string>().FirstOrDefault(worn => worn != item);
        var (says, facts) = FactsOf(view, item, told, beside is null ? null : things.Describe(beside, focused: false)?.Figures);
        var against = beside is null ? string.Empty : $"Against {NameOf(view, beside)}, which you wear";
        var (title, kind) = (NameOf(view, item) + (UnitsOf(view, item) is > 1 and var units ? string.Create(CultureInfo.InvariantCulture, $", {units}") : string.Empty), KindOf(view, item, told, note));
        double High(string text, double size, bool heavy) => PadPicture.TextHeight(text, width, size, heavy, things.Measure);
        var (titleHigh, kindHigh, saysHigh, againstHigh) = (Math.Min(92, High(title, TitleText, true) + 12), High(kind, Text, false) + 8, says.Length == 0 ? 0 : High(says, Text, false) + 14, against.Length == 0 ? 0 : High(against, Small, false) + 8);
        double Needs(double picture, double row) => 16 + titleHigh + 5 + kindHigh + 9 + (picture > 0 ? picture + 12 : 0) + saysHigh + facts.Count * row + againstHigh;
        // The picture gives way first, then the rows stand closer.
        var room = panel.Height - Math.Max(foot, 14);
        var (shown, pitch) = Pictures.SelectMany(picture => new[] { (picture, Row) }).Append((60, TightRow)).Append((0, TightRow)).FirstOrDefault(way => Needs(way.Item1, way.Item2) <= room, (0, TightRow));

        var y = panel.Y + 16;
        yield return new("name", PadElementKind.Title, new(x, y, width, titleHigh), title, TitleText) { Ink = InkOf(told) };
        y += titleHigh + 5;
        yield return new("kind", PadElementKind.Label, new(x, y, width, kindHigh), kind, Text) { Ink = Broken(view, item) ? PadPicture.Red : PadPicture.Dim };
        y += kindHigh + 9;
        if (shown > 0) { yield return new("picture", PadElementKind.Thing, new(x, y, width, shown)) { Picture = item, TakesFocus = false }; y += shown + 12; }
        if (says.Length > 0) { yield return new("lines", PadElementKind.Reading, new(x, y, width, saysHigh - 6), says, Text); y += saysHigh; }
        var right = facts.Select(fact => fact.Change).Where(change => change.Length > 0).Select(change => Math.Ceiling(things.Measure(change, Text, true)) + 34).DefaultIfEmpty(0).Max();
        for (var i = 0; i < facts.Count; i++, y += pitch)
        {
            var fact = facts[i];
            yield return new($"fact {i}", PadElementKind.Label, new(x, y, width - right, pitch - 4), fact.Word, Text) { Detail = fact.Value, Role = Figure, Ink = fact.Bad ? PadPicture.Red : null };
            if (fact.Change.Length > 0) yield return new($"change {i}", PadElementKind.Label, new(x + width - right, y, right, pitch - 4), TextSize: Text) { Detail = fact.Change, Role = Change, Ink = fact.Better ? PadPicture.Green : PadPicture.Red };
            yield return new($"rule {i}", PadElementKind.Label, new(x, y + pitch - 4, width, 6)) { Role = "rule" };
        }
        if (against.Length > 0) yield return new("against", PadElementKind.Label, new(x, y + 2, width, againstHigh), against, Small) { Ink = PadPicture.Dim };
    }

    /// <summary>What stands there while the focus is on an empty place of the body.</summary>
    public static IEnumerable<PadElement> Nothing(string place, PadBox panel) =>
    [
        new("name", PadElementKind.Title, new(panel.X + Side, panel.Y + 16, panel.Width - 2 * Side, 46), place, TitleText),
        new("kind", PadElementKind.Label, new(panel.X + Side, panel.Y + 67, panel.Width - 2 * Side, KindHeight), "Nothing worn", Text) { Ink = PadPicture.Dim },
    ];

    private static int UnitsOf(AreaInventoryView view, string item) => item == SessionHeroGrid.GoldEntity ? view.Gold
        : view.Pc.Concat(view.Loot).FirstOrDefault(line => line.Entity == item)?.Units ?? view.LootGrid.FirstOrDefault(thing => thing.Entity == item)?.Quantity ?? 0;

    public PadColour? InkOf(string item) => InkOf(things.Describe(item, focused: false));

    public string NameOf(AreaInventoryView view, string item)
    {
        ArgumentNullException.ThrowIfNull(view);
        return things.Describe(item, focused: false)?.Name ?? view.Grid.FirstOrDefault(thing => thing.Entity == item)?.Name ?? view.LootGrid.FirstOrDefault(thing => thing.Entity == item)?.Name
            ?? view.Doll.Concat(view.BodyDoll).FirstOrDefault(slot => slot.Entity == item)?.Name ?? string.Empty;
    }

    internal static bool Broken(AreaInventoryView view, string item) => view.Grid.Any(thing => thing.Entity == item && thing.Broken) || view.LootGrid.Any(thing => thing.Entity == item && thing.Broken);

    // The colour the game gives the name; a word below it tells the same.
    internal static PadColour? InkOf(AreaItemDescription? told) => told?.Colour switch { AreaMessageColour.Magick => PadPicture.Blue, AreaMessageColour.Hexed => PadPicture.Red, _ => null };

    private string KindOf(AreaInventoryView view, string item, AreaItemDescription? told, string note)
    {
        var kind = (item == SessionHeroGrid.GoldEntity ? SessionItemType.Gold : things.TypeOf(item)) switch
        {
            SessionItemType.Weapon => "Weapon", SessionItemType.Ammo => "Ammunition", SessionItemType.Armor => "Clothes", SessionItemType.Gold => "Money", SessionItemType.Food => "Potion or food",
            SessionItemType.Scroll => "Scroll", SessionItemType.Key => "Key", SessionItemType.KeyRing => "Key ring", SessionItemType.Written => "Paper", _ => "Thing",
        };
        var colour = told?.Colour switch { AreaMessageColour.Magick => "magickal", AreaMessageColour.Hexed => "hexed", _ => null };
        return string.Join(", ", new[] { kind, colour, Broken(view, item) ? "broken" : null, note.Length > 0 ? note : null }.OfType<string>());
    }

    // What the lines of the original's window say: a sentence to read, and the rest as rows of a word and its value. Of a thing whose script declines them only the weight, which the load counts too.
    private (string Says, IReadOnlyList<Fact> Facts) FactsOf(AreaInventoryView view, string item, AreaItemDescription? told, AreaItemFigures? beside)
    {
        var all = told ?? things.Describe(item, focused: false);
        var (facts, says) = (new List<Fact>(), new List<string>());
        var (lines, figures) = (told?.Lines ?? new AreaItemLines(), all?.Figures);
        // Both tell all their numbers, and both are weapons or neither is.
        var bare = figures is { Whole: true } && beside is { Whole: true } && figures.Rows.Any(row => row.Kind == AreaItemFigureKind.Speed) == beside.Rows.Any(row => row.Kind == AreaItemFigureKind.Speed);
        void Line(string line, bool bad = false)
        {
            if (line.Length == 0) return;
            if (line.IndexOf(": ", StringComparison.Ordinal) is > 0 and <= LongestWord and var at && line.Length - at <= LongestWord && !line.Contains('\n', StringComparison.Ordinal)) facts.Add(new(line[..at], line[(at + 2)..].Trim(), Bad: bad)); else says.Add(line.Trim());
        }
        if (figures is null) { Line(lines.Second); Line(lines.Speed); }
        else
        {
            // What only the worn one has is lost with it. A range is none of these: without one a weapon is for close quarters.
            var lost = bare ? beside!.Rows.Where(row => row.Kind is < AreaItemFigureKind.Speed and not AreaItemFigureKind.Range && figures.Rows.All(own => own.Kind != row.Kind)).Select(row => new AreaItemFigure(row.Kind, "0", 0)) : [];
            if (told is not null) foreach (var figure in figures.Rows.Where(row => row.Kind < AreaItemFigureKind.Speed).Concat(lost).OrderBy(row => row.Kind)) facts.Add(Of(figure));
            if (!figures.InSecondLine) Line(lines.Second);
            if (told is not null && figures.Rows.FirstOrDefault(row => row.Kind == AreaItemFigureKind.Speed) is { } speed) facts.Add(Of(speed));
        }
        Line(lines.Third);
        Line(lines.ThirdRight);
        if (figures?.Rows.FirstOrDefault(row => row.Kind == AreaItemFigureKind.Weight) is { } weight) facts.Add(Of(weight) with { Value = $"{weight.Value} {things.Texts.Line(AreaInventoryTexts.UnitLine)}" });
        else Line(all?.Lines?.Weight ?? string.Empty);
        if (lines.HitPoints.Length > 0) facts.Add(new("Condition", lines.HitPoints.Replace("/", " of ", StringComparison.Ordinal)));
        if (view.HeroRatings is { WeaponTooHeavy: true } ratings && view.Doll.Any(slot => slot.Slot == EquipmentSlot.Weapon && slot.Entity == item)) Line(things.Texts.MinimumStrength(ratings.WeaponMinimumStrength), bad: true);
        return (string.Join("\n", says), facts);

        Fact Of(AreaItemFigure figure)
        {
            var by = beside?.Rows.FirstOrDefault(row => row.Kind == figure.Kind) is { } worn ? figure.Amount - worn.Amount : bare && figure.Kind is < AreaItemFigureKind.Speed and not AreaItemFigureKind.Range ? figure.Amount : 0;
            return new(WordOf(figure.Kind), figure.Value, by == 0 ? string.Empty : (by > 0 ? "+" : "\u2212") + Math.Abs(by).ToString("0.#", CultureInfo.InvariantCulture), by > 0 != figure.Kind is AreaItemFigureKind.Weight or AreaItemFigureKind.Noise);
        }
    }

    private const int LongestWord = 28;

    private static string WordOf(AreaItemFigureKind kind) => kind switch
    {
        AreaItemFigureKind.Damage => "Damage", AreaItemFigureKind.FatigueDamage => "Fatigue damage", AreaItemFigureKind.ToHit => "To hit", AreaItemFigureKind.Range => "Range", AreaItemFigureKind.PoisonDamage => "Poison damage",
        AreaItemFigureKind.FireDamage => "Fire damage", AreaItemFigureKind.ElectricalDamage => "Electrical damage", AreaItemFigureKind.ArmourClass => "Armour", AreaItemFigureKind.DamageResistance => "Resists damage",
        AreaItemFigureKind.PoisonResistance => "Resists poison", AreaItemFigureKind.FireResistance => "Resists fire", AreaItemFigureKind.ElectricalResistance => "Resists electricity", AreaItemFigureKind.MagickResistance => "Resists magick",
        AreaItemFigureKind.Noise => "Noise", AreaItemFigureKind.UnarmedDamage => "Unarmed damage", AreaItemFigureKind.Speed => "Speed", _ => "Weight",
    };
}
