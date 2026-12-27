using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Arcanum.Data.Area;
using Arcanum.Data.Audio;

namespace Arcanum.Data.Lighting;

/// <summary>
/// Night scenery (ledger LT4, LT5, R5759-1): a scenery with scenery flag 0x4 (the street lamps' light cones). The hour and the tile under it decide its object flag "off" (0x2): on an outdoor tile it is off
/// in the hours 6 to 17 and on in the others, on an indoor tile it is always on. What the map data store in that flag does not count, so a night scenery stored off is a standing object of the map (ARC-RENDER-5759).
/// </summary>
public static class NightScenery
{
    internal const uint Flag = 0x4;
    internal const int SceneryType = 3, TypeFlagsSlot = 36;

    /// <summary>Whether an object of <paramref name="type"/> with the type flags <paramref name="typeFlags"/> is night scenery.</summary>
    public static bool Is(int type, long? typeFlags) => type == SceneryType && ((uint)(typeFlags ?? 0) & Flag) != 0;

    /// <summary>Whether the map object <paramref name="row"/> is night scenery.</summary>
    public static bool Is(AreaObjectRecord row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Type == SceneryType && Is(row.Type, row.EffectiveFields.FirstOrDefault(f => f.Slot == TypeFlagsSlot && f.Presence == AreaPresence.Value)?.Number);
    }

    /// <summary>Whether night scenery is off at <paramref name="hour"/>: by day on an outdoor tile, never on an indoor one.</summary>
    [OriginalFunction(0x4DDD90, OriginalFunctionScope.Partial)]
    public static bool Off(bool outdoorTile, int hour) => ObjectLightReader.IsDayHour(hour) && outdoorTile;

    /// <summary>The night scenery of the snapshot's core objects that stands on an outdoor tile, the one the hour switches.</summary>
    public static IReadOnlySet<AreaObjectKey> OutdoorOf(AreaSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var placed = snapshot.Objects.Where(o => o.Scope == AreaScope.Core && o.WorldX is not null && o.WorldY is not null && Is(o)).ToArray();
        if (placed.Length == 0) return ReadOnlySet<AreaObjectKey>.Empty;
        var tiles = TilesUnder(snapshot, placed);
        return placed.Where(o => OutdoorTile(tiles[(o.WorldX!.Value, o.WorldY!.Value)])).Select(o => o.Key).ToHashSet();
    }

    /// <summary>The tile ART under each of the placed <paramref name="objects"/>, by cell; not found for a cell without a terrain record (the last record of a cell counts).</summary>
    internal static Dictionary<(long, long), (uint Art, bool Found)> TilesUnder(AreaSnapshot snapshot, IEnumerable<AreaObjectRecord> objects)
    {
        var tiles = new Dictionary<(long, long), (uint Art, bool Found)>();
        foreach (var o in objects)
            if (o.WorldX is { } x && o.WorldY is { } y) tiles.TryAdd((x, y), default);
        foreach (var tile in snapshot.Terrain)
        {
            ref var under = ref CollectionsMarshal.GetValueRefOrNullRef(tiles, (tile.WorldX, tile.WorldY));
            if (!Unsafe.IsNullRef(ref under)) under = (tile.RawArt, true);
        }
        return tiles;
    }

    internal static bool OutdoorTile((uint Art, bool Found) tile) => tile.Found && TileSoundTable.IsOutdoor(tile.Art);
}
