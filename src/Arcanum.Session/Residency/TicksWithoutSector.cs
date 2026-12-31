using Arcanum.Simulation.Events;

namespace Arcanum.Session;

/// <summary>
/// The AI ticks that find the new, empty sector cache of an opened map (ledger R6846-5). The original saves no AI event and its map open starts none (RL16, RL17): an NPC ticks again when its sector is loaded. The session keeps the
/// ticks over a load (OQ2), so they end here; the fold of a sector's load gives its NPCs their next one. Else the tick of an encounter creature whose sector the load does not fetch would come due and destroy it.
/// </summary>
internal static class TicksWithoutSector
{
    /// <summary>
    /// Ends them and says whether there were any. One the hero leads keeps its tick, whose far path brings it to him; an encounter creature he leads does not: the far path refuses one that waits, is paralysed or lies unconscious,
    /// and would then destroy it. <paramref name="critterFlags"/> answers the critter flags the session wrote.
    /// </summary>
    internal static bool End(GameEventQueue events, SessionMapId map, Func<string, bool> pcLeads, Func<string, int> critterFlags) =>
        events.RemoveAll(SessionEventKinds.AiTick, e => e.ScopeMap == map.RuntimeMap && e.Payload.Entities[0].Code is var npc
            && (!pcLeads(npc) || (critterFlags(npc) & SessionCreatedObject.EncounterCritterFlag) != 0)).Length > 0;
}
