using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-AI-1622, ARC-DEV-4527: the body templates of the shown map's NPCs without a dialog that the hero leads (a Dominate Will target, an NPC a companion leads). The set is kept while the map is
/// shown (one that left the party stays a free companion of the group and is not put back on its T0 cell by a rebuild). One owner per map load; the viewer and the quest kit build through it.
/// </summary>
public sealed class AreaLedMapNpcBodies
{
    // Seeded from the companion cells the session recorded on the map, so a load or a return finds the same set.
    private (ObjectMark Session, int Map, HashSet<string> Entities)? _ever;

    /// <summary>ARC-DEV-4738: releases the session the set was built over. A host calls it when that session is replaced (a load); the next <see cref="Entities"/> seeds the set from the session it is given.</summary>
    public void Forget() => _ever = null;

    /// <summary>The NPCs of the shown map's rows that the hero leads or has led and that no dialog speaker or template (<paramref name="covered"/>) of the map covers.</summary>
    public IReadOnlySet<string> Entities(GameSessionOwner session, int map, AreaInventoryMap? rows, IEnumerable<string> covered)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(covered);
        if (rows is null) return new HashSet<string>(StringComparer.Ordinal);
        var own = covered.ToHashSet(StringComparer.Ordinal);
        if (_ever is not { } ever || !ReferenceEquals(ever.Session, ObjectMark.Of(session)) || ever.Map != map)
        {
            // ARC-WORLD-5729: one that stands, or lies dead, on another map is held too, so the group keeps its stored body out of this map.
            var seeded = session.QueryMapChanges(new SessionMapId(map))
                .Where(c => c.Key.Scope == MapChangeScope.Entity && c.Key.Property is AreaCompanionPlacement.Property or AreaCompanionPlacement.MapProperty && c.Key.Entity is not null)
                .Select(c => c.Key.Entity!).ToHashSet(StringComparer.Ordinal);
            _ever = ever = (ObjectMark.Of(session), map, seeded);
        }
        foreach (var follower in session.QueryParty().Followers.Select(f => f.Entity))
            if (session.QueryCompanion(follower).Standing != CompanionStanding.Free) ever.Entities.Add(follower);
        // ARC-WORLD-2132: a map NPC that a companion of the hero leads is in the follower tree the change of place's move list walks (0x4D3760): it has a body of the group too, so it travels with the hero.
        foreach (var follower in AreaLedMapNpcs.HeroTree(session)) ever.Entities.Add(follower);
        return ever.Entities.Where(entity => !own.Contains(entity) && SessionCreatedObject.KindOf(entity) != SessionCreatedKind.Critter && rows.TryGetRow(entity, out var row) && row.Type == 16)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// What a host compares each frame to know that the group has to be built again: every entity with its standing in the party. The set alone is not enough (ARC-AI-6676): it keeps an NPC that left,
    /// which a rebuild leaves out of the group (<see cref="AreaCompanionPlacement.Included"/>), so its second join would change nothing. Following and waiting read the same: both are in the group.
    /// </summary>
    public static string Signature(GameSessionOwner session, IEnumerable<string> entities)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(entities);
        return string.Join(",", entities.Order(StringComparer.Ordinal).Select(entity => session.QueryCompanion(entity).Standing == CompanionStanding.Free ? entity + " free" : entity));
    }

    /// <summary>The body templates of <paramref name="entities"/> from their rows, stood where the AI host last walked them; an entity whose row or facts do not read gets none and is named on <paramref name="log"/>.</summary>
    public static IReadOnlyList<AreaCompanionTemplate> Templates(GameSessionOwner session, AreaLoadResult area, IReadOnlySet<string> entities,
        Func<AreaSpeaker, AreaCompanionFacts?> facts, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(area); ArgumentNullException.ThrowIfNull(entities); ArgumentNullException.ThrowIfNull(log);
        var templates = AreaCompanionTemplate.ForLedMapNpcs(area.Snapshot.Objects, area.Snapshot.Visuals, entities, area.Plan, area.Plan.Chart, new(area.Snapshot.RuntimeMap), facts);
        // Where the AI host last stood an NPC it walked is where the group starts it (not the T0 cell of its row).
        foreach (var template in templates)
            if (AreaCompanionPlacement.SeedFromNpcPlace(session, template, new(area.Snapshot.RuntimeMap)) is var failure && failure != GameSessionFailure.None)
                log($"ARC-AI-1622 led-map-npc entity={template.Entity} place not seeded ({failure})");
        foreach (var missing in entities.Where(e => templates.All(t => t.Entity != e)))
            log($"ARC-AI-1622 led-map-npc entity={missing} has no body template (its AI row or fields do not read; the scene drawing nothing for it does not stop one since ARC-WORLD-2177)");
        return templates;
    }
}
