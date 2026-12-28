using Arcanum.Simulation.Movement;

namespace Arcanum.Session;

public sealed partial class GameSessionOwner
{
    /// <summary>
    /// ARC-DEV-238 (ledger TK2): what the original does with the hero's item when a hand-over to an NPC was refused (the dialog action <c>in</c> n ≥ 0, 0x416091–0x4160F7, after
    /// <see cref="GiveItemToNpc"/> answered <see cref="GameSessionFailure.InsertRefused"/> or, ARC-WORLD-1283, <see cref="GameSessionFailure.ItemNotDroppable"/>: the remove check fails the transfer before the insert check): an NPC with no leader destroys it (<paramref name="placeAt"/> null; 0x43CCA0), one with a leader
    /// has it taken out of the hero's list and laid on the NPC's cell (0x466E00, 0x466E50: a junk pile or a new one, then the decay timer; the item joins the hero's placed items).
    /// Refused before any effect: an invalid input (<see cref="GameSessionFailure.InvalidItem"/>), the version, an item the hero does not hold (<see cref="GameSessionFailure.ItemNotAvailable"/>),
    /// an item with a remove-item or (worn) wield-off script that <paramref name="scripts"/> cannot run (<see cref="GameSessionFailure.ItemScriptUnsupported"/>),
    /// a worn item with the item spells mark or an item that is the source of a spell run without the host's <see cref="StandingItemTriggers"/> (<see cref="GameSessionFailure.ItemEffectUnsupported"/>), a cell
    /// the ground cannot hold (<see cref="GameSessionFailure.DropTileUnfit"/>), the revision. One revision, and those of the spell steps and scripts.
    /// Both ends take the item out of the hero's list through the same removal (0x43CCA0 → 0x466E00 → 0x467860, ledger IU9, R6414-1), so the item's removal steps come first: its spell runs end, a worn item's
    /// unwear fires, it leaves the slot and its wield-off script (25) runs, its drop fires (<see cref="NpcTakeSpells"/>), its remove-item script (28) runs. The insert-item script (21) does not: nothing receives the item. An item those steps took from the hero, or a hero they moved to another map, leaves nothing to settle: the result is Changed. The placement is on the actor's map (the dialog's NPC stands on it). The caller owns the proof that the insert was refused (<see cref="SessionDialogItemTakePort"/> asks only after <see cref="GameSessionFailure.InsertRefused"/> or <see cref="GameSessionFailure.ItemNotDroppable"/>).
    /// </summary>
    internal InventoryMutationResult SettleRefusedHandover(GameSessionVersion expected, string item, CellCoord? placeAt, ISessionItemScriptHost? scripts = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(item)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        if (HeroListed(item) is not { } held) return RejectItem(GameSessionFailure.ItemNotAvailable);
        var wornRecord = _equipment.SlotOf(item) is { } wornIn ? _equipment.Worn[wornIn] : null;
        var listed = held.Origin is { } origin && _inventory.Seeds.TryGetValue(origin, out var seed) && seed.Items.TryGetValue(item, out var row) ? row.Facts : null;
        var facts = listed ?? InventoryDomain.MadeFacts(held.Kind, held.Complexity);
        facts = WithWieldScripts(item, WithMoveScripts(item, facts, scripts), scripts);
        bool Has(int point) => facts.HasScript(point) || wornRecord?.ScriptPoints.Contains(point) == true;
        var removal = new RefusedRemoval(item, SessionSpellCaster.Hero, SessionEventKinds.PlayerEntity, wornRecord is not null, wornRecord is not null && Has(SessionScriptPoint.WieldOff), Has(SessionScriptPoint.RemoveItem), facts.Complexity)
        {
            Marked = wornRecord?.ItemSpells == true,
            Gone = () => HeroListed(item) != held,
            TakeOff = () => _equipment.TakeOff(item),
        };
        if (placeAt is { } cell && !DropCellFits(cell)) return RejectItem(GameSessionFailure.DropTileUnfit);
        return SettleRemoved(removal, scripts, null, () =>
        {
            if (placeAt is { } at) { PlaceHeroItem(item, at); return; }
            DestroyObject(item);
            Revise();
        });
    }

    // The steps of the removal, then the item's end (destroyed or laid down) through settle, which makes the revision. wearer: a follower as the wearer of its wield-off run, or null.
    private InventoryMutationResult SettleRemoved(RefusedRemoval removal, ISessionItemScriptHost? scripts, NpcWearer? wearer, Action settle)
    {
        var item = removal.Item;
        if (removal.Scripted && (scripts is null || RowUnread(item, _actor.Map, scripts))) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        if (_revision >= long.MaxValue - (removal.Scripted ? TransferMoveRevisions : 0)) return RejectItem(GameSessionFailure.RevisionExhausted);
        var spells = new NpcTakeSpells(_core, Asked(StandingItemTriggers, nameof(StandingItemTriggers)), item, removal.Holder, removal.Worn, removal.Marked || HasItemRuns(item));
        if (spells.Refusal is { } unready) return RejectItem(unready);
        var (map, started) = (_actor.Map, _revision);
        ItemScriptRuns? runs = null;
        var left = removal.Leaves(spells, () => { ThrowIfDisposed(); return _actor.Map != map; }, Revise, point =>
        {
            // Made at the first script, over what the steps before it left.
            runs ??= new(this, scripts!, map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [item] = removal.Complexity }, wearer) { NpcTriggerer = removal.Npc is not null, ItemInNpcList = removal.Npc };
            if (runs.Failure == GameSessionFailure.None) runs.Run(point, item, removal.Triggerer, null);
        }, (_removingAtLine, _destroyAskedAtLine), out var asked);
        if (asked && !IsItemDestroyed(item)) { DestroyObject(item); Revise(); }
        else if (left) settle();
        var ended = runs is null ? new(GameSessionDisposition.Changed, GameSessionFailure.None, item, null, Version) : AtLineEnded(runs, item, null, null, left ? _revision : started);
        return ended with { ItemSpells = spells.Steps };
    }
}
