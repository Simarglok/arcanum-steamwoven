using System.Globalization;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the exchange screen tells the player of an act: read from what the window showed before it, what it shows after it and what the game answered, so it says what happened and not what was asked for.</summary>
public static class PadExchangeWords
{
    /// <summary>One thing or a part of a pile went to the other side, or stayed.</summary>
    /// <param name="type">What the thing is; null when that does not read.</param>
    /// <param name="receiver">The companion who gets it; null where the other side is a container or a body.</param>
    public static string Moved(AreaInventoryView before, AreaInventoryView after, AreaMoveAnswers answers, string item, string name, SessionItemType? type, bool given, string? receiver)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(answers);
        var gold = type == SessionItemType.Gold || item == SessionHeroGrid.GoldEntity;
        var units = Units(before, item, given) - Units(after, item, given);
        if (units <= 0) return (gold ? "The gold" : name) + (given ? " stays with you" : " stays there");
        var what = gold ? string.Create(CultureInfo.InvariantCulture, $"{units} gold") : units > 1 ? string.Create(CultureInfo.InvariantCulture, $"{name} ({units})") : name;
        if (answers.OnTile) return $"{what} went to the ground: {(given ? receiver ?? "it" : "you")} cannot take more";
        // Piles and keys may join what is there; any other thing that did not arrive was taken away by its script.
        if (!gold && type is not (SessionItemType.Ammo or SessionItemType.Key) && Units(after, item, !given) == 0) return name + (given ? " is no longer with you" : " is no longer there");
        return !given ? $"You took {what}" : receiver is null ? $"You put {what} in" : $"You gave {what} to {receiver}";
    }

    /// <summary>Their thing was to be worn at once.</summary>
    public static string Worn(AreaInventoryView after, AreaMoveAnswers answers, string item, string name)
    {
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(answers);
        if (after.Doll.Any(slot => slot.Entity == item)) return $"You now wear {name}";
        if (Units(after, item, mine: false) > 0) return answers.Refused ? $"{name} stays there" : $"{name} stays there: you cannot wear it";
        return Units(after, item, mine: true) > 0 ? $"You took {name}, but did not put it on" : $"{name} is no longer there";
    }

    public static string Arranged(AreaMoveAnswers answers)
    {
        ArgumentNullException.ThrowIfNull(answers);
        return answers.NotArranged ? "Your bag could not be put in order" : "Your bag is in order";
    }

    /// <summary>The words with what the scripts of the things printed behind them.</summary>
    public static string WithPrinted(string words, AreaMoveAnswers answers)
    {
        ArgumentNullException.ThrowIfNull(answers);
        return answers.Printed.Count == 0 ? words : $"{words}. {string.Join(" ", answers.Printed)}";
    }

    // How much of the thing a side has.
    private static int Units(AreaInventoryView view, string item, bool mine) => mine && item == SessionHeroGrid.GoldEntity ? view.Gold
        : (mine ? view.Pc : view.Loot).FirstOrDefault(line => line.Entity == item) is { } line ? Math.Max(1, line.Units) : 0;
}
