using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    /// <summary>
    /// ARC-UI-1925 (ledger IW35, IW36, IW45): the cross-holder moves of the hero's own doll in the loot and steal windows. The holder's item released on a slot of the hero's doll
    /// (IW35): the wear test first (PROJECT: the item's wear slot is the released one, the occupant rules are the session's), then in the steal window the
    /// hero's helper, a steal attempt that refuses an occupied slot (the attempt does not wear the item, it lands in the pack), in the loot window the holder's item is taken and worn
    /// (the buy-and-move executor; PROJECT: through the pack, so a full pack refuses a free slot too, where the original ignores the room test for a free slot), an occupant of the slot going on the cursor
    /// as the own window's swap does.
    /// </summary>
    private void TakeWearFromHolder(AreaInventoryDrop drop)
    {
        if (!InventoryOpen || !InventoryActive || _inventoryPanel!.Holder is not { } holder || _areaSession is not { } session) return;
        var (item, slot) = (drop.Held.Entity, drop.Slot!.Value);
        var name = _inventoryHost!.ItemName(session, item, _hoverNames?.Catalog);
        string Back(string why) => $"{name} went back to its place ({why})";
        // The wear test (the slot, a two-handed weapon against a shield, race and gender of an armour) refuses before anything moves, coins and ammunition too, and the player reads its line.
        var doll = HeroDollOf(session)!;
        var refusal = doll.Refusal(session, item, InventoryItemKind(session, item), slot);
        if (refusal is not EquipmentRefusal.None)
        {
            GD.Print($"ARC-UI-1925 take-wear item={item} slot={slot} refused by the wear test: {refusal?.ToString() ?? "no facts"}");
            RenderHeroDollMove(holder, Back(refusal is null ? "no facts" : $"cannot be worn: {refusal}"));
            return;
        }
        var occupied = doll.Taken(session, slot);
        if (holder == _pickPocketVictim)
        {
            // Mode 3: an occupied slot does nothing (the steal onto it is refused); an empty one is one steal attempt.
            if (occupied) { RenderHeroDollMove(holder, Back("the slot is taken")); return; }
            GD.Print($"ARC-UI-1925 take-wear steal item={item} slot={slot}");
            PickPocketAttempt(PickPocketDirection.Steal, item);
            return;
        }
        var looted = AreaLootMoves.Take(session, _inventoryHost, holder, item); _heroItems.Answers.Note(looted);
        GD.Print($"ARC-UI-1925 take-wear loot item={item} slot={slot} disposition={looted.Disposition} failure={looted.Failure}{InsertScriptLog(looted)}");
        if (!AreaInventoryHost.Moved(looted)) { RenderHeroDollMove(holder, $"not taken: {AreaInventoryHost.NotMoved(looted)}"); return; }
        var (result, message) = WearHeroItem(session, item, slot, name);
        SyncAreaInventory();
        _inventoryStatus = $"took {name}{AreaInventoryHost.Printed(looted)}; {message}";
        _inventoryPanel.Render(InventoryView(holder), _inventoryStatus);
        if (result is { Disposition: GameSessionDisposition.Changed, Displaced: { } displaced }) { _inventoryPanel.Hold(new(displaced, null, 0)); _sound.PlayTakenItemSound(displaced); }
        RefreshReadyStatus();
    }

    /// <summary>The hero's doll of a session: the game's, or the new character's in the shop before a new game, which has rows, kit facts and item scripts of its own; null when that shop is gone.</summary>
    private AreaHeroDoll? HeroDollOf(GameSessionOwner session) =>
        !ReferenceEquals(session, _areaSession) ? ShopHeroDoll(session) : _inventoryHost is { } host ? new(host, _areaKitWear, CritterArtFileExists, host.ItemScripts(session), ItemTriggersNow()) : null;

    /// <summary>The wear move of a held-by-the-hero item into a slot through the session, as a release on the hero's doll makes it (IW10..IW13); the result and its message. Coins, ammunition and
    /// whatever else has no slot are asked the wear test too, whose line the player reads (ledger R6514-1); without a result the item's facts do not read.</summary>
    private protected (EquipmentMutationResult? Result, string Message) WearHeroItem(GameSessionOwner session, string item, EquipmentSlot slot, string name)
    {
        if (HeroDollOf(session) is not { } doll || doll.Wear(session, item, item == SessionHeroGrid.GoldEntity ? GoldPileKind() : InventoryItemKind(session, item), slot) is not { } result)
            return (null, $"not worn: {name} has no wear values here");
        _heroItems.Answers.Note(result);
        GD.Print($"ARC-UI-1925 wear item={item} slot={slot} disposition={result.Disposition} failure={result.Failure} refusal={result.Refusal} displaced={result.Displaced ?? "-"}");
        return (result, AreaInventoryHost.WearText(result, name, slot, false, entity => doll.Host.ItemName(session, entity, _hoverNames?.Catalog)));
    }

    /// <summary>
    /// ARC-UI-1925 (the loot window, mode 2; IW35, IW36): the hero's item, worn or in its pack, released on the holder's side (or right-released) goes into the holder: the move executor removes it with the
    /// full unwear first (the session's move runs the wield-off and remove-item scripts and the unwear spells), then the holder's insert. The item lies on the released cell when it is free there and is worn by the body on a released slot of its doll (ledger R6489-1, R6489-3). More than one coin or unit of ammunition asks how many (QW1), and one goes at once.
    /// </summary>
    private protected void GiveToHolder(AreaInventoryDrop drop)
    {
        if (!InventoryOpen || !InventoryActive || _inventoryPanel!.Holder is not { } holder || holder == _pickPocketVictim || _areaSession is not { } session) return;
        var item = drop.Held.Entity;
        var name = _inventoryHost!.ItemName(session, item, _hoverNames?.Catalog);
        var kind = item == SessionHeroGrid.GoldEntity ? GoldPileKind() : InventoryItemKind(session, item);
        if (kind is null) { RenderHeroDollMove(holder, $"{name} went back to its place (no facts)"); return; }
        // A right release asks the holder before it lifts anything (0x57431D, R5773-4); a drag asks in the move.
        if (drop is { GridSlot: null, Slot: null } && AreaLootMoves.RefusedBeforeLift(session, _inventoryHost, holder, item, kind.Value) is { } refused)
        {
            _sound.MoveAnswered(item, refused); _heroItems.Answers.Note(refused); // nothing was lifted, so nothing sounds (R6260-2)
            RenderHeroDollMove(holder, AreaLootMoves.GivenText(refused, name));
            return;
        }
        if (drop.Slot is null && kind is { Type: SessionItemType.Gold or SessionItemType.Ammo } stack)
        {
            var move = new AreaQuantityMove(item, name, null, stack, AreaLootMoves.HeroUnits(session, item, stack)) { GiveTo = holder };
            if (QuantityBar.Ask((int)stack.Type, move.Units, takenFromLoot: false, takeAll: false) is { } count) MoveQuantity(move, count); else AskQuantity(move);
            return;
        }
        var result = drop.Slot is { } slot ? AreaLootMoves.GiveOnSlot(session, _inventoryHost, holder, item, slot, _inventoryHost.Wearable(session, item, _areaKitWear), ItemTriggersNow())
            : AreaLootMoves.Give(session, _inventoryHost, holder, item, _areaKitGridMove, ItemTriggersNow(), drop.GridSlot);
        GD.Print($"ARC-UI-1925 give item={item} holder={holder} from={drop.Held.Worn?.ToString() ?? "grid"} to={drop.Slot?.ToString() ?? drop.GridSlot?.ToString() ?? "-"} disposition={result.Disposition} failure={result.Failure}{InsertScriptLog(result)}");
        _sound.MoveAnswered(item, result); _heroItems.Answers.Note(result);
        SyncAreaInventory();
        RenderHeroDollMove(holder, AreaLootMoves.GivenText(result, name));
    }

    private void RenderHeroDollMove(string holder, string message)
    {
        _inventoryStatus = message;
        _inventoryPanel!.Render(InventoryView(holder), message);
        RefreshReadyStatus();
    }

    /// <summary>
    /// ARC-UI-1925 (IW35, IW45): the barter window's wear moves on the hero's doll. The hero's item released on another slot of its doll is worn there as the own window's
    /// release does, in play and in the shop before a new game (the wear test, then the move; the occupant goes on the cursor), and the merchant's item released on a slot is bought and then worn (the buy path: the price and the gold test first, then the move into
    /// the slot; PROJECT: the buy puts the item in the pack first, the wear follows; a taken slot puts the item back, as the original puts back the other party's item over an occupied slot).
    /// </summary>
    private void BarterWearDrop(AreaInventoryDrop drop)
    {
        if (!BarterOpen || _barter is null || !BarterActive) return;
        // What the merchant of the shop before a new game would wear is not built (issue 6767): there a thing released on his doll goes back.
        if (_barterSession is not { } session || HeroDollOf(session) is not { } doll || _barterInShop && drop.Kind == AreaInventoryDropKind.SellWear) { _sound.PlayReleasedItemSounds(drop.Held.Entity, drop.Kind); SyncAreaBarter(force: true); return; }
        var (item, slot) = (drop.Held.Entity, drop.Slot!.Value);
        var name = doll.Host.ItemName(session, item, _hoverNames?.Catalog);
        if (drop.Kind == AreaInventoryDropKind.BuyWear)
        {
            var occupied = doll.Taken(session, slot);
            // The wear test refuses coins, ammunition and what has no slot too, with its line (R6514-1); a taken slot is silent.
            var refusal = doll.Refusal(session, item, InventoryItemKind(session, item), slot);
            if (refusal is not EquipmentRefusal.None || occupied)
            {
                GD.Print($"ARC-UI-1925 barter buy-wear item={item} slot={slot} put back (refusal={refusal?.ToString() ?? "no facts"} occupied={occupied})");
                if (_barterInShop) PostBarterLines([]); // no frame reads the refusals of the shop's session
                SyncAreaBarter(force: true);
                return;
            }
            if (!Trade(item, sell: false)) return;
            var (bought, text) = WearHeroItem(session, item, slot, name);
            _barterText.Note($"{_barterText.Message}; {text}");
            PostBarterLines(bought?.Messages ?? []);
            SyncAreaBarter(force: true);
            if (bought is { Disposition: GameSessionDisposition.Changed, Displaced: { } displaced }) _barterPanel!.Hold(new(displaced, null, 0));
            return;
        }
        if (drop.Kind == AreaInventoryDropKind.SellWear)
        {
            // ARC-UI-2138 (IW35, BW5): the hero's item sold onto a slot of the merchant's doll, which the merchant wears. The wear test and a filled slot put it back silently.
            var sellable = doll.Host.Wearable(session, item, _areaKitWear);
            if (sellable is null) { GD.Print($"ARC-UI-2138 barter sell-wear item={item} slot={slot} put back (no wear facts)"); _barterText.Note(""); SyncAreaBarter(force: true); return; }
            var trade = _barter.SellOnSlot(item, slot, sellable, ItemTriggersNow());
            GD.Print($"ARC-UI-2138 barter sell-wear item={item} slot={slot} moved={trade.Moved} total={trade.Total} failure={trade.Result.Failure} text={trade.Text}");
            ShowTrade(trade);
            return;
        }
        var (result, message) = WearHeroItem(session, item, slot, name);
        _barterText.Note(message);
        if (_barterInShop) PostBarterLines(result?.Messages ?? []);
        _sound.PlayReleasedItemSounds(item, drop.Kind, result);
        SyncAreaBarter(force: true);
        if (result is { Disposition: GameSessionDisposition.Changed, Displaced: { } occupant }) _barterPanel!.Hold(new(occupant, null, 0));
    }
}
