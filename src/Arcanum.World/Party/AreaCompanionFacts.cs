using System.Collections.ObjectModel;
using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.Simulation.Party;

namespace Arcanum.World;

/// <summary>
/// Measured follow inputs of one area NPC (ARC-RES-026): the NPC is matched by prototype and dialog script, and
/// <see cref="Thresholds"/>, <see cref="Level"/> and <see cref="Alignment"/> are its T0 values. <see cref="WaitIndex"/> is its wait
/// field (300), the index of its wait timer (ARC-WORLD-045).
/// </summary>
public sealed record AreaCompanionFacts(int Prototype, int ScriptId, FollowThresholds Thresholds, int Level, int Alignment, int WaitIndex)
{
    /// <summary>ARC-MAGIC-1642: the effect modifiers of stat 17 the <see cref="Level"/> was built with (<see cref="AreaCompanionData.Facts"/>), laid over a written base level by <see cref="AreaWrittenCritterFields.Refresh"/>.</summary>
    public IReadOnlyList<Arcanum.Simulation.Character.EffectModifier> LevelModifiers { get; init; } = [];

    /// <summary>ARC-MAGIC-1642: the effect modifiers of stat 19 the <see cref="Alignment"/> was built with, laid over a written base alignment.</summary>
    public IReadOnlyList<Arcanum.Simulation.Character.EffectModifier> AlignmentModifiers { get; init; } = [];

    /// <summary>ARC-WORLD-5119: the stored level and alignment under the modifiers above, the base the session's live effect list is laid over; null for measured facts, which carry no base.</summary>
    public int? StoredLevel { get; init; }
    public int? StoredAlignment { get; init; }
}
