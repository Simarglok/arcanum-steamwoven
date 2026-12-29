using Arcanum.Simulation.Character;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Skills;

namespace Arcanum.Session;

public sealed partial class SessionSpellCaster
{
    /// <summary>
    /// How likely the target resists a spell the hero would cast at it (<see cref="ActionChanceRules.OfResistance"/>), on the facts the cast itself resolves: nothing is drawn and no fate point is used. A cast of the hero
    /// himself with "spell at maximum" armed is counted as that cast would be; a spell from an item takes no fate. Null for a record or a target this host does not know, and under the Original rules
    /// (<see cref="InterfaceRuleProfile.ActionChancesHidden"/>).
    /// </summary>
    public ActionChance? ResistChance(int spell, string target, bool fromItem = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (_owner.Rules.Interface.ActionChancesHidden || _records(spell) is not { } record || RunObject(target) is not { } struck) return null;
        var maximized = !fromItem && _owner.QueryHeroFate() is { } fate && FateRules.IsArmed(fate, FateKind.SpellAtMaximum);
        return ActionChanceRules.OfResistance(ResistRecord(spell), ResistTarget(spell, Hero, struck), new(true, record.Run.NoResist, maximized), Profile);
    }
}
