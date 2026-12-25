using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>ARC-DEV-4726: what the round's world reads of the shown map, one composition for the viewer and the quest kit.</summary>
public static class AreaRoundScan
{
    /// <summary>The shown map's critters in scan order: the hero, the map's NPCs at their stored cells (less what the session destroyed
    /// or switched off and the companions away), the critters the session created that stand on it, and the companions here at their live cells.</summary>
    public static IReadOnlyList<AreaScanCritter> Critters(AreaGridSession grid, AreaInventoryMap? map, IReadOnlySet<AreaObjectKey> removed, AreaCompanionGroup? group,
        AreaAiHost? ai, AreaSectorEntries entries)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(removed);
        var hero = grid.Chart.ToWorld(grid.State.CommittedCell);
        var cells = new Dictionary<string, CellCoord>(StringComparer.Ordinal);
        var npcs = new List<(string Entity, AreaObjectKey Key)>();
        var loaded = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var (entity, cell, key) in Companions(grid, group))
        {
            cells[entity] = cell;
            npcs.Add((entity, key));
        }
        if (map is not null)
            foreach (var holder in map.Seed.Holders)
            {
                if (holder.Kind != SessionHolderKind.Npc || cells.ContainsKey(holder.Entity) || !map.TryGetRow(holder.Entity, out var row)
                    || removed.Contains(row.Key) || group?.Absent.Contains(row.Key) == true || row.WorldX is not { } x || row.WorldY is not { } y) continue;
                // ARC-WORLD-092: an NPC the AI walked stands where it is now.
                CellCoord home = new(checked((int)x), checked((int)y)), cell = ai?.Movers.CellOf(holder.Entity, home) ?? home;
                cells[holder.Entity] = cell;
                loaded[holder.Entity] = entries.OfLoaded(holder.Entity, cell, home); // ARC-MAGIC-5646: one the record has not seen has the entry the vicinity gives it; a reading writes nothing
                npcs.Add((holder.Entity, row.Key));
            }
        var listed = AreaCombatScan.Critters(npcs, new(checked((int)hero.X), checked((int)hero.Y)), entity => cells.TryGetValue(entity, out var cell) ? cell : null, entries);
        var created = Created(map, cells, group, ai, entries);
        return AreaCombatScan.Order([.. created, .. listed.Select(c => c.Combatant.Entity is { } entity && loaded.TryGetValue(entity, out var entered) ? c with { Entered = entered } : c)]);
    }

    // ARC-MAGIC-5586 (ledger TB13): the critters the session created that stand on the AI host's map, on their cells now, less the destroyed, the switched off and those of the party (the group's alone). They have no map
    // row. The scan (0x440B40) knows no difference: a creation attaches the object to the front of its sector's list (0x4058E0 -> 0x4E3980 -> 0x4E3D30) as a crossing does, and the entry record numbers
    // both (ARC-MAGIC-5646).
    private static List<AreaScanCritter> Created(AreaInventoryMap? map, Dictionary<string, CellCoord> party, AreaCompanionGroup? group, AreaAiHost? ai, AreaSectorEntries entries)
    {
        var created = new List<AreaScanCritter>();
        if (ai is null || map is not null && map.RuntimeMap != ai.Scene.RuntimeMap) return [];
        foreach (var npc in ai.Scene.Npcs)
            if (SessionCreatedObject.Number(npc.Entity, SessionCreatedObject.CritterPrefix) is not null && !party.ContainsKey(npc.Entity) && group?.Absent.Contains(npc.Row.Key) != true
                && !AreaCreatedCritters.Gone(ai.Session, ai.Scene.RuntimeMap, npc.Entity, npc.Row))
                created.Add(new(SessionCombatant.Critter(npc.Entity), ai.Movers.CellOf(npc.Entity, npc.Origin), entries.Of(npc.Entity), null));
        return created;
    }

    /// <summary>The companions of the shown map at their live world cells.</summary>
    public static IEnumerable<(string Entity, CellCoord World, AreaObjectKey Key)> Companions(AreaGridSession grid, AreaCompanionGroup? group)
    {
        ArgumentNullException.ThrowIfNull(grid);
        foreach (var companion in group?.Companions ?? [])
        {
            var world = grid.Chart.ToWorld(companion.Grid.State.CommittedCell);
            yield return (companion.Entity, new(checked((int)world.X), checked((int)world.Y)), companion.Key);
        }
    }

    /// <summary>An NPC's round facts from its stored fields by identity (ARC-DEV-076, MIG3: wherever it stands, no home-map fallback), in its
    /// session life state; null when it has none or the session destroyed or switched it off.</summary>
    public static SessionCombatantFacts? Facts(GameSessionOwner session, AreaCombatHost host, AreaInventoryMap? map, Func<AreaObjectKey, bool> removed, string entity)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(removed);
        if (host.Build(entity).Combat is not { } built || host.Fields(entity) is not { } fields) return null;
        var combat = session.Levelled(built); // ARC-MAGIC-027, ARC-COMBAT-5590: the round's speed under the NPC's effects (Congeal Time, Hasten), over a levelled follower's saved sheet
        if (map is not null && map.TryGetRow(entity, out var row) && removed(row.Key)) return null;
        // ARC-MAGIC-5586: a created critter has no map row, so the session is asked; the resolver may hold it until its next sync.
        if (SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter
            && (session.QueryCreatedObject(entity) is not { } made || AreaCreatedCritters.Gone(session, made.Map.RuntimeMap, entity, fields.Object.Flags))) return null;
        var state = session.QueryLife(combat.Target).View?.Record.State ?? combat.Loaded;
        return AreaCombatWorld.Facts(combat, fields, state);
    }
}
