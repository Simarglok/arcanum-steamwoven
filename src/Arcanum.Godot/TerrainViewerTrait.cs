using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-MAGIC-046 (MA-8 second slice, the host's half of ARC-MAGIC-040; ledger TR6): the hero's equipment around the Trait component's monster body is the shared AreaTraitEquipment (ARC-DEV-4766); here are the
// viewer's hosts, the body failures and the drawing of an NPC's body (TerrainViewerTraitBody).
public partial class TerrainViewerApp
{
    private readonly AreaTraitEquipment _traitEquipment = new();
    // For the smoke: what the last best-items call did.
    private protected string _traitEquipmentResult => _traitEquipment.Result;

    /// <summary>A cast host log entry of the hero's monster body: queues the best-items choice of a restore.</summary>
    private void TakeTraitEvent(SpellCastEvent entry)
    {
        // ARC-MAGIC-1219 (L5): a monster body that did not read is tried again at the next Trait apply (a read failure of the data is deterministic and the same failure twice stops there; an I/O error need not be).
        if (_traitEquipment.Take(entry))
            foreach (var failed in _heroBodyFailures.Keys.Where(body => body.IsMonster).ToArray()) _heroBodyFailures.Remove(failed);
    }

    /// <summary>The frame's equipment steps of the hero's monster body (before the hero's body is chosen, so the drawn body sees the worn items of that frame).</summary>
    private void DrainTraitEquipment()
    {
        _traitEquipment.Drain(_areaSession, _inventoryHost, _areaKitWear, ShowEquipBest, line => GD.Print(line), CritterArtFileExists);
        // ARC-MAGIC-046: a transformed NPC's body (or its restore) reaches the canvas at once; the record is already in the session when the cast host's line is flushed.
        // This is cosmetic: a frame that cannot build it logs and goes on, it does not fail the world frame.
        try { if (SyncTraitBodies()) PublishWorldSelection(); }
        catch (InvalidOperationException error) { GD.Print("ARC-MAGIC-046 trait-bodies FAIL " + error.Message); }
    }
}
