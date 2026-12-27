using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-029: the quantity window (the original's interface mode 13, ledger QW1–QW6) in the inventory window. A gold pile or an
// ammunition stack of more than one unit taken from a dead NPC (ARC-WORLD-101: or a container; ARC-UI-1328: or a junk pile), and an ammunition stack the hero drops on its tile, first ask how
// many units move (QuantityBar.Ask; one unit moves at once by the same stack path); the window starts at 0, Accept moves the count shown (0 moves nothing), Cancel nothing. Take all
// moves whole stacks without asking (the original's flag 0x20). The moves are the session's: TakeGoldFromNpc, TakeAmmoFromNpc, (a junk pile's) TakeGoldFromJunkPile,
// TakeAmmoFromJunkPile and DropHeroAmmo. No action points (IW8).
public partial class TerrainViewerApp
{
    /// <summary>The move the quantity window asks about: a take from a looted NPC (<see cref="Holder"/>), a give to it (<see cref="GiveTo"/>) or a drop on the hero's tile.</summary>
    private protected sealed record AreaQuantityMove(string Item, string Name, string? Holder, SessionItemKind Kind, int Units)
    {
        /// <summary>ARC-UI-086: the question is the lift of an ammunition stack onto the game cursor (the map drop, QW1): the count accepted is the units to throw.</summary>
        public bool ToCursor { get; init; }

        /// <summary>The holder of the loot window the hero gives the stack to; null for every other question.</summary>
        public string? GiveTo { get; init; }

        /// <summary>ARC-UI-3343: the question is a barter's (QW1: both directions ask): true the hero sells the stack to the merchant, false it buys it; null for every other question.</summary>
        public bool? BarterSell { get; init; }

        /// <summary>ARC-UI-3343: the ammunition type of a barter's stack (the pane's icon), null for the other questions.</summary>
        public int? AmmoType { get; init; }
    }

    /// <summary>The label the quantity log lines give a move's source.</summary>
    private string QuantitySource(AreaQuantityMove move) => move.Holder is not { } holder ? "hero"
        : SessionJunkPile.Number(holder) is not null ? "junk-pile" : ReferenceEquals(_containerLootSession, ObjectMark.Of(_areaSession)) ? "container" : "dead-npc";

    private protected AreaQuantityMove? _quantityMove;
    private protected InventoryMutationResult? _lastQuantityMove;

    /// <summary>A take button on a gold or ammunition line of a dead NPC: asks, or moves at once (QW1). False for any other line.</summary>
    private bool TakeStackFromBody(string holder, string item)
    {
        if (InventoryView(holder).Loot.FirstOrDefault(line => line.Entity == item) is not { StackKind: { } kind } line) return false;
        var move = new AreaQuantityMove(item, _inventoryHost!.Name(item, _hoverNames?.Catalog), holder, kind, line.Units);
        // One unit moves at once by the same stack path (0x4658E0 or 0x464830 with count 1, QW1, QW5).
        if (QuantityBar.Ask((int)kind.Type, line.Units, takenFromLoot: false, takeAll: false) is { } count) MoveQuantity(move, count);
        else AskQuantity(move);
        return true;
    }

    /// <summary>A drop of one of the hero's ammunition stacks (a Drop button or the drop icon): asks, or drops its one unit (QW1).</summary>
    private void DropStackToGround(string item, string name)
    {
        var holder = _inventoryPanel!.Holder;
        if (InventoryView(holder).Pc.FirstOrDefault(line => line.Entity == item) is not { StackKind: { } kind } line)
        {
            _inventoryStatus = $"not dropped: {name}'s stack facts do not read here";
            _inventoryPanel.Render(InventoryView(holder), _inventoryStatus);
            return;
        }
        var move = new AreaQuantityMove(item, name, null, kind, line.Units);
        if (QuantityBar.Ask((int)kind.Type, line.Units, takenFromLoot: false, takeAll: false) is { } count) MoveQuantity(move, count);
        else AskQuantity(move);
    }

    /// <summary>ARC-UI-091: the kind of a new gold pile (the gold prototype the game data names, else the prototype number alone).</summary>
    private protected SessionItemKind GoldPileKind()
    {
        AdoptBarterData();
        return _barterData?.Data?.GoldKind() ?? new(SessionItemType.Gold, AreaBarterData.GoldPrototype, 0, 0);
    }

    /// <summary>A drop of the hero's gold pile (the drop icon or a Drop button): asks how many coins, or drops its one coin (QW1).</summary>
    private protected void DropGoldToGround(string name)
    {
        var holder = _inventoryPanel!.Holder;
        var coins = _areaSession!.QueryGold();
        var move = new AreaQuantityMove(SessionHeroGrid.GoldEntity, name, null, GoldPileKind(), coins);
        if (coins < 1)
        {
            _inventoryStatus = "not dropped: the hero holds no coin";
            _inventoryPanel.Render(InventoryView(holder), _inventoryStatus);
            return;
        }
        if (QuantityBar.Ask((int)SessionItemType.Gold, coins, takenFromLoot: false, takeAll: false) is { } count) MoveQuantity(move, count);
        else AskQuantity(move);
    }

    /// <summary>Opens the question's interface mode. Steamwoven shows a bar F10 hid with it; under the Original rules it is asked unseen (ledger R6394-2).</summary>
    private protected bool OpenQuantityMode()
    {
        if (!OpenOverlayMode(InterfaceMode.QuantityPicker, _ => _quantityMove = null)) return false;
        if (!_interfaceWindows.Bar.Hidden || _areaSession?.Rules.Interface.QuantityAskedInHiddenBar != false) return true;
        _interfaceWindows.Bar.QuantityAsked();
        SyncMessagePopup();
        SyncGameBar();
        return true;
    }

    private void AskQuantity(AreaQuantityMove move)
    {
        // ARC-DEV-110 (MIG16 S3): the question is interface mode 13 (quantity picker), pushed over the inventory window, which keeps its
        // window (mode table); the leave step, from Accept, Cancel or the window's own close, drops the question.
        if (!OpenQuantityMode())
        {
            _inventoryStatus = $"not moved: the quantity window did not open for {move.Name}";
            _inventoryPanel!.Render(InventoryView(_inventoryPanel.Holder), _inventoryStatus);
            RefreshReadyStatus();
            return;
        }
        _quantityMove = move;
        _inventoryStatus = $"how many of {move.Name}? (0..{move.Units})";
        _inventoryPanel!.AskQuantity(move.Name, move.Units, _inventoryStatus);
        GD.Print($"ARC-UI-029 quantity-ask item={move.Item} kind={move.Kind.Type} units={move.Units} from={QuantitySource(move)}");
        RefreshReadyStatus();
    }

    /// <summary>The quantity window's Accept: the move with the count shown.</summary>
    private protected void AcceptQuantity(int count)
    {
        if (_quantityMove is not { } move) return;
        CloseTargetMode(InterfaceMode.QuantityPicker);
        if (move.BarterSell is { } sell) { FinishBarterQuantity(move, sell, count); return; }
        if (!InventoryOpen || !InventoryActive) return;
        MoveQuantity(move, count);
    }

    private void CancelQuantity()
    {
        if (_quantityMove is not { } move) return;
        CloseTargetMode(InterfaceMode.QuantityPicker);
        if (move.BarterSell is not null) { CancelBarterQuantity(move); return; }
        if (!InventoryOpen || !InventoryActive) return;
        _inventoryStatus = $"nothing moved: {move.Name} stays";
        GD.Print($"ARC-UI-029 quantity-cancel item={move.Item}");
        _inventoryPanel!.Render(InventoryView(_inventoryPanel.Holder), _inventoryStatus);
        RefreshReadyStatus();
    }

    private void MoveQuantity(AreaQuantityMove move, int count)
    {
        var session = _areaSession!;
        var holder = _inventoryPanel!.Holder;
        InventoryMutationResult? result = null;
        string message;
        if (move.ToCursor)
        {
            FinishStackLift(move, count);
            return;
        }
        if (move.Holder is { } npc)
        {
            // ARC-UI-1328: a junk pile is the same move out of its own list (the pile stays while the window shows it, the rest stays in it).
            result = AreaLootMoves.TakeStack(session, _inventoryHost!, npc, move.Item, move.Kind, count);
            message = AreaLootMoves.TakenText(result.Value, move.Name, count);
            if (result.Value.Disposition == GameSessionDisposition.Changed) _sound.PlayTakenItemSound(move.Item);
        }
        else if (move.GiveTo is { } receiver)
        {
            result = AreaLootMoves.GiveStack(session, _inventoryHost!, receiver, move.Item, move.Kind, count);
            message = AreaLootMoves.GivenText(result.Value, move.Name, count);
            if (result.Value.Disposition == GameSessionDisposition.Changed) PlayBarterTradeSound(); // the transfer sound 8158 (0x57950E)
        }
        else if (!HeroLocationKnown()) message = "not dropped: the hero's tile is not known here";
        else
        {
            var dropSound = _sound.DropSoundFacts(move.Item);
            result = move.Item == SessionHeroGrid.GoldEntity ? session.DropHeroGold(session.Version, count, move.Kind) : session.DropHeroAmmo(session.Version, move.Item, count, move.Kind);
            _lastGroundDrop = result;
            // ARC-RENDER-1126: the coins or the ammunition that left the hero play their drop sound.
            if (result.Value.Disposition == GameSessionDisposition.Changed) _sound.PlayDroppedItemSound(dropSound);
            message = result.Value.Disposition switch
            {
                GameSessionDisposition.Changed => $"dropped {count} of {move.Name} on the ground",
                GameSessionDisposition.NoChange => $"dropped nothing: 0 of {move.Name}",
                _ => $"not dropped: {DropRefusal(result.Value.Failure)}",
            };
        }
        _lastQuantityMove = result;
        GD.Print($"ARC-UI-029 quantity-move item={move.Item} kind={move.Kind.Type} count={count} of={move.Units} from={QuantitySource(move)} " +
            $"disposition={result?.Disposition.ToString() ?? "-"} failure={result?.Failure.ToString() ?? "-"} new={result?.Item ?? "-"} gold={session.QueryGold()}");
        _inventoryStatus = message;
        _inventoryPanel.Render(InventoryView(holder), message);
        SyncAreaInventory(); RefreshReadyStatus();
    }

    /// <summary>The quantity window's keys (QW4): the keypad digits, Backspace and Delete on a key press; Enter accepts; I
    /// cancels (Escape opens the menu, which closes the inventory window and the picker with it, ARC-DEV-111). Every other key does nothing while it asks.</summary>
    private void HandleQuantityKey(InputEventKey key)
    {
        if (!key.Pressed) return;
        var routed = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        var host = AskingQuantityHost;
        if (host is null) return;
        var digit = KeypadDigit(key.Keycode) ?? KeypadDigit(key.PhysicalKeycode);
        if (digit is { } value) host.PressQuantity(QuantityAction.Digit, value);
        else if (routed is Key.Backspace or Key.Delete) host.PressQuantity(QuantityAction.Erase);
        else if (key.Echo) return;
        else if (routed is Key.Enter or Key.KpEnter) host.AcceptQuantity();
        else if (routed == Key.I && !CharacterKeySilenced(key, routed)) host.CancelQuantity();
    }

    /// <summary>ARC-UI-3343: the window that holds the quantity question now (the inventory's or the barter's), null when none asks.</summary>
    private protected IAreaQuantityHost? AskingQuantityHost =>
        _barterPanel is { Asking: true } barter ? barter : _inventoryPanel is { Asking: true } inventory ? inventory : null;

    private static int? KeypadDigit(Key key) => key is >= Key.Kp0 and <= Key.Kp9 ? (int)(key - Key.Kp0) : null;
}
