// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-115: the companions of the shown map as the AI host runs them (ARC-WORLD-119: whether the hero leads them or they are
/// free, released or cursed: the removal leaves no mark but the null leader, which the AI's follower branches read, FO20). A companion stands where its own walk put it (the
/// scene's <see cref="AreaAiSharedPorts.Companions"/> answers its cell); the host's step and turn of one go through the viewer's walk of
/// that companion, which follows nothing else while the host holds it (<see cref="AreaAiHost.Holds"/>).
/// </summary>
public interface IAreaAiFollowers
{
    /// <summary>The companions standing on the map: their session entity, T0 row and home map data's world cell.</summary>
    IReadOnlyList<AreaAiNpc> Npcs { get; }
    /// <summary>Walks the companion one step onto the world cell <paramref name="next"/> (a neighbour of its cell); false when its walk
    /// refuses it. With <paramref name="passesCritters"/> (ARC-AI-3908) that one step is admitted past living critters.</summary>
    bool Step(string entity, CellCoord next, bool running, bool sneaking = false, bool passesCritters = false);
    /// <summary>The world cell whose centre the companion's body is on its way to; null when it stands or is not here.</summary>
    CellCoord? StepEnd(string entity) => null;
    /// <summary>The milliseconds the companion's body still needs to the centre its step under way ends at; 0 when it stands.</summary>
    int StepRest(string entity) => 0;
    /// <summary>Walks the companion's body to the centre its step under way ends at, where it may slip (<see cref="AreaGridSession.Slips"/>), and lets the next step begin at that very time. False while the body is
    /// still on its way to the tile last given: it was not driven since, or takes one more step to it.</summary>
    bool EndStep(string entity) => true;
    /// <summary>Turns the companion toward the world cell <paramref name="toward"/>.</summary>
    void Face(string entity, CellCoord toward);
    /// <summary>ARC-DEV-105 (MIG9 S5): moves the companion onto the world cell <paramref name="cell"/> at once (the follower catch-up, 0x4AD4D0);
    /// false when it is not here or its walk refuses the cell. A follower source without the move refuses it.</summary>
    bool Jump(string entity, CellCoord cell) => false;
    /// <summary>ARC-COMBAT-5628: as <see cref="Jump(string, CellCoord)"/>, the companion then facing <paramref name="facing"/> (a fast walk of a round).</summary>
    bool Jump(string entity, CellCoord cell, NeighborDirection facing) => Jump(entity, cell);
    /// <summary>ARC-RENDER-5384: moves the companion as <see cref="Jump"/> does for a push, which keeps its pixel offset (0x42FA50, ledger WO9).</summary>
    bool Push(string entity, CellCoord cell) => Jump(entity, cell);
    /// <summary>Moves the companion to a world cell of this map outside the loaded window: the session records it there and its body leaves the group (<see cref="AreaCompanionGroup.SendBeyond"/>). False when it is not here.</summary>
    bool SendBeyond(GameSessionOwner session, string entity, CellCoord cell) => false;
    /// <summary>Breaks off the companion's window jump under way: it stands on the tile it is on (<see cref="AreaAiMovers.BreakJump"/>); false when none is.</summary>
    bool BreakJump(string entity) => false;
    /// <summary>Ends the companion's own walk (after its leader or to an ordered tile) as a round's start does; a started step still ends at its cell's centre.</summary>
    void EndWalk(string entity) { }
    /// <summary>ARC-RENDER-5384: writes the companion's pixel offset 0, 0 (<see cref="IAiGoalWorld.CentreOnTile"/>).</summary>
    void Centre(string entity) { }
    /// <summary>ARC-RENDER-5551: a push of the companion was cut half way: <paramref name="offset"/> is added to its pixel offset (<see cref="AreaAiHost.PushInterrupted"/>).</summary>
    void LeaveOffCentre(string entity, (int X, int Y) offset) { }
    /// <summary>ARC-RENDER-5384: the companion's pixel offset and facing, for the planner's forced first step; null for one that is not here.</summary>
    ((int X, int Y) Offset, NeighborDirection Facing)? Stance(string entity) => null;
}
