using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;

namespace Arcanum.World;

/// <summary>
/// The tile search's map (0x4F4E40) on ground no window shows, by the tiles alone: a blocked tile stops the path, a critter's tile is taken; walls and scenery are not read. The place of a journey's roll is such ground
/// (<see cref="Arcanum.Session.SessionEncounterSite.RollDropMap"/>, Steamwoven).
/// </summary>
public sealed class AreaOpenGroundMap(Func<CellCoord, bool> blocked, Func<CellCoord, bool> critter) : IDropMap
{
    private readonly Tests _tests = new(blocked ?? throw new ArgumentNullException(nameof(blocked)), critter ?? throw new ArgumentNullException(nameof(critter)));

    public CellCoord? Step(CellCoord from, int rotation) => _tests.Step(from, rotation);
    public bool HasCritter(CellCoord cell) => critter(cell);

    public DropPath Path(CellCoord from, CellCoord to, DropOwner owner)
    {
        var path = OriginalPathRequest.Request(_tests, from, to, OriginalPathRequest.BufferRotations);
        return path.End is OriginalPathEnd.Same or OriginalPathEnd.Gate ? DropPath.None : new(path.Result, path.Partial, path.Rotations);
    }

    private sealed class Tests(Func<CellCoord, bool> blocked, Func<CellCoord, bool> critter) : IOriginalPathMap
    {
        public CellCoord? Step(CellCoord from, int rotation) => OriginalPathRequest.Neighbor(from, rotation) is { X: >= 0, Y: >= 0 } next ? next : null;
        public bool TileBlocked(CellCoord cell) => blocked(cell);
        public OriginalPathTraversal Traverse(CellCoord from, int rotation) => OriginalPathTraversal.Open;
        public int EnterCost(CellCoord to) => OriginalPathRequest.BaseCost;
        public bool DestinationOpen(CellCoord to) => !blocked(to) && !critter(to);
    }
}
