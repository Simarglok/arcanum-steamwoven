using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-018: the original's in-game interface bars over an AREA session (docs/rendering/terrain-viewer.md#interface-bars-arc-ui-018;
// checked in the 1.0.7.4 executable, ledger GB1–GB7). The bar buttons open the viewer's windows as their keys do; a button whose
// window another bar window covers switches to it (the original's interface mode change leaves the old mode first). The bars are
// over the windows they open, which lay themselves out in the part the bars leave free; they hide under the windows they cannot
// reach or that do not fit (conversation (not under Original: ARC-UI-2024), barter, reading, save list, palette, menu, world map). Automated runs draw no bars unless
// their smoke asks, so world presses at fixed screen points are not taken by them. ARC-UI-023: the bottom strip's message window draws
// the message log (ledger ML1–ML8), and the bar's hover names are hover entries of that log. ARC-MAGIC-026: the top strip's maintain bar
// (TerrainViewerMaintainBar.cs).
public partial class TerrainViewerApp
{
    private protected AreaGameBarPanel? _gameBarPanel;
    private protected AreaGameBar _gameBar = new();
    private protected AreaGameBarContent? _gameBarContent;
    private string? _gameBarModule;
    private protected string? _gameBarNotice;
    private protected bool _gameBarForSelfTest;
    private protected readonly List<(int Id, bool Started)> _gameBarSoundsForSelfTest = [];
    // ARC-UI-023: whether a pane (spells, the weapon's spells, skills) held the message window at the last frame.
    private bool _messagePaneShown;
    // ARC-UI-1113: the bar mode the pane held at the last frame (1 spells, 2 skills, 8 the weapon's spells; 0 none): a change gives the window a clean text area.
    private int _messagePaneMode;
    // ARC-UI-1111: the clock window's refresh chain (GB10) follows the area session; the date order is the system's (GB11).
    private protected AreaGameClock _gameClock = new();
    private GameSessionOwner? _gameClockSession;
    private readonly AreaClockDateOrder _clockDateOrder = AreaClockText.OrderOf(System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern);
    internal AreaClockDateOrder? ClockDateOrderForSelfTest { get; set; }
    internal string? ClockLineForSelfTest { get; private set; }

    /// <summary>ARC-UI-1120: the interface is on (the original's toggle 0x64C67C clear, 0x5578C0): the bars play with a session, whatever window is open over
    /// them. ARC-UI-3623: off while F10 has hidden the bar. The dialog start's description is made only then (0x567460); the viewer asks the same of the barter window's still pointer (PROJECT).</summary>
    private protected bool InterfaceBarsOn => _areaSession is not null && _readyMode == TerrainViewerMode.Area && !_interfaceWindows.Bar.Hidden
        && (!ViewerAutomatedStorage.Automated || _gameBarForSelfTest);

    // ARC-UI-2576: in the Steamwoven layout the barter, identify and repair and reading windows keep the bars (every menu window of the middle band has its family's backdrop between them, SWI-BDR-1; the original hides the
    // bars for these three); the screens with their own strips (the main menu, the save list) and the palette still hide them.
    private protected bool GameBarActive => InterfaceBarsOn
        && !MainMenuOpen && !SaveListOpen && !PaletteOpen && (AreaGameBarPanel.SteamwovenOn || !BarterOpen && !ItemServiceOpen && !ReadingOpen);

    /// <summary>Per frame: shows the bars while an area session plays (reading their art once a run) and follows the spell pane.</summary>
    private protected void SyncGameBar()
    {
        // ARC-MAGIC-026: a drop of the maintain bar's open count ends the closed slots' spells whether the bars show or not.
        SyncMaintainClosing();
        // ARC-UI-1364: the buttons' lights follow the session whether the bars show or not (the original's art words live on).
        SyncBarLights();
        // ARC-UI-1111: the clock's chain runs under the session whether the bars show or not (the original's interface stays made).
        SyncGameClock();
        // ARC-UI-3741: a spell pane left open when F10 hid the bar is not drawn (the original draws it into the hidden strip).
        if (_spellPane is not null) _spellPane.Concealed = _interfaceWindows.Bar.Hidden;
        if (!GameBarActive)
        {
            if (_gameBarPanel is { Visible: true } hidden)
            {
                // No leave or release reaches hidden bars: the pointer state starts afresh when they show again.
                hidden.Visible = false; _gameBar.Reset(); _messageLog.ClearHover(); hidden.Render(); hidden.ShowHoverPortrait(null); ResetHoverWindow(keepObject: MessagePopupBarHidden); _hud?.SetTopInset(0);
            }
            // ARC-UI-3928: over a bar F10 hid the slots stay in their own window; else a drag going on ends with the bar.
            SyncHiddenHotkeys();
            HideSpellBar();
            HideWeaponBar();
            HideSkillBar();
            HideQuantityPane();
            HideOrderLine();
            HideMapNoteEntry();
            return;
        }
        if (_gameBarPanel is null)
        {
            _gameBarPanel = new AreaGameBarPanel(); AddChild(_gameBarPanel);
            _gameBarPanel.Effect += GameBarEffect;
            _gameBarPanel.PointerMoved += GameBarPointerMoved;
        }
        var module = _arguments?.ModulePath;
        if (_gameBarContent is null || module != _gameBarModule)
        {
            _gameBarModule = module;
            _gameBarContent = SelfTestBootstrap || module is null ? AreaGameBarContent.Empty("self-test: no game folder") : AreaGameBarContent.Load(module);
            GD.Print($"ARC-UI-018 bars art ready={_gameBarContent.ArtReady} texts fromGame={_gameBarContent.Texts.FromGame} {_gameBarContent.Detail}");
            // ARC-UI-4072 (OH24): the active rules say whether a written text with a word too wide to break stays undrawn.
            _messageLog.WideWordBlanks = () => _areaSession?.Rules.Interface.WideWordBlanksWrittenText == true;
            _gameBarPanel.Bind(GameBarTextures(_gameBarContent), _gameBar, _messageLog);
            // The window's sky pieces have the widths the art says (the original reads them from arts 207 and 208 at the interface init).
            _gameClock = new(ClockArtWidth(_gameBarContent, AreaClockLayout.StripArt, AreaClockLayout.StripWidth), ClockArtWidth(_gameBarContent, AreaClockLayout.FirstMoonArt, AreaClockLayout.MoonWidth));
            _gameClockSession = null; SyncGameClock();
        }
        // ARC-DEV-156: the message window's texts in the original's font art (read once a module, null without a game folder).
        _gameBarPanel.MessageLog.SetFonts(TextFonts());
        // The M key shows and hides the same pane the Spells button does; showing it is the original's spells mode (Skills goes up).
        var spells = _spellPane?.Shown == true;
        if (spells != _gameBar.IsOn(AreaBarButton.Spells) || (spells && _gameBar.IsOn(AreaBarButton.Skills)))
        {
            _gameBar.SetOn(AreaBarButton.Spells, spells);
            if (spells) _gameBar.SetOn(AreaBarButton.Skills, false);
            _gameBarPanel.Render();
        }
        // ARC-UI-023: a pane taking the message window (its button down) or giving it back (ML8); ARC-UI-2304: bar mode 8 holds it too.
        // The diagnostic pane's weapon mode (no strip art) holds the window only while the spell pane is open, as before.
        var pane = spells || _gameBar.IsOn(AreaBarButton.Skills) || (_itemPaneItem is not null && WeaponPaneInStrip);
        var paneMode = pane ? MessagePaneMode : 0;
        if (pane && _messagePaneShown && paneMode != _messagePaneMode) ClearMessagePaneName();
        _messagePaneMode = paneMode;
        if (pane != _messagePaneShown)
        {
            _messagePaneShown = pane;
            if (pane) _messageLog.EnterPane(); else _messageLog.EnterMessages();
            _gameBarPanel.MessageLog.Render();
        }
        // ARC-UI-3912: bars that come back drop the popup's object window (the pointer may now be on the bar) and describe the hovered
        // object again.
        if (!_gameBarPanel.Visible) { LeaveHoverWindow(); ResetHoverWindow(); }
        _gameBarPanel.Visible = true;
        // ARC-UI-2452, ARC-UI-2576: the Steamwoven layout lays the menu layer (the dim of the world beside the column) and the kit background of the family of the window on top of the interface mode stack over the middle band while a menu window is open
        // (SteamwovenBackdrops; the dialog and sleep views keep the world in view, so they have none; nothing otherwise).
        var menuOpen = AreaGameBarPanel.SteamwovenOn && AnyWindowOpen;
        // ARC-UI-2461: the covered windows also name their kit background (where the kit has none the window draws its own pack or Legacy art).
        // The kit smoke shows a window's kit background with no window over it (the window's own art would hide it): its override stands in for the open window.
        if (_smokeKitBackdrop is { } smoke) _gameBarPanel.SetMenuBackdrop(smoke.Family, smoke.Window);
        else _gameBarPanel.SetMenuBackdrop(menuOpen ? SteamwovenBackdrops.FamilyOf(_interfaceWindows.Stack.Modes) : null,
            menuOpen ? SteamwovenKitComposer.WindowOf(_interfaceWindows.Stack.Modes, _barterPanel?.KitState) : null);
        // ARC-UI-3033: the barter window's frame draws no background art of its own while the kit's background of its window shows under it (the kit smoke's own override has no barter frame).
        _barterPanel?.SetKitBackdrop(menuOpen && _smokeKitBackdrop is null ? _gameBarPanel.KitWindowBackdrop : null);
        _gameBarPanel.SetClock(_gameClock.Face);
        // ARC-UI-1365 (GB13): the experience strip follows the hero's progress toward the next level (null without a hero or experience data).
        _gameBarPanel.SetExperience(_areaSession?.QueryHeroExperience()?.Progress);
        _hud?.SetTopInset(AreaGameBarPanel.TopInset);
        HideHiddenHotkeys();
        SyncHotkeyBar();
        SyncMaintainBar();
        SyncSpellBar();
        SyncWeaponBar();
        SyncBarCounters();
        SyncSkillBar();
        SyncQuantityPane();
        SyncOrderLine();
        SyncMapNoteEntry();
    }

    private static int ClockArtWidth(AreaGameBarContent content, int art, int fallback) =>
        content.Art.TryGetValue(art, out var load) && load.Status == AreaInterfaceArtStatus.Ready && load.Frames.Count > 0 ? load.Frames[0].Width : fallback;

    /// <summary>ARC-UI-1111 (GB10): refreshes the clock window when the session's game time reaches the next Clock event. A new session
    /// (a new game or a load) starts the chain with a refresh, as the original's interface made again does.</summary>
    private void SyncGameClock()
    {
        if (_areaSession is not { } session) { _gameClockSession = null; _gameClock.Reset(); return; }
        if (!ReferenceEquals(session, _gameClockSession)) { _gameClockSession = session; _gameClock.Reset(); }
        _gameClock.Tick(session.QueryClockSnapshot().GameTimestampMs);
    }

    /// <summary>ARC-UI-1111 (GB11): the click on the clock writes its time and date as a hover entry of the message log: "Time: hh:mm:ss",
    /// three spaces, "Date: d/m/y" in the system's date order. The original runs this whatever the bar mode; the bars' own hiding
    /// under the other windows and the dialog's hook (ARC-UI-2024) are the only guards here.</summary>
    private protected void ClockButton()
    {
        // ARC-UI-2024 (DB2): the dialog's hook consumes the clock press too (the bars stay under the dialog).
        if (ConversationOpen) return;
        if (_areaSession is not { } session || _gameBarContent is not { } content) return;
        var snapshot = session.QueryClockSnapshot();
        var line = AreaClockText.Line(content.Texts.Text(AreaClockLayout.TimeMessage), content.Texts.Text(AreaClockLayout.DateMessage),
            snapshot.GameTimestampMs, snapshot.ProfileBinding.StartYear, ClockDateOrderForSelfTest ?? _clockDateOrder);
        ClockLineForSelfTest = line;
        PostMessage(AreaMessageEntry.Text(AreaMessageKind.Hover, line), "clock");
    }

    // ARC-UI-089: frames with an HD key draw their HD redraw while the HD profile is on (InterfaceHd).
    private static IReadOnlyDictionary<int, Texture2D[]> GameBarTextures(AreaGameBarContent content) =>
        content.Art.Values.Where(load => load.Status == AreaInterfaceArtStatus.Ready).ToDictionary(load => load.Number,
            load => load.Frames.Select(InterfaceHd.Texture).ToArray());

    private void PlayBarSound(int id, string what)
    {
        var started = PlayInterfaceSound(id, what);
        if (_gameBarForSelfTest) _gameBarSoundsForSelfTest.Add((id, started));
    }

    private void GameBarEffect(AreaBarEffect effect)
    {
        foreach (var id in effect.Sounds) PlayBarSound(id, "bar button");
        if (effect.HoverChanged) GameBarHover();
        if (effect.Act is { } button) RunBarButton(button, effect);
        if (effect.Sounds.Count > 0 || effect.Act is not null) RefreshAreaStatus();
    }

    private void RunBarButton(AreaBarButton button, AreaBarEffect effect)
    {
        GD.Print($"ARC-UI-018 bar button {button}");
        _gameBarNotice = null;
        switch (button)
        {
            case AreaBarButton.Character: BarWindow("character sheet", InterfaceMode.Character, SheetActive, SheetOpen, OpenSheet, EndSheet); break;
            case AreaBarButton.Logbook: BarWindow("logbook", InterfaceMode.Logbook, LogbookActive, LogbookOpen, OpenLogbook, CloseLogbookByPlayer); break;
            case AreaBarButton.Inventory: BarWindow("inventory", InterfaceMode.Inventory, InventoryActive, InventoryOpen, () => OpenInventory(), EndInventory); break;
            case AreaBarButton.Schematics: BarWindow("schematics", InterfaceMode.Schematic, SchematicsActive, SchematicsOpen, () => OpenSchematics(), CloseSchematicsByPlayer); break;
            case AreaBarButton.Map: BarWindow("world map", InterfaceMode.WorldMap, WorldMapActive, WorldMapOpen, OpenWorldMap, CloseWorldMapByPlayer); break;
            case AreaBarButton.Combat:
                if (!CombatModeActive) _gameBarNotice = "combat: not available here";
                else if (WorldModal) _gameBarNotice = "combat: ignored while a window is open";
                else ToggleCombatMode();
                break;
            case AreaBarButton.Spells:
                // A refused Spells press gives the pair back as it was.
                if (!BarSpells() && effect.LetGo is { } other) _gameBar.SetOn(other, true);
                break;
            case AreaBarButton.Skills:
                // ARC-UI-2024 (DB2): consumed without effect while the dialog's hook is set; the pair is given back as it was.
                if (ConversationOpen || WorldMapOpen)
                {
                    _gameBarNotice = "skills: ignored while another window owns input";
                    _gameBar.SetOn(AreaBarButton.Skills, !_gameBar.IsOn(AreaBarButton.Skills));
                    if (effect.LetGo is { } letGo) _gameBar.SetOn(letGo, true);
                    break;
                }
                // The original's skills mode shows the skill buttons in the message window (ARC-UI-1113, TerrainViewerSkillBar.cs); the
                // pair's other toggle, Spells, went up with this one coming down.
                if (_gameBar.IsOn(AreaBarButton.Skills)) TakeWindowFromSpells();
                if (_gameBar.IsOn(AreaBarButton.Skills) && !SkillPaneInStrip) _gameBarNotice = "skills: the pane's art did not read";
                break;
            case AreaBarButton.FatePoints:
                // ARC-UI-1112: the button and the key F call one function (0x56FBF0); only the dialog's modal hook and the panels outside the stack keep the press from acting.
                if (!FateActive) _gameBarNotice = "fate points: not available here";
                else if (!FateOpen && (WorldModal || ConversationOpen || BarterOpen || ItemServiceOpen || ReadingOpen || WorldMapOpen)) _gameBarNotice = "fate points: ignored while another window owns input";
                else ToggleFate("button");
                break;
            case AreaBarButton.Clock: ClockButton(); break;
            case AreaBarButton.Sleep:
                // ARC-WORLD-1160: the bar button runs the same opener as the key S (its own decision answers a dead or unconscious hero).
                if (!SleepActive) _gameBarNotice = "sleep: not available here";
                else if (SleepOpen) OpenSleep(); // the same decision as the key: a dead hero gets nothing, even the close
                else if (PaletteOpen || ConversationOpen || SaveListOpen || MainMenuOpen || WorldMapOpen) _gameBarNotice = "sleep: ignored while another window owns input";
                else OpenSleep();
                break;
        }
        _gameBarPanel?.Render();
    }

    /// <summary>A window button: closes its window when open; otherwise closes the other window that is open and opens its own (the
    /// original's opener pops and pushes, SA40; ARC-DEV-111). Only the dialog (its modal hook swallows the buttons) and the panels outside
    /// the stack (palette, save list, menu) keep the press from acting.</summary>
    private void BarWindow(string name, InterfaceMode mode, bool active, bool open, Action openWindow, Action close)
    {
        if (!active) { _gameBarNotice = $"{name}: not available here"; return; }
        if (open) { close(); return; }
        if (PaletteOpen || ConversationOpen || SaveListOpen || MainMenuOpen) { _gameBarNotice = $"{name}: ignored while another window owns input"; return; }
        if (WindowRefusedForHero(mode)) { _gameBarNotice = $"{name}: not available for the hero as it is"; return; }
        CloseOtherInterfaceWindows();
        openWindow();
    }

    /// <summary>ARC-DEV-111 (SA40): the window that is open leaves through its own End routine (its sounds, its session closes), so a
    /// window opened in its place replaces it. The dialog is not closed here: it refuses every opener.</summary>
    private protected void CloseOtherInterfaceWindows()
    {
        if (SheetOpen) EndSheet();
        if (LogbookOpen) CloseLogbookByPlayer();
        if (InventoryOpen) EndInventory();
        if (SchematicsOpen) CloseSchematicsByPlayer();
        if (WorldMapOpen) CloseWorldMapByPlayer();
        if (BarterOpen) CloseBarterByPlayer();
        if (ItemServiceOpen) EndItemService();
        if (ReadingOpen) CloseReadingByPlayer();
        if (SleepOpen) EndSleep();
        // ARC-UI-1112: the original's interface close paths close the Fate Point window with the others (0x541710, 0x541D40, 0x542200).
        if (FateOpen) CloseFate();
    }

    /// <summary>The Spells toggle changed: on shows the spell pane, off hides it. False when an on press is refused.</summary>
    private protected bool BarSpells()
    {
        var on = _gameBar.IsOn(AreaBarButton.Spells);
        // ARC-UI-2304: the spells mode's end leaves no weapon pane behind (the diagnostic pane opens it only inside the spell pane).
        if (!on) { _spellPane?.HidePane(); _spellNotice = null; _itemPaneItem = null; _weaponPaneCache = null; return true; }
        if (!SpellMapActive || _areaSession?.QueryHero() is null) _gameBarNotice = "spells: needs a hero on a map";
        else if (WorldModal) _gameBarNotice = "spells: ignored while a window is open";
        else { ShowSpellPane(); return true; }
        _gameBar.SetOn(AreaBarButton.Spells, false);
        return false;
    }

    /// <summary>ARC-UI-023: the bar's hover name is a hover entry of the message log (GB5, ML2): written when the pointer enters a
    /// button and again on each move while it is there, shown only in the message mode and when no entry was stored in the last 3 s;
    /// leaving the button takes it away.</summary>
    private void GameBarHover()
    {
        if (_gameBar.HoverMessage is { } message && _gameBarContent is { } content)
            PostMessage(AreaMessageEntry.Text(AreaMessageKind.Hover, content.Texts.Text(message)), "hover");
        else { _messageLog.ClearHover(); _gameBarPanel?.MessageLog.Render(); }
    }

    private void GameBarPointerMoved(Vector2 screen)
    {
        if (_gameBar.HoverMessage is not null) GameBarHover();
        // A move over the bottom strip gives the window back to the pane whose button is still down (0x54B70B); a move above it
        // gives the spells or skills pane's window to the log (0x54B7C0), not the weapon's spells.
        var down = _gameBar.IsOn(AreaBarButton.Spells) || _gameBar.IsOn(AreaBarButton.Skills);
        if (_messageLog.PointerMoved((int)MathF.Floor(screen.X), (int)MathF.Floor(screen.Y), down, weaponPane: _itemPaneItem is not null))
            _gameBarPanel?.MessageLog.Render();
    }

    private string GameBarStatus() => _gameBarPanel is not { Visible: true } ? "" : " | interface bars" + (_gameBarNotice is null ? "" : ": " + _gameBarNotice) + MaintainBarStatus();
}
