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
// map drop (flag 4) onto the game cursor (TerrainViewerHeldThrow).
public partial class TerrainViewerApp
{
    // The last use's branch and message (the self-test and the smoke read them).
    private protected (string Item, AreaItemUseGate Gate, AiItemUseStep? Step, string Message)? _lastItemUse;
    private protected InventoryMutationResult? _lastGroundDrop;

    /// <summary>A right click (its release) on an item of the window, or its Use button (IW5).</summary>
    private void UseItemFromWindow(string item) => UseHeroItem(item, AreaItemUseSource.RightClick, shift: false);

    /// <summary>The window's Read button: the use of a written item is its reading (0x462CC0), so it takes the use icon's way, with its turn
    /// rule and its 4 action points in a round (ledger ARC-COMBAT-5764).</summary>
    private protected void ReadFromWindow(string item) => UseHeroItem(item, AreaItemUseSource.UseIcon, shift: false);

    private protected void UseHeroItem(string item, AreaItemUseSource source, bool shift)
    {
        _lastItemUse = null;
        if (!InventoryOpen || !InventoryActive) return;
        var holder = _inventoryPanel!.Holder;
        var session = _areaSession!;
        var name = _inventoryHost!.ItemName(session, item, _hoverNames?.Catalog);
        var worn = session.QueryEquipment().Worn.Any(entry => entry.Entity == item);
        AiItemUseStep? step = null;
        var gate = AreaItemUseGate.NotUsable;
        var factsRead = true;
        string message;
        if (source == AreaItemUseSource.RightClick && holder is not null) message = "nothing: a right click uses an item only in the hero's own window";
        else if (_inventoryHost.UseFacts(session, item, _areaKitUse) is not { } facts) { message = $"not used: {name}'s use facts do not read here"; factsRead = false; }
        else
        {
            gate = AreaItemUse.Gate(source, facts, worn, InTurnBasedRound, session.QueryCombatRound() is { Actor.IsHero: true });
            switch (gate)
            {
                case AreaItemUseGate.Wearable: message = $"nothing: {name} is worn or has a wear location (a right click uses other items)"; break;
                case AreaItemUseGate.NotUsable: message = $"not used: {name} cannot be used from the inventory"; break;
                case AreaItemUseGate.NotHeroTurn: message = "not used: another critter has the turn"; break;
                // ARC-UI-063: in the own window the use of a thrown item is the map drop onto the game cursor (IW6, IW17, IW18).
                case AreaItemUseGate.Throw when holder is null: LiftToGameCursor(item, "use-icon"); return;
                case AreaItemUseGate.Throw: message = $"not used: {name} is thrown (its use in a loot or steal window is NOT READY)"; break;
                default:
                    if (UseNotReady(item, facts) is { } notReady) { message = notReady; break; }
                    var world = ItemAimHost.NewUse(facts);
                    var used = AiExecutorRules.UseItemNow(world, AiSchedulerRules.Pc, item, AreaItemUse.Target(source, shift));
                    step = used.Step;
                    message = world.Message ?? StepText(used, name);
                    GD.Print($"ARC-UI-025 use item={item} source={source} shift={shift} step={used.Step} charged={used.Charged} spent={used.Spent} " +
                        $"aborted={world.Aborted} after={world.After?.ToString() ?? "-"}");
                    _lastItemUse = (item, gate, step, message);
                    // A read, a heal or armed lockpicks re-render or close the window themselves.
                    if (world.After is { } after) { after(); return; }
                    break;
            }
        }
        // ARC-DEV-336: the log says whether the item's facts read (an item whose facts do not read is refused with the same gate as one without the use flag).
        if (step is null) GD.Print($"ARC-UI-025 use item={item} source={source} gate={gate} facts={(factsRead ? "read" : "missing")}");
        _lastItemUse = (item, gate, step, message);
        _inventoryStatus = message;
        if (InventoryOpen) _inventoryPanel.Render(InventoryView(holder), message);
        SyncAreaInventory(); RefreshReadyStatus();
    }

    private string? UseNotReady(string item, AreaItemUseFacts facts) => ItemAimHost.NotReady(item, facts);

    private static string StepText(AiItemUseResult used, string name) => AreaItemAimHost.StepText(used, name);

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
            var dropSound = _sound.DropSoundFacts(item);
            var result = session.DropHeroItem(session.Version, item, facts, _inventoryHost.ItemScripts(session), triggers);
            _lastGroundDrop = result;
            // ARC-RENDER-1126: the item that left the hero plays its drop sound (not when the drop was refused or its script kept the item).
            if (result.Disposition == GameSessionDisposition.Changed && result.DeclinedBy is null) _sound.PlayDroppedItemSound(dropSound);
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
