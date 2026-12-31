using Arcanum.Data.Area;
using Arcanum.Data.Messages;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the item on the game cursor asks the client: the inventory window and its quantity question, the windows and the bars, whose turn it is, and the status lines. An answer is asked anew each time and never kept.</summary>
internal interface ICursorItemPort : IInventoryWindowPort
{
    /// <summary>The hero's own inventory is drawn again with the text in its status line.</summary>
    void ShowInventoryStatus(string text);
    /// <summary>The inventory window closes.</summary>
    void EndInventory();
    /// <summary>The quantity window asks how many units the move takes.</summary>
    void AskQuantity(AreaQuantityMove move);
    /// <summary>What a pile of the hero's coins is.</summary>
    SessionItemKind GoldPileKind();
    /// <summary>An open target cursor closes.</summary>
    void CancelTargetModes(string why);

    /// <summary>Whether a window, a cover or a panel holds the world.</summary>
    bool WorldModal { get; }
    /// <summary>Whether a dialog runs.</summary>
    bool ConversationOpen { get; }
    /// <summary>Whether another critter has the turn.</summary>
    bool AnotherHasTheTurn { get; }
    /// <summary>Whether the game view takes the mouse now.</summary>
    bool WorldClickInputOpen { get; }
    /// <summary>Whether the point is on one of the message window's scroll areas.</summary>
    bool OnMessageScroll(Vector2 at);
    /// <summary>Whether the point is on the top or the bottom bar.</summary>
    bool OutsideGameViewWindow(Vector2 at);

    /// <summary>Whether the point is the game view's own: no bar, window or black takes a button there.</summary>
    bool OnGameView(Vector2 at);
    /// <summary>A hotkey slot took the held item with a right release, which the game view then does not get.</summary>
    void TakeRightRelease();

    /// <summary>The hero's goal runs; null without them.</summary>
    AreaHeroRunsHost? HeroRunsHost();
    /// <summary>Whether the hero's throw swing plays.</summary>
    bool ThrowPlaying { get; }
    /// <summary>The message bar says that a hotkey entry already holds an item of this kind (0x57E8D0, line 4000).</summary>
    void ShowSameKindOnBar();
    /// <summary>The status line of the map is written anew.</summary>
    void RefreshAreaStatus();
}

// The item on the game cursor: what is held, how it is lifted, when it goes back and what sounds. The rules without the engine are Arcanum.World's AreaHeldThrow and Arcanum.Presentation's HeldCursorRelease; the throw is
// ViewerHeroThrow's. The client's old names stand in TerrainViewerHeldThrowPort.cs.
// ARC-UI-063: the item held on the game cursor and its throw (docs/rendering/terrain-viewer.md#inventory-throw-from-the-game-cursor-arc-ui-063;
// ledger IW18, TT1, TT2, TT6, TT7, CU7). A left release of a held item in the own inventory window's round view, or on its use icon for
// an item whose use is a throw, lifts it onto the game cursor and closes the window; a left press in the game view throws it at the
// pressed tile (an object's tile when one is under the pointer) through the session (ARC-COMBAT-023), and the item flies on the
// projectile host of the "default throws" dagger. Steamwoven keeps the item in the hero's pack or slot until the throw (the original
// removes it at the lift), so putting it back only empties the cursor.
internal sealed class ViewerCursorItem(ViewerScene scene, ICursorItemPort client, ViewerSound sound)
{
    private readonly ViewerScene _scene = scene;
    private readonly ICursorItemPort _client = client;
    private readonly ViewerSound _sound = sound;

    // ARC-UI-086: an ammunition stack on the cursor carries the units to throw (the lift's quantity question) and the kind the split makes.
    internal sealed record GameCursorItem(string Item, string Name, GameSessionOwner Owner, int Map, int? Count = null, SessionItemKind? StackKind = null, bool Dragged = false);

    internal GameCursorItem? _gameCursorItem;
    internal string? _heldThrowNotice;
    // When the notice was set: it shows while an item is held and for a while after.
    private ulong _heldThrowNoticeAt;
    private const ulong HeldThrowNoticeMs = 8000;
    /// <summary>The weapon a default throw put on the cursor until the throw goal begins.</summary>
    internal readonly AreaDefaultThrow _defaultThrow = new();

    /// <summary>
    /// The map drop with flag 4 of a held item of the own window (IW18; the use icon's for <c>OIF_USE_IS_THROW</c>, IW6): the lift's
    /// checks (<see cref="AreaHeldThrow.Lift"/>: the original's remove check refuses a no-drop item, a few script mixes are NOT READY) leave a refused
    /// item where it was with the reason in the window; otherwise the window closes and the item is on the game cursor.
    /// </summary>
    internal void LiftToGameCursor(string item, string source)
    {
        if (!_client.InventoryOpen || !_client.InventoryActive || _client.InventoryHolder is not null) return;
        var session = _scene.Session!;
        var name = _client.InventoryHost!.ItemName(session, item, _client.Names);
        var worn = session.QueryEquipment().Worn.Any(entry => entry.Entity == item);
        string message;
        if (session.QueryHero() is null) message = "not thrown: needs a hero (start with --hero)";
        else if (_client.InventoryHost.GridMoveItem(session, item, _scene.Kit.GridMove) is not { } facts) message = $"not thrown: {name}'s facts do not read here";
        else if (AreaHeldThrow.Lift(facts) is var refused && refused != GameSessionFailure.None) message = AreaHeldThrow.Refusal(refused, name);
        else if (item == SessionHeroGrid.GoldEntity)
        {
            // ARC-UI-094 (QW1): the gold pile's coins are lifted like a stack: one coin lifts at once, more ask how many.
            var coins = session.QueryGold();
            var move = new AreaQuantityMove(item, name, null, _client.GoldPileKind(), coins) { ToCursor = true };
            if (coins < 1) message = "not thrown: the hero holds no coin";
            else
            {
                _sound.PlayReleasedItemSounds(item);
                if (QuantityBar.Ask((int)SessionItemType.Gold, coins, takenFromLoot: false, takeAll: false) is { } count) FinishStackLift(move, count);
                else _client.AskQuantity(move);
                return;
            }
        }
        else if (facts.Kind.Type == SessionItemType.Ammo)
        {
            // ARC-UI-086 (QW1): an ammunition stack is put back and its quantity read: one unit lifts at once, more ask how many.
            if (_client.InventoryView(null).Pc.FirstOrDefault(line => line.Entity == item) is not { StackKind: { } kind } line)
                message = $"not thrown: {name}'s stack facts do not read here";
            else
            {
                var move = new AreaQuantityMove(item, name, null, kind, line.Units) { ToCursor = true };
                _sound.PlayReleasedItemSounds(item);
                if (QuantityBar.Ask((int)kind.Type, line.Units, takenFromLoot: false, takeAll: false) is { } count) FinishStackLift(move, count);
                else _client.AskQuantity(move);
                return;
            }
        }
        else
        {
            PutOnGameCursor(new(item, name, session, _scene.CurrentMap), source, worn);
            return;
        }
        GD.Print($"ARC-UI-063 lift item={item} source={source} refused: {message}");
        _client.ShowInventoryStatus(message);
        _client.RefreshReadyStatus();
    }

    /// <summary>
    /// ARC-UI-087: an item of the hero's put on the game cursor from the hotkey bar, without the inventory window: the activation's Hold (0x54FCF0 →
    /// 0x573740, which runs the move with flag 4, the same lift as the map drop of IW18, so a pack item with the throw use is lifted by its key or click),
    /// and the throw of an item dragged off its entry (<see cref="ThrowDragged"/>). An item held before is
    /// put back (0x575770) and the inventory window closes (0x573440). The lift's refusals are <see cref="AreaHeldThrow.Lift"/>'s; an ammunition stack
    /// goes whole (the quantity question belongs to the window's moves, QW1; the activation's own flag 0x20 asks none). Null when the item is on the
    /// cursor, else why not (the item stays where it was).
    /// </summary>
    internal string? HoldItemOnGameCursor(string item, string source)
    {
        if (_scene.Session is not { } session || _client.InventoryHost is null || _scene.Actor.Session is not AreaGridSession) return "the cursor is not ready here";
        if (session.QueryHero() is null) return "not thrown: needs a hero (start with --hero)";
        var name = _client.InventoryHost.ItemName(session, item, _client.Names);
        if (_client.InventoryHost.GridMoveItem(session, item, _scene.Kit.GridMove) is not { } facts) return $"not thrown: {name}'s facts do not read here";
        var worn = session.QueryEquipment().Worn.Any(entry => entry.Entity == item);
        if (AreaHeldThrow.Lift(facts) is var refused && refused != GameSessionFailure.None) return AreaHeldThrow.Refusal(refused, name);
        int? count = null;
        if (facts.Kind.Type == SessionItemType.Ammo && (count = session.QueryAmmo(item)?.Units) is not > 0) return $"not thrown: {name} has no units";
        if (item == SessionHeroGrid.GoldEntity && (count = session.QueryGold()) is not > 0) return "not thrown: the hero holds no coin"; // ARC-UI-094: the whole pile
        if (_client.ThrowPlaying) return "not thrown: a throw is playing";
        _client.CancelTargetModes("an item was taken");
        PutBackGameCursorItem("another item was taken");
        if (_client.InventoryOpen) _client.EndInventory();
        PutOnGameCursor(new(item, name, session, _scene.CurrentMap, count, count is null ? null : item == SessionHeroGrid.GoldEntity ? _client.GoldPileKind() : facts.Kind, Dragged: source == "hotkey-drag"), source, worn);
        return null;
    }

    // The item is on the game cursor: the window closes (IW18).
    private void PutOnGameCursor(GameCursorItem held, string source, bool worn)
    {
        _gameCursorItem = held;
        var range = held.Owner.QueryHeroThrowRange(held.Item, held.Count);
        var units = held.Count is { } n ? $"{n} of " : "";
        SetHeldThrowNotice($"{units}{held.Name} on the cursor (thrown range {range?.ToString() ?? "-"}): left-click a tile to throw it, right-click puts it back");
        GD.Print($"ARC-UI-063 lift item={held.Item} source={source} worn={worn} range={range?.ToString() ?? "-"}" + (held.Count is { } c ? $" count={c}" : ""));
        if (_client.InventoryOpen) _client.EndInventory();
        _client.RefreshReadyStatus();
    }

    /// <summary>
    /// ARC-UI-086 (QW1, QW5, IW18): the quantity of an ammunition stack's lift is known (one unit, or the question's accepted count): 0 lifts nothing
    /// (the request returns before any move, the stack stays); otherwise the units are on the game cursor and the window closes. Steamwoven splits
    /// them off at the throw (the original at the lift), so a put back only empties the cursor.
    /// </summary>
    internal void FinishStackLift(AreaQuantityMove move, int count)
    {
        var session = _scene.Session!;
        if (count <= 0)
        {
            GD.Print($"ARC-UI-086 lift item={move.Item} count=0 nothing");
            _client.ShowInventoryStatus($"nothing lifted: {move.Name} stays");
            _client.RefreshReadyStatus();
            return;
        }
        _sound.PlayItemSound(move.Item, _sound.DropSoundFacts(move.Item), AreaItemMoveSounds.Counted(move.Kind.Type));
        PutOnGameCursor(new(move.Item, move.Name, session, _scene.CurrentMap, count, move.Kind), "round-view", false);
    }

    /// <summary>The held item goes back (0x575770): the cursor is empty, the item stays in the hero's pack or slot, and its drop sound plays once (<see cref="AreaItemMoveSounds.CursorPutBack"/>).</summary>
    internal void PutBackGameCursorItem(string why)
    {
        if (_gameCursorItem is not { } held) return;
        _gameCursorItem = null;
        _sound.PlayCursorPutBack(held.Item, held.Owner, _scene.Session, _defaultThrow.Item == held.Item);
        SetHeldThrowNotice($"{held.Name} went back ({why})");
        GD.Print($"ARC-UI-063 put-back item={held.Item} why={why}");
        _client.RefreshReadyStatus();
    }

    /// <summary>Per frame: a held item goes back when its map or session is no longer shown, a window opens, or the hero no longer holds
    /// it (PROJECT: the original keeps the item on the cursor; here it never left the hero).</summary>
    internal void ProcessGameCursorItem()
    {
        if (_gameCursorItem is not { } held) return;
        var shown = _client.InventoryActive && ReferenceEquals(held.Owner, _scene.Session) && held.Map == _scene.CurrentMap;
        if (AreaHeldThrow.GoesBack(shown, _client.WorldModal, () => _scene.Session!.QueryHeroLife() is { Status.IsActive: true }, () => _scene.Session!.QueryHeroThrowRange(held.Item, held.Count) is not null) is { } why)
            PutBackGameCursorItem(why);
    }

    /// <summary>A mouse release over the bars or the game view with an item on the cursor (<see cref="HeldCursorRelease"/>); true when the item left the cursor. The message window's scroll areas have their own (<see cref="PutBackAtScroll"/>).</summary>
    internal bool GameCursorReleased(bool left, Vector2 at, int? slot, bool clicked)
    {
        if (_gameCursorItem is not { } held || GameCursorThrowPending || _client.WorldModal || _client.ConversationOpen || left && _client.OnMessageScroll(at)) return false;
        var overBar = _client.OutsideGameViewWindow(at);
        // The black beside the picture and a panel over the world are no part of the original's screen.
        if (!overBar && slot is null && !_client.OnGameView(at)) return false;
        var (counted, twin) = (held.Count is not null, held.Owner.QueryHotkeyHoldsSameKind(held.Item));
        var kind = HeldCursorRelease.Decide(counted, twin, left, overBar, slot is not null, clicked, _client.AnotherHasTheTurn);
        if (kind == HeldCursorReleaseKind.Drag) _gameCursorItem = held with { Dragged = true };
        else if (kind == HeldCursorReleaseKind.Put)
        {
            if (!left) _client.TakeRightRelease();
            PutOnEntry(held, slot!.Value);
        }
        else if (kind == HeldCursorReleaseKind.PutBack)
        {
            if (twin && !counted) _client.ShowSameKindOnBar();
            PutBackGameCursorItem(twin ? "the hotkey bar holds one like it" : "released over the bar");
        }
        return kind is HeldCursorReleaseKind.PutBack or HeldCursorReleaseKind.Put;
    }

    /// <summary>The held item goes on a hotkey entry with its one drop sound and nothing activates (0x57E8D0): it leaves its old entry or its worn slot first, as the original's lift
    /// has done already, and the entry's old item goes to the pack. What refuses it puts it back with the same sound.</summary>
    private void PutOnEntry(GameCursorItem held, int slot)
    {
        var session = held.Owner;
        string? refused = null;
        if (session.QueryEquipment().Worn.FirstOrDefault(worn => worn.Entity == held.Item) is { } worn && _client.InventoryHost is { } host
            && session.Unequip(session.Version, worn.Slot, host.InsertCheck, host.ItemScripts(session), _client.ItemTriggersNow()) is { Disposition: GameSessionDisposition.Rejected } kept)
            refused = $"{kept.Failure} {kept.Refusal}";
        if (refused is null)
        {
            var entry = HotkeyEntry.ForItem(held.Item);
            for (var i = 0; i < HotkeyRules.Entries; i++) if (i != slot && session.QueryHotkeys().Entries[i] == entry) session.ClearHotkey(session.Version, i);
            if (session.AssignHotkey(session.Version, slot, entry) is { Disposition: GameSessionDisposition.Rejected } result) refused = result.Failure.ToString();
        }
        GD.Print($"cursor-item hotkey-drop slot={slot} item={held.Item} refused={refused ?? "-"}");
        if (refused is not null) { PutBackGameCursorItem($"not put on the hotkey bar: {refused}"); return; }
        _gameCursorItem = null;
        _sound.PlayCursorPutBack(held.Item, session, _scene.Session, defaultThrow: false);
        SetHeldThrowNotice($"{held.Name} is on the hotkey bar");
        _client.RefreshReadyStatus();
    }

    /// <summary>A left press in the game view while an item is dragged off its hotkey entry (0x57E8B0, then the lift 0x573740): the item goes on the cursor and the press throws it.
    /// False when nothing was thrown and the item did not go back: the drag goes on.</summary>
    internal bool ThrowDragged(string item, Action press)
    {
        if (HoldItemOnGameCursor(item, "hotkey-drag") is { } refused) { SetHeldThrowNotice(refused); _client.RefreshAreaStatus(); return false; }
        press();
        if (_gameCursorItem is null || GameCursorThrowPending) return true;
        _gameCursorItem = null;
        return false;
    }

    internal bool PutBackAtScroll() { var goes = _gameCursorItem is not null && !_client.AnotherHasTheTurn && !GameCursorThrowPending; if (goes) PutBackGameCursorItem("released on the message window"); return goes; }
    internal bool GameCursorThrowPending => _gameCursorItem is { } held && _client.HeroRunsHost()?.ThrowRun?.Bottom.Item == held.Item; // the press threw it; the swing's start empties the cursor

    /// <summary>ARC-UI-063 (TT7): a right release in the game view puts a held item back (0x54E228, after the release's own action).</summary>
    internal void GameCursorRightRelease()
    {
        if (_client.WorldClickInputOpen && !_client.AnotherHasTheTurn && !GameCursorThrowPending) PutBackGameCursorItem("a right click");
    }

    // The item as the lift put it on the cursor: the units the throw's frame carries (a partial lift of a stack), or the whole pile of ammunition or coin, or null when its facts do not read (the throw then refuses and says so).
    internal GameCursorItem? RestoredCursorItem(GameSessionOwner owner, string item)
    {
        if (_client.InventoryHost is null || owner.QueryHero() is null || _client.InventoryHost.GridMoveItem(owner, item, _scene.Kit.GridMove) is not { } facts)
        {
            SetHeldThrowNotice("the loaded throw stopped: the item's facts do not read here (it stays in the pack)"); _client.RefreshAreaStatus();
            GD.Print($"ARC-DEV-317 throw-adopt item={item} refused (facts)");
            return null;
        }
        var units = _client.HeroRunsHost()?.ThrowRun?.Bottom.Count is > 0 and var c ? c : (int?)null;
        int? count = units ?? (item == SessionHeroGrid.GoldEntity ? owner.QueryGold() : facts.Kind.Type == SessionItemType.Ammo ? owner.QueryAmmo(item)?.Units : null);
        return new(item, _client.InventoryHost.ItemName(owner, item, _client.Names), owner, _scene.CurrentMap, count, count is null ? null : item == SessionHeroGrid.GoldEntity ? _client.GoldPileKind() : facts.Kind);
    }

    internal void SetHeldThrowNotice(string notice) { _heldThrowNotice = notice; _heldThrowNoticeAt = Time.GetTicksMsec(); }

    internal string HeldThrowStatus() => _heldThrowNotice is null || !_client.InventoryActive
        || _gameCursorItem is null && Time.GetTicksMsec() - _heldThrowNoticeAt > HeldThrowNoticeMs ? string.Empty : $" | throw: {_heldThrowNotice}";
}
