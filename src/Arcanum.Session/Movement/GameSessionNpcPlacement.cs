using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// ARC-DEV-094 (MIG7c, TM2, GR10): where a map NPC stands after the AI host walked or turned it, as the object state of its directory entry
/// (the field <see cref="SessionNpcPlacement.Property"/>, a mobile object field of <see cref="ObjectStateVocabulary"/>): the map it was recorded on
/// (the map whose data lists the NPC), the world cell and the facing. An NPC with no record stands where its map data puts it.
/// ARC-RENDER-5384: <see cref="Offset"/> is its pixel offset (object fields 3 and 4 of the original) when the session holds one, null when it does not.
/// </summary>
public readonly record struct SessionNpcPlace(string Entity, SessionMapId Map, CellCoord World, NeighborDirection Facing, (int X, int Y)? Offset = null);

/// <summary>
/// ARC-RENDER-5384 (schema 113): the pixel offset an NPC stands at inside its tile (object fields 3 and 4 of the original, which its object carries into a save), the object field
/// <see cref="Property"/>. The host writes it with the place of an NPC whose map data sets an offset; an NPC without the field stands as before it was saved
/// (the map data's offset on the map data's cell, and for a companion anywhere; none for any other NPC), so a save of an older schema reads as it did.
/// </summary>
public static class SessionNpcOffset
{
    /// <summary>The object field that holds an NPC's pixel offset.</summary>
    public const string Property = "npc.offset";

    /// <summary>The largest offset on either axis the packing holds.</summary>
    public const int Limit = short.MaxValue;

    public static MapChangeKey Key(string entity) => MapChangeKey.ForEntity(entity, Property);

    public static bool Fits((int X, int Y) offset) => Math.Abs((long)offset.X) <= Limit && Math.Abs((long)offset.Y) <= Limit;

    /// <summary>Both axes in one value, so the offset is one atomic field: <c>(x + 32768) &lt;&lt; 16 | (y + 32768)</c>.</summary>
    public static long Encode((int X, int Y) offset) =>
        Fits(offset) ? ((long)(offset.X + 32768) << 16) | (long)(offset.Y + 32768) : throw new ArgumentOutOfRangeException(nameof(offset));

    /// <summary>The offset a value packs, or null for a value outside the packing.</summary>
    public static (int X, int Y)? Decode(long value)
    {
        if (value is < 0 or > uint.MaxValue) return null;
        var offset = ((int)(value >> 16) - 32768, (int)(value & 0xFFFF) - 32768);
        return Fits(offset) ? offset : null;
    }
}

/// <summary>
/// ARC-DEV-094 (MIG7c): the packing and the key of an NPC's recorded place. The cell and the facing are one value, so a placement is one atomic
/// change (the packing is the one of a companion's <c>npc.cell</c>: <c>x &lt;&lt; 32 | y &lt;&lt; 3 | facing</c>, both axes below 2^28). The
/// property is its own, not <c>npc.cell</c>: that one names the companions the roster stands on a map, and a walking resident is no companion.
/// </summary>
public static class SessionNpcPlacement
{
    /// <summary>The object field that holds a map NPC's place (the cell and facing it was left on).</summary>
    public const string Property = "npc.pos";

    /// <summary>The companions' <c>npc.cell</c> value uses the same packing.</summary>
    public const long Axis = 1L << 28;

    /// <summary>Whether a cell and facing fit the packing.</summary>
    public static bool Fits(CellCoord world, NeighborDirection facing) =>
        world.X >= 0 && world.X < Axis && world.Y >= 0 && world.Y < Axis && Enum.IsDefined(facing);

    public static long Encode(CellCoord world, NeighborDirection facing)
    {
        if (!Fits(world, facing)) throw new ArgumentOutOfRangeException(nameof(world));
        return ((long)world.X << 32) | ((long)world.Y << 3) | (long)facing;
    }

    /// <summary>The cell and facing a value packs, or null for a value outside the packing.</summary>
    public static (CellCoord World, NeighborDirection Facing)? Decode(long value)
    {
        long x = value >> 32, y = (value & 0xFFFFFFFFL) >> 3, facing = value & 7;
        if (value < 0 || x >= Axis || y >= Axis) return null;
        return (new CellCoord((int)x, (int)y), (NeighborDirection)facing);
    }

    /// <summary>The places among <paramref name="fields"/> (a session's object fields, or a save's), by entity (ordinal). A value outside the packing is left out.</summary>
    public static IReadOnlyList<(string Entity, SessionMapId Map, CellCoord World, NeighborDirection Facing)> Places(IEnumerable<SessionObjectField> fields) =>
        [.. fields.Where(field => field.Property == Property).Select(field => (Field: field, Placed: Decode(field.Value))).Where(one => one.Placed is not null)
            .Select(one => (one.Field.Entity, one.Field.Map, one.Placed!.Value.World, one.Placed.Value.Facing)).OrderBy(one => one.Entity, StringComparer.Ordinal)];

    /// <summary>The map change key of the NPC's recorded place.</summary>
    public static MapChangeKey Key(string entity) => MapChangeKey.ForEntity(entity, Property);
}

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-DEV-094 (MIG7c, GR10): records where the NPC stands now (the AI host's step or turn): the object field of its entry, on the map whose data
    /// lists it. A value already recorded is no change. The place is saved with the session, so a load, a map change or a window move stands the NPC
    /// where it was left; an entity that is not a mobile object (`oid:`) or a cell or facing outside the packing is refused (<see cref="GameSessionFailure.InvalidChangeKey"/>).
    /// ARC-RENDER-5384: <paramref name="offset"/> is the pixel offset kept with the place in the same change; null leaves the field as it is.
    /// The body of a companion the host has again (it died in the group) is recorded on its companion cell.
    /// A critter the session created that is walked by the host after it left the party loses the companion cell it had there, so its next join and the residency read this place (ARC-WORLD-6229); a map NPC's group keeps driving it by that cell.
    /// </summary>
    public GameSessionMutationResult RecordNpcPlace(GameSessionVersion expected, SessionMapId map, string entity, CellCoord world, NeighborDirection facing, (int X, int Y)? offset = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        if (!SessionValidation.Entity(entity) || !entity.StartsWith(ObjectStateVocabulary.EntityPrefix, StringComparison.Ordinal) || !SessionNpcPlacement.Fits(world, facing) || offset is { } far && !SessionNpcOffset.Fits(far)) return Reject(GameSessionFailure.InvalidChangeKey);
        // One record (ARC-COMBAT-6228): a companion's own (npc.cell, on the map it stands on) is the one kept up to date, as every record of its group clears npc.pos. A critter the session created has its walked place as that record, so the companion cell goes (ARC-WORLD-6229).
        var place = SessionNpcPlacement.Encode(world, facing);
        var companionCell = MapChangeKey.ForEntity(entity, CompanionCellProperty);
        var companion = QueryMapChange(map, companionCell) is not null;
        var created = SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter;
        if (!companion && offset is null) return SetMapChange(expected, map, SessionNpcPlacement.Key(entity), place);
        List<MapChangeEdit> edits = [new(map, SessionNpcPlacement.Key(entity), companion && !created ? null : place)];
        if (companion) edits.Add(new(map, companionCell, created ? null : place));
        if (offset is { } kept) edits.Add(new(map, SessionNpcOffset.Key(entity), SessionNpcOffset.Encode(kept)));
        return ApplyChanges(expected, null, edits);
    }

    /// <summary>The place recorded for the NPC, or null when none is (it stands on its map data's cell) or the value is unreadable.</summary>
    public SessionNpcPlace? QueryNpcPlace(string entity)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        foreach (var (map, value) in QueryEntityChanges(entity, SessionNpcPlacement.Property))
            return SessionNpcPlacement.Decode(value) is { } placed ? new SessionNpcPlace(entity, map, placed.World, placed.Facing, QueryNpcOffset(entity)) : null;
        return null;
    }

    /// <summary>The places recorded on <paramref name="map"/> (null: on every map), by entity (ordinal). A value outside the packing is left out.</summary>
    public IReadOnlyList<SessionNpcPlace> QueryNpcPlaces(SessionMapId? map = null)
    {
        ThrowIfDisposed();
        return SessionNpcPlacement.Places(_maps.MobileFields().Where(field => map is null || field.Map == map))
            .Select(one => new SessionNpcPlace(one.Entity, one.Map, one.World, one.Facing, QueryNpcOffset(one.Entity))).ToArray();
    }

    /// <summary>ARC-RENDER-5384: the pixel offset recorded for the NPC, or null when none is (or the value is unreadable).</summary>
    public (int X, int Y)? QueryNpcOffset(string entity)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        foreach (var (_, value) in QueryEntityChanges(entity, SessionNpcOffset.Property)) return SessionNpcOffset.Decode(value);
        return null;
    }
}
