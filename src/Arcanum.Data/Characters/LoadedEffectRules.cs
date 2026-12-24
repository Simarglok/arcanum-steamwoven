using System.Collections.Immutable;
using Arcanum.Data.Messages;

namespace Arcanum.Data.Characters;

/// <summary>
/// ARC-DEV-5576: the effect rules of one loaded pair of effect tables, each number read once, when the tables are loaded
/// (<see cref="EffectRules.ReadLoaded"/>), and handed out from then on. A number without a rule (past the tables, a missing module
/// entry, an entry that does not parse) is kept as null like any other. Immutable, so any thread may ask; the rules live as long as
/// the object that loaded them, and another module or content stack makes its own.
/// </summary>
public sealed class LoadedEffectRules
{
    private readonly ImmutableArray<EffectRule?> _rules;

    public LoadedEffectRules(MesFile effects, MesFile? module) : this(Reader(effects, module)) { }

    /// <summary>For the test that counts the readings.</summary>
    internal LoadedEffectRules(Func<int, EffectRule?> read) =>
        _rules = [.. Enumerable.Range(0, EffectRules.LastNumber + 1).Select(read)];

    /// <summary>The rule of <paramref name="number"/>, as <see cref="EffectRules.ReadLoaded"/> gives it.</summary>
    public EffectRule? Find(int number) => (uint)number < (uint)_rules.Length ? _rules[number] : null;

    private static Func<int, EffectRule?> Reader(MesFile effects, MesFile? module)
    {
        ArgumentNullException.ThrowIfNull(effects);
        return number => EffectRules.ReadLoaded(effects, module, number);
    }
}
