using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-DEV-238 (ledger TK2): what the original does with the hero's item when a hand-over to an NPC was refused (the dialog action <c>in</c> n ≥ 0, 0x416091–0x4160F7, after
    /// <see cref="GiveItemToNpc"/> answered <see cref="GameSessionFailure.InsertRefused"/> or, ARC-WORLD-1283, <see cref="GameSessionFailure.ItemNotDroppable"/>: the remove check fails the transfer before the insert check): an NPC with no leader destroys it (<paramref name="placeAt"/> null; 0x43CCA0), one with a leader
    /// has it taken out of the hero's list and laid on the NPC's cell (0x466E00, 0x466E50: a junk pile or a new one, then the decay timer; the item joins the hero's placed items).
    /// Refused before any effect: an invalid input (<see cref="GameSessionFailure.InvalidItem"/>), the version, an item the hero does not hold (<see cref="GameSessionFailure.ItemNotAvailable"/>),
    /// a worn item with item event scripts, an item with a remove-item, insert-item or (worn) wield-off script on its origin seed (<see cref="GameSessionFailure.ItemScriptUnsupported"/>),
    /// a worn item with the item spells mark or an item that is the source of a spell run without the host's <see cref="StandingItemTriggers"/> (<see cref="GameSessionFailure.ItemEffectUnsupported"/>), a cell
    /// the ground cannot hold (<see cref="GameSessionFailure.DropTileUnfit"/>), the revision. One revision, and those of the spell steps.
    /// Both ends take the item out of the hero's list through the same removal (0x43CCA0 → 0x466E00 → 0x467860, ledger IU9, R6414-1), so with the standing executors the item's spell steps come first: its runs end, a worn item's
    /// unwear fires, it leaves the hand, its drop fires (<see cref="NpcTakeSpells"/>). An item those steps took from the hero, or a hero they moved to another map, leaves nothing to settle: the result is Changed. The placement is on the actor's map (the dialog's NPC stands on it). The caller owns the proof that the insert was refused (<see cref="SessionDialogItemTakePort"/> asks only after <see cref="GameSessionFailure.InsertRefused"/> or <see cref="GameSessionFailure.ItemNotDroppable"/>).
    /// </summary>
    internal InventoryMutationResult SettleRefusedHandover(GameSessionVersion expected, string item, CellCoord? placeAt)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(item)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (HeroListed(item) is not { } held) return RejectItem(GameSessionFailure.ItemNotAvailable);
        var worn = _equipment.SlotOf(item) is not null;
        if (_equipment.SlotOf(item) is { } wornIn && _equipment.Worn[wornIn].ScriptPoints.Count > 0) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        var marked = _equipment.SlotOf(item) is { } markedIn && _equipment.Worn[markedIn].ItemSpells;
        if (held.Origin is { } origin && _inventory.Seeds.TryGetValue(origin, out var seed) && seed.Items.TryGetValue(item, out var listed) &&
            (listed.Facts.HasScript(SessionScriptPoint.RemoveItem) || listed.Facts.HasScript(SessionScriptPoint.InsertItem) ||
                worn && listed.Facts.HasScript(SessionScriptPoint.WieldOff)))
            return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        if (placeAt is { } cell && !DropCellFits(cell)) return RejectItem(GameSessionFailure.DropTileUnfit);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        var spells = new NpcTakeSpells(_core, Asked(StandingItemTriggers, nameof(StandingItemTriggers)), item, SessionSpellCaster.Hero, worn, marked || HasItemRuns(item));
        if (spells.Refusal is { } unready) return RejectItem(unready);
        var map = _actor.Map;
        bool Gone()
        {
            ThrowIfDisposed();
            return HeroListed(item) != held || _actor.Map != map;
        }
        InventoryMutationResult Settled() => new(GameSessionDisposition.Changed, GameSessionFailure.None, item, null, Version) { ItemSpells = spells.Steps };
        if (spells.BeforeMove())
        {
            if (Gone()) return Settled();
            if (_equipment.SlotOf(item) is not null)
            {
                _equipment.TakeOff(item);
                Revise();
            }
            spells.AfterWieldOff(destroyed: false);
            if (Gone()) return Settled();
        }
        if (placeAt is { } at) PlaceHeroItem(item, at);
        else
        {
            DestroyObject(item);
            Revise();
        }
        return Settled();
    }
}
