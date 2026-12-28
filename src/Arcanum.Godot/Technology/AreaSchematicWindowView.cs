using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>The text bar's lines the window shows for a part the view does not carry: the list tabs (<c>schematic_text.mes</c> 4 and 5) and a discipline's
/// name and description (type 10, <c>tech.mes</c>).</summary>
public sealed record AreaSchematicWindowTexts(string LearnedTab, string FoundTab, IReadOnlyList<string> Disciplines)
{
    public string ListTab(bool found) => found ? FoundTab : LearnedTab;
    public string Discipline(int discipline) => discipline >= 0 && discipline < Disciplines.Count ? Disciplines[discipline] : string.Empty;
}

/// <summary>The four fonts of the schematic window's original look (art 371 the record's name, 229 the description and the required number, 370 the
/// discipline glyph, 300 a slot's discipline glyph).</summary>
public sealed record AreaSchematicWindowFonts(AreaArtFontFace Name, AreaArtFontFace Description, AreaArtFontFace Glyph, AreaArtFontFace SlotGlyph);

/// <summary>
/// ARC-UI-142: the schematic window in the original's look (<see cref="AreaSchematicWindowLayout"/>, ledger SW9–SW14): the window art 365 with the page
/// buttons (hidden on the first and the last page), the eight discipline tabs (one radio group, the shown one pressed), the learned and found tabs, the
/// record's art, name, discipline glyph and wrapped description, the two component slots (found or missing overlay, the item's picture fitted and shaded
/// when the expertise lacks, the discipline glyph and the required number), the assemble button with its face art and the round view's lens over a copy of
/// the game view. A control of 800 × 400 placed between the interface bars. Pointer: the page arrows and the tabs act on the press, an arrow
/// again at each repeat while held (ARC-UI-5598, ledger CHW29), Combine on the release over it (sounds 3000 and 3001); a release in the lens closes the window, and the pointer over a part asks the text bar for its text. PROJECT: a button takes the pointer on
/// its art's rectangle, not its opaque pixels; the controller has no focus row here.
/// </summary>
public partial class AreaSchematicWindowView : Control
{
    internal enum Kind { Previous, Next, Assemble, ListTab, Discipline, Slot }
    internal readonly record struct Hit(Kind Kind, int A);

    /// <summary>Black: the window's fonts are built with the colour tables' first entry (0x56CD60).</summary>
    public static (byte R, byte G, byte B) Black { get; } = (0, 0, 0);

    private IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    private AreaSchematicWindowFonts? _fonts;
    private AreaSchematicsView? _view;
    private AreaSchematicWindowTexts? _texts;
    internal Hit? _hovered;
    // ARC-UI-5598: the arrows, the learned and found tabs and Combine are push buttons, the discipline tabs a radio group, the slots hover regions.
    internal readonly AreaHeldPress<Hit> _press = new(hit => hit.Kind switch { Kind.Slot => AreaPressKind.None, Kind.Discipline => AreaPressKind.Radio, _ => AreaPressKind.Push });
    private Vector2 _pointer;
    private bool _lensCut;

    public event Action<AreaSchematicTab>? TabRequested;
    public event Action<int>? DisciplineRequested;
    public event Action<int>? PageRequested;
    public event Action? AssembleRequested;
    public event Action? CloseRequested;
    /// <summary>The pointer is over a part (its text bar entry), or left (null).</summary>
    public event Action<AreaMessageEntry?>? HoverEntryRequested;
    /// <summary>An interface sound of the art look (3000 press, 3001 release).</summary>
    public event Action<int>? SoundRequested;

    /// <summary>The picture of a component slot's item (its inventory art), or null; the app supplies it.</summary>
    public Func<AreaSchematicSlot, Texture2D?>? SlotPicture { get; set; }
    /// <summary>The text bar entry of a slot's item (the pointer over a slot), or null.</summary>
    public Func<AreaSchematicSlot, AreaMessageEntry?>? SlotEntry { get; set; }

    public bool ArtSet => _fonts is not null && _art.Count > 0;
    public bool IsShown => Visible && _view is not null;

    /// <summary>The lens's rectangle on the screen (the window's rectangle scaled and moved): the round view's square.</summary>
    internal (Vector2 Origin, float Side) LensOnScreen
    {
        get
        {
            var (x, y, side, _) = AreaSchematicWindowLayout.RoundView;
            return (GlobalPosition + new Vector2(x, y) * Scale.X, side * Scale.X);
        }
    }

    /// <summary>The round view is shown under the window: the window art leaves the lens's square out.</summary>
    internal bool LensCut
    {
        get => _lensCut;
        set { if (_lensCut == value) return; _lensCut = value; QueueRedraw(); }
    }

    // ARC-UI-4230: the sheet's layers, bottom to top, each a child drawn behind the window's own draw: the kit's paper (mix), the record's ink (multiply) and the ruling (subtract); the arrows, slots and texts lie over all three.
    internal readonly AreaKitBlendLayer _paper = new("SheetPaper", CanvasItemMaterial.BlendModeEnum.Mix), _recordInk = new("RecordInk", CanvasItemMaterial.BlendModeEnum.Mul), _ruling = new("SheetRuling", CanvasItemMaterial.BlendModeEnum.Sub);
    // The ink taken from the own picture of a record the kit has none of, and what the picture showed when it was made. (ARC-UI-5953)
    internal readonly AreaKitBlendLayer _ownInk = new("OwnRecordInk", CanvasItemMaterial.BlendModeEnum.Mul);
    private (object From, CanvasTexture Texture)? _ownInkMade;
    internal readonly AreaKitFaceLayer _kitFaces = new();
    // ARC-UI-3352: the kit's list tabs and assemble dome (cut and shadow of the round parts), and the wells whose cells are point-sampled; true while the last draw took these controls from the kit.
    internal readonly AreaKitRoundPartsLayer _rings = new();
    internal readonly AreaKitFaceLayer _kitCells = new(TextureFilterEnum.Nearest) { Name = "KitCells" };
    internal bool _kitControls;
    private readonly AreaKitLensRingView _lensRing = new();

    internal readonly List<int> _ownFaceArts = [];

    public override void _EnterTree()
    {
        AreaGameBarPanel.KitBackgroundChanged += QueueRedraw;
        AreaKitSheets.Changed += QueueRedraw;
    }

    public override void _ExitTree()
    {
        AreaGameBarPanel.KitBackgroundChanged -= QueueRedraw;
        AreaKitSheets.Changed -= QueueRedraw;
    }

    private static bool KitBackgroundShown => AreaGameBarPanel.KitBackgroundWindow == SteamwovenKitWindow.Schematic;

    public override void _Ready()
    {
        Name = "SchematicWindowArt";
        Size = new Vector2(AreaSchematicWindowLayout.Width, AreaSchematicWindowLayout.Height);
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = false;
        SetProcess(false);
        AreaArtTextDraw.Prepare(this);
        AddChild(_paper); AddChild(_recordInk); AddChild(_ownInk); AddChild(_ruling);
        AddChild(_kitFaces);
        AddChild(_rings); AddChild(_kitCells);
        AddChild(_lensRing);
    }

    public void SetArt(IReadOnlyDictionary<int, Texture2D[]> art, AreaSchematicWindowFonts fonts)
    {
        _art = art ?? throw new ArgumentNullException(nameof(art));
        _fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
        Unwatch();
        // ARC-UI-1199: the pack's frames are area-resampled at this window's own device scale (InterfaceResample) (the control's scale, the canvas transform's and the viewport's stretch),
        // and the view redraws when a worker's finished frame replaces the one it drew (it draws the textures in its own _Draw).
        _onTextureChanged ??= () => { if (GodotObject.IsInstanceValid(this)) QueueRedraw(); };
        foreach (var texture in art.Values.SelectMany(frames => frames))
        {
            if (texture is not HdInterfaceTexture hd) continue;
            hd.ScaleSource = DeviceScale;
            if (_watched.Add(hd)) hd.Changed += _onTextureChanged;
        }
    }

    // ARC-UI-1199: the frames this view drew with its own device scale, and the scale the last draw asked for.
    private readonly HashSet<HdInterfaceTexture> _watched = [];
    private Action? _onTextureChanged;
    private float _drawnScale;

    /// <summary>ARC-UI-1199: device pixels per Legacy pixel of this window (what the pack's frames are resampled at).</summary>
    internal float DeviceScale() =>
        GodotObject.IsInstanceValid(this) && IsInsideTree() ? GetGlobalTransformWithCanvas().Scale.X * GetViewport().GetStretchTransform().Scale.X : Scale.X;

    private void Unwatch()
    {
        if (_onTextureChanged is { } handler) foreach (var texture in _watched) texture.Changed -= handler;
        _watched.Clear();
    }

    /// <summary>Texts the window needs that the view does not carry: the hover texts of the list tabs and the assemble button (schematic_text.mes 3..5)
    /// and of a discipline tab (tech.mes name and description).</summary>
    public void SetTexts(AreaSchematicWindowTexts texts) => _texts = texts;

    public void Render(AreaSchematicsView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (_fonts is null) throw new InvalidOperationException("ARC-UI-142: the schematic window art is not set");
        if (!Visible) { _hovered = null; _press.Drop(); }
        _view = view;
        Visible = true;
        Place();
        QueueRedraw();
        if (_hovered is null) return;
        // A press can hide a page button or change a slot: the part under the pointer is found again.
        var before = _hovered;
        _hovered = HitAt(_pointer);
        // The same part writes nothing again (the refresh 0x56DDC0 posts no text).
        if (_hovered != before) HoverEntryRequested?.Invoke(_hovered is { } hit ? EntryOf(hit) : null);
    }

    public void CloseView()
    {
        if (_hovered is not null) HoverEntryRequested?.Invoke(null);
        (_hovered, _view) = (null, null);
        _press.Drop();
        Visible = false;
    }

    /// <summary>The window between the strips: the whole free height at the HD art's exact scale, centred; the original's bitmaps at the largest whole
    /// scale standing on the bottom strip (ARC-UI-127, ARC-UI-132).</summary>
    public void Place()
    {
        var (scale, position) = AreaGameBarPanel.FittedWindow(GetViewportRect().Size, AreaSchematicWindowLayout.Width, AreaSchematicWindowLayout.Height,
            InterfaceHd.Enabled && InterfaceHd.Pack is not null);
        Scale = new Vector2(scale, scale);
        Position = position;
        // ARC-UI-1199: a new device scale (the window or the stretch changed) asks the textures for frames at it.
        if (IsInsideTree() && _view is not null && MathF.Abs(DeviceScale() - _drawnScale) > 0.001f) QueueRedraw();
    }

    private Texture2D? Art(int number, int frame = 0) => AreaCharacterArtDraw.Art(_art, number, frame);

    private int Frames(int art) => _art.TryGetValue(art, out var frames) ? frames.Length : 1;

    private int Frame(int art, Hit hit, bool selected = false) => selected ? AreaGameBarLayout.Frame(AreaBarButtonLook.Down, Math.Max(1, Frames(art)))
        : AreaCharacterArtDraw.Frame(Frames(art), _press.Held is not null, _press.Held == hit, _hovered == hit);

    /// <summary>ARC-UI-4331: the kit's face of a discipline tab reaches this many units to the left of the art's rectangle (the kit page's right edge is a dark half-pixel column that the rectangle alone leaves
    /// open); the face is made for that width (<c>tab_kit.py</c>, EXT_U), so the art's own 27 units stay where they are.</summary>
    private const float TabFaceOverlap = 0.6f;

    /// <summary>ARC-UI-4331: and this many units above and below it (the page's rail runs through the gap to the next tab, as in the original's window art; <c>tab_kit.py</c>, V_EXT_U).</summary>
    private const float TabFaceOverlapY = 2.5f;

    private bool PreviousShown => _view is { Page: > 0 };
    private bool NextShown => _view is { } view && view.Page < view.Pages - 1;

    internal (int Art, (int X, int Y) At) Place(Hit hit) => hit.Kind switch
    {
        Kind.Previous => (AreaSchematicWindowLayout.PreviousArt, AreaSchematicWindowLayout.Previous),
        Kind.Next => (AreaSchematicWindowLayout.NextArt, AreaSchematicWindowLayout.Next),
        Kind.Assemble => (AreaSchematicWindowLayout.AssembleArt, AreaSchematicWindowLayout.Assemble),
        Kind.ListTab => (AreaSchematicWindowLayout.ListTabArt, AreaSchematicWindowLayout.ListTab(hit.A == 1)),
        _ => (AreaSchematicWindowLayout.DisciplineArt(hit.A), AreaSchematicWindowLayout.DisciplineTab(hit.A)),
    };

    /// <summary>The buttons in the order the build makes them (previous, next, assemble, the list tabs, the eight discipline tabs), then the two slot
    /// regions; a hidden page button takes no pointer.</summary>
    private Hit? HitAt(Vector2 at)
    {
        bool In(Hit hit)
        {
            var (art, place) = Place(hit);
            return Art(art) is { } texture && AreaSchematicWindowLayout.Inside((place.X, place.Y, texture.GetWidth(), texture.GetHeight()), at.X, at.Y);
        }
        if (_view is null) return null;
        var candidates = new List<Hit>();
        if (PreviousShown) candidates.Add(new(Kind.Previous, 0));
        if (NextShown) candidates.Add(new(Kind.Next, 0));
        candidates.Add(new(Kind.Assemble, 0));
        candidates.Add(new(Kind.ListTab, 0));
        candidates.Add(new(Kind.ListTab, 1));
        for (var discipline = 0; discipline < AreaSchematicWindowLayout.Disciplines; discipline++) candidates.Add(new(Kind.Discipline, discipline));
        foreach (var hit in candidates) if (In(hit)) return hit;
        for (var slot = 0; slot < 2; slot++)
            if (SlotOf(slot) is not null && AreaSchematicWindowLayout.Inside(AreaSchematicWindowLayout.Slot(slot), at.X, at.Y)) return new(Kind.Slot, slot);
        return null;
    }

    private AreaSchematicSlot? SlotOf(int slot) => slot == 0 ? _view?.Component1 : _view?.Component2;

    private AreaMessageEntry? EntryOf(Hit hit)
    {
        static AreaMessageEntry? Text(string? text) => string.IsNullOrEmpty(text) ? null : AreaMessageEntry.Text(AreaMessageKind.Hover, text);
        switch (hit.Kind)
        {
            case Kind.Assemble: return Text(_view?.HoverText);
            case Kind.ListTab: return Text(_texts?.ListTab(found: hit.A == 1));
            case Kind.Discipline: return Text(_texts?.Discipline(hit.A));
            case Kind.Slot: return SlotOf(hit.A) is { } slot ? SlotEntry?.Invoke(slot) : null;
            default: return null;
        }
    }

    private void DrawArt(int art, (int X, int Y) place, int frame = 0)
    {
        if (Art(art, frame) is { } texture) DrawTextureRect(texture, new Rect2(place.X, place.Y, texture.GetWidth(), texture.GetHeight()), false);
    }

    /// <summary>A page arrow: over the kit's background the kit's face of its state in the art's place (ARC-UI-3341), else the art's own frame.</summary>
    private void DrawPageArrow(int art, (int X, int Y) place, Hit hit, List<AreaKitFaceLayer.Item> faces, bool selected = false, float overlap = 0, float overlapY = 0)
    {
        var frame = Frame(art, hit, selected);
        if (KitBackgroundShown && AreaKitSheets.Face(art, frame) is { } face && Art(art, frame) is { } own)
            faces.Add(new(art, face, new Rect2(place.X - overlap, place.Y - overlapY, own.GetWidth() + overlap, own.GetHeight() + 2 * overlapY)));
        else
        {
            DrawArt(art, place, frame);
            if (Art(art, frame) is not null) _ownFaceArts.Add(art);
        }
    }

    /// <summary>How far the kit's face of a list tab reaches beyond the art's rectangle on every side, units: the original's ring runs over the edge of its art (<see cref="AreaKitRoundParts"/>, <c>TAB</c> of <c>schem_rounds.py</c>). (ARC-UI-5956)</summary>
    internal const float TabReach = 1f;

    /// <summary>ARC-UI-3352: a list tab or the assemble dome: the kit's face of its state through the round-part layer (the arts have no hover frame), else the art's own frame.</summary>
    private void DrawRound(Hit hit, AreaKitSchematicFaces? controls, List<AreaKitRoundPartsLayer.Item> rings)
    {
        var (art, place) = Place(hit);
        var frame = Frame(art, hit);
        if (controls is not null && AreaKitRoundPartsLayer.KitItem(art, controls.Buttons[(art, frame == 1 ? 1 : 0)], place) is { } ring)
        {
            rings.Add(hit.Kind == Kind.ListTab ? ring with { Rect = ring.Rect with { Position = ring.Rect.Position - new Vector2(TabReach, TabReach) } } : ring);
            return;
        }
        DrawArt(art, place, frame);
        _ownFaceArts.Add(art);
    }

    private void DrawText(AreaArtFontFace face, string text, int x, int y)
    {
        if (text.Length > 0) AreaArtTextDraw.Text(this, face, text, x, y, Black);
    }

    public override void _Draw()
    {
        if (_fonts is not { } fonts || _view is not { } view) return;
        _drawnScale = DeviceScale();
        var layered = ShowSheetLayers(view);
        DrawWindow();
        var faces = new List<AreaKitFaceLayer.Item>();
        _ownFaceArts.Clear();
        _overlaysDrawn.Clear();
        // ARC-UI-4331: over the kit's background a discipline tab is the kit's face of its frame (the tab's outline cut analytically, no baked wood), else the art's own frame.
        for (var discipline = 0; discipline < AreaSchematicWindowLayout.Disciplines; discipline++)
            DrawPageArrow(AreaSchematicWindowLayout.DisciplineArt(discipline), AreaSchematicWindowLayout.DisciplineTab(discipline), new(Kind.Discipline, discipline), faces, selected: discipline == view.Discipline, overlap: TabFaceOverlap, overlapY: TabFaceOverlapY);
        // ARC-UI-3352: over the kit's background the list tabs, the assemble dome and its wells are the kit's together, or all the arts' own frames.
        var controls = KitBackgroundShown ? AreaKitSchematicFaces.All(GetViewportRect().Size) : null;
        _kitControls = controls is not null;
        var rings = new List<AreaKitRoundPartsLayer.Item>();
        foreach (var found in new[] { false, true })
        {
            // The list tabs are plain buttons: the exe presses no list tab, only the discipline group (0x56D530).
            DrawRound(new(Kind.ListTab, found ? 1 : 0), controls, rings);
        }
        if (PreviousShown) DrawPageArrow(AreaSchematicWindowLayout.PreviousArt, AreaSchematicWindowLayout.Previous, new(Kind.Previous, 0), faces);
        if (NextShown) DrawPageArrow(AreaSchematicWindowLayout.NextArt, AreaSchematicWindowLayout.Next, new(Kind.Next, 0), faces);

        // The record: its art at its natural size, the discipline glyph of its product, the name and the wrapped description.
        // ARC-UI-4230: a record is an ink layer under the ruling (see ShowSheetLayers); without the kit's sheet it is its own art, opaque with its own paper and ruling.
        if (view.RecordArt > 0 && !layered) DrawArt(view.RecordArt, AreaSchematicWindowLayout.RecordArtAt);
        if (view.Product is { Discipline: >= 0 } product)
            DrawText(fonts.Glyph, ((char)('0' + product.Discipline)).ToString(), AreaSchematicWindowLayout.GlyphAt.X, AreaSchematicWindowLayout.GlyphAt.Y);
        DrawText(fonts.Name, view.Name, AreaSchematicWindowLayout.NameAt.X, AreaSchematicWindowLayout.NameAt.Y);
        AreaCharacterArtDraw.Lines(this, AreaSchematicWindowLayout.Description, view.Description, fonts.Description, Black);

        for (var slot = 0; slot < 2; slot++) if (SlotOf(slot) is { } component) DrawSlot(fonts, slot, component);

        // The assemble button's art and its face by state (0x56DDC0: the face is the page draw's, the button the build's).
        DrawRound(new(Kind.Assemble, 0), controls, rings);
        var cells = new List<AreaKitFaceLayer.Item>();
        var well = AreaSchematicWindowLayout.FaceArt(view.Button);
        if (controls is not null && Art(well) is { } wellArt)
            (SteamwovenKitTable.IsPointSampled(well) ? cells : faces).Add(new(well, controls.Wells[well], new Rect2(AreaSchematicWindowLayout.AssembleFaceAt.X, AreaSchematicWindowLayout.AssembleFaceAt.Y, wellArt.GetWidth(), wellArt.GetHeight())));
        else DrawArt(well, AreaSchematicWindowLayout.AssembleFaceAt);
        _kitFaces.Show(faces);
        _rings.Show(rings);
        _kitCells.Show(cells);
        // ARC-UI-3296: the kit's ring part replaces the lens art where the set holds it.
        var (lensX, lensY, _, _) = AreaSchematicWindowLayout.RoundView;
        if (!_lensRing.Show(AreaSchematicWindowLayout.RoundViewArt, lensX, lensY) && Art(AreaSchematicWindowLayout.RoundViewArt) is { } lens)
        {
            _lensRing.UseArt();
            DrawTextureRect(lens, new Rect2(lensX, lensY, lens.GetWidth(), lens.GetHeight()), false);
        }
    }

    /// <summary>
    /// ARC-UI-4230 (TRD "Schematic record constructor"): lays the sheet from the kit's layers while the kit's schematic background shows and the set holds both the paper and the ruling: layer 1 the paper at its place, layer 2 the record's ink (the
    /// kit part of the record on show, <see cref="SteamwovenKitTable.SchematicRecords"/>) at the record's place, multiplied over the paper (<c>result = paper * ink</c>, the master opaque, white for no darkening), layer 3 the ruling over both,
    /// subtracted (<c>result = max(0, below - drop * coverage)</c>); the window's own draw (tabs, arrows, slots, texts) follows. A record without a part in the set lays the ink of its own picture
    /// (<see cref="OwnInk"/>) there. Returns true when the record is an ink layer; without the paper or the ruling in the set the window draws its stand-in sheet and every record from its art.
    /// </summary>
    private bool ShowSheetLayers(AreaSchematicsView view)
    {
        List<AreaKitBlendLayer.Piece> paper = [], ink = [], own = [], ruling = [];
        var layered = false;
        if (KitBackgroundShown && AreaKitFixtures.Layer(SteamwovenKitTable.SchematicPaper) is { } sheet && AreaKitFixtures.Layer(SteamwovenKitTable.SchematicGrid) is { } grid)
        {
            var (x, y) = SteamwovenKitTable.SchematicSheetAt;
            var (width, height) = SteamwovenKitTable.PartUnits(SteamwovenKitTable.SchematicPaper)!.Value;
            var rect = new Rect2(x, y, width, height);
            paper.Add(new(sheet.Part, sheet.Texture, rect));
            ruling.Add(new(grid.Part, grid.Texture, rect));
            AreaKitFixtures.MarkDrawn(sheet.Part); AreaKitFixtures.MarkDrawn(grid.Part);
            if (view.RecordArt > 0 && AreaKitFixtures.Record(view.RecordArt) is { } record)
            {
                var (recordX, recordY) = AreaSchematicWindowLayout.RecordArtAt;
                ink.Add(new(record.Part, record.Texture, new Rect2(recordX, recordY, SteamwovenKitTable.SchematicRecordUnits.Width, SteamwovenKitTable.SchematicRecordUnits.Height)));
                AreaKitFixtures.MarkDrawn(record.Part);
                layered = true;
            }
            else if (view.RecordArt > 0 && Art(view.RecordArt) is HdInterfaceTexture { FrameForBoard: { } original } picture && Art(SchematicRecordInk.BareSheetArt) is HdInterfaceTexture { FrameForBoard: { } bare }
                && (original.Width, original.Height) == SteamwovenKitTable.SchematicRecordUnits && (bare.Width, bare.Height) == SteamwovenKitTable.SchematicRecordUnits)
            {
                var place = new Rect2(AreaSchematicWindowLayout.RecordArtAt.X, AreaSchematicWindowLayout.RecordArtAt.Y, picture.GetWidth(), picture.GetHeight());
                if (OwnInk(picture, original, bare) is { } drawn) own.Add(new(string.Empty, drawn, place));
                if (AreaSourceProbe.On) AreaSourceProbe.Texture(this, place, picture);
                layered = true;
            }
        }
        _paper.Show(paper); _recordInk.Show(ink); _ownInk.Show(own); _ruling.Show(ruling);
        if (own.Count == 0) _ownInkMade = null;
        return layered;
    }

    /// <summary>The ink of a record's own picture (<see cref="SchematicRecordInk"/>), made once for the picture it shows; null while a worker still makes them for this scale (the window then draws again). (ARC-UI-5953)</summary>
    private CanvasTexture? OwnInk(HdInterfaceTexture picture, AreaInterfaceFrame original, AreaInterfaceFrame bare)
    {
        if (picture.DrawnSource() is not { } source) return null;
        if (_ownInkMade is { } made && ReferenceEquals(made.From, source)) return made.Texture;
        if (picture.DrawnPixels() is not var (rgba, width, height)) return null;
        if (SchematicRecordInk.Of(rgba, width, height, original.Rgba, bare.Rgba) is not { } ink) return null;
        using HeldImage image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, ink);
        // Drawn as its picture was: a redraw through its mip chain, for it is larger than the screen shows it, and the original's own pixels as pixels.
        var redraw = width > picture.GetWidth();
        if (redraw) image.Value.GenerateMipmaps();
        var texture = new CanvasTexture { DiffuseTexture = ImageTexture.CreateFromImage(image), TextureFilter = redraw ? TextureFilterEnum.LinearWithMipmaps : TextureFilterEnum.Nearest };
        _ownInkMade = (source, texture);
        return texture;
    }

    // The window art; with the round view under it the lens's square is left out.
    private void DrawWindow()
    {
        // ARC-UI-3037: over the kit's schematic background the base art 365 is not drawn (tabs, slots, arrows, lens art and text stay).
        if (KitBackgroundShown) { AreaKitStandIns.Schematic(this); return; }
        if (Art(AreaSchematicWindowLayout.BackgroundArt) is not { } window) return;
        float width = window.GetWidth(), height = window.GetHeight();
        if (!_lensCut) { DrawTextureRect(window, new Rect2(0, 0, width, height), false); return; }
        var (x, y, edge, _) = AreaSchematicWindowLayout.RoundView;
        foreach (var (px, py, pw, ph) in new[] { (0f, 0f, width, (float)y), (0f, y + (float)edge, width, height - y - edge), (0f, (float)y, (float)x, (float)edge),
            (x + (float)edge, (float)y, width - x - edge, (float)edge) })
            if (pw > 0 && ph > 0) DrawTextureRectRegion(window, new Rect2(px, py, pw, ph), new Rect2(px, py, pw, ph));
    }

    /// <summary>The component boxes' sheets of the last draw: the art, whether the kit's part was laid for it, and its rectangle in window units (the smoke reads it).</summary>
    internal readonly List<(int Art, bool Kit, Rect2 Rect)> _overlaysDrawn = [];

    // The red or green sheet of a component box: over the kit's background the kit's part, laid between the lines of the kit's drawn box, when the kit holds both; else the art at the slot's corner.
    private void DrawOverlay(int art, int x, int y)
    {
        var place = SteamwovenKitTable.ComponentOverlayPlace(x, y);
        var kit = KitBackgroundShown && SteamwovenKitTable.ComponentOverlays.Values.All(AreaKitFixtures.Has)
            && AreaKitFixtures.Draw(this, 1f, SteamwovenKitTable.ComponentOverlays[art], place.X, place.Y, (place.Width, place.Height));
        if (!kit) DrawArt(art, (x, y));
        _overlaysDrawn.Add((art, kit, kit ? new Rect2(place.X, place.Y, place.Width, place.Height) : new Rect2(x, y, Art(art)?.GetSize() ?? Vector2.Zero)));
    }

    private void DrawSlot(AreaSchematicWindowFonts fonts, int slot, AreaSchematicSlot component)
    {
        var rect = AreaSchematicWindowLayout.Slot(slot);
        // The found or missing overlay at the slot's top-left, then the item's picture fitted into the slot, shaded when the expertise lacks.
        // (0x56E190: the overlay is inside the expertise test; a component the expertise does not reach shows the shaded picture only.)
        if (component.ExpertiseOk) DrawOverlay(component.Found ? AreaSchematicWindowLayout.FoundOverlayArt : AreaSchematicWindowLayout.MissingOverlayArt, rect.X, rect.Y);
        if (SlotPicture?.Invoke(component) is { } picture)
        {
            var (x, y, width, height) = AreaSchematicWindowLayout.FitPicture(rect, picture.GetWidth(), picture.GetHeight());
            ItemPictures.DrawnBy(this, picture, (float)width / picture.GetWidth());
            DrawTextureRect(picture, new Rect2(x, y, width, height), false, component.ExpertiseOk ? Colors.White : ShadeColour);
            if (AreaSourceProbe.On) AreaSourceProbe.Texture(this, new Rect2(x, y, width, height), picture);
        }
        var needed = -component.Complexity;
        if (needed <= 0) return;
        var (gx, gy) = AreaSchematicWindowLayout.SlotGlyphAt(slot);
        DrawText(fonts.SlotGlyph, ((char)('1' + component.Discipline)).ToString(), gx, gy);
        var (nx, ny) = AreaSchematicWindowLayout.SlotNumberAt(slot);
        DrawText(fonts.Description, needed.ToString(System.Globalization.CultureInfo.InvariantCulture), nx, ny);
    }

    /// <summary>The shade of an item whose expertise lacks: the draw 0x56E190 blends the picture with the colour (255, 204, 102) (PROJECT: the blend's
    /// strength is the project's, a multiply).</summary>
    private static readonly Color ShadeColour = new(1f, 204 / 255f, 102 / 255f);

    public override void _Notification(int what)
    {
        // ARC-UI-4836 (as ARC-UI-4794): the release never comes after the window loses the focus; the press goes, nothing is activated and no sound plays.
        if (what == NotificationWMWindowFocusOut)
        {
            if (!_press.Down) return;
            _press.Drop();
            QueueRedraw();
            return;
        }
        if (what != NotificationMouseExit || _hovered is null) return;
        _hovered = null;
        HoverEntryRequested?.Invoke(null);
        QueueRedraw();
    }

    /// <summary>ARC-UI-5598: the polled mouse of a held button (ledger CHW29), once a frame while it is down.</summary>
    public override void _Process(double delta)
    {
        // A release that never reached the view must not leave an arrow turning pages.
        if (!AreaHeldButton.Down) { _press.Drop(); QueueRedraw(); }
        PollHeld((long)Time.GetTicksMsec());
    }

    internal void PollHeld(long now)
    {
        // A hidden view gets no release: nothing is held in it any more.
        if (!IsVisibleInTree()) _press.Drop();
        if (_press.Poll(HitAt(_pointer), now) is { } hit) PressOn(hit);
        if (!_press.Down) SetProcess(false);
    }

    /// <summary>A press record on a button (ledger CHW29): the shown discipline's tab ignores it, everything else sounds; Combine acts on its release. An arrow hidden on the first or the last page is not under the pointer, so its hold goes on in silence.</summary>
    private void PressOn(Hit hit)
    {
        if (hit.Kind == Kind.Discipline && hit.A == _view?.Discipline) return;
        SoundRequested?.Invoke(AreaGameBarLayout.PressSound);
        if (hit.Kind != Kind.Assemble) Act(hit);
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseMotion motion:
                _pointer = motion.Position;
                var over = HitAt(motion.Position);
                if (over == _hovered) break;
                // The text is written once, with the entering (0x56D530): refused by the log's 3 s (ML2), it is lost until the next one.
                if (over is { } hit && EntryOf(hit) is { } entry) HoverEntryRequested?.Invoke(entry);
                else if (_hovered is not null) HoverEntryRequested?.Invoke(null);
                _hovered = over;
                QueueRedraw();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                _pointer = button.Position;
                var at = HitAt(button.Position);
                _hovered = at;
                if (button.Pressed)
                {
                    // As the world's held press: an event with no button down behind it has no repeats.
                    SetProcess(AreaHeldButton.Down);
                    if (_press.Press(at, (long)Time.GetTicksMsec()) is { } first) PressOn(first);
                }
                else
                {
                    var held = _press.Held;
                    if (_press.Release(at) is { } pressed)
                    {
                        SoundRequested?.Invoke(AreaGameBarLayout.ReleaseSound);
                        if (pressed.Kind == Kind.Assemble) Act(pressed);
                    }
                    else if (held is null && AreaSchematicWindowLayout.Inside(AreaSchematicWindowLayout.RoundView, button.Position.X, button.Position.Y))
                        CloseRequested?.Invoke();
                }
                QueueRedraw();
                AcceptEvent();
                break;
        }
    }

    /// <summary>ARC-UI-2071 (ledger DH10, SW12): the lone left release after the reply that opened the window (screen point). The window's mouse branch (0x56D530, type 0,
    /// subtype 1) reads no press state: a release inside the lens's square closes it; no button acts on a release it did not see pressed.</summary>
    internal void LoneRelease(Vector2 screen) => _GuiInput(new InputEventMouseButton
    {
        ButtonIndex = MouseButton.Left, Pressed = false, Position = GetGlobalTransformWithCanvas().AffineInverse() * screen, GlobalPosition = screen,
    });

    private void Act(Hit hit)
    {
        switch (hit.Kind)
        {
            case Kind.Previous: PageRequested?.Invoke(-1); break;
            case Kind.Next: PageRequested?.Invoke(1); break;
            case Kind.Assemble: AssembleRequested?.Invoke(); break;
            case Kind.ListTab: TabRequested?.Invoke(hit.A == 1 ? AreaSchematicTab.Found : AreaSchematicTab.Learned); break;
            case Kind.Discipline: DisciplineRequested?.Invoke(hit.A); break;
        }
    }
}
