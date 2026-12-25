using Arcanum.Session;
using Arcanum.Simulation.Equipment;

namespace Arcanum.World;

/// <summary>
/// ARC-UI-5858 (audio study SN41): the item an attack was made with, as its result sound names it: the wielded weapon, a shot's launcher or the thrown item, read before the strike (the strike may drop, break or land it).
/// <paramref name="Prototype"/> stands in when the entity is gone afterwards. None at all is an unarmed or natural attack.
/// </summary>
public sealed record AreaStrikeWeapon(string Entity, int? Prototype)
{
    /// <summary>The weapon the hero wields now, whose prototype the caller read.</summary>
    public static AreaStrikeWeapon? OfHero(GameSessionOwner owner, int? prototype)
    {
        ArgumentNullException.ThrowIfNull(owner);
        return owner.QueryEquipment().Worn.FirstOrDefault(worn => worn.Slot == EquipmentSlot.Weapon) is { Entity: { } entity } ? new(entity, prototype) : null;
    }
}
