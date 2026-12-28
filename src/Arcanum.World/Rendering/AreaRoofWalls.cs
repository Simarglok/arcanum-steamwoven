using Arcanum.Data.Area;

namespace Arcanum.World;

/// <summary>What the walls of the wall check (<see cref="AreaWallCheck"/>) and the roofs of one map do to each other: every wall the check
/// holds fades the roof of its tile while it is held (ledger RF9), and a see-through wall under such a faded roof is not drawn at all
/// (ledger R6486-1). One per map and roof grid; caller-serialized.</summary>
public sealed class AreaRoofWalls
{
    private static readonly IReadOnlySet<AreaObjectKey> None = new HashSet<AreaObjectKey>();
    private readonly AreaRoofGrid _grid;
    private readonly Dictionary<AreaObjectKey, AreaWallPiece> _pieces;
    private HashSet<AreaObjectKey> _held = new();
    private (IReadOnlyDictionary<AreaObjectKey, AreaWallFade> Fades, long Roofs)? _stamp;

    public AreaRoofWalls(AreaRoofGrid grid, IEnumerable<AreaWallPiece> walls)
    {
        ArgumentNullException.ThrowIfNull(grid); ArgumentNullException.ThrowIfNull(walls);
        _grid = grid; _pieces = walls.ToDictionary(wall => wall.Key);
    }

    /// <summary>The walls the original leaves out of the picture now; the same set object while nothing changed.</summary>
    public IReadOnlySet<AreaObjectKey> LeftOut { get; private set; } = None;

    /// <summary>Takes the state of the wall check: a wall that joined it fades the roof of its tile, one that left releases it (a wall whose
    /// flags forbid its own fade included), then <see cref="LeftOut"/> is brought up to date. The player's own tile is recalculated in the
    /// grid before this call.</summary>
    public void Follow(AreaWallCheckState check)
    {
        ArgumentNullException.ThrowIfNull(check);
        var held = check.HeldWalls.Where(_pieces.ContainsKey).ToHashSet();
        foreach (var key in held.Except(_held)) _grid.AddWallFade(_pieces[key].X, _pieces[key].Y);
        foreach (var key in _held.Except(held)) _grid.ReleaseWallFade(_pieces[key].X, _pieces[key].Y);
        _held = held;
        if (_stamp is { } stamp && ReferenceEquals(stamp.Fades, check.Fades) && stamp.Roofs == _grid.Revision) return;
        _stamp = (check.Fades, _grid.Revision);
        var left = check.Fades.Where(fade => _pieces.TryGetValue(fade.Key, out var wall) && IsLeftOut(wall, fade.Value, _grid)).Select(fade => fade.Key).ToHashSet();
        if (!left.SetEquals(LeftOut)) LeftOut = left;
    }

    /// <summary>The object draw (0x43B390) leaves a wall out, its underlays and overlays with it, when the wall check made it see-through on any side,
    /// its art's rotation is 0, 1, 6 or 7 and the roof over its own tile is faded (there is one, it is not filled and its fade bit is set).</summary>
    public static bool IsLeftOut(AreaWallPiece wall, AreaWallFade fade, AreaRoofGrid grid)
    {
        ArgumentNullException.ThrowIfNull(wall); ArgumentNullException.ThrowIfNull(grid);
        return fade != AreaWallFade.None && wall.Rotation is (0 or 1 or 6 or 7) && grid.IsFaded(wall.X, wall.Y);
    }
}
