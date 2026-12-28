using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>One object that may have changed its place: the hero, a companion, an NPC or a created critter of the shown map.</summary>
/// <param name="Entity">The object.</param>
/// <param name="Cell">The world cell it stands on now.</param>
/// <param name="Placed">The world cell its map data put it on, where the flag the data stores holds until it moves; null for an object that was placed here (the hero, a created critter, a companion of another map).</param>
public readonly record struct WadingObject(string Entity, CellCoord Cell, CellCoord? Placed);

/// <summary>
/// The wading part of the location notification (0x444270): an object that comes to a sinkable tile begins to wade, one that comes to another tile stops. The original asks at every change of tile (a step, a push, a
/// teleport, a creation, the arrival on another map) and never at the load of a map, so an NPC its map data put into the water dry stays so until it moves. One that moved, was written and is put back on that tile
/// (a dismissed follower sent home, a wake-up at its standpoint) is asked there again. This looks at the places of the shown map's objects each
/// frame and asks for those whose tile is another one than at the last look, whatever moved them. The flag stands in the session's written object flags, which a save holds. Caller-serialized.
/// </summary>
public sealed class AreaWading
{
    /// <summary>The object flag (<c>obj_f_flags</c>) of an object whose wading no tile changes.</summary>
    public const uint KeepsWading = 0x4000000;

    private readonly Dictionary<string, (CellCoord Cell, long Look)> _last = new(StringComparer.Ordinal);
    // The objects whose wading the session holds as a change over their data: they moved once, wherever they stand now.
    private readonly HashSet<string> _written = new(StringComparer.Ordinal);
    private long _look;
    private (ObjectMark Session, int Map)? _shown;

    /// <summary>
    /// Writes the wading flag of every one of <paramref name="objects"/> that changed its tile since the last call; true when one began or stopped wading.
    /// </summary>
    /// <param name="stored">The object flags an object's data stores, asked for one that changed its tile.</param>
    /// <param name="sinkable">Whether a tile is sinkable (0x4D71A0); null while it is not loaded: the object is asked again at the next look.</param>
    /// <param name="stands">Where an object of the shown map stands that <paramref name="objects"/> does not name (an NPC no longer moved: the tile of its data), asked for one whose wading was written; null when it is not here.</param>
    public bool Follow(GameSessionOwner session, int map, IEnumerable<WadingObject> objects, Func<string, uint> stored, Func<CellCoord, bool?> sinkable, Func<string, CellCoord?>? stands = null)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(objects); ArgumentNullException.ThrowIfNull(stored); ArgumentNullException.ThrowIfNull(sinkable);
        var shown = (ObjectMark.Of(session), map);
        if (_shown != shown)
        {
            _last.Clear(); _written.Clear(); _shown = shown;
            foreach (var record in session.QueryAllObjectFlags()) if (Written(record.Flags)) _written.Add(record.Entity);
        }
        _look++;
        var changed = false;
        foreach (var it in objects) changed |= Look(session, it, stored, sinkable);
        if (stands is null) return changed;
        foreach (var entity in _written.Where(e => !_last.TryGetValue(e, out var last) || last.Look != _look).ToArray())
            if (stands(entity) is { } cell) changed |= Look(session, new(entity, cell, cell), stored, sinkable);
        return changed;
    }

    private bool Look(GameSessionOwner session, WadingObject it, Func<string, uint> stored, Func<CellCoord, bool?> sinkable)
    {
        if (_last.TryGetValue(it.Entity, out var last) ? last.Cell == it.Cell : it.Placed == it.Cell && !_written.Contains(it.Entity)) { _last[it.Entity] = (it.Cell, _look); return false; }
        if (sinkable(it.Cell) is not { } wet) return false;
        _last[it.Entity] = (it.Cell, _look);
        var data = stored(it.Entity);
        var changed = Next(AreaObjectFlags.Of(session, it.Entity, data), wet) is { } wades
            && session.WriteObjectFlag(session.Version, it.Entity, SessionObjectFlagField.Object, unchecked((int)AreaOverlayPartRules.Wading), wades,
                (data & AreaOverlayPartRules.Wading) != 0).Disposition == GameSessionDisposition.Changed;
        if (Written(session.QueryObjectFlags(it.Entity))) _written.Add(it.Entity); else _written.Remove(it.Entity);
        return changed;
    }

    private static bool Written(SessionObjectFlags flags) => ((flags.ObjectSet | flags.ObjectCleared) & unchecked((int)AreaOverlayPartRules.Wading)) != 0;

    /// <summary>What the wading flag becomes for an object with these flags that comes to a tile: true or false, null when it stays. Walking on water does not matter here: it only hides the wading while it lasts.</summary>
    public static bool? Next(uint flags, bool sinkable) =>
        (flags & KeepsWading) != 0 || (flags & AreaOverlayPartRules.Wading) != 0 == sinkable ? null : sinkable;

    /// <summary>
    /// The body of an object without a kept flag of its own (an item that came to lie on this tile, a junk pile, a pool of blood or a scenery made here, a projectile over it) as the location notification leaves it: in the water or not by the tile alone.
    /// Nothing but the drawing reads an item's flag (ledger R6282-6), so the session keeps none for it: the place answers it anew.
    /// </summary>
    /// <param name="data">The object flags the object's data stores.</param>
    /// <param name="sinkable">Whether the tile it came to is sinkable; null while that is unknown: the flag of the data holds.</param>
    public static AreaDrawCommand Lying(AreaDrawCommand command, uint data, bool? sinkable)
    {
        var flags = sinkable is not { } wet || Next(data, wet) is not { } wades ? data
            : wades ? data | AreaOverlayPartRules.Wading : data & ~AreaOverlayPartRules.Wading;
        return AreaBodyStyleRules.Sink(command, AreaOverlayPartRules.Wades(flags));
    }

    /// <summary>
    /// The object flags the effects on an object without a kept wading flag are placed by (<see cref="AreaOverlayPartRules.PlacePart"/>): the object draw (0x43B390) reads the flags once for the body and all its parts, so an effect is in the water
    /// exactly when the drawn body is.
    /// </summary>
    /// <param name="flags">The object flags the data and the session hold.</param>
    /// <param name="drawn">The body as it is drawn now (<see cref="Lying"/>); null when nothing of it is drawn: the flags hold.</param>
    public static uint OfDrawn(uint flags, AreaDrawCommand? drawn) => drawn is null ? flags
        : (flags & ~(AreaOverlayPartRules.Wading | AreaOverlayPartRules.WalksOnWater)) | (drawn.Sunk ? AreaOverlayPartRules.Wading : 0);

    /// <summary>The objects of the shown map whose place the hosts hold: the hero, the companions, the NPCs the AI moved and the created critters. An NPC no mover holds is not among them: it stands where its data put it.</summary>
    public static IEnumerable<WadingObject> Of(GameSessionOwner session, int map, CellCoord? hero, AreaCompanionGroup? companions, AreaAiMovers? movers, long nowMs)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (hero is { } at) yield return new(SessionSpellCaster.Hero, at, null);
        var led = new HashSet<string>(StringComparer.Ordinal);
        foreach (var companion in companions?.Companions ?? [])
        {
            led.Add(companion.Entity);
            if (AreaBodyStand.Moved(companion.Entity, companions, movers, nowMs) is not { } stand) continue;
            var row = companion.Speaker.Row; // a created one's row holds where the session put it, not a place of map data
            yield return new(companion.Entity, Cell(stand.CellX, stand.CellY),
                !companion.Template.Created && companion.Template.Home.RuntimeMap == map && row.WorldX is { } x && row.WorldY is { } y ? Cell(x, y) : null);
        }
        // Without the AI host nobody says where the others stand.
        if (movers is null) yield break;
        var made = new HashSet<string>(StringComparer.Ordinal);
        foreach (var critter in session.QueryCreatedObjects(new SessionMapId(map)))
        {
            if (critter.Kind != SessionCreatedKind.Critter || !made.Add(critter.Entity) || led.Contains(critter.Entity)) continue;
            yield return new(critter.Entity, movers.Of(critter.Entity)?.CellAt(nowMs) ?? critter.Cell, null);
        }
        foreach (var mover in movers.All)
            if (!led.Contains(mover.Entity) && !made.Contains(mover.Entity)) yield return new(mover.Entity, mover.CellAt(nowMs), mover.Origin);
    }

    private static CellCoord Cell(long x, long y) => new(checked((int)x), checked((int)y));
}
