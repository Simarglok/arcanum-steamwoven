using System.Globalization;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;

namespace Arcanum.Presentation;

/// <summary>
/// The words of a spell's amounts (<see cref="SessionSpellCaster.ForecastAmounts"/>), the same wherever they are shown: each line has a name and a value, and a line without a value is a sentence.
/// </summary>
public static class SpellAmountText
{
    /// <summary>What comes off the amounts told when they strike.</summary>
    public const string Resistance = "Less the target's resistance";

    /// <summary>The lines of a forecast; none without one.</summary>
    public static IReadOnlyList<(string Name, string Value)> Lines(SpellAmountForecast? forecast)
    {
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
        switch (forecast.Parts.Max(part => part.Reach))
        {
            case SpellAmountReach.Area: lines.Add(("Falls on", "all in the area")); break;
            case SpellAmountReach.AreaSparingParty: lines.Add(("Falls on", "all in the area but your party")); break;
            case SpellAmountReach.Party: lines.Add(("Falls on", "your whole party")); break;
        }
        var numbers = forecast.Parts.Where(part => part is { Heals: false, Whole: SpellAmountWhole.None }).ToArray();
        // The difficulty changes only the hit points the hero's harm takes (DH6), not poison or fatigue.
        if (numbers.Any(part => part.DamageType is not ((int)DamageType.Poison or (int)DamageType.Fatigue)))
            switch (forecast.Difficulty)
            {
                case GameDifficulty.Easy: lines.Add(("The easy game adds", "a half")); break;
                case GameDifficulty.Hard: lines.Add(("The hard game takes off", "a quarter")); break;
            }
        if (numbers.Length > 0) lines.Add((Resistance, string.Empty));
        return lines;
    }

    private static string Name(SpellAmountPart part) => part switch
    {
        { Whole: SpellAmountWhole.Raises } => "Brings back",
        { Whole: SpellAmountWhole.Reanimates } => "Raises",
        { Heals: true, DamageType: (int)DamageType.Poison } => "Cures poison",
        { Heals: true, DamageType: (int)DamageType.Fatigue } => "Restores fatigue",
        { Heals: true } => "Heals",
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
                _ => "kills outright",
            };
        var now = Range(parts.Sum(part => part.Least), parts.Sum(part => part.Most));
        var whole = Range(parts.Sum(part => part.RangeLeast), parts.Sum(part => part.RangeMost));
        return now == whole ? now : $"{now} of {whole}";
    }

    private static string Range(int least, int most) => least == most ? least.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{least} to {most}");
}
