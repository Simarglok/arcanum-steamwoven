using Arcanum.Simulation.Magic;

namespace Arcanum.Session;

/// <summary>
/// The item spells of an item that leaves an NPC's list for the hero (barter, theft, loot, the dialog's negative <c>IN</c>, a script's transfer), or the hero's list for an NPC's or a container's (a sale, a plant, a hand-over, the loot window: 0x461CA0 tests neither side), in the original's order (0x461CA0 → 0x466E00 → 0x467860, ledger R6414-1): the runs the item is the source of end
/// (0x457450) and a worn item's unwear executor fires with the giver as the holder (0x467CB0 → 0x4CBFC0) before its wield-off script (25); the drop's withdrawal (0x4CC130) follows before the remove-item script (28).
/// </summary>
internal sealed class NpcTakeSpells(SessionCore core, ISessionItemTriggers? triggers, string item, string holder, bool worn, bool runs)
{
    // The revisions the spell steps, the scripts and the move may take, checked before the first of them.
    private const long Revisions = 128;
    private readonly List<SessionItemTriggerResult> _steps = [];

    /// <summary>Why the item cannot leave: it is the source of spell runs and no host ends them, or the revisions are spent. Null when it can.</summary>
    internal GameSessionFailure? Refusal => triggers is null ? runs ? GameSessionFailure.ItemEffectUnsupported : null
        : core.Revision >= long.MaxValue - Revisions ? GameSessionFailure.RevisionExhausted : null;

    /// <summary>The steps made while the item is still its holder's. False without executors: nothing ran.</summary>
    internal bool BeforeMove()
    {
        if (triggers is null) return false;
        _steps.Add(triggers.EndRuns(item, holder));
        if (worn) _steps.Add(triggers.Withdraw(ItemSpellTriggerRules.Unwear, item, holder));
        return true;
    }

    /// <summary>The step after the move and the wield-off script; an item that script destroyed has nothing left to fire.</summary>
    internal void AfterWieldOff(bool destroyed)
    {
        if (triggers is not null && !destroyed) _steps.Add(triggers.Drop(item, holder));
    }

    internal IReadOnlyList<SessionItemTriggerResult> Steps => _steps;

    /// <summary>ARC-MAGIC-022: the pickup executor (0x4CBAA0, IU10) through <paramref name="triggers"/> for an item that entered the hero's list, from an NPC or from anywhere else (not for an ammunition item merged into a
    /// stack: it is deleted, and the original returns before the pickup). Null when nothing fired.</summary>
    internal static SessionItemTriggerResult? PickedUp(InventoryMutationResult result, ISessionItemTriggers? triggers, Func<string, bool> destroyed)
    {
        // ARC-WORLD-1131: an item the insert check refused was laid on the ground, not inserted: no pickup.
        if (triggers is null || result.Disposition != GameSessionDisposition.Changed || result.Item is not { } item || destroyed(item) ||
            result.Verdict is not null and not SessionInsertVerdict.Accepted || result.PcMessage is not null)
            return null;
        return triggers.Fire(ItemSpellTriggerRules.Pickup, item, SessionSpellCaster.Hero);
    }
}
