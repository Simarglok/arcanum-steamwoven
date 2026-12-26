using Arcanum.Simulation.Items;

namespace Arcanum.Session;

/// <summary>
/// How worn out things are, by item entity: the changed conditions, the remaining uses and spell charges, the mana stores, and the items that are gone. Only this class changes them: the session asks for
/// a change by the methods below and reads the rest. None of them takes a revision or refuses for a full budget: the session's call that asks looks at both first.
/// </summary>
internal sealed class DurabilityDomain
{
    private readonly SortedDictionary<string, ItemCondition> _conditions = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _destroyed = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _uses = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _charges = new(StringComparer.Ordinal);
    private readonly SortedDictionary<string, int> _manaStores = new(StringComparer.Ordinal);

    /// <summary>The condition of every item the session damaged, broke or repaired.</summary>
    internal IReadOnlyDictionary<string, ItemCondition> Records => _conditions;
    /// <summary>The items the session deleted.</summary>
    internal IReadOnlySet<string> Destroyed => _destroyed;
    /// <summary>The uses left of every item whose uses the session spent.</summary>
    internal IReadOnlyDictionary<string, int> Uses => _uses;
    /// <summary>The spell charges left of every item whose charges the session spent or refilled.</summary>
    internal IReadOnlyDictionary<string, int> Charges => _charges;
    /// <summary>The mana store of every item a payment drained or a recharge restored.</summary>
    internal IReadOnlyDictionary<string, int> ManaStores => _manaStores;

    /// <summary>What counts against <see cref="GameSessionLimits.MaxDurabilityRecords"/>. The mana stores and the spent charges have budgets of their own (<see cref="GameSessionLimits.MaxManaStores"/>,
    /// <see cref="GameSessionLimits.MaxItemCharges"/>), so a full durability budget never loses a payment's write.</summary>
    internal int Count => _conditions.Count + _destroyed.Count + _uses.Count;

    internal SessionDurabilityState Capture() =>
        new([.. _conditions.Select(pair => new SessionItemDurability(pair.Key, pair.Value))], [.. _destroyed],
            [.. _uses.Select(pair => new SessionItemUses(pair.Key, pair.Value))], [.. _charges.Select(pair => new SessionItemCharges(pair.Key, pair.Value))],
            [.. _manaStores.Select(pair => new SessionItemManaStore(pair.Key, pair.Value))]);

    /// <summary>The item was damaged, broken or repaired and is in this condition now.</summary>
    internal void ChangeCondition(string entity, ItemCondition now) => _conditions[entity] = now;

    /// <summary>A use of the item was spent; this many are left, at least one (an item without uses is destroyed).</summary>
    internal void SpendUses(string entity, int left) => _uses[entity] = left;

    /// <summary>A spell charge of the item was spent; this many are left.</summary>
    internal void SpendCharge(string entity, int left) => _charges[entity] = left;

    /// <summary>The item's spell charges were refilled to this many.</summary>
    internal void Recharge(string entity, int charges) => _charges[entity] = charges;

    /// <summary>A payment drained the item's mana store or a recharge restored it: it holds this much now.</summary>
    internal void DrainOrRestoreMana(string entity, int store) => _manaStores[entity] = store;

    /// <summary>The item is destroyed: nothing about its wear is kept, only that it is gone.</summary>
    internal void Destroy(string entity)
    {
        _conditions.Remove(entity);
        _uses.Remove(entity);
        _charges.Remove(entity);
        _manaStores.Remove(entity);
        _destroyed.Add(entity);
    }

    /// <summary>A destroyed item that no map lists needs no mark that it is gone.</summary>
    internal void ForgetDestroyed(string entity) => _destroyed.Remove(entity);

    /// <summary>A copy of an item is as worn out as the item. What no longer fits its budget the copy goes without.</summary>
    internal void CopyWear(string from, string to, GameSessionLimits limits)
    {
        if (_conditions.TryGetValue(from, out var condition) && Count < limits.MaxDurabilityRecords) _conditions[to] = condition;
        if (_uses.TryGetValue(from, out var uses) && Count < limits.MaxDurabilityRecords) _uses[to] = uses;
        if (_charges.TryGetValue(from, out var charges) && _charges.Count < limits.MaxItemCharges) _charges[to] = charges;
        if (_manaStores.TryGetValue(from, out var store) && _manaStores.Count < limits.MaxManaStores) _manaStores[to] = store;
    }

    /// <summary>The state of a save, refused at the first part that no session could have written: records by entity, deleted items apart, ranges as the rules bound them. The kit and the PC's lists are
    /// checked against the deleted items by the inventory's import, worn items against the records by <see cref="EquipmentDomain.CheckConditions"/>.</summary>
    internal static GameSessionFailure Restore(SessionDurabilityState saved, GameSessionLimits limits, out DurabilityDomain durability)
    {
        durability = new();
        if (saved.Items.Count + saved.Destroyed.Count + saved.Uses.Count > limits.MaxDurabilityRecords || saved.Charges.Count > limits.MaxItemCharges || saved.ManaStores.Count > limits.MaxManaStores) return GameSessionFailure.BudgetExceeded;
        foreach (var entity in saved.Destroyed)
            if (!SessionValidation.Entity(entity) || !durability._destroyed.Add(entity)) return GameSessionFailure.InvalidDurability;
        foreach (var item in saved.Items)
        {
            if (!SessionValidation.Entity(item.Entity) || !ItemDurabilityRules.IsValid(item.Condition) || durability._destroyed.Contains(item.Entity) ||
                !durability._conditions.TryAdd(item.Entity, item.Condition)) return GameSessionFailure.InvalidDurability;
        }
        foreach (var item in saved.Uses)
            if (!SessionValidation.Entity(item.Entity) || item.Uses is < 1 or > SessionItemUseLimits.MaxUses || durability._destroyed.Contains(item.Entity) ||
                !durability._uses.TryAdd(item.Entity, item.Uses)) return GameSessionFailure.InvalidDurability;
        foreach (var item in saved.Charges)
            if (!SessionValidation.Entity(item.Entity) || item.Charges is < 0 or > SessionItemUseLimits.MaxUses || durability._destroyed.Contains(item.Entity) ||
                !durability._charges.TryAdd(item.Entity, item.Charges)) return GameSessionFailure.InvalidDurability;
        foreach (var item in saved.ManaStores)
            if (!SessionValidation.Entity(item.Entity) || durability._destroyed.Contains(item.Entity) ||
                !durability._manaStores.TryAdd(item.Entity, item.Store)) return GameSessionFailure.InvalidDurability;
        return GameSessionFailure.None;
    }
}
