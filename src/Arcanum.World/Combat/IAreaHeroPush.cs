// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-DEV-287 (MIG13 tail T6): what the knockback needs of the hero's body, which is the viewer's movement runtime (the hero has no mover in the AI host). Goal 43 pushes a player character through the ordinary move
/// 0x43E770: the location and the pixel offsets only (goal-table.md Tail T6), so the push is a relocation onto each tile of the line, the facing kept, and the tile's entry events are the viewer's.
/// </summary>
public interface IAreaHeroPush
{
    /// <summary>The rotation 0..7 the hero's art shows now (a push from its own tile sends it backward).</summary>
    int Rotation { get; }
    /// <summary>Puts the hero on the world tile <paramref name="tile"/> at once, its facing kept, and tells the viewer what the original's move does there (the tile's jump point and script, the view left where it is); false when the body refuses it.</summary>
    bool Slide(CellCoord tile);
    /// <summary>ARC-COMBAT-5524: as <see cref="Slide"/>, for the one relocation of a fast walk (0x42E9B0): the hero then faces <paramref name="facing"/>. False when the body refuses it.</summary>
    bool Jump(CellCoord tile, NeighborDirection facing) => false;
    /// <summary>Breaks off the hero's window jump under way: the hero stands on the tile it is on (<see cref="AreaAiMovers.BreakJump"/>); false when none is.</summary>
    bool BreakJump() => false;
    /// <summary>ARC-RENDER-5593: a push of the hero was cut half way: <paramref name="offset"/> is added to its pixel offset (<see cref="AreaAiHost.PushInterrupted"/>).</summary>
    void LeaveOffCentre((int X, int Y) offset) { }
    /// <summary>ARC-WORLD-5698: the hero stands off its tile's centre (its pixel offset is not 0, 0).</summary>
    bool OffCentre => false;
    /// <summary>ARC-RENDER-5593: writes the hero's pixel offset 0, 0 (<see cref="IAiGoalWorld.CentreOnTile"/>).</summary>
    void Centre() { }
}
