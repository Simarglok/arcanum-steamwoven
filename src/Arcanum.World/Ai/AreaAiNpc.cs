// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Data.Area;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>ARC-WORLD-092: one NPC of the shown map the AI host runs: its session entity, its map row and its map data's world cell.</summary>
public sealed record AreaAiNpc(string Entity, AreaObjectRecord Row, CellCoord Origin)
{
    /// <summary>ARC-RENDER-5144: the pixel offset of its map data (object fields 3 and 4, slots 2 and 3; 0 without a value).</summary>
    public (int X, int Y) MapOffset => (Slot(2), Slot(3));

    /// <summary>ARC-RENDER-5384: the facing its map data draws it in (the rotation of its current art, slot 0).</summary>
    public NeighborDirection MapFacing => (NeighborDirection)AreaScenePlan.ArtRotation(unchecked((uint)(Row.EffectiveFields.FirstOrDefault(f => f.Slot == 0 && f.Presence == AreaPresence.Value)?.Number ?? 0)));

    private int Slot(int slot) => Row.EffectiveFields.FirstOrDefault(f => f.Slot == slot && f.Presence == AreaPresence.Value)?.Number is { } n && n is >= int.MinValue and <= int.MaxValue ? (int)n : 0;
}
