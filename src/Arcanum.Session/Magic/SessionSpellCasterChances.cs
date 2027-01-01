using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

/// <summary>How a cast of the hero would end before its run starts: <see cref="SpellCastAttemptOutcome.Started"/>, or what refuses it, with the check's own reason when that is the invocation check.</summary>
public readonly record struct SpellCastForecast(SpellCastAttemptOutcome Outcome, SpellInvocationRefusal Refusal = SpellInvocationRefusal.None);

public sealed partial class SessionSpellCaster
{
    /// <summary>
    /// What <see cref="CastAt"/> would answer the hero now, by the same questions: the cost, the line of fire, the range and the other tests of the invocation check. Nothing is spent, drawn, logged or changed. Null under the
    /// Original rules, which tell nothing before the cast (<see cref="InterfaceRuleProfile.ActionChancesHidden"/>).
    /// </summary>
    public SpellCastForecast? ForecastCast(int spell, string? targetObject, SpellLocation targetTile, string? item = null)
    {
        if (_owner.Rules.Interface.ActionChancesHidden) return null;
        var world = InvocationWorld();
        var (outcome, invocation, record) = AskCast(Hero, spell, targetObject, targetTile, item, world);
        if (invocation is null) return new(outcome);
        var refusal = SpellInvocationRules.Check(invocation, record!.Run.Invocation, world, HighRolls.Instance).Refusal;
        return new(refusal == SpellInvocationRefusal.None ? outcome : SpellCastAttemptOutcome.Refused, refusal);
    }

    // The check's one roll never refuses (MG5), whatever it is, so the forecast draws none.
    private sealed class HighRolls : ISpellRollSource
    {
        public static readonly HighRolls Instance = new();
        public int Roll(SpellRollPurpose purpose, int min, int max) => max;
    }

    /// <summary>
    /// How likely the target resists a spell the hero would cast at it (<see cref="ActionChanceRules.OfResistance"/>), on the facts the cast itself resolves: nothing is drawn and no fate point is used. A cast of the hero
    /// himself with "spell at maximum" armed is counted as that cast would be; a spell from an item takes no fate. Null for a record or a target this host does not know, and under the Original rules
    /// (<see cref="InterfaceRuleProfile.ActionChancesHidden"/>).
    /// </summary>
    public ActionChance? ResistChance(int spell, string target, bool fromItem = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_owner.Rules.Interface.ActionChancesHidden || _records(spell) is not { } record || RunObject(target) is not { } struck) return null;
        var maximized = !fromItem && ArmedMaximum(_owner);
        return ActionChanceRules.OfResistance(ResistRecord(spell), ResistTarget(spell, Hero, struck), new(true, record.Run.NoResist, maximized), Profile);
    }

    /// <summary>
    /// What a spell does in numbers when the hero casts it now (<see cref="SpellAmountForecast.Of"/>): its harm and healing, its effects, whom it brings, and what it takes. All by the aptitude the cast captures: the hero's own, also
    /// for a spell of an <paramref name="item"/>, whose run has its holder for the parent (<see cref="SpellRunRules.Create"/>); 100 with "spell at maximum" armed, which an item's spell does not take. Nothing is drawn, spent or changed.
    /// Null for a spell or an item this host does not know, without a hero, and under the Original rules (<see cref="InterfaceRuleProfile.ActionChancesHidden"/>).
    /// </summary>
    public SpellAmountForecast? ForecastAmounts(int spell, string? item = null)
    {
        if (_records(spell) is not { } record) return null;
        var holds = item is null ? null : Item(item);
        return item is not null && holds is null ? null : ForecastAmounts(_owner, record, EffectDefinitions, SummonPrototypes, holds);
    }

    /// <summary>The same for the hero of a session that has no map to cast on, the draft of the character editor.</summary>
    public static SpellAmountForecast? ForecastAmounts(GameSessionOwner owner, SessionSpellRecord record, Func<int, SessionEffectDefinition?>? effects, Func<int, SessionSummonPrototype?>? prototypes = null, SessionItemSpells? item = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (owner.Rules.Interface.ActionChancesHidden || HeroObject(owner) is not { } caster || HeroBook(owner) is not { } book) return null;
        if (item is null && ArmedMaximum(owner)) caster = caster with { Aptitude = 100 };
        return SpellAmountForecast.Of(record, new(caster, book, effects, prototypes, stat => HeroStat(owner, stat)) { ItemCharges = item?.Charges }, owner.Difficulty);
    }

    /// <summary>The fatigue the hero's own cast of a spell takes now (<see cref="SpellCostRules.RunCost"/>). Null for a spell this host does not know, without a hero, and under the Original rules, whose windows tell
    /// <see cref="SpellCostRules.CastCost"/>: a point less for an odd cost in the mastered college.</summary>
    public int? ForecastCost(int spell) => _owner.Rules.Interface.ActionChancesHidden || _records(spell) is not { } record || RunObject(Hero) is not { } caster ? null
        : SpellCostRules.RunCost(record.Run.Cost, spell, Caster(caster), cheat: false);

    private static bool ArmedMaximum(GameSessionOwner owner) => owner.QueryHeroFate() is { } fate && FateRules.IsArmed(fate, FateKind.SpellAtMaximum);
}
