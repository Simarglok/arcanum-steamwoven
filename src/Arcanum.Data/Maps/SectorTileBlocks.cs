using Arcanum.Data.Content;
using Arcanum.Data.Messages;
using Arcanum.Data.Terrain;
using Arcanum.Data.Traversal;

namespace Arcanum.Data.Maps;

/// <summary>
/// Which tiles of any sector of a map are blocked (0x4D7110 with its flag 0): the sector's block mask, else a facade tile's walkability bit, else the tile name's blocking flags; the same rules the step evidence of a loaded
/// window is built with (<see cref="AreaStepInspector"/>), without its objects, art and checks, so a sector costs about a millisecond. The sector is the map's own file or its terrain template, as the original takes it
/// (<see cref="WorldCatalog.ResolveSector"/>). It borrows the stack it was opened over: read every sector wanted before the stack closes.
/// </summary>
/// <remarks>Executable: 0x4D7110 over 0x4BB410 and 0x4D70B0; a sector that cannot be locked answers not blocked there, null here.</remarks>
public sealed class SectorTileBlocks
{
    /// <summary>The cells of a sector, row by row (x + 64 y).</summary>
    public const int Cells = 64 * 64;
    private const string TileNames = "art/tile/tilename.mes";

    private readonly WorldCatalog _catalog;
    private readonly WorldMap _map;
    private readonly WorldTerrainGrid? _grid;
    private readonly bool[][]? _names;

    private SectorTileBlocks(WorldCatalog catalog, WorldMap map, WorldTerrainGrid? grid, bool[][]? names) { _catalog = catalog; _map = map; _grid = grid; _names = names; }

    /// <summary>The reader of the map named <paramref name="mapName"/>, or null when the stack holds no such map.</summary>
    public static SectorTileBlocks? Open(ContentStack stack, string mapName)
    {
        ArgumentNullException.ThrowIfNull(stack); ArgumentNullException.ThrowIfNull(mapName);
        var catalog = WorldCatalog.Open(stack);
        return catalog.Find(mapName) is { } map ? new(catalog, map, catalog.ReadTerrain(map).Grid, Names(stack)) : null;
    }

    // The name table is read as the original's start reads it (the first base source); without one, or with a malformed one, only the masks and the facade bits speak.
    internal static bool[][]? Names(ContentStack stack)
    {
        if (ContentPhase.Candidate(stack, TileNames, ContentLoadPhase.GameStart) is not { } candidate) return null;
        var read = stack.Read(candidate);
        if (read.Status != ContentReadStatus.Read) return null;
        return MesTable.Read(read.Bytes!, new MesReaderOptions(), out var records) == MesParseStatus.Parsed ? AreaStepRules.TileNameTable(records) : null;
    }

    /// <summary>The blocked cells of a sector (<see cref="Cells"/> answers, x + 64 y), or null when the sector lies outside the map, has no source or does not read. A tile no rule settles counts as not blocked.</summary>
    [OriginalFunction(0x4D7110, OriginalFunctionScope.Partial)]
    public IReadOnlyList<bool>? Read(WorldSectorCoordinate sector)
    {
        if (_catalog.ReadResolvedSector(_map, _catalog.ResolveSector(_map, sector, _grid)).Sector is not { } read) return null;
        var blocked = new bool[Cells];
        for (var i = 0; i < Cells; i++) blocked[i] = Blocks(read, i, _names);
        return blocked;
    }

    private static bool Blocks(WorldSector sector, int cell, bool[][]? names) =>
        sector.BlockMask?.GetDispositionByOrdinal(cell) == TerrainObstructionDisposition.Blocked || TileBlocks(sector.Tiles[cell], names);

    /// <summary>The open cells along the four sides of a sector, by the same rules.</summary>
    internal static SectorSides OpenSides(WorldSector sector, bool[][]? names)
    {
        ulong left = 0, right = 0, top = 0, bottom = 0;
        for (var i = 0; i < 64; i++)
        {
            var bit = 1UL << i;
            if (!Blocks(sector, 64 * i, names)) left |= bit;
            if (!Blocks(sector, 63 + 64 * i, names)) right |= bit;
            if (!Blocks(sector, i, names)) top |= bit;
            if (!Blocks(sector, i + 64 * 63, names)) bottom |= bit;
        }
        return new(left, right, top, bottom);
    }

    /// <summary>The tile word's own answer, after the mask: class 11 (a facade) by its walkability bit, class 0 by the tile name's flags.</summary>
    internal static bool TileBlocks(uint word, bool[][]? names) => (word >> 28) switch
    {
        11 => (word & 1) == 0,
        0 => names is not null && AreaStepRules.TileBlocks(word, names) == true,
        _ => false,
    };
}

/// <summary>The open cells along the sides of a sector, one bit a cell: <paramref name="Left"/> (x 0) and <paramref name="Right"/> (x 63) by y, <paramref name="Top"/> (y 0) and <paramref name="Bottom"/> (y 63) by x.</summary>
internal readonly record struct SectorSides(ulong Left, ulong Right, ulong Top, ulong Bottom)
{
    /// <summary>Whether somebody can step over the side toward (<paramref name="dx"/>, <paramref name="dy"/>), one of the four neighbours, into <paramref name="next"/>: two open cells face each other there.</summary>
    public bool OpensTo(SectorSides next, int dx, int dy) =>
        (dx > 0 ? Right & next.Left : dx < 0 ? Left & next.Right : dy > 0 ? Bottom & next.Top : Top & next.Bottom) != 0;
}
