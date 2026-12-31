// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>The map's own blood under a raised critter (0x4B5E90, ledger R6916-1): found by its art on the tile, destroyed as a script destroys a scenery.</summary>
public sealed partial class AreaUseScriptHost
{
    private const int SceneryArtClass = 4, PoolArtKind = 15, PoolArtNumber = 0;

    /// <summary>The tile of a critter of the shown map, the hero's for <see cref="SessionEventKinds.PlayerEntity"/>; null for one that is not here.</summary>
    internal CellCoord? RaisedTile(string critter)
    {
        var obj = critter == SessionEventKinds.PlayerEntity ? Pc : new ScrObjectRef(_shownMap, critter);
        return obj.Map == _shownMap && (IsPc(obj) || StandsHere(obj)) ? Place(obj) : null;
    }

    /// <summary>Destroys the first pool of blood the map's data has on <paramref name="tile"/> and says whether there was one. One its destroy script keeps counts too: the original asks for no second.</summary>
    internal bool DestroyFirstMapPool(CellCoord tile)
    {
        var pools = _scenery.Where(s => s.Row.WorldX == tile.X && s.Row.WorldY == tile.Y && IsPoolArt(unchecked((uint)(_session.QueryObjectArt(new(_shownMap), s.Entity) ?? Number(s.Row, CurrentArtSlot) ?? 0)))
            && new ScrObjectRef(_shownMap, s.Entity) is var pool && !AlreadyDestroyed(pool) && IsSwitchedOff(pool) != true).ToList();
        if (pools.Count == 0 || TileListAround(pools, tile) is not [var first, ..]) return false;
        DestroyScenery(first);
        return true;
    }

    /// <summary>Whether <paramref name="art"/> is the pool's: scenery of kind 15 with number 0, whatever its frame.</summary>
    public static bool IsPoolArt(uint art) => art >> 28 == SceneryArtClass && (art >> 6 & 0x1F) == PoolArtKind && (art >> 19 & 0x1FF) == PoolArtNumber;
}
