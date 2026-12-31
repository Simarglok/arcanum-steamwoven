namespace Arcanum.Session;

// What the objects the session keeps weigh (kit, taken and made items wherever they are), with the few other facts an item takes along from its map row.
internal sealed partial class InventoryDomain
{
    private readonly SortedDictionary<string, SessionItemWeight> _weights = new(StringComparer.Ordinal);

    /// <summary>The weight facts by entity; an object without a row weighs 0 and has no other fact (ARC-WORLD-085).</summary>
    internal IReadOnlyDictionary<string, SessionItemWeight> Weights => _weights;

    /// <summary>The object weighs this from now on.</summary>
    internal void Weigh(string entity, SessionItemWeight facts)
    {
        var key = _weights.GetValueOrDefault(entity).KeyId;
        if (facts.Weight != 0 || facts.MagicWeight != 0 || facts.HasItemTraits) _weights[entity] = facts;
        else _weights.Remove(entity);
        if (_weights.GetValueOrDefault(entity).KeyId != key) _listedFactWrites++;
    }

    /// <summary>A new hero begins with an item of its kit.</summary>
    internal void StartWithItem(SessionKitItem item, SessionItemWeight facts)
    {
        Add(item);
        Weigh(item.Entity, facts);
    }

    /// <summary>An item of a map's data leaves its place: no seed shows it any more, and it weighs what its map row says wherever it goes.</summary>
    internal void TakeFromMap(string entity, SessionItemWeight facts)
    {
        Taken.Add(entity);
        Weigh(entity, facts);
    }

    /// <summary>The hero takes an item of a map's data: it joins the end of the taken items.</summary>
    internal void TakeFromMap(SessionPcItem item, SessionItemWeight facts)
    {
        Add(item);
        Weigh(item.Entity, facts);
    }

    /// <summary>The item came with a summoned critter: it carries the summoned mark and cannot be dropped.</summary>
    internal void MarkSummoned(string entity)
    {
        var facts = _weights.GetValueOrDefault(entity);
        Weigh(entity, facts with { SpellFlags = facts.SpellFlags | SessionItemWeight.SummonedSpellFlag, ItemFlags = facts.ItemFlags | SessionItemWeight.NoDropItemFlag });
    }

    /// <summary>A deleted item's kept script slots and weight facts go with it.</summary>
    internal void ForgetScriptsAndWeight(string entity)
    {
        ForgetScriptSlots(entity);
        if (_weights.Remove(entity, out var kept) && kept.KeyId is not null) _listedFactWrites++;
    }

    private GameSessionFailure RestoreWeights(IReadOnlyList<SessionItemWeightRecord> saved, IReadOnlySet<string> destroyed)
    {
        // ARC-WORLD-085: the weight rows by entity in ordinal order, each of an object the inventory holds (the hero's, a placed one or
        // one in an NPC's added list) with valid facts and a non-zero weight or adjustment (or, ARC-WORLD-4191, the item traits of a hexed or magickal item).
        string? lastWeight = null;
        foreach (var row in saved)
        {
            if (!SessionValidation.Entity(row.Entity) || lastWeight is not null && string.CompareOrdinal(lastWeight, row.Entity) >= 0 || !row.Facts.IsValid ||
                row.Facts.Weight == 0 && row.Facts.MagicWeight == 0 && !row.Facts.HasItemTraits || destroyed.Contains(row.Entity) || !Hero.InPack(row.Entity) &&
                PlacedItem(row.Entity) is null && NpcOf(row.Entity) is null)
                return GameSessionFailure.InvalidSnapshot;
            lastWeight = row.Entity;
            _weights[row.Entity] = row.Facts;
        }
        return GameSessionFailure.None;
    }
}
