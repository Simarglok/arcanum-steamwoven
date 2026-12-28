namespace Arcanum.Session;

/// <summary>
/// The gold handles that name another critter's stack (the Original setting <c>ItemRuleProfile.StaleGoldHandleSharesStack</c>): the stale handle of an NPC's map row (ARC-DEV-4901, ledger GH1 to GH4) and the handle a generator's raw copy keeps
/// (ledger R6402-1 to R6402-4). Derived, not saved.
/// </summary>
internal sealed class StaleGoldHandles(SessionCore core, InventoryDomain inventory, Func<string, bool> dropped)
{
    // The gold pile each generator copy got with its items, by the copy's entity (null: it held none when it was attached).
    private readonly Dictionary<string, string?> _copied = new(StringComparer.Ordinal);

    /// <summary>Notes the gold pile the generator copy <paramref name="copy"/> lists; the first call for a copy counts.</summary>
    internal void Attach(string copy)
    {
        if (_copied.ContainsKey(copy)) return;
        _copied[copy] = inventory.AddedTo(copy).Where(item => item.Kind.Type == SessionItemType.Gold).Select(item => item.Entity).FirstOrDefault();
    }

    /// <summary>ARC-DEV-4901: the stale gold handle of an NPC the Original setting reads through: the handle of its seed row, until a real gold insert repairs it (GH4: a gold pile the session added to the NPC; the added piles are saved, so
    /// the repair is kept without a schema step).</summary>
    internal bool Active(string npc, out string? handle)
    {
        handle = null;
        if (!core.Rules.Items.StaleGoldHandleSharesStack) return false;
        // A generator copy's handle (R6402-1): the copied pile and later gold in its own list do not repair it.
        if (OfCopy(npc) is { } copied) { handle = copied; return true; }
        foreach (var seed in inventory.Seeds.Values)
            if (seed.Holders.TryGetValue(npc, out var row) && row.Kind == SessionHolderKind.Npc && row.StaleGoldHandle is { } named) handle = named;
        return handle is not null && !inventory.AddedTo(npc).Any(item => item.Kind.Type == SessionItemType.Gold);
    }

    /// <summary>The pile the handle names, with the holder that lists it (its parent). Null when no handle is active, or when the stack is gone (destroyed, taken, dropped or not in an attached seed): the original then reads a dead or released
    /// object (GH8 F0, case a: the destroyed stack's phantom amount; case b: a released slot), which is not modelled; the NPC then has no gold, and its next pile is a new one that repairs the handle (GH3, GH4).</summary>
    internal ((string Entity, int Quantity, SessionItemFacts? Facts) Pile, string Parent)? Pile(string npc)
    {
        if (!Active(npc, out var handle) || handle is null || inventory.Taken.Contains(handle) || dropped(handle)) return null;
        foreach (var seed in inventory.Seeds.Values)
            if (seed.Items.TryGetValue(handle, out var item) && item.Facts is { Kind.Type: SessionItemType.Gold } facts &&
                seed.Holders.Values.FirstOrDefault(row => row.Kind == SessionHolderKind.Npc && row.Items.Contains(handle)) is { } parent)
                return ((handle, inventory.Piles.TryGetValue(handle, out var tracked) ? tracked : facts.Quantity ?? 0, facts), parent.Entity);
        return null;
    }

    // The generator's stack a copy's gold handle still names, or null when the copied pile left the copy's list (or it is no such copy).
    private string? OfCopy(string copy)
    {
        if (!_copied.TryGetValue(copy, out var pile) || pile is null || !inventory.AddedTo(copy).Any(item => item.Entity == pile) || inventory.Objects.CreatedObject(copy)?.Summoner is not { } generator) return null;
        foreach (var seed in inventory.Seeds.Values)
            if (seed.Holders.TryGetValue(generator, out var row) && row.Kind == SessionHolderKind.Npc)
                return row.Items.FirstOrDefault(item => seed.Items[item].Facts.Kind.Type == SessionItemType.Gold);
        return null;
    }
}
