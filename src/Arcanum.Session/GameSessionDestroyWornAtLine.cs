using Arcanum.Simulation.Equipment;

namespace Arcanum.Session;

/// <summary>
/// ARC-SCRIPT-4471 (ledger IAT35): the removal scripts of a worn item the critical's "destroy weapon" step (or a deleting break) destroys, run at their lines. Contract: docs/research/ledger/scripts.md.
/// </summary>
public sealed partial class GameSessionOwner
{
    /// <summary>
    /// The object destroy (0x43CCA0) of an item a critter wears, after its destroy point (2) allowed it: the item leaves the list and its worn place first (0x466E00 → 0x467860), then the wield-off script (25) and the
    /// remove-item script (28) run with the holder as the triggerer, each applying every effect group at its line; the deletion follows (the original places the item on the holder's tile and marks it destroyed last). Done
    /// for an item that has the points, whatever map is shown (ARC-SCRIPT-4627); false (no host or wearer context, no room for the worn record, revisions spent) leaves the destroy without removal scripts to the caller, which cannot refuse it. A script never undoes the destroy; an item a line destroyed is not destroyed again.
    /// Limits: the unwear item spells (0x4CBFC0) are not run here, and the item stays in the holder's list during the two scripts (the session has no off-list state).
    /// </summary>
    private bool DestroyWornAtLine(string entity, EquipmentSlot? heroSlot)
    {
        if (_revision >= long.MaxValue - 4 - TransferMoveRevisions) return false;
        if (heroSlot is { } slot)
        {
            if (HeroDropHost(slot) is not { } host) return false;
            var worn = _equipment.Worn[slot];
            return RunDestroyRemoval(entity, host, SessionEventKinds.PlayerEntity, worn.Item.MagickTechComplexity, worn.ScriptPoints.Contains(SessionScriptPoint.WieldOff),
                worn.ScriptPoints.Contains(SessionScriptPoint.RemoveItem), null, false, null);
        }
        var npc = _inventory.NpcOf(entity) ?? _inventory.Seeds.Values.Select(listing => listing.HolderOf.GetValueOrDefault(entity)).FirstOrDefault(of => of is not null);
        if (npc is null || QueryHolderItems(npc)?.FirstOrDefault(listed => listed.Entity == entity) is not { } item || !item.Facts.Worn) return false;
        var facts = item.Facts;
        // The unwear needs the NPC's worn record, as the take-off does: one that does not fit the saved budget runs nothing.
        if (!WornRecordFits(npc)) return false;
        var context = NpcDropContext(npc, facts);
        if (context is null) return false;
        return RunDestroyRemoval(entity, context.Host, npc, facts.Complexity, facts.HasScript(SessionScriptPoint.WieldOff), facts.HasScript(SessionScriptPoint.RemoveItem), npc, true, new NpcWearer(npc, context.Target, NpcStatsOverSheet(npc, context.Stored)));
    }

    private bool RunDestroyRemoval(string entity, ISessionItemScriptHost host, string triggerer, int complexity, bool wieldOff, bool removeOwn, string? npc, bool npcTriggerer, NpcWearer? wearer)
    {
        if (npc is not null)
        {
            UnwearNpcItem(npc, entity);
            MarkCheckWield(npc);
        }
        else if (_equipment.SlotOf(entity) is { } held) _equipment.Worn.Remove(held);
        Revise();
        var runs = new ItemScriptRuns(this, host, _actor.Map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [entity] = complexity }) { RemovedFrom = wearer, NpcTriggerer = npcTriggerer, AtLine = true };
        RunDropRemovalAtLine(runs, entity, triggerer, wieldOff, removeOwn);
        try { ItemRunOutput?.Invoke(runs.Messages, runs.EyeCandies); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or OverflowException) { }
        return true;
    }
}
