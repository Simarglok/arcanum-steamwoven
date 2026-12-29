using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// The rows of the things on the ground that no map's data holds: an item the hero made or dropped from the starting kit, an item or a scenery a script created, a junk pile. Each is a copy of its prototype in the
/// original, so its row has the prototype's type and fields, and what reads a map object's row (its name 0x441B60, its window, its flags) reads these the same way. A row is built once for a place and kept as long as
/// the prototypes come from the same reader. Pure over that reader; caller-serialized.
/// </summary>
/// <param name="prototypes">The prototype reader now; null while no content is open: the rows then have no field but their place and flags, and are not kept.</param>
public sealed class AreaGroundRows(Func<Func<int, PrototypeFile>?> prototypes)
{
    /// <summary>The rows kept at most; past it they are built again.</summary>
    public const int MaxRows = 4096;

    private readonly Func<Func<int, PrototypeFile>?> _prototypes = prototypes ?? throw new ArgumentNullException(nameof(prototypes));
    private readonly Dictionary<string, AreaObjectRecord> _rows = new(StringComparer.Ordinal);
    private Func<int, PrototypeFile>? _read;

    /// <summary>The row of the item <paramref name="entity"/> of <paramref name="kind"/> on <paramref name="cell"/>.</summary>
    public AreaObjectRecord Item(string entity, SessionItemKind kind, int runtimeMap, CellCoord cell) =>
        Row(entity, (int)kind.Type, kind.Prototype, runtimeMap, cell, read => CreatedObjectRows.GroundItem(read, (int)kind.Type, kind.Prototype, entity, runtimeMap, cell.X, cell.Y))!;

    /// <summary>The row of the junk pile <paramref name="entity"/>: a container of the pile's prototype. The original gives a new pile its flags and no name of its own, so it is named as any container, by its prototype's description.</summary>
    public AreaObjectRecord JunkPile(string entity, int runtimeMap, CellCoord cell) =>
        Row(entity, CombatFieldReader.ContainerType, JunkPileRules.Prototype, runtimeMap, cell,
            read => CreatedObjectRows.GroundItem(read, CombatFieldReader.ContainerType, JunkPileRules.Prototype, entity, runtimeMap, cell.X, cell.Y))!;

    /// <summary>The row of the scenery <paramref name="entity"/> a script or a spell created; null when its prototype does not read or is no scenery.</summary>
    public AreaObjectRecord? Scenery(string entity, int prototype, int runtimeMap, CellCoord cell) =>
        Row(entity, CreatedObjectRows.SceneryType, prototype, runtimeMap, cell, read => read is null ? null : CreatedObjectRows.Scenery(read, prototype, entity, runtimeMap, cell.X, cell.Y));

    /// <summary>
    /// The row of a drawn pile, created scenery or trap marker under the key that names its session entity (<see cref="AreaUseScriptHost.EntityId"/>), as a script run on it needs; the scene draws and picks it under
    /// a key of its own. Any other row comes back as it is.
    /// </summary>
    public static AreaObjectRecord Own(AreaObjectRecord drawn, string entity)
    {
        ArgumentNullException.ThrowIfNull(drawn);
        var source = SessionJunkPile.Number(entity) is not null || drawn.Type == CreatedObjectRows.TrapType ? CreatedObjectRows.MarkerSource : drawn.Type == CreatedObjectRows.SceneryType ? CreatedObjectRows.ScenerySource : null;
        return source is null ? drawn : drawn with { Key = drawn.Key with { SourceSha256 = source, ObjectIdSha256 = entity } };
    }

    private AreaObjectRecord? Row(string entity, int type, int prototype, int runtimeMap, CellCoord cell, Func<Func<int, PrototypeFile>?, AreaObjectRecord?> build)
    {
        ArgumentException.ThrowIfNullOrEmpty(entity);
        var read = _prototypes();
        if (!Equals(read, _read)) { _rows.Clear(); _read = read; }
        if (_rows.TryGetValue(entity, out var known) && known.Type == type && known.PrototypeNumber == prototype && known.Key.RuntimeMap == runtimeMap && known.WorldX == cell.X && known.WorldY == cell.Y) return known;
        var row = build(read);
        if (read is null || row is null) return row;
        if (_rows.Count >= MaxRows) _rows.Clear();
        return _rows[entity] = row;
    }
}
