using Arcanum.Input;
using Arcanum.Input.Godot;
using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-109 (MIG16 S2, TM13, GR35; docs/architecture/interface-modes.md): the viewer owns one interface mode stack, as the original
// does (one stack, one change function). The windows that are modes on it (conversation 3, barter 4, world map 5, logbook 7, inventory
// 8, character sheet 9, loot 10 and steal 11 (the inventory window on a body, a container or a pocket), schematic 14, reading 15) open
// and close through it: the stack's enter step shows the panel and its leave step hides it, and "is this window open" is a question to
// the stack. The cursor (SA41) and the window part of WorldModal read it. The panels outside the stack (the palette, the main menu, the
// save list, the bug report, the hero-death cover) keep their own flags; the input gating and Esc are ARC-DEV-111 (S4), below.
// ARC-DEV-110 (MIG16 S3): the target modes (spell 1, skill 2 = the armed pick pocket, item use 16 = armed lockpicks) and the overlays
// (quantity picker 13, follower order 18) are on the same stack. The viewer's state for each (the targeting spell, the armed lockpicks,
// the pick-pocket flag, the question, the pending order) is set after the stack took the mode and is cleared by the mode's leave step
// only, so "is a target open" is one question to the stack and a window that replaces a target closes its cursor with the pop.
public partial class TerrainViewerApp : IFateWindowPort
{
    private protected readonly AreaInterfaceWindows _interfaceWindows;
    /// <summary>The eye candy; its old names are in TerrainViewerEyeCandyPort.cs.</summary>
    private protected readonly ViewerEyeCandy _eyeCandy;
    /// <summary>The standing and walking bodies; their old names are in TerrainViewerBodiesPort.cs.</summary>
    private protected readonly ViewerBodies _bodies;
    /// <summary>The sound; its old names are in TerrainViewerSoundPort.cs.</summary>
    private protected readonly ViewerSound _sound;
    /// <summary>The fall and the lying body; their old names are in TerrainViewerFallenBodiesPort.cs.</summary>
    private protected readonly ViewerFallenBodies _fallen;
    /// <summary>The item on the game cursor and the hero's throw; their old names are in TerrainViewerHeldThrowPort.cs.</summary>
    private protected readonly ViewerCursorItem _cursorItem;
    private protected readonly ViewerHeroThrow _heroThrow;
    /// <summary>The cursor's art and the ring round the hovered object; their old names are in TerrainViewerCursorPort.cs.</summary>
    private protected readonly ViewerCursor _cursor;
    private readonly ViewerHoverRing _hoverRing;
    /// <summary>The shadows under the critters.</summary>
    private protected readonly ViewerObjectShadows _shadows;
    /// <summary>The wisps' glow in the relit look; its old names are in TerrainViewerWispGlowPort.cs.</summary>
    private readonly ViewerWispGlow _wispGlow;
    /// <summary>The bar's counters; their old names are in TerrainViewerBarCountersPort.cs.</summary>
    private readonly ViewerBarCounters _barCounters;
    private readonly ViewerHeroItems _heroItems;
    /// <summary>The bar of the maintained spells; its old names are in TerrainViewerMaintainBarPort.cs.</summary>
    private readonly ViewerMaintainBar _maintainBar;
    /// <summary>Who picks a lock or disarms a trap, the hero or a follower.</summary>
    private protected readonly ViewerFollowerSkills _followerSkills;
    /// <summary>The press on an object by its key.</summary>
    private protected readonly AreaObjectPress _objectPress;
    /// <summary>The pad and its layers; its old names are in TerrainViewerPadPort.cs.</summary>
    private protected readonly ViewerPad _pad;

    /// <summary>The windows in the common shape (<see cref="IViewerWindow"/>), in their written order. The others are still closed by name.</summary>
    private readonly ViewerWindows _windows;
    private protected readonly FateWindow _fate;

    public TerrainViewerApp()
    {
        _interfaceWindows = new() { PutHeldItemBack = () => PutBackGameCursorItem("the interface mode changed") };
        // The classes cut out of the client, in their order (docs/architecture/code-structure.md): each is given only the scene, its port and classes that stand above it.
        _eyeCandy = new(_scene, this);
        _bodies = new(_scene, this);
        _sound = new(_scene, this, _eyeCandy);
        _fallen = new(_scene, this);
        _cursorItem = new(_scene, this, _sound);
        _heroThrow = new(_scene, this, _sound, _cursorItem);
        _cursor = new(_scene, this, _cursorItem);
        _hoverRing = new(_scene, this);
        _shadows = new(_scene, this, this);
        _wispGlow = new(_scene, this, _bodies);
        _barCounters = new(_scene, this);
        _heroItems = new(_scene, this);
        _maintainBar = new(_scene, this);
        _followerSkills = new(_scene, this);
        _objectPress = new(this);
        _pad = new(_scene, this, new(_scene, this, new(_scene, this)), new(_scene, this, _cursorItem, _heroThrow), new(_scene, this), new(this));
        _fate = new(_scene, this);
        _windows = new(_fate);
    }

    bool IFateWindowPort.SelfTest => SelfTestBootstrap;
    bool IFateWindowPort.HeroDead => HeroDownState().Dead;
    bool IFateWindowPort.WorldTakesKeys => _worldFocused && !WorldModal && !WorldUiFocus;
    bool IFateWindowPort.SaveListOpen => SaveListOpen;
    bool IFateWindowPort.QuitAsking => QuitAsking;
    bool IFateWindowPort.HeroDeathCovering => HeroDeathCovering;
    bool IFateWindowPort.OptionsOpen => _mainMenu is { Window: AreaMenuWindow.Options };
    ObjectMark? IFateWindowPort.CarriedGame => ObjectMark.Of(_mapHandoff?.Adopted);
    bool IFateWindowPort.OtherWindowOpen => AnyWindowOpen || MainMenuOpen || ConversationOpen || BarterOpen || ItemServiceOpen || ReadingOpen || WorldMapOpen;
    void IFateWindowPort.AddLayer(CanvasLayer layer) => AddChild(layer);
    void IFateWindowPort.PlayBarSound(int id, string what) => PlayBarSound(id, what);
    void IFateWindowPort.ShowBarNotice(string text) => _gameBarNotice = text;
    void IFateWindowPort.RefreshStatus() => RefreshAreaStatus();

    // The names under which the smoke and the self-test know the Fate window.
    private protected bool FateOpen => _fate.IsOpen;
    private protected AreaFateView? _fateView => _fate.View;
    private protected AreaFateContent? _fateContent => _fate.Content;
    private protected List<(int Kind, bool Arm, GameSessionDisposition Disposition, GameSessionFailure Failure)> _fateLog => _fate.Log;
    private protected bool _fateOnTop { get => _fate.OnTop; set => _fate.OnTop = value; }
    private protected AreaFateContent? AdoptFateContent() => _fate.AdoptContent();
    private protected void ToggleFate(string source) => _fate.Toggle(source);
    private protected void ApplyFateStacking() => _fate.ApplyStacking();

    /// <summary>True when the window mode is on the stack.</summary>
    private protected bool WindowOpen(InterfaceMode mode) => _interfaceWindows.IsOpen(mode);

    /// <summary>True when any window mode is on the stack: the window part of <see cref="WorldModal"/>.</summary>
    private protected bool AnyWindowOpen => _interfaceWindows.AnyOpen;

    /// <summary>
    /// The first test of an opener: false when the window is on the stack (the opener's old guard, silent) or when another window mode is
    /// (logged: every viewer opener closes the other window first or waits, and a window-to-window move by the stack is slice S4's), so
    /// an opener refuses before it changes anything.
    /// </summary>
    private protected bool WindowCanOpen(InterfaceMode mode)
    {
        if (WindowOpen(mode)) return false;
        if (!AnyWindowOpen) return true;
        GD.Print($"ARC-DEV-109 {mode} not opened: another window is open (stack {StackText()})");
        return false;
    }

    /// <summary>Opens the window through the stack: the enter step runs <paramref name="show"/> (the panel's Open) and the leave step
    /// that closes the window runs <paramref name="hide"/> (its CloseView). False (and logged) when the stack did not take it.</summary>
    private protected bool OpenWindowMode(InterfaceMode mode, Action show, Action hide)
    {
        // ARC-DEV-110: a window replaces the top mode (SA40), so an open target mode leaves first. The viewer closes each cursor with its
        // reason here, ahead of the stack's own replace, which would pop it silently.
        CancelTargetModes("a window opened");
        var (dead, unconscious) = HeroDownState();
        // ARC-DEV-367: the call, the panel's own open included.
        using var span = PerfProbe.Enabled ? PerfProbe.Span("window.open." + mode) : default;
        var opened = _interfaceWindows.Open(mode, show, hide, dead, unconscious);
        if (opened != AreaWindowOpen.Opened)
        {
            GD.Print($"ARC-DEV-109 {mode} not opened: {opened} (stack {StackText()})");
            RecordEvidence(EvidenceCommand.OpenWindow, EvidenceOutcome.Refused);
            return false;
        }
        GD.Print($"ARC-DEV-109 interface mode {mode} opened (stack {StackText()})");
        RecordEvidence(EvidenceCommand.OpenWindow);
        return true;
    }

    /// <summary>ARC-UI-1125: a panel outside the stack that owns the input (the palette, the save list, the main menu, the death cover, a movie, the bug
    /// report). The window openers of the original know none of them (they are no modes), so a programmatic open waits for these as it always did; it
    /// does not wait for a window.</summary>
    private bool ProgrammaticOpenBlocked => PaletteOpen || SaveListOpen || MainMenuOpen || HeroDeathCovering || MovieCovering || ReportModalOpen || WorldMapTravelling;

    /// <summary>ARC-UI-1125: a journey runs on the open world map. Closing the map would land the hero and start a map transfer (the player's cancel), so
    /// a programmatic open waits for the journey as it did.</summary>
    private bool WorldMapTravelling => WorldMapOpen && _worldMap is { Travelling: true };

    /// <summary>
    /// ARC-UI-1125 (MIG16 tail; the window openers 0x56BC00, 0x56D130 and 0x567460 with 0x553320, read in the executable, SA40): an opener pops the
    /// stack and pushes its own mode whoever calls it, so a script's reading or schematic window, the dialog a script, the hero's talk goal or an
    /// NPC's heartbeat asks for opens at once over an open window and the window leaves through its leave case, as it does for the player's key.
    /// The viewer ran the window's End routine (its sounds, its session close) and then opens the new one. Returns true when the way is clear: no
    /// window is open or the open ones left. False (and logged) when the opener refuses for the hero's state (SA52: the opener returns before it pops,
    /// so the window stays), when a dialog is open and the opener is the dialog's own (the dialog opener refuses at once while the PC's mode is 3,
    /// 0x567460) or when a window would not leave. ARC-UI-1467: a dialog that is open is the top mode like any other, so a reading or schematic
    /// opener pops it: its leave case (0x5678D0) ends the dialog (state cleared, hook and text freed, nothing resumed, no script run) and the window
    /// opens in its place; <see cref="EndConversation()"/> is that leave.
    /// </summary>
    private bool ClearWindowsForProgrammaticOpen(InterfaceMode mode, string who)
    {
        var decision = AreaInterfaceRules.ProgrammaticOpen(AnyWindowOpen, false, ConversationOpen, mode, WindowRefusedForHero(mode));
        if (decision == AreaProgrammaticOpen.Clear) return true;
        if (decision == AreaProgrammaticOpen.DialogStays) return false;
        if (decision == AreaProgrammaticOpen.RefusedForHero)
        {
            GD.Print($"ARC-UI-1125 {who} refused for the hero; the open window stays (stack {StackText()})");
            return false;
        }
        GD.Print($"ARC-UI-1125 {who} replaces the open window (stack {StackText()})");
        // ARC-UI-1467: the dialog is popped with the rest, without resuming its script (the original's leave case runs none).
        if (ConversationOpen) EndConversation();
        CloseOtherInterfaceWindows();
        return !AnyWindowOpen;
    }

    /// <summary>
    /// ARC-SCRIPT-3603 (ledger IV59-IV61): what the original's change of place does to the interface for the hero it moves. The preparation of the local PC (0x4D3D60, either path) puts the item held on a window's or the game's cursor back
    /// (0x575770); on the same map every window stays. On another map every window leaves, in the original's order: the inventory family with the quantity question over it (0x4D3E20 → 0x573590), then the dialog (0x568830), then the rest,
    /// which the original pops after the new map opened (0x57CE10); the screen is black through the load, so the viewer closes them here as well. The world map's journey is dropped, not landed: the teleport places the hero.
    /// The viewer's own panels outside the stack are not up when this runs; the Esc menu, the options screen and a save or load list may be, and stay (ARC-SCRIPT-3630).
    /// </summary>
    private void LeaveInterfaceForHeroTeleport(bool sameMap)
    {
        if (AreaHeroTeleportInterface.PutsHeldItemBack)
        {
            PutBackGameCursorItem("the hero was teleported");
            _inventoryPanel?.PutBackHeld(); _barterPanel?.PutBackHeld(); _servicePanel?.PutBackHeld();
        }
        var had = StackText();
        foreach (var surface in AreaHeroTeleportInterface.ClosingOrder(sameMap)) CloseForHeroTeleport(surface);
        if (had != StackText()) GD.Print($"ARC-SCRIPT-3603 the change of map closed the interface (stack {had} -> {StackText()})");
    }

    /// <summary>ARC-DEV-4447: one step of <see cref="AreaHeroTeleportInterface.ClosingOrder"/>, with the viewer's own closer of the surface (each only when it is open; the target modes are always cancelled).</summary>
    private void CloseForHeroTeleport(HeroTeleportSurface surface)
    {
        switch (surface)
        {
            case HeroTeleportSurface.Inventory: if (InventoryOpen) EndInventory(); break;
            case HeroTeleportSurface.Barter: if (BarterOpen) EndBarter(); break;
            case HeroTeleportSurface.ItemService: if (ItemServiceOpen) EndItemService(); break;
            case HeroTeleportSurface.Dialog: if (ConversationOpen) EndConversation(); break;
            case HeroTeleportSurface.TargetMode: CancelTargetModes("the map changed"); break;
            case HeroTeleportSurface.WorldMap: if (WorldMapOpen) EndWorldMap(); break;
            case HeroTeleportSurface.Sheet: if (SheetOpen) EndSheet(); break;
            case HeroTeleportSurface.Logbook: if (LogbookOpen) CloseLogbookByPlayer(); break;
            case HeroTeleportSurface.Schematics: if (SchematicsOpen) CloseSchematicsByPlayer(); break;
            case HeroTeleportSurface.Reading: if (ReadingOpen) CloseReadingByPlayer(); break;
            case HeroTeleportSurface.Sleep: if (SleepOpen) EndSleep(); break;
        }
    }

    /// <summary>Closes the window through the stack: the leave step runs the hide given at the open.</summary>
    private protected void CloseWindowMode(InterfaceMode mode)
    {
        if (!_interfaceWindows.Close(mode)) GD.Print($"ARC-DEV-109 {mode} not closed (stack {StackText()})");
        else
        {
            GD.Print($"ARC-DEV-109 interface mode {mode} closed (stack {StackText()})");
            RecordEvidence(EvidenceCommand.CloseWindow);
        }
    }

    /// <summary>ARC-DEV-110: the armed pick pocket is the skill target mode (2) on the stack: the stack is the flag.</summary>
    private protected bool PickPocketArmed => TargetModeOpen(InterfaceMode.SkillTarget) && !_disarmArmed;

    /// <summary>ARC-DEV-110: true when the target or overlay mode is on the stack.</summary>
    private protected bool TargetModeOpen(InterfaceMode mode) => _interfaceWindows.IsOpen(mode);

    /// <summary>ARC-DEV-110: leaves every open target mode and the follower order (each with its own notice and log); nothing when none is
    /// open. A window opens over the base, as the original's openers pop the top first.</summary>
    private protected void CancelTargetModes(string why)
    {
        CancelSpellTargeting(why);
        CancelArmedLockpicks(why);
        // Only the armed skill: a walk to a victim already under way (its press left the mode) keeps going, as before.
        if (PickPocketArmed) CancelPickPocket(why);
        CancelDisarm(why);
        CancelPendingOrder(why);
    }

    /// <summary>Takes the open target cursor off, whichever it is, and nothing else: a walk, a cast or a theft already under way goes on. Nothing when none is open.</summary>
    private void CloseTargetCursor(string why)
    {
        CancelSpellTargeting(why);
        CancelArmedLockpicks(why);
        ClosePickPocketCursor(why);
        CancelDisarm(why);
        CancelPendingOrder(why);
    }

    private protected bool TargetCursorOpen => _spellTargeting is not null || ItemTargetOpen || PickPocketArmed || DisarmArmed || _pendingOrder is not null;

    /// <summary>R6906-1, R6906-2, R6910-1: the right release closes the target cursor of a spell (0x57BFF0), a skill (0x57A1A0), an item or armed lockpicks (0x571C80) or a follower's order (0x56B280) and does
    /// nothing else. While another participant has the turn the game view drops the release and the cursor stays. True when it closed one.</summary>
    private bool RightReleaseClosesTarget()
    {
        if (AnotherHasTheTurn || !TargetCursorOpen) return false;
        CloseTargetCursor("right click");
        RefreshAreaStatus();
        return true;
    }

    /// <summary>ARC-DEV-110: opens a target mode (1, 2 or 16) through the stack, which replaces the top (a target already open is left
    /// first and its leave step clears its state). <paramref name="onLeave"/> clears the viewer's state for the mode and runs from the leave
    /// step. False (and logged) when a window is open or the stack did not take it; nothing changed then.</summary>
    private protected bool OpenTargetMode(InterfaceMode mode, Action<InterfaceModeStep>? onLeave = null, bool overInventory = false)
    {
        var opened = _interfaceWindows.OpenTarget(mode, overInventory, onLeave);
        // A target that is already open stays open (the palette's Pick pocket pressed twice, lockpicks chosen again).
        if (opened == AreaTargetOpen.AlreadyOpen) return true;
        if (opened != AreaTargetOpen.Opened)
        {
            GD.Print($"ARC-DEV-110 {mode} not opened: {opened} (stack {StackText()})");
            RecordEvidence(EvidenceCommand.Target, EvidenceOutcome.Refused);
            return false;
        }
        GD.Print($"ARC-DEV-110 interface mode {mode} opened (stack {StackText()})");
        RecordEvidence(EvidenceCommand.Target);
        return true;
    }

    /// <summary>ARC-DEV-110: opens an overlay mode (13 or 18) through the stack, pushed over the top. As <see cref="OpenTargetMode"/>.</summary>
    private protected bool OpenOverlayMode(InterfaceMode mode, Action<InterfaceModeStep>? onLeave = null)
    {
        var opened = _interfaceWindows.OpenOverlay(mode, onLeave);
        if (opened == AreaTargetOpen.AlreadyOpen) return true;
        if (opened != AreaTargetOpen.Opened)
        {
            GD.Print($"ARC-DEV-110 {mode} not opened: {opened} (stack {StackText()})");
            RecordEvidence(EvidenceCommand.Target, EvidenceOutcome.Refused);
            return false;
        }
        GD.Print($"ARC-DEV-110 interface mode {mode} opened (stack {StackText()})");
        RecordEvidence(EvidenceCommand.Target);
        return true;
    }

    /// <summary>ARC-DEV-110: closes a target or overlay mode through the stack; its leave step clears the viewer's state. A spell or skill
    /// target takes the mode below it with it (SA38).</summary>
    private void CloseTargetMode(InterfaceMode mode)
    {
        if (!_interfaceWindows.Close(mode)) GD.Print($"ARC-DEV-110 {mode} not closed (stack {StackText()})");
        else GD.Print($"ARC-DEV-110 interface mode {mode} closed (stack {StackText()})");
    }

    /// <summary>ARC-DEV-111 (SA44): a round runs and the participant whose turn it is is not the local hero. The original's game view does
    /// nothing then, in every mode.</summary>
    private bool AnotherHasTheTurn => HeroCombat.AnotherHasTheTurn;

    /// <summary>ARC-DEV-111: the panels outside the stack (the palette, the save list, the main menu, the hero-death cover, the bug report);
    /// each owns the input while it is open.</summary>
    private protected bool PanelOutsideStackOpen => AreaInterfaceRules.PanelOutsideStack(PaletteOpen, SaveListOpen, MainMenuOpen, HeroDeathCovering, MovieCovering, ReportModalOpen);

    /// <summary>ARC-DEV-200 (SA44): the stack's mode scrolls the isometric game view (0, 1, 2, 3, 16 and 18; the world map's scroll moves
    /// the map) and no panel outside the stack owns the input. The main menu runs its own loop in the original, which never scrolls.</summary>
    private protected bool WorldScrollsGameView => !PanelOutsideStackOpen && !WorldUiFocus && _interfaceWindows.ScrollsGameView;

    /// <summary>ARC-DEV-111 (SA44): the mode part of the game view's guard: no panel outside the stack is open and the stack's mode lets the
    /// game view act (0, 1, 2, 3, 16 and 18). Another participant's turn is the click route's own
    /// test, which keeps its notice.</summary>
    private protected bool GameViewModeOpen => !PanelOutsideStackOpen && _interfaceWindows.GameViewActs(anotherHasTheTurn: false);

    /// <summary>ARC-DEV-111 (SA52): true when the opener of this window refuses for the hero's state; the original's opener refuses before it
    /// pops, so the open window stays.</summary>
    private bool WindowRefusedForHero(InterfaceMode mode) { var (dead, unconscious) = HeroDownState(); return InterfaceModes.OpenerRefuses(mode, dead, unconscious); }

    /// <summary>ARC-DEV-111 (SA52): the hero's state the window openers refuse for.</summary>
    private protected (bool Dead, bool Unconscious) HeroDownState() => _areaSession?.QueryHeroLife()?.Status is { } life ? (life.IsDead, life.IsUnconscious) : (false, false);

    /// <summary>ARC-MAGIC-1128: a spell's or an item's target mode stands over the player's own inventory window or, ARC-MAGIC-1336, a loot window (the spell's target area has the inventory bit,
    /// IA4, SU3): the window is the cursor's picking surface, so it does not drop the target.</summary>
    private bool TargetOverInventory => AreaInterfaceRules.TargetOverInventory(_interfaceWindows, _itemAiming is not null);

    /// <summary>ARC-DEV-111 (SA51, 0x541180): what drops an open target mode. A window that opens pops it (SA40) and so do the palette, the
    /// death cover and the bug report; the in-play menu does not (it is no mode: it changes nothing on the stack, and Continue returns to the
    /// same cursor).</summary>
    private bool TargetsDroppedByModal => AreaInterfaceRules.DropsTargets(PaletteOpen, AnyWindowOpen, TargetOverInventory, HeroDeathCovering, MovieCovering, ReportModalOpen);

    /// <summary>
    /// ARC-DEV-111 (MIG16 S4; SA45, SA40, SA44; main loop 0x401560 and bar handler 0x54C8E0, read in the executable): with a window open,
    /// Escape, the other windows' keys and the number row are global keys that the window itself does not handle. Escape opens the menu
    /// (<see cref="RouteGameMenuKey"/>: the inventory family closes under it, the other windows and the targets stay). C, I, L, T and W
    /// toggle their own window (the window's own handler) or replace the window that is open (its opener pops and pushes; the dialog's
    /// modal hook refuses every one of them). The number row picks a hotkey slot in every mode but the dialog; an item held over the
    /// inventory is dropped on the entry first. True when the key was taken.
    /// </summary>
    private protected bool HandleGlobalKeyOverInterface(InputEventKey key)
    {
        if (!AnyWindowOpen || PanelOutsideStackOpen) return false;
        var routed = key.Keycode != Key.None ? key.Keycode : key.PhysicalKeycode;
        var world = GodotInputAdapter.ToWorldKey(routed);
        var decision = new WorldKeyDecision(world, key.Pressed, key.Echo, WorldKeyRole.OriginalReserved, false, false, null);
        var over = routed switch
        {
            Key.Escape => AreaOverKey.Escape,
            Key.F7 => AreaOverKey.QuickSave,
            >= Key.Key0 and <= Key.Key9 => AreaOverKey.Digit,
            Key.S => AreaOverKey.Sleep,
            Key.C => AreaOverKey.Character,
            Key.I => AreaOverKey.Inventory,
            Key.L => AreaOverKey.Logbook,
            Key.T => AreaOverKey.Schematics,
            Key.W => AreaOverKey.WorldMap,
            _ => AreaOverKey.Other,
        };
        var (own, active, open) = over switch
        {
            AreaOverKey.Character => (SheetOpen, SheetActive, (Action)OpenSheet),
            AreaOverKey.Inventory => (InventoryOpen, InventoryActive, (Action)(() => OpenInventory())),
            AreaOverKey.Logbook => (LogbookOpen, LogbookActive, (Action)OpenLogbook),
            AreaOverKey.Schematics => (SchematicsOpen, SchematicsActive, (Action)(() => OpenSchematics())),
            AreaOverKey.WorldMap => (WorldMapOpen, WorldMapActive, (Action)OpenWorldMap),
            _ => (false, false, (Action?)null),
        };
        var modifiers = KeyModifiers(key);
        var facts = new AreaOverKeyFacts(true, false, _interfaceWindows.Stack.Current, ConversationOpen, key.Pressed, key.Echo,
            OptionsKey: routed == Key.O || key.PhysicalKeycode == Key.O, Silenced: OriginalWorldKeyboard.CharacterKeySilenced(world, modifiers),
            Asking: _inventoryPanel?.Asking == true, QuickSaveCloses: _interfaceWindows.QuickSaveCloses, SleepOpen: SleepOpen, SleepActive: SleepActive,
            WindowOwn: own, WindowActive: active, WindowRefusedForHero: AreaInterfaceRules.WindowOf(over) is { } window && WindowRefusedForHero(window),
            Focused: _worldFocused && !WorldUiFocus);
        var step = AreaInterfaceRules.OverKey(over, facts);
        if (step == AreaOverKeyStep.Options)
        {
            if (RouteOptionsKey(key, decision)) return true;
            step = AreaInterfaceRules.OverKey(over, facts with { OptionsTried = true });
        }
        switch (step)
        {
            case AreaOverKeyStep.Menu: RouteGameMenuKey(decision); return true;
            case AreaOverKeyStep.QuickSave: RouteQuickSaveOverWindow(decision); return true;
            case AreaOverKeyStep.Hotkey: return !DropHeldOnHotkey(key) && RouteHotkeyKey(decision, modifiers);
            case AreaOverKeyStep.Swallow: return true;
            case AreaOverKeyStep.Sleep: OpenSleep(); return true;
            case AreaOverKeyStep.RefusedForHero:
                GD.Print($"ARC-DEV-111 window key {routed} refused for the hero; the open window stays (stack {StackText()})");
                return true;
            case AreaOverKeyStep.ReplaceWindow:
                GD.Print($"ARC-DEV-111 window key {routed} replaces the open window (stack {StackText()})");
                CloseOtherInterfaceWindows();
                open!();
                return true;
            default: return false;
        }
    }

    /// <summary>
    /// ARC-DEV-201 (MIG16; bar handler 0x54C8E0, press subtype 2 at 0x54CAF9, per-mode table 0x54DA40, read in the executable): a right
    /// press outside the game view's window (on the top or bottom bar strip) pops the world map, logbook, character sheet, schematic or
    /// reading window by one mode; a press over the window itself pops nothing, no window has a right-press handler of its own, and the
    /// press is ignored (a macOS Ctrl+click arrives as a right press with Ctrl held and is the original's Ctrl+left click, ARC-WORLD-020) while the dialog is up, in a round when another than the hero has the turn, with the menu up and with an inventory
    /// item held on the cursor. The window leaves through its own End routine, with no sound of its own. The hotkey bar's own press handling
    /// still runs (the event is not taken). True when a window was closed.
    /// </summary>
    private bool HandleRightPressOverWindow(Vector2 position, bool ctrl)
    {
        if (!AreaInterfaceRules.RightPressPops(_interfaceWindows.Stack.Current, PanelOutsideStackOpen, ConversationOpen, AnotherHasTheTurn,
            _gameCursorItem is not null, _worldFocused && !WorldUiFocus, ctrl, OutsideGameViewWindow(position))) return false;
        GD.Print($"ARC-DEV-201 right press on the bar pops mode {(int)_interfaceWindows.Stack.Current} (stack {StackText()})");
        CloseOtherInterfaceWindows();
        return true;
    }

    /// <summary>ARC-DEV-201: <see cref="AreaInterfaceRules.OutsideGameView"/> on the screen as the viewer draws it (<see cref="AreaOverWorldScreen"/>). The original tests the
    /// coordinates, not whether the bars are drawn, so the strips count while the world map and the reading window hide the bars.</summary>
    private bool OutsideGameViewWindow(Vector2 position)
    {
        var size = GetViewport().GetVisibleRect().Size;
        var (origin, scale) = AreaOverWorldScreen.Frame(size);
        var (top, bottom) = AreaOverWorldScreen.Edges(size);
        return AreaInterfaceRules.OutsideGameView(position.X, position.Y - top, bottom - top, scale, origin.X);
    }

    private protected string StackText() => string.Join(">", _interfaceWindows.Stack.Modes);
}
