// smoke zones: as src/Arcanum.World/Ai/AreaAiHost.cs
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-TECHNOLOGY-1619: an object other than a critter as the hostility rules read it (the original's object type and flags): its type (0 wall, 1 portal, 2 container, 3 scenery, 17 trap object and so on), the world tile it stands on and
/// the object flags 0x1 destroyed, 0x2 off, 0x100 don't draw and 0x400000 invulnerable, and 0x43F630's busted state.
/// </summary>
public sealed record AreaAiObjectFacts(int Type, CellCoord Cell)
{
    public bool Destroyed { get; init; }
    public bool Off { get; init; }
    public bool DontDraw { get; init; }
    public bool Invulnerable { get; init; }
    public bool Busted { get; init; }
    /// <summary>ARC-AI-1756 (0x42B9C0 node 5): the object's current art id (field 1), which the attack animation's height and animation tests read; 0 where the viewer reads none.</summary>
    public uint Art { get; init; }
    /// <summary>ARC-AI-1756 (0x42B9C0 node 5): the object flags (field 0x13) whose bit 0x80 (shrunk) picks the low attack.</summary>
    public uint Flags { get; init; }
}
