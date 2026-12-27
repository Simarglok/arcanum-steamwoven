using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

/// <summary>One thing a decided best-items move runs, in the original's order: an item event script (<paramref name="Point"/>), or with <paramref name="Spells"/> the item's spell executor for that event (wear 0x4CB7D0, unwear 0x4CBFC0).</summary>
internal readonly record struct BestPlanEvent(int Point, string Entity, uint Spells = 0);

/// <summary>
/// The item spells of an NPC's best-items wield (0x465170 passes its choice to the wield 0x464AE0, the same for every critter): whether the host's executors run the spells of an item <paramref name="npc"/> holds, the notes of
/// the steps a plan decided, and their run over the session that holds the moves, with the NPC as the holder. Without <paramref name="triggers"/> no item with item spells moves.
/// </summary>
internal sealed class NpcWieldSpells(ISessionItemTriggers? triggers, string npc)
{
    /// <summary>The most executor steps one slot's moves take: a moved ring and the occupant leave and, refused, both go back.</summary>
    internal const int MostSteps = 4;

    internal bool Run => triggers is not null;

    /// <summary>Whether the executors know <paramref name="entity"/> as the NPC's.</summary>
    internal bool Knows(string entity) => triggers?.Supports(entity, npc) == true;

    internal void Note(List<BestPlanEvent> events, uint eventMask, string entity, SessionWearableItem facts)
    {
        if (Run && facts.HasItemSpells) events.Add(new(0, entity, eventMask));
    }

    /// <summary>Runs what the moves of one slot decided, one after the other: the scripts through <paramref name="script"/>, the item spells through the executors, <paramref name="alive"/> after each. True when an executor ran, which may have
    /// changed the values the next choice reads.</summary>
    internal bool RunAll(IReadOnlyList<BestPlanEvent> events, Action<int, string> script, Action alive)
    {
        var fired = false;
        foreach (var (point, entity, spells) in events)
        {
            if (spells == 0) { script(point, entity); continue; }
            if (spells == ItemSpellTriggerRules.Unwear) triggers!.Withdraw(spells, entity, npc);
            else triggers!.Fire(spells, entity, npc);
            alive();
            fired = true;
        }
        return fired;
    }
}
