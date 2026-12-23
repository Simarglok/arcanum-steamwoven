using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Traps;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-5470 (ledger DC8, 0x4BCAB0 and 0x4BBFE0): the cells of one map whose trap a route goes round, one set for each kind of walker: the first trap object (type 17) standing on a tile decides alone, by its object
/// flags. The hero and an NPC a PC leads know a spotted or PC-placed trap, a free NPC every trap the PC did not place; anything but a critter knows none and asks neither set.
/// </summary>
public sealed record AreaTrapCells(IReadOnlySet<CellCoord> PcSide, IReadOnlySet<CellCoord> FreeNpc)
{
    private static readonly IReadOnlySet<CellCoord> NoCells = new HashSet<CellCoord>();
    public static AreaTrapCells None { get; } = new(NoCells, NoCells);

    /// <summary>The set of the hero and the NPCs a PC leads, or of a free NPC.</summary>
    public IReadOnlySet<CellCoord> For(bool pcSide) => pcSide ? PcSide : FreeNpc;

    /// <param name="standing">The standing trap objects with their object flags now, in the order the tile lists them.</param>
    public static AreaTrapCells Of(IEnumerable<(CellCoord Cell, int ObjectFlags)> standing)
    {
        ArgumentNullException.ThrowIfNull(standing);
        HashSet<CellCoord> seen = [], pcSide = [], free = [];
        foreach (var (cell, flags) in standing)
        {
            if (!seen.Add(cell)) continue;
            if (TrapRules.Known(TrapObserver.Player, flags)) pcSide.Add(cell);
            if (TrapRules.Known(TrapObserver.FreeNpc, flags)) free.Add(cell);
        }
        return seen.Count == 0 ? None : new(pcSide, free);
    }

    internal AreaTrapCells On(AreaChart chart) => PcSide.Count == 0 && FreeNpc.Count == 0 ? None
        : new(PcSide.Select(cell => chart.ToChart(new(cell.X, cell.Y))).ToHashSet(), FreeNpc.Select(cell => chart.ToChart(new(cell.X, cell.Y))).ToHashSet());

    internal bool Same(AreaTrapCells other) => PcSide.SetEquals(other.PcSide) && FreeNpc.SetEquals(other.FreeNpc);
}

/// <summary>
/// ARC-WORLD-5470: keeps <see cref="AreaTrapCells"/> of the shown map: the map's own trap objects and the markers the hero laid. The traps are read again only when a trap was laid, spotted, fired, disarmed or removed
/// (<see cref="GameSessionOwner.TrapStamp"/>), or another map or window is shown; a plan reads the sets once. Unchanged sets keep their instance.
/// </summary>
public sealed class AreaKnownTraps
{
    // Whose traps were read is held weakly: this cache must not keep a replaced session or a retired map (its rows and portals) alive.
    private readonly WeakReference<GameSessionOwner?> _session = new(null);
    private readonly WeakReference<AreaObjectTargets?> _targets = new(null);
    private (SessionTrapStamp Stamp, bool Targets, int Map, AreaTrapCells Cells)? _known;
    private (AreaTrapCells World, AreaChart Chart, AreaTrapCells Cells)? _charted;

    /// <summary>How often the traps were read from the session (a test counts it).</summary>
    public int Reads { get; private set; }

    /// <summary>The known trap cells of <paramref name="map"/> in world cells; none without a session.</summary>
    /// <param name="targets">The shown map's objects, whose trap objects count (null: the laid ones alone).</param>
    public AreaTrapCells World(GameSessionOwner? session, int map, AreaObjectTargets? targets)
    {
        if (session is null || map < 1) return AreaTrapCells.None;
        var stamp = session.TrapStamp;
        if (_known is { } known && known.Stamp == stamp && known.Map == map && _session.TryGetTarget(out var of) && ReferenceEquals(of, session)
            && known.Targets == (targets is not null) && (targets is null || _targets.TryGetTarget(out var from) && ReferenceEquals(from, targets))) return known.Cells;
        Reads++;
        var id = new SessionMapId(map);
        // A tile with a trap object of the map takes no marker (IA13), so the map's own come first.
        var cells = AreaTrapCells.Of((targets?.StandingTraps(session) ?? [])
            .Concat(session.QueryScriptTrapMarkers(id).Select(marker => (marker.Cell, session.TrapFlags(new(id, marker.Entity), 0)))));
        if (_known is { } before && before.Map == map && before.Cells.Same(cells)) cells = before.Cells;
        _session.SetTarget(session);
        _targets.SetTarget(targets);
        _known = (stamp, targets is not null, map, cells);
        return cells;
    }

    /// <summary><see cref="World"/> in the cells of <paramref name="chart"/>.</summary>
    public AreaTrapCells On(AreaChart chart, GameSessionOwner? session, int map, AreaObjectTargets? targets)
    {
        ArgumentNullException.ThrowIfNull(chart);
        var world = World(session, map, targets);
        if (_charted is { } known && ReferenceEquals(known.World, world) && known.Chart == chart) return known.Cells;
        var cells = world.On(chart);
        _charted = (world, chart, cells);
        return cells;
    }
}
