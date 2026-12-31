using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Data.Area;
using Arcanum.Data.Messages;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-UI-005: in crash-site-area the pointer names the object under it and the cursor shows what a left click would
// do there. One pick serves the tooltip, the talk click and the cave-use click: the frontmost drawn body with an opaque
// pixel under the pointer, skipping OF_CLICK_THROUGH bodies (the source's target pick 0x43D9F0). The action mirrors WorldRouteClick's
// guards and order (talk, use, ground) without running any of them. Everything is recomputed only when the pointer,
// the raster transform, the map, the actor cell or the guard state changes, so an idle frame costs one comparison.
// The original's main-mode cursor does not change per target; the action cursor is project policy, shown as system cursor shapes
// only while the original's cursor art (ARC-UI-056) is not read.
public partial class TerrainViewerApp
{
    private protected Task<AreaNamesLoad>? _hoverNamesTask;
    private string? _hoverNamesModule;
    private protected AreaNamesLoad? _hoverNames;
    private protected AreaHoverIndex? _hoverIndex;
    private AreaLoadResult? _hoverIndexArea;
    private AreaRouteSource? _hoverRoutes;
    private ObjectMark? _hoverRoutesSession;
    private CanvasLayer? _hoverLayer;
    private protected PanelContainer? _hoverPanel;
    // ARC-DEV-156 (B27): the tooltip's text in the original's font art (text font 229) while the fonts read; the label otherwise.
    private AreaArtTextBlock? _hoverArt;
    // ARC-UI-020: the hovered critter's health and fatigue bars under its name.
    private protected AreaHoverLifeBars? _hoverBars;
    private protected object? _hoverStamp;
    void IViewerPadChoicePort.HoverAnew() => _hoverStamp = null;
    private protected AreaHoverAction _hoverAction;
    private protected AreaObjectKey? _hoverKey;
    private protected string? _hoverText;
    private protected Godot.Input.CursorShape _hoverCursor = Godot.Input.CursorShape.Arrow;
    private protected bool _pointerInWindow = true;
    private protected Vector2? _hoverPointerForSelfTest;
    private protected bool _hoverOverGuiForSelfTest;

    /// <summary>Starts loading the description tables for this module once; a reload or the cave reuses them.</summary>
    private void BindAreaHover(TerrainViewerArguments arguments)
    {
        if (_hoverNamesModule != arguments.ModulePath)
        {
            _hoverNamesModule = arguments.ModulePath; _hoverNames = null;
            var module = arguments.ModulePath;
            _hoverNamesTask = Task.Run(() => AreaHover.LoadNames(module));
        }
        _hoverIndex = null; _hoverIndexArea = null; _hoverStamp = null;
        if (_hoverLayer is not null) return;
        _hoverLayer = new CanvasLayer { Name = "AreaHover", Layer = 3 };
        _hoverPanel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _hoverPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(14 / 255f, 16 / 255f, 22 / 255f, .9f),
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 4, ContentMarginBottom = 4,
        });
        _hoverArt = new AreaArtTextBlock { Name = "HoverArtText", FitContent = true, Visible = false };
        var lines = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        _hoverBars = new AreaHoverLifeBars();
        lines.AddChild(_hoverArt); lines.AddChild(_hoverBars);
        _hoverPanel.AddChild(lines); _hoverLayer.AddChild(_hoverPanel); AddChild(_hoverLayer);
    }

    /// <summary>Hides the tooltip and gives the default cursor back; the loaded names stay for the next publication.</summary>
    private void UnbindAreaHover()
    {
        _hoverIndex = null; _hoverIndexArea = null; _hoverRoutes = null; _hoverRoutesSession = null; _portraitHoverKey = null; _portraitAllows = null; _maintainMark.Clear();
        _hoverOverWorld = false;
        ShowAreaHover(null, AreaHoverAction.None, null, refreshStatus: false);
        _hoverStamp = null;
    }

    private protected void AdoptHoverNames()
    {
        if (_hoverNames is not null || _hoverNamesTask is not { IsCompleted: true } task) return;
        _hoverNames = task.IsCompletedSuccessfully ? task.Result
            : new(AreaNamesStatus.StackFailed, null, "load threw " + (task.Exception?.GetBaseException().GetType().Name ?? "cancelled"));
        _hoverNamesTask = null; _hoverIndex = null;
        GD.Print($"ARC-UI-005 names status={_hoverNames.Status} detail={_hoverNames.Detail}");
    }

    private protected AreaHoverIndex? HoverIndex()
    {
        if (_readyArea is not { } area) return null;
        if (_hoverIndex is null || !ReferenceEquals(_hoverIndexArea, area))
        {
            // ARC-WORLD-017: a companion from another map is named and picked where it is drawn here.
            _hoverIndex = new(area.Snapshot.Objects, area.Plan.Commands, _hoverNames?.Catalog, _companionTemplates.Select(t => t.Speaker.Row))
            {
                // ARC-DEV-172: an NPC the hero has met is named by its own description, read from the live session at every hover.
                Recognition = row => AreaHoverIndex.RecognitionFrom(row, entity => _areaSession?.QueryReactionRecord(entity)),
                Identified = entity => _areaSession?.QueryItemIdentified(entity) == true,
            };
            // ARC-RENDER-033: the placed items drawn under keys of their own.
            foreach (var row in _groundOnly.Values) _hoverIndex.Admit(row.Row, row.Entity);
            foreach (var unseen in _unseenBodies.Values) _hoverIndex.Admit(unseen.Row);
            _hoverIndexArea = area; _hoverStamp = null;
        }
        return _hoverIndex;
    }

    // ARC-INPUT-1937: the pick's click-through set while a press throws the item on the game cursor; null everywhere else.
    private Func<AreaObjectKey, bool>? _pressSpared;

    /// <summary>The pick's click-through set for a press or the hover (<see cref="AreaPickSparing.Spared"/>).</summary>
    private protected Func<AreaObjectKey, bool>? PressPickSpared(bool altHeld) => AreaPickSparing.Spared(new PickLive(this), altHeld);

    private sealed class PickLive(TerrainViewerApp app) : IAreaPickLive
    {
        public bool AttackMapActive => app.AttackMapActive;
        public bool HeroInCombatMode => app.HeroInCombatMode;
        public bool OtherCursorArmed => app._spellTargeting is not null || app._itemAiming is not null || app._lockpickArmed is not null || app.PickPocketArmed || app.DisarmArmed;
        public IReadOnlySet<string> FollowerTree() => app._areaSession!.QueryFollowerTree(SessionEventKinds.PlayerEntity).ToHashSet(StringComparer.Ordinal);
        public PickHideRules.Box? DeadBox() => app.DeadPickBox();
        public (long X, long Y) LiveCell(AreaObjectRecord row) => app.LiveWorldCell(row);
        public bool IsCompanion(AreaObjectKey key) => app.IsAreaCompanion(key);
        public AreaPickTarget? Target(AreaObjectKey key) => app.AreaTargetOf(key) is { } t ? new(t.Entity, t.Dead, t.Row) : null;
    }

    /// <summary>ARC-INPUT-2517: the tile box of the dead critters the pick hides, from the view's centre point, its size and the hero's tile; null when the original lists none.</summary>
    private PickHideRules.Box? DeadPickBox()
    {
        if (_worldActor.Session is not AreaGridSession session || _canvas is null) return null;
        var view = GetViewport().GetVisibleRect().Size;
        var chart = _canvas.GetGlobalTransformWithCanvas().AffineInverse() * (view / 2);
        // The chart frame draws its tiles 40 px right of the source's projection (AreaGridSession.LocationOriginX) and counts cells from the chart origin.
        var origin = session.Chart;
        long centreX = (long)Math.Floor(chart.X) - AreaGridSession.LocationOriginX + 40 * (origin.OriginY - origin.OriginX);
        long centreY = (long)Math.Floor(chart.Y) + 20 * (origin.OriginX + origin.OriginY);
        var hero = session.Chart.ToWorld(session.State.CommittedCell);
        // ARC-INPUT-2579: the map's size from map.prp, for the upper clamp and the empty-after-clamp rule of 0x4B9130 (a box that overlaps the map by one column or row is no box).
        return _readyArea?.MapTiles is { } size
            ? PickHideRules.DeadBox(hero.X, hero.Y, centreX, centreY, (int)view.X, (int)view.Y, size.Width, size.Height)
            : PickHideRules.DeadBox(hero.X, hero.Y, centreX, centreY, (int)view.X, (int)view.Y);
    }

    /// <summary>The frontmost pickable object with an opaque drawn pixel under the screen point. A wall drawn faded
    /// (ARC-RENDER-011) is see-through for the pick, as the original skips walls with OWAF_TRANS_LEFT/RIGHT.</summary>
    /// <param name="roofs">False only for the roof smoke, to find a body under a roof.</param>
    /// <param name="spared">Objects the pick sees through besides the click-through ones (the spell cursor's, ARC-MAGIC-021).</param>
    /// <param name="mask">What the pointer asks of an object, by which a hidden body is refused for the objects of the pointer's tile (<see cref="AreaPointerPick"/>); 0 for a cursor that runs its own target test.</param>
    private protected AreaObjectKey? AreaObjectAtScreen(Vector2 screen, bool roofs = true, Func<AreaObjectKey, bool>? spared = null, ulong mask = AreaPointerPick.PressMask)
    {
        if (_pressAim is { } aim) return aim.Key;
        if (_readyArea is not { } area || HoverIndex() is not { } index) return null;
        spared ??= _pressSpared;
        // ARC-RENDER-022: a drawn roof pixel picks nothing (RF10's hit test); the pick does not test the roof cover.
        // Like empty ground it leaves the pointer to its tile (0x4F28A0): what stands under the roof there is named and pressed.
        var underRoof = roofs && AreaRoofHit(screen);
        var transform = AreaDrawItem.RasterTransform(GetViewport());
        var sx = (int)Math.Floor(screen.X); var sy = (int)Math.Floor(screen.Y);
        // ARC-UI-004: an item the PC took is no longer in the world.
        // ARC-WORLD-016: a companion is picked where it is drawn now, never on its T0 cell.
        // ARC-WORLD-017: a companion standing on another map is not picked on its T0 cell here.
        // A body that is not drawn at all (a trap nobody spotted, a summoned creature before it shows) is found as any other, and then refused.
        var found = underRoof ? null : index.Pick(command => (!AreaTakenByPc(command) || StandsUndrawn(command.Identity!.Value)) && _areaCompanions?.Absent.Contains(command.Identity!.Value) != true
            // ARC-INPUT-5724: a body a spell shrank is picked at the size it is drawn.
            && AreaAlphaAt(_canvas?.AreaPickedBody(command) ?? command, AreaFrames(), transform, sx, sy) != 0
            && _canvas?.AreaWallFadeOf(command) is null or AreaWallFade.None
            && spared?.Invoke(command.Identity!.Value) != true, WithUnseen(AreaMovingCommands()));
        if (found is { } undrawn && StandsUndrawn(undrawn)) found = null;
        // Only a critter is hidden at run time. An item that left its tile is no object of the tile.
        // The attack on a wall with Alt held in combat mode, when the pick sees through nobody, is the viewer's own: the original's masks refuse a wall there too (R6271-5).
        return mask == 0 || found is { } body && index.Row(body).Type is var type && type != AreaHoverIndex.NpcType && (type != AreaHoverIndex.WallType || HeroInCombatMode && spared is null) ? found
            : AreaPointerPick.Settle(found, _areaSession, ShownCastMapNow(), PointedTile(screen), mask,
                key => index.Contains(key) && _canvas?.AreaHidden?.Contains(key) != true && _areaCompanions?.Absent.Contains(key) != true && spared?.Invoke(key) != true, heroEnds: !HeroInCombatMode);
    }

    private bool StandsUndrawn(AreaObjectKey key) => _unseenBodies.ContainsKey(key) || _areaSession is { } session && ObjectTargets()?.StandsUndrawn(session, key) == true;

    private IReadOnlyList<AreaDrawCommand>? WithUnseen(IReadOnlyList<AreaDrawCommand>? moving) => _unseenBodies.Count == 0 ? moving : [.. moving ?? [], .. _unseenBodies.Values.Select(unseen => unseen.Command)];

    /// <summary>Per-frame entry from _Process: cheap unless something the decision reads has changed.</summary>
    private protected void UpdateAreaHover()
    {
        TrackHoverWindow();
        if (_exiting || _readyArea is null || _readyMode != TerrainViewerMode.Area || _canvas is null)
        {
            _hoverOverWorld = false;
            if (_hoverPanel?.Visible == true || _hoverCursor != Godot.Input.CursorShape.Arrow) ShowAreaHover(null, AreaHoverAction.None, null);
            return;
        }
        AdoptHoverNames();
        if (MainMenuOpen) _maintainMark.Clear(); // the menu's start leaves no hovered object (0x541180)
        var index = HoverIndex()!;
        var screen = _hoverPointerForSelfTest ?? GetViewport().GetMousePosition();
        // ARC-UI-3912: over the visible message popup nothing of the hover changes.
        // ARC-UI-3928, ARC-UI-4032: the hidden bar's hotkey window and the drawn pixels of its action-point gauge and compact health and
        // fatigue panel take the pointer in the same way.
        if (_pointerInWindow && _worldFocused && !WorldModal && (MessagePopupCovers(screen) || HiddenHotkeysCover(screen) || _combatHud?.GaugeCovers(screen) == true
            || _heroGauges?.CompactCovers(screen) == true)) return;
        var overGui = _hoverPointerForSelfTest is not null ? _hoverOverGuiForSelfTest : GetViewport().GuiGetHoveredControl() is not null;
        // ARC-DEV-060: an automated run's pointer is only the one its test places; the system pointer resting inside the window is
        // never over the world (the GUI's side: AutomatedPointerGate; a headless run or a self-test's bootstrap app has no gate).
        // A pointer that the pad hides rests on nothing (ARC-GPAD-6595, ARC-GPAD-6599).
        var overWorld = _pointerInWindow && !_pad.HidesPointer && (_hoverPointerForSelfTest is not null || !AutomatedVisualRun) && !overGui
            && GetViewport().GetVisibleRect().HasPoint(screen);
        // A modal surface or lost focus hides the tooltip; the other click guards (closed gate, lifecycle, pending
        // transfer) keep the name but show no action, as the click would be ignored.
        var visible = overWorld && IsWorld && _worldInitialized && _worldFocused && !WorldModal;
        var open = visible && WorldClickInputOpen && !AreaTransferPending;
        // ARC-INPUT-2579: the view's size is in the stamp, since the pick's hide box is cut from it (a resize at rest picks again).
        var stamp = (screen, AreaDrawItem.RasterTransform(GetViewport()), GetViewport().GetVisibleRect().Size, index, visible, open,
            _worldActor.Session is AreaGridSession session ? session.State.CommittedCell : (Arcanum.Simulation.Movement.CellCoord?)null,
            _canvas.AreaHidden, _areaCompanions?.Companions.FirstOrDefault()?.Grid.State, ObjectMark.Of(_areaCompanions),
            (HeroInCombatMode, LeftAltHeld, Godot.Input.IsKeyPressed(Key.Alt), _areaSession?.Version.Revision, _scene.ActiveRules, _gameBarPanel?.Visible == true || _pad.Hud.HasScreen),
            (_spellTargeting?.Spell, _spellTargeting?.Mask, _maintainMark.Key),
            // ARC-INPUT-1937: the armed cursors and skills keep their own pick mask (see PressPickSpared).
            (_itemAiming is not null, _lockpickArmed is not null, PickPocketArmed, DisarmArmed),
            // ARC-INPUT-1356: a body that moves under the resting pointer is picked again where it is drawn now.
            visible ? _canvas.AreaMovingDrawnStamp : 0);
        if (Equals(stamp, _hoverStamp)) return;
        _hoverStamp = stamp;
        _hoverOverWorld = visible;
        if (visible) _maintainMark.Clear();
        // ARC-MAGIC-021: the open spell cursor names what its pick sees, through the objects it spares.
        var key = visible ? AreaObjectAtScreen(screen, spared: SpellPickSpared() ?? PressPickSpared(Godot.Input.IsKeyPressed(Key.Alt)), mask: HeroInCombatMode ? AreaPointerPick.PressMask : AreaPointerPick.HoverMask) : null;
        var action = open ? HoverAction(screen, key) : AreaHoverAction.None;
        ShowAreaHover(key, action, screen);
    }

    /// <summary>What WorldRouteClick would do for a press here (<see cref="AreaHoverDecision"/>), given open guards.</summary>
    private AreaHoverAction HoverAction(Vector2 screen, AreaObjectKey? key) =>
        _worldActor.Session is not AreaGridSession session || _canvas is null ? AreaHoverAction.None
            : AreaHoverDecision.Decide(new HoverLive(this, session, screen, key));

    // The pointed spot's answers, each read when the decision asks it.
    private sealed class HoverLive(TerrainViewerApp app, AreaGridSession session, Vector2 screen, AreaObjectKey? key) : IAreaHoverLive
    {
        private AreaCombatTarget? _foe;

        private Arcanum.Data.Traversal.AreaStepCell Actor => session.Chart.ToWorld(session.State.CommittedCell);

        private int Distance(Arcanum.Data.Area.AreaObjectRecord row) => (int)app.Chebyshev(row, (Actor.X, Actor.Y));

        public bool? SpellPasses() => app._spellTargeting is null ? null : app.SpellTargetAt(screen) is { Test.Passes: true };
        public bool HasObject => key is not null;
        public bool CombatAim => app.AttackMapActive && app.HeroInCombatMode;
        public AreaHoverFoe? Foe()
        {
            _foe = app.Flights.PressedSleeper(key!.Value) ?? app.AreaTargetOf(key.Value);
            return _foe is null ? null : new(_foe.Dead, _foe.Follower, _foe.Build.Combat is not null, Distance(_foe.Row));
        }
        public bool AltHeld => Godot.Input.IsKeyPressed(Key.Alt);
        public bool LeftAltHeld => app.LeftAltHeld;
        public int? CorpseDistance() => app.InventoryActive && app._inventoryHost!.Target(app._areaSession!, app.CurrentAreaMap, key!.Value) is { } corpse ? Distance(corpse.Row) : null;
        public int? HeroReach() => app._areaSession!.QueryHeroAttack() is { Supported: true } hero && app._areaSession.QueryHeroLife() is { Status.IsActive: true } ? hero.Range : null;
        public int? SpeakerDistance() => !app.ConversationOpen && app.TalkMapActive && app.PresentSpeaker(key!.Value) is { } speaker
            ? checked((int)AreaConversationHost.Distance(speaker, Actor.X, Actor.Y, app.SpeakerCell)) : null;
        public int? TriggerDistance()
        {
            if (!app.IsAreaTrigger(key!.Value)) return null;
            var row = app._hoverIndex!.Row(key.Value);
            return checked((int)Math.Max(Math.Abs(row.WorldX!.Value - Actor.X), Math.Abs(row.WorldY!.Value - Actor.Y)));
        }
        public AreaHoverItem? Item()
        {
            if (!app.InventoryActive || app.AreaInventoryTargetOf(key!.Value) is not { } target) return null;
            return new(target.Kind == AreaInventoryTargetKind.GroundItem,
                target.Kind == AreaInventoryTargetKind.DeadNpc && app.SpokenWithDead(target.Entity), Distance(target.Row));
        }
        public AreaHoverAction Ground()
        {
            var chart = app._canvas!.GetGlobalTransformWithCanvas().AffineInverse() * screen;
            if (AreaCellPicking.Pick(new(chart.X, chart.Y)) is not { } cell) return AreaHoverAction.None;
            if (!ReferenceEquals(app._hoverRoutesSession, ObjectMark.Of(session))) { app._hoverRoutes = new AreaRouteSource(session.Snapshot, session.Chart, () => app.PcOverlay.PiecesOnly()); app._hoverRoutesSession = ObjectMark.Of(session); }
            // As WorldRoute's follower: a goal beyond the local reach is a walk (its corridor, ARC-WORLD-042), not under the
            // Original rule mode (ARC-WORLD-072).
            return AreaHover.Ground(app._hoverRoutes!, session.State.CommittedCell, cell, app._areaSession?.Rules.Navigation.FarClickDoesNotMove == true);
        }
    }

    private void ShowAreaHover(AreaObjectKey? key, AreaHoverAction action, Vector2? screen, bool refreshStatus = true)
    {
        var text = key is { } hit && _hoverIndex is { } index ? AreaHover.Tooltip(index.Name(hit), action) : null;
        var changed = key != _hoverKey || action != _hoverAction || text != _hoverText;
        _hoverKey = key; _hoverAction = action; _hoverText = text;
        // ARC-UI-1114 (CH4, 0x557370): in a round the action under the pointer runs its action-point check, which the lamps preview.
        PreviewHoverCost(action, key, screen);
        var cursor = action switch
        {
            AreaHoverAction.Walk => Godot.Input.CursorShape.Cross,
            AreaHoverAction.NoRoute => Godot.Input.CursorShape.Forbidden,
            AreaHoverAction.Talk or AreaHoverAction.WalkToTalk => Godot.Input.CursorShape.Help,
            AreaHoverAction.Use or AreaHoverAction.WalkToUse or AreaHoverAction.PickUp or AreaHoverAction.WalkToPickUp
                or AreaHoverAction.Loot or AreaHoverAction.WalkToLoot => Godot.Input.CursorShape.PointingHand,
            AreaHoverAction.Attack or AreaHoverAction.WalkToAttack => Godot.Input.CursorShape.Drag,
            AreaHoverAction.Cast => Godot.Input.CursorShape.Cross,
            AreaHoverAction.CastNoTarget => Godot.Input.CursorShape.Forbidden,
            _ => Godot.Input.CursorShape.Arrow,
        };
        // ARC-UI-056: while the original's cursor art is shown these shapes are not (it does not change per target).
        if (cursor != _hoverCursor) { _hoverCursor = cursor; if (_cursorShown is null) _cursor.SetCursorShape(cursor); }
        // ARC-UI-1281 (HK26): with no object under the pointer, the follower whose portrait it rests on is the hovered one (0x56A9D0 calls 0x57CD60, 0x553BE0 and 0x43C270 for it).
        var hovered = key ?? _portraitHoverKey;
        _hoverRing.SyncHighlight();
        // ARC-UI-057: with the interface bars drawn the object is described in the message window, as the original does, and ARC-UI-3912:
        // over a bar F10 hid in the compact popup (the original has no floating text); the floating tooltip is the viewer's without any bars.
        var inBars = _gameBarPanel is { Visible: true } || MessagePopupBarHidden || _pad.Hud.HasScreen;
        if (_hoverPanel is not null)
        {
            if (text is null || screen is not { } at || inBars) _hoverPanel.Visible = false;
            else
            {
                SetHoverText(text);
                _hoverBars?.SetFont(TextFonts()?.Text);
                _hoverBars?.Show(HoverLife(key!.Value));
                _hoverPanel.ResetSize();
                // Below-right of the pointer, flipped inside the viewport so the text never covers the pointed spot.
                var size = _hoverPanel.GetCombinedMinimumSize(); var view = GetViewport().GetVisibleRect().Size;
                var x = at.X + 16 + size.X > view.X ? at.X - 8 - size.X : at.X + 16;
                var y = at.Y + 20 + size.Y > view.Y ? at.Y - 8 - size.Y : at.Y + 20;
                _hoverPanel.Position = new Vector2(Mathf.Round(Math.Max(0, x)), Mathf.Round(Math.Max(0, y)));
                _hoverPanel.Visible = true;
            }
        }
        // ARC-UI-024, ARC-UI-057: the hovered object's window (a follower's portrait among it) in the message window while the bars are drawn.
        SyncHoverWindow(hovered);
        if (changed && refreshStatus) RefreshAreaStatus();
    }

    /// <summary>ARC-DEV-156: the tooltip's text in the original's font art when it read, else nothing.</summary>
    private void SetHoverText(string text)
    {
        var fonts = TextFonts();
        // ARC-UI-3136: without the original's font the tooltip draws nothing (its text is still `_hoverText`); Godot's default font is not used.
        _hoverPanel!.Modulate = fonts is null ? new Color(1, 1, 1, 0) : Colors.White;
        _hoverArt!.Visible = fonts is not null;
        if (fonts is null) return;
        var (placed, _, _) = AreaTextFontLayout.Block(fonts.Text.Font, fonts.TextLineHeight, text);
        _hoverArt.Set([new(fonts.Text, fonts.TextLineHeight, placed.Lines, 0, 0, (255, 255, 255))]);
    }

    private string AreaHoverStatus()
    {
        var names = _hoverNames is null ? " (names loading)" : _hoverNames.Status == AreaNamesStatus.Ready ? string.Empty : $" (names {_hoverNames.Status})";
        // A click can rebuild the index for a new map before the next hover update clears the old key.
        var name = _hoverKey is { } key && _hoverIndex is { } index && ReferenceEquals(_hoverIndexArea, _readyArea) && index.Contains(key)
            ? index.Name(key) ?? "unnamed" : "-";
        return $" | hover {name} -> {AreaHover.Label(_hoverAction)}{names}";
    }
}
