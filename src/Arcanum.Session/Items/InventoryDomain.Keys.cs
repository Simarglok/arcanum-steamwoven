namespace Arcanum.Session;

/// <summary>The key numbers on one key ring (field 0xC2 of an item of type 12), in the order they were added; a number may repeat. Only a ring with a key has a record.</summary>
public sealed record SessionKeyRingRecord(string Entity, IReadOnlyList<int> Keys);

// Keys and key rings: which number a key item has and which numbers a ring holds. A key's number is its map row's, and travels with its other facts once it leaves its place (SessionItemWeight.KeyId);
// a ring's numbers are recorded here wherever the ring is: with the hero, in a list, in a pile or on the ground (ledger LB20, KY1 to KY5, R6249-1 to R6249-6). No ring of the installed data holds a key.
internal sealed partial class InventoryDomain
{
    private readonly SortedDictionary<string, List<int>> _keyRings = new(StringComparer.Ordinal);

    /// <summary>The numbers on the ring in stored order; empty for an empty ring and for anything that is none.</summary>
    internal IReadOnlyList<int> KeysOn(string ring) => _keyRings.TryGetValue(ring, out var keys) ? keys : [];

    /// <summary>The rings that hold a key.</summary>
    internal int KeyRingCount => _keyRings.Count;

    /// <summary>The number of a key item: what it took along from its map, else its row in an attached map's data; null when neither says.</summary>
    internal int? KeyNumberOf(string key) => _weights.TryGetValue(key, out var kept) && kept.KeyId is { } number ? number
        : _seeds.Values.Select(seed => seed.Items.GetValueOrDefault(key)?.Facts.KeyId).FirstOrDefault(found => found is not null);

    /// <summary>A number goes to the end of the ring's list, also when it is there already.</summary>
    [Arcanum.Simulation.OriginalFunction(0x466A50, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    internal void PutOnRing(string ring, int key)
    {
        if (_keyRings.TryGetValue(ring, out var keys)) keys.Add(key);
        else _keyRings[ring] = [key];
        _listedFactWrites++;
    }

    /// <summary>One ring's numbers go onto another, the last one first; the emptied ring stays where it is.</summary>
    internal void EmptyRingInto(string ring, string into)
    {
        foreach (var key in KeysOn(ring).Reverse().ToArray()) PutOnRing(into, key);
        if (_keyRings.Remove(ring)) _listedFactWrites++;
    }

    /// <summary>A copied ring holds the same numbers, while the store has room for one more ring.</summary>
    internal void CopyRing(string from, string to)
    {
        if (KeysOn(from) is not { Count: > 0 } keys || _keyRings.Count >= SessionInventoryState.MaxKeyRings) return;
        _keyRings[to] = [.. keys];
        _listedFactWrites++;
    }

    /// <summary>The item's facts with the number of a key and the numbers of a ring, as the session keeps them.</summary>
    private SessionItemFacts WithKeys(string entity, SessionItemFacts facts) => facts.Kind.Type switch
    {
        SessionItemType.Key when facts.KeyId is null && KeyNumberOf(entity) is { } number => facts with { KeyId = number },
        SessionItemType.KeyRing when _keyRings.TryGetValue(entity, out var keys) => facts with { RingKeys = Array.AsReadOnly(keys.ToArray()) },
        _ => facts,
    };

    private SessionKeyRingRecord[] CaptureKeyRings() => _keyRings.Select(pair => new SessionKeyRingRecord(pair.Key, Array.AsReadOnly(pair.Value.ToArray()))).ToArray();

    // The rings by entity in ordinal order, each with a key and none destroyed; what the hero, a list or the ground holds under that name is a ring, and only a key has a number of its own (a ring still in its map's place is only known by the map).
    private GameSessionFailure RestoreKeyRings(IReadOnlyList<SessionKeyRingRecord> saved, IReadOnlySet<string> destroyed)
    {
        if (saved.Count > SessionInventoryState.MaxKeyRings) return GameSessionFailure.BudgetExceeded;
        string? last = null;
        foreach (var ring in saved)
        {
            if (!SessionValidation.Entity(ring.Entity) || last is not null && string.CompareOrdinal(last, ring.Entity) >= 0 || destroyed.Contains(ring.Entity) ||
                ring.Keys.Count is 0 or > SessionStoryLimits.MaxKeys || ring.Keys.Any(key => !SessionStoryLimits.IsKey(key))) return GameSessionFailure.InvalidSnapshot;
            last = ring.Entity;
            _keyRings[ring.Entity] = [.. ring.Keys];
        }
        var known = Kit.Select(item => (item.Entity, item.Kind)).Concat(Pc.Select(item => (item.Entity, item.Kind))).Concat(Made.Select(item => (item.Entity, item.Kind)))
            .Concat(Placed.Select(item => (item.Entity, item.Kind))).Concat(Lists.All.Select(item => (item.Entity, item.Kind)));
        return known.Any(item => item.Kind.Type != SessionItemType.KeyRing && _keyRings.ContainsKey(item.Entity) || item.Kind.Type != SessionItemType.Key && _weights.GetValueOrDefault(item.Entity).KeyId is not null) ? GameSessionFailure.InvalidSnapshot : GameSessionFailure.None;
    }
}
