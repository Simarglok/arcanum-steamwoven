using System.Globalization;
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
}

/// <summary>The details of the thing in focus, the same on every page with things: its name, kind, picture and lines beside those of what is worn where it would go, and what the hero carries.</summary>
public sealed class PadThingPanel(IPadThingsPort things)
{
    internal const double Small = 22;
    private const double Side = 24, Text = 24, Top = 12;

    /// <param name="slots">The places on the body the thing can be worn on.</param>
    /// <param name="panel">The part of the page they stand in; its plate is the page's.</param>
    /// <param name="picture">The height of the picture; 0 where the page has no room for one.</param>
    public IEnumerable<PadElement> Details(AreaInventoryView view, string item, IReadOnlyList<EquipmentSlot> slots, PadBox panel, double picture)
    {
        ArgumentNullException.ThrowIfNull(view);
        var (x, width) = (panel.X + Side, panel.Width - 2 * Side);
        var told = things.Describe(item, focused: true);
        yield return new("name", PadElementKind.Title, new(x, panel.Y + Top, width, 92), NameOf(view, item), 34) { Ink = InkOf(told) };
        yield return new("kind", PadElementKind.Label, new(x, panel.Y + 104, width, 32), KindOf(view, item, told), Text);
        if (picture > 0) yield return new("picture", PadElementKind.Thing, new(x, panel.Y + 144, width, picture)) { Picture = item, TakesFocus = false };
        var beside = slots.Select(slot => view.Doll.FirstOrDefault(worn => worn.Slot == slot)?.Entity).OfType<string>().ToArray();
        var (top, bottom) = (panel.Y + 144 + (picture > 0 ? picture + Top : 0), panel.Bottom - Top);
        if (beside.Length == 0) { yield return new("lines", PadElementKind.Reading, new(x, top, width, bottom - top), LinesOf(view, item, told), Text); yield break; }
        const double gap = 20;
        var column = (width - gap) / 2;
        // The lines of both begin in one row, so that like stands beside like.
        const double under = 68;
        yield return new("this", PadElementKind.Label, new(x, top, column, 62), "This one", Text) { Marked = true };
        yield return new("lines", PadElementKind.Reading, new(x, top + under, column, bottom - top - under), LinesOf(view, item, told), Text);
        var height = (bottom - top) / beside.Length;
        for (var i = 0; i < beside.Length; i++)
        {
            var worn = things.Describe(beside[i], focused: false);
            yield return new($"worn name {i}", PadElementKind.Label, new(x + column + gap, top + i * height, column, 62), "Worn: " + NameOf(view, beside[i]), Text) { Marked = true };
            yield return new($"worn lines {i}", PadElementKind.Reading, new(x + column + gap, top + i * height + under, column, height - under - 6), LinesOf(view, beside[i], worn), Text);
        }
    }

    public string NameOf(AreaInventoryView view, string item)
    {
        ArgumentNullException.ThrowIfNull(view);
        return things.Describe(item, focused: false)?.Name ?? view.Grid.FirstOrDefault(thing => thing.Entity == item)?.Name ?? view.LootGrid.FirstOrDefault(thing => thing.Entity == item)?.Name
            ?? view.Doll.Concat(view.BodyDoll).FirstOrDefault(slot => slot.Entity == item)?.Name ?? string.Empty;
    }

    /// <summary>Gold and ammunition, load and speed and, on demand, the two ratings, as the original's window has them.</summary>
    public IEnumerable<string> Carried(AreaInventoryView view, bool ratings)
    {
        ArgumentNullException.ThrowIfNull(view);
        int Ammo(int type) => type < view.Ammo.Count ? view.Ammo[type] : 0;
        string[] rows =
        [
            string.Create(CultureInfo.InvariantCulture, $"Gold {view.Gold}, arrows {Ammo(0)}, bullets {Ammo(1)}"), string.Create(CultureInfo.InvariantCulture, $"Charges {Ammo(2)}, fuel {Ammo(3)}"),
            .. things.Texts.Lines(view.Carry, view.Speed), ratings && view.HeroRatings is { } both ? string.Create(CultureInfo.InvariantCulture, $"Damage {both.Damage}, armour {both.Armour}") : string.Empty,
            .. view.Unplaced.Count > 0 ? ["No room in the bag: " + string.Join(", ", view.Unplaced)] : Array.Empty<string>(),
        ];
        return rows.Where(row => row.Length > 0);
    }

    internal static bool Broken(AreaInventoryView view, string item) => view.Grid.Any(thing => thing.Entity == item && thing.Broken) || view.LootGrid.Any(thing => thing.Entity == item && thing.Broken);

    // The colour the game gives the name; a word below it tells the same.
    private static PadColour? InkOf(AreaItemDescription? told) => told?.Colour switch { AreaMessageColour.Magick => PadPicture.Blue, AreaMessageColour.Hexed => PadPicture.Red, _ => null };

    private string KindOf(AreaInventoryView view, string item, AreaItemDescription? told)
    {
        var kind = (item == SessionHeroGrid.GoldEntity ? SessionItemType.Gold : things.TypeOf(item)) switch
        {
            SessionItemType.Weapon => "Weapon", SessionItemType.Ammo => "Ammunition", SessionItemType.Armor => "Clothes", SessionItemType.Gold => "Money", SessionItemType.Food => "Potion or food",
            SessionItemType.Scroll => "Scroll", SessionItemType.Key => "Key", SessionItemType.KeyRing => "Key ring", SessionItemType.Written => "Paper", _ => "Thing",
        };
        var colour = told?.Colour switch { AreaMessageColour.Magick => "magickal", AreaMessageColour.Hexed => "hexed", _ => null };
        return string.Join(", ", new[] { kind, colour, Broken(view, item) ? "broken" : null }.OfType<string>());
    }

    // The game's own lines of a thing, each once and none that is empty; of a thing whose script declines them the weight alone, which the load counts too.
    private string LinesOf(AreaInventoryView view, string item, AreaItemDescription? told)
    {
        var lines = told?.Lines ?? new AreaItemLines(Weight: things.Describe(item, focused: false)?.Lines?.Weight ?? string.Empty);
        var heavy = view.HeroRatings is { WeaponTooHeavy: true } ratings && view.Doll.Any(slot => slot.Slot == EquipmentSlot.Weapon && slot.Entity == item) ? things.Texts.MinimumStrength(ratings.WeaponMinimumStrength) : string.Empty;
        return string.Join("\n", new[] { lines.Second, lines.Speed, lines.Third, lines.ThirdRight, lines.Weight, lines.HitPoints.Length > 0 ? "Condition: " + lines.HitPoints : string.Empty, heavy }.Where(line => line.Length > 0));
    }
}
