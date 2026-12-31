using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-018: the original's in-game interface bars drawn with the game's own art: the top strip (Character, Logbook, Map,
/// Inventory, Fate Points, Sleep) at the top of the window and the bottom strip (Combat, Skills, Spells, Schematics) at its bottom,
/// each centred and scaled by the largest whole factor at which the original's 800×600 screen fits the window. A strip takes every
/// press on it (the original's world view never reaches under the bars); its buttons follow <see cref="AreaGameBar"/>. The bottom
/// strip holds the message window (<see cref="AreaMessageLogView"/>, ARC-UI-023), where the host writes the hover name, and the hotkey
/// bar (ARC-UI-027, a part the host adds with <see cref="AddPart"/>).
/// </summary>
public partial class AreaGameBarPanel : CanvasLayer
{
    internal readonly Dictionary<AreaBarButton, TextureRect> _buttons = [];
    internal readonly Dictionary<AreaBarStrip, Control> _strips = [];
    private IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    private AreaGameBar _bar = new();
    internal AreaMessageLogView _messageLog = null!;
    // ARC-UI-024: the hovered critter's portrait and name in the message window (PA6).
    internal TextureRect _hoverImage = null!;
    private float _sideLeft, _sideRight;
    // ARC-UI-1111: the clock window of the top strip (GB8) and the face the host last gave it.
    internal AreaClockView _clock = null!;
    private AreaClockFace? _clockFace;
    // ARC-UI-1365: the experience progress strip of the bottom strip (GB13) and the progress the host last gave it.
    internal AreaExperienceStripView _experience = null!;
    internal AreaStripGlow _glow = null!;
    private (ObjectMark? Game, int Map)? _experienceOf;
    private int? _experienceProgress;
    // ARC-UI-2452: the Steamwoven layout (the HD option on): the plan in use (null: the whole-factor layout), the black bars around the frame in a window that is not the frame's shape and the kit background an open menu gets over the middle band.
    internal SteamwovenHudPlan? _plan;
    internal Control _bars = null!;
    // ARC-UI-2576: the kit background of the open menu window: one view per baked piece (two for a two-part window, SWI-BDR-5). ARC-UI-3143: no generated wood stands where the kit has no background: the window's pack art draws.
    internal readonly SteamwovenKitPieceView[] _backdrops = new SteamwovenKitPieceView[4];
    // ARC-UI-2890: the dimming of the world at the sides while a menu window is open.
    internal readonly ColorRect[] _dim = [new() { Name = "DimLeft" }, new() { Name = "DimRight" }];
    private ShaderMaterial? _dimMaterial;
    internal CanvasLayer _backdropLayer = null!;
    internal readonly ColorRect[] _barRects = [new() { Name = "BarLeft" }, new() { Name = "BarRight" }, new() { Name = "BarTop" }, new() { Name = "BarBottom" }];
    internal SteamwovenBackdropFamily? _backdropFamily;
    // ARC-UI-2461: the kit's strip art (null of a kit-less strip: the pack's strip art stands, SWI-RUN-3), the window whose kit background the open menu takes, and what was composed last (for the self-test).
    internal SteamwovenKitView _kitBoards = null!, _kitShadows = null!;
    internal readonly Dictionary<AreaBarStrip, SteamwovenKitStripPlan?> _kitStrips = new() { [AreaBarStrip.Top] = null, [AreaBarStrip.Bottom] = null };
    /// <summary>ARC-UI-5869: the faces of the round bar buttons (the top strip's two and the bottom strip's four), in window pixels over the strips' rings: a button's own node is snapped to whole pixels by itself, so a face drawn there does not stay on its ring.</summary>
    internal readonly AreaKitFaceLayer _kitRounds = new() { Name = "KitRounds" };
    /// <summary>ARC-UI-5240: the centre of the hot key lamp's socket in window pixels, or null while the kit does not draw the bottom strip.</summary>
    internal Vector2? KitLampSocket => SteamwovenKitComposer.LampSocketCentre(_kitStrips[AreaBarStrip.Bottom]) is { } at ? new Vector2((float)at.X, (float)at.Y) : null;
    private SteamwovenKitWindow? _kitWindow;
    // ARC-UI-3034: the background art of the paper the reading window shows: its kit sheet is loaded with the desk and the side bar or none of them is.
    private int? _kitPaper;
    internal IReadOnlyList<SteamwovenKitDraw> _kitBackground = [];
    private readonly Dictionary<string, AreaKitOverlay> _kitOverlays = [];
    private AreaKitBackdrop? _kitWindowBackdrop;

    // ARC-UI-3032: the window whose kit background shows now and the doll covers of the set that are the table's size, for the window drawn over it (the loot window drops its own background art and takes the covers).
    // One bar panel lives at a time; the windows read these statics (as they read ZoneWindow) and redraw on KitBackgroundChanged.
    private static SteamwovenKitWindow? s_kitWindowShown;
    private static readonly Dictionary<int, Texture2D> KitCovers = [];
    /// <summary>ARC-UI-3032: the kit background of this window is drawn under the open window now (null: none, so the window draws its own art).</summary>
    internal static SteamwovenKitWindow? KitBackgroundWindow => s_kitWindowShown;
    /// <summary>ARC-UI-3032: the kit's cover for the original art <paramref name="art"/> (349, 341) while the kit background shows, with its size in original units; null: the original art stays.</summary>
    internal static (Texture2D Texture, double Width, double Height)? KitCover(int art) =>
        KitCovers.TryGetValue(art, out var texture) && SteamwovenKitTable.Covers.TryGetValue(art, out var cover) ? (texture, SteamwovenKitComposer.CoverUnits(cover).Width, SteamwovenKitComposer.CoverUnits(cover).Height) : null;
    /// <summary>ARC-UI-3032: the kit background or its covers changed; the windows over it redraw.</summary>
    internal static event Action? KitBackgroundChanged;

    private static void PublishKitBackground(SteamwovenKitWindow? window, IReadOnlyDictionary<int, Texture2D>? covers, IReadOnlyDictionary<string, Texture2D>? fixtures = null, IReadOnlyDictionary<string, Texture2D>? lensRings = null,
        Func<int, (Texture2D Texture, string Part)?>? records = null)
    {
        var same = s_kitWindowShown == window && KitCovers.Count == (covers?.Count ?? 0) && (covers is null || covers.All(pair => KitCovers.TryGetValue(pair.Key, out var held) && ReferenceEquals(held, pair.Value))) && AreaKitFixtures.Same(fixtures) && AreaKitLensRing.Same(lensRings);
        if (same) return;
        // ARC-UI-2714, ARC-UI-3143: the kit's window backgrounds carry the lens at the one common place; a window drawn from the pack's art keeps its own (the art's) place.
        AreaLensPlace.Unified = window is not null;
        AreaLensPlace.Surface = AreaKitLens.CornerOf(window); // ARC-UI-3101: a composed surface puts the lens at its own place
        AreaKitLensRing.Publish(lensRings); // ARC-UI-3296: the lens ring parts go out with the background, before the windows redraw
        AreaKitFixtures.Publish(fixtures, records); // ARC-UI-4230: the schematic records' constructor layers (the part of the record on show is loaded when asked); ARC-UI-3098: the window's fixtures (the baked pits, dials, signs) go out with its background, before the windows redraw
        s_kitWindowShown = window; KitCovers.Clear();
        if (covers is not null) foreach (var pair in covers) KitCovers[pair.Key] = pair.Value;
        KitBackgroundChanged?.Invoke();
    }

    private const string DimShader = """
        shader_type canvas_item;
        uniform sampler2D screen_tex : hint_screen_texture, filter_nearest;
        uniform float darken = 0.45;
        uniform float desaturate = 0.55;
        void fragment() {
            vec3 c = texture(screen_tex, SCREEN_UV).rgb;
            float grey = dot(c, vec3(0.299, 0.587, 0.114));
            COLOR = vec4(mix(c, vec3(grey), desaturate) * (1.0 - darken), 1.0);
        }
        """;

    /// <summary>A pointer event on the bars changed something: the host plays the sounds and runs the button's function.</summary>
    public event Action<AreaBarEffect>? Effect;
    /// <summary>The pointer came to rest while the bars are shown: its place on the original's 800×600 screen (R6445-5: the hover name is
    /// written at each rest, and a rest over the bottom strip gives the message window back to a pane, ML2/ML8).</summary>
    public event Action<int, int>? PointerRested;

    internal readonly PointerRest _pointerRest = new();

    /// <summary>The clock of the pointer's moves and rests, in milliseconds; only a smoke puts its own here.</summary>
    internal Func<long> _pointerClock = HostClock;
    internal static long HostClock() => (long)Time.GetTicksMsec();

    /// <summary>The message window of the bottom strip (ARC-UI-023).</summary>
    public AreaMessageLogView MessageLog => _messageLog;

    /// <summary>The whole factor the bars are drawn at.</summary>
    public int Factor { get; private set; } = 1;
    /// <summary>The height the bottom strip takes in the window while the bars are shown (0 otherwise): the diagnostic panels the
    /// viewer places at the window's bottom sit above it. One bar panel exists per app.</summary>
    public static float BottomInset { get; private set; }
    /// <summary>The height the top strip takes in the window while the bars are shown (0 otherwise).</summary>
    public static float TopInset { get; private set; }
    /// <summary>Raised after the insets changed (the bars shown, hidden or scaled): the panels placed by them place themselves again.</summary>
    public static event Action? InsetsChanged;

    /// <summary>ARC-UI-2510: the left edge of the column the Steamwoven layout lays the windows out in, while the bars are shown (0 otherwise).</summary>
    public static float FreeLeft { get; private set; }
    private static float _freeWidth;

    /// <summary>The part of a window of <paramref name="size"/> the bars leave free: its top and its size. ARC-UI-2510: in the Steamwoven layout the free width is the column's (the windows stand in the column,
    /// not over the world beside it); it starts at <see cref="FreeLeft"/>. Without the layout it is the whole window's width.</summary>
    public static (float Top, Vector2 Size) FreeArea(Vector2 size) => (TopInset, new(_freeWidth > 0 ? _freeWidth : size.X, Math.Max(1, size.Y - TopInset - BottomInset)));

    /// <summary>F10 hides the bars, which play else: the item windows keep the strips' room, as the original's window never moves with the bar (ledger R6394-2).</summary>
    internal static bool RoomKept
    {
        get => _roomKept;
        set { if (_roomKept == value) return; _roomKept = value; InsetsChanged?.Invoke(); }
    }
    private static bool _roomKept;

    /// <summary>The free part for an item window in the original look: <see cref="FreeArea"/>, or while <see cref="RoomKept"/> the part the shown strips would leave without the Steamwoven layout.</summary>
    internal static (float Top, Vector2 Size) WindowArea(Vector2 size)
    {
        if (BottomInset > 0 || !RoomKept) return FreeArea(size);
        var factor = ScreenFactor(size);
        return (AreaGameBarLayout.TopHeight * factor, new(size.X, Math.Max(1, size.Y - (AreaGameBarLayout.TopHeight + AreaGameBarLayout.BottomHeight) * factor)));
    }

    /// <summary>ARC-UI-2603: the rectangle in window pixels the strips leave free, for what must stay clear of them (a text bubble's placement). In the Steamwoven layout it is
    /// the frame's width (the whole frame, ARC-UI-2890) between the strips; without the layout (the HD option off) the strips are the original's and the whole window stands, as before.</summary>
    public static Rect2 FreeRect(Vector2 size)
    {
        if (_freeWidth <= 0) return new Rect2(Vector2.Zero, size);
        // ARC-UI-2890: in the column mode the free width of the windows is the column's, but what stands against the frame's edges (bubbles, floaters) is placed over the whole frame's width, between the strips.
        if (_edgeFrame is { } frame) return new Rect2(frame.Position.X, TopInset, frame.Size.X, Math.Max(1, size.Y - TopInset - BottomInset));
        var (top, free) = FreeArea(size);
        return new Rect2(FreeLeft, top, free.X, free.Y);
    }

    /// <summary>ARC-UI-2510: where the original's 800 × 600 screen lies for what hangs from its top strip (the follower portraits and their buttons): the screen's top left, the strips' scale, and
    /// the window y of the bottom strip's bottom edge (the screen's bottom edge). Null while the layout is not the Steamwoven one or the bars are hidden:
    /// <see cref="AreaOverWorldScreen"/> stands. <see cref="ScreenFrame"/> is the same screen with its origin counted from the bottom strip (for what sits on that strip).</summary>
    public static (Vector2 Origin, float Scale, float BottomEdge)? TopScreen { get; private set; }

    /// <summary>ARC-UI-2890 (AC4): the frame in the column mode (the world is drawn over all of it; the strips cover only the column), else null.</summary>
    private static Rect2? _edgeFrame;

    /// <summary>ARC-UI-2890 (AC4): the rectangle the elements against the frame's edges (the combat list, the spell pane) are placed in: the whole frame in the column mode, else <see cref="FreeRect"/>.</summary>
    public static Rect2 EdgeRect(Vector2 size) => _edgeFrame ?? FreeRect(size);

    /// <summary>ARC-UI-2890: the top of <see cref="EdgeRect"/>'s usable height: the frame's top in the column mode, else the top strip's inset.</summary>
    public static float EdgeTop => _edgeFrame?.Position.Y ?? TopInset;

    /// <summary>ARC-UI-2890: the bottom of the usable height for what stands at the left edge above the bottom strip: the frame's bottom in the column mode, else the window's bottom less the bottom strip.</summary>
    public static float EdgeBottom(Vector2 size) => _edgeFrame?.End.Y ?? size.Y - BottomInset;

    /// <summary>ARC-UI-2510: raised after <see cref="TopScreen"/> changed (the layout turned on or off, a new window size): parts placed by it place themselves again.</summary>
    public static event Action? TopScreenChanged;

    private static void SetTopScreen((Vector2, float, float)? next, Rect2? edgeFrame = null)
    {
        if (TopScreen == next && _edgeFrame == edgeFrame) return;
        TopScreen = next;
        var frameChanged = _edgeFrame != edgeFrame;
        _edgeFrame = edgeFrame;
        TopScreenChanged?.Invoke();
        if (frameChanged) InsetsChanged?.Invoke();
    }

    /// <summary>
    /// Where a window that hangs from the top strip (the sleep and fate views) lies: its top left at (<paramref name="screenX"/>, <paramref name="screenY"/>) of the original's 800 × 600 screen, and its scale.
    /// In the Steamwoven layout that is the strips' screen at the strips' scale, the top left on a whole pixel (between two pixels the text's strokes blur), also while the bars are hidden (the fate window stays open under the Esc menu). With the HD option off it is the whole-factor
    /// screen centred at the window's top. ARC-UI-6067.
    /// </summary>
    public static (Vector2 Position, float Scale) StripsWindow(Vector2 size, int screenX, int screenY)
    {
        if (TopScreen is { } screen) return ((screen.Origin + new Vector2(screenX, screenY) * screen.Scale).Round(), screen.Scale);
        if (SteamwovenOn && SteamwovenHud.Plan((int)size.X, (int)size.Y) is { } plan)
        {
            var place = plan.ScreenPlace(screenX, screenY);
            return (new Vector2((float)place.X, (float)place.Y).Round(), (float)place.Scale);
        }
        var factor = ScreenFactor(size);
        return (new Vector2(ScreenLeft(size, factor) + screenX * factor, screenY * factor), factor);
    }

    /// <summary>ARC-UI-2510: the scale the original's screen pixels (floating lines, text bubbles, the follower portraits) are drawn at: the strips' scale in the Steamwoven layout, the bars shown or hidden, else the whole factor.</summary>
    public static float ScreenScale(Vector2 size) => TopScreen?.Scale ?? AreaOverWorldScreen.Scale(size);

    /// <summary>The whole factor at which the original's 800 × 600 screen fits a window of <paramref name="size"/> (at least 1).</summary>
    public static int ScreenFactor(Vector2 size) => AreaUiScale.ScreenFactor(size.X, size.Y);

    /// <summary>
    /// ARC-UI-127: the window y of a window of <paramref name="heightUnits"/> original pixels that sits between the strips. In the original's
    /// 800 × 600 screen it ends exactly where the bottom strip begins (the sheet: 41 + 400 = 441); a window taller than 600 × factor leaves free
    /// height between the strips, and the window stays on the bottom strip instead of hanging under the top strip with a gap above the HUD.
    /// With the bars hidden the window keeps the top inset (0).
    /// </summary>
    public static float DockedWindowTop(Vector2 size, float factor, int heightUnits) =>
        BottomInset > 0 ? MathF.Max(TopInset, MathF.Round(size.Y - BottomInset - heightUnits * factor)) : TopInset;

    /// <summary>
    /// ARC-UI-132: the scale and position of a window of <paramref name="widthUnits"/> × <paramref name="heightUnits"/> original pixels that
    /// fills the whole height between the strips and keeps its aspect ratio (the free height at 16:9 is wider than the window, so only the side
    /// margins stay). The scale is the free height over the window's (at most the window width over its width), never below the bars' whole
    /// factor. A redrawn 4× art keeps its quality at a fractional scale (mipmapped linear sampling), so with <paramref name="fractional"/> the
    /// scale is exact; the original's bitmaps stay on a whole scale (the largest that fits, standing on the bottom strip as ARC-UI-127 set).
    /// With the bars hidden the bars' factor and the top inset apply, as before.
    /// </summary>
    public static (float Scale, Vector2 Position) FittedWindow(Vector2 size, int widthUnits, int heightUnits, bool fractional)
    {
        // ARC-UI-2575: the Steamwoven layout puts every window in the window zone at the layout's unit scale, bars shown or not.
        if (ZoneWindow(size, widthUnits, heightUnits) is { } zone) return ((float)zone.Scale, new Vector2((float)zone.X, (float)zone.Y));
        var factor = ScreenFactor(size);
        if (BottomInset <= 0) return (factor, new Vector2(ScreenLeft(size, factor), TopInset));
        // ARC-UI-2510: the free width is the frame's, from its left edge.
        var (_, free) = FreeArea(size);
        var fit = MathF.Min((size.Y - TopInset - BottomInset) / heightUnits, free.X / widthUnits);
        var scale = MathF.Max(factor, fractional ? fit : MathF.Floor(fit));
        return (scale, new Vector2(FreeLeft + MathF.Round((free.X - widthUnits * scale) / 2), DockedWindowTop(size, scale, heightUnits)));
    }

    /// <summary>
    /// ARC-UI-2575: the place of a menu window of <paramref name="widthUnits"/> × <paramref name="heightUnits"/> original units in the window zone of the Steamwoven layout (at the layout's unit scale `f · 3.6`),
    /// or null while that layout is not in use (the HD option off: the window keeps its own whole or fitted scale). The one hook every menu window reads; it does not
    /// depend on whether the bars show, so the windows that hide them (loot, barter, reading, save and load) follow the same zone.
    /// </summary>
    public static SteamwovenWindowPlace? ZoneWindow(Vector2 size, int widthUnits, int heightUnits) =>
        SteamwovenOn ? SteamwovenWindowZone.Body((int)size.X, (int)size.Y, widthUnits, heightUnits) : null;

    /// <summary>ARC-UI-2575: the place of an 800 × 600 original screen whose 800 × 400 body (at <paramref name="bodyTopUnits"/> from its top) lies in the window zone, or null (see <see cref="ZoneWindow"/>).</summary>
    public static SteamwovenWindowPlace? ZoneScreen(Vector2 size, int bodyTopUnits) =>
        SteamwovenOn ? SteamwovenWindowZone.Screen((int)size.X, (int)size.Y, bodyTopUnits) : null;

    private static (int Width, int Height, SteamwovenLayoutOptions Options, SteamwovenFullScreenPlan? Plan)? _columnMenuPlan;

    /// <summary>
    /// ARC-UI-2891: the plan of the full-screen and two-strip menus for a window of <paramref name="size"/> (the 800 × 600 plate fitted to the window's height, black beside it), or null while the layout is
    /// off (the HD option off) or the window is below f = 0.25. Looked up once per size and options (the views ask several times a frame).
    /// </summary>
    public static SteamwovenFullScreenPlan? ColumnMenuPlan(Vector2 size)
    {
        var options = SteamwovenHud.Options;
        if (!SteamwovenOn) return null;
        var (width, height) = ((int)size.X, (int)size.Y);
        if (_columnMenuPlan is { } last && last.Width == width && last.Height == height && Equals(last.Options, options)) return last.Plan;
        var plan = SteamwovenColumnMenu.Plan(width, height, options);
        _columnMenuPlan = (width, height, options, plan);
        return plan;
    }

    /// <summary>
    /// ARC-UI-2891: the place of a two-strip screen (the save and load lists, the pre-made, new-character and shop windows: an 800 × 600 screen whose 800 × 400 body lies between its own two strips,
    /// <paramref name="bodyTopUnits"/> from its top): the fitted plate (the window's height from edge to edge, centred); null while the layout is off.
    /// </summary>
    public static SteamwovenWindowPlace? TwoStripScreen(Vector2 size) =>
        ColumnMenuPlan(size) is { } plan ? SteamwovenColumnMenu.Place(plan) : null;

    /// <summary>The window x of the original screen's left edge, centred at <paramref name="factor"/>.</summary>
    public static float ScreenLeft(Vector2 size, int factor) => MathF.Round((size.X - AreaGameBarLayout.ScreenWidth * factor) / 2);

    /// <summary>ARC-UI-024: frame <paramref name="frame"/> of an interface art the bars read (the vials' art among them), or null.</summary>
    public Texture2D? ArtFrame(int number, int frame = 0) => _art.TryGetValue(number, out var frames) && frame >= 0 && frame < frames.Length ? frames[frame] : null;
    /// <summary>ARC-MAGIC-026: every frame of an interface art the bars read (the maintain bar's slot and plugged arts), or null.</summary>
    public Texture2D[]? ArtFrames(int number) => _art.GetValueOrDefault(number);
    internal const string ArtMeta = "bar_art";
    /// <summary>
    /// ARC-UI-2767, ARC-UI-3143: puts each button at the original's place (and hit area). The ring fit of the generated strip, which shifted the Fate Points and Sleep balls a Legacy pixel to the centre of the ring it drew round their hole, is
    /// retired with the generated chrome: the strip is the kit's or the pack's art and the ball stands where its own art puts it.
    /// </summary>
    private void PlaceButtons()
    {
        foreach (var spec in AreaGameBarLayout.Buttons)
        {
            var (left, top, _, _) = AreaGameBarLayout.StripRect(spec.Strip);
            _buttons[spec.Button].Position = new Vector2(spec.X - left, spec.Y - top);
        }
    }
    internal const string FrameMeta = "bar_frame";
    internal const string LookMeta = "bar_look", UnitSizeMeta = "bar_unit_size", KitMeta = "bar_kit";

    /// <summary>
    /// ARC-UI-2461 (SWI-KIT-5, SWI-RUN-2): a bar button drawn as kit layers: the face part of the art the bar shows (the plate, or the lit face), over it the button's glyph (ARC-UI-3096) and the overlay of its look, each the
    /// baked texture stretched to the button's own rectangle, so the hit area, the ring and the sounds are the button's as before. A button with no face or no glyph in the set, or whose textures do not load, keeps the pack's frame
    /// (a plate without its symbol is never drawn); one the kit drew before and no longer does gets it back.
    /// </summary>
    private void ApplyKitButtons()
    {
        var set = _plan is { } plan && Visible ? SteamwovenKitStore.SetFor(plan.Layout.Step) : null;
        // The rings and the lamp's housing of the bottom strip and the rivets of the top one stand between device pixels, so this layer draws them and the boards do not (ARC-UI-5939).
        var rounds = new List<AreaKitFaceLayer.Item>();
        foreach (var (strip, kit) in _kitStrips)
            foreach (var layer in kit?.Layers ?? [])
                if (set is not null && layer.Place is { } at && SteamwovenKitStore.Texture(set, layer.PartId) is { } part)
                    rounds.Add(new(AreaGameBarLayout.StripArt(strip), part, new Rect2((float)at.X, (float)at.Y, (float)at.Width, (float)at.Height)));
        foreach (var (button, rect) in _buttons)
        {
            rect.SelfModulate = Colors.White;
            var glyph = rect.GetNodeOrNull<TextureRect>("KitGlyph");
            var overlay = rect.GetNodeOrNull<TextureRect>("KitOverlay");
            List<Texture2D>? textures = null;
            if (set is not null && rect.HasMeta(ArtMeta) && rect.HasMeta(LookMeta) && rect.HasMeta(UnitSizeMeta))
            {
                var layers = SteamwovenKitComposer.ButtonLayers(set, (int)rect.GetMeta(ArtMeta), (AreaBarButtonLook)(int)rect.GetMeta(LookMeta), button);
                var loaded = layers.Select(layer => SteamwovenKitStore.Texture(set, layer.Id)).ToList();
                if (loaded.Count > 0 && loaded.All(texture => texture is not null)) textures = [.. loaded.Select(texture => texture!)];
            }
            if (textures is not null)
            {
                var size = (Vector2)rect.GetMeta(UnitSizeMeta);
                rect.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize; rect.StretchMode = TextureRect.StretchModeEnum.Scale;
                rect.Texture = textures[0]; rect.Size = size; rect.SetMeta(KitMeta, true);
                if (SteamwovenKitComposer.RingedFace(_kitStrips[AreaGameBarLayout.Spec(button).Strip], button) is { } seat)
                {
                    // ARC-UI-5869: drawn on its ring by the layer over the boards; the node keeps the texture, the pointer's area and the look, and draws nothing.
                    rect.SelfModulate = Colors.Transparent;
                    if (glyph is not null) glyph.Visible = false;
                    if (overlay is not null) overlay.Visible = false;
                    var place = new Rect2((float)seat.X, (float)seat.Y, (float)seat.Side, (float)seat.Side);
                    rounds.AddRange(textures.Select(texture => new AreaKitFaceLayer.Item((int)rect.GetMeta(ArtMeta), texture, place)));
                    continue;
                }
                glyph = KitLayer(rect, glyph, "KitGlyph", textures[1], size);
                // The glyph comes before the overlay among the children, so the look's overlay lies over the symbol.
                if (textures.Count > 2) { overlay = KitLayer(rect, overlay, "KitOverlay", textures[2], size); rect.MoveChild(overlay, rect.GetChildCount() - 1); }
                else if (overlay is not null) overlay.Visible = false;
                continue;
            }
            if (glyph is not null) glyph.Visible = false;
            if (overlay is not null) overlay.Visible = false;
            if (!rect.HasMeta(KitMeta)) continue;
            // The kit drew it before: the pack's frame comes back.
            rect.RemoveMeta(KitMeta);
            rect.ExpandMode = TextureRect.ExpandModeEnum.KeepSize; rect.StretchMode = TextureRect.StretchModeEnum.Scale;
            if (rect.HasMeta(ArtMeta) && rect.HasMeta(FrameMeta) && _art.TryGetValue((int)rect.GetMeta(ArtMeta), out var frames) && (int)rect.GetMeta(FrameMeta) < frames.Length)
            {
                var frame = frames[(int)rect.GetMeta(FrameMeta)];
                rect.Texture = frame; rect.Size = frame.GetSize();
            }
        }
        _kitRounds.Show(rounds);
    }

    /// <summary>ARC-UI-3096: one stretched kit layer over a button's face, made on first use and shown with <paramref name="texture"/> at <paramref name="size"/>.</summary>
    private static TextureRect KitLayer(TextureRect rect, TextureRect? layer, string name, Texture2D texture, Vector2 size)
    {
        if (layer is null) rect.AddChild(layer = new TextureRect { Name = name, MouseFilter = Control.MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale });
        layer.Texture = texture; layer.Size = size; layer.Visible = true;
        return layer;
    }
    internal static Texture2D? KitLayerTexture(TextureRect rect, string name) => rect.GetNodeOrNull<TextureRect>(name) is { Visible: true } layer ? layer.Texture : null;
    private const ulong DownMinimumMs = 80;
    private readonly Dictionary<AreaBarButton, DownFeedback> _downFeedback = new()
    {
        [AreaBarButton.Combat] = new(),
        [AreaBarButton.Character] = new(),
        [AreaBarButton.Inventory] = new(),
        [AreaBarButton.Logbook] = new(),
        [AreaBarButton.Schematics] = new(),
        [AreaBarButton.FatePoints] = new(),
        [AreaBarButton.Sleep] = new(),
    };

    private sealed class DownFeedback
    {
        /// <summary>ARC-DEV-5446: a process frame ran since the press, so the next draw holds the Down face. A draw before it (a forced one) still shows the old face.</summary>
        public bool Processed { get; set; }
        public ulong? DrawnSince { get; set; }
        public bool Released { get; set; }
        public bool MinimumElapsed(ulong now) => DrawnSince is { } since && now - since >= DownMinimumMs;
    }

    public override void _Ready()
    {
        // Over the windows (layer 4), which the bar buttons open and close: a centred window must not cover a button. The host hides
        // the bars under the windows they cannot reach (conversation, barter, save list, reading, menu).
        Layer = 5;
        foreach (var strip in new[] { AreaBarStrip.Top, AreaBarStrip.Bottom })
        {
            var (_, _, width, height) = AreaGameBarLayout.StripRect(strip);
            var root = new Control { Name = strip + "Strip", MouseFilter = Control.MouseFilterEnum.Stop, Size = new Vector2(width, height), TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
            root.AddChild(new ColorRect { Name = "Black", Color = Colors.Black, Size = new Vector2(width, height), MouseFilter = Control.MouseFilterEnum.Ignore });
            root.AddChild(new AreaStripSidesView(strip) { Name = "Sides" });
            root.AddChild(new TextureRect { Name = "Art", MouseFilter = Control.MouseFilterEnum.Ignore });
            _strips[strip] = root;
            AddChild(root);
        }
        // ARC-UI-2461: the kit's strip art, under the strip roots (so the buttons and gauges stay over it).
        _kitBoards = new SteamwovenKitView { Name = "KitBoards" };
        AddChild(_kitBoards); MoveChild(_kitBoards, 0);
        _glow = new(_kitBoards);
        StripGlow.Changed += _glow.Write;
        AddChild(_kitRounds); MoveChild(_kitRounds, 1);
        // Under the buttons: the message window's scroll areas lie between them (ARC-UI-023).
        _messageLog = new AreaMessageLogView();
        _strips[AreaBarStrip.Bottom].AddChild(_messageLog);
        foreach (var spec in AreaGameBarLayout.Buttons)
        {
            var (left, top, _, _) = AreaGameBarLayout.StripRect(spec.Strip);
            var rect = new TextureRect { Name = spec.Button.ToString(), Position = new Vector2(spec.X - left, spec.Y - top), MouseFilter = Control.MouseFilterEnum.Stop };
            var button = spec.Button;
            rect.MouseEntered += () => Raise(_bar.Enter(button));
            rect.MouseExited += () => Raise(_bar.Exit(button));
            rect.GuiInput += input => ButtonInput(button, rect, input);
            _buttons[button] = rect;
            _strips[spec.Strip].AddChild(rect);
        }
        // ARC-UI-1111: the clock window, with the invisible button over it (GB11): it follows the same pointer rules, silently.
        _clock = new AreaClockView();
        _clock.MouseEntered += () => Raise(_bar.Enter(AreaBarButton.Clock));
        _clock.MouseExited += () => Raise(_bar.Exit(AreaBarButton.Clock));
        _clock.GuiInput += input => ButtonInput(AreaBarButton.Clock, _clock, input);
        _strips[AreaBarStrip.Top].AddChild(_clock);
        _experience = new AreaExperienceStripView { Glow = _glow };
        _strips[AreaBarStrip.Bottom].AddChild(_experience);
        var (ix, iy) = AreaGameBarLayout.HoverImage;
        _hoverImage = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Keep,
            Name = "HoverPortrait", Position = new Vector2(ix, iy - AreaGameBarLayout.BottomTop), MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = new Vector2(AreaGameBarLayout.HoverPortraitSize, AreaGameBarLayout.HoverPortraitSize), Visible = false,
        };
        _strips[AreaBarStrip.Bottom].AddChild(_hoverImage);
        // ARC-UI-2452: over everything of the panel, the bars that leave the world out of the frame; a menu's backdrop is its own layer under the windows (layer 3).
        _bars = new Control { Name = "Bars", MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        foreach (var bar in _barRects) { bar.Color = Colors.Black; bar.MouseFilter = Control.MouseFilterEnum.Stop; _bars.AddChild(bar); }
        AddChild(_bars);
        // ARC-UI-5347: the soft shadows outside the strips' ends, a view of their own so the strips' sampling does not depend on them.
        _kitShadows = new SteamwovenKitView { Name = "KitShadows" };
        AddChild(_kitShadows); MoveChild(_kitShadows, _bars.GetIndex());
        _backdropLayer = new CanvasLayer { Name = "MenuBackdrop", Layer = 3, Visible = false };
        // ARC-UI-2890: the world left and right of the column is dimmed and desaturated while a menu window is open (it reads the frame drawn so far; the pointer passes through, the clicks are the open window's as before).
        _dimMaterial = new ShaderMaterial { Shader = new Shader { Code = DimShader } };
        foreach (var dim in _dim) { dim.Color = Colors.White; dim.MouseFilter = Control.MouseFilterEnum.Ignore; dim.Material = _dimMaterial; dim.Visible = false; _backdropLayer.AddChild(dim); }
        for (var i = 0; i < _backdrops.Length; i++)
        {
            _backdrops[i] = new SteamwovenKitPieceView { Name = i == 0 ? "Backdrop" : "Backdrop" + i, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
            _backdropLayer.AddChild(_backdrops[i]);
        }
        AddChild(_backdropLayer);
        HdFramePlaces.Watch(this);
        GetViewport().SizeChanged += Place;
        InterfaceHd.Changed += Place;
        AreaRoundView.RectsChanged += ApplyBackdropHoles;
        VisibilityChanged += OnVisibilityChanged;
        RenderingServer.Singleton.FramePostDraw += RecordDownDraw;
        Place();
        Render();
    }

    /// <summary>Gives the panel its textures (by interface art number, each art's frames), the bar state and the message log it draws.</summary>
    public void Bind(IReadOnlyDictionary<int, Texture2D[]> art, AreaGameBar bar, AreaMessageLog log)
    {
        _art = art ?? throw new ArgumentNullException(nameof(art));
        _bar = bar ?? throw new ArgumentNullException(nameof(bar));
        _messageLog.Bind(log ?? throw new ArgumentNullException(nameof(log)), art);
        if (IsNodeReady()) Render();
    }

    /// <summary>ARC-UI-024: shows a hovered critter's portrait (drawn at its own size from the image's top left) in the message window, as
    /// the original's hovered-object panel does for the PC and its followers with a portrait (PA6); null hides it. ARC-UI-057: the panel's
    /// name and bars are the message window's object window (<see cref="AreaMessageKind.Object"/>), drawn under the portrait.</summary>
    public void ShowHoverPortrait(Texture2D? portrait)
    {
        _hoverImage.Texture = portrait;
        _hoverImage.Visible = portrait is not null;
    }

    /// <summary>ARC-UI-027: puts <paramref name="part"/> on <paramref name="strip"/>, in the strip's own frame (scaled and placed with it),
    /// above the strip's art and buttons.</summary>
    public void AddPart(AreaBarStrip strip, Control part) => _strips[strip].AddChild(part ?? throw new ArgumentNullException(nameof(part)));

    /// <summary>A control of the shown strips takes the pointer at the window point; the black beside and above them is no strip.</summary>
    internal bool StripTakesPointer(Vector2 at) => Visible && _strips.Values.Any(strip => TerrainViewerApp.WindowAboveCovers(strip, int.MinValue, at, above: true));

    /// <summary>ARC-UI-053: puts <paramref name="part"/> on the bottom strip under the message window's drawing (a pane's name is written
    /// over it) and above the strip's art.</summary>
    public void AddPartUnderMessageLog(Control part)
    {
        var strip = _strips[AreaBarStrip.Bottom];
        strip.AddChild(part ?? throw new ArgumentNullException(nameof(part)));
        strip.MoveChild(part, _messageLog.GetIndex());
    }

    /// <summary>ARC-UI-3690: a window that loses the focus during a press gets no release through <c>gui_input</c> (Godot drops the GUI's mouse focus with an internal event),
    /// so the held button is let go here, over nothing: nothing is activated and no release sound plays. Hiding the bars resets the pointer instead.</summary>
    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut && _bar.Held is not null) Raise(_bar.Release(null));
    }

    public override void _Input(InputEvent input)
    {
        if (input is not InputEventMouseMotion motion || !Visible) return;
        var strip = _strips[AreaBarStrip.Bottom];
        var at = strip.GetGlobalTransform().AffineInverse() * motion.Position + new Vector2(0, AreaGameBarLayout.BottomTop);
        _pointerRest.Move(_pointerClock(), Mathf.FloorToInt(at.X), Mathf.FloorToInt(at.Y));
        // Nothing is drawn again for a motion that brings the pointer onto no button.
        var hovered = _bar.Hovered;
        var effect = _bar.Moved();
        if (_bar.Hovered != hovered) Raise(effect);
    }

    /// <summary>Tells the host of a pointer that has rested by <paramref name="now"/> (the clock of <see cref="_pointerClock"/>).</summary>
    internal void TellRest(long now)
    {
        if (_pointerRest.Take(now) is { } at) PointerRested?.Invoke(at.X, at.Y);
    }

    /// <summary>ARC-UI-1111: the sky the clock window shows (null: black), drawn from the clock arts the panel was given.</summary>
    public void SetClock(AreaClockFace? face)
    {
        _clockFace = face;
        RenderClock();
    }

    /// <summary>The hero's progress toward the next level in thousandths (null: no strip pieces), drawn from the strip's arts. <paramref name="of"/> is the game and the map it belongs to: with another one, or when the bars
    /// were hidden, the sections stand at once. (ARC-UI-1365, ARC-UI-5807)</summary>
    public void SetExperience(int? progress, (ObjectMark? Game, int Map) of)
    {
        _experienceProgress = progress;
        _experience.Set(progress, _art, _experienceOf != of);
        _experienceOf = of;
    }

    private void RenderClock() =>
        _clock.Set(_clockFace, ArtFrame(AreaClockLayout.StripArt), _clockFace is { } face ? ArtFrame(face.MoonArt) : null, ArtFrame(AreaClockLayout.NeedleArt), KitSky());

    // The kit's sky for the face on show while the kit draws the top strip.
    private (Texture2D Day, Texture2D Night)? KitSky() =>
        _clockFace is { } face && _plan is { } plan && _kitStrips[AreaBarStrip.Top] is not null && SteamwovenKitStore.SetFor(plan.Layout.Step) is { } set && SteamwovenKitComposer.ClockSky(set, face.MoonArt) is { } sky
        && SteamwovenKitStore.Texture(set, sky.Day.Id) is { } day && SteamwovenKitStore.Texture(set, sky.Night.Id) is { } night ? (day, night) : null;

    private void ButtonInput(AreaBarButton button, Control rect, InputEvent input)
    {
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left } click) return;
        rect.AcceptEvent();
        // Godot sends the release to the control that took the press; it is over the button when it lands inside it.
        if (click.Pressed)
        {
            if (_downFeedback.TryGetValue(button, out var feedback))
            {
                feedback.Processed = false;
                feedback.DrawnSince = null;
                feedback.Released = false;
            }
            Raise(_bar.Press(button));
            return;
        }

        var effect = _bar.Release(new Rect2(Vector2.Zero, rect.Size).HasPoint(click.Position) ? button : null);
        // A press and release can arrive before the same draw. Keep the visual feedback without delaying the action.
        if (effect.Act is { } acted && _downFeedback.TryGetValue(acted, out var released))
            released.Released = !released.MinimumElapsed(Time.GetTicksMsec());
        Raise(effect);
    }

    private void RecordDownDraw()
    {
        if (!Visible) return;
        var now = Time.GetTicksMsec();
        foreach (var (button, feedback) in _downFeedback)
            if (feedback.Processed && feedback.DrawnSince is null && (feedback.Released || _bar.Look(button) == AreaBarButtonLook.Down))
                feedback.DrawnSince = now;
    }

    public override void _Process(double delta)
    {
        var changed = false;
        var now = Time.GetTicksMsec();
        foreach (var feedback in _downFeedback.Values)
        {
            feedback.Processed = true;
            if (!feedback.Released || !feedback.MinimumElapsed(now)) continue;
            feedback.Released = false;
            changed = true;
        }
        if (changed) Render();
        if (Visible) TellRest(_pointerClock());
    }

    private void OnVisibilityChanged()
    {
        if (!Visible)
        {
            _pointerRest.Reset();
            _experienceOf = null;
            foreach (var feedback in _downFeedback.Values)
            {
                feedback.DrawnSince = null;
                feedback.Released = false;
            }
            Render();
        }
        Place();
    }

    private void Raise(AreaBarEffect effect)
    {
        Render();
        if (effect.Sounds.Count > 0 || effect.Act is not null || effect.HoverCleared || effect.WritesClock) Effect?.Invoke(effect);
    }

    /// <summary>Redraws the button frames from the bar state and the message window from the log.</summary>
    public void Render()
    {
        foreach (var strip in _strips)
        {
            var art = strip.Value.GetNode<TextureRect>("Art");
            art.Texture = _art.TryGetValue(AreaGameBarLayout.StripArt(strip.Key), out var frames) && frames.Length > 0 ? frames[0] : null;
            strip.Value.GetNode<AreaStripSidesView>("Sides").Set(art.Texture, _sideLeft, _sideRight);
        }
        foreach (var spec in AreaGameBarLayout.Buttons)
        {
            var rect = _buttons[spec.Button];
            // ARC-UI-1364: the art the game's light callbacks left on the button (lit, or the map's face); the layout's own art when that one did not read.
            var shown = _bar.Lights.ArtOf(spec.Button) is { } lightArt && _art.TryGetValue(lightArt, out var lightFrames) && lightFrames.Length > 0 ? lightArt : spec.Art;
            if (!_art.TryGetValue(shown, out var frames) || frames.Length == 0) { rect.Texture = null; rect.Size = new Vector2(32, 32); rect.RemoveMeta(FrameMeta); rect.RemoveMeta(ArtMeta); rect.RemoveMeta(LookMeta); rect.RemoveMeta(UnitSizeMeta); continue; }
            var look = _downFeedback.TryGetValue(spec.Button, out var feedback) && feedback.Released
                ? AreaBarButtonLook.Down : _bar.Look(spec.Button);
            var frame = AreaGameBarLayout.Frame(look, frames.Length);
            rect.Texture = frames[frame];
            rect.Size = frames[frame].GetSize();
            rect.SetMeta(FrameMeta, frame);
            rect.SetMeta(ArtMeta, shown);
            rect.SetMeta(LookMeta, (int)look);
            rect.SetMeta(UnitSizeMeta, rect.Size);
        }
        ApplyKitButtons();
        PlaceButtons();
        RenderClock();
        _experience.Set(_experienceProgress, _art);
        _messageLog.Render();
        if (_plan is { } plan) UpdateSteamwovenParts(plan);
    }

    /// <summary>ARC-UI-2452, ARC-UI-3143: true while the Steamwoven layout (the layout model of docs/ui/steamwoven-interface-trd.md) is the one in use: the HD option on (the launcher's generated-interface choice is retired).</summary>
    public static bool SteamwovenOn => InterfaceHd.Enabled && !SteamwovenHud.Suspended;

    /// <summary>
    /// ARC-UI-2452: where the original's 800 × 600 screen lies while the bars are shown, for the gauges and lamps drawn over the strips in their coordinates: its top left and its scale
    /// (the whole factor with the screen centred and standing on the window's bottom, or the Steamwoven strip scale with the screen where the strips put it).
    /// </summary>
    public (Vector2 Origin, float Scale) ScreenFrame(Vector2 size)
    {
        if (_plan is { } plan)
        {
            var scale = (float)plan.StripScale;
            return (new Vector2(plan.StripLeft, plan.BottomStripY - AreaGameBarLayout.BottomTop * scale), scale);
        }
        return (new Vector2(ScreenLeft(size, Factor), size.Y - AreaGameBarLayout.ScreenHeight * Factor), Factor);
    }

    /// <summary>ARC-UI-4215: what the panel draws from the kit now, for the source overlay's summary: the Steamwoven plan (null: none, or the bars are hidden), which strips are the kit's, the covered window asked for under an
    /// open menu (null: none) and whether its kit background shows.</summary>
    internal (SteamwovenHudPlan? Plan, bool Top, bool Bottom, SteamwovenKitWindow? Window, bool WindowShown, int? Sheet) SourceState =>
        (Visible ? _plan : null, _kitStrips.GetValueOrDefault(AreaBarStrip.Top) is not null, _kitStrips.GetValueOrDefault(AreaBarStrip.Bottom) is not null,
            _backdropFamily is null ? null : _kitWindow, _backdropLayer.Visible && _kitBackground.Count > 0, _kitPaper);
    /// <summary>The scale the strips are drawn at, the same in both strips (the whole <see cref="Factor"/> unless the Steamwoven layout is on).</summary>
    public float StripScale => _strips[AreaBarStrip.Top].Scale.X;

    /// <summary>ARC-UI-2452, ARC-UI-2576: an open menu window of a family gets the dim of the world beside it and, where the kit has its background, that background over the middle band (layer 3, under the windows); null for no menu window. The host says it every frame. <paramref name="readingPaper"/> is the background art of the reading window's paper (ARC-UI-3034).</summary>
    public void SetMenuBackdrop(SteamwovenBackdropFamily? family, SteamwovenKitWindow? kitWindow = null, int? readingPaper = null)
    {
        var paper = kitWindow == SteamwovenKitWindow.Reading ? readingPaper : null;
        if (_backdropFamily == family && _kitWindow == kitWindow && _kitPaper == paper) return;
        _backdropFamily = family; _kitWindow = kitWindow; _kitPaper = paper;
        if (_plan is { } plan) UpdateSteamwovenParts(plan); else _backdropLayer.Visible = false;
    }

    /// <summary>ARC-UI-2452: places the bars again (the self-test turned the Steamwoven layout on or off, or gave it other panel heights).</summary>
    internal void Relayout() => Place();

    private void Place()
    {
        var size = GetViewport().GetVisibleRect().Size;
        // Only while the bars show: windows that hide them (the full-screen views) keep the whole-factor scale for their own textures.
        var plan = SteamwovenOn && Visible ? SteamwovenHud.Plan((int)size.X, (int)size.Y) : null;
        _plan = plan;
        if (plan is not null) { PlaceSteamwoven(size, plan); ApplyKitButtons(); return; }
        // Not the Steamwoven layout (the HD option off): nothing of it shows and the original's whole-factor layout stands.
        SetTopScreen(null);
        ClearKit();
        if (_bars.Visible) { _bars.Visible = false; _backdropLayer.Visible = false; }
        foreach (var strip in _strips.Values) strip.TextureFilter = CanvasItem.TextureFilterEnum.Nearest;
        Factor = ScreenFactor(size);
        var left = ScreenLeft(size, Factor);
        _strips[AreaBarStrip.Top].Position = new Vector2(left, 0);
        _strips[AreaBarStrip.Bottom].Position = new Vector2(left, size.Y - AreaGameBarLayout.BottomHeight * Factor);
        foreach (var strip in _strips.Values) strip.Scale = new Vector2(Factor, Factor);
        // ARC-UI-089: the free width beside the centred strip, in UI units (filled with HD strip tiles while the HD profile is on).
        _sideLeft = left / Factor; _sideRight = (size.X - left - AreaGameBarLayout.ScreenWidth * Factor) / Factor;
        foreach (var strip in _strips)
            strip.Value.GetNode<AreaStripSidesView>("Sides").Set(strip.Value.GetNode<TextureRect>("Art").Texture, _sideLeft, _sideRight);
        SetInsets(Visible ? AreaGameBarLayout.TopHeight * Factor : 0, Visible ? AreaGameBarLayout.BottomHeight * Factor : 0, 0, 0);
    }

    /// <summary>
    /// ARC-UI-2452: the strips on the layout model: one fractional scale for both (<see cref="SteamwovenHudPlan.StripScale"/>), the top strip on the bottom edge of the top band and the bottom strip
    /// hanging from the top edge of the bottom band, both centred; the insets are the middle band's, so every window that docks between the strips docks in the middle band.
    /// </summary>
    private void PlaceSteamwoven(Vector2 size, SteamwovenHudPlan plan)
    {
        Factor = ScreenFactor(size);
        var scale = (float)plan.StripScale;
        _strips[AreaBarStrip.Top].Position = new Vector2(plan.StripLeft, plan.TopStripY);
        _strips[AreaBarStrip.Bottom].Position = new Vector2(plan.StripLeft, plan.BottomStripY);
        foreach (var strip in _strips.Values) { strip.Scale = new Vector2(scale, scale); strip.TextureFilter = CanvasItem.TextureFilterEnum.Linear; }
        // The sides beside a strip are the frame's (the strips stand in the column, no strip tiles).
        _sideLeft = 0; _sideRight = 0;
        foreach (var strip in _strips)
            strip.Value.GetNode<AreaStripSidesView>("Sides").Set(strip.Value.GetNode<TextureRect>("Art").Texture, 0, 0);
        // ARC-UI-2510: the screen the portraits hang in (the top strip's top left, its bottom edge) and the frame the windows are centred in.
        var bottomEdge = plan.BottomStripY + AreaGameBarLayout.BottomHeight * scale;
        var frame = plan.Layout.Frame;
        // ARC-UI-2890: in the column mode the windows are centred in the column (the free width is the column's), the follower group stays on the strips' screen (ARC-UI-2925), the edge frame is the whole frame.
        var column = plan.Column;
        var topScreen = (new Vector2(plan.StripLeft, plan.TopStripY), scale, bottomEdge);
        var (freeLeft, freeWidth) = (column.Column.X, column.Column.Width);
        // The insets first, then the screens and the edge frame: a subscriber of InsetsChanged that the edge frame's change wakes reads the new insets.
        SetInsets(Visible ? plan.TopInset : 0, Visible ? plan.BottomInset : 0, Visible ? freeLeft : 0, Visible ? freeWidth : 0);
        SetTopScreen(topScreen, new Rect2(frame.X, frame.Y, frame.Width, frame.Height));
        UpdateSteamwovenParts(plan);
    }

    private static Rect2I Device(PixelRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);

    private void UpdateSteamwovenParts(SteamwovenHudPlan plan)
    {
        _bars.Visible = Visible;
        var layout = plan.Layout;
        var middle = layout.Middle;
        // ARC-UI-2461 (SWI-RUN-3): the strips from the kit where the set has all of a strip's parts; otherwise the whole strip is the pack's art (the Legacy art where the pack has none).
        ApplyKitStrips(plan);
        RenderClock();
        var bars = layout.Bars; var (width, height) = ((int)GetViewport().GetVisibleRect().Size.X, (int)GetViewport().GetVisibleRect().Size.Y);
        SetBar(_barRects[0], 0, 0, bars.Left, height);
        SetBar(_barRects[1], width - bars.Right, 0, bars.Right, height);
        SetBar(_barRects[2], bars.Left, 0, width - bars.Left - bars.Right, bars.Top);
        SetBar(_barRects[3], bars.Left, height - bars.Bottom, width - bars.Left - bars.Right, bars.Bottom);
        // ARC-UI-2576: the open menu's kit background: one piece, or the two parts of a two-part window that meet at the split (SWI-BDR-5). ARC-UI-3143: where the kit has none the window's pack art draws and the layer only holds the dim.
        var kitTextures = ApplyKitBackground(plan, middle.Height);
        for (var i = 0; i < _backdrops.Length; i++)
        {
            var visible = kitTextures is not null && i < kitTextures.Count;
            if (visible) _backdrops[i].ShowKit(kitTextures![i].Texture, Device(kitTextures[i].Draw.Rect), kitTextures[i].Draw.Exact);
            _backdrops[i].Visible = visible;
        }
        // ARC-UI-2890: the layer also holds the dimmed world, so it shows with an open menu even where the window leaves no gap (the fitted column: no wood piece).
        _backdropLayer.Visible = _backdropFamily is not null && Visible && middle.Height > 0;
        // ARC-UI-3033: the window's frame drops its own background art exactly while the kit's background shows.
        _kitWindowBackdrop = kitTextures is not null && _backdropLayer.Visible && _kitWindow is { } shown && SteamwovenKitTable.OverlaysOf(shown).Count > 0
            ? new(_kitOverlays.GetValueOrDefault(SteamwovenKitTable.BarterDoll.Part), _kitOverlays.GetValueOrDefault(SteamwovenKitTable.HeroDollCover.Part))
            : null;
        UpdateColumnParts(plan);
        // Holes follow the lens squares now showing; a hidden layer clears them (no stale holes for the next menu).
        if (_backdropLayer.Visible) ApplyBackdropHoles(); else foreach (var backdrop in _backdrops) backdrop.SetHoles([]);
    }

    internal static List<(Texture2D Texture, SteamwovenKitDraw Draw)>? LoadKit(SteamwovenKitSet set, IEnumerable<SteamwovenKitDraw> draws)
    {
        var loaded = new List<(Texture2D, SteamwovenKitDraw)>();
        foreach (var draw in draws)
        {
            if (SteamwovenKitStore.Texture(set, draw.PartId) is not { } texture) return null;
            loaded.Add((texture, draw));
        }
        return loaded;
    }

    /// <summary>
    /// ARC-UI-2461 (SWI-RUN-2, SWI-RUN-3): draws each strip from the baked kit set of the plan's step (the strip art with its hardware layers under the buttons; the end caps' soft shadow alone outside the strip's ends, ARC-UI-5347) when the set holds every part of it and
    /// the textures load; a strip with a part missing keeps the pack's strip art whole (SWI-RUN-3), and the other strip is not held back. Returns which strips the kit draws.
    /// </summary>
    private (bool Top, bool Bottom) ApplyKitStrips(SteamwovenHudPlan plan)
    {
        var set = Visible ? SteamwovenKitStore.SetFor(plan.Layout.Step) : null;
        var boards = new List<(Texture2D, SteamwovenKitDraw)>();
        var shadows = new List<(Texture2D, SteamwovenKitDraw)>();
        foreach (var strip in new[] { AreaBarStrip.Top, AreaBarStrip.Bottom })
        {
            SteamwovenKitStripPlan? kit = null;
            if (set is not null && SteamwovenKitComposer.Strip(plan, set, strip).Value is { } composed
                && LoadKit(set, [composed.Board, .. composed.Layers]) is { } boardTextures)
            {
                kit = composed; boards.AddRange(boardTextures.Where(pair => pair.Draw.Place is null));
                // A shadow that does not load is left out; the strip stands without it.
                foreach (var shadow in composed.Shadows) if (LoadKit(set, [shadow]) is { } texture) shadows.AddRange(texture);
            }
            _kitStrips[strip] = kit;
            // The pack's strip art, its sides and its black ground give way to the kit's art.
            var root = _strips[strip];
            foreach (var name in new[] { "Black", "Art", "Sides" }) root.GetNode<CanvasItem>(name).Visible = kit is null;
        }
        var size = GetViewport().GetVisibleRect().Size;
        // ARC-UI-5805: the lit sections of the experience strip go with the strip under them: the kit's over the kit's, their own arts over the pack's.
        _experience.Kit = set is not null && _kitStrips[AreaBarStrip.Bottom] is not null && SteamwovenKitComposer.ExperienceSections(plan, set).Value is { } sections
            && LoadKit(set, sections.Values) is { } lit ? sections.Keys.Zip(lit).ToDictionary(pair => pair.First, pair => pair.Second) : null;
        _kitBoards.Visible = boards.Count > 0; _kitBoards.Set(boards, size);
        _glow.Place(_kitStrips[AreaBarStrip.Bottom] is null ? null : (new(plan.StripLeft, plan.BottomStripY), (float)plan.StripScale));
        _kitShadows.Visible = shadows.Count > 0; _kitShadows.Set(shadows, size);
        return (_kitStrips[AreaBarStrip.Top] is not null, _kitStrips[AreaBarStrip.Bottom] is not null);
    }

    /// <summary>ARC-UI-2461 (SWI-BDR-3): the open menu window's kit background as loaded textures, or null (no kit window, no set, a piece missing or not loading: the window's pack art stands). Also keeps only that window's background resident (SWI-RUN-5).</summary>
    private List<(Texture2D Texture, SteamwovenKitDraw Draw)>? ApplyKitBackground(SteamwovenHudPlan plan, int middleHeight)
    {
        _kitBackground = []; _kitOverlays.Clear();
        if (SteamwovenKitStore.SetFor(plan.Layout.Step) is not { } set) { PublishKitBackground(null, null); AreaKitSheets.Publish(null); return null; }
        List<(Texture2D Texture, SteamwovenKitDraw Draw)>? loaded = null;
        Dictionary<int, Texture2D>? covers = null, sheets = null;
        Dictionary<int, Texture2D[]>? rounds = null, faces = null;
        Dictionary<string, Texture2D>? fixtures = null, lensRings = null;
        var held = new List<string>();
        if (_kitWindow is { } window && _backdropFamily is not null && Visible && middleHeight > 0 && SteamwovenKitComposer.Background(plan, set, window).Value is { } draws)
        {
            loaded = LoadKit(set, draws);
            if (loaded is not null)
            {
                _kitBackground = draws;
                held.AddRange(draws.Select(draw => draw.PartId));
                // ARC-UI-3033: the overlays the window's content draws over this background (the doll view, the doll cover) stay resident with it; one the set lacks or that does not load is left out, and the window keeps its own art for it.
                foreach (var overlay in SteamwovenKitTable.OverlaysOf(window))
                    if (SteamwovenKitComposer.Overlay(set, overlay) is { } overlayPart && SteamwovenKitStore.Texture(set, overlayPart.Id) is { } overlayTexture) { _kitOverlays[overlay.Part] = new(overlayTexture, overlay.UnitWidth, overlay.UnitHeight); held.Add(overlayPart.Id); }
                // ARC-UI-3032: the loot window's doll covers that the set holds at the table's size; a cover missing or not loading leaves the original art, the background stays.
                if (window == SteamwovenKitWindow.Loot)
                    foreach (var art in SteamwovenKitTable.Covers.Keys)
                        if (SteamwovenKitComposer.Cover(set, art) is { } part && SteamwovenKitStore.Texture(set, part.Id) is { } texture) { (covers ??= [])[art] = texture; held.Add(part.Id); }
                // ARC-UI-3035: the character sheet's pages lay the kit's sheets over this background where the set has them at the table's size; a sheet missing or not loading leaves the page's own art, the background stays.
                // ARC-UI-2930: the logbook lays its page frame the same way.
                // ARC-UI-3034: the reading window lays one paper, so only the one on show is read (each is as large as the desk).
                foreach (var art in window == SteamwovenKitWindow.Reading ? _kitPaper is { } paper ? [paper] : [] : SteamwovenKitTable.SheetsOf(window).Keys)
                    if (SteamwovenKitComposer.Sheet(set, art) is { } part && SteamwovenKitStore.Texture(set, part.Id) is { } texture) { (sheets ??= [])[art] = texture; held.Add(part.Id); }
                // ARC-UI-3320: the round buttons of the pages (college rings, skill groups, disciplines): the idle, pressed and hover face of each button the set holds (#3204; plates stay loaded like the bar buttons' faces, the store drops only
                // backdrops, sheets, fixtures and grids); a button whose idle face is missing or does not load keeps the art's own frame.
                if (window == SteamwovenKitWindow.Character)
                    foreach (var art in SteamwovenKitTable.RoundFaces.Keys)
                        if (SteamwovenKitComposer.RoundFace(set, art) is { } face && LoadFace(set, face) is { } textures) (rounds ??= [])[art] = textures;
                // ARC-UI-3341: the window's flat small controls (the sheet's schematics tab, the schematic window's page arrows): the three faces of each one the set holds at the table's size; a control whose idle face is missing or does not load keeps the art.
                foreach (var (art, spec) in SteamwovenKitTable.WindowFaces)
                    if (spec.Window == window && SteamwovenKitComposer.WindowFace(set, art) is { } face && LoadFace(set, face) is { } textures) (faces ??= [])[art] = textures;
                // ARC-UI-3098: the window's fixtures (pits, fields, signs, dials, the ruler, gears, cell wells) that the set holds at the table's size; one missing or not loading is left out and the window draws its stand-in for it.
                foreach (var id in SteamwovenKitTable.PartsOf(window))
                    if (SteamwovenKitComposer.Fixture(set, id) is { } part && SteamwovenKitStore.Texture(set, part.Id) is { } texture) { (fixtures ??= [])[id] = texture; held.Add(part.Id); }
                // ARC-UI-3296: the lens ring parts the set holds; without one the window draws its old lens art.
                foreach (var id in new[] { AreaKitLens.RingPart, AreaKitLens.FilledRingPart })
                    if (SteamwovenKitComposer.LensRing(set, id) is { } part && SteamwovenKitStore.Texture(set, part.Id) is { } texture) { (lensRings ??= [])[id] = texture; held.Add(part.Id); }
                // ARC-UI-3034: the desk, the side bar and the paper come from the kit together or not at all: the window's own paper art carries the old wood.
                if (window == SteamwovenKitWindow.Reading && _kitPaper is { } wanted && sheets?.ContainsKey(wanted) != true)
                {
                    SteamwovenKitStore.PrintOnce($"Steamwoven kit: the reading window keeps its original art, the set lacks {SteamwovenKitTable.ReadingSheets.GetValueOrDefault(wanted)?.Part ?? $"a sheet of art {wanted}"}");
                    (loaded, fixtures, covers, sheets, rounds, faces, lensRings) = (null, null, null, null, null, null, null);
                    _kitBackground = []; _kitOverlays.Clear(); held.Clear();
                }
                // ARC-UI-3321: the character window is drawn from the kit whole or not at all: with one of its fixtures or sheet button layers missing, its old art stands (no sheet half cut, half stand-in).
                if (SteamwovenKitTable.NeedsEveryPart(window) && SteamwovenKitTable.PartsOf(window).Where(id => fixtures?.ContainsKey(id) != true).ToArray() is { Length: > 0 } missing)
                {
                    SteamwovenKitStore.PrintOnce($"Steamwoven kit: the {window} window keeps its original art, the set lacks {string.Join(", ", missing)}");
                    (loaded, fixtures, covers, sheets, rounds, lensRings) = (null, null, null, null, null, null);
                    _kitBackground = []; _kitOverlays.Clear(); held.Clear();
                }
            }
        }
        SteamwovenKitStore.Retain("window", set, held);
        // ARC-UI-4230: the schematic window asks for the part of the record on show; the others are not read.
        Func<int, (Texture2D Texture, string Part)?>? records = loaded is not null && _kitWindow == SteamwovenKitWindow.Schematic
            ? art => SteamwovenKitComposer.Record(set, art) is { } part && SteamwovenKitStore.Record(set, part.Id) is { } texture ? (texture, part.Id) : null : null;
        PublishKitBackground(loaded is not null ? _kitWindow : null, covers, loaded is not null ? fixtures : null, loaded is not null ? lensRings : null, records);
        AreaKitSheets.Publish(loaded is not null ? sheets : null, loaded is not null ? rounds : null, loaded is not null ? faces : null);
        return loaded;
    }

    /// <summary>A button's three textures in the original's frame order (idle, pressed, hover; a state the set lacks or that does not load is the idle face), or null when the idle face does not load.</summary>
    internal static Texture2D[]? LoadFace(SteamwovenKitSet set, SteamwovenKitFace face)
    {
        if (SteamwovenKitStore.Texture(set, face.Idle.Id) is not { } idle) return null;
        Texture2D State(SteamwovenKitPart? part) => part is { } known && SteamwovenKitStore.Texture(set, known.Id) is { } texture ? texture : idle;
        return [idle, State(face.Pressed), State(face.Hover)];
    }

    /// <summary>ARC-UI-2461: the kit is off (the HD option off or the bars hidden): the strips are the pack's or the original's again, nothing of the kit shows.</summary>
    private void ClearKit()
    {
        if (!_kitBoards.Visible && _kitStrips.Values.All(strip => strip is null) && _kitBackground.Count == 0 && _buttons.Values.All(rect => !rect.HasMeta(KitMeta))) return;
        foreach (var strip in _kitStrips.Keys.ToList())
        {
            _kitStrips[strip] = null;
            foreach (var name in new[] { "Black", "Art", "Sides" }) _strips[strip].GetNode<CanvasItem>(name).Visible = true;
        }
        _experience.Kit = null;
        _glow.Place(null);
        RenderClock();
        _kitBoards.Visible = false; _kitShadows.Visible = false; _kitBackground = []; _kitOverlays.Clear(); _kitWindowBackdrop = null;
        PublishKitBackground(null, null);
        AreaKitSheets.Publish(null);
        ApplyKitButtons();
    }

    /// <summary>ARC-UI-3033: the kit background of the open window while it shows under it (the window's frame draws no background art of its own then), with the overlays the kit has for the frame's content; null: no kit background shows.</summary>
    internal AreaKitBackdrop? KitWindowBackdrop => _kitWindowBackdrop;

    /// <summary>ARC-UI-2890: the dimmed world at the sides while a menu window is open. The strips have no brass end caps (the generated ones are retired by ARC-UI-3143, the kit's by ARC-UI-5347, which keeps their soft shadow).</summary>
    private void UpdateColumnParts(SteamwovenHudPlan plan)
    {
        var menuOpen = _backdropLayer.Visible;
        var worlds = new[] { plan.Column.WorldLeft, plan.Column.WorldRight };
        var dim = plan.Column.Mode.WorldDim;
        _dimMaterial!.SetShaderParameter("darken", (float)dim.Darken);
        _dimMaterial.SetShaderParameter("desaturate", (float)dim.Desaturate);
        for (var i = 0; i < _dim.Length; i++)
        {
            var visible = menuOpen && i < worlds.Length && worlds[i].Width > 0 && worlds[i].Height > 0;
            _dim[i].Visible = visible;
            if (!visible) continue;
            // The dim reads the frame drawn so far on layer 3: the edge elements under it (floaters, spell pane) are dimmed with the world, as the modal window says (presentation only).
            _dim[i].Position = new Vector2(worlds[i].X, worlds[i].Y); _dim[i].Size = new Vector2(worlds[i].Width, worlds[i].Height);
        }
    }

    private static void SetBar(ColorRect bar, int x, int y, int width, int height)
    {
        bar.Visible = width > 0 && height > 0;
        bar.Position = new Vector2(x, y); bar.Size = new Vector2(Math.Max(0, width), Math.Max(0, height));
    }

    private static void SetInsets(float top, float bottom, float left, float width)
    {
        if (TopInset == top && BottomInset == bottom && FreeLeft == left && _freeWidth == width) return;
        TopInset = top; BottomInset = bottom; FreeLeft = left; _freeWidth = width;
        InsetsChanged?.Invoke();
    }

    // ARC-UI-2576: the open menu's backdrop leaves out the squares of the round views (the lens of the logbook, schematics, reading, inventory and barter windows), in the frame a lens is placed.
    private void ApplyBackdropHoles()
    {
        if (!_backdropLayer.Visible) return;
        var holes = AreaRoundView.VisibleRects();
        foreach (var backdrop in _backdrops) backdrop.SetHoles(holes);
    }

    public override void _ExitTree()
    {
        PublishKitBackground(null, null); // ARC-UI-3032: no stale kit background for a window over a later panel
        AreaKitSheets.Publish(null); // ARC-UI-3035: no stale kit sheet for a sheet over a later panel
        AreaRoundView.RectsChanged -= ApplyBackdropHoles;
        RenderingServer.Singleton.FramePostDraw -= RecordDownDraw;
        GetViewport().SizeChanged -= Place;
        InterfaceHd.Changed -= Place;
        StripGlow.Changed -= _glow.Write;
        SetTopScreen(null);
        RoomKept = false;
        SetInsets(0, 0, 0, 0);
    }

}
