using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

// ARC-RENDER-5551 (0x42FA50, goals 43 and 64, ledger WO9): what a knockback cut half way leaves on the pushed body.
public sealed partial class AreaAiHost
{
    /// <summary>
    /// The push of <paramref name="id"/> was interrupted on <paramref name="tile"/>, <paramref name="offset"/> pixels off its centre: neither goal has an end node, so the body keeps that offset until an end node, a walk or a
    /// relocation writes 0, 0. Nothing for a body that no longer stands on that tile (it was moved on since) and for the hero, whose body the viewer moves from tile to tile.
    /// </summary>
    public void PushInterrupted(string id, CellCoord tile, (int X, int Y) offset)
    {
        if (id == Pc || offset == (0, 0) || !CanBePushed(id) || Tile(id) != tile) return;
        if (!_npcs.TryGetValue(id, out var npc)) { _scene.Followers?.LeaveOffCentre(id, offset); return; }
        Movers.LeaveOffCentre(id, npc.Row.Key, npc.Origin, npc.MapFacing, npc.MapOffset, offset);
        RecordPlace(id);
    }
}
