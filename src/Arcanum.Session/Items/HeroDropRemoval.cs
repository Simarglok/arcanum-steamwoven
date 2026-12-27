using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

/// <summary>
/// The removal of an item the hero wears by a drop it did not ask for (a critical hit, a spell that disarms), with its item spells in the original's order (0x461AB0 → 0x466E00 → 0x467860, ledger IU9, PI2):
/// the runs the item is the source of end (0x457450) and the unwear executor fires (0x4CBFC0, <see cref="BeforeMove"/>); the item leaves the hero and its wield-off script (25) runs; the carried-item
/// executor fires (0x4CC130, <see cref="AfterWieldOff"/>) before the remove-item script (28); the placement (0x466E50, <see cref="Settle"/>) comes last. Without <paramref name="triggers"/> no spell step runs.
/// </summary>
internal sealed class HeroDropRemoval(SessionCore core, InventoryDomain inventory, EquipmentDomain equipment, DropPlacement drops, EquipmentSlot slot, string item, ISessionItemTriggers? triggers)
{
    // The revisions the spell steps and the move may take, checked before the first of them.
    private const long Revisions = 128;

    /// <summary>The item carries spells and no host runs them: the drop is not made.</summary>
    public bool SpellsUnready => triggers is null && Worn is { ItemSpells: true };

    /// <summary>Whether the spell steps run: the placement then waits for them (<see cref="Laid"/>).</summary>
    public bool HasSpells => triggers is not null;

    private SessionWornItem? Worn => equipment.Worn.TryGetValue(slot, out var worn) && worn.Entity == item ? worn : null;

    /// <summary>The spell steps while the item is still in its worn place; how the drop ends when it cannot go on, null when it goes on.</summary>
    public (SessionCriticalStepOutcome Outcome, GameSessionFailure Failure)? BeforeMove()
    {
        if (triggers is null) return null;
        if (core.Revision >= long.MaxValue - Revisions) return (SessionCriticalStepOutcome.Unknown, GameSessionFailure.RevisionExhausted);
        var map = core.Actor.Map;
        triggers.EndRuns(item, SessionSpellCaster.Hero);
        triggers.Withdraw(ItemSpellTriggerRules.Unwear, item, SessionSpellCaster.Hero);
        // What the executor ran could have taken the item or moved the hero to another map: then nothing is dropped here.
        return core.Actor.Map != map || Worn is null ? (SessionCriticalStepOutcome.NoItem, GameSessionFailure.None) : null;
    }

    /// <summary>After the wield-off script; an item that script destroyed has nothing left to fire.</summary>
    public void AfterWieldOff(bool destroyed)
    {
        if (!destroyed) triggers?.Drop(item, SessionSpellCaster.Hero);
    }

    /// <summary>The steps after the move of an item with neither script; without spells the move placed it already.</summary>
    public void Laid(CellCoord landed)
    {
        if (triggers is null) return;
        AfterWieldOff(destroyed: false);
        Settle(landed);
    }

    /// <summary>The placement after the removal: the item settles into a junk pile and its decay is scheduled, unless a script or spell took it off the ground.</summary>
    public void Settle(CellCoord landed)
    {
        if (core.Revision == long.MaxValue || inventory.PlacedItem(item) is not { } lying || lying.Cell != landed || lying.Map != core.Actor.Map) return;
        drops.Lay(item, lying.Map, landed, null);
        core.Revise();
    }
}
