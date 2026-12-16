using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

/// <summary>
/// ARC-COMBAT-1761: the item scripts an NPC's throw runs (the attack start's removal 0x466E00 → 0x467860 and the throw 0x4B3C00 → 0x441980). Contract: docs/world/ai-host.md (Session throw), docs/research/ledger/combat.md (TW1, TW3, VC12).
/// </summary>
public sealed partial class GameSessionOwner
{
    // What the scripts of a throw came to: a result the throw ends with (a refusal, nothing to throw, the declined throw), or the runs whose changes are applied (Applied: they changed the session and took a revision of their own).
    private sealed record NpcThrowScripted(SessionNpcThrowResult? Done, ItemScriptRuns? Runs, bool Applied);

    // ARC-COMBAT-1761: the refusals of the throw that do not depend on its scripts, checked as the throw itself checks them (ThrowNpcGeneric, the unstruck weapon's path and NpcAttack's opening), so they come before any script runs. An inactive thrower is the
    // caller's NoChange.
    private GameSessionFailure NpcThrowPreflight(SessionNpcThrow request, bool generic, bool struck)
    {
        var attacker = request.Thrower;
        var resolved = Resolve(attacker.Target, out var record, out var facts, out _);
        if (resolved != GameSessionFailure.None) return resolved;
        var status = LifeRules.Evaluate(record.State, facts!);
        if (!status.IsActive) return GameSessionFailure.None;
        if (generic)
        {
            try
            {
                Levelled(attacker).Combatant(status, record.State, _rules.Combat);
                Levelled(attacker).SkillValues(CombatSkill.Throwing, record.State);
            }
            catch (ArgumentException) { return GameSessionFailure.InvalidAttack; }
            return ShotsInFlight > MaxShotsInFlight - 1 ? GameSessionFailure.BudgetExceeded : GameSessionFailure.None;
        }
        var target = request.Struck;
        if (target is not null && string.Equals(target.Entity, attacker.Entity, StringComparison.Ordinal)) return GameSessionFailure.InvalidAttack;
        var targetLife = target?.Target ?? SessionLifeTarget.Hero;
        SessionWearSide targetSide = new();
        if (struck)
        {
            resolved = Resolve(targetLife, out var targetRecord, out var targetFacts, out _);
            if (resolved != GameSessionFailure.None) return resolved;
            targetSide = new SessionWearSide { Life = targetLife, Worn = request.StruckWorn };
            if (target is not null)
            {
                try { Levelled(target).Combatant(LifeRules.Evaluate(targetRecord.State, targetFacts!), targetRecord.State, _rules.Combat); }
                catch (ArgumentException) { return GameSessionFailure.InvalidAttack; }
            }
        }
        if (!ValidWear(new SessionWearSide { Life = attacker.Target, Worn = request.ThrowerWorn }, targetSide, targetBroken: false, wear: null)) return GameSessionFailure.InvalidWear;
        SessionNpcAttackValues values;
        try { values = Levelled(attacker).AttackValues(status, record.State, _rules.Combat, request.ThrowerWorn?.Keys); }
        catch (ArgumentException) { return GameSessionFailure.InvalidAttack; }
        // ARC-COMBAT-2699 (TW7, TW8): any wielded weapon the NPC attack supports (melee, bow or firearms) is thrown; the weapon's own skill is not asked.
        if (values.Weapon.Kind != WeaponKind.Weapon || !values.Supported || values.Skill == CombatSkill.Throwing) return GameSessionFailure.AttackUnsupported;
        return GameSessionFailure.None;
    }

    // ARC-COMBAT-1761: the NPC's item is worn no more. A dressed NPC's record loses it; an NPC the session never dressed gets a record of what its map data has worn without it (the record then replaces the map data's inventory locations), within the
    // saved budget (a record that does not fit leaves the map data's location, as the wield's would).
    private void UnwearNpcItem(string npc, string item)
    {
        if (_inventory.NpcWorn.ContainsKey(npc))
        {
            _inventory.Unwear(item);
            return;
        }
        if (QueryHolderItems(npc) is not { } listed) return;
        var kept = new SortedDictionary<EquipmentSlot, string>();
        var wasWorn = false;
        foreach (var held in listed)
        {
            if (!held.Facts.Worn || held.Facts.InventoryLocation is not (>= (int)EquipmentSlot.Helmet and <= (int)EquipmentSlot.Boots)) continue;
            if (held.Entity == item) wasWorn = true;
            else kept[(EquipmentSlot)held.Facts.InventoryLocation] = held.Entity;
        }
        if (wasWorn && _inventory.NpcWorn.Count < SessionInventoryState.MaxNpcWorn) _inventory.NpcWorn[npc] = kept;
    }
}
