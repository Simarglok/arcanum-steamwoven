using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;

namespace Arcanum.Session;

/// <summary>
/// What the hero wears, by wear slot. Only this class changes it: the session asks for a change by the methods below and reads the rest.
/// None of them takes a revision or runs a script: the session's call that asks does, at its place in the move.
/// </summary>
internal sealed class EquipmentDomain
{
    private readonly SortedDictionary<EquipmentSlot, SessionWornItem> _worn = [];

    /// <summary>The worn items to read, in slot order.</summary>
    internal IReadOnlyDictionary<EquipmentSlot, SessionWornItem> Worn => _worn;

    internal SessionEquipmentState Capture() => new([.. _worn.Values]);

    internal IReadOnlyDictionary<EquipmentSlot, EquipmentItem> Items() => _worn.ToDictionary(pair => pair.Key, pair => pair.Value.Item);

    internal EquipmentSlot? SlotOf(string entity) => _worn.Values.FirstOrDefault(worn => worn.Entity == entity)?.Slot;

    // ---- putting on and taking off ----

    /// <summary>The item is worn in its slot from now on; what the slot held is worn no more.</summary>
    internal void PutOn(SessionWornItem item) => _worn[item.Slot] = item;

    /// <summary>The item is worn in its slot and leaves the one it was worn in, if any (a ring that changes hands); what the slot held is worn no more.</summary>
    internal void MoveOn(SessionWornItem item)
    {
        TakeOff(item.Entity);
        PutOn(item);
    }

    /// <summary>Nothing is worn in the slot any more.</summary>
    internal void TakeOff(EquipmentSlot slot) => _worn.Remove(slot);

    /// <summary>The item is worn no more; nothing happens when it was not.</summary>
    internal void TakeOff(string entity)
    {
        if (SlotOf(entity) is { } slot) _worn.Remove(slot);
    }

    /// <summary>A copy of what is worn, for a call that tries out moves before it makes them (<see cref="WearChosen"/>).</summary>
    internal SortedDictionary<EquipmentSlot, SessionWornItem> CopyToPlan() => new(_worn);

    /// <summary>The hero wears exactly what the choice of the best items ended with.</summary>
    internal void WearChosen(IReadOnlyDictionary<EquipmentSlot, SessionWornItem> chosen)
    {
        _worn.Clear();
        foreach (var worn in chosen.Values) PutOn(worn);
    }

    // ---- the condition of a worn item ----

    /// <summary>The item was damaged, broken or repaired: when it is worn, its hit points and broken bit follow.</summary>
    internal void FollowCondition(string entity, ItemCondition condition)
    {
        if (SlotOf(entity) is { } slot) _worn[slot] = _worn[slot] with { Item = Conditioned(_worn[slot].Item, condition) };
    }

    /// <summary>The wear values of an item in this condition.</summary>
    internal static EquipmentItem Conditioned(EquipmentItem item, ItemCondition condition)
    {
        var maximum = Math.Clamp(condition.MaximumHitPoints, 0, EquipmentLimits.MaxHitPoints);
        return item with { Broken = condition.Broken, MaxHitPoints = maximum, HitPoints = Math.Clamp(condition.HitPoints, 0, maximum) };
    }

    // ---- the rules of a worn item ----

    /// <summary>The PC item types a wear slot can hold.</summary>
    internal static bool Matches(SessionItemType type, EquipmentItemKind kind) => (type, kind) switch
    {
        (SessionItemType.Weapon, EquipmentItemKind.Weapon) or (SessionItemType.Armor, EquipmentItemKind.Armor)
            or (SessionItemType.Generic, EquipmentItemKind.Generic) => true,
        _ => false,
    };

    /// <summary>A worn item runs no script and no item spell when it moves: the source would run <c>SAP_INSERT_ITEM</c>,
    /// <c>SAP_REMOVE_ITEM</c>, <c>SAP_WIELD_ON</c> and <c>SAP_WIELD_OFF</c> and the item's wear, unwear, pickup and drop spells.</summary>
    internal static readonly IReadOnlyList<int> MoveScripts =
        new[] { SessionScriptPoint.InsertItem, SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem };

    /// <summary>ARC-SCRIPT-042: the item event points among <paramref name="points"/>, ascending (<see cref="SessionWornItem.ScriptPoints"/>).</summary>
    internal static IReadOnlyList<int> MovePoints(IReadOnlyList<int> points)
    {
        var moves = MoveScripts.Where(points.Contains).Order().ToArray();
        return moves.Length == 0 ? SessionWornItem.NoScripts : Array.AsReadOnly(moves);
    }

    // ---- restore ----

    /// <summary>The state of a save, refused at the first part that no session could have written: each worn item must be one the hero holds, of a matching type, in one slot, the slot its values belong in, and valid.</summary>
    internal static GameSessionFailure Restore(SessionEquipmentState saved, InventoryDomain inventory, bool hero, out EquipmentDomain equipment)
    {
        equipment = new();
        if (saved.Worn.Count > 0 && !hero) return GameSessionFailure.InvalidEquipment;
        var kinds = inventory.Hero.PackKinds.ToDictionary(pair => pair.Entity, pair => pair.Kind, StringComparer.Ordinal);
        foreach (var worn in saved.Worn)
        {
            if (worn is null || !Enum.IsDefined(worn.Slot) || !EquipmentRules.IsValid(worn.Item)) return GameSessionFailure.InvalidEquipment;
            // ARC-SCRIPT-042: item event points only, strictly ascending.
            if (worn.ScriptPoints is null || !worn.ScriptPoints.SequenceEqual(MovePoints(worn.ScriptPoints)) ||
                worn.ScriptPoints.Distinct().Count() != worn.ScriptPoints.Count) return GameSessionFailure.InvalidEquipment;
            if (!kinds.TryGetValue(worn.Entity, out var kind) || !Matches(kind.Type, worn.Item.Kind)) return GameSessionFailure.InvalidEquipment;
            var location = worn.Slot == EquipmentSlot.Ring2 ? EquipmentSlot.Ring1 : worn.Slot;
            if (EquipmentRules.WearSlot(worn.Item) != location || equipment.SlotOf(worn.Entity) is not null ||
                !equipment._worn.TryAdd(worn.Slot, worn)) return GameSessionFailure.InvalidEquipment;
        }
        // A fixed two-handed weapon never shares the hands with a shield.
        var items = equipment.Items();
        if (items.TryGetValue(EquipmentSlot.Weapon, out var weapon) && weapon.Weapon is { TwoHanded: true, HandCountFixed: true } &&
            items.ContainsKey(EquipmentSlot.Shield)) return GameSessionFailure.InvalidEquipment;
        return GameSessionFailure.None;
    }

    /// <summary>Whether what is worn agrees with the saved durability: a worn item with a record is not broken (a break takes it off) and carries the record's hit points.</summary>
    internal GameSessionFailure CheckConditions(DurabilityDomain durability)
    {
        foreach (var worn in _worn.Values)
            if (durability.Records.TryGetValue(worn.Entity, out var condition) && (condition.Broken || worn.Item != Conditioned(worn.Item, condition)))
                return GameSessionFailure.InvalidDurability;
        return GameSessionFailure.None;
    }
}
