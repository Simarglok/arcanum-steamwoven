using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-AI-1622, ARC-DEV-4527: the body templates of the shown map's NPCs without a dialog that the hero leads (a Dominate Will target, an NPC a companion leads). The set is kept while the map is
/// shown (one that left the party stays a free companion of the group and is not put back on its T0 cell by a rebuild). One owner per map load; the viewer and the quest kit build through it.
/// It also tells its host each frame whether the companion group has to be built again (<see cref="Changed"/>): for these NPCs and for the map's dialog NPCs, whose templates the host has already.
/// </summary>
public sealed class AreaLedMapNpcBodies
{
    // Seeded from the companion cells the session recorded on the map, so a load or a return finds the same set.
    private (ObjectMark Session, int Map, HashSet<string> Entities)? _ever;

    /// <summary>ARC-DEV-4738: releases the session the set was built over. A host calls it when that session is replaced (a load); the next <see cref="Entities"/> seeds the set from the session it is given.</summary>
    public void Forget() { _ever = null; _looked = null; _built = null; }

    // The party as Changed last looked at it: marks, so a replaced session, map or template list is not held. The same look again is no change.
    private readonly record struct Look(ObjectMark Session, long Party, int Map, ObjectMark? Rows, ObjectMark Own, bool Talking);
    private Look? _looked;

    // What the group was last built for: the led NPCs without a dialog (Signature) and the dialog NPCs in the party.
    private (ObjectMark Session, int Map, string Led, string Speaking)? _built;

    /// <summary>
    /// Whether the companion group has to be built again, asked by a host in each frame: an NPC of the map joined or left the party (a Dominate Will cast or its end, a script) since <see cref="Built"/>.
    /// A yes is given once: the host builds. A dialog NPC's join or leave waits while a dialog is open (<paramref name="talking"/>), whose end builds the group itself. Without a change of the party
    /// since the last question it answers from <see cref="GameSessionOwner.PartyRevision"/> alone and allocates nothing.
    /// </summary>
    /// <param name="own">The body templates of the shown map's dialog NPCs.</param>
    /// <param name="led">Reads the host's <see cref="Entities"/>; asked only when the party changed.</param>
    public bool Changed(GameSessionOwner session, int map, AreaInventoryMap? rows, IReadOnlyList<AreaCompanionTemplate> own, bool talking, Func<GameSessionOwner, IReadOnlySet<string>> led)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(own); ArgumentNullException.ThrowIfNull(led);
        var look = new Look(ObjectMark.Of(session), session.PartyRevision, map, ObjectMark.Of(rows), ObjectMark.Of(own), talking);
        if (_looked == look) return false;
        _looked = look;
        var before = _built is { } built && ReferenceEquals(built.Session, look.Session) && built.Map == map ? (built.Led, built.Speaking) : (Led: "", Speaking: "");
        var now = (Led: Signature(session, led(session)), Speaking: Speaking(session, own));
        if (now.Led == before.Led && (talking || now.Speaking == before.Speaking)) return false;
        _built = (look.Session, map, now.Led, now.Speaking);
        return true;
    }

    /// <summary>The host builds the group now, over <paramref name="entities"/> and the dialog NPCs' templates <paramref name="own"/>.</summary>
    public void Built(GameSessionOwner session, int map, IReadOnlySet<string> entities, IReadOnlyList<AreaCompanionTemplate> own)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(entities); ArgumentNullException.ThrowIfNull(own);
        _built = (ObjectMark.Of(session), map, Signature(session, entities), Speaking(session, own));
    }

    // The dialog NPCs in the party; following and waiting read the same, as in Signature.
    private static string Speaking(GameSessionOwner session, IReadOnlyList<AreaCompanionTemplate> own) =>
        string.Join(",", own.Select(t => t.Entity).Where(entity => session.QueryCompanion(entity).Standing != CompanionStanding.Free).Order(StringComparer.Ordinal));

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
        foreach (var follower in session.QueryParty().FollowersWithDead.Select(f => f.Entity))
            if (session.QueryCompanion(follower).Standing != CompanionStanding.Free) ever.Entities.Add(follower);
        // ARC-WORLD-2132: a map NPC that a companion of the hero leads is in the follower tree the change of place's move list walks (0x4D3760): it has a body of the group too, so it travels with the hero.
        foreach (var follower in AreaLedMapNpcs.HeroTree(session)) ever.Entities.Add(follower);
        return ever.Entities.Where(entity => !own.Contains(entity) && SessionCreatedObject.KindOf(entity) != SessionCreatedKind.Critter && rows.TryGetRow(entity, out var row) && row.Type == 16)
            .ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// What <see cref="Changed"/> compares to know that the group has to be built again: every entity with its standing in the party. The set alone is not enough (ARC-AI-6676): it keeps an NPC that left,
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
        var visiting = SeedFromOutside(session, area.Snapshot, entities, log);
        foreach (var missing in entities.Where(e => !visiting.Contains(e) && templates.All(t => t.Entity != e)))
            log($"ARC-AI-1622 led-map-npc entity={missing} has no body template (its AI row or fields do not read; the scene drawing nothing for it does not stop one since ARC-WORLD-2177)");
        return templates;
    }

    // One whose first cell is in the sectors around the window (AreaOutsideBodies) has no body in the scene's plan. It joins as a companion of another window stands here: with the cell it stands on and the one it is stored at
    // recorded, the group reads its body from the window of its first cell (AreaVisitors.Here), now and after a load. Returns those that are recorded so.
    private static HashSet<string> SeedFromOutside(GameSessionOwner session, AreaSnapshot snapshot, IReadOnlySet<string> entities, Action<string> log)
    {
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var map = new SessionMapId(snapshot.RuntimeMap);
        foreach (var row in entities.Count == 0 ? [] : snapshot.Objects)
        {
            if (row is not { Type: 16, Scope: AreaScope.Context, WorldX: { } x, WorldY: { } y }) continue;
            var entity = AreaConversationState.EntityId(row);
            if (!entities.Contains(entity)) continue;
            var where = AreaCompanionPlacement.Where(session, map, entity);
            if (where.Error is null && where.Map == map && where.Placement is null && session.QueryNpcPlace(entity) is { } place && place.Map == map && session.QueryCompanion(entity).Standing != CompanionStanding.Free)
            {
                var stored = new CellCoord(checked((int)x), checked((int)y));
                var result = session.ApplyChanges(session.Version, null, AreaCompanionPlacement.Edits(entity, map, stored, map, place.World, place.Facing));
                if (result.Disposition == GameSessionDisposition.Rejected) { log($"ARC-RENDER-6791 led-map-npc entity={entity} place not seeded ({result.Failure})"); continue; }
                where = AreaCompanionPlacement.Where(session, map, entity);
            }
            if (where.Placement is not null) visiting.Add(entity);
        }
        return visiting;
    }
}
