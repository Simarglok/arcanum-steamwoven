using System.Globalization;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the exchange screen tells the player of an act: read from what the window showed before it and shows after it, so it says what happened and not what was asked for.</summary>
public static class PadExchangeWords
{
    public const string Arranged = "Your bag is in order";

    /// <summary>One thing or a part of a pile went to the other side, or stayed.</summary>
    /// <param name="receiver">The companion who gets it; null where the other side is a container or a body.</param>
    public static string Moved(AreaInventoryView before, AreaInventoryView after, string item, string name, bool given, string? receiver)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        var kind = item == SessionHeroGrid.GoldEntity ? SessionItemType.Gold : (given ? before.Pc : before.Loot).FirstOrDefault(line => line.Entity == item)?.StackKind?.Type;
        var units = Units(before, item, given) - Units(after, item, given);
        if (units <= 0) return given ? $"{Capital(Named(name, kind))} stays with you" : $"{Capital(Named(name, kind))} stays there";
        var what = kind == SessionItemType.Gold ? string.Create(CultureInfo.InvariantCulture, $"{units} gold") : units > 1 ? string.Create(CultureInfo.InvariantCulture, $"{name} ({units})") : name;
        // A new pile the other side has no place for lies on the ground.
        if (kind is not null && Pile(after, before, item, !given) - Pile(before, before, item, !given) < units)
            return given ? $"{what} went to the ground: {receiver ?? "it"} cannot take more" : $"{what} went to the ground: you cannot take more";
        return !given ? $"You took {what}" : receiver is null ? $"You put {what} in" : $"You gave {what} to {receiver}";
    }

    /// <summary>Their thing was to be worn at once.</summary>
    public static string Worn(AreaInventoryView after, string item, string name)
    {
        ArgumentNullException.ThrowIfNull(after);
        return after.Doll.Any(slot => slot.Entity == item) ? $"You now wear {name}" : after.Loot.Any(line => line.Entity == item) ? $"{name} stays there: you cannot wear it" : $"You took {name}, but did not put it on";
    }

    private static string Named(string name, SessionItemType? kind) => kind == SessionItemType.Gold ? "the gold" : name;

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    // How much of the thing its own side has.
    private static int Units(AreaInventoryView view, string item, bool mine) => mine && item == SessionHeroGrid.GoldEntity ? view.Gold
        : (mine ? view.Pc : view.Loot).FirstOrDefault(line => line.Entity == item) is { } line ? Math.Max(1, line.Units) : 0;

    // How much of the same pile a side has, under whatever name it lies there.
    private static int Pile(AreaInventoryView view, AreaInventoryView asked, string item, bool mine)
    {
        var kind = item == SessionHeroGrid.GoldEntity ? null : asked.Pc.Concat(asked.Loot).First(line => line.Entity == item).StackKind;
        if (kind is null or { Type: SessionItemType.Gold })
            return mine ? view.Gold : view.Loot.Where(line => line.StackKind is { Type: SessionItemType.Gold }).Sum(line => line.Units);
        return (mine ? view.Pc : view.Loot).Where(line => line.StackKind is { } other && other.Type == kind.Value.Type && other.Prototype == kind.Value.Prototype).Sum(line => line.Units);
    }
}
