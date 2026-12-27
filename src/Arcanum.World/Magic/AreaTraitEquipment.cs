using Arcanum.Session;
using Arcanum.Simulation.Equipment;

namespace Arcanum.World;

/// <summary>
/// ARC-MAGIC-046 (ledger TR6), ARC-DEV-4766: what the original does around the Trait component's monster body for the hero's equipment, for the viewer and the headless quest
/// kit. The restore chooses the best items for every slot again (0x4654F0). The cast host tells it by the TraitRestored line; the work is queued and done at the next frame, because the
/// cast host's log is flushed from inside a cast and the item functions may rebuild that host. The apply's take-off of every worn item is the session's (ARC-SCRIPT-4679,
/// ARC-SCRIPT-4683), as is an NPC's choice at the restore (ARC-SCRIPT-4612).
/// </summary>
public sealed class AreaTraitEquipment
{
    // The hero's pending best-items steps, one for each restore.
    private int _restores;

    /// <summary>What the last best-items call did.</summary>
    public string Result { get; private set; } = "none";

    /// <summary>A cast host log entry of the hero's monster body: queues the best-items choice of a restore. True for the apply of the hero's body.</summary>
    public bool Take(SpellCastEvent entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Kind is not (SpellCastEventKind.TraitApplied or SpellCastEventKind.TraitRestored) || entry.Object != SessionSpellCaster.Hero) return false;
        if (entry.Kind == SpellCastEventKind.TraitApplied) return true;
        if (_restores < 64) _restores++;
        return false;
    }

    /// <summary>
    /// The frame's equipment steps (TR6): the best items for every slot again (the starting kit's choice); over the shown map's use host the moves run their item scripts at their
    /// lines (ARC-SCRIPT-4412); an item with item spells is worn through the session's standing executors (without them its step names it). A later apply in the same frame already took the items off (the session does it at once):
    /// the earlier restore must not wear them again.
    /// </summary>
    /// <param name="artExists">ARC-RENDER-5417: whether a critter art id's file exists; null: only the art's parts are tested.</param>
    public void Drain(GameSessionOwner? session, AreaInventoryHost? host, IReadOnlyList<SessionWearableItem?>? kitWear, Action<EquipBestResult> shown, Action<string> log,
        Func<uint, bool>? artExists = null)
    {
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(log);
        while (_restores > 0)
        {
            _restores--;
            if (session is null || host is null || session.QueryHero() is null) { Result = "no session or inventory host"; continue; }
            if (session.QueryTraitArt(SessionSpellCaster.Hero) is not null) continue;
            try
            {
                var result = session.EquipBest(session.Version, entity => host.Wearable(session, entity, kitWear), AreaHeroWearArt.Wield(session, artExists), host.InsertCheck, host.ItemScripts(session));
                shown(result);
                Result = $"best {result.Disposition} {result.Failure} steps={result.Steps.Count} worn={session.QueryEquipment().Worn.Count}";
                log($"ARC-MAGIC-046 trait-equipment {Result} wielded=[{string.Join(",", result.Steps.Where(s => s.Wielded is not null).Select(s => $"{s.Slot}:{s.Wielded}"))}] "
                    + $"unsupported=[{string.Join(",", result.Steps.Where(s => s.Unsupported is not null).Select(s => s.Unsupported))}]");
            }
            catch (InvalidOperationException error) { Result = "failed: " + error.Message; log("ARC-MAGIC-046 trait-equipment FAIL " + error.Message); }
        }
    }
}
