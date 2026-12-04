using Arcanum.Simulation.Equipment;
using Arcanum.Scripting.Scr;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-2854 (ledger IE3, TQ20; exe read 0x467860, 0x43CCA0, 0x447220): the remove-item script (point 28) of an item the session deletes out of a holder's list. The original's removal (0x466E00 → 0x467860) unlinks the item from the holder and only
/// then runs point 28 with the holder as the triggerer and the item as the attachee, ignoring the result; every destroy of an item that has a parent goes through it (the destroy script, point 2, first). The session runs it for the destroy paths that have
/// a script host: the script action destroy item named, the used-up item of the hero, and an item an NPC's script or craft deletes from its own list.
/// </summary>
public sealed partial class GameSessionOwner
{
    // What the removal's script came to: a result the move ends with (a refusal), or the prepared run (null when the item has no point 28). The runs are committed by the caller with its own change, one revision.
    private sealed record RemovalScripted(InventoryMutationResult? Done, ItemScriptRuns? Runs);

    // The item's script row belongs to another attached map and the host reads no row of it (ARC-SCRIPT-4017): such a run is refused, never skipped.
    private bool ItemRowOfOtherMap(string item, ISessionItemScriptHost? scripts)
    {
        foreach (var (map, seed) in _inventory.Seeds)
            if (map != _actor.Map && seed.Items.ContainsKey(item)) return !ReadsCarriedRow(item, scripts);
        return false;
    }

    /// <summary>
    /// ARC-SCRIPT-2854 (IE3): runs the remove-item script (28) of <paramref name="item"/> as the removal from <paramref name="holder"/> (null: the hero) does, with the holder as the triggerer and the item as the attachee, under
    /// <see cref="SessionItemScripts.Admission"/> and prepared, not committed: a run the session cannot apply, a host callback that changed what the move rests on or an item whose row belongs to another map that the host does not read refuses the destroy before any effect.
    /// Without a point 28 nothing runs.
    /// </summary>
    private RemovalScripted RunRemovalScript(string item, string? holder, IReadOnlyList<int> points, ISessionItemScriptHost scripts, Func<string, SessionNpcWieldScripts?>? wearerOf = null) =>
        RunRemovalScripts([(item, points)], holder, scripts, wearerOf);

    /// <summary>
    /// ARC-SCRIPT-2880 (IE3): the same for several items one destroy takes out of the dying holder in order (the inventory-on-destroy walk, IE3): one run set, so a later run reads what the earlier ones did. Items without a point 28 run nothing.
    /// ARC-SCRIPT-2885 (PI2, VP1; the removal's wield-off step for a worn slot): an item the NPC holder WORE when it is taken out (the removal sees its inventory location 1000..1008) runs its wield-off script (25) first, then 28, per item, 25 with no other gate (the
    /// holder's life or destroy state is not asked). The NPC is then the wearer of the runs (its stats and effect list, <paramref name="wearerOf"/>, default <see cref="NpcWearerScripts"/>); with no context for it, an item with a worn point 25 refuses the
    /// removal (<see cref="GameSessionFailure.ItemScriptUnsupported"/>, as a drop's script no host ran), the original's runs being not skippable here.
    /// </summary>
    private RemovalScripted RunRemovalScripts(IReadOnlyList<(string Item, IReadOnlyList<int> Points)> items, string? holder, ISessionItemScriptHost scripts, Func<string, SessionNpcWieldScripts?>? wearerOf = null) =>
        RunRemovalScripts([.. items.Select(item => (item.Item, holder, item.Points))], scripts, wearerOf);

    /// <summary>
    /// ARC-SCRIPT-2903 (IE3): the same for items that leave several holders in one step (the created critters one destroy takes out, each item run with its own dying holder as the triggerer, in the order given): one run set, so a later run reads what the earlier ones did.
    /// ARC-SCRIPT-2885: a worn item's 25 runs with the NPC as the wearer of the whole set, so worn 25 items of two different holders in one set are refused (a limit: <see cref="GameSessionFailure.ItemScriptUnsupported"/>).
    /// </summary>
    private RemovalScripted RunRemovalScripts(IReadOnlyList<(string Item, string? Holder, IReadOnlyList<int> Points)> items, ISessionItemScriptHost scripts, Func<string, SessionNpcWieldScripts?>? wearerOf = null)
    {
        var scripted = items
            .Select(item => (item.Item, item.Holder, Points: WithCarriedRemovalPoints(item.Item, item.Points, scripts)))
            .Select(item => (item.Item, item.Holder, WieldOff: item.Holder is not null && item.Points.Contains(SessionScriptPoint.WieldOff) && KnownNpc(item.Holder) && NpcItemWorn(item.Holder, item.Item), Remove: item.Points.Contains(SessionScriptPoint.RemoveItem)))
            .Where(item => item.WieldOff || item.Remove).ToArray();
        if (scripted.Length == 0) return new(null, null);
        if (scripted.Any(item => ItemRowOfOtherMap(item.Item, scripts))) return new(RejectItem(GameSessionFailure.ItemScriptUnsupported), null);
        NpcWearer? wearer = null;
        var wearers = scripted.Where(item => item.WieldOff).Select(item => item.Holder!).Distinct(StringComparer.Ordinal).ToArray();
        if (wearers.Length > 1) return new(RejectItem(GameSessionFailure.ItemScriptUnsupported), null);
        if (wearers.Length == 1)
        {
            SessionNpcWieldScripts? context;
            try { context = (wearerOf ?? NpcWearerScripts)?.Invoke(wearers[0]); }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException) { context = null; }
            if (context is null) return new(RejectItem(GameSessionFailure.ItemScriptUnsupported), null);
            wearer = new NpcWearer(wearers[0], context.Target, NpcStatsOverSheet(wearers[0], context.Stored));
        }
        // As LootItem's runs, made before the commit: the admitted commands read nothing the unlink changes, so running before it is the same as after (the original runs the script after the unlink).
        var (revision, map, flagVersion) = (_revision, _actor.Map, _flags.Version);
        var complexities = scripted.ToDictionary(item => item.Item, item => _inventory.Weights.TryGetValue(item.Item, out var weight) ? weight.Complexity : 0, StringComparer.Ordinal);
        var runs = new ItemScriptRuns(this, scripts, map.RuntimeMap, complexities, wearer) { NpcTriggerer = scripted.All(item => item.Holder is not null && KnownNpc(item.Holder)) };
        foreach (var item in scripted)
        {
            if (item.WieldOff) runs.Run(SessionScriptPoint.WieldOff, item.Item, item.Holder!, null);
            if (runs.Failure != GameSessionFailure.None) break;
            if (item.Remove) runs.Run(SessionScriptPoint.RemoveItem, item.Item, item.Holder ?? SessionEventKinds.PlayerEntity, null);
            if (runs.Failure != GameSessionFailure.None) break;
        }
        ThrowIfDisposed();
        if (_revision != revision || _actor.Map != map || _flags.Version != flagVersion) return new(RejectItem(GameSessionFailure.StaleVersion) with { Scripts = runs.Runs }, null);
        if (runs.Failure == GameSessionFailure.None) runs.Prepare();
        if (runs.Failure != GameSessionFailure.None) return new(RejectItem(runs.Failure) with { Scripts = runs.Runs }, null);
        return new(null, runs);
    }

    // ARC-SCRIPT-2885: whether the NPC wears the item as the removal sees it (inventory location 1000..1008): the record of an NPC the session dressed decides (ARC-WORLD-103), else the item's row in the shown map's seed; body armour (slot 1006) the
    // session's durability record shows broken was taken off by the break (its original location -1 then, ledger AR8, QueryNpcBodyArmorTakenOff), so no 25 runs for it again.
    private bool NpcItemWorn(string npc, string item) =>
        _inventory.NpcWorn.TryGetValue(npc, out var worn) ? worn.ContainsValue(item)
            : NpcItemSeed(npc, item) is { } row && row.Facts.Worn && !(row.Facts.InventoryLocation == (int)EquipmentSlot.Armor && _durability.Records.TryGetValue(item, out var condition) && condition.Broken);
}
