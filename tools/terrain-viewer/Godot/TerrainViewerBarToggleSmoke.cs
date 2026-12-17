using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-3623 (ledger IB1-IB5), part of ARC_AREA_MAP_SMOKE_ONLY=bar: F10 hides both strips and the compact panel takes the
    // gauges; Ctrl+F10 and a release without its press do nothing; the inventory, sheet and logbook bring the hidden bar back and
    // hide it again on leave; F10 inside such a window hides it without a stale memory; F10 shows it again. ARC-UI-3741: the M and K
    // panes over the hidden bar. ARC_AREA_BAR_CAPTURE=PREFIX saves PREFIX-hud-f10-shown.png, -f10-hidden.png, -f10-m-open.png,
    // -f10-over-pane.png, -f10-window-gauges.png and -f10-restored.png (ignored local files, original-derived, never committed).
    private async Task RunAreaBarToggleSmokeAsync(Func<int, Task> frames, bool steamwoven)
    {
        static void Require(bool value, string why) { if (!value) { GD.Print("ARC-UI-3623 bar toggle smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-3623 bar toggle smoke: " + why); } }
        void Send(Key key, bool pressed, bool ctrl = false, char unicode = '\0') =>
            InputWorld(new InputEventKey { Keycode = key, PhysicalKeycode = key, Unicode = unicode, Pressed = pressed, CtrlPressed = ctrl });
        async Task Tap(Key key, bool ctrl = false, char unicode = '\0') { Send(key, true, ctrl, unicode); Send(key, false, ctrl, unicode); await frames(3); }
        void Bars(bool shown, string when)
        {
            Require(_interfaceWindows.Bar.Hidden != shown && _gameBarPanel!.Visible == shown && InterfaceBarsOn == shown,
                $"{when}: bars shown {_gameBarPanel!.Visible}, hidden {_interfaceWindows.Bar.Hidden} (stack {StackText()})");
            Require((AreaGameBarPanel.TopInset > 0) == shown && (AreaGameBarPanel.BottomInset > 0) == shown,
                $"{when}: insets {AreaGameBarPanel.TopInset}/{AreaGameBarPanel.BottomInset}");
            Require(_heroGauges is { } gauges && gauges.ShownForSelfTest() && gauges.PlacementForSelfTest().InBars == shown || WorldModal,
                $"{when}: the gauges are in {(shown ? "the vials" : "the compact panel")}");
        }

        if (AnyWindowOpen) CloseOtherInterfaceWindows();
        await frames(3);
        Bars(true, "before F10");
        await CaptureHudAsync("f10-shown", frames);
        await RunAreaTrapNameSmokeAsync(frames, key => Tap(key), "f10-trap-name");
        Send(Key.F10, true); await frames(2);
        Bars(true, "F10 pressed and not yet released");
        Send(Key.F10, false); await frames(3);
        Bars(false, "F10 released");
        await CaptureHudAsync("f10-hidden", frames);
        await RunAreaHiddenHotkeysSmokeAsync(frames, key => Tap(key));
        await RunAreaHiddenGaugePanelSmokeAsync(frames);
        await RunAreaMessagePopupSmokeAsync(frames, key => Tap(key), "f10-popup");
        await RunAreaPopupHoverSmokeAsync(frames, key => Tap(key), "f10-hover");
        await Tap(Key.F10, ctrl: true);
        Bars(false, "Ctrl+F10");
        Require(_hud?.StickyText.Contains("Reserved:", StringComparison.Ordinal) != true, "Ctrl+F10 was named a reserved key: " + _hud?.StickyText);
        Send(Key.F10, false); await frames(2);
        Bars(false, "a release without its press");
        Send(Key.F10, true); Send(Key.F10, false, ctrl: true); Send(Key.F10, false); await frames(2);
        Bars(false, "a press whose release came with Ctrl, then a lone release");

        // ARC-UI-3741 (ledger IB6): M and K over the hidden bar bring it back with their pane and the same key hides it again; F10 over
        // an open pane hides it with the bar, and the key's close then changes nothing.
        await Tap(Key.M, unicode: 'm');
        await CaptureHudAsync("f10-m-open", frames);
        Require(_spellPane is { Shown: true }, "M opened the spell pane over a hidden bar: " + _spellNotice);
        Bars(true, "M over a hidden bar");
        Require(_gameBar.IsOn(AreaBarButton.Spells), "M over a hidden bar: Spells is down");
        await Tap(Key.M, unicode: 'm');
        Require(_spellPane is { Shown: false }, "M closed the pane");
        Bars(false, "M again");
        await Tap(Key.K, unicode: 'k');
        Bars(true, "K over a hidden bar");
        Require(_gameBar.IsOn(AreaBarButton.Skills), "K over a hidden bar: Skills is down " + _gameBarNotice);
        await Tap(Key.M, unicode: 'm');
        Bars(true, "M over the skills pane");
        Require(_spellPane is { Shown: true } && !_gameBar.IsOn(AreaBarButton.Skills), "M took the pane from Skills");
        await Tap(Key.F10);
        await CaptureHudAsync("f10-over-pane", frames);
        Bars(false, "F10 over the open spell pane");
        Require(_spellPane is { Shown: true } openPane && !openPane.DrawnForSelfTest(), "the spell pane stays open and is not drawn under F10");
        await Tap(Key.M, unicode: 'm');
        Require(_spellPane is { Shown: false }, "M closed the unseen pane");
        Bars(false, "M closed the unseen pane");
        await Tap(Key.F10);
        await Tap(Key.K, unicode: 'k');
        await Tap(Key.K, unicode: 'k');
        Bars(true, "K twice over a bar the player showed");
        await Tap(Key.F10);
        Bars(false, "F10 after the panes");

        await Tap(Key.I, unicode: 'i');
        Require(InventoryOpen, "I opened the inventory with the bar hidden");
        Bars(true, "the inventory over a hidden bar");
        await CaptureHudAsync("f10-restored", frames);
        await Tap(Key.C, unicode: 'c');
        Require(SheetOpen && !InventoryOpen, "C switched to the sheet");
        Bars(true, "the sheet after the inventory");
        await Tap(Key.C, unicode: 'c');
        Require(!AnyWindowOpen, "C closed the sheet");
        Bars(false, "after the sheet");
        await Tap(Key.L, unicode: 'l');
        Require(LogbookOpen, "L opened the logbook");
        Bars(true, "the logbook over a hidden bar");
        await Tap(Key.L, unicode: 'l');
        Bars(false, "after the logbook");

        // F10 inside a restored bar's window: the bar hides there and the window's leave forgets it, so after F10 shows the bar a later
        // window does not hide it (the original's remembered word would stay set: the technical fix).
        await Tap(Key.I, unicode: 'i');
        await Tap(Key.F10);
        Require(InventoryOpen && _interfaceWindows.Bar.Hidden && !_gameBarPanel!.Visible, "F10 hid the restored bar inside the inventory");
        Require(_heroGauges is { } compact && compact.ShownForSelfTest() && !compact.PlacementForSelfTest().InBars, "the compact gauges stay over a window F10 hid the bar in");
        await CaptureHudAsync("f10-window-gauges", frames);
        await Tap(Key.I, unicode: 'i');
        Bars(false, "after the inventory the player hid the bar in");
        await Tap(Key.F10);
        Bars(true, "F10 shows it again");
        await Tap(Key.L, unicode: 'l');
        await Tap(Key.L, unicode: 'l');
        Bars(true, "after a later logbook");
        // The Steamwoven layout (suspended for the rest of this smoke) hides and restores its strips the same way.
        if (steamwoven)
        {
            var suspended = SteamwovenHud.Suspended;
            SteamwovenHud.Suspended = false; _gameBarPanel!.Relayout(); await frames(5);
            await CaptureHudAsync("f10-steamwoven-shown", frames);
            await Tap(Key.F10);
            Require(_interfaceWindows.Bar.Hidden && !_gameBarPanel!.Visible, "F10 hid the Steamwoven bars");
            await CaptureHudAsync("f10-steamwoven-hidden", frames);
            await RunAreaMessagePopupSmokeAsync(frames, key => Tap(key), "f10-steamwoven-popup");
            await RunAreaPopupHoverSmokeAsync(frames, key => Tap(key), "f10-steamwoven-hover");
            await Tap(Key.I, unicode: 'i');
            Require(InventoryOpen && _gameBarPanel!.Visible, "the inventory brought the Steamwoven bars back");
            await frames(5);
            await CaptureHudAsync("f10-steamwoven-restored", frames);
            await Tap(Key.I, unicode: 'i');
            Require(!InventoryOpen && !_gameBarPanel!.Visible, "closing the inventory hid them again");
            await Tap(Key.F10);
            Require(_gameBarPanel!.Visible, "F10 showed the Steamwoven bars");
            SteamwovenHud.Suspended = suspended; _gameBarPanel.Relayout(); await frames(3);
        }
        GD.Print($"ARC-UI-3623 native-smoke bar-toggle PASS steamwoven={steamwoven}");
    }
}
