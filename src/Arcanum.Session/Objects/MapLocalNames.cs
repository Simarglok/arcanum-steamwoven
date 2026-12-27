// smoke zones: as src/Arcanum.Session/Objects/GameSessionObjectLinks.cs
using Arcanum.Simulation.Ai;

namespace Arcanum.Session;

/// <summary>
/// Ledger R5766: a map object with no identity of its own has a name that holds inside its map only, so another map may have another object of that name. The original's handle never names another object, so an NPC's link to such an
/// object, and the lock on such a focus, ends when the NPC travels to another map, in both rule modes.
/// </summary>
public static class MapLocalNames
{
    /// <summary>The start of the name of a mobile map row that has no session entity: its kind and source index follow.</summary>
    public const string RowPrefix = "row:";
    /// <summary>The start of the name of a sector's static object: the sector and its ordinal follow.</summary>
    public const string SectorPrefix = "sector:";

    /// <summary>Whether the object's name holds inside its own map only.</summary>
    public static bool IsLocal(string entity) => entity.StartsWith(RowPrefix, StringComparison.Ordinal) || entity.StartsWith(SectorPrefix, StringComparison.Ordinal);

    /// <summary>The record without its links to the targets <paramref name="gone"/> names; its flags stay.</summary>
    internal static SessionDanger Without(this SessionDanger record, Func<SessionCombatant, bool> gone) => record with
    {
        Focus = record.Focus is { } focus && gone(focus) ? null : record.Focus,
        FleeingFrom = record.FleeingFrom is { } fleeing && gone(fleeing) ? null : record.FleeingFrom,
        HitBy = record.HitBy is { } hitBy && gone(hitBy) ? null : record.HitBy,
        Enemies = record.Enemies.Where(enemy => !gone(enemy)).ToArray(),
    };

    /// <summary>The map <paramref name="opening"/> opens: each of the <paramref name="travelling"/> loses its links to objects named inside the map it comes from.</summary>
    internal static void EndMapLocalLinks(this DangerDomain danger, SessionMapId opening, IReadOnlyCollection<string> travelling)
    {
        static bool Local(SessionCombatant target) => target is { IsHero: false, Entity: { } entity } && IsLocal(entity);
        foreach (var entity in travelling)
        {
            if (!danger.Records.TryGetValue(entity, out var holder) || !danger.LinkMaps.TryGetValue(entity, out var at) || at == opening) continue;
            var next = holder.Without(Local);
            if (holder.Focus is not null && next.Focus is null) next = next with { Flags = next.Flags & ~DangerFlags.TargetLocked };
            // The links that remain were written on the old map: they keep it (ApplyOpenMapLinkRule judges them when that map opens again).
            if (!next.SameAs(holder)) danger.PutRestored(next, DangerDomain.HasLinks(next) ? at : null);
        }
    }
}
