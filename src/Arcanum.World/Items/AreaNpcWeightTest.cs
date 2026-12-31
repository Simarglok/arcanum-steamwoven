using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;

namespace Arcanum.World;

/// <summary>The weight part of the insert check 0x466510 with an NPC as the holder (ledger WE4): one rule for the AI host of a shown map and for the shop before a new game, which has none.</summary>
internal static class AreaNpcWeightTest
{
    /// <summary>Whether the NPC can carry the item too: its weight with this holder against the NPC's effective carry weight.</summary>
    /// <param name="build">The NPC's combat values under its effect list (<see cref="GameSessionOwner.Levelled"/>).</param>
    /// <param name="held">Everything the NPC holds, its worn things too.</param>
    internal static bool Fits(GameSessionOwner session, SessionCritterCombat build, LifeState state, IEnumerable<SessionInventoryItem> held, SessionInventoryItem item)
    {
        var aptitude = Math.Clamp(build.EffectiveStat(CharacterStat.MagickTechAptitude, state), EquipmentLimits.MinAptitude, EquipmentLimits.MaxAptitude);
        var total = CarryRules.TotalWeight(held.Select(own => CarriedBy(session, own)), CarryHolder.Critter, aptitude);
        return CarryRules.Fits(total, CarryRules.ItemWeight(CarriedBy(session, item), CarryHolder.Critter, aptitude), build.EffectiveStat(CharacterStat.CarryWeight, state));
    }

    // An item as the weight reads it: the session's tracked weight facts first, else its listed facts; ammunition by its units.
    private static CarriedItem CarriedBy(GameSessionOwner session, SessionInventoryItem item)
    {
        var weight = session.QueryItemWeight(item.Entity) ?? item.Facts.WeightFacts;
        var units = item.Facts.Kind.Type == SessionItemType.Ammo ? session.QueryAmmo(item.Entity)?.Units ?? item.Facts.Quantity ?? 0 : 0;
        return new((int)item.Facts.Kind.Type, weight.Weight, weight.MagicWeight, weight.Complexity, units);
    }
}
