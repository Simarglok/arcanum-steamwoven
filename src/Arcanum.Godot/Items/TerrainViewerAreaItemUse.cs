using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-025: the inventory window's drop and use (ledger IW5, IW6). The drop icon (or a Drop button) drops a held item on the hero's tile
// through the session (GameSessionOwner.DropHeroItem: drop script, no-drop flag, removal events, junk pile and decay); ARC-UI-029: an
// ammunition stack goes the stack path (DropHeroAmmo) after the quantity window (TerrainViewerAreaQuantity). A right click on an item (its release, IW5) or its Use button uses it with the hero
// as user and target, the use icon with the hero as target only while Shift is held; both run the original's item use (0x462CC0,
// AiExecutorRules.UseItemNow) over the hero's world below: read, heal with a healing kit, the item's magic through the cast host, spend
// food and scrolls, 4 action points on the hero's turn of a round. ARC-UI-063: in the own window an item whose use is a throw takes the
// map drop (flag 4) onto the game cursor (ViewerCursorItem). A quick slot uses its item the same way with the window closed (UseSlotItem).
public partial class TerrainViewerApp
{
    // The last use's branch and message (the self-test and the smoke read them).
    private protected (string Item, AreaItemUseGate Gate, AiItemUseStep? Step, string Message)? _lastItemUse;
    private protected InventoryMutationResult? _lastGroundDrop;

    /// <summary>A right click (its release) on an item of the window, or its Use button (IW5).</summary>
    private void UseItemFromWindow(string item) => UseHeroItem(item, AreaItemUseSource.RightClick, shift: false);

    /// <summary>The window's Read button: the use of a written item is its reading, so it takes the use icon's way, with its turn
    /// rule and its 4 action points in a round (ledger ARC-COMBAT-5764).</summary>
    private protected void ReadFromWindow(string item) => UseHeroItem(item, AreaItemUseSource.UseIcon, shift: false);

    private protected void UseHeroItem(string item, AreaItemUseSource source, bool shift)
    {
        _lastItemUse = null;
        if (!InventoryOpen || !InventoryActive) return;
        var ownWindow = _inventoryPanel!.Holder is null;
        var used = ItemAimHost.UseInHand(item, source, shift, ownWindow);
        // ARC-UI-063: in the own window the use of a thrown item is the map drop onto the game cursor (IW6, IW17, IW18).
        if (used.Gate == AreaItemUseGate.Throw && ownWindow) LiftToGameCursor(item, "use-icon");
        else ShowItemUse(item, used);
    }

    /// <summary>A quick slot's use (0x54FCF0, HK1): the same use with no window. The original first takes the top interface mode off (0x551A80 with 0): an open cursor alone, else the open window; an item
    /// on the cursor goes back.</summary>
    private string UseSlotItem(string item, bool onHero)
    {
        const string why = "a quick slot's item is used";
        if (InterfaceModes.IsTarget(_interfaceWindows.Stack.Current) || _pendingOrder is not null) CancelTargetModes(why); else CloseOtherInterfaceWindows();
        PutBackGameCursorItem(why);
        return UseItemFromSlot(item, onHero);
    }

    // The answer is the last word of the use: a cursor, a heal or lockpicks speak after it.
    private string UseItemFromSlot(string item, bool onHero)
    {
        var used = ItemAimHost.UseInHand(item, AreaItemUseSource.QuickSlot, onHero);
        var said = _portalNotice;
        ShowItemUse(item, used);
        return ReferenceEquals(said, _portalNotice) ? used.Message : _portalNotice;
    }

    // A read, a heal, a target choice or armed lockpicks show their own answer.
    private void ShowItemUse(string item, HeroItemUse used)
    {
        _lastItemUse = (item, used.Gate, used.Step, used.Message);
        if (used.After is { } after) { after(); return; }
        TellItemUse(used.Message);
        SyncAreaInventory(); RefreshReadyStatus();
    }

    /// <summary>The drop icon or a Drop button: the item leaves the hero onto its tile (0x461A70, IW6).</summary>
    private void DropToGround(string item)
    {
        _lastGroundDrop = null;
        if (!InventoryOpen || !InventoryActive) return;
        var holder = _inventoryPanel!.Holder;
        var session = _areaSession!;
        var name = _inventoryHost!.ItemName(session, item, _hoverNames?.Catalog);
        string message;
        // ARC-UI-091: the hero's gold pile goes the original's gold path (0x464830, 0x464970), after the quantity window when it holds more than one coin.
        if (item == SessionHeroGrid.GoldEntity) { DropGoldToGround(name); return; }
        // ARC-UI-029: an ammunition stack goes the original's stack path (0x4658E0, 0x465A40), after the quantity window when it holds more than one unit.
        if (session.QueryAmmo(item) is not null) { DropStackToGround(item, name); return; }
        if (_inventoryHost.GridMoveItem(session, item, _areaKitGridMove) is not { } facts) message = $"not dropped: {name}'s facts do not read here";
        else if (!HeroLocationKnown()) message = "not dropped: the hero's tile is not known here";
        else
        {
            var triggers = ItemTriggersNow();
            var result = session.DropHeroItem(session.Version, item, facts, _inventoryHost.ItemScripts(session), triggers);
            _lastGroundDrop = result; _heroItems.Answers.Note(result);
            message = result.Disposition == GameSessionDisposition.Rejected ? $"not dropped: {DropRefusal(result.Failure)}"
                : result.DeclinedBy is not null ? $"{name} stays: its drop script kept it" : $"dropped {name} on the ground";
            var placed = session.QueryPlacedItems().FirstOrDefault(entry => entry.Entity == item);
            GD.Print($"ARC-UI-025 ground-drop item={item} disposition={result.Disposition} failure={result.Failure} declined-by={result.DeclinedBy?.ToString() ?? "-"} " +
                $"cell={placed?.Cell.ToString() ?? "-"} pile={session.QueryJunkPiles().Any(pile => pile.Items.Any(entry => entry.Entity == item))} " +
                $"scripts={result.Scripts.Count} spells={result.ItemSpells.Count} decays={session.QueryItemDecays().Any(entry => entry.Entity == item)}");
        }
        _inventoryStatus = message;
        _inventoryPanel.Render(InventoryView(holder), message);
        SyncAreaInventory(); RefreshReadyStatus();
    }

    private static string DropRefusal(GameSessionFailure failure) => failure switch
    {
        GameSessionFailure.ItemNotDroppable => "it cannot be dropped",
        GameSessionFailure.ItemScriptUnsupported => "its scripts do not run here",
        GameSessionFailure.ItemEffectUnsupported => "its spells need the cast host",
        GameSessionFailure.DropTileUnfit => "the hero's tile is outside the map",
        var other => AreaInventoryHost.Refusal(other),
    };
}
