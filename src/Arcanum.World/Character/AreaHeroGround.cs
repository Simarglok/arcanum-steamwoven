using Arcanum.Data.Area;
using Arcanum.Data.Audio;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-MAGIC-031 (FR-CHAR-020, the wiring of ARC-MAGIC-028): the ground under the hero as the stat getter 0x4B0490 reads it, from the shown area's snapshot: the aptitude adjustment of the sector
/// the hero's cell lies in (<see cref="AreaSectorRecord.AptitudeAdjustment"/>), and whether the tile's art is outdoor (0x5038C0) and its name carries the nature flag (0x4EBBA0,
/// <see cref="TileSoundTable.MageGround"/>). A cell the snapshot holds no sector or tile for (outside the window, outside the map) answers the neutral ground, as the original does where its
/// sector cannot be locked; the nature flag needs the tile-name table and is false without one. The snapshot is the viewer's current window, so the answer follows a window move.
/// </summary>
public sealed class AreaHeroGround
{
    private readonly Func<AreaSnapshot?> _snapshot;
    private readonly Func<(AreaChart Chart, CellCoord Cell)?> _hero;
    private readonly Func<TileSoundTable?> _tiles;
    // ARC-DEV-398: the two indexes live as long as their snapshot and no longer: they are the size of the window's terrain (tens of megabytes on a large map),
    // and a field holding the last indexed snapshot and its indexes kept a retired generation's whole window alive after a reload until the next hero read.
    private sealed record Index(Dictionary<(long X, long Y), uint> Art, Dictionary<(long X, long Y), int> Aptitude);
    // ARC-RENDER-3458: shared by snapshot, so the load worker makes them before the publication's first read of the hero's life. An index holds numbers only, never a part of the snapshot:
    // a value that reached the key's generation would keep it alive.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<AreaSnapshot, Index> Indexes = new();

    /// <param name="snapshot">The shown area's snapshot now (null: none shown).</param>
    /// <param name="hero">The hero's committed chart cell with the chart that places it in the world now (null: none): a chart cell is relative to the map's chart origin, the snapshot's tiles and
    /// sectors are in world cells (<see cref="AreaChart.ToWorld"/>).</param>
    /// <param name="tiles">The tile-name table of the module, or null while it is not read.</param>
    public AreaHeroGround(Func<AreaSnapshot?> snapshot, Func<(AreaChart Chart, CellCoord Cell)?> hero, Func<TileSoundTable?> tiles)
    {
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _hero = hero ?? throw new ArgumentNullException(nameof(hero));
        _tiles = tiles ?? throw new ArgumentNullException(nameof(tiles));
    }

    /// <summary>Makes the indexes of <paramref name="snapshot"/> on the calling (worker) thread; a repeated call makes nothing.</summary>
    public static void Prepare(AreaSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        _ = Indexes.GetValue(snapshot, Build);
    }

    /// <summary>Whether the indexes of <paramref name="snapshot"/> are made (tests).</summary>
    internal static bool IsPrepared(AreaSnapshot snapshot) => Indexes.TryGetValue(snapshot, out _);

    /// <summary>The ground at the hero's cell now (the session's <see cref="GameSessionOwner.HeroGround"/>).</summary>
    public SessionHeroGround Read()
    {
        if (_snapshot() is not { } snapshot || _hero() is not { } hero || WorldCell(hero.Chart, hero.Cell) is not { } cell) return default;
        var index = Indexes.GetValue(snapshot, Build);
        return Resolve(cell, index.Aptitude, index.Art, _tiles());
    }

    /// <summary>ARC-SCRIPT-3894 (AQ3): the aptitude adjustment of the sector of a world cell in the snapshot; 0 for a cell whose sector the snapshot does not hold.</summary>
    public static int SectorAptitude(AreaSnapshot snapshot, CellCoord cell)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        foreach (var sector in snapshot.Sectors)
            if (sector.Present && sector.Coordinate.X == cell.X >> 6 && sector.Coordinate.Y == cell.Y >> 6) return sector.AptitudeAdjustment;
        return 0;
    }

    /// <summary>
    /// Whether an object at a world cell stands on a sinkable tile (0x4D71A0: the tile's art and the letter of its name, <see cref="TileSoundTable.IsWater"/>); null for a cell the snapshot does not hold,
    /// for which the original would read the sector.
    /// </summary>
    [OriginalFunction(0x4D71A0, OriginalFunctionScope.Partial)]
    public static bool? Sinkable(AreaSnapshot snapshot, CellCoord cell, TileSoundTable tiles)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(tiles);
        return Indexes.GetValue(snapshot, Build).Art.TryGetValue((cell.X, cell.Y), out var tile) ? tiles.IsWater(tile) : null;
    }

    /// <summary>Whether the ground at a world cell is ice (0x4D71C0: the tile's art and the letter of its name, <see cref="TileSoundTable.IsIce"/>); false for a cell the snapshot does not hold, where nobody walks.</summary>
    [OriginalFunction(0x4D71C0, OriginalFunctionScope.Partial)]
    public static bool Icy(AreaSnapshot snapshot, CellCoord cell, TileSoundTable tiles)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(tiles);
        return Indexes.GetValue(snapshot, Build).Art.TryGetValue((cell.X, cell.Y), out var tile) && tiles.IsIce(tile);
    }

    private static Index Build(AreaSnapshot snapshot)
    {
        var art = new Dictionary<(long, long), uint>(snapshot.Terrain.Count);
        foreach (var tile in snapshot.Terrain) art.TryAdd((tile.WorldX, tile.WorldY), tile.RawArt);
        var aptitude = new Dictionary<(long, long), int>();
        foreach (var sector in snapshot.Sectors) if (sector.Present) aptitude.TryAdd((sector.Coordinate.X, sector.Coordinate.Y), sector.AptitudeAdjustment);
        return new(art, aptitude);
    }

    /// <summary>The world cell of a chart cell (<see cref="AreaChart.ToWorld"/>), or null where it does not fit the cell type (the sector and tile indexes are in 32-bit cells).</summary>
    public static CellCoord? WorldCell(AreaChart chart, CellCoord chartCell)
    {
        ArgumentNullException.ThrowIfNull(chart);
        var world = chart.ToWorld(chartCell);
        return world.X is >= 0 and <= int.MaxValue && world.Y is >= 0 and <= int.MaxValue ? new((int)world.X, (int)world.Y) : null;
    }

    /// <summary>
    /// The ground at <paramref name="cell"/> over the window's two indexes: the aptitude adjustment per sector (the cell's sector is its coordinates shifted right by 6; a sector not in the index adds 0)
    /// and the raw tile art per world cell (a cell not in the index has neither tile fact). <paramref name="tiles"/> null leaves the nature flag false and the outdoor test to the static rule.
    /// </summary>
    public static SessionHeroGround Resolve(CellCoord cell, IReadOnlyDictionary<(long X, long Y), int> aptitude, IReadOnlyDictionary<(long X, long Y), uint> art, TileSoundTable? tiles)
    {
        ArgumentNullException.ThrowIfNull(aptitude);
        ArgumentNullException.ThrowIfNull(art);
        var adjustment = aptitude.GetValueOrDefault(((long)cell.X >> 6, (long)cell.Y >> 6));
        if (!art.TryGetValue((cell.X, cell.Y), out var tile)) return new(adjustment, Known: false);
        var (outdoor, nature) = tiles is not null ? tiles.MageGround(tile) : (TileSoundTable.IsOutdoor(tile), false);
        return new(adjustment, outdoor, nature, tiles?.IsWater(tile) ?? false);
    }
}
