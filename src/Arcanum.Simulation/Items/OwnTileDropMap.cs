using Arcanum.Simulation.Movement;

namespace Arcanum.Simulation.Items;

/// <summary>The drop map of an object that is made where another one stands: no step leaves the tile, so what is laid lies on it.</summary>
public sealed class OwnTileDropMap : IDropMap
{
    public static readonly OwnTileDropMap Instance = new();
    private OwnTileDropMap() { }
    public CellCoord? Step(CellCoord from, int rotation) => rotation is >= 0 and <= 7 ? null : from;
    public DropPath Path(CellCoord from, CellCoord to, DropOwner owner) => DropPath.None;
    public bool HasCritter(CellCoord cell) => false;
}
