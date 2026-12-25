using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Movement;

namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-5877: the one lookup of a critter and of an item by identity. The original keeps one object wherever it stands (PS17, PS20), so whoever asks for one gets the same answer on every map:
/// a critter of the shown map, a companion carried here from another map or window, a critter the session created, alive or dead. A reader that asks the shown map's rows, seed or keys instead misses
/// the last three. New readers ask this; <c>tools/local_dev/entity_lookup_census.py</c> finds the ones that do not.
/// </summary>
public interface IAreaKnownObjects
{
    /// <summary>The stored row of the critter <paramref name="entity"/>, alive or dead, or null when it is no critter or no map read so far lists it. The row's cell is the one of its home map's data:
    /// where it stands now is <see cref="Place"/>, the AI host or the companion group.</summary>
    AreaObjectRecord? Critter(string entity);

    /// <summary>The critter standing or lying on the shown map that is drawn under <paramref name="key"/>, or null for any other object.</summary>
    string? CritterOf(AreaObjectKey key);

    /// <summary>The stored row of the item <paramref name="entity"/>, held, worn, taken or lying, or null when it is no item or has no row (one the session made).</summary>
    AreaObjectRecord? Item(string entity);

    /// <summary>Whether the critter stands or lies on the shown map, as the session records it.</summary>
    bool StandsHere(string entity);

    /// <summary>Whether the critter is no object of the shown map any more: destroyed, switched off, or standing on another map. False for what is no critter; a created critter the session dropped is gone.</summary>
    bool Gone(string entity);

    /// <summary>The recorded cell and pixel offset on the shown map of a critter the shown map's data does not list (a companion carried here, a created critter), or null for any other.</summary>
    (CellCoord Cell, int OffsetX, int OffsetY)? Place(string entity);
}

/// <summary>The lookup over an inventory host's records and a session, for the map the hero is on. It keeps nothing, so one may be made for each question.</summary>
public sealed class AreaKnownObjects(AreaInventoryHost inventory, GameSessionOwner session, int shownMap) : IAreaKnownObjects
{
    private const int FirstItemType = 5, LastItemType = 14;

    private readonly AreaInventoryHost _inventory = inventory ?? throw new ArgumentNullException(nameof(inventory));
    private readonly GameSessionOwner _session = session ?? throw new ArgumentNullException(nameof(session));

    public AreaObjectRecord? Critter(string entity) => _inventory.KnownOrPartyRow(entity) is { Type: CombatFieldReader.PcType or CombatFieldReader.NpcType } row ? row : null;

    public AreaObjectRecord? Item(string entity) => _inventory.KnownRow(entity) is { Type: >= FirstItemType and <= LastItemType } row ? row : null;

    public string? CritterOf(AreaObjectKey key) => _inventory.EntityOf(key) is { } entity && Critter(entity) is not null && StandsHere(entity) ? entity : null;

    public bool StandsHere(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter) return _session.QueryCreatedObject(entity) is { } made && made.Map.RuntimeMap == shownMap;
        return Critter(entity) is { } row && AreaCompanionPlacement.Where(_session, HomeOf(entity, row), entity).Map.RuntimeMap == shownMap;
    }

    public bool Gone(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (Critter(entity) is not { } row) return SessionCreatedObject.KindOf(entity) == SessionCreatedKind.Critter && _session.QueryCreatedObject(entity) is null;
        return AreaCreatedCritters.Gone(_session, HomeOf(entity, row).RuntimeMap, entity, row) || !StandsHere(entity);
    }

    public (CellCoord Cell, int OffsetX, int OffsetY)? Place(string entity)
    {
        if (Critter(entity) is not { } row || _inventory.Map(shownMap)?.TryGetRow(entity, out _) == true || !StandsHere(entity)) return null;
        if (_session.QueryCreatedObject(entity) is { } made) return (made.Cell, made.OffsetX, made.OffsetY);
        if (AreaCompanionPlacement.Where(_session, HomeOf(entity, row), entity).Placement is not { } placed) return null;
        var (x, y) = _session.QueryNpcOffset(entity) ?? AreaBodyStand.MapOffset(row);
        return (placed.World, x, y);
    }

    private SessionMapId HomeOf(string entity, AreaObjectRecord row) => new(EntityHomes.HomeOf(_session, entity) ?? row.Key.RuntimeMap);
}
