using System.Collections.Immutable;
using Arcanum.Data.Magic;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

/// <summary>How a cast of the hero would end before its run starts: <see cref="SpellCastAttemptOutcome.Started"/>, or what refuses it, with the check's own reason when that is the invocation check.</summary>
public readonly record struct SpellCastForecast(SpellCastAttemptOutcome Outcome, SpellInvocationRefusal Refusal = SpellInvocationRefusal.None);

/// <summary>What a spell would do in numbers: its components in the order they strike, the seconds between two upkeeps (0 for a spell without one), and the difficulty, whose share comes on or off after the target's resistance.</summary>
public sealed record SpellAmountForecast(ImmutableArray<SpellAmountPart> Parts, int UpkeepPeriod, GameDifficulty Difficulty)
{
    /// <summary>The amounts of a record for this caster, null when it has none. Left out are the components no press starts, which wait for an event of an item,
    /// and those that strike only a target in a state of its own (<c>AoE_SF:</c>: the harm of Call Winds needs a Body of Air), since the target is not known yet.</summary>
    public static SpellAmountForecast? Of(SessionSpellRecord record, SpellRunObject caster, GameDifficulty difficulty)
    {
        ArgumentNullException.ThrowIfNull(record);
        var parts = ImmutableArray.CreateBuilder<SpellAmountPart>();
        foreach (var component in record.Components.OrderBy(component => TimeOf(component.Action)))
        {
            if (component.Damage is not { } damage || component.Area.RequiredSpellFlags != 0 || !SpellTargetRules.TriggersAllow(record.Run.ItemTriggers, component.ItemTriggers, 0)) continue;
            if (SpellAmountRules.Of(damage, component.Type == SpellComponentType.Heal, caster) is not { } part) continue;
            parts.Add(part with { Time = TimeOf(component.Action), Reach = record.Areas.Length > (int)component.Action ? SpellAmountRules.ReachOf(record.Areas[(int)component.Action], component.Area) : SpellAmountReach.Target });
        }
        return parts.Count == 0 ? null : new(parts.ToImmutable(), record.Data.MaintainPeriod, difficulty);
    }

    // The callback comes when the effect of the cast has played, still within the same cast.
    private static SpellAmountTime TimeOf(SpellRunAction action) => action switch
    {
        SpellRunAction.Maintain => SpellAmountTime.Upkeep,
        SpellRunAction.End or SpellRunAction.EndCallback => SpellAmountTime.End,
        _ => SpellAmountTime.AtOnce,
    };
}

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
        var maximized = !fromItem && ArmedMaximum();
        return ActionChanceRules.OfResistance(ResistRecord(spell), ResistTarget(spell, Hero, struck), new(true, record.Run.NoResist, maximized), Profile);
    }

    /// <summary>
    /// How much a spell harms or heals when the hero casts it now (<see cref="SpellAmountForecast.Of"/>), by the aptitude the cast captures: the hero's own, also for a spell <paramref name="fromItem"/>, whose run has its holder for the
    /// parent (<see cref="SpellRunRules.Create"/>); 100 with "spell at maximum" armed, which an item's spell does not take. Nothing is drawn, spent or changed.
    /// Null for a spell with no such component, without a hero, and under the Original rules (<see cref="InterfaceRuleProfile.ActionChancesHidden"/>).
    /// </summary>
    public SpellAmountForecast? ForecastAmounts(int spell, bool fromItem = false)
    {
        if (_owner.Rules.Interface.ActionChancesHidden || _records(spell) is not { } record || RunObject(Hero) is not { } caster) return null;
        if (!fromItem && ArmedMaximum()) caster = caster with { Aptitude = 100 };
        return SpellAmountForecast.Of(record, caster, Difficulty);
    }

    private bool ArmedMaximum() => _owner.QueryHeroFate() is { } fate && FateRules.IsArmed(fate, FateKind.SpellAtMaximum);
}
