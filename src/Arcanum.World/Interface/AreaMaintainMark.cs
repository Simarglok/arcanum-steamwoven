using Arcanum.Data.Area;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// Ledger MB6 (0x57C3F0 with the hovered-object setter 0x43C270): the object the pointer's visit to a maintain slot marks on the map: the
/// critter gets the hover's rings, a door, container, scenery or item its second draw. No text names it. Leaving the slot keeps the mark (0x54DC80); it goes
/// when the pointer meets the world view (0x553A70) or something else becomes the hovered object.
/// </summary>
public sealed class AreaMaintainMark
{
    /// <summary>The key of the marked body, or null.</summary>
    public AreaObjectKey? Key { get; private set; }

    public void Clear() => Key = null;

    /// <summary>Marks <paramref name="entity"/>, the cast's id of an object. Null (a slot that shows no run) keeps the mark; an object the map does not draw marks nothing.</summary>
    /// <param name="hero">The key the hero's body is drawn under.</param>
    /// <param name="drawn">The bodies drawn under a key of the view's own (a dropped or made item, a created object), by key.</param>
    /// <param name="row">The map row of a cast's id.</param>
    public void Mark(string? entity, AreaObjectKey hero, IEnumerable<(AreaObjectKey Key, string Entity)> drawn, Func<string, AreaObjectRecord?> row)
    {
        ArgumentNullException.ThrowIfNull(drawn);
        ArgumentNullException.ThrowIfNull(row);
        if (entity is null) return;
        if (entity == SessionSpellCaster.Hero) { Key = hero; return; }
        foreach (var body in drawn)
            if (body.Entity == entity) { Key = body.Key; return; }
        Key = row(entity)?.Key;
    }
}
