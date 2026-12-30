using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-019: the inventory window's paper doll and the hero's 10 × 12 grid, drawn in the original window's frame
/// (<see cref="AreaInventoryDrag"/>) scaled to fit. A left press puts the item under the pointer on the cursor (it stays in its place, not
/// drawn there); the next left release asks the app to put it where it was released (<see cref="DropRequested"/>) and empties the cursor,
/// unless the app puts a swapped occupant on it (<see cref="Hold"/>). A press while an item is held only waits for its release; a right
/// press does nothing then. ARC-UI-025: a right click with nothing held asks the app to use the item under the pointer
/// (<see cref="UseRequested"/>, IW5; on the right release, ARC-UI-032: the original's mouse subtype 3); the drop and use icons right of the grid take a held item (IW6). Plain diagnostic shapes and text, no
/// original art. ARC-UI-035: once the pointer rests (the engine's still-pointer message, subtype 7) with nothing held, a new item under it
/// (or none) is reported (<see cref="PointerStill"/>, 0x573C74), once until another rests there. ARC-UI-051: with the window's art
/// (<see cref="Look"/>) the frame draws the original look instead (<see cref="AreaInventoryArtLayout"/>, IW20–IW25). ARC-UI-052: in a
/// loot window with the art the frame is the loot window's (<see cref="AreaLootArtLayout"/>, IW26–IW32): the holder's grid on the left,
/// whose items are pressed and released on the hero's grid to take them, and the Take all button. ARC-UI-065: the steal window (mode 3)
/// draws the same frame without Take all; a release across the two grids, or a right release on an item, is a pick-pocket attempt (IW35–IW36).
/// ARC-UI-064: in the barter panel (<see cref="SetBarter"/>) with the art the frame is the barter window's (<see cref="AreaBarterArtLayout"/>,
/// BW1–BW5): the merchant's image, name and quote line, the shown object's grid from y 168, whose items released (or right-released) on the
/// hero's grid are bought and the hero's released on it sold, and the gamble box.
/// </summary>
public partial class AreaInventoryGridArea : Control
{
    internal AreaInventoryView? _view;
    internal float _scale = 1;
    private Func<float>? _deviceScale;
    internal Vector2 _pointer;
    // ARC-UI-1740: an item is held over the bet box now, and what the gate said as it entered (art 344 passes, 346 refuses).
    private bool _overGamble, _gambleGate;
    public event Action<AreaInventoryDrop>? DropRequested;
    /// <summary>A left press took this item onto the cursor (0x5755A0).</summary>
    public event Action<string>? ItemLifted;
    /// <summary>The pad took an item up: it sounds as with the mouse, but is not on the cursor.</summary>
    internal void TellLifted(string item) => ItemLifted?.Invoke(item);
    /// <summary>The held item went back without a release in the window (0x575770): the window closed, its round view or one of its buttons was clicked, a question or another mode came.</summary>
    public event Action<string>? ItemWentBack;
    /// <summary>ARC-UI-025: a right release with nothing held on an item of the doll or the grid (ARC-UI-032: the release, IW5).</summary>
    public event Action<AreaInventoryHeld>? UseRequested;
    /// <summary>ARC-UI-1740 (BW3): an item held over the barter window's bet box entered it; the host runs the bet gate (0x579840) and answers with <see cref="SetGambleGate"/>.</summary>
    public event Action<AreaInventoryHeld>? GambleEntered;
    /// <summary>ARC-MAGIC-1128: while <see cref="TargetPicking"/>, a left press on an item names it as the target (the item under the pointer, 0x575FA0 in mode 1, ledger IW44); nothing is lifted.</summary>
    public event Action<AreaInventoryHeld>? ItemPicked;
    /// <summary>ARC-MAGIC-1128: a right release on an item acts as without the cursor (IW44b); on no item it cancels the cursor (not read).</summary>
    public event Action? PickCancelled;
    /// <summary>ARC-MAGIC-1128: a spell's cursor (mode 1) stands over this window: a press picks an item as the spell's target instead of lifting it.</summary>
    public bool TargetPicking { get; set; }
    /// <summary>ARC-UI-035: the pointer rested with nothing held over another item than the last report (its entity) or over none (null).</summary>
    public event Action<string?>? PointerStill;
    /// <summary>ARC-UI-052: the loot window's Take all button was pressed and released.</summary>
    public event Action? TakeAllRequested;
    /// <summary>ARC-UI-054: a left release in the round view of the original look closed the window (IW34).</summary>
    public event Action? HoleReleased;
    /// <summary>ARC-UI-063: a left release in the own window's round view with an item held: the map drop with flag 4 (IW18), which
    /// lifts the item onto the game cursor (the app checks it and closes the window, or puts it back).</summary>
    public event Action<AreaInventoryHeld>? MapDropRequested;
    // ARC-UI-052: the holder's grid's scroll in rows and the holder it belongs to.
    private int _lootScroll;
    private string? _lootHolder;
    /// <summary>ARC-DEV-339 (B54): the arrange button (art 340, every mode of the original look) was pressed and released over it.</summary>
    public event Action? ArrangeRequested;
    /// <summary>ARC-DEV-339: the buttons' press (3000) and release (3001) sounds, the button creator's fields (ledger IW37, IW49).</summary>
    public event Action<int>? SoundRequested;
    /// <summary>ARC-UI-1120 (BW6): a cycle button of the barter window's follower background was pressed and released over it: 0 the left (previous
    /// follower), 1 the right (next).</summary>
    public event Action<int>? CycleRequested;
    /// <summary>The rules in play for the window's buttons: whether the cycle buttons are silent (<see cref="InterfaceRuleProfile.FollowerCycleButtonsSilent"/>, IW49) and whether a press begun elsewhere presses the button it is
    /// dragged onto (<see cref="InterfaceRuleProfile.HeldListPressRepeats"/>, CHW29). Unset or null, Steamwoven's.</summary>
    public Func<InterfaceRuleProfile?>? InterfaceRules { get; set; }
    /// <summary>ARC-UI-1924 (IW46): a stat hot spot was pressed (also at each repeat of a held press, ARC-UI-4289) or entered by the pointer: the weapon or armour stat lines of the hero or the other party, with the ratings
    /// the window shows for them (null when the reader gave none).</summary>
    public event Action<AreaStatRequest>? StatRequested;
    private AreaStatButton? _statHover;
    /// <summary>A button of the window: a stat hot spot (<paramref name="Stat"/>), else the art button <paramref name="Button"/>: a member of a doll and bag pair (a radio), the arrange, Take all or a cycle button (push buttons).</summary>
    internal readonly record struct PressButton(AreaStatButton? Stat, AreaWindowButton Button)
    {
        internal AreaPressKind Kind => Stat is null && Button is AreaWindowButton.HeroDoll or AreaWindowButton.HeroBag or AreaWindowButton.PartnerDoll or AreaWindowButton.PartnerBag
            ? AreaPressKind.Radio : AreaPressKind.Push;
    }
    // ARC-UI-4289, ARC-UI-5614 (IW46, IW48): the left press over the window, wherever it began, and whether the mouse is asked for its repeats (a press of the device's own button).
    internal readonly AreaHeldPress<PressButton> _press = new(button => button.Kind);
    private bool _polled;
    // ARC-UI-072 (B30): the other party's doll view is on (the original's toggle 0x681514; clear at every open).
    private bool _bodyDoll;
    // ARC-UI-1918 (IW26, IW30): the hero's own doll view is on (the original's toggle 0x68150C; clear at every open).
    private bool _heroDoll;
    // ARC-UI-3370: the pointer has moved over the frame and not left it (a window opened under a still pointer shows no hover).
    internal bool _pointerOver;
    private ulong _movedAt;
    private bool _stillReported = true;
    private string? _stillItem;
    /// <summary>How long the pointer must rest for the still-pointer message (SG1: 35 ms).</summary>
    internal const ulong StillMilliseconds = 35;

    /// <summary>ARC-UI-051: the original look, or null for the diagnostic shapes.</summary>
    public AreaInventoryArtLook? Look { get; private set; }

    /// <summary>The item on the cursor, or null.</summary>
    public AreaInventoryHeld? Held { get; private set; }

    /// <summary>ARC-UI-052: the frame is the loot window's original look (the art set and a holder shown, outside the barter panel).</summary>
    public bool LootLook => _barter is null && Look is { LootReady: true } && _view is { Holder: not null };

    /// <summary>ARC-UI-072: the frame shows the other party's doll toggles (the doll arts read, and the shown object is not a container); ARC-UI-1917: the barter window's too
    /// (its doll art is 337, its buttons are the same arts at (8, 123) and (46, 123)).</summary>
    internal bool TogglesShown => (LootLook || BarterLook) && Look!.Art.ContainsKey(DollArt) && Look.Art.ContainsKey(AreaLootArtLayout.DollButtonArt) &&
        Look.Art.ContainsKey(AreaLootArtLayout.BagButtonArt) && (BarterLook ? AreaBarterArtLayout.TogglesShown(_view!) : AreaLootArtLayout.TogglesShown(Mode, _view!));

    /// <summary>The art of the other party's doll view in this window: the barter window's 337, the loot windows' 349.</summary>
    private int DollArt => _barter is not null ? AreaBarterArtLayout.DollViewArt : AreaLootArtLayout.DollViewArt;

    /// <summary>ARC-UI-072: the body's doll view is on (the toggles shown and the doll button chosen).</summary>
    internal bool BodyDoll => _bodyDoll && TogglesShown;

    /// <summary>ARC-UI-1918: the frame shows the hero's own doll toggle (modes 1 to 4 of the original look, with the doll cover and both buttons' arts read).</summary>
    internal bool HeroTogglesShown => (LootLook || BarterLook) && AreaHeroDollToggle.ArtNumbers.All(number => Look!.Art.ContainsKey(number)) && AreaHeroDollToggle.TogglesShown(Mode);

    /// <summary>ARC-UI-1918: the hero's own doll view is on (the toggles shown and the doll button chosen): 341 over the pack, the worn items and covers in the table 0x5CACE8, the
    /// weight lines and ratings, and no grid.</summary>
    internal bool HeroDoll => _heroDoll && HeroTogglesShown;

    /// <summary>ARC-UI-064: the frame is the barter window's original look (the barter panel's, its art set and a shown object).</summary>
    public bool BarterLook => _barter is not null && Look is { BarterReady: true } && _view is { Holder: not null };

    /// <summary>ARC-UI-064: the barter window's own parts (null outside the barter panel).</summary>
    internal AreaBarterFrame? BarterFrame => _barter;
    private AreaBarterFrame? _barter;

    /// <summary>
    /// ARC-UI-1765: the frame is the item identify or repair window's original look (interface modes 5 and 6, ledger IS2): the hero's own window without its boxes and weight lines, with the NPC's image
    /// and quote line (<see cref="AreaServiceArtLayout"/>). The service panel's, with the inventory art set and the hero's own view.
    /// </summary>
    public bool ServiceLook => _service is not null && Look is not null && _view is { Holder: null };

    /// <summary>ARC-UI-1765: the service window's own parts (null outside the service panel).</summary>
    internal AreaServiceFrame? ServiceFrame => _service;
    private AreaServiceFrame? _service;

    /// <summary>ARC-UI-1765: the left button was released on an item of the hero in the service window's frame (its entity), which quotes and pays for it (IS3); true for the release of the reply
    /// click that opened the window (R6387-4).</summary>
    public event Action<string, bool>? ServiceItemReleased;

    /// <summary>ARC-UI-1908: the stored portrait's small image by portrait number (the viewer reads and decodes it on first use; null: it did not read). The windows draw it where
    /// the original's image function 0x553D10 answers a portrait (<see cref="AreaInventoryView.HolderPortrait"/>).</summary>
    public Func<int, Texture2D?>? PortraitTextures { get; set; }

    /// <summary>ARC-UI-1765: the grid draws the item service window's frame with <paramref name="frame"/>'s parts (null: the own window's).</summary>
    public void SetService(AreaServiceFrame? frame)
    {
        if (frame == _service) return;
        _service = frame; QueueRedraw();
    }

    /// <summary>ARC-UI-060: the window's interface mode (IW26): the own window, or a holder's loot or steal window; ARC-UI-064: the barter
    /// window in the barter panel.</summary>
    internal AreaInventoryMode Mode => _barter is not null ? AreaInventoryMode.Barter
        : _view is { Holder: not null } view ? view.Contents ? AreaInventoryMode.Contents : view.Steal ? AreaInventoryMode.Steal : AreaInventoryMode.Loot : AreaInventoryMode.Own;

    /// <summary>ARC-UI-060: the mode the original look draws: the loot or barter frame's while it is drawn, else the own window's.</summary>
    internal AreaInventoryMode LookMode => LootLook || BarterLook ? Mode : AreaInventoryMode.Own;

    /// <summary>ARC-UI-064: the grid draws the barter window's frame with <paramref name="frame"/>'s parts (null: the inventory window's).</summary>
    public void SetBarter(AreaBarterFrame? frame)
    {
        if (frame == _barter) return;
        _barter = frame; QueueRedraw();
    }

    /// <summary>ARC-UI-3033: the kit's background shows under this frame (loot or barter look): the frame draws none of its own background art (the merchant's or body's side, the hero's inventory), and the kit's doll view and
    /// doll cover replace the window's where the kit has them; null: the frame draws its own art as before.</summary>
    internal AreaKitBackdrop? KitBackdrop => _kit;
    private AreaKitBackdrop? _kit;
    internal (bool Background, bool Pack, bool KitDoll, bool KitCover) _kitDraw;

    public void SetKitBackdrop(AreaKitBackdrop? kit)
    {
        if (kit == _kit) return;
        _kit = kit; QueueRedraw();
    }

    // The shown object's scroll maximum by the window's mode (IW31, BW4).
    private int ScrollMax(AreaInventoryView view) =>
        _barter is not null ? AreaBarterArtLayout.ScrollMax(view.HolderContainer) : AreaLootArtLayout.ScrollMax(view.HolderContainer);

    /// <summary>ARC-UI-054: screen pixels per frame pixel.</summary>
    internal float FrameScale => _scale;

    /// <summary>ARC-UI-054: the round view is shown under the frame: the background art leaves its square out (the original's copy
    /// replaces the square, IW33; the doll art 223 is opaque there).</summary>
    internal bool RoundViewCut
    {
        get => _roundViewCut;
        set { if (_roundViewCut == value) return; _roundViewCut = value; QueueRedraw(); }
    }
    private bool _roundViewCut;

    /// <summary>ARC-UI-069: the main menu is up (the opening shop's barter window): the open turns on no view window, so its art is not drawn
    /// (IW33), and a release in its square is not tested (IW34): it acts as anywhere else in the frame.</summary>
    internal bool MenuUp
    {
        get => _menuUp;
        set { if (_menuUp == value) return; _menuUp = value; QueueRedraw(); }
    }
    private bool _menuUp;

    /// <summary>
    /// ARC-UI-3033, ARC-UI-3098: what the original's window arts paint into their background: the two item grids with their pits, the five count fields with their signs and the quote line's field (barter). The kit's parts
    /// (<see cref="AreaKitFixtures"/>) where the set has them, else the plain stand-ins (<see cref="AreaKitStandIns"/>); drawn under the content while the kit's background shows.
    /// </summary>
    private void KitFields(AreaBarterFrame? frame)
    {
        var barter = frame is not null;
        AreaKitStandIns.Pack(this, _scale);
        AreaKitStandIns.Holder(this, _scale, barter, frame is { } shown && AreaBarterArtLayout.CycleShown(shown.Background), covered: BodyDoll);
        // ARC-UI-3358: the loot, steal and See Contents windows' art 221 held the arrange legend too (the barter's holder draws its own).
        if (!barter) AreaKitStandIns.ArrangeLegend(this, _scale);
    }

    // ARC-UI-054: a background art at (0, 0), without the round view's square while the round view is shown.
    private void Background(AreaInventoryArtLook look, int number, AreaInventoryMode mode)
    {
        if (look.Art.GetValueOrDefault(number) is not { } texture) return;
        Rect2 Scaled(float x, float y, float w, float h) => new(x * _scale, y * _scale, w * _scale, h * _scale);
        float width = texture.GetWidth(), height = texture.GetHeight();
        if (!_roundViewCut) { DrawTextureRect(texture, Scaled(0, 0, width, height), false); return; }
        var (x, y) = AreaInventoryHole.Corner(mode);
        const float side = AreaInventoryHole.Side;
        foreach (var (px, py, pw, ph) in new[] { (0f, 0f, width, (float)y), (0f, y + side, width, height - y - side), (0f, (float)y, (float)x, side),
            (x + side, (float)y, width - x - side, side) })
            if (pw > 0 && ph > 0) DrawTextureRectRegion(texture, Scaled(px, py, pw, ph), new Rect2(px, py, pw, ph));
    }

    /// <summary>ARC-UI-052: the holder's grid's scroll in rows.</summary>
    internal int LootScroll => _lootScroll;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.None;
        AddChild(_fillLayer);
        AddChild(_onFillLayer);
        AddChild(_flatFaces);
        AddChild(_rings);
        AddChild(_lensRing);
        _textLayer = new TextLayer { Name = "Texts" };
        AddChild(_textLayer);
        AddChild(_heldCanvas);
        _heldCanvas.AddChild(_heldLayer);
        _heldCanvas.AddChild(_heldTexts);
        Fit(AreaInventoryDrag.FrameWidth);
    }

    /// <summary>Scales the frame to the width available.</summary>
    public void Fit(float width, float least = .5f)
    {
        var scale = Math.Clamp(width / AreaInventoryDrag.FrameWidth, least, 1.25f);
        if (scale == _scale && CustomMinimumSize != Vector2.Zero) return;
        _scale = scale;
        CustomMinimumSize = new(AreaInventoryDrag.FrameWidth * _scale, AreaInventoryDrag.FrameHeight * _scale);
        QueueRedraw();
    }

    /// <summary>ARC-UI-051: draws the frame at <paramref name="scale"/> (the original look fills the window's place, no clamp).</summary>
    public void FitScale(float scale)
    {
        if (!(scale > 0)) throw new ArgumentOutOfRangeException(nameof(scale));
        if (scale == _scale && CustomMinimumSize != Vector2.Zero) return;
        _scale = scale;
        CustomMinimumSize = new(AreaInventoryDrag.FrameWidth * _scale, AreaInventoryDrag.FrameHeight * _scale);
        QueueRedraw();
    }

    /// <summary>
    /// ARC-UI-2575: with the Steamwoven layout on, puts <paramref name="panel"/> (whose <paramref name="area"/> is the 800 × 400 frame) so the frame lies in the window zone at the layout's unit scale, whatever the panel
    /// holds around the frame (ARC-UI-2615: nothing in play; without bars, a self-test, the quantity row above it); false while that layout is not in use (nothing is changed). The one placement of the inventory, loot and barter windows.
    /// </summary>
    public static bool PlaceInZone(PanelContainer panel, AreaInventoryGridArea area, Vector2 viewSize)
    {
        if (AreaGameBarPanel.ZoneWindow(viewSize, (int)AreaInventoryDrag.FrameWidth, (int)AreaInventoryDrag.FrameHeight) is not { } zone) return false;
        area.FitScale((float)zone.Scale);
        var offset = area.GlobalPosition - panel.GlobalPosition;
        panel.Size = new((float)(AreaInventoryDrag.FrameWidth * zone.Scale) + offset.X * 2, 0);
        panel.Size = new(panel.Size.X, panel.GetCombinedMinimumSize().Y);
        panel.Position = new((float)zone.X - offset.X, (float)zone.Y - offset.Y);
        return true;
    }

    /// <summary>ARC-UI-051: sets the original look (null: the diagnostic shapes).</summary>
    public void SetLook(AreaInventoryArtLook? look)
    {
        if (ReferenceEquals(look, Look)) return;
        Look = look; _press.Drop(); QueueRedraw();
        // ARC-UI-1194: the textures of a look this view no longer shows are let go.
        if (_onTextureChanged is { } handler)
            foreach (var texture in _watched.Where(texture => look is null || !look.Textures.Contains(texture)).ToArray()) { texture.Changed -= handler; _watched.Remove(texture); }
    }

    // ARC-UI-148: the pack's frames are area-resampled at a window's own device scale (InterfaceResample): the frame scale times the canvas transform's and the
    // viewport's stretch (the bars' own rule). The look's textures are shared by the inventory and the barter panel, so the area that draws a
    // background claims it at that draw (the last drawer wins, which is the window on screen).
    // ARC-UI-1194: this view draws the textures in its own _Draw, so it does not hear a frame swap by itself: a window nothing else redraws (the barter window at rest)
    // would keep the Legacy pixels until the pointer moved. It redraws when a texture it claimed changes (a worker resampled its pack frame, a scale or pack change).
    private readonly HashSet<HdInterfaceTexture> _watched = [];
    private Action? _onTextureChanged;

    private void ClaimScale(AreaInventoryArtLook look)
    {
        _deviceScale ??= DeviceScale;
        _onTextureChanged ??= () => { if (GodotObject.IsInstanceValid(this)) QueueRedraw(); };
        foreach (var texture in look.Textures)
        {
            if (texture is not HdInterfaceTexture hd) continue;
            (hd.ScaleSource, hd.HalfSize) = (_deviceScale, false);
            if (_watched.Add(hd)) hd.Changed += _onTextureChanged;
        }
    }

    public override void _EnterTree()
    {
        HdFramePlaces.Watch(this);
        AreaGameBarPanel.KitBackgroundChanged += RedrawForKit;
        InterfaceHd.Changed += RedrawForKit;
    }

    private void RedrawForKit() => QueueRedraw();

    /// <summary>ARC-UI-3032: the kit's background of the loot, steal and See Contents windows shows under this window (the bar panel drew it), so the window draws no background art of its own, and takes the kit's doll covers where the set has them.
    /// Never in the barter window (its own backdrop family has no kit window yet) nor the own window.</summary>
    internal bool KitBackgroundShown => _barter is null && LootLook && AreaGameBarPanel.KitBackgroundWindow == SteamwovenKitWindow.Loot;

    /// <summary>ARC-UI-3032: for the self-test: the background arts this window drew at its last loot-mode redraw (the loot art 234 and pack art 221, or none), and the arts it drew from a kit cover instead.</summary>
    internal (IReadOnlyList<int> Backgrounds, IReadOnlyList<int> KitCovers) LootDrawForSelfTest { get; private set; } = ([], []);

    /// <summary>ARC-UI-5442: the kit covers the last draw laid, by the art each replaces, and their boxes in window units.</summary>
    internal readonly Dictionary<int, Rect2> CoversForSelfTest = [];

    public override void _ExitTree()
    {
        AreaGameBarPanel.KitBackgroundChanged -= RedrawForKit;
        InterfaceHd.Changed -= RedrawForKit;
        if (_onTextureChanged is { } handler) foreach (var texture in _watched) texture.Changed -= handler;
        _watched.Clear();
    }

    internal float DeviceScale() =>
        GodotObject.IsInstanceValid(this) && IsInsideTree() ? _scale * GetGlobalTransformWithCanvas().Scale.X * GetViewport().GetStretchTransform().Scale.X : _scale;

    public void Render(AreaInventoryView view)
    {
        _view = view ?? throw new ArgumentNullException(nameof(view));
        // ARC-UI-052: another holder (or none) starts the holder's grid at its top (the open sets the scroll to 0, 0x5731FA).
        if (view.Holder != _lootHolder) { _lootHolder = view.Holder; _lootScroll = 0; _bodyDoll = false; _heroDoll = false; _press.Drop(); _statHover = null; }
        _lootScroll = Math.Clamp(_lootScroll, 0, ScrollMax(view));
        // A held item that is no longer where it was taken from (another move changed its place) cannot be dropped any more.
        if (Held is { } held && (held.Partner ? !view.LootGrid.Any(item => item.Entity == held.Entity) && view.BodyDoll.All(slot => slot.Entity != held.Entity)
                : held.Worn is { } worn ? view.Doll.FirstOrDefault(slot => slot.Slot == worn)?.Entity != held.Entity
                : !view.Grid.Any(item => item.Entity == held.Entity))) Held = null;
        QueueRedraw();
    }

    /// <summary>Puts an item on the cursor: the occupant a wear move took out of its slot (offset 0, ledger IW3).</summary>
    public void Hold(AreaInventoryHeld? held) { Held = held; QueueRedraw(); }

    /// <summary>The held item, if any, goes back to its place, which it never left.</summary>
    public void PutBack()
    {
        var back = Held?.Entity;
        Hold(null);
        if (back is not null) ItemWentBack?.Invoke(back);
    }

    /// <summary>ARC-UI-029: while the quantity window asks, a press on the doll or grid does nothing (the original's mode 13, QW6).</summary>
    private bool _blocked;
    /// <summary>A modal is open: hover frames drop, so a change redraws.</summary>
    /// <summary>ARC-UI-3343 (ledger QW2): the item the quantity window asks about is not drawn on its grid while the question is up (item flag 0x10, as the held one); null otherwise.</summary>
    internal string? HiddenEntity { get => _hiddenEntity; set { if (_hiddenEntity == value) return; _hiddenEntity = value; QueueRedraw(); } }
    private string? _hiddenEntity;

    internal bool Blocked { get => _blocked; set { if (_blocked == value) return; _blocked = value; QueueRedraw(); } }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion)
        {
            PointerTo(motion.Position); _movedAt = Time.GetTicksMsec(); _stillReported = false;
            StatHoverAt(motion.Position / _scale);
            TrackGamble();
            if (Held is not null) QueueRedraw();
            return;
        }
        if (Blocked && @event is InputEventMouseButton) { AcceptEvent(); return; }
        // ARC-UI-052: PROJECT: the wheel scrolls the holder's grid by a row (the original's scroll bar at 330, 136 is not drawn; ARC-UI-064:
        // the barter window's at 330, 168 neither).
        if ((LootLook || BarterLook) && @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown } wheel)
        {
            ScrollLoot(wheel.ButtonIndex == MouseButton.WheelUp ? -1 : 1);
            AcceptEvent();
            return;
        }
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Right } right)
        {
            // The original uses the item on the right release (mouse subtype 3, IW5); the press does nothing in the window.
            _pointer = right.Position;
            if (!right.Pressed) RightReleaseAt(right.Position / _scale);
            AcceptEvent();
            return;
        }
        if (@event is not InputEventMouseButton { ButtonIndex: MouseButton.Left } button) return;
        _pointer = button.Position;
        if (button.Pressed) { PressAt(button.Position / _scale); _polled = _press.Down && AreaHeldButton.Down; }
        else ReleaseAt(button.Position / _scale);
        AcceptEvent();
    }

    public override void _Process(double delta)
    {
        if (_heldPaints.Count > 0) _heldCanvas.Follow(this);
        if (_polled)
        {
            // A release that never reached the window must not leave a button pressed.
            if (!AreaHeldButton.Down) { _press.Drop(); QueueRedraw(); }
            PollHeld((long)Time.GetTicksMsec());
        }
        if (_stillReported || Time.GetTicksMsec() - _movedAt < StillMilliseconds) return;
        _stillReported = true;
        // Off the window the pointer rests on no item, which ends the fill too: the original offers the still event to every window without asking where the pointer is (0x51E790).
        StillAt(_pointerOver ? _pointer / _scale : new Vector2(-1, -1));
    }

    /// <summary>ARC-UI-035: a still pointer at a point of the frame (0x573C74): with nothing held, the item under it is reported when it is
    /// not the last one reported (the self-test drives it too).</summary>
    internal void StillAt(Vector2 frame)
    {
        if (Held is not null || Blocked || _view is null) return;
        var item = (BarterLook ? AreaBarterArtLayout.Press(_view, BarterHit(frame)) : LootLook ? AreaLootArtLayout.Press(_view, LootHit(frame))
            : AreaInventoryDrag.Press(_view, AreaInventoryDrag.HitTest(frame.X, frame.Y)))?.Entity;
        // The service window remembers an item a pad step, a click or the reply's release left there too (0x681458): a rest elsewhere is then new, also on the item, or the empty place, rested on last.
        if (item == _stillItem && (!ServiceLook || item == _service!.Selected)) return;
        Remember(item);
        PointerStill?.Invoke(item);
    }

    /// <summary>The item a resting pointer left remembered, whose cells in the hero's grid are filled dark red in every mode (0x681458; ledger R6396-1): the service window's own memory, which a pad step or a click sets too, else the last item rested on.</summary>
    internal string? Remembered => ServiceLook ? _service!.Selected : _stillItem;

    /// <summary>The focus of the pad came to rest on an item: the pointer's next rest on another one is new, also on the one it reported last.</summary>
    internal void Rested(string? item) => Remember(item);

    private void Remember(string? item) { if (_stillItem == item) return; _stillItem = item; QueueRedraw(); }

    // A placement on either side forgets the item (0x575200, 0x575360); in the steal window a move across the sides is an attempt, which runs apart from them (0x575180, 0x575100). (R6396-3)
    private void ForgetPlaced(AreaInventoryDrop drop)
    {
        var attempt = Mode == AreaInventoryMode.Steal && drop.Kind is (AreaInventoryDropKind.Take or AreaInventoryDropKind.TakeWear or AreaInventoryDropKind.Plant);
        if (!attempt && drop.Kind is not (AreaInventoryDropKind.PutBack or AreaInventoryDropKind.DropToGround or AreaInventoryDropKind.UseIcon or AreaInventoryDropKind.Gamble)) Remember(null);
    }

    // The remembered item's fill, drawn before its picture; true when its picture lies on it. (0x577607 in the hero's grid pass)
    private bool FillRemembered(AreaInventoryView view, string entity)
    {
        if (entity != Remembered || AreaServiceArtLayout.SelectedRect(view, entity) is not { } cells) return false;
        AddFill(new Rect2(cells.X * _scale, cells.Y * _scale, cells.Width * _scale, cells.Height * _scale), AreaServiceArtLayout.SelectedFill);
        return true;
    }

    /// <summary>The window opened or closed: the still pointer forgets the last item it reported and waits for a move.</summary>
    internal void ResetStill() { _stillItem = null; _stillReported = true; }

    /// <summary>ARC-UI-052: the window opened: the holder's grid starts at its top (0x5731FA sets the scroll to 0 at every open).</summary>
    internal void ResetLoot() { _lootHolder = null; _lootScroll = 0; _bodyDoll = false; _heroDoll = false; _press.Drop(); _statHover = null; _pointerOver = false; }

    public override void _Notification(int what)
    {
        // ARC-UI-4844 (as ARC-UI-4836): the release never comes after the window loses the focus; every pressed button goes and none acts (a held item stays on the cursor).
        if (what == NotificationWMWindowFocusOut)
        {
            if (!_press.Down) return;
            _press.Drop();
            QueueRedraw();
            return;
        }
        if (what == NotificationVisibilityChanged && _heldCanvas.IsInsideTree()) _heldCanvas.Follow(this);
        // ARC-UI-3370: the pointer left the frame (for another control or off the window), or the window was hidden: no button is under it.
        if (what != NotificationMouseExit && (what != NotificationVisibilityChanged || IsVisibleInTree())) return;
        if (!_pointerOver) return;
        _pointerOver = false; QueueRedraw();
        _movedAt = Time.GetTicksMsec(); _stillReported = !IsVisibleInTree();
    }

    // ARC-UI-3370: the pointer at a point of the control; redraws when the button under it changes (its hover frame, or a held button's up frame once the pointer is off it).
    private void PointerTo(Vector2 position)
    {
        var before = ButtonUnderPointer();
        _pointer = position; _pointerOver = true;
        if (before != ButtonUnderPointer()) QueueRedraw();
    }

    /// <summary>ARC-UI-3370: a pointer move to a point of the frame (the self-test drives it).</summary>
    internal void MoveAt(Vector2 frame) => PointerTo(frame * _scale);

    private AreaWindowButton? ButtonUnderPointer() => _pointerOver && !Blocked && _view is not null ? PushButtonAt(_pointer / _scale) : null;

    /// <summary>ARC-UI-3370: the push button drawn from art under a point of the frame (the buttons whose frames follow the pointer), or null; the radio pairs are not asked, their frames follow their choice only.</summary>
    internal AreaWindowButton? PushButtonAt(Vector2 frame)
    {
        if (Look is null) return null;
        if (CycleAt(frame) is { } cycle) return cycle == 0 ? AreaWindowButton.CycleLeft : AreaWindowButton.CycleRight;
        if (ArrangeAt(frame)) return AreaWindowButton.Arrange;
        if (LootLook && LootHit(frame).TakeAll) return AreaWindowButton.TakeAll;
        return StatAt(frame) is { Art: true } stat ? StatArtButton(stat) : null;
    }

    private static AreaWindowButton StatArtButton(AreaStatButton stat) => stat.Target == AreaStatTarget.HeroWeapon ? AreaWindowButton.StatWeapon : AreaWindowButton.StatArmour;

    private AreaWindowButton? HeldPushButton => _press.Held is not { } held ? null : held.Stat is not { } stat ? held.Button : stat.Art ? StatArtButton(stat) : null;

    // A radio member is never held (0x538220): only the push buttons take the hover from the others.
    private bool AnyButtonHeld => _press.Held is not null;

    /// <summary>ARC-UI-3370 (IW48): the frame of its art that <paramref name="button"/> shows now (<see cref="AreaArtButtonFrames"/>); the bag buttons are chosen at every open.</summary>
    internal int ButtonFrame(AreaWindowButton button)
    {
        var frames = Look?.ButtonFrames.GetValueOrDefault(ArtOf(button))?.Count ?? 1;
        return button switch
        {
            AreaWindowButton.HeroDoll => AreaArtButtonFrames.Radio(frames, HeroDoll),
            AreaWindowButton.HeroBag => AreaArtButtonFrames.Radio(frames, !HeroDoll),
            AreaWindowButton.PartnerDoll => AreaArtButtonFrames.Radio(frames, BodyDoll),
            AreaWindowButton.PartnerBag => AreaArtButtonFrames.Radio(frames, !BodyDoll),
            _ => AreaArtButtonFrames.Push(frames, HeldPushButton == button, ButtonUnderPointer() == button, AnyButtonHeld),
        };
    }

    internal static int ArtOf(AreaWindowButton button) => button switch
    {
        AreaWindowButton.Arrange => AreaInventoryArtLayout.ArrangeArt,
        AreaWindowButton.TakeAll => AreaLootArtLayout.TakeAllArt,
        AreaWindowButton.CycleLeft => AreaBarterArtLayout.CycleLeftArt,
        AreaWindowButton.CycleRight => AreaBarterArtLayout.CycleRightArt,
        AreaWindowButton.StatWeapon => AreaStatHotSpots.WeaponArt,
        AreaWindowButton.StatArmour => AreaStatHotSpots.ArmourArt,
        AreaWindowButton.HeroDoll or AreaWindowButton.PartnerDoll => AreaLootArtLayout.DollButtonArt,
        _ => AreaLootArtLayout.BagButtonArt,
    };
    internal readonly Dictionary<AreaWindowButton, int> _buttonsDrawn = [];

    // ARC-UI-3370: a button at its place with the frame of its state: the kit's face for that frame, else the art's frame (the HD pack's redraw or the Legacy pixels).
    private void DrawButton(AreaInventoryArtLook look, AreaWindowButton button, float x, float y)
    {
        var art = ArtOf(button);
        if (look.Art.GetValueOrDefault(art) is not { } texture) return;
        var frame = ButtonFrame(button);
        _buttonsDrawn[button] = frame;
        if (Ring(art, x, y, frame)) return;
        var place = new Rect2(x * _scale, y * _scale, texture.GetWidth() * _scale, texture.GetHeight() * _scale);
        if (Flat(art, frame, place)) return;
        if (frame > 0 && look.ButtonFrames.GetValueOrDefault(art) is { } frames && frame < frames.Count) texture = frames[frame];
        DrawTextureRect(texture, place, false);
    }

    /// <summary>ARC-UI-072: the doll or bag button was pressed (0x573986 sets the toggle, 0x57393B clears it).</summary>
    internal void SetBodyDoll(bool doll) { if (_bodyDoll == doll) return; _bodyDoll = doll; QueueRedraw(); }

    /// <summary>ARC-UI-072: the toggle button under <paramref name="frame"/>, or null (sized by its art).</summary>
    internal bool? ToggleAt(Vector2 frame)
    {
        if (!TogglesShown) return null;
        var (doll, bag) = (Look!.Art[AreaLootArtLayout.DollButtonArt], Look.Art[AreaLootArtLayout.BagButtonArt]);
        return BarterLook ? AreaBarterArtLayout.ToggleHit(frame.X, frame.Y, (doll.GetWidth(), doll.GetHeight()), (bag.GetWidth(), bag.GetHeight()))
            : AreaLootArtLayout.ToggleHit(frame.X, frame.Y, (doll.GetWidth(), doll.GetHeight()), (bag.GetWidth(), bag.GetHeight()));
    }

    /// <summary>ARC-UI-1918: the hero's doll or bag button was pressed (the button handler sets the toggle on the doll button and clears it on the bag button, ledger IW45).</summary>
    internal void SetHeroDoll(bool doll) { if (_heroDoll == doll) return; _heroDoll = doll; QueueRedraw(); }

    /// <summary>ARC-UI-1918: the hero's toggle button under <paramref name="frame"/> (true the doll button, false the bag button), or null (sized by its art).</summary>
    internal bool? HeroToggleAt(Vector2 frame)
    {
        if (!HeroTogglesShown) return null;
        var (doll, bag) = (Look!.Art[AreaLootArtLayout.DollButtonArt], Look.Art[AreaLootArtLayout.BagButtonArt]);
        return AreaHeroDollToggle.ToggleHit(frame.X, frame.Y, (doll.GetWidth(), doll.GetHeight()), (bag.GetWidth(), bag.GetHeight()));
    }

    /// <summary>ARC-DEV-339: whether the arrange button is drawn: the original look with its art read (the diagnostic look has none).</summary>
    internal bool ArrangeShown => Look is not null && Look.Art.ContainsKey(AreaInventoryArtLayout.ArrangeArt);

    /// <summary>ARC-DEV-339: whether a frame point is on the arrange button (sized by its art).</summary>
    internal bool ArrangeAt(Vector2 frame) => ArrangeShown && Look!.Art[AreaInventoryArtLayout.ArrangeArt] is { } art &&
        AreaInventoryArtLayout.ArrangeHit(frame.X, frame.Y, (art.GetWidth(), art.GetHeight()));

    /// <summary>
    /// ARC-UI-1924 (IW46): the stat hot spot under <paramref name="frame"/>: the hero's art buttons and its rectangles over the damage and armour numbers (all the time in the windows of modes 0, 5 and 6, with the
    /// hero's doll toggle in those of modes 1 to 4) and the other party's two rectangles over its doll's numbers (its doll view on); the arts size their buttons, the diagnostic look has none. ARC-UI-4289: an art
    /// button and the rectangle over its number are two buttons, and the art one is hit only on the drawn pixels of its frame 0.
    /// </summary>
    internal AreaStatButton? StatAt(Vector2 frame)
    {
        if (Look is null) return null;
        (int, int) Size(int art) => Look.Art.TryGetValue(art, out var texture) ? (texture.GetWidth(), texture.GetHeight()) : (0, 0);
        return AreaStatHotSpots.Hit(LookMode, HeroDoll, BodyDoll, frame.X, frame.Y, Size(AreaStatHotSpots.WeaponArt), Size(AreaStatHotSpots.ArmourArt),
            (weapon, x, y) => Opaque(Look.Art[weapon ? AreaStatHotSpots.WeaponArt : AreaStatHotSpots.ArmourArt], x, y));
    }

    // Whether a pixel of an art's own frame is drawn; a texture that is not the interface loader's own is read once.
    private static bool Opaque(Texture2D texture, int x, int y)
    {
        if (texture is HdInterfaceTexture own) return own._IsPixelOpaque(x, y);
        var pixels = OpaquePixels.GetValue(texture, static read =>
        {
            using var image = read.GetImage();
            if (image is null || (image.IsCompressed() && image.Decompress() != Error.Ok)) return [];
            var (width, height) = (image.GetWidth(), image.GetHeight());
            var drawn = new bool[width * height];
            for (var i = 0; i < drawn.Length; i++) drawn[i] = image.GetPixel(i % width, i / width).A > 0;
            return drawn;
        });
        var at = y * texture.GetWidth() + x;
        return at >= pixels.Length || pixels[at];
    }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Texture2D, bool[]> OpaquePixels = [];

    private AreaStatRequest StatRequest(AreaStatTarget target, bool press) =>
        new(target, target is AreaStatTarget.HeroWeapon or AreaStatTarget.HeroArmour ? _view?.HeroRatings : _view?.BodyRatings, press);

    /// <summary>
    /// ARC-UI-1924: the pointer at a point of the frame: entering a stat hot spot is the button's hover-in (message subtype 2), which shows its stat lines without changing the bar's mode. ARC-UI-4289 (IW46): while a
    /// push button is held no other button is entered; over the bare window the held one is left, and coming back enters it again.
    /// </summary>
    internal void StatHoverAt(Vector2 frame)
    {
        var target = Held is null && !Blocked && _view is not null ? StatAt(frame) : null;
        if (AnyButtonHeld)
        {
            if (_press.Held is not { Stat: { } held } || target != held)
            {
                if (target is not null || PushButtonAt(frame) is not null || RadioAt(frame) is not null) return;
                target = null;
            }
        }
        if (target == _statHover) return;
        _statHover = target;
        if (target is { } entered) StatRequested?.Invoke(StatRequest(entered.Target, press: false));
    }

    /// <summary>ARC-UI-4289: the member of a doll and bag pair, the hero's or the other party's, under a point of the frame.</summary>
    private AreaWindowButton? RadioAt(Vector2 frame) => HeroToggleAt(frame) is { } hero ? hero ? AreaWindowButton.HeroDoll : AreaWindowButton.HeroBag
        : ToggleAt(frame) is { } party ? party ? AreaWindowButton.PartnerDoll : AreaWindowButton.PartnerBag : null;

    private PressButton? PressButtonAt(Vector2 frame) => RadioAt(frame) is { } radio ? new(null, radio) : StatAt(frame) is { } stat ? new(stat, default)
        : PushButtonAt(frame) is { } push ? new(null, push) : null;

    /// <summary>
    /// A press record on a button (0x538220, 0x573850), the first one or a repeat. A stat hot spot brings the bar to the message mode and shows its lines, with no sound (IW46); a member of a pair that is not chosen is
    /// chosen with the press sound (3000), the chosen one ignores the press (IW48). ARC-UI-5614 (IW49): the arrange, Take all and cycle buttons only play the press sound; they act on the release.
    /// </summary>
    private void PressOn(PressButton button)
    {
        QueueRedraw();
        if (button.Stat is { } stat) { Callable.From(() => StatRequested?.Invoke(StatRequest(stat.Target, press: true))).CallDeferred(); return; }
        if (button.Kind == AreaPressKind.Push) { ButtonSound(button.Button, Arcanum.Presentation.AreaGameBarLayout.PressSound); return; }
        var doll = button.Button is AreaWindowButton.HeroDoll or AreaWindowButton.PartnerDoll;
        var hero = button.Button is AreaWindowButton.HeroDoll or AreaWindowButton.HeroBag;
        if ((hero ? HeroDoll : BodyDoll) == doll) return;
        SoundRequested?.Invoke(Arcanum.Presentation.AreaGameBarLayout.PressSound);
        if (hero) SetHeroDoll(doll); else SetBodyDoll(doll);
    }

    private void ButtonSound(AreaWindowButton button, int sound)
    {
        if (button is AreaWindowButton.CycleLeft or AreaWindowButton.CycleRight && InterfaceRules?.Invoke()?.FollowerCycleButtonsSilent == true) return;
        SoundRequested?.Invoke(sound);
    }

    /// <summary>
    /// ARC-UI-5614 (IW49, 0x573850 subtype 1): the held push button was released over it: the arrange, Take all or cycle button plays the release sound (3001; a cycle button by its rule switch) and acts, once for the whole press; a stat hot spot acted on
    /// the press. An item in hand goes back to its place first (it never left the model), as the original does for a cycle button (0x574FD0); for the others the original leaves it in hand and loses the next lift, a
    /// technical slip fixed in both rule modes.
    /// </summary>
    private void ReleaseOn(PressButton button)
    {
        PutBack();
        _overGamble = false;
        if (button.Stat is not null) return;
        ButtonSound(button.Button, Arcanum.Presentation.AreaGameBarLayout.ReleaseSound);
        // The app re-renders or changes the window: after this input event returns.
        Callable.From(() =>
        {
            switch (button.Button)
            {
                case AreaWindowButton.Arrange: ArrangeRequested?.Invoke(); break;
                case AreaWindowButton.TakeAll: TakeAllRequested?.Invoke(); break;
                case AreaWindowButton.CycleLeft: CycleRequested?.Invoke(0); break;
                case AreaWindowButton.CycleRight: CycleRequested?.Invoke(1); break;
            }
        }).CallDeferred();
    }

    /// <summary>
    /// The polled mouse of a held left press (ledger CHW29): a due repeat presses the held push button again. Under the Original rules, when none is held, it presses the button the pointer was dragged onto, with or without an item in hand;
    /// in Steamwoven a button answers only a press that began on it (ARC-UI-5667). A repeat over an
    /// item lifts nothing (IW44; the original lifts it when the press began on a button, a technical slip not built, ARC-UI-5614).
    /// </summary>
    internal void PollHeld(long now)
    {
        // A window that is hidden or asks a question gets no release: nothing is held in it any more.
        if (!IsVisibleInTree() || Blocked || _view is null) _press.Drop();
        var at = PressButtonAt(_pointer / _scale);
        if (at != _press.Held && InterfaceRules?.Invoke()?.HeldListPressRepeats != true) at = null;
        if (_press.Poll(at, now) is { } button) PressOn(button);
        if (!_press.Down) _polled = false;
    }

    /// <summary>ARC-UI-1120 (BW6): whether the barter window's cycle buttons are drawn: the original barter look on the follower background with both
    /// arts read.</summary>
    internal bool CycleShown => BarterLook && _barter is { } frame && AreaBarterArtLayout.CycleShown(frame.Background)
        && Look!.Art.ContainsKey(AreaBarterArtLayout.CycleLeftArt) && Look.Art.ContainsKey(AreaBarterArtLayout.CycleRightArt);

    /// <summary>ARC-UI-1120: the cycle button a frame point is on (0 left, 1 right), sized by its art; null none or not shown.</summary>
    internal int? CycleAt(Vector2 frame) => CycleShown && Look!.Art[AreaBarterArtLayout.CycleLeftArt] is { } left && Look.Art[AreaBarterArtLayout.CycleRightArt] is { } right
        ? AreaBarterArtLayout.CycleHit(frame.X, frame.Y, (left.GetWidth(), left.GetHeight()), (right.GetWidth(), right.GetHeight())) : null;

    /// <summary>A left press at a point of the frame (the self-test drives it too).</summary>
    internal void PressAt(Vector2 frame)
    {
        _press.Drop();
        PointerTo(frame * _scale);
        QueueRedraw();
        if (_view is null) return;
        // The button system takes the press before the window's handler, in every window mode, under a target cursor and with an item in hand (0x52BDA0, 0x538220).
        var at = PressButtonAt(frame);
        if (_press.Press(at, (long)Time.GetTicksMsec()) is { } pressed) PressOn(pressed);
        if (at is not null || Held is not null) return;
        // ARC-RES-1327 (ledger XR16): the See Contents window (mode 4) is not served by the left press of modes 0 to 3 (0x573850 skips it for modes 4, 5 and 6): nothing is picked, not even by a
        // spell or an item cursor.
        if (Mode == AreaInventoryMode.Contents) return;
        if (TargetPicking)
        {
            // ARC-MAGIC-1336 (0x573850, IW44): the loot window (and the steal window, which the activation closes first) names the item under the pointer by its own layout, the holder's grid and doll
            // and the hero's. The barter window is closed by the activation, so it has no target.
            if (LootLook)
            {
                if (AreaLootArtLayout.Press(_view, LootHit(frame)) is { } lootPicked) Callable.From(() => ItemPicked?.Invoke(lootPicked)).CallDeferred();
                return;
            }
            if (!BarterLook && AreaInventoryDrag.Press(_view, AreaInventoryDrag.HitTest(frame.X, frame.Y)) is { } picked)
                Callable.From(() => ItemPicked?.Invoke(picked)).CallDeferred();
            return;
        }
        // ARC-UI-1765: in the item identify and repair windows nothing is picked up (the left press of 0x573850 serves the inventory modes 8, 10, 11 and 4, IW2): the release on an item
        // is the click (IS3).
        if (ServiceLook) return;
        if (BarterLook)
        {
            Held = AreaBarterArtLayout.Press(_view, BarterHit(frame));
        }
        else if (LootLook)
        {
            Held = AreaLootArtLayout.Press(_view, LootHit(frame));
        }
        else Held = AreaInventoryDrag.Press(_view, AreaInventoryDrag.HitTest(frame.X, frame.Y));
        if (Held is { } taken) ItemLifted?.Invoke(taken.Entity);
        QueueRedraw();
    }

    /// <summary>ARC-UI-052: the loot window's point under <paramref name="frame"/> with the current scroll.</summary>
    private AreaLootHit LootHit(Vector2 frame)
    {
        // ARC-UI-065: the steal window has no Take all button (IW30), so nothing hits it.
        var button = AreaLootArtLayout.TakeAllShown(Mode) ? Look?.Art.GetValueOrDefault(AreaLootArtLayout.TakeAllArt) : null;
        return AreaLootArtLayout.HitTest(frame.X, frame.Y, _lootScroll, button is null ? (0, 0) : (button.GetWidth(), button.GetHeight()), BodyDoll, HeroDoll);
    }

    /// <summary>ARC-UI-064: the barter window's point under <paramref name="frame"/> with the current scroll.</summary>
    internal AreaBarterHit BarterHit(Vector2 frame)
    {
        var box = Look?.Art.GetValueOrDefault(AreaBarterArtLayout.GambleArt);
        return AreaBarterArtLayout.HitTest(frame.X, frame.Y, _lootScroll, box is null ? (0, 0) : (box.GetWidth(), box.GetHeight()), BodyDoll, HeroDoll);
    }

    /// <summary>ARC-UI-052: scrolls the holder's grid by <paramref name="rows"/> within 0..the holder's maximum.</summary>
    internal void ScrollLoot(int rows)
    {
        if (_view is null || BodyDoll) return; // the grid is hidden in the doll view: its scroll stays
        var scroll = Math.Clamp(_lootScroll + rows, 0, ScrollMax(_view));
        if (scroll == _lootScroll) return;
        _lootScroll = scroll; QueueRedraw();
    }

    /// <summary>ARC-UI-025: a right release at a point of the frame: with nothing held, the item under it is offered for use (IW5).</summary>
    internal void RightReleaseAt(Vector2 frame)
    {
        if (Held is not null || _view is null) return;
        // ARC-UI-065: in the loot and steal windows the right release moves the item under it to the other side (IW36): a take, or in the
        // steal window a theft or a plant attempt; ARC-UI-064: in the barter window a buy or a sale. ARC-UI-052: it uses an item only in the
        // player's own window (mode 0, IW5).
        // ARC-MAGIC-1337 (ledger IW44b): the original's right-release code (0x573850, subtype 3) never asks which interface mode is on top, so with the spell or
        // item cursor over the window an item under the pointer is used or moved as with no cursor, and the cursor stays. A release on no item is not read
        // (the unconsumed event may reach the game view's cancel, VC58): it keeps the project's cancel of the cursor.
        void NoItem() { if (TargetPicking) Callable.From(() => PickCancelled?.Invoke()).CallDeferred(); }
        // ARC-UI-1765: the right release is the inventory modes' (IW36, modes 0 to 3); the service windows (5 and 6) ignore it.
        if (ServiceLook) { NoItem(); return; }
        if (BarterLook)
        {
            if (AreaBarterArtLayout.RightRelease(_view, BarterHit(frame)) is { } trade)
            {
                Remember(null);
                Callable.From(() => DropRequested?.Invoke(trade with { Quick = true })).CallDeferred();
            }
            else NoItem();
            return;
        }
        if (LootLook)
        {
            if (AreaLootArtLayout.RightRelease(_view, LootHit(frame), Mode) is { } drop) { ForgetPlaced(drop); Callable.From(() => DropRequested?.Invoke(drop with { Quick = true })).CallDeferred(); }
            else NoItem();
            return;
        }
        if (AreaInventoryDrag.Press(_view, AreaInventoryDrag.HitTest(frame.X, frame.Y)) is not { } item) { NoItem(); return; }
        Callable.From(() => UseRequested?.Invoke(item)).CallDeferred();
    }

    /// <summary>The frame point of an icon's centre (for the self-test).</summary>
    internal static Vector2 IconCentre(AreaInventoryIcon icon) => new(AreaInventoryDrag.IconX + AreaInventoryDrag.IconWidth / 2,
        (icon == AreaInventoryIcon.Drop ? AreaInventoryDrag.DropIconY : AreaInventoryDrag.UseIconY) + AreaInventoryDrag.IconHeight / 2);

    /// <summary>
    /// ARC-UI-2071 (ledger DH10, IW34, IS3): the left release of the dialog reply press that opened this window, a release no press of this window began. The original's window
    /// handler takes it as any release: the round view's square first (the window closes), else an item of the identify or repair window is quoted or paid for as a click on it.
    /// A Godot control gets a release only from its own press, so the app hands this one in (screen point); the diagnostic list has neither.
    /// </summary>
    internal void LoneRelease(Vector2 screen)
    {
        var frame = GetGlobalTransformWithCanvas().AffineInverse() * screen / _scale;
        if (Look is not null && !_menuUp && AreaInventoryHole.Contains(LookMode, frame.X, frame.Y)) { ReleaseAt(frame); return; }
        if (ServiceLook && _view is { } view && AreaServiceArtLayout.ItemAt(view, frame.X, frame.Y) is { } entity) Callable.From(() => ServiceItemReleased?.Invoke(entity, true)).CallDeferred();
    }

    /// <summary>A left release at a point of the frame: the held item's drop, then the cursor is empty.</summary>
    internal void ReleaseAt(Vector2 frame)
    {
        // ARC-UI-3370: the released button shows its state under the pointer again.
        PointerTo(frame * _scale);
        QueueRedraw();
        // Over the held push button the button system takes the release; elsewhere it lets the button go and the window gets the release, wherever the press began (0x538220).
        if (_press.Release(PressButtonAt(frame)) is { } released) { ReleaseOn(released); return; }
        // ARC-UI-054: a release in the round view closes the window (0x574559, IW34); ARC-UI-060: by the window's mode, a held item goes
        // back first outside the own window. ARC-UI-063: in the own window a held item released there is the map drop of IW18: the app
        // lifts it onto the game cursor and closes the window, or puts it back.
        if (Look is not null && !_menuUp && AreaInventoryHole.Contains(LookMode, frame.X, frame.Y))
        {
            var release = AreaInventoryHole.Release(LookMode, Held is not null);
            var lifted = Held;
            if (release == AreaRoundViewRelease.MapDrop) Hold(null); else PutBack();
            if (release == AreaRoundViewRelease.MapDrop) Callable.From(() => MapDropRequested?.Invoke(lifted!)).CallDeferred();
            else Callable.From(() => HoleReleased?.Invoke()).CallDeferred();
            return;
        }
        // The left release of modes 5 and 6 (0x574605): with nothing held, the item under it is quoted and paid for, wherever the press began.
        if (Held is null && ServiceLook && _view is { } service && AreaServiceArtLayout.ItemAt(service, frame.X, frame.Y) is { } entity)
            Callable.From(() => ServiceItemReleased?.Invoke(entity, false)).CallDeferred();
        if (Held is not { } held) return;
        Held = null;
        _overGamble = false;
        // A drop on a grid or a doll slot of either side ends the rest (0x575200 and 0x575360 zero 0x681458): the next one is quoted anew on the same item too, and the drop's
        // text stays over no item. The bet box, the drop and use boxes and a release outside do not.
        if (BarterLook && BarterHit(frame) is { Gamble: false } place && (place.Cell ?? place.Location ?? (int?)place.Slot) is not null) Remember(null);
        var drop = BarterLook ? AreaBarterArtLayout.Release(held, BarterHit(frame)) : LootLook ? AreaLootArtLayout.Release(held, LootHit(frame), Mode)
            : AreaInventoryDrag.Release(held, AreaInventoryDrag.HitTest(frame.X, frame.Y));
        ForgetPlaced(drop);
        QueueRedraw();
        // The app re-renders the window, which may put an occupant on the cursor: after this input event returns.
        Callable.From(() => DropRequested?.Invoke(drop)).CallDeferred();
    }

    /// <summary>
    /// ARC-UI-1740 (BW3, 0x573E67..0x573F1C): the pointer moved with an item held: entering the bet box asks the host's gate once (<see cref="GambleEntered"/>), which
    /// sets the art 344 or 346 through <see cref="SetGambleGate"/>; moving out sets the resting art 345 again.
    /// </summary>
    private void TrackGamble() => TrackGambleAt(_pointer / _scale);

    internal void TrackGambleAt(Vector2 frame)
    {
        var over = BarterLook && Held is not null && BarterHit(frame).Gamble;
        if (over == _overGamble) return;
        _overGamble = over;
        if (over) { _gambleGate = false; GambleEntered?.Invoke(Held!); }
        QueueRedraw();
    }

    /// <summary>ARC-UI-1740: the host's answer to <see cref="GambleEntered"/>: the gate passed (art 344) or refused the item (art 346).</summary>
    internal void SetGambleGate(bool passes) { _gambleGate = passes; QueueRedraw(); }

    /// <summary>ARC-UI-1740: the bet box's art number now (for the self-test): 345 at rest, 344 or 346 with an item held over it.</summary>
    internal int GambleArtNow => AreaBarterArtLayout.GambleBoxArt(_overGamble && Held is not null, _gambleGate);

    /// <summary>The frame point of a grid cell's centre or of a wear slot's centre (for the self-test).</summary>
    internal static Vector2 CellCentre(int cell) => new(AreaInventoryDrag.GridX + (cell % 10 + .5f) * AreaInventoryDrag.CellPixels,
        AreaInventoryDrag.GridY + (cell / 10 + .5f) * AreaInventoryDrag.CellPixels);

    internal static Vector2 SlotCentre(EquipmentSlot slot)
    {
        var rect = AreaInventoryDrag.SlotRects[slot];
        return new(rect.X + rect.Width / 2, rect.Y + rect.Height / 2);
    }

    // ARC-UI-2795: the windows' texts are the original's art fonts. The frame's draw collects them as runs (placed in the frame's scaled pixels) and a child layer, which
    // has the art text draw's premultiplied material (the frame's own draws are not all opaque), draws them over the frame in the same redraw.
    private readonly List<TextRun> _runs = [];
    private TextLayer? _textLayer;
    private readonly record struct TextRun(AreaArtFontFace Face, IReadOnlyList<(int X, AreaArtGlyph Glyph)> Glyphs, int X, int Y, AreaArtTextBlend Blend);

    private sealed partial class TextLayer : Control
    {
        private TextRun[] _shown = [];
        private float _textScale = 1;

        public TextLayer()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            SetAnchorsPreset(LayoutPreset.FullRect);
            AreaArtTextDraw.Prepare(this);
        }

        public override void _Draw()
        {
            foreach (var run in _shown) AreaArtTextDraw.Glyphs(this, run.Face, run.Glyphs, run.X, run.Y, (255, 255, 255), run.Blend, scale: _textScale);
        }

        internal void Set(IReadOnlyList<TextRun> runs, float scale)
        {
            if (runs.Count == 0 && _shown.Length == 0) return;
            (_shown, _textScale) = ([.. runs], scale);
            QueueRedraw();
        }
    }

    /// <summary>One line of <paramref name="face"/> text in <paramref name="rect"/> (the original's pixels) at the frame's scale: left, centred or right in its width and
    /// centred in its height unless <paramref name="middle"/> is false (PROJECT: the exe's anchors are not read). White, as the original's fonts of these windows.</summary>
    private void Line(AreaArtFontFace? face, string text, (int X, int Y, int Width, int Height) rect, AreaArtLabel.Alignment align = AreaArtLabel.Alignment.Left,
        bool middle = true, AreaArtTextBlend blend = AreaArtTextBlend.Coverage)
    {
        if (face is null || text.Length == 0) return;
        var width = face.Font.Measure(text).Width;
        var x = align switch { AreaArtLabel.Alignment.Right => rect.Width - width, AreaArtLabel.Alignment.Centre => (rect.Width - width) / 2, _ => 0 };
        var y = middle ? (rect.Height - AreaTextFontLayout.LineHeight(face.Frames)) / 2 : 0;
        _runs.Add(new(face, face.Font.Layout(text), (int)MathF.Round((rect.X + Math.Max(0, x)) * _scale), (int)MathF.Round((rect.Y + y) * _scale), blend));
    }

    /// <summary>A text broken at <paramref name="rect"/>'s width and drawn from its top left, as many lines as its height takes (the message window's text draw, MW26).</summary>
    private void Block(AreaArtFontFace? face, string text, (int X, int Y, int Width, int Height) rect)
    {
        if (face is null || text.Length == 0) return;
        foreach (var line in AreaTextFontLayout.Place(face.Font, AreaTextFontLayout.LineHeight(face.Frames), rect, text).Lines)
            (_holding ? _heldRuns : _runs).Add(new(face, line.Glyphs, (int)MathF.Round((rect.X + line.X) * _scale), (int)MathF.Round((rect.Y + line.Y) * _scale), AreaArtTextBlend.Coverage));
    }

    public override void _Draw()
    {
        _runs.Clear(); _heldRuns.Clear();
        _ringItems.Clear(); _flatItems.Clear(); _heldPaints.Clear(); _holding = false; _fills.Clear(); _onFillPaints.Clear(); _onFill = false;
        _lensRing.Clear(); MinimumStrengthForSelfTest = null;
        DrawFrame();
        _flatFaces.Show(_flatItems);
        _rings.Show(_ringItems);
        _heldCanvas.Follow(this);
        _heldLayer.TextureFilter = AreaPointerLayer.FilterOf(this);
        _heldLayer.Set(_heldPaints);
        _fillLayer.Set(_fills);
        _onFillLayer.Set(_onFillPaints);
        _heldTexts.Set(_heldRuns, _scale);
        _textLayer?.Set(_runs, _scale);
    }

    // ARC-UI-3347: the small ringed buttons draw from the kit through the round-part layer (their cut and shadow); the item on the cursor is drawn over them.
    internal readonly AreaKitRoundPartsLayer _rings = new();
    private readonly AreaKitLensRingView _lensRing = new();
    // The item in the hand, with the name of one without a picture, is over the bars too, which lie over the windows. (ARC-UI-6382)
    internal readonly AreaPointerLayer _heldCanvas = new() { Name = "HeldLayer" };
    private readonly PaintLayer _heldLayer = new() { Name = "Held" };
    private readonly TextLayer _heldTexts = new() { Name = "HeldTexts" };
    private readonly List<TextRun> _heldRuns = [];
    private readonly List<AreaKitRoundPartsLayer.Item> _ringItems = [];
    // ARC-UI-5253: the stat buttons 676 and 677 (ARC-UI-5368: and the parchment boxes) draw from the kit in a layer of their own, under the texts (the two ratings overlap them) and the held item.
    internal readonly AreaKitFaceLayer _flatFaces = new();
    private readonly List<AreaKitFaceLayer.Item> _flatItems = [];
    private readonly List<Action<CanvasItem>> _heldPaints = [];
    private bool _holding;
    // The dark red fills and the items that lie on them, which are drawn over the fills. (ARC-UI-6259)
    internal readonly AreaFillLayer _fillLayer = new();
    private readonly PaintLayer _onFillLayer = new() { Name = "OnFill" };
    private readonly List<AreaFillLayer.Fill> _fills = [];
    private readonly List<Action<CanvasItem>> _onFillPaints = [];
    private bool _onFill;

    /// <summary>ARC-UI-3347: true when the button <paramref name="art"/> at (<paramref name="x"/>, <paramref name="y"/>) of the frame takes its kit face of the original frame <paramref name="frame"/> (ARC-UI-3370).</summary>
    private bool Ring(int art, float x, float y, int frame = 0)
    {
        if (!IsInsideTree() || AreaKitRingFaces.Face(art, frame, GetViewportRect().Size) is not { } face || AreaKitRoundPartsLayer.KitItem(art, face, (x, y), _scale) is not { } item) return false;
        _ringItems.Add(item);
        return true;
    }

    /// <summary>The cover of the empty worn slot <paramref name="slot"/>, its corner at (<paramref name="x"/>, <paramref name="y"/>) units, at its own size or stretched to <paramref name="size"/> as the original does in the other party's doll:
    /// the kit's, which holds no grid, so the doll's own lines show through it, or the art without a kit background or the part (ARC-UI-5480). The covers come after all worn pictures (0x5778BE), so over a fill and the weapon on it too.</summary>
    private void SlotCover(AreaInventoryArtLook look, Arcanum.Simulation.Equipment.EquipmentSlot slot, float x, float y, (float Width, float Height)? size = null)
    {
        var art = AreaInventoryArtLayout.Covers[slot];
        var part = SteamwovenKitTable.SlotCovers[art];
        var kit = (_barter is not null ? _kit is not null : LootLook ? KitBackgroundShown : AreaGameBarPanel.KitBackgroundWindow == SteamwovenKitWindow.Inventory) && AreaKitFixtures.Has(part);
        _onFill = _fills.Count > 0;
        if (kit) Paint(canvas => AreaKitFixtures.Draw(canvas, _scale, part, x, y, size));
        else if (look.Art.GetValueOrDefault(art) is { } cover)
            Paint(canvas => canvas.DrawTextureRect(cover, new Rect2(x * _scale, y * _scale, (size?.Width ?? cover.GetWidth()) * _scale, (size?.Height ?? cover.GetHeight()) * _scale), false));
        _onFill = false;
    }

    /// <summary>ARC-UI-5253: true when the picture <paramref name="art"/> in <paramref name="place"/> takes its flat kit face (the stat buttons; ARC-UI-5368: the parchment Use, Drop and Gamble boxes).</summary>
    private bool Flat(int art, int frame, Rect2 place)
    {
        if (!IsInsideTree() || AreaKitFlatFaces.Item(art, frame, place, this) is not { } item) return false;
        _flatItems.Add(item);
        return true;
    }

    /// <summary>ARC-UI-3296: the lens's ring over the round view: the kit's part once, else the lens art.</summary>
    private void LensRing(int art, float x, float y, Action<int, float, float> drawArt)
    {
        if (_lensRing.Show(art, x, y, _scale)) return;
        _lensRing.UseArt();
        drawArt(art, x, y);
    }

    // The colour a grid item's picture is multiplied by (ledger R5763-1), with HD on too (the pack holds no picture of a broken item, as the original has none).
    private static Color ItemTint(bool broken) => broken
        ? new(AreaInventoryArtLayout.BrokenTint.Red / 255f, AreaInventoryArtLayout.BrokenTint.Green / 255f, AreaInventoryArtLayout.BrokenTint.Blue / 255f) : Colors.White;

    // Whether a slot of a doll shows an item: a held one leaves its slot to the cover.
    private bool Wears(IEnumerable<AreaDollSlot> doll, Arcanum.Simulation.Equipment.EquipmentSlot slot) => doll.FirstOrDefault(entry => entry.Slot == slot)?.Entity is { } worn && worn != Held?.Entity;

    // The line with the minimum strength on a too heavy weapon's picture, in the font of the window's weight lines; none on a weapon without a picture. (ledger R6331-1)
    private void MinimumStrengthLine(AreaInventoryArtLook look, string weapon, Arcanum.Session.SessionDollRatings ratings, Func<int, int, int, (int X, int Y, int Width, int Height)> place)
    {
        if (look.Fonts?.Text is not { } face || look.Worn(weapon) is not { } picture) return;
        MinimumStrengthForSelfTest = (look.Texts.MinimumStrength(ratings.WeaponMinimumStrength), place(picture.GetWidth(), picture.GetHeight(), AreaTextFontLayout.LineHeight(face.Frames)));
        Block(face, MinimumStrengthForSelfTest.Value.Text, MinimumStrengthForSelfTest.Value.Place);
    }

    /// <summary>The line of the last draw with its place in units, null when no weapon was too heavy.</summary>
    internal (string Text, (int X, int Y, int Width, int Height) Place)? MinimumStrengthForSelfTest { get; private set; }

    private void AddFill(Rect2 rect, (int Red, int Green, int Blue) colour) => _fills.Add(new(rect, colour));

    // A draw of the frame, or of an item on its fill, or of the held item on the pointer's layer.
    private void Paint(Action<CanvasItem> paint)
    {
        if (_onFill) _onFillPaints.Add(paint);
        else if (_holding) _heldPaints.Add(paint);
        else paint(this);
    }

    /// <summary>ARC-UI-3347: the draws recorded by the frame, made in this node's own draw (on the pointer's layer, with the frame's filter).</summary>
    private sealed partial class PaintLayer : Control
    {
        private Action<CanvasItem>[] _paints = [];

        public PaintLayer()
        {
            MouseFilter = MouseFilterEnum.Ignore;
        }

        internal void Set(IReadOnlyList<Action<CanvasItem>> paints)
        {
            if (paints.Count == 0 && _paints.Length == 0) return;
            _paints = [.. paints];
            QueueRedraw();
        }

        public override void _Draw()
        {
            foreach (var paint in _paints) paint(this);
        }
    }

    private void DrawFrame()
    {
        _buttonsDrawn.Clear();
        if (LootLook || BarterLook) { DrawLoot(Look!); return; }
        if (Look is { } look) { DrawOriginal(look); return; }
        var line = new Color(.35f, .4f, .45f);
        // ARC-UI-3136: the diagnostic look's labels are the original's art font (text font 229) in white, or nothing without the font; never Godot's default font.
        var face = AreaFallbackLook.Fonts?.Invoke()?.Text;
        Rect2 Scaled(float x, float y, float w, float h) => new(x * _scale, y * _scale, w * _scale, h * _scale);
        void Label(Rect2 rect, string label) =>
            Block(face, label, ((int)MathF.Round(rect.Position.X / _scale) + 2, (int)MathF.Round(rect.Position.Y / _scale) + 1, Math.Max(1, (int)(rect.Size.X / _scale) - 4), Math.Max(1, (int)(rect.Size.Y / _scale) - 2)));
        foreach (var (slot, r) in AreaInventoryDrag.SlotRects)
        {
            var rect = Scaled(r.X, r.Y, r.Width, r.Height);
            var worn = _view?.Doll.FirstOrDefault(entry => entry.Slot == slot);
            var shown = worn?.Entity is { } entity && entity != Held?.Entity;
            DrawRect(rect, shown ? new Color(.25f, .22f, .14f) : new Color(.1f, .11f, .14f));
            DrawRect(rect, line, false);
            Label(rect, shown ? worn!.Name ?? "?" : AreaInventoryHost.SlotName(slot));
        }
        foreach (var (icon, y) in new[] { (AreaInventoryIcon.Drop, AreaInventoryDrag.DropIconY), (AreaInventoryIcon.Use, AreaInventoryDrag.UseIconY) })
        {
            var rect = Scaled(AreaInventoryDrag.IconX, y, AreaInventoryDrag.IconWidth, AreaInventoryDrag.IconHeight);
            DrawRect(rect, new Color(.16f, .14f, .1f));
            DrawRect(rect, line, false);
            Label(rect, icon.ToString());
        }
        var grid = Scaled(AreaInventoryDrag.GridX, AreaInventoryDrag.GridY, AreaInventoryDrag.GridRight - AreaInventoryDrag.GridX,
            AreaInventoryDrag.GridBottom - AreaInventoryDrag.GridY);
        DrawRect(grid, new Color(.08f, .09f, .12f));
        for (var column = 0; column <= 10; column++)
            DrawLine(new(grid.Position.X + column * AreaInventoryDrag.CellPixels * _scale, grid.Position.Y), new(grid.Position.X + column * AreaInventoryDrag.CellPixels * _scale, grid.End.Y), line);
        for (var row = 0; row <= 12; row++)
            DrawLine(new(grid.Position.X, grid.Position.Y + row * AreaInventoryDrag.CellPixels * _scale), new(grid.End.X, grid.Position.Y + row * AreaInventoryDrag.CellPixels * _scale), line);
        if (_view is null) return;
        foreach (var item in _view.Grid)
        {
            // The held item stays in its place but is not drawn there (the original's item flag 0x10, IW2).
            if (item.Entity == Held?.Entity || item.Entity == HiddenEntity) continue;
            var rect = Item(item).Grow(-2 * _scale);
            DrawRect(rect, new Color(.2f, .3f, .38f));
            DrawRect(rect, new Color(.5f, .65f, .75f), false);
            Label(rect, item.Name);
        }
        if (Held is { } held)
        {
            var name = _view.Grid.FirstOrDefault(item => item.Entity == held.Entity)?.Name ?? _view.Doll.FirstOrDefault(slot => slot.Entity == held.Entity)?.Name ?? "?";
            var placed = _view.Grid.FirstOrDefault(item => item.Entity == held.Entity);
            var (w, h) = placed is null ? (1, 1) : (placed.Width, placed.Height);
            var cell = AreaInventoryDrag.CellPixels * _scale;
            var origin = _pointer - new Vector2(held.Offset % 10 + .5f, held.Offset / 10 + .5f) * cell;
            var rect = new Rect2(origin, new Vector2(w, h) * cell);
            DrawRect(rect, new Color(.45f, .38f, .18f, .85f));
            DrawRect(rect, new Color(1f, .85f, .55f), false);
            Label(rect, name);
        }

        Rect2 Item(AreaGridItem item) => Scaled(AreaInventoryDrag.GridX + item.Slot % 10 * AreaInventoryDrag.CellPixels,
            AreaInventoryDrag.GridY + item.Slot / 10 * AreaInventoryDrag.CellPixels, item.Width * AreaInventoryDrag.CellPixels, item.Height * AreaInventoryDrag.CellPixels);
    }

    // ARC-UI-051: the redraw's mode-0 order (0x576520): the doll and pack arts, the three lines, the counts, the boxes, the grid items, the
    // worn items and the empty slots' covers; then the held item on the cursor.
    private void DrawOriginal(AreaInventoryArtLook look)
    {
        ClaimScale(look);
        Rect2 Scaled(float x, float y, float w, float h) => new(x * _scale, y * _scale, w * _scale, h * _scale);
        void Art(int number, float x, float y)
        {
            if (look.Art.GetValueOrDefault(number) is not { } texture || Ring(number, x, y)) return;
            var place = Scaled(x, y, texture.GetWidth(), texture.GetHeight());
            if (!Flat(number, 0, place)) DrawTextureRect(texture, place, false);
        }
        void Item(Texture2D? texture, (float X, float Y, float Width, float Height) rect, Vector2? origin = null, string? name = null, bool broken = false)
        {
            if (texture is null)
            {
                // An item whose art does not read keeps the diagnostic look: a framed box with its name.
                var box = (origin is { } start ? new Rect2(start, new Vector2(rect.Width, rect.Height) * _scale) : Scaled(rect.X, rect.Y, rect.Width, rect.Height)).Grow(-2 * _scale);
                Paint(canvas => canvas.DrawRect(box, new Color(.2f, .3f, .38f, .85f)));
                Paint(canvas => canvas.DrawRect(box, new Color(.5f, .65f, .75f), false));
                // ARC-UI-3136: the name in the original's art font (text font 229), nothing without the font; never Godot's default font.
                if (name is not null) Block(look.Fonts?.Text, name, ((int)MathF.Round(box.Position.X / _scale) + 2, (int)MathF.Round(box.Position.Y / _scale) + 1, Math.Max(1, (int)(box.Size.X / _scale) - 4), Math.Max(1, (int)(box.Size.Y / _scale) - 2)));
                return;
            }
            var (x, y, w, h) = AreaInventoryArtLayout.Place(rect, texture.GetWidth(), texture.GetHeight());
            var placed = origin is { } at ? new Rect2(at + new Vector2(x - rect.X, y - rect.Y) * _scale, new Vector2(w, h) * _scale) : Scaled(x, y, w, h);
            Paint(canvas =>
            {
                ItemPictures.DrawnBy(canvas, texture, placed.Size.X / texture.GetWidth());
                canvas.DrawTextureRect(texture, placed, false, ItemTint(broken));
                if (AreaSourceProbe.On) AreaSourceProbe.Texture(canvas, placed, texture);
            });
        }
        // ARC-UI-3037: over the kit's background (the paper doll and the pack, also of the identify and repair windows) the window draws neither of its own background arts; the view window's art, items and text stay.
        if (AreaGameBarPanel.KitBackgroundWindow != SteamwovenKitWindow.Inventory)
        {
            Background(look, AreaInventoryArtLayout.DollArt, AreaInventoryMode.Own);
            Art(AreaInventoryArtLayout.PackArt, AreaInventoryArtLayout.PackX, 0);
        }
        else AreaKitStandIns.Inventory(this, _scale);
        // ARC-UI-054: the view window's art over the round view (0x551080 draws it after the copy, IW33).
        var (holeX, holeY) = AreaInventoryHole.Corner(AreaInventoryMode.Own);
        LensRing(AreaInventoryHole.Art(AreaInventoryMode.Own), holeX, holeY, Art);
        var fonts = look.Fonts;
        if (_view is null) return;
        // ARC-UI-1765 (0x576520 modes 5 and 6): the NPC's image at half its size, then its quote line in its rectangle; the weight lines are mode 0's alone (IW24) and the boxes are not made (IW19).
        var service = ServiceLook ? _service : null;
        if (service is not null)
        {
            // ARC-UI-1908 (0x576520 modes 5 and 6): a portrait is drawn by 0x4CE680 forced to 32 by 32 at the corner (the art is halved); PROJECT: a portrait file that did not read leaves the halved art.
            if (service.Portrait is { } portraitId && PortraitTextures?.Invoke(portraitId) is { } portrait)
            {
                var (ix, iy, iw, ih) = AreaServiceArtLayout.PortraitRect;
                DrawTextureRect(portrait, Scaled(ix, iy, iw, ih), false);
            }
            else if (service.Image is { } image && look.Art.GetValueOrDefault(image) is { } picture)
            {
                var (ix, iy, iw, ih) = AreaServiceArtLayout.ImageRect(picture.GetWidth(), picture.GetHeight());
                if (picture is HdInterfaceTexture halved) halved.HalfSize = true;
                DrawTextureRect(picture, Scaled(ix, iy, iw, ih), false);
            }
            // ARC-UI-2795 (exe 0x576520): the quote line is font 0x682C74 (art 229, white).
            if (service.Quote.Length > 0) Block(fonts?.Text, service.Quote, AreaServiceArtLayout.QuoteLine);
        }
        else
        {
            var lines = look.Texts.Lines(_view.Carry, _view.Speed);
            for (var i = 0; i < lines.Count; i++) Line(fonts?.Text, lines[i], AreaInventoryArtLayout.Lines[i]);
        }
        var counts = new[] { _view.Gold }.Concat(Enumerable.Range(0, 4).Select(type => type < _view.Ammo.Count ? _view.Ammo[type] : 0)).ToArray();
        for (var i = 0; i < counts.Length; i++)
            Line(fonts?.Bar, counts[i].ToString(System.Globalization.CultureInfo.InvariantCulture), AreaInventoryArtLayout.Counts[i], blend: AreaArtTextBlend.Additive);
        var over = Held is null ? null : AreaInventoryDrag.HitTest(_pointer.X / _scale, _pointer.Y / _scale).Icon;
        foreach (var icon in service is not null ? Array.Empty<AreaInventoryIcon>() : new[] { AreaInventoryIcon.Use, AreaInventoryIcon.Drop })
        {
            var (x, y) = AreaInventoryArtLayout.Box(icon);
            Art(AreaInventoryArtLayout.BoxArt(icon, over == icon), x, y);
        }
        // ARC-UI-1267 (IW25, IW41): the hero's damage and armour ratings (0x464630, 0x464700) under the doll, in the rectangles of 0x5CAEF8 and 0x5CAF08: the first ends at the
        // right edge of its rectangle, the second starts at the left edge of its (PROJECT: the text's top sits on the rectangle's top, F0 for the original's vertical anchor).
        if (_view.HeroRatings is { } ratings)
        {
            // ARC-UI-2795: the PC's two ratings are font 0x681390 (art 486, white).
            Line(fonts?.Rating, ratings.Damage.ToString(System.Globalization.CultureInfo.InvariantCulture), AreaInventoryArtLayout.DamageRatingBox, AreaArtLabel.Alignment.Right, middle: false);
            Line(fonts?.Rating, ratings.Armour.ToString(System.Globalization.CultureInfo.InvariantCulture), AreaInventoryArtLayout.ArmourRatingBox, AreaArtLabel.Alignment.Left, middle: false);
        }
        // ARC-DEV-339: the arrange button (ARC-UI-3370: every button here takes the frame of its state).
        DrawButton(look, AreaWindowButton.Arrange, AreaInventoryArtLayout.ArrangeButton.X, AreaInventoryArtLayout.ArrangeButton.Y);
        // ARC-UI-1924 (IW46): the hot spots' art buttons 676 and 677 beside the damage and armour numbers (visible in the windows of modes 0, 5 and 6).
        foreach (var weapon in new[] { true, false })
        {
            var (bx, by) = AreaStatHotSpots.ArtButton(AreaInventoryMode.Own, weapon);
            DrawButton(look, weapon ? AreaWindowButton.StatWeapon : AreaWindowButton.StatArmour, bx, by);
        }
        foreach (var item in _view.Grid)
        {
            // The held item stays in its place but is not drawn there (the original's item flag 0x10, IW2).
            if (item.Entity == Held?.Entity || item.Entity == HiddenEntity) continue;
            _onFill = FillRemembered(_view, item.Entity);
            Item(look.ItemArt(item.Entity), (AreaInventoryDrag.GridX + item.Slot % 10 * AreaInventoryDrag.CellPixels,
                AreaInventoryDrag.GridY + item.Slot / 10 * AreaInventoryDrag.CellPixels, item.Width * AreaInventoryDrag.CellPixels, item.Height * AreaInventoryDrag.CellPixels),
                name: item.Name, broken: item.Broken);
            _onFill = false;
        }
        foreach (var (slot, rect) in AreaInventoryDrag.SlotRects)
        {
            // A held worn item leaves its slot to the cover, as an empty one (0x5772B4 skips it, 0x577851 covers every unmarked slot).
            var entry = _view.Doll.FirstOrDefault(entry => entry.Slot == slot);
            // ARC-UI-1267 (IW43): the weapon's slot is filled dark red first when the weapon needs more strength than the hero has (0x465E90); the item is drawn on the fill.
            if (slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon && entry?.Entity is { } wielded && wielded != Held?.Entity && _view.HeroRatings is { WeaponTooHeavy: true })
            {
                AddFill(Scaled(rect.X, rect.Y, rect.Width, rect.Height), AreaLootArtLayout.TooHeavyFill);
                _onFill = true;
            }
            if (entry?.Entity is { } worn && worn != Held?.Entity) Item(look.Worn(worn), rect, name: entry.Name ?? "?");
            if (_onFill) MinimumStrengthLine(look, entry!.Entity!, _view.HeroRatings!, (width, height, line) => AreaTooHeavyLine.OwnSize(AreaInventoryArtLayout.Place(rect, width, height), line));
            _onFill = false;
        }
        foreach (var (slot, rect) in AreaInventoryDrag.SlotRects)
            if (!Wears(_view.Doll, slot)) SlotCover(look, slot, rect.X, rect.Y);
        if (Held is { } held)
        {
            var placed = _view.Grid.FirstOrDefault(item => item.Entity == held.Entity);
            var texture = look.ItemArt(held.Entity);
            // ARC-UI-055: a worn item on the cursor takes its art's cells (0x461780), as it will in the grid.
            var (w, h) = placed is not null ? (placed.Width, placed.Height)
                : texture is not null ? Arcanum.Simulation.Items.InventoryGridRules.CellsOf(((uint)texture.GetWidth(), (uint)texture.GetHeight())) : (1, 1);
            var cell = AreaInventoryDrag.CellPixels * _scale;
            var origin = _pointer - new Vector2(held.Offset % 10 + .5f, held.Offset / 10 + .5f) * cell;
            var name = placed?.Name ?? _view.Doll.FirstOrDefault(slot => slot.Entity == held.Entity)?.Name ?? "?";
            _holding = true;
            Item(texture, (0, 0, w * AreaInventoryDrag.CellPixels, h * AreaInventoryDrag.CellPixels), origin, name);
        }
    }

    // ARC-UI-052: the redraw's order in the loot mode (0x576520): the loot and pack arts, the holder's image, the counts, the boxes, the hero's
    // grid items (no doll, no weight lines), the holder's grid items clipped to its shown rows; then the Take all button and the held item.
    // ARC-UI-064: the barter mode the same way with its background, the merchant's name and quote line after its image, the gamble box after
    // the drop and use boxes, the shown grid from y 168 (7 rows) and no Take all button.
    private void DrawLoot(AreaInventoryArtLook look)
    {
        ClaimScale(look);
        var view = _view!;
        var barter = BarterLook ? _barter : null;
        Rect2 Scaled(float x, float y, float w, float h) => new(x * _scale, y * _scale, w * _scale, h * _scale);
        // ARC-UI-3032: over the kit's background the loot window draws no background art of its own and the doll covers come from the kit when the set has them (the original art otherwise).
        var kit = KitBackgroundShown;
        var coversFromKit = new List<int>();
        // ARC-UI-5442, ARC-UI-5452: a kit cover, cut on the right and at the top where the original's art ends (the texture keeps its scale and its place).
        void Cover(int number, Texture2D texture, float x, float y, double width, double height)
        {
            var (shown, skip) = (SteamwovenKitTable.CoverWidth(number, x, width), SteamwovenKitTable.CoverSkip(number, y));
            var box = new Rect2(x, (float)(y + skip), (float)shown, (float)(height - skip));
            var place = Scaled(box.Position.X, box.Position.Y, box.Size.X, box.Size.Y);
            if (shown >= width && skip <= 0) DrawTextureRect(texture, place, false);
            else
            {
                var top = texture.GetHeight() * skip / height;
                DrawTextureRectRegion(texture, place, new Rect2(0, (float)top, (float)(texture.GetWidth() * shown / width), (float)(texture.GetHeight() - top)));
            }
            if (AreaSourceProbe.On) AreaSourceProbe.Texture(this, place, texture);
            CoversForSelfTest[number] = box;
        }
        void Art(int number, float x, float y)
        {
            if (kit && AreaGameBarPanel.KitCover(number) is { } cover)
            {
                Cover(number, cover.Texture, x, y, cover.Width, cover.Height);
                coversFromKit.Add(number);
                return;
            }
            if (look.Art.GetValueOrDefault(number) is not { } texture || Ring(number, x, y)) return;
            var place = Scaled(x, y, texture.GetWidth(), texture.GetHeight());
            if (!Flat(number, 0, place)) DrawTextureRect(texture, place, false);
        }
        // An item's art centred in its rectangle (scaled down when larger) and cut to the band from clipTop to clipBottom of the frame.
        void Item(Texture2D? texture, (float X, float Y, float Width, float Height) rect, string name, float clipTop = float.MinValue, float clipBottom = float.MaxValue, bool broken = false)
        {
            var (top, bottom) = (Math.Max(rect.Y, clipTop), Math.Min(rect.Y + rect.Height, clipBottom));
            if (bottom <= top) return;
            if (texture is null)
            {
                // An item whose art does not read keeps the diagnostic look: a framed box with its name.
                var box = Scaled(rect.X, top, rect.Width, bottom - top).Grow(-2 * _scale);
                Paint(canvas => canvas.DrawRect(box, new Color(.2f, .3f, .38f, .85f)));
                Paint(canvas => canvas.DrawRect(box, new Color(.5f, .65f, .75f), false));
                // ARC-UI-3136: the name in the original's art font (text font 229), nothing without the font or where the scroll clips the box; never Godot's default font.
                if (top == rect.Y && bottom == rect.Y + rect.Height) Block(look.Fonts?.Text, name, ((int)MathF.Round(box.Position.X / _scale) + 2, (int)MathF.Round(box.Position.Y / _scale) + 1, Math.Max(1, (int)(box.Size.X / _scale) - 4), Math.Max(1, (int)(box.Size.Y / _scale) - 2)));
                return;
            }
            var (x, y, w, h) = AreaInventoryArtLayout.Place(rect, texture.GetWidth(), texture.GetHeight());
            var (from, to) = (Math.Max(y, clipTop), Math.Min(y + h, clipBottom));
            if (to <= from) return;
            var ratio = texture.GetHeight() / h;
            Paint(canvas =>
            {
                ItemPictures.DrawnBy(canvas, texture, w * _scale / texture.GetWidth());
                canvas.DrawTextureRectRegion(texture, Scaled(x, from, w, to - from), new Rect2(0, (from - y) * ratio, texture.GetWidth(), (to - from) * ratio), ItemTint(broken));
                if (AreaSourceProbe.On) AreaSourceProbe.Texture(canvas, Scaled(x, from, w, to - from), texture);
            });
        }
        // ARC-UI-3033: over a complete kit background of the barter window the frame's own background art (the merchant's side, and the hero's inventory below) is not drawn; the loot window's kit (ARC-UI-3032) is the bool above.
        var barterKit = _kit;
        void Overlay(int number, AreaKitOverlay overlay, float x, float y) => Cover(number, overlay.Texture, x, y, overlay.UnitWidth, overlay.UnitHeight);
        CoversForSelfTest.Clear();
        _kitDraw = (barterKit is null, barterKit is null, false, false);
        IReadOnlyList<int>? backgrounds = barterKit is not null ? [] : barter is not null ? null : SteamwovenKitComposer.LootBackgroundArts(kit);
        LootDrawForSelfTest = (backgrounds ?? [barter!.Background, AreaInventoryArtLayout.PackArt], coversFromKit);
        // ARC-UI-3358: the fields (pits, grids, count pits and signs, the legend) are drawn over either kit background: the barter backdrop (_kit) or the loot window's (kit), whose arts 234 and 221 are not drawn.
        if (barterKit is not null || kit) KitFields(barter);
        else if (backgrounds is null || backgrounds.Contains(AreaLootArtLayout.LootArt)) Background(look, barter?.Background ?? AreaLootArtLayout.LootArt, LookMode);
        var (holeX, holeY) = AreaInventoryHole.Corner(LookMode);
        if (!_menuUp) LensRing(AreaInventoryHole.Art(LookMode), holeX, holeY, Art);
        // ARC-UI-1908 (0x576520 modes 1-4, IW27): a portrait the image function answers is drawn at its own size at the image's corner by 0x4CE470; PROJECT: a portrait file that
        // did not read leaves the flag-and-race art in its place, so the window is not empty.
        if (view.HolderPortrait is { } portraitId && PortraitTextures?.Invoke(portraitId) is { } portrait)
        {
            var (px, py) = AreaLootArtLayout.Image;
            DrawTextureRect(portrait, Scaled(px, py, portrait.GetWidth(), portrait.GetHeight()), false);
        }
        else if (view.HolderImage is { } image) Art(image, AreaLootArtLayout.Image.X, AreaLootArtLayout.Image.Y);
        var fonts = look.Fonts;
        if (barter is not null)
        {
            // The merchant's name centred on x 215 (0x5766A4..0x57671A) in font 0x682418 (art 27, white) and the quote line below it (0x57687F) in font 0x682C74 (art 229, white; ARC-UI-2795).
            // A name wider than its 200-pixel line is cut with an ellipsis (PROJECT), so it stays centred inside the line.
            if (fonts?.Title is { } titleFace)
                Line(titleFace, AreaSaveListArtLayout.Fit(titleFace.Font, barter.Name, AreaBarterArtLayout.NameLine.Width), AreaBarterArtLayout.NameLine, AreaArtLabel.Alignment.Centre);
            if (barter.Quote.Length > 0) Block(fonts?.Text, barter.Quote, AreaBarterArtLayout.QuoteLine);
        }
        if (backgrounds is null || backgrounds.Contains(AreaInventoryArtLayout.PackArt)) Art(AreaInventoryArtLayout.PackArt, AreaInventoryArtLayout.PackX, 0);
        // ARC-UI-1918 (IW26, 0x576520): with the hero's toggle set the doll cover 341 is drawn over the pack at (361, 0), then the three weight lines in the rectangles of 0x5CAEC8
        // and the two ratings in those of 0x5CAF18 (the own window's lines and ratings, moved).
        var heroDoll = HeroDoll;
        if (heroDoll)
        {
            if (barterKit?.HeroDollCover is { } kitCover) { Overlay(AreaHeroDollToggle.CoverArt, kitCover, AreaHeroDollToggle.Cover.X, AreaHeroDollToggle.Cover.Y); _kitDraw.KitCover = true; }
            else Art(AreaHeroDollToggle.CoverArt, AreaHeroDollToggle.Cover.X, AreaHeroDollToggle.Cover.Y);
            // ARC-UI-5414: the kit's cover is plain wood; the original's (drawn where the set lacks it) holds the frames itself.
            if (_kitDraw.KitCover || coversFromKit.Contains(AreaHeroDollToggle.CoverArt)) AreaKitStandIns.HeroDoll(this, _scale);
            var lines = look.Texts.Lines(view.Carry, view.Speed);
            for (var i = 0; i < lines.Count && lines[i].Length > 0; i++)
            {
                var (lx, ly, lw, lh) = AreaHeroDollToggle.Lines[i];
                Line(fonts?.Text, lines[i], (lx, ly, lw, lh));
            }
            if (view.HeroRatings is { } heroRatings)
            {
                // The damage rating ends at the right edge of its rectangle, the armour rating starts at the left edge of its (as the own window's; PROJECT: the text's top sits on the rectangle's top).
                // ARC-UI-2795: the PC's ratings are font 0x681390 (art 486, white).
                Line(fonts?.Rating, heroRatings.Damage.ToString(System.Globalization.CultureInfo.InvariantCulture), AreaHeroDollToggle.DamageRatingBox, AreaArtLabel.Alignment.Right, middle: false);
                Line(fonts?.Rating, heroRatings.Armour.ToString(System.Globalization.CultureInfo.InvariantCulture), AreaHeroDollToggle.ArmourRatingBox, AreaArtLabel.Alignment.Left, middle: false);
            }
        }
        var counts = new[] { view.Gold }.Concat(Enumerable.Range(0, 4).Select(type => type < view.Ammo.Count ? view.Ammo[type] : 0)).ToArray();
        for (var i = 0; i < counts.Length; i++)
        {
            Line(fonts?.Bar, counts[i].ToString(System.Globalization.CultureInfo.InvariantCulture), AreaInventoryArtLayout.Counts[i], blend: AreaArtTextBlend.Additive);
        }
        var over = Held is null ? null : barter is not null ? BarterHit(_pointer / _scale).Icon : LootHit(_pointer / _scale).Icon;
        // ARC-RES-1327 (XR16): the open turns the drop and use boxes off in modes 4, 5 and 6 (0x5727B0), so the See Contents window draws neither.
        foreach (var icon in Mode == AreaInventoryMode.Contents ? Array.Empty<AreaInventoryIcon>() : new[] { AreaInventoryIcon.Use, AreaInventoryIcon.Drop })
        {
            var (x, y) = AreaInventoryArtLayout.Box(icon);
            Art(barter is not null ? AreaBarterArtLayout.BoxArt(icon, Held, over == icon) : AreaLootArtLayout.BoxArt(icon, Held, over == icon), x, y);
        }
        if (barter is not null) Art(GambleArtNow, AreaBarterArtLayout.GambleBox.X, AreaBarterArtLayout.GambleBox.Y);
        // ARC-UI-1918 (0x576520): the hero's grid items are drawn only while its toggle is clear; with it set the worn items fill the slot rectangles of 0x5CACE8 at full size (PROJECT: scaled
        // down to fit), the weapon's slot dark red first when its weapon is too heavy (IW43), and a cover, at its own size, on the top-left of every slot with no item or whose item is on the cursor.
        foreach (var item in heroDoll ? [] : view.Grid)
        {
            if (item.Entity == Held?.Entity || item.Entity == HiddenEntity) continue;
            _onFill = FillRemembered(view, item.Entity);
            Item(look.ItemArt(item.Entity), (AreaInventoryDrag.GridX + item.Slot % 10 * AreaInventoryDrag.CellPixels,
                AreaInventoryDrag.GridY + item.Slot / 10 * AreaInventoryDrag.CellPixels, item.Width * AreaInventoryDrag.CellPixels, item.Height * AreaInventoryDrag.CellPixels), item.Name, broken: item.Broken);
            _onFill = false;
        }
        if (heroDoll)
        {
            foreach (var (slot, rect) in AreaHeroDollToggle.SlotRects)
            {
                var entry = view.Doll.FirstOrDefault(entry => entry.Slot == slot);
                if (slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon && entry?.Entity is { } wielded && wielded != Held?.Entity && view.HeroRatings is { WeaponTooHeavy: true })
                {
                    AddFill(Scaled(rect.X, rect.Y, rect.Width, rect.Height), AreaLootArtLayout.TooHeavyFill);
                    _onFill = true;
                }
                if (entry?.Entity is { } worn && worn != Held?.Entity) Item(look.Worn(worn), rect, entry.Name ?? "?");
                if (_onFill) MinimumStrengthLine(look, entry!.Entity!, view.HeroRatings!, (width, height, line) => AreaTooHeavyLine.OwnSize(AreaInventoryArtLayout.Place(rect, width, height), line));
                _onFill = false;
            }
            foreach (var (slot, rect) in AreaHeroDollToggle.SlotRects)
                if (!Wears(view.Doll, slot)) SlotCover(look, slot, rect.X, rect.Y);
        }
        var (shownTop, shownBottom) = barter is not null
            ? (AreaBarterArtLayout.GridY, AreaBarterArtLayout.GridY + AreaBarterArtLayout.ShownRows * AreaBarterArtLayout.CellPixels)
            : (AreaLootArtLayout.GridY, AreaLootArtLayout.GridY + AreaLootArtLayout.ShownRows * AreaLootArtLayout.CellPixels);
        // ARC-UI-072 (B30, IW29): the body's doll view replaces the holder's grid: art 349 at (0, 134), each worn item in its slot rectangle at two
        // thirds of its picture's size (WornPlace), and a cover stretched to
        // the rectangle of every empty slot or of the slot whose item is on the cursor. ARC-UI-1121 (IW29, IW41, IW43): the weapon's slot is filled
        // dark red first when the weapon is too heavy for the body (0x465E90), and the body's two ratings (0x464630, 0x464700) are printed under the doll.
        // ARC-UI-1917 (IW29): the barter window's doll view is the same with art 337 at (0, 157), the same nine rectangles (0x5CAD78) and covers.
        var doll = BodyDoll;
        if (doll)
        {
            var (dollX, dollY) = barter is not null ? AreaBarterArtLayout.DollView : AreaLootArtLayout.DollView;
            if (barterKit?.Doll is { } kitDoll) { Overlay(DollArt, kitDoll, dollX, dollY); _kitDraw.KitDoll = true; }
            else Art(DollArt, dollX, dollY);
            // ARC-UI-5444: the kit's cover is plain wood here too; the original's holds the frames itself.
            if (_kitDraw.KitDoll || coversFromKit.Contains(DollArt))
                AreaKitStandIns.PartnerDoll(this, _scale, barter is not null, art => AreaKitFlatFaces.Face(art, SteamwovenKitTable.PartnerDollPictureFrame, GetViewportRect().Size));
            foreach (var (slot, rect) in AreaLootArtLayout.BodySlotRects)
            {
                var entry = view.BodyDoll.FirstOrDefault(entry => entry.Slot == slot);
                if (slot == Arcanum.Simulation.Equipment.EquipmentSlot.Weapon && entry?.Entity is { } wielded && wielded != Held?.Entity && view.BodyRatings is { WeaponTooHeavy: true })
                {
                    AddFill(Scaled(rect.X, rect.Y, rect.Width, rect.Height), AreaLootArtLayout.TooHeavyFill);
                    _onFill = true;
                }
                if (entry?.Entity is { } worn && worn != Held?.Entity)
                    Item(look.Worn(worn), look.Worn(worn) is { } picture ? AreaLootArtLayout.WornPlace(rect, picture.GetWidth(), picture.GetHeight()) : rect, entry.Name ?? "?");
                if (_onFill) MinimumStrengthLine(look, entry!.Entity!, view.BodyRatings!, (width, height, line) => AreaTooHeavyLine.TwoThirds(rect, width, height, line));
                _onFill = false;
            }
            foreach (var (slot, rect) in AreaLootArtLayout.BodySlotRects)
                if (!Wears(view.BodyDoll, slot)) SlotCover(look, slot, rect.X, rect.Y, (rect.Width, rect.Height));
            if (view.BodyRatings is { } ratings)
            {
                // The damage rating ends at the right edge of its box, the armour rating starts at the left edge of its box (0x576AF7..0x576C38); ARC-UI-2795: the other party's rating is font 0x682C74 (art 229, white).
                Line(fonts?.Text, ratings.Damage.ToString(System.Globalization.CultureInfo.InvariantCulture), AreaLootArtLayout.DamageRatingBox, AreaArtLabel.Alignment.Right);
                Line(fonts?.Text, ratings.Armour.ToString(System.Globalization.CultureInfo.InvariantCulture), AreaLootArtLayout.ArmourRatingBox, AreaArtLabel.Alignment.Left);
            }
        }
        // The pictures of the hidden doll are asked for ahead, so its first showing finds them in HD.
        else if (TogglesShown)
            foreach (var slot in view.BodyDoll)
                if (slot.Entity is { } hidden) _ = look.Worn(hidden);
        // ARC-UI-4701: the line and dark column between the halves, over either kit background (barter, the opening shop, loot, steal, See Contents) and the doll covers.
        if (barterKit is not null || kit) AreaKitStandIns.Divider(this, _scale);
        foreach (var item in doll ? [] : view.LootGrid)
        {
            // The held item stays in its place but is not drawn there (item flag 0x10, as in the hero's grid).
            if (item.Entity == Held?.Entity || item.Entity == HiddenEntity) continue;
            if ((barter is not null ? AreaBarterArtLayout.ItemRect(item, _lootScroll) : AreaLootArtLayout.ItemRect(item, _lootScroll)) is null) continue;
            Item(look.ItemArt(item.Entity), barter is not null ? AreaBarterArtLayout.FullRect(item, _lootScroll) : AreaLootArtLayout.FullRect(item, _lootScroll),
                item.Name, shownTop, shownBottom, item.Broken);
        }
        // ARC-DEV-339: the arrange button every mode makes (IW30), the barter window's too.
        DrawButton(look, AreaWindowButton.Arrange, AreaInventoryArtLayout.ArrangeButton.X, AreaInventoryArtLayout.ArrangeButton.Y);
        // ARC-UI-1120 (BW6): the follower's cycle buttons.
        if (barter is not null && CycleShown)
        {
            DrawButton(look, AreaWindowButton.CycleLeft, AreaBarterArtLayout.CycleLeft.X, AreaBarterArtLayout.CycleLeft.Y);
            DrawButton(look, AreaWindowButton.CycleRight, AreaBarterArtLayout.CycleRight.X, AreaBarterArtLayout.CycleRight.Y);
        }
        if (barter is null && AreaLootArtLayout.TakeAllShown(Mode)) DrawButton(look, AreaWindowButton.TakeAll, AreaLootArtLayout.TakeAll.X, AreaLootArtLayout.TakeAll.Y);
        // ARC-UI-072: the doll and bag buttons (IW30); the one of the view on show is down.
        if (TogglesShown)
        {
            var (dollButton, bagButton) = barter is not null ? (AreaBarterArtLayout.DollButton, AreaBarterArtLayout.BagButton) : (AreaLootArtLayout.DollButton, AreaLootArtLayout.BagButton);
            DrawButton(look, AreaWindowButton.PartnerDoll, dollButton.X, dollButton.Y);
            DrawButton(look, AreaWindowButton.PartnerBag, bagButton.X, bagButton.Y);
        }
        // ARC-UI-1918 (IW30): the hero's own doll and bag buttons at (713, 37) and (751, 37), the same arts, in the windows of modes 1 to 4.
        if (HeroTogglesShown)
        {
            DrawButton(look, AreaWindowButton.HeroDoll, AreaHeroDollToggle.DollButton.X, AreaHeroDollToggle.DollButton.Y);
            DrawButton(look, AreaWindowButton.HeroBag, AreaHeroDollToggle.BagButton.X, AreaHeroDollToggle.BagButton.Y);
        }
        // ARC-UI-1924 (IW46): the hero's hot spots' art buttons at (374, 318) and (599, 319): made hidden by the open, shown with the hero's doll toggle.
        if (HeroDoll)
            foreach (var weapon in new[] { true, false })
            {
                var (bx, by) = AreaStatHotSpots.ArtButton(Mode, weapon);
                DrawButton(look, weapon ? AreaWindowButton.StatWeapon : AreaWindowButton.StatArmour, bx, by);
            }
        if (Held is { } held)
        {
            var (w, h, name) = held.Partner && view.LootGrid.FirstOrDefault(item => item.Entity == held.Entity) is { } loot ? (loot.Width, loot.Height, loot.Name)
                : view.Grid.FirstOrDefault(item => item.Entity == held.Entity) is { } own ? (own.Width, own.Height, own.Name)
                // ARC-UI-1918: the hero's worn item lifted from its doll takes its art's cells, as in the own window.
                : held.Worn is not null && view.Doll.FirstOrDefault(slot => slot.Entity == held.Entity) is { } heroWorn && look.ItemArt(held.Entity) is { } heroArt
                    ? (Arcanum.Simulation.Items.InventoryGridRules.CellsOf(((uint)heroArt.GetWidth(), (uint)heroArt.GetHeight())).Item1,
                       Arcanum.Simulation.Items.InventoryGridRules.CellsOf(((uint)heroArt.GetWidth(), (uint)heroArt.GetHeight())).Item2, heroWorn.Name ?? "?")
                : held.Partner && view.BodyDoll.FirstOrDefault(slot => slot.Entity == held.Entity) is { } wornSlot && look.ItemArt(held.Entity) is { } art
                    ? (Arcanum.Simulation.Items.InventoryGridRules.CellsOf(((uint)art.GetWidth(), (uint)art.GetHeight())).Item1,
                       Arcanum.Simulation.Items.InventoryGridRules.CellsOf(((uint)art.GetWidth(), (uint)art.GetHeight())).Item2, wornSlot.Name ?? "?")
                    : (1, 1, "?");
            var cell = AreaInventoryDrag.CellPixels;
            var origin = _pointer / _scale - new Vector2(held.Offset % 10 + .5f, held.Offset / 10 + .5f) * cell;
            _holding = true;
            Item(look.ItemArt(held.Entity), (origin.X, origin.Y, w * cell, h * cell), name);
        }
    }
}

/// <summary>ARC-UI-3370: the art buttons of the inventory, loot and barter frame whose frames follow their state.</summary>
internal enum AreaWindowButton { Arrange, TakeAll, CycleLeft, CycleRight, StatWeapon, StatArmour, HeroDoll, HeroBag, PartnerDoll, PartnerBag }

/// <summary>ARC-UI-051: the inventory window's original look for the frame: the interface arts by number, an item's inventory art by
/// entity (null when it does not read) and the line texts.</summary>
public sealed record AreaInventoryArtLook(IReadOnlyDictionary<int, Texture2D> Art, Func<string, Texture2D?> ItemArt, AreaInventoryTexts Texts)
{
    /// <summary>The picture a worn item has on a doll, by entity; unset, the inventory art. (ARC-UI-6179)</summary>
    public Func<string, Texture2D?>? WornArt { get; init; }

    internal Texture2D? Worn(string entity) => (WornArt ?? ItemArt)(entity);

    /// <summary>ARC-UI-3370: every frame of the window's button arts (<see cref="AreaArtButtonFrames.ButtonArts"/>), by art; frame 0 is <see cref="Art"/>'s own texture. An art without an entry has one frame.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<Texture2D>> ButtonFrames { get; init; } = new Dictionary<int, IReadOnlyList<Texture2D>>();

    /// <summary>The textures of the look: the arts and the buttons' further frames.</summary>
    public IEnumerable<Texture2D> Textures => Art.Values.Concat(ButtonFrames.Values.SelectMany(frames => frames.Skip(1)));

    /// <summary>ARC-UI-052: the loot window's own arts read (<see cref="AreaInventoryArtContent.LootArtReady"/>).</summary>
    public bool LootReady { get; init; }

    /// <summary>ARC-UI-064: the barter window's own arts read (<see cref="AreaInventoryArtContent.BarterArtReady"/>).</summary>
    public bool BarterReady { get; init; }

    /// <summary>ARC-UI-2795: the original's text fonts (art 27 for the merchant's name, 229 for the lines and quotes, 171 for the counts, 486 for the PC's ratings); null draws no window text.</summary>
    public AreaTextFonts? Fonts { get; init; }

}
