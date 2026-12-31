using Arcanum.Simulation;

namespace Arcanum.Session;

/// <summary>
/// Keys and key rings in the lists of critters, the hero's and the NPCs' alike. A key ring is an item whose list holds key numbers (<see cref="InventoryDomain.KeysOn"/>); a critter begins without one, and until it gets one a key is an
/// item like any other. A key a critter with a ring gets goes onto the ring and is destroyed (0x466A00); a ring a critter gets takes its loose keys, or gives its own numbers to the ring that is there and stays, empty (0x466AA0). A container
/// folds nothing. The logbook lists the ring the finder answers with (0x4631A0), the open attempt reads every key and ring (<see cref="LockKeySearch"/>). Ledger KY1 to KY5, LB20, R6249-1 to R6249-6.
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>The key numbers of the ring the hero holds, in the order they were added (the logbook's keys tab, 0x463110): empty with no ring or an empty one (a loose key is not listed), null for a session without a hero.</summary>
    [OriginalFunction(0x463110, OriginalFunctionScope.Partial)]
    public IReadOnlyList<int>? QueryHeroKeys()
    {
        ThrowIfDisposed();
        return _hero is null ? null : KeyRingOf(SessionEventKinds.PlayerEntity) is { } ring ? Array.AsReadOnly(_inventory.KeysOn(ring).ToArray()) : [];
    }

    /// <summary>
    /// Adds a number to the ring the hero holds, one revision; the game itself adds one only by a key item. <see cref="GameSessionFailure.KeysUnavailable"/> without a ring, <see cref="GameSessionFailure.InvalidKey"/> for a negative
    /// number, <see cref="GameSessionFailure.KeyRingFull"/> at <see cref="SessionStoryLimits.MaxKeys"/> keys (project policy).
    /// </summary>
    public GameSessionMutationResult AddHeroKey(GameSessionVersion expected, int key)
    {
        ThrowIfDisposed();
        if (_hero is null || KeyRingOf(SessionEventKinds.PlayerEntity) is not { } ring) return Reject(GameSessionFailure.KeysUnavailable);
        if (!SessionStoryLimits.IsKey(key)) return Reject(GameSessionFailure.InvalidKey);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (_inventory.KeysOn(ring).Count >= SessionStoryLimits.MaxKeys) return Reject(GameSessionFailure.KeyRingFull);
        if (_inventory.KeysOn(ring).Count == 0 && _inventory.KeyRingCount >= SessionInventoryState.MaxKeyRings) return Reject(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        _inventory.PutOnRing(ring, key);
        return Changed();
    }

    /// <summary>The key numbers on one key ring, wherever it is; empty for an empty ring and for anything that is none.</summary>
    public IReadOnlyList<int> QueryRingKeys(string ring)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(ring);
        return Array.AsReadOnly(_inventory.KeysOn(ring).ToArray());
    }

    /// <summary>Whether a key the critter gets now folds onto a ring it holds, so that it needs neither weight nor room (ledger KY3).</summary>
    public bool HoldsKeyRing(string critter)
    {
        ThrowIfDisposed();
        return KeyRingOf(critter) is not null;
    }

    // The keys and rings in a critter's list, in its order. The hero's list has its kit first, then what it took, then what was made for it, so the ring the finder answers with can be another than the original's where two rings are empty.
    private IEnumerable<(string Entity, SessionItemType Type)> KeysHeldBy(string critter) =>
        (critter == SessionEventKinds.PlayerEntity ? HeroHeld().Select(item => (item.Entity, item.Kind.Type)) : (QueryHolderItems(critter) ?? []).Select(item => (item.Entity, item.Facts.Kind.Type)))
        .Where(item => item.Type is SessionItemType.Key or SessionItemType.KeyRing);

    // The numbers of the hero's keys and rings in the order of its list, for the open attempt.
    private IEnumerable<int> HeroKeyThings() => KeysHeldBy(SessionEventKinds.PlayerEntity).SelectMany(item =>
        item.Type == SessionItemType.KeyRing ? _inventory.KeysOn(item.Entity) : _inventory.KeyNumberOf(item.Entity) is { } key ? [key] : []);

    // The ring a critter's keys go onto: the first with a key, else the last empty one, else none.
    [OriginalFunction(0x4631A0, OriginalFunctionScope.Partial)]
    private string? KeyRingOf(string critter, string? except = null)
    {
        string? empty = null;
        foreach (var (entity, type) in KeysHeldBy(critter))
        {
            if (type != SessionItemType.KeyRing || entity == except) continue;
            if (_inventory.KeysOn(entity).Count > 0) return entity;
            empty = entity;
        }
        return empty;
    }

    // Why the critter cannot get this key or ring, asked before the move (project policy: the bounds of a ring, of the rings and of the destroyed items; a key whose number nothing says any more cannot go onto a ring). None for any other item.
    private GameSessionFailure KeyFoldRefusal(string critter, string entity, SessionItemType type)
    {
        if (type is not (SessionItemType.Key or SessionItemType.KeyRing)) return GameSessionFailure.None;
        var (held, added, spent) = (KeyRingOf(critter, entity), 1, 1);
        if (type == SessionItemType.Key)
        {
            if (held is null) return GameSessionFailure.None;
            if (_inventory.KeyNumberOf(entity) is not { } number || !SessionStoryLimits.IsKey(number)) return GameSessionFailure.InvalidItem;
        }
        else if (held is not null) (added, spent) = (_inventory.KeysOn(entity).Count, 0);
        else
        {
            (held, added) = (entity, KeysHeldBy(critter).Count(item => item.Type == SessionItemType.Key));
            spent = added;
        }
        var keys = _inventory.KeysOn(held).Count;
        return keys + added > SessionStoryLimits.MaxKeys ? GameSessionFailure.KeyRingFull
            : keys == 0 && added > 0 && _inventory.KeyRingCount >= SessionInventoryState.MaxKeyRings || spent > 0 && _durability.Count + spent > _limits.MaxDurabilityRecords ? GameSessionFailure.BudgetExceeded
            : GameSessionFailure.None;
    }

    // The end of the insertion into a critter's list (0x466640) for a key or a ring that is in it now; true when something folded. No revision: the move that calls it has one.
    // Bound: the original empties or fills an incoming ring before the ring's insert-item script and the encumbrance; no installed ring has a script.
    [OriginalFunction(0x466A00, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x466AA0, OriginalFunctionScope.Partial)]
    private bool FoldKeys(string critter, string entity)
    {
        var held = KeysHeldBy(critter).ToArray();
        if (held.FirstOrDefault(item => item.Entity == entity) is not { Entity: not null } came) return false;
        // A made ring and one moved in the bag come without that question: past a bound nothing folds.
        if (KeyFoldRefusal(critter, entity, came.Type) != GameSessionFailure.None) return false;
        var ring = KeyRingOf(critter, entity);
        if (came.Type == SessionItemType.Key) return ring is not null && PutOnRing(ring, entity);
        if (ring is not null)
        {
            if (_inventory.KeysOn(entity).Count == 0) return false;
            _inventory.EmptyRingInto(entity, ring);
            return true;
        }
        var folded = false;
        foreach (var (key, type) in held.Reverse()) if (type == SessionItemType.Key) folded |= PutOnRing(entity, key);
        return folded;
    }

    // The key's number goes onto the ring and the key is destroyed; one whose number is not known stays loose.
    private bool PutOnRing(string ring, string key)
    {
        if (_inventory.KeyNumberOf(key) is not { } number) return false;
        _inventory.PutOnRing(ring, number);
        DestroyObject(key);
        return true;
    }
}
