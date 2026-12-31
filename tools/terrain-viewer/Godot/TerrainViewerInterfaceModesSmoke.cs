using Arcanum.Presentation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// Native observation (ARC-DEV-111, MIG16 S4, SM23 of the open bugs plan; ARC_AREA_MAP_SMOKE_ONLY=inv-ui, map mode with --hero): the interface
// mode stack through the production key route (Input events the way a player's keys arrive). The window keys of the original's bar handler
// replace the open window (I, C, L: the inventory, the sheet and the logbook take each other's place and the stack and the panels agree after
// each); Escape is the main loop's key and opens the in-play menu over every mode (the inventory family closes under it, the logbook and a
// target mode stay, and Continue returns to them); the game view's mode guard follows the stack (a window owns the mouse, a target mode
// does not); the number row picks a hotkey slot with a window open. ARC-DEV-306 adds the item steps of SM23 (TerrainViewerInventoryItemsSmoke:
// the mouse drop on a hotkey slot, the right-release use, a note's reading, the Spells button). Not covered: boots, the sort buttons and the
// worn/bag switch, which need the kit and the inventory rows the other stages own.
public partial class ViewerToolsApp
{
    private async Task RunAreaInterfaceModesSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || !InventoryActive || !SheetActive || !LogbookActive)
        { GD.Print($"ARC-DEV-111 native-smoke inv-ui NONE map={_readyMapName} (no hero or no window of the stack)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-DEV-111 inv-ui smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_INV_UI_SMOKE_FAILED");
        }
        async Task Frames(int count = 2) { for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        async Task Press(Key key) { InventoryKey(key); await Frames(); }
        string State() => $"stack {StackText()} inventory={InventoryOpen} sheet={SheetOpen} logbook={LogbookOpen} menu={MainMenuOpen}";
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true;
        // Saves go to a folder of their own, never the player's.
        _saveLibraryForSelfTest = new(ViewerAutomatedStorage.TempFolder("arc-dev-111-"));
        var steps = new List<string>();
        try
        {
            _worldFocused = true;
            if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await Frames(); }
            Require(!AnyWindowOpen && StackText() == "Game" && GameViewModeOpen && WindowPanelsMatchStack && TargetsMatchStack, "the base: " + State());

            // Window keys replace each other (SA40, 0x54D959): the opener pops the open window and pushes its own.
            await Press(Key.I);
            Require(InventoryOpen && StackText() == "Game>Inventory" && WindowPanelsMatchStack && !GameViewModeOpen, "I opened the inventory: " + State());
            await Press(Key.C);
            Require(SheetOpen && !InventoryOpen && StackText() == "Game>Character" && WindowPanelsMatchStack, "C replaced the inventory by the sheet: " + State());
            await Press(Key.L);
            Require(LogbookOpen && !SheetOpen && StackText() == "Game>Logbook" && WindowPanelsMatchStack, "L replaced the sheet by the logbook: " + State());
            steps.Add("I, C, L replace each other");

            // The number row works with a window open (SA44: in every mode but the dialog).
            _hotkeyNotice = null;
            await Press(Key.Key1);
            Require(_hotkeyNotice is { } notice && notice.StartsWith("hotkey ", StringComparison.Ordinal) && !notice.Contains("ignored: palette", StringComparison.Ordinal),
                "the number row reached the hotkey slot with the logbook open: " + _hotkeyNotice);
            steps.Add("number row picks a slot over the logbook");

            // ARC-INPUT-1124 (main loop 0x401705, key up): the press alone opens nothing over the logbook; the release opens the menu.
            InputWorld(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true });
            await Frames();
            Require(!MainMenuOpen && LogbookOpen, "an Escape press alone opened the menu over the logbook: " + State());
            InputWorld(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
            await Frames();
            Require(MainMenuOpen && LogbookOpen, "the Escape release opened the menu over the logbook: " + State());
            // ARC-INPUT-2647 (menu handler 0x546EE0, key up): the menu's own Escape press keeps it open; the release continues play.
            InputWorld(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true });
            await Frames();
            Require(MainMenuOpen && LogbookOpen, "the menu's own Escape press closed it: " + State());
            InputWorld(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
            await Frames();
            Require(!MainMenuOpen && LogbookOpen, "the menu's Escape release closed the menu and did not reopen it: " + State());
            steps.Add("Escape acts on the release (the in-play route and the menu's own)");

            // Escape opens the menu over the logbook, which stays; Continue returns to it (0x541180, 0x5412D0).
            await Press(Key.Escape);
            Require(MainMenuOpen && _mainMenu!.Window == AreaMenuWindow.InPlay && LogbookOpen && StackText() == "Game>Logbook" && WindowPanelsMatchStack,
                "Escape opened the menu (window 3) over the logbook, which stays: " + State());
            // Save Game over the open logbook: the list opens above it (the menu hides, the window stays) and its Escape returns to the menu.
            var save = _mainMenu!.Shown.FirstOrDefault(button => button.Message == 30) ?? throw new InvalidOperationException("ARC-DEV-111 inv-ui smoke: no Save Game button");
            var letter = _mainMenu.Texts.Hotkey(save) ?? throw new InvalidOperationException("ARC-DEV-111 inv-ui smoke: no letter for Save Game");
            InputWorld(new InputEventKey { Keycode = letter is >= 'A' and <= 'Z' ? (Key)letter : Key.None, PhysicalKeycode = Key.None, Unicode = char.ToLowerInvariant(letter), Pressed = true });
            InputWorld(new InputEventKey { Keycode = letter is >= 'A' and <= 'Z' ? (Key)letter : Key.None, PhysicalKeycode = Key.None, Unicode = char.ToLowerInvariant(letter), Pressed = false });
            // frames: the save list opens after one drawn frame
            for (var frame = 0; frame < 30 && !SaveListOpen; frame++) await Frames(1);
            Require(SaveListOpen && LogbookOpen && StackText() == "Game>Logbook", "Save Game opened the list over the logbook: " + State() + " " + _saveListStatus);
            await Press(Key.Escape);
            Require(!SaveListOpen && MainMenuOpen && LogbookOpen, "Escape closed the list and the menu came back over the logbook: " + State());
            await Press(Key.Escape);
            Require(!MainMenuOpen && LogbookOpen && StackText() == "Game>Logbook", "Escape continued play with the logbook open: " + State());
            await Press(Key.L);
            Require(!LogbookOpen && StackText() == "Game" && GameViewModeOpen, "L closed the logbook: " + State());
            steps.Add("Esc over the logbook keeps it");

            // The inventory family closes under the menu.
            await Press(Key.I);
            Require(InventoryOpen, "I opened the inventory: " + State());
            // ARC-UI-1267 (IW25, IW41, IW43): the own window's doll prints the hero's damage and armour ratings, which the combat host reads from the session's hero.
            var heroRatings = _inventoryPanel?.ViewForSelfTest?.HeroRatings;
            Require(heroRatings is not null, "the own inventory view has the hero's ratings (the combat host did not read them)");
            Require(heroRatings!.Damage > 0 && heroRatings.Armour >= 0, $"the hero's ratings are plausible (damage {heroRatings.Damage}, armour {heroRatings.Armour})");
            var heroDoll = session.QueryEquipment().Worn;
            GD.Print($"ARC-UI-1267 inv-ui hero doll ratings damage={heroRatings.Damage} armour={heroRatings.Armour} weaponTooHeavy={heroRatings.WeaponTooHeavy} worn={heroDoll.Count}");
            steps.Add("the hero's doll ratings are read");
            if (_inventoryPanel is { ArtMode: true } heldPanel) await CheckHeldOverBarsAsync("inventory", heldPanel._area, heldPanel.SetArtLook, false, Require);
            else Require(false, "the inventory shows the original look, so its held item can be checked over the bars");
            // ARC_AREA_INVENTORY_CAPTURE=<path>.png also saves the window three ways beside <path>-before, -after and -too-heavy.png (the ratings left out, as read, and the weapon forced too heavy) for the graphics report.
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_INVENTORY_CAPTURE") is { Length: > 0 } capture && _inventoryPanel is { } capturePanel)
            {
                var read = capturePanel.ViewForSelfTest!;
                foreach (var (name, shown) in new[] { ("before", read with { HeroRatings = null }), ("after", read), ("too-heavy", read with { HeroRatings = heroRatings with { WeaponTooHeavy = true } }) })
                {
                    capturePanel._area.Render(shown);
                    await Frames(2);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var image = GetViewport().GetTexture().GetImage();
                    if (image.SavePng(System.IO.Path.ChangeExtension(capture, null) + "-" + name + ".png") != Error.Ok) throw new InvalidOperationException("AREA_INVENTORY_CAPTURE_FAILED");
                }
                capturePanel._area.Render(read);
            }
            if (_inventoryPanel is { ArtMode: true } fillPanel && fillPanel._area is { Look: not null, _view.Grid.Count: > 0 } fillArea)
            {
                // With HD off too: then no kit part is on show, and the held item must still go over the fill.
                var hd = _gameSettings.HdInterface;
                try
                {
                    foreach (var on in new[] { false, true })
                    {
                        _gameSettings = _gameSettings with { HdInterface = on };
                        SyncInterfaceHd();
                        await Frames(6);
                        GD.Print($"ARC-UI-6259 inv-ui fills hd={on} " + await CheckInventoryFillsAsync(fillArea, Frames, Require));
                    }
                }
                finally { _gameSettings = _gameSettings with { HdInterface = hd }; SyncInterfaceHd(); await Frames(4); }
                steps.Add("the dark red fills are added to the window");
                await RequireRestedFillAsync("inventory", fillArea, Require, leave: true);
            }
            // ARC-UI-1924 (IW46): the hot spots over the damage and armour numbers show the weapon and armour stat lines in the message window.
            if (_inventoryPanel is { ArtMode: true } statPanel && statPanel._area is { Look: not null } statGrid && statPanel.ViewForSelfTest is { } statView)
            {
                var statLine = await StatHotSpotsStepAsync(statGrid, statView, "inventory");
                GD.Print("ARC-UI-1924 inv-ui " + statLine);
                steps.Add(statLine);
            }
            await Press(Key.Escape);
            Require(MainMenuOpen && !InventoryOpen && StackText() == "Game" && WindowPanelsMatchStack, "Escape opened the menu, which closed the inventory: " + State());
            await Press(Key.Escape);
            Require(!MainMenuOpen && StackText() == "Game", "Escape continued play: " + State());
            steps.Add("Esc closes the inventory family");

            // A target mode: Escape opens the menu and the mode stays (SA51); the game view acts in it; a window replaces it (SA40).
            Require(OpenTargetMode(InterfaceMode.SkillTarget), "the skill target opened: " + State());
            await Frames();
            Require(PickPocketArmed && StackText() == "Game>SkillTarget" && GameViewModeOpen && TargetsMatchStack, "the skill target is armed and the game view acts: " + State());
            await Press(Key.Escape);
            Require(MainMenuOpen && PickPocketArmed && StackText() == "Game>SkillTarget", "Escape opened the menu over the target mode, which stays: " + State());
            await Press(Key.Escape);
            Require(!MainMenuOpen && PickPocketArmed && GameViewModeOpen, "Continue returned to the same target mode: " + State());
            await Press(Key.L);
            Require(LogbookOpen && !PickPocketArmed && StackText() == "Game>Logbook" && !GameViewModeOpen && TargetsMatchStack, "a window replaced the target mode: " + State());
            await Press(Key.L);
            Require(!AnyWindowOpen && StackText() == "Game", "L closed the logbook: " + State());
            steps.Add("Esc keeps a target mode, a window replaces it");

            // ARC-DEV-200 (SA44, 0x551F70 table 0x5C72B4): the arrow keys scroll the game view in the dialog's mode (no scroll hook is set there)
            // and in no other window's mode. A stack-only dialog stands in for the conversation, whose own panel needs an NPC.
            string ScrollWhy() => $"anchor {WorldAnchor}, limit {ScrollLimitDistance()}, focused={_worldFocused} pointerIn={_pointerInWindow} pointer={_worldPointer} modal={WorldModal} uiFocus={WorldUiFocus} lifecycle={_worldLifecycleSession is not null} transfer={AreaTransferPending} scrollsView={WorldScrollsGameView} activeDevice={_worldReducer.ActiveDevice?.ToString() ?? "none"} testTime={_worldTestTime}";
            Vector2 CameraAt() => new((float)_camera!.State.X, (float)_camera.State.Y);
            RawInputFrame Arrow() => new(-1, default) { Keyboard = true, KeyboardCamera = new(1, 0), KeyboardCameraHeld = true, CompleteObservation = true, FrameObservationId = (long)Time.GetTicksMsec() };
            RawInputFrame Idle() => new(-1, default) { CompleteObservation = true, FrameObservationId = (long)Time.GetTicksMsec() };
            // The reducer is armed only by two complete neutral frames after a quarantine, and an earlier stage in the same process leaves it
            // quarantined (it releases the simulated pad or changes focus); a keyboard frame then gives an empty intent and the view does not
            // scroll (ARC-DEV-401). The scroll steps below do not depend on what ran before: arm it first.
            for (var frame = 0; frame < 3; frame++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-DEV-401 smoke: arm the reducer"));
            try
            {
                Require(OpenWindowMode(InterfaceMode.Dialog, () => { }, () => { }) && _interfaceWindows.ScrollsGameView && WorldModal, "the stack-only dialog stands: " + State());
                var before = CameraAt();
                for (var frame = 0; frame < 3; frame++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, Arrow(), [], "ARC-DEV-200 smoke: complete-level frame"));
                Require(CameraAt() != before, $"the arrow key scrolled the view under the dialog ({before} -> {CameraAt()}; {ScrollWhy()})");
                CloseWindowMode(InterfaceMode.Dialog);
                Require(StackText() == "Game", "the stack-only dialog closed: " + State());
                await Press(Key.L);
                Require(LogbookOpen && !_interfaceWindows.ScrollsGameView, "the logbook is open: " + State());
                before = CameraAt();
                for (var frame = 0; frame < 3; frame++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, Arrow(), [], "ARC-DEV-200 smoke: complete-level frame"));
                Require(CameraAt() == before, $"the arrow key scrolls nothing under the logbook ({before} -> {CameraAt()})");
                await Press(Key.L);
                Require(!AnyWindowOpen, "L closed the logbook: " + State());
                steps.Add("arrow scroll runs under the dialog, not under the logbook");
            }
            finally { if (_interfaceWindows.IsOpen(InterfaceMode.Dialog)) CloseWindowMode(InterfaceMode.Dialog); }

            // ARC-UI-099 (SA44, 0x401F50): the pointer on the exact border pixel scrolls the view through the same table as the arrows; the pixel
            // next to the border does not. The pointer position is the one a mouse event reported (set here), no frame holds a key.
            var edgeSize = WorldViewport;
            var east = new Vector2(edgeSize.X - 1, (float)Math.Floor(edgeSize.Y / 2));
            try
            {
                Require(OpenWindowMode(InterfaceMode.Dialog, () => { }, () => { }) && _interfaceWindows.ScrollsGameView && WorldModal, "the stack-only dialog stands for the edge: " + State());
                WorldPointerForSelfTest(new Vector2(edgeSize.X - 2, east.Y));
                var before = CameraAt();
                for (var frame = 0; frame < 3; frame++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-UI-099 smoke: complete-level frame"));
                Require(CameraAt() == before, $"the pixel next to the east border scrolls nothing ({before} -> {CameraAt()})");
                WorldPointerForSelfTest(east);
                for (var frame = 0; frame < 3; frame++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-UI-099 smoke: complete-level frame"));
                var scrolled = CameraAt();
                Require(scrolled.X > before.X && scrolled.Y == before.Y, $"the east border pixel scrolled the view east under the dialog ({before} -> {scrolled}; {ScrollWhy()})");
                // ARC-UI-100 (0x40E0A0, 0x40E940): a step is the original's constant 20 pixels across (level 1), once per 16 ms, 24 and 12 on a diagonal.
                WorldPointerForSelfTest(null);
                WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-UI-100 smoke: pause"));
                WorldPointerForSelfTest(east); before = CameraAt();
                WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-UI-100 smoke: one step"));
                Require(CameraAt() - before == new Vector2(20, 0), $"one frame after a pause is one 20 pixel step east ({before} -> {CameraAt()})");
                before = CameraAt();
                WorldObservation(() => ApplyWorldObservedFrame(.005, true, Idle(), [], "ARC-UI-100 smoke: too soon"));
                Require(CameraAt() == before, $"a frame 5 ms after a step does not step ({before} -> {CameraAt()})");
                WorldObservation(() => ApplyWorldObservedFrame(.02, true, Idle(), [], "ARC-UI-100 smoke: next step"));
                Require(CameraAt() - before == new Vector2(20, 0), $"25 ms after the step it steps again ({before} -> {CameraAt()})");
                WorldPointerForSelfTest(new Vector2(edgeSize.X - 1, edgeSize.Y - 1)); before = CameraAt();
                WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-UI-100 smoke: diagonal"));
                Require(CameraAt() - before == new Vector2(24, 12), $"the south-east corner pixel steps (24, 12) ({before} -> {CameraAt()})");
                scrolled = CameraAt();
                // The arrow keys use the same step and the same clock; with an arrow held and the pointer on a border, the arrow decides.
                WorldPointerForSelfTest(new Vector2(0, east.Y)); before = CameraAt();
                WorldObservation(() => ApplyWorldObservedFrame(.1, true, Arrow(), [], "ARC-UI-100 smoke: arrow over the west edge"));
                Require(CameraAt() - before == new Vector2(20, 0), $"the right arrow steps 20 east although the pointer is on the west border ({before} -> {CameraAt()})");
                before = CameraAt();
                WorldObservation(() => ApplyWorldObservedFrame(.005, true, Arrow(), [], "ARC-UI-100 smoke: arrow too soon"));
                Require(CameraAt() == before, $"an arrow frame 5 ms after a step does not step ({before} -> {CameraAt()})");
                scrolled = CameraAt();
                // ARC-UI-101 (0x40E0A0, 0x40E8B0): the view may not leave the box of ±80·d across and ±40·d up and down around the player (d =
                // Perception / 2 + 3 tiles; 2 here), and may always come back. The hero's own distance is at least 3.
                Require(ScrollLimitDistance() >= 3, $"the hero's scroll limit distance is Perception / 2 + 3 ({ScrollLimitDistance()})");
                ScrollLimitForSelfTest(2);
                try
                {
                    _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
                    WorldPointerForSelfTest(east);
                    for (var frame = 0; frame < 30; frame++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-UI-101 smoke: east to the limit"));
                    var limited = CameraAt(); var anchor = WorldAnchor;
                    Require(limited.X - anchor.X is >= 160 - 20 and < 160, $"east scroll stopped inside the box of 160 ({limited.X - anchor.X})");
                    WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-UI-101 smoke: still blocked"));
                    Require(CameraAt() == limited, $"a blocked step moves nothing ({limited} -> {CameraAt()})");
                    WorldPointerForSelfTest(new Vector2(0, east.Y)); before = CameraAt();
                    WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-UI-101 smoke: back towards the player"));
                    Require(CameraAt() - before == new Vector2(-20, 0), $"a step back towards the player is free ({before} -> {CameraAt()})");
                    WorldPointerForSelfTest(new Vector2(edgeSize.X - 1, 0)); before = CameraAt();
                    WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-UI-101 smoke: up-right inside"));
                    Require(CameraAt().X > before.X && CameraAt().Y < before.Y, $"inside the box the diagonal keeps both parts ({before} -> {CameraAt()})");
                }
                finally { ScrollLimitForSelfTest(null); }
                scrolled = CameraAt();
                WorldPointerForSelfTest(null);
                for (var frame = 0; frame < 3; frame++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-UI-099 smoke: complete-level frame"));
                Require(CameraAt() == scrolled, $"a pointer that left the window scrolls nothing ({scrolled} -> {CameraAt()})");
                CloseWindowMode(InterfaceMode.Dialog);
                await Press(Key.L);
                Require(LogbookOpen && !_interfaceWindows.ScrollsGameView, "the logbook is open for the edge: " + State());
                before = CameraAt(); WorldPointerForSelfTest(east);
                for (var frame = 0; frame < 3; frame++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-UI-099 smoke: complete-level frame"));
                Require(CameraAt() == before, $"the east border pixel scrolls nothing under the logbook ({before} -> {CameraAt()})");
                await Press(Key.L);
                Require(!AnyWindowOpen, "L closed the logbook after the edge: " + State());
                steps.Add("edge scroll runs on the border pixel under the dialog, not under the logbook");
            }
            finally { WorldPointerForSelfTest(null); if (_interfaceWindows.IsOpen(InterfaceMode.Dialog)) CloseWindowMode(InterfaceMode.Dialog); }

            // ARC-INPUT-1122 (0x54EB60, SA44): Home centres the game view on the hero on its release in the game view's mode, and does nothing in the dialog's
            // mode (the dialog scrolls the view but is not one of the modes 0, 1, 2 and 18 whose handler reaches the Home branch).
            try
            {
                await Frames();
                _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom);
                var centred = CameraAt();
                var homeEdge = new Vector2(WorldViewport.X - 1, (float)Math.Floor(WorldViewport.Y / 2));
                void ScrollAway()
                {
                    WorldPointerForSelfTest(homeEdge);
                    for (var frame = 0; frame < 6; frame++) WorldObservation(() => ApplyWorldObservedFrame(.1, true, Idle(), [], "ARC-INPUT-1122 smoke: scroll away"));
                    WorldPointerForSelfTest(null);
                }
                Require(OpenWindowMode(InterfaceMode.Dialog, () => { }, () => { }) && _interfaceWindows.ScrollsGameView && WorldModal, "the stack-only dialog stands for Home: " + State());
                ScrollAway();
                var away = CameraAt();
                Require(away != centred, $"the view scrolled away under the dialog ({centred} -> {away}; {ScrollWhy()})");
                _homeKeyLastTarget = null;
                await Press(Key.Home);
                Require(CameraAt() == away && _homeKeyLastTarget is null, $"Home does nothing in the dialog's mode ({away} -> {CameraAt()}, target {_homeKeyLastTarget})");
                CloseWindowMode(InterfaceMode.Dialog);
                Require(StackText() == "Game" && !WorldModal, "the dialog closed for Home: " + State());
                // The press alone does nothing; the release centres (the original acts on the key's release).
                InputWorld(new InputEventKey { Keycode = Key.Home, PhysicalKeycode = Key.Home, Pressed = true });
                Require(CameraAt() == away, $"the Home press alone does not move the view ({away} -> {CameraAt()})");
                InputWorld(new InputEventKey { Keycode = Key.Home, PhysicalKeycode = Key.Home, Pressed = false });
                await Frames();
                Require(CameraAt() == centred && _homeKeyLastTarget == HomeKeyTarget.Pc, $"Home centred the view on the hero ({away} -> {CameraAt()}, want {centred}, target {_homeKeyLastTarget})");
                // Home with a modifier is the same key (the original tests the scan code only).
                ScrollAway();
                Require(CameraAt() != centred, "the view scrolled away again for the modifier step");
                InputWorld(new InputEventKey { Keycode = Key.Home, PhysicalKeycode = Key.Home, Pressed = true, ShiftPressed = true });
                InputWorld(new InputEventKey { Keycode = Key.Home, PhysicalKeycode = Key.Home, Pressed = false, ShiftPressed = true });
                await Frames();
                Require(CameraAt() == centred, $"Shift+Home centred the view ({CameraAt()}, want {centred})");
                // Already centred and no round: nothing happens, the view stays (a hero the map's edge keeps off the view's centre is never "centred": the key repeats the centring).
                _homeKeyLastTarget = null;
                await Press(Key.Home);
                var onHero = Math.Abs(centred.X - WorldAnchor.X) < .5 && Math.Abs(centred.Y - WorldAnchor.Y) < .5;
                Require(CameraAt() == centred && _homeKeyLastTarget == (onHero ? HomeKeyTarget.Nothing : HomeKeyTarget.Pc), $"Home on a centred view with no round changes nothing (target {_homeKeyLastTarget}, on hero {onHero})");
                steps.Add("Home centres the view on the hero on its release, not in the dialog's mode");
            }
            finally { WorldPointerForSelfTest(null); if (_interfaceWindows.IsOpen(InterfaceMode.Dialog)) CloseWindowMode(InterfaceMode.Dialog); }

            // ARC-DEV-201 (0x54CAF9): a right press on a bar pops the logbook, the sheet and the schematic window; a press over the window does not.
            var simulatedBars = _gameBarForSelfTest; _gameBarForSelfTest = true;
            try
            {
                await Frames(3);
                var size = GetViewport().GetVisibleRect().Size;
                Require(AreaGameBarPanel.TopInset > 0 && AreaGameBarPanel.BottomInset > 0, $"the bars show for the right-press step (insets {AreaGameBarPanel.TopInset}/{AreaGameBarPanel.BottomInset})");
                async Task Right(Vector2 at)
                {
                    InputWorld(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, Position = at });
                    InputWorld(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = false, Position = at });
                    await Frames();
                }
                foreach (var (key, name) in new[] { (Key.L, "logbook"), (Key.C, "sheet"), (Key.T, "schematic") })
                {
                    await Press(key);
                    Require(AnyWindowOpen && WindowPanelsMatchStack, $"{key} opened the {name}: " + State());
                    var open = StackText();
                    await Right(new Vector2(size.X / 2, size.Y / 2));
                    Require(StackText() == open && AnyWindowOpen, $"a right press over the {name} pops nothing: " + State());
                    await Right(new Vector2(size.X / 2, size.Y - AreaGameBarPanel.BottomInset / 2));
                    Require(!AnyWindowOpen && StackText() == "Game" && GameViewModeOpen && WindowPanelsMatchStack, $"a right press on the bottom bar closed the {name}: " + State());
                    await Press(key);
                    await Right(new Vector2(size.X / 2, AreaGameBarPanel.TopInset / 2));
                    Require(!AnyWindowOpen && StackText() == "Game", $"a right press on the top bar closed the {name}: " + State());
                }
                // A Ctrl+press (macOS' Ctrl+left click) is no bar press: it pops nothing.
                await Press(Key.L);
                InputWorld(new InputEventMouseButton { ButtonIndex = MouseButton.Right, Pressed = true, CtrlPressed = true, Position = new Vector2(size.X / 2, size.Y - AreaGameBarPanel.BottomInset / 2) });
                await Frames();
                Require(LogbookOpen && StackText() == "Game>Logbook", "a Ctrl+right press on the bar pops nothing: " + State());
                await Press(Key.L);
                Require(!AnyWindowOpen, "L closed the logbook: " + State());
                // The world map lies between the strips with the bars up (ARC-UI-2306): a right press on the strip pops it, as the original tests the strips' coordinates.
                if (WorldMapActive)
                {
                    await Press(Key.W);
                    Require(WorldMapOpen && StackText() == "Game>WorldMap", "W opened the world map: " + State());
                    var factor = AreaGameBarPanel.ScreenFactor(size);
                    await Right(new Vector2(size.X / 2, size.Y - AreaGameBarLayout.BottomHeight * factor / 2));
                    Require(!WorldMapOpen && StackText() == "Game", "a right press on the bottom strip popped the world map: " + State());
                    steps.Add("right press on the strip pops the world map");
                }
                // The game view's base mode has no window to pop. (Not exercised here: the held item, the menu, another's turn, the reading window.)
                await Right(new Vector2(size.X / 2, size.Y - AreaGameBarPanel.BottomInset / 2));
                Require(StackText() == "Game", "a right press on a bar over the base mode changes nothing: " + State());
                steps.Add("right press on a bar pops logbook, sheet, schematic");
            }
            finally { _gameBarForSelfTest = simulatedBars; }

            // ARC-DEV-306 (SM23 item steps, B31, B32, B41): the inventory window and the bars through real pointer events.
            await RunInventoryItemStepsAsync(steps);
            await RunQuantityStillStepsAsync(steps);
            await RunQuickSaveWindowStepsAsync(steps);
            await RunQuickSaveFullWindowStepsAsync(steps);

            GD.Print("ARC-DEV-111 native-smoke inv-ui PASS " + System.Text.Json.JsonSerializer.Serialize(new { Steps = steps }));
        }
        finally
        {
            if (AnyWindowOpen) CloseOtherInterfaceWindows();
            CancelTargetModes("the smoke ended");
            if (SaveListOpen) EndSaveList();
            if (MainMenuOpen) InventoryKey(Key.Escape);
            _saveLibraryForSelfTest = null; _quickKeys.Reset();
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
        }
    }
}
