using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>One object that may have changed its place: the hero, a companion, an NPC or a created critter of the shown map.</summary>
/// <param name="Entity">The object.</param>
/// <param name="Cell">The world cell it stands on now.</param>
/// <param name="Placed">The world cell its map data put it on, where the flag the data stores holds until it moves; null for an object that was placed here (the hero, a created critter, a companion of another map).</param>
public readonly record struct WadingObject(string Entity, CellCoord Cell, CellCoord? Placed);

/// <summary>
/// The wading part of the location notification (0x444270): an object that comes to a sinkable tile begins to wade, one that comes to another tile stops. The original asks at every change of tile (a step, a push, a
/// teleport, a creation, the arrival on another map) and never at the load of a map, so an NPC its map data put into the water dry stays so until it moves. This looks at the places of the shown map's objects each
/// frame and asks for those whose tile is another one than at the last look, whatever moved them. The flag stands in the session's written object flags, which a save holds. Caller-serialized.
/// </summary>
public sealed class AreaWading
{
    /// <summary>The object flag (<c>obj_f_flags</c>) of an object whose wading no tile changes.</summary>
    public const uint KeepsWading = 0x4000000;

    private readonly Dictionary<string, CellCoord> _last = new(StringComparer.Ordinal);
    private (ObjectMark Session, int Map)? _shown;

    /// <summary>
    /// Writes the wading flag of every one of <paramref name="objects"/> that changed its tile since the last call; true when one began or stopped wading.
    /// </summary>
    /// <param name="stored">The object flags an object's data stores, asked for one that changed its tile.</param>
    /// <param name="sinkable">Whether a tile is sinkable (0x4D71A0); null while it is not loaded: the object is asked again at the next look.</param>
    [OriginalFunction(0x444270, OriginalFunctionScope.Partial)]
    public bool Follow(GameSessionOwner session, int map, IEnumerable<WadingObject> objects, Func<string, uint> stored, Func<CellCoord, bool?> sinkable)
    {
        ArgumentNullException.ThrowIfNull(session); ArgumentNullException.ThrowIfNull(objects); ArgumentNullException.ThrowIfNull(stored); ArgumentNullException.ThrowIfNull(sinkable);
        var shown = (ObjectMark.Of(session), map);
        if (_shown != shown) { _last.Clear(); _shown = shown; }
        var changed = false;
        foreach (var it in objects)
        {
            if (_last.TryGetValue(it.Entity, out var last) ? last == it.Cell : it.Placed == it.Cell) { _last[it.Entity] = it.Cell; continue; }
            if (sinkable(it.Cell) is not { } wet) continue;
            _last[it.Entity] = it.Cell;
            var data = stored(it.Entity);
            if (Next(AreaObjectFlags.Of(session, it.Entity, data), wet) is not { } wades) continue;
            changed |= session.WriteObjectFlag(session.Version, it.Entity, SessionObjectFlagField.Object, unchecked((int)AreaOverlayPartRules.Wading), wades,
                (data & AreaOverlayPartRules.Wading) != 0).Disposition == GameSessionDisposition.Changed;
        }
        return changed;
    }

    /// <summary>What the wading flag becomes for an object with these flags that comes to a tile: true or false, null when it stays. Walking on water does not matter here: it only hides the wading while it lasts.</summary>
    public static bool? Next(uint flags, bool sinkable) =>
        (flags & KeepsWading) != 0 || (flags & AreaOverlayPartRules.Wading) != 0 == sinkable ? null : sinkable;

    /// <summary>The objects of the shown map whose place the hosts hold: the hero, the companions, the NPCs the AI moved and the created critters. An NPC that never moved is not among them: it stands where its data put it.</summary>
    public static IEnumerable<WadingObject> Of(GameSessionOwner session, int map, CellCoord? hero, AreaCompanionGroup? companions, AreaAiMovers? movers, long nowMs)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (hero is { } at) yield return new(SessionSpellCaster.Hero, at, null);
        var led = new HashSet<string>(StringComparer.Ordinal);
        foreach (var companion in companions?.Companions ?? [])
        {
            led.Add(companion.Entity);
            if (AreaBodyStand.Moved(companion.Entity, companions, movers, nowMs) is not { } stand) continue;
            var row = companion.Speaker.Row;
            yield return new(companion.Entity, Cell(stand.CellX, stand.CellY),
                companion.Template.Home.RuntimeMap == map && row.WorldX is { } x && row.WorldY is { } y ? Cell(x, y) : null);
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
