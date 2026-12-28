using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

// The hero's throw at a bed somebody sleeps in (ARC-COMBAT-6470, ledger R6465-8): the press names the sleeper, who lies there until the item strikes.
public sealed partial class AreaProjectileFlights
{
    private const int SceneryType = 3;

    /// <summary>
    /// What a press of the held item names (0x4F2C60, in the pick before the target test): scenery that holds an occupant is replaced by the occupant, and the throw goes to the occupant's own tile, which may lie beside the bed's. The throw is then one at a pressed
    /// critter: without the -30 of a blow on a bed (<see cref="AreaAiHost.HeroBlowOccupant"/>), with the check's own term for a sleeper. A companion asleep there is named too, and the throw refuses it as any companion (NOT READY; in plain combat mode the original's pick passes a follower by). Any other press stays as it is.
    /// </summary>
    public (CellCoord Tile, AreaObjectKey? Pressed) ThrowPress(CellCoord tile, AreaObjectKey? pressed)
    {
        if (pressed is not { } key || SleeperEntity(key) is null) return (tile, pressed);
        return PressedSleeper(key) is { } npc ? (live.NpcCell(npc.Row), npc.Row.Key) : (tile, null);
    }

    /// <summary>The critter a press on the scenery <paramref name="key"/> names instead of it (0x4F2C60): the one asleep in that bed, left where it lies; null for an empty bed and any other object.</summary>
    public AreaCombatTarget? PressedSleeper(AreaObjectKey key) => SleeperEntity(key) is { } sleeper ? live.Combat?.Target(live.Session!, sleeper) : null;

    private string? SleeperEntity(AreaObjectKey key) =>
        live.Session is { } owner && live.AiBuilt?.SleeperIn(key) is { } sleeper && PressedRow(owner, key) is { Type: SceneryType } ? sleeper : null;

    // The projectile's end (0x4B2690 -> 0x4A9650): the thrown item's attack event on the critter it was thrown at, before the damage. It takes a sleeper out of the bed. A stray strike raises its own.
    private void ThrownItemStrikes(AreaProjectile projectile, ProjectileStrikeKind kind, string victim)
    {
        if (kind == ProjectileStrikeKind.Target && projectile.Thrown is { } thrown)
            live.AiBuilt?.HeroAttacked(victim, live.Inventory?.WeaponNoise(projectile.Owner, thrown.Item, live.KitDurability) ?? Loudness.Normal);
    }
}
