using System.Globalization;
using Arcanum.Data.Characters;
using Arcanum.Session;
using Arcanum.Simulation.Combat;

namespace Arcanum.Presentation;

/// <summary>The words of what a spell changes beside harm and healing: a line for each value; two resistances it moves by the same number share one.</summary>
internal static class SpellEffectText
{
    // In the order of the effect tables' keywords (EffectRules).
    private static readonly string[] Stats =
    [
        "Strength", "Dexterity", "Constitution", "Beauty", "Intelligence", "Perception", "Willpower", "Charisma", "Carry weight", "Damage bonus", "Armor class", "Speed", "Heal rate", "Poison recovery",
        "Reaction", "Followers", "Aptitude for magick", "Level", "Unspent experience", "Alignment", "Fate points", "Unspent points", "Magick points", "Tech points", "Poison", "Age", "Gender", "Race",
    ];
    private static readonly string[] Skills = ["Bow", "Dodge", "Melee", "Throwing", "Backstab", "Pick pocket", "Prowling", "Spot trap", "Gambling", "Haggle", "Heal", "Persuasion"];
    private static readonly string[] TechSkills = ["Repair", "Firearms", "Pick locks", "Disarm traps"];
    private static readonly string[] Resistances = ["damage", "fire", "electricity", "poison", "magick"];
    private static readonly string[] Disciplines = ["Anatomical", "Chemistry", "Electric", "Explosives", "Gun smithy", "Mechanical", "Smithy", "Therapeutics"];
    private static readonly string[] Specials =
        ["Hit points", "Fatigue", "Reaction", "Critical hit chance", "Critical hit effect", "Critical failure chance", "Critical failure effect", "Bad reaction", "Good reaction", "Experience gain"];

    public static IEnumerable<(string Name, string Value)> Lines(SpellAmountForecast forecast)
    {
        foreach (var same in forecast.Effects.GroupBy(part => part.Kind == EffectAttributeKind.Resistance ? part with { Attribute = 0 } : part))
            // Three names and a number are wider than the panel.
            foreach (var pair in same.Chunk(2))
                yield return (same.Key.Kind == EffectAttributeKind.Resistance ? "Resists " + string.Join(", ", pair.Select(part => Resistances[part.Attribute])) : Name(same.Key), Value(same.Key));
        if (forecast.Unarmed is { } blow)
            yield return (blow.Type switch { DamageType.Fire => "Unarmed fire damage", DamageType.Fatigue => "Unarmed fatigue damage", _ => "Unarmed damage" }, Signed(blow.Points));
        if (forecast.OthersSpeed != 0) yield return ("Speed of all others", Signed(forecast.OthersSpeed));
    }

    private static string Name(SpellEffectPart part) => (part.Kind switch
    {
        EffectAttributeKind.Stat => Stats,
        EffectAttributeKind.BasicSkill => Skills,
        EffectAttributeKind.TechSkill => TechSkills,
        EffectAttributeKind.TechDiscipline => Disciplines,
        _ => Specials,
    })[part.Attribute];

    private static string Value(SpellEffectPart part) => part.Operator switch
    {
        EffectChangeOperator.Minimum => string.Create(CultureInfo.InvariantCulture, $"at least {part.Now}"),
        EffectChangeOperator.Maximum => string.Create(CultureInfo.InvariantCulture, $"no more than {part.Now}"),
        EffectChangeOperator.Percent => Reaching(Signed(part.Now) + " %", Signed(part.Most) + " %"),
        _ => Reaching(Signed(part.Now), Signed(part.Most)),
    };

    /// <summary>A number of now with the most it can become, which is left out when it is that already.</summary>
    public static string Reaching(string now, string most) => now == most ? now : $"{now} (max {most})";

    private static string Signed(int points) => points.ToString("+0;-0;0", CultureInfo.InvariantCulture);
}
