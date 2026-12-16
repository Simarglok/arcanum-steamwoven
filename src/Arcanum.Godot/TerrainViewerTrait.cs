using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-MAGIC-046 (MA-8 second slice, the host's half of ARC-MAGIC-040; ledger TR6): what the original does around the Trait component's monster body for the hero's equipment.
// The restore chooses the best items for every slot again (0x4654F0). The cast host tells it by the TraitRestored line; the work is queued and done at the next frame, because the cast host's log is flushed
// from inside a cast and the item functions may rebuild that host. The apply's take-off of every worn item is the session's (ARC-SCRIPT-4679, ARC-SCRIPT-4683), as is an NPC's choice at the restore
// (ARC-SCRIPT-4612); here an NPC only changes its body (TerrainViewerTraitBody).
public partial class TerrainViewerApp
{
    // The hero's pending best-items steps, one for each restore.
    private int _traitRestores;
    // For the smoke: what the last best-items call did.
    private protected string _traitEquipmentResult = "none";

    /// <summary>A cast host log entry of the hero's monster body: queues the best-items choice of a restore.</summary>
    private void TakeTraitEvent(SpellCastEvent entry)
    {
        if (entry.Kind is not (SpellCastEventKind.TraitApplied or SpellCastEventKind.TraitRestored) || entry.Object != SessionSpellCaster.Hero) return;
        // ARC-MAGIC-1219 (L5): a monster body that did not read is tried again at the next Trait apply (a read failure of the data is deterministic and the same failure twice stops there; an I/O error need not be).
        if (entry.Kind == SpellCastEventKind.TraitApplied)
            foreach (var failed in _heroBodyFailures.Keys.Where(body => body.IsMonster).ToArray()) _heroBodyFailures.Remove(failed);
        else if (_traitRestores < 64) _traitRestores++;
    }

    /// <summary>The frame's equipment steps of the hero's monster body (before the hero's body is chosen, so the drawn body sees the worn items of that frame).</summary>
    private void DrainTraitEquipment()
    {
        while (_traitRestores > 0)
        {
            _traitRestores--;
            if (_areaSession is not { } session || _inventoryHost is not { } host || session.QueryHero() is null) { _traitEquipmentResult = "no session or inventory host"; continue; }
            // A later apply in the same frame already took the items off (the session does it at once): the earlier restore must not wear them again.
            if (session.QueryTraitArt(SessionSpellCaster.Hero) is not null) continue;
            try { ChooseHeroItems(session, host); }
            catch (InvalidOperationException error) { _traitEquipmentResult = "failed: " + error.Message; GD.Print("ARC-MAGIC-046 trait-equipment FAIL " + error.Message); }
        }
        // ARC-MAGIC-046: a transformed NPC's body (or its restore) reaches the canvas at once; the record is already in the session when the cast host's line is flushed.
        // This is cosmetic: a frame that cannot build it logs and goes on, it does not fail the world frame.
        try { if (SyncTraitBodies()) PublishWorldSelection(); }
        catch (InvalidOperationException error) { GD.Print("ARC-MAGIC-046 trait-bodies FAIL " + error.Message); }
    }

    // TR6: the best items for every slot again (the starting kit's choice); over the shown map's use host the moves run their item scripts at their lines (ARC-SCRIPT-4412); an item with item spells is not worn (named by its step).
    private void ChooseHeroItems(GameSessionOwner session, AreaInventoryHost host)
    {
        var result = session.EquipBest(session.Version, entity => host.Wearable(session, entity, _areaKitWear), (_, _) => true, host.InsertCheck, host.ItemScripts(session));
        ShowEquipBest(result);
        _traitEquipmentResult = $"best {result.Disposition} {result.Failure} steps={result.Steps.Count} worn={session.QueryEquipment().Worn.Count}";
        GD.Print($"ARC-MAGIC-046 trait-equipment {_traitEquipmentResult} wielded=[{string.Join(",", result.Steps.Where(s => s.Wielded is not null).Select(s => $"{s.Slot}:{s.Wielded}"))}] "
            + $"unsupported=[{string.Join(",", result.Steps.Where(s => s.Unsupported is not null).Select(s => s.Unsupported))}]");
    }
}
