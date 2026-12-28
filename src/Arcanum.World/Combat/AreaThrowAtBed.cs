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
    /// critter: without the -30 of a blow on a bed (<see cref="AreaAiHost.HeroBlowOccupant"/>), with the check's own term for a sleeper. The pick refuses a companion, so the press is on the bed's tile alone. Any other press stays as it is.
    /// </summary>
    public (CellCoord Tile, AreaObjectKey? Pressed) ThrowPress(CellCoord tile, AreaObjectKey? pressed)
    {
        if (pressed is not { } key || live.Session is not { } owner || live.AiBuilt?.SleeperIn(key) is not { } sleeper || PressedRow(owner, key) is not { Type: SceneryType }) return (tile, pressed);
        if (live.Combat?.Target(owner, sleeper) is not { } npc || live.IsCompanion(npc.Row.Key)) return (tile, null);
        return (live.NpcCell(npc.Row), npc.Row.Key);
    }

    // The attack event of a hit is raised at the throw (the accepted deviation of LaunchHeroThrow) except for a sleeper in a bed: the event takes the sleeper out, and the original does that when the item arrives.
    private bool EventWaitsForStrike(string victim, SessionHeroThrowResult thrown) => thrown.Shots.Count > 0 && live.AiBuilt?.LiesInBed(victim) == true;

    // The projectile's end (0x4B2690 -> 0x4A9650), before the damage: the event that waited. A stray strike raises its own after the damage.
    private void AlertSleeper(AreaProjectile projectile, ProjectileStrikeKind kind, string victim)
    {
        if (kind == ProjectileStrikeKind.Target && projectile.Thrown is { } thrown && live.AiBuilt is { } ai && ai.LiesInBed(victim))
            ai.HeroAttacked(victim, live.Inventory?.WeaponNoise(projectile.Owner, thrown.Item, live.KitDurability) ?? Loudness.Normal);
    }
}
