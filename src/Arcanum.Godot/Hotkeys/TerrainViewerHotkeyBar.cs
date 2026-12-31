using Arcanum.Data.Combat;
using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-027: the original's hotkey bar on the bottom strip (docs/world/spell-cast-host.md#the-hotkey-bars-art-and-drag-arc-ui-027; ledger
// HK10–HK16). The view draws the session's entries with the game's art; a left click on a slot activates its entry (or drops the item the
// inventory window holds on it), a left click on a recent-action button activates that action, and a right press on a slot or on a spell
// of the spell pane (or a slot of the weapon's pane) starts a drag whose release decides with HotkeyBarRules.Drop: a move between entries,
// a put, an item back to its entry, or another entry dragged off the bar emptied. ARC-UI-032: an item entry shows its inventory art when it fits a slot, else its type
// icon (HK17, HK18); the slot shows the item's name only when neither reads. ARC-UI-3928: while F10 has hidden the bar the slots stand
// in a window of their own (ledger IB19), with the same clicks, drags and hover.
public partial class TerrainViewerApp
{
    private protected AreaHotkeyBarView? _hotkeyBarView;
    private protected AreaHiddenHotkeyWindow? _hiddenHotkeys;
    /// <summary>The slots the pointer can reach now: the hidden bar's window while it shows, else the bar's.</summary>
    private AreaHotkeyBarView? ActiveHotkeyView => _hiddenHotkeys is { Visible: true } window ? window.View : _hotkeyBarView;
    private protected AreaHotkeyBarContent? _hotkeyBarContent;
    private string? _hotkeyBarModule;
    private IReadOnlyDictionary<int, Texture2D[]> _hotkeyBarArt = new Dictionary<int, Texture2D[]>();
    private AreaItemIcons? _hotkeyItemIcons;
    private readonly Dictionary<string, (Texture2D[]? Icon, string Detail, int? TypeIcon)> _hotkeyItemIconCache = new(StringComparer.Ordinal);
    // The session the cache was filled for: kit:n and made:n name other items in another session (a load, a new game).
    private ObjectMark? _hotkeyItemIconSession;
    private protected (HotkeyDragSourceKind Kind, int Entry, HotkeyEntry? Payload)? _hotkeyDrag;
    private (AreaHotkeyBarView View, ObjectMark Session, GameSessionVersion Version, bool Dragging, bool Names)? _hotkeyBarShown;
    private protected int _hotkeyBarClicksForSelfTest;

    /// <summary>Per frame while the bars show: the bar's view on the bottom strip.</summary>
    private void SyncHotkeyBar()
    {
        if (_gameBarPanel is null || _areaSession is not { } session) return;
        if (_hotkeyBarView is null)
        {
            _hotkeyBarView = WireHotkeyView(new AreaHotkeyBarView());
            _gameBarPanel.AddPart(AreaBarStrip.Bottom, _hotkeyBarView);
        }
        SyncHotkeyView(_hotkeyBarView, session);
        _hotkeyBarView.ShowLamp(HotkeyBarRules.LampArt(HotkeyOnHeroHeld, HotkeysTakeInput, session.Rules.Interface.HotkeyLampNeverLit), _gameBarPanel.KitLampSocket);
    }

    /// <summary>ARC-UI-5240: whether a hot key can be used now by its key or by a click on its slot: not under a panel that owns the input (report, note, menu, palette), the world map (ARC-UI-2306) or a text being typed. A dialog leaves the slots
    /// their clicks (ARC-UI-2068), so it does not count.</summary>
    private bool HotkeysTakeInput => HotkeysActive && !PanelOutsideStackOpen && !WorldMapOpen && !WorldUiFocus && !TextFieldHasFocus();

    /// <summary>ARC-UI-3928: per frame while the bars do not show: the hidden bar's window, with the bars' art and fonts, or nothing.
    /// A drag whose window is no longer the one shown ends with no change.</summary>
    private void SyncHiddenHotkeys()
    {
        var shown = _areaSession is { } session && session.QueryHero() is not null && _readyMode == TerrainViewerMode.Area && _interfaceWindows.Bar.Hidden
            && _gameBarPanel is not null && CompactWindowsShown && (!ViewerAutomatedStorage.Automated || _gameBarForSelfTest);
        if (!shown) { HideHiddenHotkeys(); HideHotkeyBar(); return; }
        if (_hiddenHotkeys is null)
        {
            _hiddenHotkeys = new AreaHiddenHotkeyWindow { Visible = false };
            WireHotkeyView(_hiddenHotkeys.View).Covered = point => WindowAboveCovers(this, _hiddenHotkeys.Layer, point);
            AddChild(_hiddenHotkeys);
        }
        if (!_hiddenHotkeys.Visible) HideHotkeyBar();
        _hiddenHotkeys.Visible = true;
        _hiddenHotkeys.View.Background = _gameBarPanel!.ArtFrame(AreaGameBarLayout.BottomArt);
        SyncHotkeyView(_hiddenHotkeys.View, _areaSession!);
    }

    private void HideHiddenHotkeys()
    {
        if (_hiddenHotkeys is not { Visible: true } window) return;
        HideHotkeyBar();
        window.Visible = false;
        // No leave reaches a hidden slot: its description goes with the window.
        HotkeyDescriptionLeft();
    }

    /// <summary>ARC-UI-3928: the shown hidden-bar window takes the pointer over its rectangle.</summary>
    private protected bool HiddenHotkeysCover(Vector2 screen) => _hiddenHotkeys is { Visible: true } window && window.View.WindowRectForSelfTest.HasPoint(screen);

    /// <summary>ARC-UI-3928: a shown control that takes the pointer, on a canvas layer above <paramref name="layer"/>, holds the window
    /// point. Walked only on a release.</summary>
    internal static bool WindowAboveCovers(Node node, int layer, Vector2 point, bool above = false)
    {
        if (node is CanvasLayer canvas) { if (!canvas.Visible) return false; above = canvas.Layer > layer; }
        if (above && node is Control { MouseFilter: Control.MouseFilterEnum.Stop } control && control.IsVisibleInTree()
            && new Rect2(Vector2.Zero, control.Size).HasPoint(control.GetGlobalTransformWithCanvas().AffineInverse() * point)) return true;
        foreach (var child in node.ChildList()) if (WindowAboveCovers(child, layer, point, above)) return true;
        return false;
    }

    private AreaHotkeyBarView WireHotkeyView(AreaHotkeyBarView view)
    {
        view.DuplicateMouseEvent = input => _mousePresses.IsDuplicate(input, AutomatedVisualRun);
        view.SlotClicked += HotkeySlotClicked;
        view.SlotRightPressed += entry => StartHotkeyDrag(HotkeyDragSourceKind.Entry, entry, null);
        view.RecentPressed += _ => PlayBarSound(AreaGameBarLayout.PressSound, "recent action");
        view.RecentReleased += HotkeyRecentReleased;
        view.LightPressed += () => PlayBarSound(AreaGameBarLayout.PressSound, "hotkey light");
        // The light button has no function in 1.0.7.4 (HK14): its release over it only sounds. What lights it is no press (ARC-UI-5240, ShowLamp).
        view.LightReleased += over => { if (over) PlayBarSound(AreaGameBarLayout.ReleaseSound, "hotkey light"); };
        view.DragReleased += (button, point, at) => HotkeyDragReleased(button, point, at, view.Compact);
        view.DragPressed = HotkeyDragPressed;
        view.ItemHeld = () => HotkeysActive && HotkeyItemHeld && !ReportModalOpen;
        view.CursorReleased = _cursorItem.GameCursorReleased;
        view.ItemReleased += point => HotkeyItemReleased(point, view.Compact);
        view.SlotEntered += HotkeySlotEntered;
        view.RecentEntered += HotkeyRecentEntered;
        view.SlotLeft += _ => HotkeyDescriptionLeft();
        view.RecentLeft += _ => HotkeyDescriptionLeft();
        return view;
    }

    // The art is read once a module, and the look redrawn when the view, the session or the drag changed.
    private void SyncHotkeyView(AreaHotkeyBarView view, GameSessionOwner session)
    {
        view.CountFont = TextFonts()?.Title;
        view.StandInFont = TextFonts()?.Text;
        ReadHotkeyArt();
        var shown = (view, ObjectMark.Of(session), session.Version, _hotkeyDrag is not null, InventoryActive);
        if (_hotkeyBarShown == shown) return;
        _hotkeyBarShown = shown;
        view.Bind(HotkeyBarLook(session));
    }

    // The bar's and its panes' art and the item icons, read once a module; the opening shop's quantity pane needs them before the bars show.
    private void ReadHotkeyArt()
    {
        var module = _arguments?.ModulePath;
        if (_hotkeyBarContent is null || module != _hotkeyBarModule)
        {
            _hotkeyBarModule = module;
            _hotkeyBarContent = SelfTestBootstrap || module is null ? AreaHotkeyBarContent.Empty("self-test: no game folder") : AreaHotkeyBarContent.Load(module);
            GD.Print($"ARC-UI-027 hotkey bar art {_hotkeyBarContent.Detail}");
            _hotkeyBarArt = _hotkeyBarContent.Art.Values.Where(load => load.Status == AreaInterfaceArtStatus.Ready).ToDictionary(load => load.Number,
                load => load.Frames.Select(HotkeyTexture).ToArray());
            _hotkeyItemIcons?.Dispose();
            _hotkeyItemIcons = null;
            _hotkeyItemIconCache.Clear();
            if (!SelfTestBootstrap && module is not null)
            {
                _hotkeyItemIcons = ItemPictures.Open(module, out var detail);
                GD.Print($"ARC-UI-032 hotkey item icons {detail}");
            }
            _hotkeyBarShown = null;
            // ARC-UI-053: the spell pane draws the same art.
            _spellBarShown = null;
        }
    }

    /// <summary>The bars were hidden: a drag going on ends with no change (no release can reach them).</summary>
    private protected void HideHotkeyBar()
    {
        if (_hotkeyDrag is null) return;
        _hotkeyDrag = null; _hotkeyBarView?.SetDrag(false, null); _hiddenHotkeys?.View.SetDrag(false, null); _hotkeyBarShown = null;
    }

    private AreaHotkeyBarLook HotkeyBarLook(GameSessionOwner session)
    {
        var bar = session.QueryHotkeys();
        Dictionary<string, string>? names = null;
        string? Name(string item)
        {
            names ??= InventoryActive ? InventoryView(null).Pc.ToDictionary(line => line.Entity, line => line.Text, StringComparer.Ordinal) : [];
            return names.GetValueOrDefault(item) ?? item;
        }
        var slots = Enumerable.Range(0, HotkeyBarRules.Entries).Select(i =>
        {
            var entry = bar.Entries[i];
            var hidden = _hotkeyDrag is { Kind: HotkeyDragSourceKind.Entry } drag && drag.Entry == i;
            var count = session.QueryHotkeyCount(i) is { } n ? HotkeyBarRules.CountText(n) : null;
            return new AreaHotkeySlotLook(First(HotkeyIcon(entry)), entry is { Kind: HotkeyKind.Item, Item: { } item } ? Name(item) : null, count, hidden,
                entry is { Kind: HotkeyKind.Item, Item: { } held } ? HotkeyItemIcon(held).TypeIcon : null);
        }).ToArray();
        return new(First(Art(HotkeyBarRules.SlotArt)), slots, [.. bar.Recent.Select(HotkeyIcon)], First(Art(HotkeyBarRules.LightArt)), First(Art(HotkeyBarRules.LitLightArt)));
    }

    private protected Texture2D[]? Art(int number) => _hotkeyBarArt.GetValueOrDefault(number);

    // ARC-UI-089: interface frames with an HD key draw their HD redraw when the HD profile is on (InterfaceHd).
    private static Texture2D HotkeyTexture(AreaInterfaceFrame frame) => InterfaceHd.Texture(frame);

    // ARC-UI-144: the frame for a canvas that AreaArtTextDraw.Prepare gave the premultiplied-alpha material (the menus, the dialog box, the
    // pre-made browser): a straight-alpha HD texture there adds the colour of its transparent texels to the background (a square behind a round button).
    private static Texture2D PremultipliedTexture(AreaInterfaceFrame frame) => InterfaceHd.Texture(frame, premultipliedAlpha: true);

    private static Texture2D? First(Texture2D[]? frames) => frames is { Length: > 0 } ? frames[0] : null;

    // An entry's icon (HK12): a spell's (also an item's spell), a skill-bar button's, an item's (ARC-UI-032).
    private protected Texture2D[]? HotkeyIcon(HotkeyEntry entry) => entry.Kind switch
    {
        HotkeyKind.Spell or HotkeyKind.ItemSpell => HotkeyBarRules.SpellIcon(entry.Index) is { } spell ? Art(spell) : null,
        HotkeyKind.Skill => Art(HotkeyBarRules.SkillIcon(entry.Index)),
        HotkeyKind.Item when entry.Item is { } item => HotkeyItemIcon(item).Icon,
        _ => null,
    };

    /// <summary>ARC-UI-032: an item entry's icon (its inventory art up to 32 × 32, else its type icon, HK17, HK18), read once per item and
    /// redrawn when the session identifies it; null when the item's fields or art do not read.</summary>
    private protected (Texture2D[]? Icon, string Detail, int? TypeIcon) HotkeyItemIcon(string item)
    {
        if (_areaSession is not { } session || _hotkeyItemIcons is not { } icons || HeroItemKind(session, item) is not { } kind)
            return (null, "no item icons", null);
        if (!ReferenceEquals(_hotkeyItemIconSession, ObjectMark.Of(session))) { _hotkeyItemIconCache.Clear(); _hotkeyItemIconSession = ObjectMark.Of(session); }
        var identified = session.QueryItemIdentified(item);
        // ARC-WORLD-5810: the item's own row, wherever its map is; an icon made while the row was not read yet is not kept for the time after.
        var found = _inventoryHost?.KnownRow(item);
        var ringWithKeys = session.QueryRingKeys(item).Count > 0;
        var key = item + (ringWithKeys ? "|keys" : "") + (identified ? "|identified" : "") + (found is null ? "|no-row" : "");
        if (_hotkeyItemIconCache.TryGetValue(key, out var known)) return known;
        var row = found is null ? null : CombatFieldReader.Read(found).Fields;
        var icon = icons.Icon(kind, row, identified, session.QueryItemWeight(item), ringWithKeys);
        (Texture2D[]? Icon, string Detail, int? TypeIcon) shown = icon.Status switch
        {
            AreaItemIconStatus.InventoryArt => ([ItemPictures.Texture(icon.Art!)], icon.Detail, null),
            AreaItemIconStatus.TypeIcon => (Art(icon.TypeIcon!.Value), icon.Detail, icon.TypeIcon),
            _ => (null, icon.Detail, null),
        };
        GD.Print($"ARC-UI-032 hotkey item-icon item={item} {icon.Status} {icon.Detail}");
        _hotkeyItemIconCache[key] = shown;
        return shown;
    }

    // The kind of an item the hero holds: a kit item, an item taken from a map or a made item.
    private protected static SessionItemKind? HeroItemKind(GameSessionOwner session, string item) =>
        item == SessionHeroGrid.GoldEntity ? SessionHeroGrid.GoldKind :
        session.QueryHeroKit().FirstOrDefault(held => held.Entity == item) is { Entity: not null } kit ? kit.Kind
        : session.QueryPcInventory().FirstOrDefault(held => held.Entity == item) is { Entity: not null } taken ? taken.Kind
        : session.QueryMadeItems().FirstOrDefault(held => held.Entity == item) is { Entity: not null } made ? made.Kind : null;

    /// <summary>ARC-UI-5392: a slot's item is dragged now: the cursor art's top-left is then on the pointer (CU7), not its own hot point.</summary>
    private bool HotkeyItemDragged => _hotkeyDrag is not null && _hotkeyDragsItem;
    private bool _hotkeyDragsItem;

    /// <summary>ARC-UI-5488 (HK15): a spell's, a skill's or an item spell's icon is on the pointer now and stands in for the cursor art. The icon is over everything the game draws
    /// (<see cref="AreaPointerLayer"/>); the cursor stays when the icon is not drawn and over a panel outside the stack, so the pointer is never lost.</summary>
    private bool HotkeyIconDragged => _hotkeyDrag is not null && !_hotkeyDragsItem && !PanelOutsideStackOpen && ActiveHotkeyView is { PictureShown: true };

    private bool HotkeyItemHeld => _inventoryPanel?.Held is not null && InventoryOpen;

    /// <summary>A right press on a slot or a pane's button: the drag starts when nothing is dragged or held and the source holds something
    /// (0x57E5D0); the dragged entry's icon hides in its slot and its picture (<see cref="HotkeyBarRules.DragPicture"/>) follows the pointer.</summary>
    private protected void StartHotkeyDrag(HotkeyDragSourceKind kind, int entry, HotkeyEntry? payload)
    {
        // Only a shown bar can take the release that ends the drag; on another participant's turn the filter takes no right press (GB12).
        if (!HotkeysActive || AnotherHasTheTurn || _areaSession is not { } session || ActiveHotkeyView is not { } view || !view.IsVisibleInTree()) return;
        var empty = kind == HotkeyDragSourceKind.Entry && session.QueryHotkeys().Entries[entry].IsEmpty;
        if (!HotkeyBarRules.StartsDrag(_hotkeyDrag is not null, HotkeyItemHeld || _gameCursorItem is not null, kind, empty)) return;
        _hotkeyDrag = (kind, entry, payload);
        var shown = kind == HotkeyDragSourceKind.Entry ? session.QueryHotkeys().Entries[entry] : payload!;
        _hotkeyDragsItem = shown.Kind == HotkeyKind.Item;
        var (picture, hot) = HotkeyBarRules.DragPicture(shown, First(HotkeyIcon(shown)), InventoryItemArt, texture => (texture.GetWidth(), texture.GetHeight()));
        view.SetDrag(true, picture, new Vector2(hot.X, hot.Y));
        GD.Print($"ARC-UI-027 hotkey-drag start {kind} entry={entry} {shown.Describe()}");
    }

    private void HotkeyDragReleased(MouseButton button, Vector2I point, Vector2 at, bool compact = false)
    {
        // ARC-DEV-051: a release over the bug report's shade drops nothing (the bar view sees the mouse before the app).
        if (_hotkeyDrag is not { } drag || _areaSession is not { } session || ReportModalOpen) return;
        var target = HotkeyBarRules.EntryAt(point.X, point.Y, compact);
        var drop = HotkeyBarRules.Drop(drag.Kind, drag.Entry, target, button == MouseButton.Left, _hotkeyDragsItem);
        // The open inventory window takes a release of a held item with either button first (0x573850) and sounds it itself.
        if (_hotkeyDragsItem && target is null && InventoryOpen && session.QueryHotkeys().Entries[drag.Entry].Item is { } released && _inventoryPanel!.TakeRelease(released, at)) { HideHotkeyBar(); return; }
        if (drop.Kind == HotkeyDropKind.Continue) return;
        _hotkeyDrag = null;
        _hotkeyBarView?.SetDrag(false, null);
        _hiddenHotkeys?.View.SetDrag(false, null);
        var dragged = drag.Kind == HotkeyDragSourceKind.Entry ? session.QueryHotkeys().Entries[drag.Entry] : drag.Payload!;
        // The world gets the same release (0x54DE50): its own action first, then the item goes back to its entry (0x57F260).
        if (drop.Kind == HotkeyDropKind.PutBack && (OnGameView(at) || BarTakesPointer(at))) WorldObservation(() => WorldRightRelease(at));
        GameSessionMutationResult? result = drop.Kind switch
        {
            HotkeyDropKind.Move => session.MoveHotkey(session.Version, drop.Source, drop.Target),
            HotkeyDropKind.Put => session.AssignHotkey(session.Version, drop.Target, drag.Payload!),
            HotkeyDropKind.Clear => session.ClearHotkey(session.Version, drop.Source),
            _ => null,
        };
        _sound.PlayReleasedItemSounds(HotkeyBarRules.DropSoundItem(drop, dragged));
        _hotkeyNotice = $"hotkey drop {drop.Kind}{(target is { } over ? " on " + KeyName(over) : " off the bar")}{(result is { } done ? $": {done.Disposition} {done.Failure}" : "")}";
        GD.Print($"ARC-UI-027 hotkey-drop {drop.Kind} source={drop.Source} target={drop.Target} disposition={result?.Disposition.ToString() ?? "-"} failure={result?.Failure.ToString() ?? "-"}");
        _hotkeyBarShown = null;
        RefreshAreaStatus();
    }

    /// <summary>A left press in the game view while an item entry is dragged throws the item (0x54DE50, 0x54ED30), which leaves its entry; true when the press was the game view's.</summary>
    private bool HotkeyDragPressed(InputEventMouseButton press)
    {
        if (_hotkeyDrag is not { } drag || !_hotkeyDragsItem || !OnGameView(press.Position) || _areaSession is not { } session
            || session.QueryHotkeys().Entries[drag.Entry].Item is not { } item) return false;
        if (!_cursorItem.ThrowDragged(item, () => WorldRouteClick(press.Position, press.CtrlPressed, press.AltPressed, press.ShiftPressed))) return true;
        TakeRightRelease();
        HideHotkeyBar();
        if (GameCursorThrowPending) session.ClearHotkey(session.Version, drag.Entry);
        return true;
    }

    // The point is the game view's own: no bar, window or other control takes a button there (the bar's view sees the mouse before them).
    private protected bool OnGameView(Vector2 at) => WorldClickInputOpen && GetViewport().GetVisibleRect().HasPoint(at) && !OutsideGameViewWindow(at) && !WindowAboveCovers(this, int.MinValue, at);

    private protected void ShowSameKindOnBar() => PostMessage(AreaMessageEntry.Text(AreaMessageKind.Hover,
        (_gameBarContent?.Texts ?? AreaGameBarTexts.Project("no game bar")).Text(AreaGameBarTexts.SameKindOnBarMessage)), "same kind on the bar");

    /// <summary>ARC-DEV-306 (B31): the inventory window's item was released over the bar: on a slot it goes on that entry (the original's bar
    /// takes the release of a held item, 0x57DC60); anywhere else the window's own release decides.</summary>
    private void HotkeyItemReleased(Vector2I point, bool compact)
    {
        if (HotkeyBarRules.EntryAt(point.X, point.Y, compact) is not { } entry) return;
        DropHeldItemOnEntry(entry);
    }

    /// <summary>A left click on a slot (0x57DC60): the held item goes on the entry, otherwise the entry activates.</summary>
    private void HotkeySlotClicked(int entry)
    {
        // ARC-UI-2068 (DB2): the slot is not blocked under the dialog (0x57DC60 runs before the hook); the activation ends the dialog where the original pops it.
        if (WorldMapOpen) return; // ARC-UI-2306: the bars stay up under the world map window, which owns input
        if (!HotkeysActive || _areaSession is not { } session) return;
        _hotkeyBarClicksForSelfTest++;
        switch (HotkeyBarRules.ClickEntry(_hotkeyDrag is not null, HotkeyItemHeld, session.QueryHotkeys().Entries[entry].IsEmpty))
        {
            case HotkeyClickKind.DropHeld: DropHeldItemOnEntry(entry); break;
            case HotkeyClickKind.Activate: ActivateHotkey(session.QueryHotkeys().Entries[entry], KeyName(entry)); break;
            default: _hotkeyNotice = $"hotkey {KeyName(entry)}: {(_hotkeyDrag is not null ? "a drag goes on" : "empty")}"; RefreshAreaStatus(); break;
        }
    }

    /// <summary>A recent-action button came up: over it, its action activates (0x57DC60 → 0x54FCF0), whatever is dragged or held (the original
    /// tests neither there); an empty one does nothing.</summary>
    private void HotkeyRecentReleased(int index, bool over)
    {
        if (!over) return;
        PlayBarSound(AreaGameBarLayout.ReleaseSound, "recent action");
        if (WorldMapOpen) return; // ARC-UI-2306
        if (!HotkeysActive || _areaSession is not { } session) return;
        _hotkeyBarClicksForSelfTest++;
        PressRecentAction(session, index);
    }

    /// <summary>One of the two recent actions, by its button or by the pad.</summary>
    /// <returns>What came of it; null for an empty one.</returns>
    private string? PressRecentAction(GameSessionOwner session, int index)
    {
        var action = session.QueryHotkeys().Recent[index];
        if (action.IsEmpty) { _hotkeyNotice = $"recent action {index + 1}: empty"; RefreshAreaStatus(); return null; }
        return ActivateHotkey(action, index == 0 ? "A" : "recent 2");
    }

    /// <summary>The spell pane's spell or the weapon pane's slot under a right press.</summary>
    private void HotkeyPaneDrag(int spell) => StartHotkeyDrag(HotkeyDragSourceKind.Spell, -1, HotkeyEntry.ForSpell(spell));

    private void HotkeyWeaponPaneDrag(int slot)
    {
        if (_itemPaneItem is not { } item || SpellCasterNow() is not { } caster || caster.Item(item) is not { } spells || slot < 0 || slot >= spells.Spells.Count) return;
        StartHotkeyDrag(HotkeyDragSourceKind.ItemSpell, -1, HotkeyEntry.ForItemSpell(item, spells.Spells[slot]));
    }
}
