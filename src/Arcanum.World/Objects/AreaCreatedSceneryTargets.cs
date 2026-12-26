using Arcanum.Data.Characters;
using Arcanum.Data.Objects;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// ARC-MAGIC-5489 (ledger CPB3, CPB5; 0x4B4390, 0x43F1C0): the damage targets of the sceneries the session created on one map: each is a scenery with its prototype's hit points, material, resistances and invulnerable flag,
/// so a piece of Wall of Stone takes the damage of an area as a scenery of the map does and one of Wall of Force takes none. The damage and the busted condition are the map changes every object has
/// (<see cref="GameSessionOwner.DamageObject"/>), which the save carries. Nothing aims at a piece: the pick skips a click-through object and a shot passes it.
/// </summary>
/// <param name="prototypes">The module's prototype reader of the moment; null while there is none (then nothing is a target and nothing is kept).</param>
public sealed class AreaCreatedSceneryTargets(GameSessionOwner session, int map, Func<Func<int, PrototypeFile>?> prototypes)
{
    // The targets by entity: a created scenery never changes its cell or its prototype.
    private readonly Dictionary<string, AreaObjectAttackTarget?> _known = new(StringComparer.Ordinal);

    /// <summary>The damage target of the created scenery <paramref name="entity"/>, or null for any other entity, one that no longer stands on the map and one whose prototype is no scenery's or does not read.</summary>
    public AreaObjectAttackTarget? Target(string entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (session.QueryCreatedObject(entity) is not { Kind: SessionCreatedKind.Scenery } made || made.Map.RuntimeMap != map || session.QueryCreatedPieceGone(made)) { _known.Remove(entity); return null; }
        if (_known.TryGetValue(entity, out var known)) return known;
        if (prototypes() is not { } read) return null;
        return _known[entity] = CreatedObjectRows.Scenery(read, made.Prototype, entity, map, made.Cell.X, made.Cell.Y) is { } row ? AreaObjectTargets.CreatedTarget(made.Map, entity, row, false) : null;
    }
}
