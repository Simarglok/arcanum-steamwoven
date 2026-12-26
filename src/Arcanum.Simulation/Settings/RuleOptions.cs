using System.Collections.Immutable;

namespace Arcanum.Simulation.Settings;

/// <summary>
/// One number of the balance that the player may change. <paramref name="Name"/> is lasting: the settings file holds it, so it is never given another
/// meaning. <paramref name="Standard"/> plays as the game does without the option; <paramref name="Explanation"/> is the text the player reads.
/// </summary>
public sealed record RuleOption(string Name, int Standard, int Least, int Greatest, string Explanation)
{
    public bool Allows(long value) => value >= Least && value <= Greatest;
}

/// <summary>
/// The balance the player chose: a value for every row of <see cref="All"/>. A setting of the game, never of a save, that acts with the Steamwoven rules only
/// (docs/world/rule-modes.md). A new option is a row here and a function beside the formula it changes, marked with <see cref="AppliesRuleOptionAttribute"/>.
/// </summary>
public sealed class RuleOptions : IEquatable<RuleOptions>
{
    /// <summary>Scales what a fight gives, in percent.</summary>
    public static RuleOption KillExperience { get; } = new("kill-experience", 100, 0, 1000,
        "Experience from fights, in percent: both the share each hit earns and the award at the enemy's death.");

    /// <summary>Scales what a quest gives, in percent.</summary>
    public static RuleOption QuestExperience { get; } = new("quest-experience", 100, 0, 1000,
        "Experience from quests, in percent.");

    /// <summary>Scales what a merchant asks, in percent.</summary>
    public static RuleOption BuyPrice { get; } = new("buy-price", 100, 10, 1000,
        "The price merchants ask, in percent. It never falls below the item's worth + 1.");

    /// <summary>Every option, in the order the player sees them.</summary>
    public static IReadOnlyList<RuleOption> All { get; } = [KillExperience, QuestExperience, BuyPrice];

    /// <summary>Every option at its standard value: the game as it plays without options.</summary>
    public static RuleOptions Standard { get; } = new(ImmutableSortedDictionary.Create<string, int>(StringComparer.Ordinal));

    // Only the values that differ from the standard one, by name.
    private readonly ImmutableSortedDictionary<string, int> _changed;

    private RuleOptions(ImmutableSortedDictionary<string, int> changed) => _changed = changed;

    public bool IsStandard => _changed.IsEmpty;

    public int this[RuleOption option] => _changed.GetValueOrDefault(option.Name, option.Standard);

    /// <summary>These options with another value for one of them; a value outside its range throws.</summary>
    public RuleOptions With(RuleOption option, int value)
    {
        if (!option.Allows(value)) throw new ArgumentOutOfRangeException(nameof(value), value, option.Name);
        return new(value == option.Standard ? _changed.Remove(option.Name) : _changed.SetItem(option.Name, value));
    }

    /// <summary>The option of this exact name, or null.</summary>
    public static RuleOption? Find(string name) => All.FirstOrDefault(option => option.Name == name);

    /// <summary><paramref name="amount"/> scaled by an option that is a percentage, cut toward zero. 100 gives the amount itself.</summary>
    internal int Percent(RuleOption option, int amount) => (int)Math.Clamp((long)amount * this[option] / 100, int.MinValue, int.MaxValue);

    public bool Equals(RuleOptions? other) => other is not null && _changed.SequenceEqual(other._changed);
    public override bool Equals(object? obj) => Equals(obj as RuleOptions);
    public override int GetHashCode() => _changed.Aggregate(0, (hash, pair) => HashCode.Combine(hash, pair.Key, pair.Value));

    /// <summary>The changed options (<c>buy-price 150, kill-experience 200</c>), or <c>standard</c>.</summary>
    public override string ToString() => IsStandard ? "standard" : string.Join(", ", _changed.Select(pair => $"{pair.Key} {pair.Value}"));
}

/// <summary>
/// Marks the one function that applies an option. <paramref name="option"/> is the name of its property in <see cref="RuleOptions"/>, <paramref name="formula"/>
/// the formula of the same class that nothing else may call (a test of the code structure reads both).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class AppliesRuleOptionAttribute(string option, string? formula = null) : Attribute
{
    public string Option { get; } = option;
    public string? Formula { get; } = formula;
}
