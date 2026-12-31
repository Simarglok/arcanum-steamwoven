using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>What one attack of an NPC takes from its ammunition (the check 0x4B65D0): only one a PC leads spends, the consumption of its wielded weapon, all or nothing.</summary>
public static class NpcShotSupply
{
    internal static (SessionAmmoHolder Holder, int Type, int Count)? Need(GameSessionOwner session, string npc, CombatWeapon weapon) =>
        weapon.Kind == WeaponKind.Weapon && weapon.AmmoType is { } type && weapon.AmmoConsumption > 0 && session.PcLeads(npc) ? (new(npc), type, weapon.AmmoConsumption) : null;

    internal static bool Short(GameSessionOwner session, string npc, (SessionAmmoHolder Holder, int Type, int Count)? ammunition) =>
        ammunition is { } need && (need.Type is < 0 or >= SessionAmmoRecord.AmmoTypes || (session.NpcStackOfType(npc, need.Type)?.Units ?? 0) < need.Count);

    /// <summary>The wielded weapon of the attack's NPC has too little ammunition for it: the attack is refused before its event and its check, as the hero's (<see cref="GameSessionOwner.HeroLacksAmmunition"/>). False for an attack that is refused for another reason.</summary>
    public static bool Lacks(GameSessionOwner session, SessionNpcAttack attack)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(attack);
        if (attack.Attacker.Entity is not { } npc || !session.PcLeads(npc) || session.Resolve(attack.Attacker.Target, out var record, out var facts, out _) != GameSessionFailure.None) return false;
        try { return Short(session, npc, Need(session, npc, session.Levelled(attack.Attacker).AttackValues(LifeRules.Evaluate(record.State, facts!), record.State, session.Rules.Combat, attack.AttackerWorn?.Keys).Weapon)); }
        catch (ArgumentException) { return false; }
    }
}
