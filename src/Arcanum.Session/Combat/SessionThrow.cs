using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// ARC-COMBAT-017: the host's facts of the wielded weapon when it carries the "default throws" flag (weapon flag 0x200, ledger RH2):
/// its effective weight (0x461370: the stored weight plus its magic adjustment), which sets the thrown range (<see cref="ThrowRules.Range"/>,
/// RH4). The session keeps no item weights (the inventory weight is ARC-WORLD-085's), so the host reads it from the item's data.
/// </summary>
public sealed record SessionThrow(int Weight)
{
    /// <summary>ARC-COMBAT-018: the throw's target location (the throw goal's, TW1: the clicked target's tile at the shot, which a
    /// line-of-fire redirect does not change, PF2), from which a missed throw scatters (RH2); null: the attack's
    /// <see cref="SessionAttack.TargetCell"/>.</summary>
    public CellCoord? Target { get; init; }

    /// <summary>ARC-COMBAT-1947: the item event points (<see cref="SessionWornItem.ScriptPoints"/>) of a spare of the wielded weapon's prototype that is not a kit item, from the host (null for a spare whose facts do not read); null: the
    /// session cannot judge such a spare and throws the wielded weapon.</summary>
    public Func<string, IReadOnlyList<int>?>? SpareScripts { get; init; }
}
