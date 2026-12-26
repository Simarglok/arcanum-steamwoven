using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

// The inventory of a save, refused at the first part that no session could have written.
internal sealed partial class InventoryDomain
{
    // The PC's items keep their saved order; each must be one the session can produce: a kit item, which only a hero has,
    // named kit:1, kit:2, … in order (no transfer removes items yet), and an admitted type taken from a valid map. Gold,
    // too, only comes with a hero.
    internal static GameSessionFailure Restore(SessionInventoryState saved, bool hero, GameSessionLimits limits, IReadOnlySet<string> destroyed,
        out InventoryDomain inventory)
    {
        inventory = new();
        if (saved.Gold < 0 || (saved.Gold > 0 && !hero) || (saved.Kit.Count > 0 && !hero)) return GameSessionFailure.InvalidSnapshot;
        inventory.Gold = saved.Gold;
        // ARC-WORLD-081: the items scripts created on the ground have a budget of their own.
        var created = saved.Placed.Count(item => item?.Source == SessionPlacedSource.Created);
        if (saved.Kit.Count + saved.Pc.Count + saved.Made.Count + saved.Placed.Count - created > limits.MaxPcItems || created > limits.MaxCreatedItems)
            return GameSessionFailure.BudgetExceeded;
        // Kit items are kit:1, kit:2, … in order; a deleted one (ARC-WORLD-053) or one placed on the ground (ARC-WORLD-059) leaves
        // its number out.
        // ARC-WORLD-071: a kit item the hero gave an NPC leaves its number out too.
        var placedKit = saved.Placed.Where(item => item?.Source == SessionPlacedSource.Kit).Select(item => item.Entity)
            .Concat(saved.Given.Where(item => item.Origin is null && HeroDomain.KitNumber(item.Entity) is not null).Select(item => item.Entity))
            .ToHashSet(StringComparer.Ordinal);
        var next = 0;
        foreach (var item in saved.Kit)
        {
            if (!Enum.IsDefined(item.Kind.Type) || !KitAdmitted(item.Kind.Type)) return GameSessionFailure.InvalidItem;
            while (next < limits.MaxPcItems + destroyed.Count + placedKit.Count &&
                (destroyed.Contains(HeroDomain.KitEntity(next)) || placedKit.Contains(HeroDomain.KitEntity(next)))) next++;
            if (item.Entity != HeroDomain.KitEntity(next++)) return GameSessionFailure.InvalidSnapshot;
            inventory.Add(item);
        }
        foreach (var item in saved.Pc)
        {
            if (!SessionValidation.Entity(item.Entity) || !SessionValidation.Map(item.Origin) || !Enum.IsDefined(item.Kind.Type) ||
                !Admitted(item.Kind.Type)) return GameSessionFailure.InvalidItem;
            if (inventory.Taken.Contains(item.Entity) || destroyed.Contains(item.Entity) ||
                item.Entity.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal)) return GameSessionFailure.InvalidSnapshot;
            inventory.Add(item);
        }
        // Made items (ARC-TECHNOLOGY-004): made:n, an admitted type, not deleted, each once. Since ARC-WORLD-055 the PC can take a made
        // item from an NPC (with or without a hero), so the list keeps entry order, not number order.
        foreach (var item in saved.Made)
        {
            if (!Enum.IsDefined(item.Kind.Type) || !Admitted(item.Kind.Type)) return GameSessionFailure.InvalidItem;
            if (SessionMadeItem.Number(item.Entity) is null || destroyed.Contains(item.Entity) || inventory.Taken.Contains(item.Entity))
                return GameSessionFailure.InvalidSnapshot;
            inventory.Add(item);
        }
        // ARC-WORLD-071: the given items by entity: a kit item only with a hero and within the kit's numbers (checked below), a taken item
        // with a valid origin map; the gold piles by entity, 1 or more coins, not deleted.
        if (saved.Given.Count > limits.MaxNpcItems || saved.Piles.Count > limits.MaxGoldRecords) return GameSessionFailure.BudgetExceeded;
        string? lastGiven = null;
        foreach (var item in saved.Given)
        {
            if (!SessionValidation.Entity(item.Entity) || lastGiven is not null && string.CompareOrdinal(lastGiven, item.Entity) >= 0 || destroyed.Contains(item.Entity))
                return GameSessionFailure.InvalidSnapshot;
            lastGiven = item.Entity;
            var fits = item.Origin is { } origin
                ? SessionValidation.Map(origin) && HeroDomain.KitNumber(item.Entity) is null && !item.Entity.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal)
                : hero && HeroDomain.KitNumber(item.Entity) is not null;
            if (!fits) return GameSessionFailure.InvalidSnapshot;
            inventory.Hero.SetGiven(item);
        }
        if (inventory.RestorePiles(saved.Piles, destroyed) is not GameSessionFailure.None and var badPile) return badPile;
        // ARC-WORLD-055: the made items added to NPCs, by NPC entity in ordinal order, each list non-empty and within one list's bound;
        // the same item rules as the hero's made items, and no item held twice. ARC-WORLD-071: an entry may also be a given item (its
        // record above) or a made gold pile (with its pile record).
        if (saved.Npcs.Sum(npc => (long)(npc.Items?.Count ?? 0)) > limits.MaxNpcItems) return GameSessionFailure.BudgetExceeded;
        string? previous = null;
        foreach (var npc in saved.Npcs)
        {
            if (npc?.Items is null || !SessionValidation.Entity(npc.Npc) || npc.Npc.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) ||
                npc.Items.Count is 0 or > SessionMapInventorySeed.MaxListLength || previous is not null && string.CompareOrdinal(previous, npc.Npc) >= 0)
                return GameSessionFailure.InvalidSnapshot;
            previous = npc.Npc;
            // ARC-WORLD-090: a container's list (a barter window's sales).
            foreach (var item in npc.Items)
            {
                // A gold item is only a made pile with its record.
                var pile = item.Kind.Type == SessionItemType.Gold && inventory.Piles.ContainsKey(item.Entity);
                if (!Enum.IsDefined(item.Kind.Type) || !Admitted(item.Kind.Type) && !pile) return GameSessionFailure.InvalidItem;
                var given = inventory.Hero.IsGiven(item.Entity);
                // ARC-WORLD-083: only a made item keeps a complexity of its own (a given item's seed answers; a pile has none).
                if ((SessionMadeItem.Number(item.Entity) is null) != given || pile && given || (given || pile) && item.Complexity != 0 ||
                    given && !KitAdmitted(item.Kind.Type) && HeroDomain.KitNumber(item.Entity) is not null ||
                    destroyed.Contains(item.Entity) || inventory.Taken.Contains(item.Entity))
                    return GameSessionFailure.InvalidSnapshot;
                if (npc.Container) inventory.AddToContainer(npc.Npc, item); else inventory.AddToNpc(npc.Npc, item);
                inventory.Taken.Add(item.Entity);
            }
        }
        // ARC-WORLD-059: the hero's items placed on the ground: a kit item only with a hero, a taken item with its origin map, a made
        // item by its number; a valid map and cell; not deleted and listed once in the whole inventory. Each stays taken.
        // A placed kit item's number lies within the kit's numbers (the kit, its placed and its deleted items together).
        var kitNumbers = saved.Kit.Count + placedKit.Count + destroyed.Count(entity => HeroDomain.KitNumber(entity) is not null);
        foreach (var item in saved.Placed)
        {
            // Only the hero's drops place an item; ARC-WORLD-081: a script creates an item with or without a hero.
            if (!hero && item?.Source != SessionPlacedSource.Created) return GameSessionFailure.InvalidSnapshot;
            // ARC-UI-091: a gold pile the hero dropped is a made item with a coin record.
            var droppedGold = item?.Kind.Type == SessionItemType.Gold && item.Source == SessionPlacedSource.Made && inventory.Piles.ContainsKey(item.Entity);
            // ARC-WORLD-5752 (owner decision 2026-12-25): a key of a map's data lies on another map where the body of its holder decayed; its origin is checked below.
            var mapKey = item is { Kind.Type: SessionItemType.Key, Source: SessionPlacedSource.Pc };
            if (item is null || !SessionValidation.Entity(item.Entity) || !Enum.IsDefined(item.Source) || !Enum.IsDefined(item.Kind.Type) ||
                !Admitted(item.Kind.Type) && !droppedGold && !mapKey) return GameSessionFailure.InvalidItem;
            var sourceFits = item.Source switch
            {
                SessionPlacedSource.Kit => HeroDomain.KitNumber(item.Entity) is { } number && number <= kitNumbers && item.Origin is null,
                SessionPlacedSource.Made or SessionPlacedSource.Created => SessionMadeItem.Number(item.Entity) is not null && item.Origin is null &&
                    (item.Source == SessionPlacedSource.Made || KitAdmitted(item.Kind.Type)),
                _ => item.Origin is { } origin && SessionValidation.Map(origin) && HeroDomain.KitNumber(item.Entity) is null &&
                    !item.Entity.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal),
            };
            if (!sourceFits || !SessionValidation.Map(item.Map) || !GameSessionOwner.DropCellFits(item.Cell) || destroyed.Contains(item.Entity) ||
                inventory.Taken.Contains(item.Entity)) return GameSessionFailure.InvalidSnapshot;
            inventory.Hero.AddPlaced(item);
            inventory.Taken.Add(item.Entity);
        }
        // ARC-SCRIPT-2594 (IV8): a last-drop tile names an item that exists, is off the ground now and is held by the hero or an NPC (or still taken), within the bound.
        if (saved.LastDrops.Count > HeroLists.MaxLastDrops) return GameSessionFailure.BudgetExceeded;
        foreach (var drop in saved.LastDrops)
        {
            if (!SessionValidation.Entity(drop.Entity) || !GameSessionOwner.DropCellFits(drop.Cell) || destroyed.Contains(drop.Entity) || inventory.PlacedItem(drop.Entity) is not null ||
                inventory.Hero.PlaceOf(drop.Entity) is null && inventory.NpcOf(drop.Entity) is null && !inventory.Taken.Contains(drop.Entity)) return GameSessionFailure.InvalidSnapshot;
            if (!inventory.Hero.RestoreLastDrop(drop.Entity, drop.Cell)) return GameSessionFailure.InvalidSnapshot;
        }
        // ARC-WORLD-071: every given item is in an NPC's list, and a given kit item lies within the kit's numbers; a pile record names no
        // item of the hero's (a seed pile, or a made pile in an NPC's list).
        foreach (var item in inventory.Hero.GivenAll)
            if (inventory.NpcOf(item.Entity) is null || item.Origin is null && HeroDomain.KitNumber(item.Entity) > kitNumbers) return GameSessionFailure.InvalidSnapshot;
        foreach (var entity in inventory.Piles.Keys)
        {
            // ARC-UI-091: a pile may lie on the ground, a gold item the hero dropped.
            if (inventory.PlacedItem(entity) is { } lying)
            {
                if (lying.Kind.Type != SessionItemType.Gold || lying.Source != SessionPlacedSource.Made) return GameSessionFailure.InvalidSnapshot;
                continue;
            }
            if (SessionMadeItem.Number(entity) is not null && inventory.NpcOf(entity) is null || inventory.Hero.InPack(entity) ||
                inventory.NpcOf(entity) is { } holder && inventory.AddedTo(holder).First(item => item.Entity == entity).Kind.Type != SessionItemType.Gold)
                return GameSessionFailure.InvalidSnapshot;
        }
        // A deleted item is hidden from every seed, from pickup and from loot, like a taken one.
        foreach (var entity in destroyed) inventory.Taken.Add(entity);
        // ARC-WORLD-090: the identified items by entity in ordinal order, within the bound, none deleted.
        if (saved.Identified.Count > SessionInventoryState.MaxIdentified) return GameSessionFailure.BudgetExceeded;
        string? lastIdentified = null;
        foreach (var entity in saved.Identified)
        {
            if (!SessionValidation.Entity(entity) || lastIdentified is not null && string.CompareOrdinal(lastIdentified, entity) >= 0 || destroyed.Contains(entity))
                return GameSessionFailure.InvalidSnapshot;
            lastIdentified = entity;
            inventory.Identified.Add(entity);
        }
        // ARC-SCRIPT-1279: the item fields by entity in ordinal order, within the bound, none empty, none of a deleted item.
        if (saved.ItemFields.Count > SessionInventoryState.MaxItemFields) return GameSessionFailure.BudgetExceeded;
        string? lastFielded = null;
        foreach (var row in saved.ItemFields)
        {
            if (row is null || !SessionValidation.Entity(row.Entity) || row.Writes.IsEmpty || lastFielded is not null && string.CompareOrdinal(lastFielded, row.Entity) >= 0 || destroyed.Contains(row.Entity))
                return GameSessionFailure.InvalidSnapshot;
            lastFielded = row.Entity;
            inventory.ItemFields.Add(row.Entity, row.Writes);
        }
        // ARC-RES-1441 (schema 95): the arranged slots of seed holders by holder entity in ordinal order, within the bound, none empty: a holder (a container or an NPC of a map),
        // its items in strictly ascending ordinal order, none deleted, each in a cell of the largest grid.
        if (saved.HolderSlots.Count > SessionInventoryState.MaxHolderSlots) return GameSessionFailure.BudgetExceeded;
        string? lastArranged = null;
        foreach (var row in saved.HolderSlots)
        {
            if (row?.Slots is null || row.Slots.Count == 0 || row.Slots.Count > InventoryGridRules.Columns * InventoryGridRules.ContainerRows || !SessionEventKinds.RestockHolder(row.Holder) ||
                lastArranged is not null && string.CompareOrdinal(lastArranged, row.Holder) >= 0) return GameSessionFailure.InvalidSnapshot;
            lastArranged = row.Holder;
            var slots = new SortedDictionary<string, int>(StringComparer.Ordinal);
            string? lastItem = null;
            foreach (var slot in row.Slots)
            {
                if (!SessionValidation.Entity(slot.Item) || slot.Slot is < 0 or >= InventoryGridRules.Columns * InventoryGridRules.ContainerRows || destroyed.Contains(slot.Item) ||
                    lastItem is not null && string.CompareOrdinal(lastItem, slot.Item) >= 0) return GameSessionFailure.InvalidSnapshot;
                lastItem = slot.Item;
                slots.Add(slot.Item, slot.Slot);
            }
            inventory.HolderSlots.Add(row.Holder, slots);
        }
        // ARC-WORLD-094: the highest discarded made number.
        if (saved.LastDiscardedMade < 0) return GameSessionFailure.InvalidSnapshot;
        inventory.LastDiscardedMade = saved.LastDiscardedMade;
        // ARC-WORLD-100: the generated-once containers by map and then entity in ordinal order, within the bound.
        if (saved.Generated.Count > SessionInventoryState.MaxGenerated) return GameSessionFailure.BudgetExceeded;
        SessionGeneratedContainer? lastGenerated = null;
        foreach (var row in saved.Generated)
        {
            if (row.Map.RuntimeMap < 1 || !SessionEventKinds.RestockHolder(row.Entity) || lastGenerated is { } before &&
                (before.Map.RuntimeMap > row.Map.RuntimeMap || before.Map == row.Map && string.CompareOrdinal(before.Entity, row.Entity) >= 0))
                return GameSessionFailure.InvalidSnapshot;
            lastGenerated = row;
            inventory.Generated.Add(row);
        }
        // ARC-WORLD-103: the dressed NPCs by entity in ordinal order, within the bound: an NPC (an object of a map), its worn items in
        // ascending slots, each item worn once and not deleted.
        if (saved.NpcWorn.Count > SessionInventoryState.MaxNpcWorn) return GameSessionFailure.BudgetExceeded;
        string? lastDressed = null;
        var wornItems = new HashSet<string>(StringComparer.Ordinal);
        foreach (var npc in saved.NpcWorn)
        {
            if (npc?.Worn is null || !SessionEventKinds.RestockHolder(npc.Npc) || lastDressed is not null && string.CompareOrdinal(lastDressed, npc.Npc) >= 0)
                return GameSessionFailure.InvalidSnapshot;
            lastDressed = npc.Npc;
            var record = new SortedDictionary<Arcanum.Simulation.Equipment.EquipmentSlot, string>();
            foreach (var worn in npc.Worn)
                if (!Enum.IsDefined(worn.Slot) || !SessionValidation.Entity(worn.Item) || destroyed.Contains(worn.Item) || !wornItems.Add(worn.Item) ||
                    !record.TryAdd(worn.Slot, worn.Item) || record.Keys.Last() != worn.Slot) return GameSessionFailure.InvalidSnapshot;
            inventory.NpcWorn.Add(npc.Npc, record);
        }
        // ARC-RENDER-4176: the NPCs whose body art the hooks wrote name a holder, in ascending order, within the dressed NPCs' bound.
        if (saved.NpcBodyArt.Count > SessionInventoryState.MaxNpcWorn) return GameSessionFailure.BudgetExceeded;
        string? lastBodyArt = null;
        foreach (var npc in saved.NpcBodyArt)
        {
            // The session marks only an NPC it holds a worn record for (the record can be empty), so a mark without one is no save of this session.
            if (!SessionEventKinds.RestockHolder(npc) || !inventory.NpcWorn.ContainsKey(npc) || lastBodyArt is not null && string.CompareOrdinal(lastBodyArt, npc) >= 0) return GameSessionFailure.InvalidSnapshot;
            lastBodyArt = npc;
            inventory.NpcBodyArt.Add(npc);
        }
        // ARC-SCRIPT-042: the kept item script slots by entity in ordinal order and then by point, within the bound; a slot of an object
        // point (not the dialog-override one) of an item that was not deleted, with a script number 0..99999.
        if (saved.ScriptSlots.Count > SessionItemScripts.MaxStoredSlots) return GameSessionFailure.BudgetExceeded;
        SessionItemScriptSlot? lastSlot = null;
        foreach (var slot in saved.ScriptSlots)
        {
            if (slot is null || !SessionValidation.Entity(slot.Entity) || slot.Point is < 0 or >= ScrPoint.Count || slot.Point == ScrPoint.DialogOverride ||
                slot.Script is < 0 or > Arcanum.Data.Scripts.ScrCatalogue.MaxScriptNumber || destroyed.Contains(slot.Entity) || lastSlot is not null &&
                (string.CompareOrdinal(lastSlot.Entity, slot.Entity) is var order && (order > 0 || order == 0 && lastSlot.Point >= slot.Point)))
                return GameSessionFailure.InvalidSnapshot;
            lastSlot = slot;
            inventory.ScriptSlots[(slot.Entity, slot.Point)] = new(slot.Script, slot.LocalFlags, slot.Counters);
        }
        if (inventory.RestoreAmmo(saved.Ammo, limits, destroyed) is not GameSessionFailure.None and var badStack) return badStack;
        return inventory.RestoreWeights(saved.Weights, destroyed);
    }
}
