using Arcanum.Simulation.Combat;

namespace Arcanum.Session;

/// <summary>
/// The ammunition a swing that fires on must still find (0x432CF0): one shot of the wielded weapon's type in the attacker's own store. The original asks every critter, also an enemy, whose shots spend nothing
/// (<see cref="GameSessionOwner.AttackByNpc"/>): one that carries none shoots once a swing.
/// </summary>
public static class FireOnSupply
{
    /// <summary>Whether <paramref name="npc"/> holds the ammunition of one more shot of <paramref name="weapon"/>; true for a weapon that takes none.</summary>
    public static bool Has(GameSessionOwner session, string npc, CombatWeapon weapon)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(npc);
        if (weapon.Kind != WeaponKind.Weapon || weapon.AmmoType is not { } type) return true;
        return type is >= 0 and < SessionAmmoRecord.AmmoTypes && (session.NpcStackOfType(npc, type)?.Units ?? 0) >= weapon.AmmoConsumption;
    }
}
