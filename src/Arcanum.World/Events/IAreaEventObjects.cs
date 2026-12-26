using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Events;

namespace Arcanum.World;

/// <summary>ARC-WORLD-039: the area objects an event world asks about (<see cref="AreaCombatHost"/> in the viewer): an NPC's
/// life facts and an object's presence in the stored objects. ARC-DEV-076 (MIG3): both by identity, wherever the object stands now
/// (the resolver finds its record); there is no home-map question any more.</summary>
public interface IAreaEventObjects
{
    LifeFacts? Facts(string entity);
    bool HasObject(string entity);
    /// <summary>ARC-WORLD-103: the NPC's combat values from its stored fields (its wearer and best-items chooser), or null.</summary>
    SessionCritterCombat? Critter(string entity) => null;
    /// <summary>ARC-MAGIC-1561: the items the NPC wears now on a map (not broken, not destroyed), or null when the host cannot say (<see cref="AreaCombatHost.Worn(GameSessionOwner, int, string)"/>).</summary>
    IReadOnlyList<AreaNpcWornItem>? Worn(GameSessionOwner session, int runtimeMap, string entity) => null;
    /// <summary>ARC-MAGIC-1568: the NPC's stored base stats (the 28 entries) with the entries a spell wrote laid over them, or null: the strength an NPC's encumbrance timer reads when it fires.</summary>
    IReadOnlyList<int>? StoredStats(string entity) => null;
    /// <summary>ARC-WORLD-5360: the effect list the NPC's data stores (its <see cref="Facts"/> carry none); empty for an NPC without one.</summary>
    IReadOnlyList<SessionEffect> StoredEffects(string entity) => [];
    /// <summary>ARC-AI-5567: the NPC's side of its reaction (<see cref="AreaReactionFacts"/>), or null when the host has no record of it or no session.</summary>
    Arcanum.Simulation.Reaction.ReactionNpcFacts? ReactionFacts(string entity) => null;
}
