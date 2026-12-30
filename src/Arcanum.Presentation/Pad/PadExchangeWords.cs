using System.Globalization;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of the bag and the exchange screen tell the player of an act: read from what the window showed before it, what it shows after it and what the game answered, so it says what happened and not what was asked for.</summary>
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
        if (units <= 0) return Whole(name, gold) + (given ? " stays with you" : " stays there");
        var what = Part(name, units, gold);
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

    /// <summary>A thing of the bag was to be worn.</summary>
    /// <param name="oldName">What the thing was called that was worn there; empty when none was.</param>
    public static string Dressed(AreaInventoryView before, AreaInventoryView after, AreaMoveAnswers answers, string item, string name, EquipmentSlot slot, string oldName)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(answers);
        var old = before.Doll.FirstOrDefault(place => place.Slot == slot)?.Entity;
        if (after.Doll.Any(place => place.Slot == slot && place.Entity == item))
            return $"You now wear {name}" + (old is null || old == item ? string.Empty : Units(after, old, mine: true) > 0 ? $". {oldName} is back in your bag" : $". {oldName} is no longer with you");
        if (Units(after, item, mine: true) == 0) return $"{name} is no longer with you";
        if (answers.Placed is not { } answer) return $"You cannot wear {name}";
        // The bag is asked about the thing that would come off, not about the one to wear.
        if (old is not null && after.Doll.Any(place => place.Entity == old) && (answer.RolledBack || answer.Failure == GameSessionFailure.InsertRefused)) return $"{oldName} stays on{Why(answer.Failure, answer.Refusal, answer.Verdict)}";
        if (old is not null && answer.Refusal == EquipmentRefusal.NotDroppable) return $"You cannot wear {name}: it or {oldName} cannot be moved";
        return answer.Disposition == GameSessionDisposition.Rejected ? $"You cannot wear {name}{Why(answer.Failure, answer.Refusal, answer.Verdict)}" : $"{name} is in your bag";
    }

    /// <summary>A worn thing was to come off.</summary>
    public static string TookOff(AreaInventoryView after, AreaMoveAnswers answers, string item, string name)
    {
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(answers);
        if (after.Doll.Any(place => place.Entity == item)) return $"{name} stays on{Why(answers.Placed)}";
        return Units(after, item, mine: true) > 0 ? $"You took off {name}" : $"{name} is no longer with you";
    }

    /// <summary>A thing in hand was laid down in the bag, or put back.</summary>
    public static string Shifted(AreaInventoryView before, AreaInventoryView after, AreaMoveAnswers answers, string item, string name)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(answers);
        var gold = item == SessionHeroGrid.GoldEntity;
        if (after.Grid.FirstOrDefault(thing => thing.Entity == item) is not { } now) return $"{Whole(name, gold)} is no longer in your bag";
        return before.Grid.FirstOrDefault(thing => thing.Entity == item)?.Slot != now.Slot ? $"You moved {(gold ? "the gold" : name)}" : $"{Whole(name, gold)} stays where it was{Why(answers.Placed)}";
    }

    /// <summary>One thing or a part of a pile was to go to the ground.</summary>
    public static string Dropped(AreaInventoryView before, AreaInventoryView after, AreaMoveAnswers answers, string item, string name)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(answers);
        var gold = item == SessionHeroGrid.GoldEntity;
        var units = Units(before, item, mine: true) - Units(after, item, mine: true);
        return units > 0 ? $"You dropped {Part(name, units, gold)}"
            : Whole(name, gold) + " stays with you" + (answers.Moved is not { } answer ? string.Empty : answer.Failure == GameSessionFailure.ItemNotDroppable ? ": it cannot be dropped" : Why(answer.Failure, EquipmentRefusal.None, answer.Verdict));
    }

    /// <summary>The hero was to repair a thing with the skill.</summary>
    public static string Repaired(AreaMoveAnswers answers, string name)
    {
        ArgumentNullException.ThrowIfNull(answers);
        if (answers.Repaired is not { Disposition: not GameSessionDisposition.Rejected } answer) return $"You cannot repair {name}";
        var fate = answer.FateUsed ? ". Your fate point is spent" : string.Empty;
        var broken = answer.Condition is { Broken: true };
        if (answer.Repair == ItemRepairStatus.NothingToRepair) return (broken ? $"{name} is broken: only a master of repair can mend it" : $"You found nothing to repair on {name}") + fate;
        // A repair that mends nothing still wears the thing down, and one by less than a master leaves a broken thing broken.
        return (answer.Amount <= 0 ? $"Your repair mended nothing on {name}" : answer.Condition is { Damage: > 0 } ? $"You repaired a part of the damage to {name}" : $"You repaired {name}")
            + (broken ? ", but it is still broken: that takes a master of repair" : string.Empty) + fate;
    }

    /// <summary>The bag was to be put in order.</summary>
    public static string Arranged(AreaMoveAnswers answers)
    {
        ArgumentNullException.ThrowIfNull(answers);
        return answers.Arranged is not { Disposition: not GameSessionDisposition.Rejected } arranged ? "Your bag could not be put in order" : arranged.NoRoom ? "There is no room to put your bag in order"
            : arranged.Moved == 0 ? "Your bag is in order already" : "Your bag is in order";
    }

    /// <summary>The words with what the scripts of the things printed behind them.</summary>
    public static string WithPrinted(string words, AreaMoveAnswers answers)
    {
        ArgumentNullException.ThrowIfNull(answers);
        // The game posts some of the printed lines itself.
        string[] more = [.. answers.Printed.Where(line => line != words.Trim())];
        return more.Length == 0 ? words : words.Length == 0 ? string.Join(" ", more) : $"{words}{(words[^1] is '.' or '!' or '?' ? string.Empty : ".")} {string.Join(" ", more)}";
    }

    private static string Whole(string name, bool gold) => gold ? "The gold" : name;

    private static string Part(string name, int units, bool gold) => gold ? string.Create(CultureInfo.InvariantCulture, $"{units} gold") : units > 1 ? string.Create(CultureInfo.InvariantCulture, $"{name} ({units})") : name;

    private static string Why(EquipmentMutationResult? answer) => answer is { } given ? Why(given.Failure, given.Refusal, given.Verdict) : string.Empty;

    // The reason of a refusal behind a colon; empty for one that says nothing to a player.
    private static string Why(GameSessionFailure failure, EquipmentRefusal refusal, SessionInsertVerdict? verdict)
    {
        var why = refusal switch
        {
            EquipmentRefusal.WieldMagicItems => "your allergy to magick forbids it",
            EquipmentRefusal.Broken => "it is broken",
            EquipmentRefusal.WrongType => "it does not go there",
            EquipmentRefusal.NoFreeHand => "a two-handed weapon and a shield do not go together",
            EquipmentRefusal.Crippled => "your arm is crippled",
            EquipmentRefusal.WrongSize => "it is not your size",
            EquipmentRefusal.WrongGender => "it is not made for you",
            EquipmentRefusal.NotDroppable => "it cannot be moved",
            _ => verdict switch
            {
                SessionInsertVerdict.TooHeavy => "you cannot carry more",
                SessionInsertVerdict.NoRoom => "there is no room in your bag",
                SessionInsertVerdict.TechnologyRefused => "you want no technological things in your bag",
                _ => failure == GameSessionFailure.GridCellsTaken ? "there is no room for it there" : null,
            },
        };
        return why is null ? string.Empty : ": " + why;
    }

    // How much of the thing a side has.
    private static int Units(AreaInventoryView view, string item, bool mine) => mine && item == SessionHeroGrid.GoldEntity ? view.Gold
        : (mine ? view.Pc : view.Loot).FirstOrDefault(line => line.Entity == item) is { } line ? Math.Max(1, line.Units) : 0;
}
