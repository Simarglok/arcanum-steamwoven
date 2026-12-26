using Arcanum.Data.Area;

namespace Arcanum.World;

/// <summary>
/// ARC-UI-5699 (0x43B390, ledger WO5, TB12): where a body of the shown map is drawn: its world cell and the pixel offsets there. The original computes that point from the object's tile and its offset fields 3 and 4 for the body, its
/// eye candy, its text bubble and its damage floaters alike; everything here that sits on a body asks this one place. Nothing is allocated: the floating text asks every frame.
/// </summary>
public static class AreaBodyStand
{
    /// <summary>The place of a body that no longer has its map data's one: a companion's from its grid (<see cref="AreaCompanionGroup.StandOf"/>), a critter's the AI moved from its mover
    /// (<see cref="AreaAiMovers.StandOf"/>). <c>Carried</c> is the offset without what a step has left. Null for a body that never moved: it is where its row puts it.</summary>
    public static (long CellX, long CellY, int OffsetX, int OffsetY, (int X, int Y) Carried)? Moved(string entity, AreaCompanionGroup? companions, AreaAiMovers? movers, long nowMs)
    {
        ArgumentNullException.ThrowIfNull(entity);
        for (var i = 0; i < companions?.Companions.Count; i++)
        {
            var companion = companions.Companions[i];
            if (companion.Entity == entity && companions.StandOf(companion.Key, companion.MapOffset) is { } led) return (led.CellX, led.CellY, led.OffsetX, led.OffsetY, companion.Rest);
        }
        return movers?.StandOf(entity, nowMs) is { } moved ? (moved.CellX, moved.CellY, moved.OffsetX, moved.OffsetY, movers.Of(entity)!.RestPixels(nowMs)) : null;
    }

    /// <summary>The pixel offset of an object's map data (fields 3 and 4, slots 2 and 3; 0 without a value).</summary>
    public static (int X, int Y) MapOffset(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        int x = 0, y = 0;
        for (var i = 0; i < row.EffectiveFields.Count; i++)
        {
            var field = row.EffectiveFields[i];
            if (field.Slot is not (2 or 3) || field.Presence != AreaPresence.Value || field.Number is not (>= int.MinValue and <= int.MaxValue)) continue;
            if (field.Slot == 2) x = (int)field.Number.Value; else y = (int)field.Number.Value;
        }
        return (x, y);
    }
}
