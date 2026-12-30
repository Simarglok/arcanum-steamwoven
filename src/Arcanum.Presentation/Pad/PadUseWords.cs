using System.Globalization;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.Presentation.Pad;

/// <summary>What the page of the bag tells the player of the use of a thing, of reading, of lockpicks and of a refused choice, from how the game says the use ended.</summary>
public static class PadUseWords
{
    /// <summary>A thing was to be used or read, and the bag is still open.</summary>
    /// <param name="name">What the thing is called, for a use that did not get as far as an answer.</param>
    public static string Of(AreaMoveAnswers answers, string name, bool read = false)
    {
        ArgumentNullException.ThrowIfNull(answers);
        var used = answers.Used ?? new(name, AreaUseEnd.NotUsed);
        // What a script printed says it better than that nothing came of it.
        if (answers.Printed.Count > 0 && used.End is AreaUseEnd.Nothing or AreaUseEnd.Reading) return string.Empty;
        return used.End switch
        {
            AreaUseEnd.Reading => $"You cannot read {used.Name}",
            AreaUseEnd.NotUsed => $"You cannot {(read ? "read" : "use")} {used.Name} here",
            _ => Told(used),
        };
    }

    /// <summary>The use closed the bag: the player reads it over the world. Empty when a cursor or a window shows how the use goes on.</summary>
    public static string Closed(AreaMoveAnswers answers)
    {
        ArgumentNullException.ThrowIfNull(answers);
        return answers.Used is not { } used || used.End == AreaUseEnd.Reading ? string.Empty : used.End == AreaUseEnd.Nothing && answers.Printed.Count > 0 ? string.Empty : Told(used);
    }

    /// <summary>A spell or a thing that waits for a thing of the bag was given one, and the bag is still open.</summary>
    /// <param name="waits">It still waits: the choice was refused.</param>
    /// <param name="fits">It takes such a thing.</param>
    public static string Chosen(AreaMoveAnswers answers, string name, bool waits, bool fits) =>
        !waits ? Closed(answers) : fits ? "You cannot do that now" : $"You cannot choose {name} for this";

    private static string Told(AreaUseAnswer used) => used.End switch
    {
        AreaUseEnd.NotUsed => $"You cannot use {used.Name} here",
        AreaUseEnd.NotYourTurn => "It is not your turn",
        AreaUseEnd.HeroDown => "You cannot do that now",
        AreaUseEnd.NoActionPoints => $"You have too few action points to use {used.Name}",
        AreaUseEnd.TooHard => $"You are not intelligent enough to use {used.Name}",
        AreaUseEnd.Nothing => $"You used {used.Name}, but nothing happened" + UsedUp(used),
        AreaUseEnd.Used => $"You used {used.Name}" + UsedUp(used),
        AreaUseEnd.SchematicLearned => used.Said ?? "You learned a new schematic",
        AreaUseEnd.SchematicKnown => used.Said ?? "You know this schematic already",
        AreaUseEnd.TrapSet => $"You set {used.Name}",
        AreaUseEnd.TrapUnfit => $"You cannot set {used.Name} there",
        AreaUseEnd.TrapThere => "There is a trap already",
        AreaUseEnd.Healing => used.Heal is { } heal ? Healed(used, heal) : string.Empty,
        _ => string.Empty,
    };

    private static string UsedUp(AreaUseAnswer used) => used.Spent ? ". It is used up" : string.Empty;

    private static string Healed(AreaUseAnswer used, SessionHealResult heal)
    {
        // The skill may heal more than there was to heal.
        var points = heal.Life is { } life ? life.Before.HitPointDamage - life.After.HitPointDamage : 0;
        var cured = heal.Life is { Changed: true } && heal.Heal is { Cure: true };
        var what = heal.Check is not { Success: true } ? $"You used {used.Name}, but it healed nothing"
            : points > 0 ? string.Create(CultureInfo.InvariantCulture, $"You healed {points} hit point{(points == 1 ? string.Empty : "s")}{(used.HealsAnother ? " of another" : string.Empty)}") + (cured ? " and an injury" : string.Empty)
            : cured ? "You healed an injury" : "There was nothing to heal";
        return what + (used.Spent ? $". {used.Name} is used up" : heal.UsesLeft is { } left ? string.Create(CultureInfo.InvariantCulture, $". {used.Name} can be used {left} more time{(left == 1 ? string.Empty : "s")}") : string.Empty)
            + (heal.FateUsed ? ". Your fate point is spent" : string.Empty);
    }
}
