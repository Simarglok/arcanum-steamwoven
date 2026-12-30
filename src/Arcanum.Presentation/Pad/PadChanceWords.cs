using System.Globalization;
using Arcanum.Simulation.Skills;

namespace Arcanum.Presentation.Pad;

/// <summary>The chance of an attempt in words, the same on every page (docs/ui/console-interface/game-plan.md, "Chances").</summary>
public static class PadChanceWords
{
    public static string Of(ActionChance chance)
    {
        ArgumentNullException.ThrowIfNull(chance);
        return chance.Word switch
        {
            ActionChanceWord.Percent => string.Create(CultureInfo.InvariantCulture, $"{chance.Percent} %"), ActionChanceWord.Sure => "sure", ActionChanceWord.SureWithFate => "sure, it takes the fate point",
            ActionChanceWord.TooHard => "too hard", ActionChanceWord.Always => "always", _ => "never",
        };
    }
}
