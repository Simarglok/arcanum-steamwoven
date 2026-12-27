using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// Whether a tile of a map is blocked anywhere on it, the shown window or not (0x4D7110 locks whatever sector holds the tile): a random encounter's creatures stand round the journey's marker, which lies far outside the
/// window. Each sector asked for is read once (<see cref="SectorTileBlocks"/>) and kept, at most <see cref="MaxSectors"/>; the content stack is open during a read only. For one thread.
/// </summary>
public sealed class AreaStartMapTiles
{
    /// <summary>The sectors kept; a roll's creatures stand in at most four, and the oldest reads are dropped together when more come.</summary>
    public const int MaxSectors = 16;

    private readonly Func<WorldSectorCoordinate, IReadOnlyList<bool>?> _read;
    private readonly Dictionary<WorldSectorCoordinate, IReadOnlyList<bool>?> _sectors = [];

    /// <param name="read">The blocked cells of a sector (x + 64 y), or null for one that cannot be read.</param>
    public AreaStartMapTiles(Func<WorldSectorCoordinate, IReadOnlyList<bool>?> read) => _read = read ?? throw new ArgumentNullException(nameof(read));

    /// <summary>The tiles of the map <paramref name="mapName"/> of the game folder a plan mounts.</summary>
    public static AreaStartMapTiles Over(ContentMountPlan plan, string mapName)
    {
        ArgumentNullException.ThrowIfNull(plan); ArgumentNullException.ThrowIfNull(mapName);
        return new(sector =>
        {
            var opened = ContentStack.OpenShared(plan);
            if (opened.Status != ContentStackStatus.Ready) return null;
            using var stack = opened.Stack!;
            return SectorTileBlocks.Open(stack, mapName)?.Read(sector);
        });
    }

    /// <summary>Whether the tile is blocked; a tile off the map or in a sector that does not read is not, as in the original.</summary>
    public bool Blocked(CellCoord cell)
    {
        if (cell.X < 0 || cell.Y < 0) return false;
        var sector = new WorldSectorCoordinate(cell.X >> 6, cell.Y >> 6);
        if (!_sectors.TryGetValue(sector, out var cells))
        {
            if (_sectors.Count >= MaxSectors) _sectors.Clear();
            _sectors[sector] = cells = _read(sector);
        }
        return cells?[(cell.Y & 63) << 6 | (cell.X & 63)] == true;
    }
}
