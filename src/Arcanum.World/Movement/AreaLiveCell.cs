using Arcanum.Data.Area;

namespace Arcanum.World;

/// <summary>ARC-DEV-4809: where the row of a shown map stands now, as the viewer and the quest kit ask it.</summary>
public static class AreaLiveCell
{
    /// <summary>ARC-WORLD-092: a companion on its own actor's committed cell (ARC-COMBAT-1945), an NPC the AI walked on its cell, anything else on its map data's.</summary>
    public static (long X, long Y) Of(AreaObjectRecord row, AreaCompanionGroup? companions, AreaAiHost? ai)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (companions?.Companions.FirstOrDefault(c => c.Speaker.Row.Key == row.Key) is { } companion) return companions.WorldCell(companion.Speaker);
        return ai?.Scene.Npcs.FirstOrDefault(n => n.Row.Key == row.Key) is { } npc && ai.Movers.IsMoved(npc.Entity) && ai.Movers.Of(npc.Entity) is { } mover
            ? (mover.Cell.X, mover.Cell.Y) : (row.WorldX!.Value, row.WorldY!.Value);
    }
}
