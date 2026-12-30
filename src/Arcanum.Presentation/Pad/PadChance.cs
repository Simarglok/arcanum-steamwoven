using System.Globalization;
using Arcanum.Session;
using Arcanum.Simulation.Skills;

namespace Arcanum.Presentation.Pad;

/// <summary>The words of a chance that <see cref="ActionChances"/> answers, the same on every page of the pad.</summary>
public static class PadChance
{
    /// <summary>The percentage or its word; empty when there is nothing to tell, as under the Original rules, or when the attempt cannot be made.</summary>
    public static string Text(SessionActionChance? answer) => answer?.Chance is { } chance ? Of(chance) : string.Empty;

    /// <summary>The percentage or its word.</summary>
    public static string Of(ActionChance chance) => chance.Word switch
    {
        ActionChanceWord.Percent => string.Create(CultureInfo.InvariantCulture, $"{chance.Percent}%"),
        ActionChanceWord.Sure => "sure",
        ActionChanceWord.TooHard => "too hard",
        ActionChanceWord.Always => "always",
        ActionChanceWord.Never => "never",
        ActionChanceWord.SureWithFate => "sure, takes the fate point",
        _ => throw new ArgumentOutOfRangeException(nameof(chance)),
    };
}
