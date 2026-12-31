using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-024: one bar of a follower frame: the bar art cropped from its left to the filled width (<see cref="LifeBarRules.PortraitFill"/>),
/// or a plain rectangle without the art.
/// </summary>
public partial class AreaArtBar : Control
{
    private Texture2D? _art;
    private Color _fallback;
    private Transform2D _drawnDevice;
    public int Filled { get; private set; }
    /// <summary>The art number drawn (null for the plain fallback).</summary>
    public int? Art { get; private set; }
    public Color FillColor => _fallback;
    /// <summary>ARC-UI-3060: the rectangles the last draw made by code (<see cref="AreaThinBarCode"/>, under the HD option) instead of the art's pixels; 0 when it drew the art or nothing.</summary>
    public int CodeRectsForSelfTest { get; private set; }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Size = CustomMinimumSize = new Vector2(AreaFollowerFrameLayout.BarWidth, AreaFollowerFrameLayout.BarHeight);
        // ARC-UI-3060: the code-drawn bar follows the HD option and the device scale (a parent's scale change draws nothing by itself).
        SetNotifyTransform(true);
    }

    public override void _EnterTree()
    {
        InterfaceHd.Changed += QueueRedraw;
        GetViewport().SizeChanged += QueueRedraw; // the stretch (a window resize) moves the device pixel grid without moving the bar's own transform
    }

    public override void _ExitTree()
    {
        InterfaceHd.Changed -= QueueRedraw;
        if (GetViewport() is { } viewport) viewport.SizeChanged -= QueueRedraw;
    }

    public override void _Notification(int what)
    {
        if (what == NotificationTransformChanged && AreaThinBarDraw.Active && IsInsideTree() && AreaThinBarDraw.Device(this) != _drawnDevice) QueueRedraw();
    }

    public void Set(int filled, int art, Texture2D? texture, Color fallback)
    {
        filled = Math.Clamp(filled, 0, AreaFollowerFrameLayout.BarWidth);
        int? drawn = texture is null ? null : art;
        if (filled == Filled && drawn == Art && texture == _art && fallback == _fallback) return;
        Filled = filled; Art = drawn; _art = texture; _fallback = fallback;
        QueueRedraw();
    }

    private (FollowerFrameBox Box, float Scale)? _pixels;

    /// <summary>The bar over the kit's frame: its full place in whole device pixels from the entry's origin, where the bar then stands, and the device pixels a unit; null draws it as the art lies. (ARC-UI-5940)</summary>
    internal (FollowerFrameBox Box, float Scale)? Pixels
    {
        get => _pixels;
        set { if (_pixels == value) return; _pixels = value; QueueRedraw(); }
    }

    // The three rows of the bar over the kit's frame: a row the art leaves clear shows the frame's black slot.
    private void DrawPixels(FollowerFrameBox box, float scale)
    {
        for (var row = 0; row < AreaFollowerFrameLayout.BarHeight; row++)
        {
            var colour = Art is { } art && AreaThinBarCode.Covers(art) ? AreaThinBarCode.Rows(art)[row].Rgb is { } rgb ? Color.Color8((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) : (Color?)null : _fallback;
            var place = FollowerFramePixels.BarRow(box, row, Filled);
            if (colour is not { } fill || place.Width <= 0 || place.Height <= 0) continue;
            DrawRect(AreaKitFollowerFrame.Units(place, scale), fill);
            CodeRectsForSelfTest++;
        }
    }

    public override void _Draw()
    {
        CodeRectsForSelfTest = 0;
        if (Filled <= 0) return;
        if (_pixels is var (box, scale)) { DrawPixels(box, scale); return; }
        var height = AreaFollowerFrameLayout.BarHeight;
        if (_art is null) { DrawRect(new Rect2(0, 0, Filled, height), _fallback); return; }
        // ARC-UI-3060: the pack has no frame for the bars, so under the HD option they are fills by value, not Legacy pixels.
        if (Art is { } art && AreaThinBarCode.Covers(art) && AreaThinBarDraw.Active)
        {
            _drawnDevice = AreaThinBarDraw.Device(this);
            CodeRectsForSelfTest = AreaThinBarDraw.Draw(this, art, 0, 0, Filled);
            return;
        }
        var width = Math.Min(Filled, _art.GetWidth());
        DrawTextureRectRegion(_art, new Rect2(0, 0, width, Math.Min(height, _art.GetHeight())), new Rect2(0, 0, width, Math.Min(height, _art.GetHeight())));
    }
}

/// <summary>
/// ARC-WORLD-046 follower portraits: one frame per follower in the PC's array (the original's portrait list; waiting NPCs have none,
/// OL16), each opening, on the right button's release, the order menu of the original's portrait (art 826 and eight rows: walk, attack, stay
/// close, spread out, back off, wait, inventory, character sheet).
/// ARC-UI-020 (ledger CH9): each frame's health bar (in its poisoned art while the follower is poisoned) and fatigue bar are cropped
/// to the follower's percent (<see cref="LifeBarRules.PortraitFill"/>); below 20 % health the portrait turns red
/// (<see cref="LifeBarRules.PortraitTinted"/>). A follower without combat values shows empty bars.
/// ARC-UI-024 (ledger CH9, PA6): the frames are the original's, drawn with its art at its places (<see cref="AreaFollowerFrameLayout"/>:
/// frame 503, bars 505/616 and 504, the follower's portrait at 32 × 32, the red added over it) on the 800 × 600 screen centred at the
/// interface bars' whole factor, its top at the window's top. Without the art (no game folder) the frame is a dark rectangle with the
/// name's first letters and plain bars. A follower without a portrait shows the interface icon of its critter flags or race at half its size
/// (0x56B290, 0x553D10; <see cref="AreaHoverWindow.CritterIcon"/>).
/// ARC-UI-1736 (ledger FP1–FP13, <see cref="AreaFollowerPanelRules"/>): the show/hide button (art 501, 502 while hidden) and, from seven
/// followers, the two scroll arrows (arts 506–509) with the six frames showing <c>offset .. offset + 5</c>; the shown flag and the offset are
/// session-only (the original saves them, FP2; FR-LIFECYCLE-004 keeps saves for game state). The menu is the original's: art 826 at the
/// slot's right edge, eight 118 × 15 rows 18 pixels apart (Wait greyed for a mind-controlled follower, Inventory greyed when the follower
/// cannot be opened), and with the menu open every release is the menu's (FP9): a row runs after the menu closes, any other left or right
/// release closes it, and the portraits, the button and the arrows are not handled.
/// </summary>
public partial class AreaFollowerPortraits : CanvasLayer
{
    internal sealed record Entry(int Slot, Button Button, ColorRect Back, TextureRect Frame, TextureRect Portrait, AreaArtLabel Initials, ColorRect Tint,
        AreaArtBar Health, AreaArtBar Fatigue, AreaKitFollowerFrame KitFrame);

    // ARC-UI-2795 (exe 0x56B970, fonts built at 0x56A4BD): the rows are art 229 (Flare12Font) in white, mid grey when greyed and (255, 210, 0) under the pointer (the font 0x67BB5C).
    private static readonly (byte R, byte G, byte B) MenuWhite = (255, 255, 255), MenuGrey = (128, 128, 128), MenuBright = (255, 210, 0);

    /// <summary>ARC-UI-2795: the menu rows' font (art 229); null draws no row text.</summary>
    public AreaArtFontFace? MenuFont
    {
        get => _menuFont;
        set
        {
            if (ReferenceEquals(_menuFont, value)) return;
            _menuFont = value;
            // ARC-UI-2940: the initials are drawn in this font too.
            foreach (var entry in _entries.Values) entry.Initials.Face = value;
            _chromeWords.RemoveAll(word => !IsInstanceValid(word));
            foreach (var word in _chromeWords) word.Face = value;
        }
    }

    private AreaArtFontFace? _menuFont;
    private readonly List<AreaArtLabel> _chromeWords = [];

    internal Control _root = null!;
    internal Control _menu = null!;
    private string? _menuEntity;
    private string _signature = "";
    internal readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    internal readonly List<(FollowerMenuItem Item, Control Row, bool Greyed)> _menuRows = [];
    internal IReadOnlyList<(string Entity, string Label, AreaLife? Life, Texture2D? Portrait)> _followers = [];
    private IReadOnlyDictionary<string, int> _icons = new Dictionary<string, int>();
    internal IReadOnlyDictionary<int, Texture2D> _art = new Dictionary<int, Texture2D>();
    // The second frame of the arts that have one (the scroll arrows 506 and 508).
    internal IReadOnlyDictionary<int, Texture2D> _heldArt = new Dictionary<int, Texture2D>();
    internal bool _panelShown = true;
    internal int _offset;
    internal Button? _toggle, _up, _down;
    internal TextureRect? _toggleArt, _upArt, _downArt;
    private Control? _menuFrame;
    internal AreaKitPanelLayer? _menuPanel;
    internal readonly List<AreaKitFollowerButton> _kitButtons = [];
    private Vector2 _menuOrigin;
    private int _menuSlot;
    /// <summary>The width of a frame's bars, in the original's pixels (the bar art's).</summary>
    public const int BarWidth = AreaFollowerFrameLayout.BarWidth;
    private static readonly Color Back = new(14 / 255f, 16 / 255f, 22 / 255f, .85f);

    /// <summary>A menu item chosen for a follower: its entity and the item.</summary>
    public event Action<string, FollowerMenuItem>? ItemChosen;

    /// <summary>The left button was released over a follower's portrait (no menu open): a click on that follower (ARC-DEV-280, and the aim of a
    /// spell, a skill or an item in the target modes, FP6).</summary>
    public event Action<string>? PortraitClicked;

    /// <summary>The right button was released on a portrait with no menu open: the strip leaves that release to the game view too (RB4). One that closes the open menu is the strip's own.</summary>
    public event Action<Vector2>? PortraitRightReleased;

    /// <summary>ARC-UI-1281 (ledger HK26, callback 0x56A9D0, strip message type 1, code 2): the pointer entered a follower's portrait button while no
    /// order menu is open; the viewer's handler adds the dialog test (0x567400) and runs the examine.</summary>
    public event Action<string>? PortraitHovered;

    /// <summary>ARC-UI-1281 (HK26, 0x550720): the pointer left the portrait it entered (or the frames were rebuilt under it): the description and
    /// highlight go.</summary>
    public event Action? PortraitHoverLeft;

    /// <summary>ARC-UI-1736 (FP8, FP11): what the menu of a follower needs to draw its rows: whether it is mind controlled (Wait greyed) and whether
    /// its inventory can be opened (Inventory greyed otherwise). Without it the menu has no greyed row.</summary>
    public Func<string, (bool MindControlled, bool CanOpenInventory)>? MenuFacts { get; set; }

    /// <summary>ARC-UI-1786 (FP8): the rows' words from <c>mes\follower_ui.mes</c>; a row whose message is missing is not drawn. Null (nothing read yet) draws the project's English words.</summary>
    public AreaFollowerMenuTexts? MenuTexts { get; set; }

    internal string? _hovered;

    internal IReadOnlyList<string> EntitiesForSelfTest { get; private set; } = [];
    private const string EntityMeta = "follower_entity";

    // The screen rectangle and centre of a control under the panel's scale (Control.GetGlobalRect ignores the scale).
    internal static Rect2 RectOf(Control control) { var transform = control.GetGlobalTransform(); return new(transform.Origin, transform.BasisXform(control.Size)); }
    internal static Vector2 CentreOf(Control control) => RectOf(control).GetCenter();

    /// <summary>The window x of the frames' right edge while any is shown, else 0: the diagnostic HUD starts right of it.</summary>
    public float RightEdge => Visible && _entries.Count > 0
        ? _root.Position.X + (AreaFollowerFrameLayout.X + AreaFollowerFrameLayout.Width) * _root.Scale.X : 0;
    /// <summary>Raised when <see cref="RightEdge"/> may have changed (frames shown, hidden or scaled).</summary>
    public event Action? EdgeChanged;

    /// <summary>Whether the order menu is shown.</summary>
    public bool MenuShown => _menu.Visible;

    private bool _inert;

    /// <summary>
    /// ARC-UI-2069 (ledger DB1, DB2): the panel stays drawn (frames, portraits, bars) but takes no input: the original's follower handler 0x56A9D0 returns at once while
    /// the PC's dialog flag is set (0x567400), and its draw routine 0x56B290 does not test the dialog. Turning it on closes the menu, forgets the hover without a hover-exit (the original fires none, and the dialog start's description in the description area must stay);
    /// the buttons still consume the pointer (the dialog's hook consumes every record, 0x5517A0).
    /// </summary>
    public bool Inert
    {
        get => _inert;
        set
        {
            if (_inert == value) return;
            _inert = value;
            if (value) { CloseMenu(); _hovered = null; }
        }
    }

    public override void _EnterTree()
    {
        AreaGameBarPanel.TopScreenChanged += ScreenMoved;
        InterfaceHd.Changed += Place;
        InterfaceHd.Changed += LayMenuPanel;
    }

    public override void _Ready()
    {
        Layer = 3;
        // Nearest, as the bars' strips: the frames are scaled by the same whole factor.
        _root = new Control { Name = "FollowerPortraits", MouseFilter = Control.MouseFilterEnum.Ignore, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        AddChild(_root);
        // The menu (FP7, FP8): art 826 with the rows over it, a window of its own over the others; it takes every release it is under (FP9).
        _menu = new Control { Name = "FollowerOrders", MouseFilter = Control.MouseFilterEnum.Stop, Visible = false, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        AddChild(_menu);
        // ARC-DEV-280 (0x56AC47): a release that no menu row takes closes the menu, also over the menu's own margins (FP9).
        _menu.GuiInput += input => { if (input is InputEventMouseButton { Pressed: false, ButtonIndex: MouseButton.Left or MouseButton.Right }) CloseMenu(); };
        GetViewport().SizeChanged += Resized;
        AreaGameBarPanel.InsetsChanged += PlaceChrome;
        Place();
        Hide();
    }

    private void Resized() { CloseMenu(); Place(); EdgeChanged?.Invoke(); }

    // ARC-UI-2510: the layout turned on or off, or the window was laid out again: the screen the portraits hang in moved (the bars place themselves after this panel's own resize handler may have run).
    private void ScreenMoved() { if (_root is null) return; Place(); EdgeChanged?.Invoke(); }

    /// <summary>ARC-UI-1817: device pixels per Legacy pixel of this panel and its menu (what the pack's frames are resampled at): the scale of the panel's root, the canvas transform's
    /// and the viewport's stretch.</summary>
    internal float DeviceScale() =>
        _root is null || !GodotObject.IsInstanceValid(_root) ? 1f
            : _root.IsInsideTree() ? _root.GetGlobalTransformWithCanvas().Scale.X * GetViewport().GetStretchTransform().Scale.X : _root.Scale.X;

    // The icons are drawn at half their size, so their frames are resampled at half the panel's device scale.
    private float IconScale() => DeviceScale() * AreaFollowerFrameLayout.IconPercent / 100f;

    // The frames are painted again when the device scale changes (the textures ask for it at every draw, but a parent's scale change draws nothing by itself).
    private float _drawnScale;

    private void RedrawTextures()
    {
        _drawnScale = DeviceScale();
        foreach (var root in new Control?[] { _root, _menu })
            if (root is not null) foreach (var picture in root.Descendants<TextureRect>()) picture.QueueRedraw();
    }

    /// <summary>Gives the frames their interface art (frame 0 of 503, 504, 505 and 616 by number, and the panel's); missing numbers draw the fallback. <paramref name="held"/> is frame 1 of the arts that have
    /// one: what a button shows while it is held.</summary>
    public void Bind(IReadOnlyDictionary<int, Texture2D> art, IReadOnlyDictionary<int, Texture2D>? held = null)
    {
        _art = art ?? throw new ArgumentNullException(nameof(art));
        _heldArt = held ?? new Dictionary<int, Texture2D>();
        // ARC-UI-1817: the pack's frames are area-resampled at the panel's own device scale (InterfaceResample).
        foreach (var (number, texture) in art.Concat(_heldArt))
            if (texture is HdInterfaceTexture hd) hd.ScaleSource = AreaFollowerFrameLayout.IconNumbers.Contains(number) ? IconScale : DeviceScale;
        // No list matches it: the next Show rebuilds the frames with the new art, an empty list included.
        _signature = "\0";
    }

    /// <summary>A modal window covers the panel: the frames and buttons go away and the menu closes, but the shown flag and the scroll offset are kept for when the window closes
    /// (the next <see cref="Show"/> brings the strip back as it was).</summary>
    public void Suspend()
    {
        CloseMenu();
        if (_hovered is not null) { _hovered = null; PortraitHoverLeft?.Invoke(); }
        Visible = false;
        EdgeChanged?.Invoke();
    }

    /// <summary>ARC-UI-1736 (FP1, the module's reset 0x56A880): the panel is shown again and the scroll offset is 0 (a new game or a load).</summary>
    public void ResetPanel()
    {
        CloseMenu();
        _panelShown = true; _offset = 0;
    }

    /// <summary>Shows the frames of the followers (entity, label, life, portrait) in array order: six at most, from the scroll offset, none while the
    /// panel is hidden; the show/hide button stands while there is a follower and the arrows from seven (FP3, FP5). The frames are rebuilt only when
    /// the followers, their labels, portraits, icons, the offset or the shown flag change; the bars follow every call. <paramref name="icons"/> holds the
    /// interface art number drawn for each follower that has no portrait.</summary>
    public void Show(IReadOnlyList<(string Entity, string Label, AreaLife? Life, Texture2D? Portrait)> followers, IReadOnlyDictionary<string, int>? icons = null)
    {
        _icons = icons ?? new Dictionary<string, int>();
        _followers = followers.ToArray();
        _offset = AreaFollowerPanelRules.ClampOffset(_offset, _followers.Count);
        var shown = AreaFollowerPanelRules.VisibleIndexes(_panelShown, _offset, _followers.Count).Select(i => _followers[i]).ToArray();
        // ARC-UI-1855: shown before the rebuild raises EdgeChanged, whose listener reads RightEdge (0 while hidden): the diagnostic HUD would not move right of the frames.
        var wasVisible = Visible;
        Visible = _followers.Count > 0;
        var signature = $"{_panelShown}|{_offset}|{_followers.Count}|" + string.Join("\n", shown.Select(f => f.Entity + "\t" + f.Label + "\t" + f.Portrait?.GetRid().Id + "\t" + _icons.GetValueOrDefault(f.Entity)));
        if (signature != _signature)
        {
            _signature = signature;
            // The button the pointer rested on is freed with the rebuild, and a freed button sends no exit.
            if (_hovered is not null) { _hovered = null; PortraitHoverLeft?.Invoke(); }
            foreach (var child in _root.ChildList()) { _root.RemoveChild(child); child.QueueFree(); }
            _entries.Clear(); _kitButtons.Clear();
            _toggle = _up = _down = null; _toggleArt = _upArt = _downArt = null;
            EntitiesForSelfTest = shown.Select(f => f.Entity).ToArray();
            for (var slot = 0; slot < shown.Length; slot++) BuildFrame(slot, shown[slot]);
            // The menu stands at its follower's slot: a rebuild that moved or removed him closes it.
            if (_menuEntity is { } open && (!_entries.TryGetValue(open, out var kept) || kept.Slot != _menuSlot)) CloseMenu();
            _laid = default;
            BuildChrome();
            Place();
            EdgeChanged?.Invoke();
        }
        // ARC-UI-1994: Suspend() hid the panel and raised EdgeChanged (inset 0); the resume keeps the signature, so no rebuild raises it again here.
        else if (Visible != wasVisible) EdgeChanged?.Invoke();
        LayFrames();
        foreach (var (entity, _, life, _) in shown)
        {
            var entry = _entries[entity];
            var value = life ?? default;
            var healthArt = value.Poisoned ? AreaFollowerFrameLayout.PoisonedHealthArt : AreaFollowerFrameLayout.HealthArt;
            entry.Health.Set(LifeBarRules.PortraitFill(LifeBarRules.Percent(value.Health, value.MaxHealth), BarWidth), healthArt, _art.GetValueOrDefault(healthArt),
                value.Poisoned ? AreaLifeBar.PoisonedHealthColor : AreaLifeBar.HealthColor);
            entry.Fatigue.Set(LifeBarRules.PortraitFill(LifeBarRules.Percent(value.Fatigue, value.MaxFatigue), BarWidth), AreaFollowerFrameLayout.FatigueArt,
                _art.GetValueOrDefault(AreaFollowerFrameLayout.FatigueArt), AreaLifeBar.FatigueColor);
            entry.Tint.Visible = life is not null && LifeBarRules.PortraitTinted(value.Health, value.MaxHealth);
        }
    }

    private void BuildFrame(int slot, (string Entity, string Label, AreaLife? Life, Texture2D? Portrait) follower)
    {
        var (entity, label, _, portrait) = follower;
        // An icon stands in the portrait's own square: half of its 64 × 64.
        portrait ??= _icons.TryGetValue(entity, out var icon) ? _art.GetValueOrDefault(icon) : null;
        var (x, y) = AreaFollowerFrameLayout.Slot(slot);
        var size = new Vector2(AreaFollowerFrameLayout.Width, AreaFollowerFrameLayout.Height);
        var button = new Button { Flat = true, FocusMode = Control.FocusModeEnum.None, Position = new Vector2(x, y), Size = size, CustomMinimumSize = size, ClipContents = true };
        // ARC-DEV-280 (B33, 0x56A9D0): the order menu opens on the RIGHT button's release over the portrait (an open menu is closed by it
        // instead), and the left button's release is a click on the follower (a talk, 0x54EA80 -> 0x54ED30, or in a target mode the aim of the
        // spell, skill or item, FP6), which only closes an open menu (FP9).
        button.Pressed += () => { if (_inert) return; if (_menu.Visible) CloseMenu(); else PortraitClicked?.Invoke(entity); };
        button.GuiInput += input =>
        {
            if (_inert) return;
            if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: false } release) return;
            if (_menu.Visible) { CloseMenu(); return; }
            PortraitRightReleased?.Invoke(button.GetGlobalTransformWithCanvas() * release.Position);
            if (new Rect2(Vector2.Zero, button.Size).HasPoint(release.Position)) OpenMenu(entity);
        };
        // ARC-UI-1281 (HK26): entering a portrait with no menu open is the follower's hover; leaving it clears (0x550720).
        button.MouseEntered += () => { if (_inert) return; _hovered = entity; if (!_menu.Visible) PortraitHovered?.Invoke(entity); };
        button.MouseExited += () => { if (_hovered != entity) return; _hovered = null; PortraitHoverLeft?.Invoke(); };
        button.SetMeta(EntityMeta, entity);
        var frame = _art.GetValueOrDefault(AreaFollowerFrameLayout.FrameArt);
        var back = new ColorRect { Color = Back, Size = size, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = frame is null };
        var image = new Rect2(AreaFollowerFrameLayout.ImageX, AreaFollowerFrameLayout.ImageY, AreaFollowerFrameLayout.PortraitSize, AreaFollowerFrameLayout.PortraitSize);
        // The expand mode first: with the default one the 64 × 64 image would hold the rectangle at its own size.
        var picture = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale,
            Texture = portrait, Visible = portrait is not null, Position = image.Position, Size = image.Size, MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        // ARC-UI-2940: without the frame's art (no game folder) the initials stand in, in the original's text font (art 229; nothing without it), never Godot's default font.
        var initials = new AreaArtLabel
        {
            Text = new string(label.Where(char.IsLetter).Take(3).ToArray()), Visible = portrait is null && frame is null, Position = image.Position, Size = image.Size,
            Align = AreaArtLabel.Alignment.Centre, Middle = true, Face = MenuFont, Colour = MenuWhite,
        };
        // The original adds pure red to the image's pixels (0x51E0A0).
        var tint = new ColorRect
        {
            Color = new Color(1, 0, 0), Position = image.Position, Size = image.Size, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
        };
        var frameRect = new TextureRect { Texture = frame, Size = size, MouseFilter = Control.MouseFilterEnum.Ignore };
        var kitFrame = new AreaKitFollowerFrame();
        var health = new AreaArtBar { Name = "Health", Position = new Vector2(AreaFollowerFrameLayout.BarX, AreaFollowerFrameLayout.HealthBarY) };
        var fatigue = new AreaArtBar { Name = "Fatigue", Position = new Vector2(AreaFollowerFrameLayout.BarX, AreaFollowerFrameLayout.FatigueBarY) };
        // The frame (503) first, the image and bars over it, as the original draws them.
        foreach (Control child in new Control[] { back, frameRect, kitFrame, picture, initials, tint, health, fatigue }) button.AddChild(child);
        _root.AddChild(button);
        _entries[entity] = new(slot, button, back, frameRect, picture, initials, tint, health, fatigue, kitFrame);
    }

    private (Texture2D? Picture, float Scale, int Entries) _laid;

    /// <summary>Lays every entry over the kit's frame in whole device pixels, or as the arts lie without the part, with the HD option off or without the frame's art; does nothing while neither the part nor the screen's scale changed. (ARC-UI-5940)</summary>
    internal void LayFrames()
    {
        if (_root is null || !IsInsideTree()) return;
        foreach (var button in _kitButtons) button.Lay();
        var picture = _art.ContainsKey(AreaFollowerFrameLayout.FrameArt) ? AreaKitFlatFaces.Face(AreaFollowerFrameLayout.FrameArt, 0, GetViewport().GetVisibleRect().Size) : null;
        var device = AreaThinBarDraw.Device(_root);
        var now = (picture, device.Scale.X, _entries.Count);
        if (now == _laid) return;
        _laid = now;
        foreach (var entry in _entries.Values) LayFrame(entry, picture);
    }

    private static void LayFrame(Entry entry, Texture2D? picture)
    {
        var image = new Rect2(AreaFollowerFrameLayout.ImageX, AreaFollowerFrameLayout.ImageY, AreaFollowerFrameLayout.PortraitSize, AreaFollowerFrameLayout.PortraitSize);
        Vector2 health = new(AreaFollowerFrameLayout.BarX, AreaFollowerFrameLayout.HealthBarY), fatigue = new(AreaFollowerFrameLayout.BarX, AreaFollowerFrameLayout.FatigueBarY);
        FollowerFramePixels? pixels = null;
        var scale = 1f;
        if (picture is not null)
        {
            scale = AreaThinBarDraw.Device(entry.Button).Scale.X;
            pixels = FollowerFramePixels.At(scale);
            // Godot stands a control on a whole unit of its parent, then on a whole device pixel: only what stands at the entry's origin keeps its places, so the frame and the bars stand there and draw where they lie.
            // The image's four units need no more: they round to the layout's own first pixel.
            image.Size = AreaKitFollowerFrame.Units(pixels.Portrait, scale).Size;
            health = fatigue = Vector2.Zero;
        }
        entry.KitFrame.Set(picture, pixels, scale);
        entry.Frame.Visible = pixels is null;
        // The rounded entry may reach a pixel past the button.
        entry.Button.ClipContents = pixels is null;
        foreach (var control in new Control[] { entry.Portrait, entry.Initials, entry.Tint }) (control.Position, control.Size) = (image.Position, image.Size);
        (entry.Health.Position, entry.Fatigue.Position) = (health, fatigue);
        entry.Health.Pixels = pixels is null ? null : (pixels.HealthBar, scale);
        entry.Fatigue.Pixels = pixels is null ? null : (pixels.FatigueBar, scale);
    }

    /// <summary>The show/hide button (while there is a follower) and the scroll arrows (panel shown, seven or more followers), FP1, FP5.</summary>
    private void BuildChrome()
    {
        var count = _followers.Count;
        if (AreaFollowerPanelRules.ToggleShown(count))
            (_toggle, _toggleArt) = ChromeButton(AreaFollowerPanelRules.ToggleRectFor(BarsDrawn), AreaFollowerPanelRules.ToggleArt(_panelShown), _panelShown ? "hide" : "show", Toggle);
        if (!AreaFollowerPanelRules.ArrowsShown(_panelShown, count)) return;
        (_up, _upArt) = ChromeButton(AreaFollowerPanelRules.UpRectFor(BarsDrawn), AreaFollowerPanelRules.UpArtAt(_offset), "up",
            () => Scroll(AreaFollowerPanelRules.ScrollUp(_offset, count)));
        (_down, _downArt) = ChromeButton(AreaFollowerPanelRules.DownRectFor(BarsDrawn), AreaFollowerPanelRules.DownArtAt(_offset, count), "down",
            () => Scroll(AreaFollowerPanelRules.ScrollDown(_offset, count)));
    }

    /// <summary>ARC-UI-1785 (FP1, SZ11): whether the interface bars are drawn: the layout the three buttons stand in (the bars-drawn places or the hidden-interface ones).</summary>
    private static bool BarsDrawn => AreaGameBarPanel.BottomInset > 0;

    // The layout is chosen again at every resize in the original (SZ11): the bars shown or hidden move the three buttons, the portraits stay.
    private void PlaceChrome()
    {
        var barsDrawn = BarsDrawn;
        if (_root is null) return;
        // ARC-UI-2284: the strip's bottom is the window's bottom, so the buttons stand a table's distance above it, not at the table's y from the top.
        // ARC-UI-2510: in the Steamwoven layout the screen hangs from the top strip and ends at the bottom strip's bottom edge, not at the window's bottom.
        var bottom = AreaGameBarPanel.TopScreen?.BottomEdge ?? AreaOverWorldScreen.Edges(GetViewport().GetVisibleRect().Size).Bottom;
        var heightUnits = (bottom - _root.Position.Y) / _root.Scale.Y;
        foreach (var (button, rect) in new[] { (_toggle, AreaFollowerPanelRules.ToggleRectFor(barsDrawn)), (_up, AreaFollowerPanelRules.UpRectFor(barsDrawn)), (_down, AreaFollowerPanelRules.DownRectFor(barsDrawn)) })
            if (button is not null) button.Position = new Vector2(rect.X, AreaFollowerPanelRules.AnchoredY(rect.Y, heightUnits));
    }

    private (Button, TextureRect) ChromeButton((int X, int Y, int Width, int Height) rect, int art, string fallback, Action pressed)
    {
        var size = new Vector2(rect.Width, rect.Height);
        var button = new Button { Flat = true, FocusMode = Control.FocusModeEnum.None, Position = new Vector2(rect.X, rect.Y), Size = size, CustomMinimumSize = size, ClipContents = true };
        // The strip answers no right release on these buttons, so the game view gets it (0x56A9D0, R6917-4).
        button.GuiInput += input => { if (!_inert && input is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: false } release) PortraitRightReleased?.Invoke(button.GetGlobalTransformWithCanvas() * release.Position); };
        var texture = _art.GetValueOrDefault(art);
        var picture = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale, Texture = texture, Size = size,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        button.AddChild(picture);
        // Held under the pointer the button shows its art's second frame, an art of one frame (the ends' look 507 and 509, the show/hide button) stays (0x537E20; ledger FP5). The next draw of the button gives the first frame back.
        if (texture is not null && _heldArt.GetValueOrDefault(art) is { } held)
            button.Draw += () => picture.Texture = button.GetDrawMode() is BaseButton.DrawMode.Pressed or BaseButton.DrawMode.HoverPressed ? held : texture;
        var kit = new AreaKitFollowerButton(button, picture, art);
        button.AddChild(kit);
        _kitButtons.Add(kit);
        if (texture is null)
        {
            // Without the art (no game folder): a dark plate with a word.
            button.AddChild(new ColorRect { Color = Back, Size = size, MouseFilter = Control.MouseFilterEnum.Ignore });
            var word = new AreaArtLabel { Text = fallback, Size = size, Align = AreaArtLabel.Alignment.Centre, Middle = true, Face = MenuFont, Colour = MenuWhite };
            _chromeWords.Add(word);
            button.AddChild(word);
        }
        // A release with a menu open is the menu's (FP9): it closes the menu and nothing else happens.
        button.Pressed += () => { if (_inert) return; if (_menu.Visible) CloseMenu(); else pressed(); };
        _root.AddChild(button);
        return (button, picture);
    }

    private void Toggle()
    {
        _panelShown = !_panelShown;
        Show(_followers, _icons);
    }

    private void Scroll(int offset)
    {
        if (offset == _offset) return;
        _offset = offset;
        Show(_followers, _icons);
    }

    /// <summary>Opens the order menu of a follower at its frame's right edge (FP7; opening the menu of the follower that is open closes it).</summary>
    public void OpenMenu(string entity)
    {
        if (_inert || !_entries.TryGetValue(entity, out var entry)) return;
        if (_menu.Visible && _menuEntity == entity) { CloseMenu(); return; }
        _menuEntity = entity;
        foreach (var child in _menu.ChildList()) { _menu.RemoveChild(child); child.QueueFree(); }
        _menuRows.Clear();
        var (mind, canOpen) = MenuFacts?.Invoke(entity) ?? (false, true);
        var art = _art.GetValueOrDefault(AreaFollowerPanelRules.MenuArt);
        var size = art?.GetSize() ?? new Vector2(138, 3 + 18 * Enum.GetValues<FollowerMenuItem>().Length + 3);
        _menu.Size = size;
        _menuFrame = art is null
            ? new ColorRect { Color = new Color(22 / 255f, 25 / 255f, 34 / 255f, .95f), Size = size, MouseFilter = Control.MouseFilterEnum.Ignore }
            : new TextureRect { Texture = art, Size = size, MouseFilter = Control.MouseFilterEnum.Ignore };
        _menu.AddChild(_menuFrame);
        _menu.AddChild(_menuPanel = new AreaKitPanelLayer());
        var texts = MenuTexts ?? AreaFollowerMenuTexts.Project("no texts read");
        foreach (var item in texts.Rows)
        {
            var (x, y, width, height) = AreaFollowerPanelRules.MenuRow(item);
            var greyed = AreaFollowerPanelRules.RowState(item, mind, canOpen) == FollowerMenuRowState.Greyed;
            // A row is a plain control with its word, not a button: a button's own minimum size (theme margins) would make it taller than the original's 15 pixels.
            var row = new Control
            {
                MouseFilter = Control.MouseFilterEnum.Stop, Position = new Vector2(x, y), Size = new Vector2(width, height), CustomMinimumSize = new Vector2(width, height), ClipContents = true,
            };
            // FP8: white, the bright colour under the pointer, mid grey when greyed (a greyed row has no pointer colour).
            var word = new AreaArtLabel
            {
                Text = texts.Text(item) ?? "", Size = new Vector2(width, height), Middle = true, Face = MenuFont, Colour = greyed ? MenuGrey : MenuWhite,
            };
            row.AddChild(word);
            row.MouseEntered += () => RedrawMenu(item);
            row.MouseExited += () => RedrawMenu(null);
            // The release on a row runs it after the menu closes (FP9, code 1); a right release over a row, or a left one over a greyed row, is taken by no menu row: it closes the menu.
            row.GuiInput += input =>
            {
                if (input is not InputEventMouseButton { Pressed: false } release) return;
                // The row Inventory asks its test again at the release, so what was drawn does not decide: the fight may have ended under the resting pointer.
                if (release.ButtonIndex == MouseButton.Left && (item == FollowerMenuItem.Inventory || !_menuRows.Any(one => one.Item == item && one.Greyed))) Choose(item);
                else if (release.ButtonIndex is MouseButton.Left or MouseButton.Right) CloseMenu();
            };
            _menu.AddChild(row);
            _menuRows.Add((item, row, greyed));
        }
        var (originX, originY) = AreaFollowerPanelRules.MenuOrigin(entry.Slot);
        _menuOrigin = new Vector2(originX, originY);
        _menuSlot = entry.Slot;
        PlaceMenu();
        _menu.Show();
    }

    // FP8: the whole menu is drawn again as the pointer enters or leaves a row, and its facts are asked again, so a row turns grey when a fight began under the open menu.
    internal void RedrawMenu(FollowerMenuItem? under)
    {
        if (!_menu.Visible || _menuEntity is not { } entity) return;
        var (mind, canOpen) = MenuFacts?.Invoke(entity) ?? (false, true);
        for (var i = 0; i < _menuRows.Count; i++)
        {
            var (item, row, _) = _menuRows[i];
            var greyed = AreaFollowerPanelRules.RowState(item, mind, canOpen) == FollowerMenuRowState.Greyed;
            _menuRows[i] = (item, row, greyed);
            row.GetChild<AreaArtLabel>(0).Colour = greyed ? MenuGrey : item == under ? MenuBright : MenuWhite;
        }
    }

    private void Choose(FollowerMenuItem item)
    {
        var entity = _menuEntity;
        CloseMenu();
        if (entity is not null) ItemChosen?.Invoke(entity, item);
    }

    public void CloseMenu() { _menu.Hide(); _menuEntity = null; }

    public override void _ExitTree()
    {
        GetViewport().SizeChanged -= Resized;
        AreaGameBarPanel.InsetsChanged -= PlaceChrome;
        AreaGameBarPanel.TopScreenChanged -= ScreenMoved;
        InterfaceHd.Changed -= Place;
        InterfaceHd.Changed -= LayMenuPanel;
    }

    private void Place()
    {
        if (_root is null) return;
        var size = GetViewport().GetVisibleRect().Size;
        // ARC-UI-2510: where the strips put the 800 × 600 screen (the Steamwoven layout: its top left under the top band's strip, at the strips' scale), else, the bars hidden or HD off, where they would put it, its top at the game's top.
        // ARC-UI-2925 (owner decision 2026-11-20): the whole follower group (portraits, scroll arrows, show/hide button) stays in the column on the original's places, counted from the composition's left edge at its scale, so the button
        // stands at the top left corner of the bottom strip as in the original at every window size; nothing is carried to the window's edge.
        if (AreaGameBarPanel.TopScreen is { } screen)
        {
            _root.Position = screen.Origin;
            _root.Scale = new(screen.Scale, screen.Scale);
            _root.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        }
        else
        {
            var (origin, scale) = AreaOverWorldScreen.Frame(size);
            _root.Position = new(origin.X, AreaOverWorldScreen.Edges(size).Top);
            _root.Scale = new(scale, scale);
            _root.TextureFilter = AreaOverWorldScreen.Filter(scale);
        }
        PlaceChrome();
        PlaceMenu();
        LayFrames();
    }

    // The menu is a window of its own at the screen's scale, at the open slot's right edge (FP7: no clamp to the screen).
    private void PlaceMenu()
    {
        if (_menu is null) return;
        _menu.Scale = _root.Scale;
        _menu.TextureFilter = _root.TextureFilter;
        _menu.Position = _root.Position + _menuOrigin * _root.Scale.X;
        if (IsInsideTree() && MathF.Abs(DeviceScale() - _drawnScale) > 0.001f) RedrawTextures();
        LayMenuPanel();
    }

    /// <summary>Lays the kit's frame with its soft shadow under the menu's rows, or shows the art's own frame with no shadow: the Original look, a set without the part, no art read. Nothing before the first menu. (ARC-UI-5951)</summary>
    internal void LayMenuPanel()
    {
        if (_menuFrame is not { } frame || _menuPanel is not { } panel || !IsInsideTree()) return;
        if (_art.ContainsKey(AreaFollowerPanelRules.MenuArt)) frame.Visible = !panel.Show(AreaFollowerPanelRules.MenuArt, _menu.Size);
        else (frame.Visible, panel.Visible) = (true, false);
    }
}
