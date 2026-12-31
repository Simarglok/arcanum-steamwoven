using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// The hotkey bar and the item on the game cursor (ledger ARC-UI-6526), by real mouse events: a drag of an item entry off the bar, the throw during it, a drop on a slot and a second item of the same kind.
public partial class ViewerToolsApp
{
    private async Task SmokeItemOnSlotsAsync(GameSessionOwner session, AreaHotkeyBarView view, string item, Func<int, Task> frames, Action<Vector2, MouseButton, bool> button, Action<bool, string> require)
    {
        var world = new Vector2(40, 120);
        var (entry, slot) = (HotkeyEntry.ForItem(item), view.SlotCentreForSelfTest(3));
        async Task Release(Vector2 at, MouseButton which, bool press = true) { if (press) button(at, which, true); button(at, which, false); await frames(2); }
        bool On(int at) => session.QueryHotkeys().Entries[at] == entry;

        // A right drag that ends over the world gives the entry its item back.
        _itemSounds.Clear();
        button(slot, MouseButton.Right, true);
        await Release(world, MouseButton.Right, press: false);
        require(_hotkeyDrag is null && _gameCursorItem is null && On(3) && !view.GhostShownForSelfTest(), $"the item dragged off the bar went back to its entry: {_hotkeyNotice}");
        RequireHeardItemSounds("an item entry dragged off the bar", $"drop {item}");

        // A left release on another slot ends the drag there, as the item is held; it is no click on the entry.
        var activations = _hotkeyActivations;
        button(slot, MouseButton.Right, true);
        await Release(view.SlotCentreForSelfTest(7), MouseButton.Left);
        button(world, MouseButton.Right, false);
        require(_hotkeyDrag is null && On(7) && !On(3), $"a left release put the dragged item on slot 7: {_hotkeyNotice}");
        RequireHeardItemSounds("a dragged item dropped with the left button", $"drop {item}");
        require(session.MoveHotkey(session.Version, 7, 3).Disposition == GameSessionDisposition.Changed, "the item is on slot 3 again");
        await frames(1);

        // The open inventory window takes the release on its grid: the item leaves the bar for that place.
        session.ClearHotkey(session.Version, 3);
        var free = session.QueryHeroGrid().Items.Single(placed => placed.Entity == item).Slot;
        require(session.AssignHotkey(session.Version, 3, entry).Disposition == GameSessionDisposition.Changed, "the item is on slot 3 for the window");
        OpenInventory();
        await frames(3);
        var area = _inventoryPanel!._area;
        _itemSounds.Clear();
        button(slot, MouseButton.Right, true);
        await Release(area.GetGlobalTransformWithCanvas() * (AreaInventoryGridArea.CellCentre(free) * area._scale), MouseButton.Right, press: false);
        await frames(3);
        require(InventoryOpen && _hotkeyDrag is null && _inventoryPanel.Held is null, "the window took the release and stays open");
        require(!On(3) && session.QueryHeroGrid().Items.Any(placed => placed.Entity == item && placed.Slot == free), $"the item left the bar for cell {free}: {_inventoryStatus}");
        RequireHeardItemSounds("a dragged item released on the grid", $"drop {item}");
        EndInventory();
        await frames(3);

        // An item held on the cursor goes on the slot under either button, with one sound, and nothing activates.
        foreach (var (at, which) in new[] { (3, MouseButton.Left), (5, MouseButton.Right) })
        {
            var refused = HoldItemOnGameCursor(item, "smoke");
            if (refused is not null) { GD.Print($"cursor-item native-smoke slots SKIP the rest: {item} is not lifted ({refused})"); return; }
            _itemSounds.Clear();
            await Release(view.SlotCentreForSelfTest(at), which);
            require(_gameCursorItem is null && On(at) && Enumerable.Range(0, HotkeyRules.Entries).Count(On) == 1, $"the held item is on slot {at} alone: {_heldThrowNotice}");
            require(_hotkeyActivations == activations, "no entry was activated");
            RequireHeardItemSounds($"the held item released on slot {at}", $"drop {item}");
        }

        // A second item of the kind goes back with the message, on a slot and beside the slots.
        var made = session.CreateItemForHero(session.Version, HeroItemKind(session, item)!.Value, _ => SessionInsertVerdict.Accepted).Item;
        require(made is not null, "a second item of the kind is made");
        var line = (_gameBarContent?.Texts ?? AreaGameBarTexts.Project("no game bar")).Text(AreaGameBarTexts.SameKindOnBarMessage);
        foreach (var at in new[] { view.SlotCentreForSelfTest(4), view.SlotCentreForSelfTest(5), slot + new Vector2(0, 40) * _gameBarPanel!.Factor })
        {
            require(HoldItemOnGameCursor(made!, "smoke") is null, $"the second item is lifted: {_heldThrowNotice}");
            _itemSounds.Clear();
            _messageClockShiftForSelfTest += AreaMessageLog.QuietMilliseconds + 1;
            await Release(at, MouseButton.Left);
            require(_gameCursorItem is null && On(5) && session.QueryHotkeys().Entries[4].IsEmpty && _hotkeyActivations == activations, "the second item went back and the bar is as it was");
            RequireHeardItemSounds("a second item of the kind", $"drop {made}");
            require(_messageLog.Shown is { Kind: AreaMessageKind.Hover } shown && shown.Title == line, $"the message bar says so: '{_messageLog.Shown?.Title}' for '{line}'");
        }

        // A left press in the game view during the drag throws the item; the right release after it puts nothing back.
        for (var wait = 0; wait < 60 && !WorldClickInputOpen; wait++)
        {
            _areaSmokeTime++;
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
        }
        require(WorldClickInputOpen, $"the game view takes a press (focused={_worldFocused} gameView={GameViewModeOpen} uiFocus={WorldUiFocus} plan={_readyActorPlan is not null} gate={_worldGate.IsOpen})");
        // The world acts on the right release that ends a drag over it, as on any other: combat mode ends (0x54DE50).
        void PressR() { foreach (var down in new[] { true, false }) InputWorld(new InputEventKey { Keycode = Key.R, PhysicalKeycode = Key.R, Pressed = down }); }
        if (!HeroInCombatMode) PressR();
        require(HeroInCombatMode, "R entered combat mode");
        var ground = GetViewport().GetVisibleRect().Size * new Vector2(.45f, .6f);
        _itemSounds.Clear();
        button(view.SlotCentreForSelfTest(5), MouseButton.Right, true);
        button(ground, MouseButton.Right, false);
        require(!HeroInCombatMode && On(5) && _hotkeyDrag is null, $"the release ended combat mode and the item is on its entry: {_combatModeNotice}");
        RequireHeardItemSounds("a drag that ended over the world in combat mode", $"drop {item}");
        // R6917-5: let go over the bar beside the slots, dragged or held, the item goes back and the game view acts too; a slot that takes it keeps the release.
        var beside = slot + new Vector2(0, 40) * _gameBarPanel!.Factor;
        PressR();
        button(view.SlotCentreForSelfTest(5), MouseButton.Right, true);
        button(beside, MouseButton.Right, false);
        require(!HeroInCombatMode && On(5) && _hotkeyDrag is null, $"a dragged item let go over the bar ended combat mode and is on its entry: {_combatModeNotice}");
        PressR();
        require(HeroInCombatMode && HoldItemOnGameCursor(item, "smoke") is null, $"the item is held in combat mode: {_heldThrowNotice}");
        await Release(view.SlotCentreForSelfTest(5), MouseButton.Right);
        require(HeroInCombatMode && _gameCursorItem is null && On(5), $"a slot that takes the held item keeps the release: {_combatModeNotice}");
        require(HoldItemOnGameCursor(item, "smoke") is null, $"the item is held again: {_heldThrowNotice}");
        await Release(beside, MouseButton.Right);
        require(!HeroInCombatMode && _gameCursorItem is null, $"a held item let go over the bar went back and combat mode ended: {_combatModeNotice}");
        if (!On(5)) session.AssignHotkey(session.Version, 5, entry);
        await frames(1);
        _itemSounds.Clear();
        button(view.SlotCentreForSelfTest(5), MouseButton.Right, true);
        button(ground, MouseButton.Left, true);
        require(_hotkeyDrag is null && GameCursorThrowPending && !On(5), $"the press threw the item, which left its entry (drag={_hotkeyDrag is not null} held={_gameCursorItem?.Item} entry={On(5)}): {_heldThrowNotice}");
        RequireHeardItemSounds("the throw of a dragged item", $"drop {item}");
        button(ground, MouseButton.Left, false);
        button(ground, MouseButton.Right, false);
        require(GameCursorThrowPending, "the right release leaves the throw alone");
        HeroRunsHost()?.EndThrow("smoke");
        PutBackGameCursorItem("smoke");
        await frames(1);
        foreach (var at in Enumerable.Range(0, HotkeyRules.Entries).Where(On)) session.ClearHotkey(session.Version, at);
        GD.Print($"cursor-item native-smoke slots PASS item={item} grid={free} message=\"{line}\"");
    }
}
