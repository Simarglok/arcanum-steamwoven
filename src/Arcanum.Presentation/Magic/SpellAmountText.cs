using System.Globalization;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;

namespace Arcanum.Presentation;

/// <summary>
/// The words of what a spell does and takes (<see cref="SessionSpellCaster.ForecastAmounts"/>), the same wherever they are shown: each line has a name and a value. A number that follows the caster's aptitude stands with the most it can
/// become; what the target takes off it, and whom it reaches, is not told.
/// </summary>
public static class SpellAmountText
{
    /// <summary>What it does: harm and healing first, then its effects and whom it brings; none without a forecast.</summary>
    /// <param name="creature">The name of a creature by the number of its prototype file; one without a name is not told.</param>
    public static IReadOnlyList<(string Name, string Value)> Lines(SpellAmountForecast? forecast, Func<int, string?> creature)
    {
        ArgumentNullException.ThrowIfNull(creature);
        if (forecast is null) return [];
        var lines = new List<(string Name, string Value)>();
        var each = forecast.UpkeepPeriod switch { > 1 => $"each {forecast.UpkeepPeriod.ToString(CultureInfo.InvariantCulture)} s", 1 => "each second", _ => "while it lasts" };
        foreach (var kind in forecast.Parts.GroupBy(part => (part.Heals, part.DamageType, part.Whole)))
        {
            var name = Name(kind.First());
            var (cast, upkeep, end) = (Amount(kind, SpellAmountTime.AtOnce), Amount(kind, SpellAmountTime.Upkeep), Amount(kind, SpellAmountTime.End));
            if (cast is not null && cast == upkeep) lines.Add((name, $"{cast}, also {each}"));
            else
            {
                if (cast is not null) lines.Add((name, cast));
                if (upkeep is not null) lines.Add(cast is null ? (name, $"{upkeep}, {each}") : ($"{name}, {each}", upkeep));
            }
            if (end is not null) lines.Add(kind.Key is (false, not (int)DamageType.Fatigue, SpellAmountWhole.All) ? ("At its end", "the target dies") : ($"{name}, at its end", end));
        }
        var numbers = forecast.Parts.Where(part => part is { Heals: false, Whole: SpellAmountWhole.None }).ToArray();
        // The difficulty changes only the hit points the hero's harm takes (DH6), not poison or fatigue.
        if (numbers.Any(part => part.DamageType is not ((int)DamageType.Poison or (int)DamageType.Fatigue)))
            switch (forecast.Difficulty)
            {
                case GameDifficulty.Easy: lines.Add(("The easy game adds", "a half")); break;
                case GameDifficulty.Hard: lines.Add(("The hard game takes off", "a quarter")); break;
            }
        lines.AddRange(SpellEffectText.Lines(forecast));
        if (forecast.Summons is { } summons && creature(summons.Now) is { } now)
        {
            lines.Add(("Brings", now));
            if (summons.Most != summons.Now && creature(summons.Most) is { } best) lines.Add(("At best", best));
        }
        return lines;
    }

    /// <summary>What it takes: the cost of the cast, of each upkeep, and how long it lasts without one.</summary>
    public static IReadOnlyList<(string Name, string Value)> PriceLines(SpellAmountForecast forecast)
    {
        ArgumentNullException.ThrowIfNull(forecast);
        var lines = new List<(string Name, string Value)>();
        var price = forecast.Price;
        if (price.Cast > 0) lines.Add(("Cost", price.Charges ? "1 charge" : $"{Number(price.Cast)} fatigue"));
        if (price.Upkeep > 0) lines.Add(Upkeep(price.Charges ? "1 charge" : Number(price.Upkeep), forecast.UpkeepPeriod));
        if (forecast.Lasts > 0) lines.Add(("Lasts", forecast.Lasts == 1 ? "1 second" : $"{Number(forecast.Lasts)} seconds"));
        return lines;
    }

    /// <summary>The line of what each upkeep takes.</summary>
    public static (string Name, string Value) Upkeep(string cost, int? period) => ("While kept up", period == 1 ? $"{cost} each second" : $"{cost} in {period} seconds");

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Name(SpellAmountPart part) => part switch
    {
        { Whole: SpellAmountWhole.Raises } => "Brings back",
        { Whole: SpellAmountWhole.Reanimates } => "Raises",
        { Heals: true, DamageType: (int)DamageType.Poison } => "Cures poison",
        { Heals: true, DamageType: (int)DamageType.Fatigue } => "Restores fatigue",
        { Heals: true } => "Heals",
        { Whole: SpellAmountWhole.All, DamageType: not ((int)DamageType.Poison or (int)DamageType.Fatigue) } => "Effect",
        { DamageType: (int)DamageType.Poison } => "Poison",
        { DamageType: (int)DamageType.Electrical } => "Electrical damage",
        { DamageType: (int)DamageType.Fire } => "Fire damage",
        { DamageType: (int)DamageType.Fatigue } => "Fatigue damage",
        { DamageType: 5 } => "Acid damage",
        _ => "Damage",
    };

    // The amounts of one kind that strike together are one amount to the player.
    private static string? Amount(IEnumerable<SpellAmountPart> kind, SpellAmountTime time)
    {
        var parts = kind.Where(part => part.Time == time).ToArray();
        if (parts.Length == 0) return null;
        var first = parts[0];
        if (first.Whole != SpellAmountWhole.None)
            return first.Whole != SpellAmountWhole.All ? "the dead" : (first.Heals, first.DamageType) switch
            {
                (true, (int)DamageType.Poison) => "all of it",
                (true, (int)DamageType.Fatigue) => "all of it",
                (true, _) => "all hit points",
                (_, (int)DamageType.Poison) => "deadly",
                (_, (int)DamageType.Fatigue) => "knocks out",
                _ => "kills the target",
            };
        var now = Range(parts.Sum(part => part.Least), parts.Sum(part => part.Most));
        // Beside a roll's range the most stands only when the aptitude moves it.
        return parts.Sum(part => part.Most) >= parts.Sum(part => part.RangeMost) ? now : SpellEffectText.Reaching(now, Number(parts.Sum(part => part.RangeMost)));
    }

    private static string Range(int least, int most) => least == most ? least.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{least} to {most}");
}
