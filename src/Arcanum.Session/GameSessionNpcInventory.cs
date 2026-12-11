namespace Arcanum.Session;

/// <summary>
/// ARC-WORLD-055: the session's store of NPC inventory changes, keyed by the NPC's entity identity (the entity of its home map), so
/// one NPC's changes follow it wherever it stands, as the original carries a follower with its inventory (ledger NI1–NI5). A
/// change is a made item added to the NPC (<c>made:n</c>, numbered with the hero's made items) or an item of its list deleted
/// (the durability deletion, ARC-WORLD-053). An item the PC takes from the NPC (loot, negative <c>IN</c>) leaves it as before;
/// a made item then joins the hero's made items. <see cref="QueryMapInventory"/> lists each NPC's seed items and then its
/// added items. Contract: docs/world/inventory-runtime.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>Detached copy of the made items the session added to an NPC, in the order they entered its list (empty when none).
    /// Throws for an invalid entity id. ARC-WORLD-090: a container's list (a barter window's sales) is not an NPC's: empty.</summary>
    public IReadOnlyList<SessionMadeItem> QueryNpcInventory(string npc)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(npc)) throw new ArgumentException("Invalid entity id.", nameof(npc));
        if (_inventory.Lists.IsContainer(npc)) return [];
        // ARC-WORLD-071: the kit and taken items the hero gave the NPC are its list's too, but not made items (QueryGivenItems).
        return Array.AsReadOnly(_inventory.AddedTo(npc).Where(item => !_inventory.Hero.IsGiven(item.Entity)).ToArray());
    }

    /// <summary>
    /// Adds a new made item of <paramref name="kind"/> to the end of an NPC's list (the creation 0x4ED8B0 and the transfer 0x4617F0
    /// into the NPC, as the NPC crafter's product enters its inventory). The NPC must be known to the session: an NPC holder of an
    /// attached seed, a party record, or an NPC that already holds added items (<see cref="GameSessionFailure.UnknownHolder"/>);
    /// its life is the caller's concern. The item is <c>made:n</c>, one past every made number the session knows. Refused before
    /// any effect: an invalid input (<see cref="GameSessionFailure.InvalidItem"/>), the version, an item type the lists do not
    /// admit (<see cref="GameSessionFailure.ItemTypeUnsupported"/>: gold, keys, key rings), ammunition without its type and units
    /// or with a type out of 0..3 or negative units (<see cref="GameSessionFailure.InvalidAmmo"/>), a full list
    /// (<see cref="SessionMapInventorySeed.MaxListLength"/> with the NPC's current seed items) or store
    /// (<see cref="GameSessionLimits.MaxNpcItems"/>) or no free made number (<see cref="GameSessionFailure.BudgetExceeded"/>), the
    /// revision, then the host's insert check for the NPC (<see cref="GameSessionFailure.InsertRefused"/>; a call back into the
    /// owner from it, a seed attach included, is <see cref="GameSessionFailure.StaleVersion"/>). One revision. ARC-WORLD-066: ammunition
    /// (<paramref name="ammo"/>: its type and units) merges into the NPC's stack of the same prototype when it holds one (the stack's
    /// units grow, no item is added: <see cref="InventoryMutationResult.Item"/> names the stack), as the original's insertion does;
    /// a sum that does not fit 32 bits is refused (<see cref="GameSessionFailure.BudgetExceeded"/>).
    /// ARC-SCRIPT-2912: a new item (no merge) runs its prototype's get (4) and insert-item (21) scripts through <paramref name="scripts"/> with the NPC as the triggerer (<see cref="GiveGoldToNpcFromNothing"/>'s rules): the result lists the runs and lines, a get script that skips the default refuses the move
    /// (<see cref="GameSessionFailure.InsertRefused"/>, <see cref="InventoryMutationResult.DeclinedBy"/>), and a prototype with such a script and no host is refused (<see cref="GameSessionFailure.ItemScriptUnsupported"/>). ARC-SCRIPT-2909 (ledger TQ19, NT2): ammunition that joins the NPC's stack of its prototype is a created object too: it runs its prototype's get (4) script before the insert check and its insert-item (21) script before it is destroyed after the units are added, with the NPC as the triggerer, with the same refusals and results as a new item.
    /// </summary>
    public InventoryMutationResult AddItemToNpc(GameSessionVersion expected, string npc, SessionItemKind kind, SessionInsertCheck insertCheck,
        (int AmmoType, int Units)? ammo = null, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(insertCheck);
        if (!SessionValidation.Entity(npc) || npc.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) || !Enum.IsDefined(kind.Type))
            return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (!KnownNpc(npc)) return RejectItem(GameSessionFailure.UnknownHolder);
        if (!InventoryDomain.Admitted(kind.Type)) return RejectItem(GameSessionFailure.ItemTypeUnsupported);
        if ((kind.Type == SessionItemType.Ammo) != ammo.HasValue || ammo is { } given && (given.AmmoType is < 0 or >= SessionAmmoRecord.AmmoTypes || given.Units < 0))
            return RejectItem(GameSessionFailure.InvalidAmmo);
        if (ammo is { } units && NpcStacks(npc).Where(pair => pair.Prototype == kind.Prototype).Select(pair => pair.Stack).Cast<SessionAmmoRecord?>().FirstOrDefault() is { } stack)
            return MergeIntoNpc(npc, stack, units.Units, insertCheck, kind, scripts);
        if (ammo is not null && _inventory.Ammo.Count >= _limits.MaxAmmoRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
        // ARC-SCRIPT-2912 (ledger TQ19): the new item moves in through the fresh path 0x4617F0 → 0x461810 → 0x466640, as a restock item or a new pile does: its get (4) script runs before the insert check and its insert-item (21) script
        // at the end, both with the NPC as the triggerer and from the prototype's array (NewNpcEntry); a refused or stale move reports the runs it made.
        var report = new CreatedScripts();
        var made = NewNpcEntry(npc, kind, InventoryDomain.MadeFacts(kind), insertCheck, out var refusal, scripts: scripts, report: report,
            record: ammo is { } kept ? (item, _) => _inventory.Ammo[item.Entity] = new(item.Entity, kept.AmmoType, kept.Units) : null, recordsFull: ammo is not null ? AmmoRecordsFull : null);
        if (made is null) return refusal!.Value;
        Revise();
        return report.Apply(new(GameSessionDisposition.Changed, GameSessionFailure.None, made.Value.Entity, SessionInsertVerdict.Accepted, Version));
    }

    // ARC-WORLD-066: ammunition added to an NPC that holds a stack of its prototype only grows that stack (the inserted object is
    // destroyed in the original); the host's insert check still answers for the NPC. ARC-SCRIPT-2909: the inserted object runs its get (4) and insert-item (21) scripts first (NewNpcEntry, merge mode).
    private InventoryMutationResult MergeIntoNpc(string npc, SessionAmmoRecord stack, int units, SessionInsertCheck insertCheck, SessionItemKind kind, ISessionItemScriptHost? scripts)
    {
        if ((long)stack.Units + units > int.MaxValue) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (!_inventory.Ammo.ContainsKey(stack.Entity) && _inventory.Ammo.Count >= _limits.MaxAmmoRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        var report = new CreatedScripts();
        var incoming = NewNpcEntry(npc, kind, InventoryDomain.MadeFacts(kind) with { AmmoType = stack.AmmoType, Quantity = units }, insertCheck, out var refusal, scripts: scripts, report: report, mergeInto: stack, record: (_, _) => RaiseStack(stack, units));
        if (incoming is null) return refusal!.Value;
        Revise();
        return report.Apply(new(GameSessionDisposition.Changed, GameSessionFailure.None, stack.Entity, SessionInsertVerdict.Accepted, Version));
    }

    /// <summary>
    /// Deletes an item from an NPC's current list (the object destruction 0x43CCA0, as the NPC crafter's components are consumed):
    /// a made item the session added to the NPC, or an item of its list in an attached seed that is still there. The deletion is
    /// the durability one (ARC-WORLD-053): the item is hidden from every seed, its condition record dropped and it is recorded as
    /// deleted (<see cref="IsItemDestroyed"/>). No item script runs. Refused before any effect: an invalid input
    /// (<see cref="GameSessionFailure.InvalidItem"/>), the version, an NPC the session does not know
    /// (<see cref="GameSessionFailure.UnknownHolder"/>), an item not in its current list (<see cref="GameSessionFailure.ItemNotAvailable"/>),
    /// a worn item (<see cref="GameSessionFailure.WornItemUnsupported"/>: unequipping an NPC is not modelled; ARC-WORLD-103: worn as the
    /// session's lists show it, a dressed NPC's record over its map data), a full durability
    /// budget (<see cref="GameSessionFailure.BudgetExceeded"/>), the revision. One revision.
    /// </summary>
    public InventoryMutationResult RemoveItemFromNpc(GameSessionVersion expected, string npc, string item, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(npc) || npc.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) || !SessionValidation.Entity(item))
            return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (NpcItemRemovalRefusalCore(npc, item) is { } refusal) return RejectItem(refusal);
        if (scripts is null && NpcItemPoints(npc, item).Contains(SessionScriptPoint.RemoveItem)) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        // ARC-SCRIPT-4442 (IAT39): over a host that applies at a line the item is deleted after its remove-item script ran at its line.
        if (RemovalAtLine(item, npc, NpcItemPoints(npc, item), scripts)) return DestroyAtLine(item, npc, scripts!);
        // ARC-SCRIPT-2854 (IE3): with a script host the removal's remove-item script (28) runs with the NPC as the triggerer, made and prepared before anything applies and committed with the deletion.
        var removal = scripts is null ? new RemovalScripted(null, null) : RunRemovalScript(item, npc, NpcItemPoints(npc, item), scripts);
        if (removal.Done is { } refused) return refused;
        removal.Runs?.Commit();
        DestroyObject(item);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, item, null, Version) { Scripts = removal.Runs?.Runs ?? [], Messages = removal.Runs?.Messages ?? [] };
    }

    /// <summary>ARC-SCRIPT-1590: why <see cref="RemoveItemFromNpc"/> would refuse the item of the NPC, ignoring the version (an unknown holder, an item not in its current list, a worn item, a full durability budget, the revision), or null when it would delete it;
    /// changes nothing. A use script an NPC runs for its own item checks it before it applies any effect, as <see cref="UsedItemDestructionRefusal"/> does for the hero.</summary>
    public GameSessionFailure? NpcItemRemovalRefusal(string npc, string item, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (NpcItemRemovalRefusalCore(npc, item) is { } refusal) return refusal;
        // ARC-SCRIPT-2854: with a script host the dry run of the removal's remove-item script finds a run the session cannot apply before the calling script applies anything.
        // Without one an item with a remove-item script is refused, never deleted with the script skipped (the spell path's spent scroll or food: #2881).
        if (scripts is null && NpcItemPoints(npc, item).Contains(SessionScriptPoint.RemoveItem)) return GameSessionFailure.ItemScriptUnsupported;
        if (scripts is not null && !RemovalAtLine(item, npc, NpcItemPoints(npc, item), scripts) && RunRemovalScript(item, npc, NpcItemPoints(npc, item), scripts).Done is { } dry) return dry.Failure;
        return null;
    }

    // The refusals of the deletion that no script decides.
    private GameSessionFailure? NpcItemRemovalRefusalCore(string npc, string item)
    {
        if (!SessionValidation.Entity(npc) || npc.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) || !SessionValidation.Entity(item)) return GameSessionFailure.InvalidItem;
        if (!KnownNpc(npc)) return GameSessionFailure.UnknownHolder;
        if (_inventory.NpcOf(item) != npc)
        {
            var listed = SeedListing(npc, item);
            if (listed is null) return GameSessionFailure.ItemNotAvailable;
            if (NpcWears(npc, item, listed.Facts)) return GameSessionFailure.WornItemUnsupported;
        }
        // ARC-WORLD-103: a made item a regeneration's wield put on.
        else if (NpcWears(npc, item, InventoryDomain.MadeFacts(default))) return GameSessionFailure.WornItemUnsupported;
        if (!_durability.Records.ContainsKey(item) && _durability.Count >= _limits.MaxDurabilityRecords) return GameSessionFailure.BudgetExceeded;
        if (_revision == long.MaxValue) return GameSessionFailure.RevisionExhausted;
        return null;
    }

    // The script points the session knows of an item in an NPC's current list (its seed row's, the slots kept or inherited); empty for an item not listed.
    private IReadOnlyList<int> NpcItemPoints(string npc, string item) =>
        QueryHolderItems(npc)?.FirstOrDefault(listed => listed.Entity == item) is { } found ? KnownScriptPoints(item, found.Facts) : [];

    /// <summary>An NPC holder of an attached seed, a party record, or an NPC holding added items (ARC-WORLD-090: not a container).</summary>
    private bool KnownNpc(string npc) => _inventory.Lists.HasList(npc) && !_inventory.Lists.IsContainer(npc) || _party.Records.ContainsKey(npc) ||
        _inventory.Seeds.Values.Any(seed => seed.Holders.TryGetValue(npc, out var holder) && holder.Kind == SessionHolderKind.Npc);

    /// <summary>The NPC's seed items still in its list, in every attached seed that lists it as an NPC (ARC-WORLD-090: or the
    /// container's, as a container).</summary>
    private int SeedItemCount(string npc, SessionHolderKind kind = SessionHolderKind.Npc) => _inventory.Seeds.Values
        .Sum(seed => seed.Holders.TryGetValue(npc, out var holder) && holder.Kind == kind
            ? holder.Items.Count(entity => !_inventory.Taken.Contains(entity) && !Dropped(entity)) : 0);

    /// <summary>The seed item of an attached seed that lists <paramref name="item"/> in the NPC's list and still holds it, or null.</summary>
    private SessionSeedItem? SeedListing(string npc, string item)
    {
        if (_inventory.Taken.Contains(item) || Dropped(item)) return null;
        foreach (var seed in _inventory.Seeds.Values)
            if (seed.Holders.TryGetValue(npc, out var holder) && holder.Kind == SessionHolderKind.Npc &&
                seed.HolderOf.TryGetValue(item, out var of) && of == npc) return seed.Items[item];
        return null;
    }
}
