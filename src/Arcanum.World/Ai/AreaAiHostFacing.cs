using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>ARC-RENDER-5654: the one answer to which way a critter faces, for the push, the sight and the relocations.</summary>
public sealed partial class AreaAiHost
{
    /// <summary>
    /// The way <paramref name="id"/> faces now, as it is drawn (the original reads the rotation of the object's current art): the hero's by the scene; a companion's by its own walk; an NPC's by its mover (it walked, turned or was
    /// loaded with a recorded place; one the group just lost by its death by the record of its place), else by its map data (<see cref="AreaAiNpc.MapFacing"/>), a follower led outside the companion group (ARC-COMBAT-4127) alike. Null for one the host does not hold and for a hero whose facing the scene does not give.
    /// </summary>
    public NeighborDirection? FacingOf(string id)
    {
        if (id == Pc) return _scene.HeroRotation() is { } hero ? (NeighborDirection)(hero & 7) : null;
        if (_followers.TryGetValue(id, out var follower)) return _scene.Shared.Followers?.Stance(id)?.Facing ?? AreaBodyFacing.Recorded(_session, _scene.RuntimeMap, id) ?? follower.MapFacing;
        return _npcs.TryGetValue(id, out var npc) || _ledOutRows.TryGetValue(id, out npc) ? FacingOf(npc) : Movers.Of(id)?.Facing;
    }

    private NeighborDirection FacingOf(AreaAiNpc npc) => Movers.Of(npc.Entity)?.Facing ?? npc.MapFacing;
}
