// smoke zones: as src/Arcanum.World/Scripts/AreaUseScriptHost.cs
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>ARC-WORLD-081: one create object a run applied: the prototype number as the script named it, the object it was created next to,
/// and the session's result (<see cref="InventoryMutationResult.Item"/> the new item; none under the Steamwoven limit).</summary>
public sealed record AreaScriptCreation(int Prototype, ScrObjectRef Near, InventoryMutationResult Result)
{
    /// <summary>ARC-DEV-371: the entity of the critter this create object made (null for an item or a creation that made nothing).</summary>
    public string? Critter { get; init; }

    /// <summary>ARC-DEV-371: the cell the critter was put on, where the location notification of its creation (ledger TG9) runs the tile's script.</summary>
    public CellCoord? Cell { get; init; }
}
