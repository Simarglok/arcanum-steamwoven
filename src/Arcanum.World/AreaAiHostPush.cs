using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

// ARC-RENDER-5551 (0x42FA50, goals 43 and 64, ledger WO9): what a knockback cut half way leaves on the pushed body.
public sealed partial class AreaAiHost
{
    /// <summary>
    /// The push of <paramref name="id"/> was interrupted on <paramref name="tile"/>, <paramref name="offset"/> pixels off its centre: neither goal has an end node, so the body keeps that offset until an end node, a walk or a
    /// relocation writes 0, 0. Nothing for a body that no longer stands on that tile (it was moved on since). ARC-RENDER-5593: the hero's body keeps it the same way (0x42FA50 has no test for a player character).
    /// </summary>
    public void PushInterrupted(string id, CellCoord tile, (int X, int Y) offset)
    {
        if (offset == (0, 0) || !CanBePushed(id) || Tile(id) != tile) return;
        if (id == Pc) { _scene.HeroPush?.LeaveOffCentre(offset); return; }
        if (!_npcs.TryGetValue(id, out var npc)) { _scene.Followers?.LeaveOffCentre(id, offset); return; }
        Movers.LeaveOffCentre(id, npc.Row.Key, npc.Origin, npc.MapFacing, npc.MapOffset, offset);
        RecordPlace(id);
    }
}
