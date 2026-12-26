using Arcanum.Data.Area;

namespace Arcanum.World;

/// <summary>ARC-RENDER-3458: the lookups the viewer's roof cover reads, built from a loaded map's snapshot and plan. A map window builds
/// them on the load worker, so the window swap on the main thread no longer rebuilds six dictionaries over the whole map. The tables are
/// shared, read-only after <see cref="Build"/>.</summary>
public sealed class AreaRoofIndex
{
    private AreaRoofIndex(Dictionary<(long, long), AreaRoofDraw> draws, Dictionary<(long, long), AreaDrawCommand[]> tileCommands,
        Dictionary<(long, long), AreaObjectKey[]> bodies, Dictionary<(long, long), uint> tileArt, Dictionary<AreaObjectKey, AreaObjectRecord> objects)
    { Draws = draws; TileCommands = tileCommands; Bodies = bodies; TileArt = tileArt; Objects = objects; }

    /// <summary>The roof draw of each four-by-four roof block, by block cell.</summary>
    public Dictionary<(long, long), AreaRoofDraw> Draws { get; }
    /// <summary>The terrain commands of each tile.</summary>
    public Dictionary<(long, long), AreaDrawCommand[]> TileCommands { get; }
    /// <summary>The bodies standing on each world cell.</summary>
    public Dictionary<(long, long), AreaObjectKey[]> Bodies { get; }
    /// <summary>The raw tile art of each core tile (the indoor test).</summary>
    public Dictionary<(long, long), uint> TileArt { get; }
    /// <summary>Every object row by key.</summary>
    public Dictionary<AreaObjectKey, AreaObjectRecord> Objects { get; }

    /// <summary>The five tables of a map, or null when a key repeats: the viewer then builds them itself and fails where it always did (on the
    /// main thread after the load), so a duplicate key never fails the load on the worker. Rows are unique by construction (an object by its key,
    /// a core tile by its cell), so null is not expected.</summary>
    public static AreaRoofIndex? TryBuild(AreaSnapshot snapshot, AreaScenePlan plan)
    {
        try { return Build(snapshot, plan); }
        catch (ArgumentException) { return null; }
    }

    public static AreaRoofIndex Build(AreaSnapshot snapshot, AreaScenePlan plan) => new(
        plan.Roofs.ToDictionary(roof => (roof.Roof.BlockX >> 2, roof.Roof.BlockY >> 2)),
        plan.Commands.Where(command => command.Identity is null).GroupBy(command => ((long)command.MapX, (long)command.MapY))
            .ToDictionary(group => group.Key, group => group.ToArray()),
        snapshot.Objects.Where(row => row.WorldX is not null && row.WorldY is not null)
            .GroupBy(row => (row.WorldX!.Value, row.WorldY!.Value)).ToDictionary(group => group.Key, group => group.Select(row => row.Key).ToArray()),
        snapshot.Terrain.Where(tile => tile.Scope == AreaScope.Core).ToDictionary(tile => (tile.WorldX, tile.WorldY), tile => tile.RawArt),
        snapshot.Objects.ToDictionary(row => row.Key));
}
