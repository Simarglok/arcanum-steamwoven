using Arcanum.Session;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-WORLD-085: attaches the host's weight facts by prototype (its prototype data), which the session reads for an object it creates
    /// from a prototype: an assembly product, a new ammunition stack, a made item it adds to an NPC. Not state: it is never saved and is
    /// attached again after a restore; null detaches it. Without one, or for a prototype it answers null or invalid facts for, a created
    /// object weighs 0 (the original's object would have its prototype's weight).
    /// </summary>
    public void AttachItemWeights(Func<int, SessionItemWeight?>? weights)
    {
        ThrowIfDisposed();
        WeighCreatedItemsBy(weights);
        // ARC-COMBAT-5726: the backfill below writes weights without an item move.
        _npcLevels.Clear();
        if (weights is not null) BackfillMadeWeights();
    }

    // ARC-SCRIPT-4047 (IV113): a made item recorded while no weight source was attached (a save from before ARC-SCRIPT-4040: the viewer attached the
    // source only for a trap device or an assembly) has no weight row and complexity 0. The original's object holds the prototype's weight and
    // complexity from its creation, so when a source is attached the session gives such an item what a fresh creation would: a missing weight row from the
    // prototype, and a complexity of 0 (in its row and its record) the prototype's. A row that says more than the prototype (a weight or a hexed
    // flag the session wrote) and a complexity other than 0 stay as saved. Every reader (take of a worn item, NPC drop and pickup, hero drop and throw,
    // grid, examine, weight) then reads the same facts. A prototype the source does not answer, or answers invalidly, leaves the item as it is. No saved
    // field changes: rows and records have the shape of any save.
    private void BackfillMadeWeights()
    {
        var kinds = new List<SessionMadeItem>();
        kinds.AddRange(_inventory.Hero.Made);
        kinds.AddRange(_inventory.Lists.All);
        foreach (var made in kinds.Where(item => SessionMadeItem.Number(item.Entity) is not null))
            if (Backfilled(made.Entity, made.Kind, made.Complexity) is { } fixedFacts)
            {
                if (made.Complexity == 0 && fixedFacts.Complexity != 0) _inventory.LearnComplexity(made, fixedFacts.Complexity);
            }
        foreach (var placed in _inventory.Hero.Placed.Where(item => SessionMadeItem.Number(item.Entity) is not null).ToArray())
            if (Backfilled(placed.Entity, placed.Kind, placed.Complexity) is { } fixedFacts && placed.Complexity == 0 && fixedFacts.Complexity != 0)
                _inventory.LearnComplexity(placed, fixedFacts.Complexity);
    }

    // Writes the weight row a fresh creation would have and returns the prototype's facts, or null when the source gives none.
    private SessionItemWeight? Backfilled(string entity, SessionItemKind kind, int recordComplexity)
    {
        // A made pile of gold has no weight facts and no complexity of its own (a restore refuses either).
        if (kind.Type == SessionItemType.Gold || _inventory.Piles.ContainsKey(entity)) return null;
        if (PrototypeWeight(kind.Prototype) is not { } proto) return null;
        if (_inventory.Weights.TryGetValue(entity, out var row))
        {
            // A row the summon's mark made (flags only, no weight) takes the prototype's weight facts too.
            if (row.Weight == 0 && row.MagicWeight == 0 && row.HasItemTraits && !row.Hexed) _inventory.Weigh(entity, row with { Weight = proto.Weight, MagicWeight = proto.MagicWeight, Complexity = row.Complexity != 0 ? row.Complexity : proto.Complexity });
            else if (row.Complexity == 0 && proto.Complexity != 0) _inventory.Weigh(entity, row with { Complexity = proto.Complexity });
        }
        else _inventory.Weigh(entity, proto with { Complexity = recordComplexity != 0 ? recordComplexity : proto.Complexity });
        return proto;
    }
}
