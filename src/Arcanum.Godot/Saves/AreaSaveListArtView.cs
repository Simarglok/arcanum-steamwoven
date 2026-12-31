using Arcanum.Presentation;
using Arcanum.Presentation.Steamwoven;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-062: the save and load window in the original's look (<see cref="AreaSaveListArtLayout"/>, ledger MW11–MW15): the strips and
/// the background over the 800 × 600 screen at the bars' whole factor, centred in the window; the list's rows in the art font from the
/// scroll top, the selected row gold; the three art buttons with their idle, down and lit frames (GB4) and push behaviour (GB3:
/// down on the press, acting on a release over it), 3000 on the press and 3001 on the release (GB7). ARC-UI-5653: a row is picked
/// on the left release over the list, wherever the press in the window began; the press and its repeats pick nothing.
/// ARC-UI-067 (MW23–MW25): the selected save's picture at its own size from the preview's corner, its info texts and portrait over it
/// while the info display is on, 5005 in red when its info did not read, black with no save (or the save window's new-save row), the
/// cover 748 over the preview, the lens 746, and the toggle 747: a toggle button (GB3) whose press turning it on hides the info and
/// whose next press shows it again (3000 on, 3001 off, as the bar's toggles); the info display's state outlives the window while the
/// button opens up (0x5C4790 is set only by the toggle).
/// ARC-UI-3511 (MW35): the shared scroll bar widget stands beside the list and the wheel over the list scrolls it by three rows; an arrow steps on the press and at each repeat while held, a held track pages (ARC-UI-5598, ledger CHW29, ALP16); PROJECT: while a question is open the list and the bar are held still, and while a question is open the buttons,
/// the toggle and the rows do nothing (the original's question box is modal, not read here).
/// ARC-UI-3038 (census M05, M06): over a complete kit (<see cref="SteamwovenKitScreen.SaveLoad"/>: the top strip, the body background and the bottom strip of the baked set) the screen draws none of the original's arts 336, 335 and 745
/// (<see cref="SteamwovenKitComposer.OwnBackdropArts"/>) and the kit's three parts instead, in the plate's device rectangles; the preview's field and the bottom strip's message box are plain black stand-ins until the kit has them (<see cref="AreaKitStandIns"/>), and
/// the preview, the list, the lens, the cover and the buttons are drawn as before. A part the set lacks, holds at another size or does not load gives the screen's own art whole.
/// </summary>
public partial class AreaSaveListArtView : Control
{
    private static readonly AreaSaveListArtButton[] AllButtons = Enum.GetValues<AreaSaveListArtButton>();
    internal IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    // ARC-UI-2575: the pack's frames are area-resampled at this view's own device scale (the unit scale of the Steamwoven layout).
    private AreaDeviceScale? _claim;
    private AreaDeviceScale Claim => _claim ??= new(this);
    private bool _zoned;
    internal AreaArtFont? _font;
    private AreaArtFontFace? _face;
    internal IReadOnlyList<string> _rows = [];
    internal Texture2D? _preview, _portrait;
    internal AreaSaveInfo? _info;
    internal bool _unread, _toggleDown, _overToggle, _infoShown = true;
    private AreaSaveInfoMessages _messages = AreaSaveInfoMessages.Project;
    private AreaSaveDateOrder _dateOrder;
    private AreaSaveListMode _mode;
    internal int _selected = -1, _top;
    private bool _blocked;
    private AreaSaveListArtButton? _hovered;
    /// <summary>A push button of the window: one of the three art buttons, or an arrow of the bar (no button).</summary>
    internal readonly record struct Hit(AreaSaveListArtButton? Button, AreaSheetScrollBar.Part Arrow);
    // ARC-UI-5598: one button layer; the toggle and the rows are answered apart.
    internal readonly AreaHeldPress<Hit> _press = new(_ => AreaPressKind.Push);
    private readonly AreaScrollTrackHold _track = new();
    private Vector2 _pointer;
    // ARC-UI-3511: the shared scroll bar widget (OF5, ALP10) beside the list; its value is the scroll top.
    internal AreaSheetScrollBar? _bar;
    internal AreaSheetScrollBar.Part _hoverPart;
    private int _dragOffset;
    // ARC-UI-3038: the kit's three parts of the screen (the shared two-strip layer, ARC-UI-3039).
    internal readonly AreaKitTwoStripLayer _kit = new(SteamwovenKitScreen.SaveLoad, "twostrip-saveload");
    internal IReadOnlyList<int> _ownBackdropDrawn = [];

    /// <summary>ARC-UI-5653: a left release over the list (0x546EE0, MW15): the row under the pointer at that moment (its index in the list).</summary>
    public event Action<int>? RowPicked;
    /// <summary>A button released over itself after its press.</summary>
    public event Action<AreaSaveListArtButton>? ButtonPressed;
    /// <summary>A button's interface sound (3000 the press, 3001 the release).</summary>
    public event Action<int>? SoundRequested;

    /// <summary>ARC-UI-5598: whether a held track pages back past the pointer (the Original rules), read at each repeat. Null: no.</summary>
    public Func<bool>? HeldListPressRepeats { get; set; }

    public bool ArtSet => _font is not null;

    public override void _Ready()
    {
        Name = "SaveListArt";
        Size = new Vector2(AreaSaveListArtLayout.ScreenWidth, AreaSaveListArtLayout.ScreenHeight);
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = false;
        SetProcess(false);
        AreaArtTextDraw.Prepare(this);
        AddChild(_faces);
        AddChild(_rings);
    }

    // Over the kit's background: the preview's frame, the lens ring, the Delete button in its ring and the info button.
    internal readonly AreaKitFaceLayer _faces = new();

    // ARC-UI-5203: the strip's two round buttons (Save / Load 321, Back 323) of the kit, through the round-part layer.
    internal readonly AreaKitRoundPartsLayer _rings = new();

    /// <summary>The art's frames by number and the font; ARC-UI-067: the info display's texts and the date's order.</summary>
    public void SetArt(IReadOnlyDictionary<int, Texture2D[]> art, AreaArtFontFace font, AreaSaveInfoMessages messages, AreaSaveDateOrder dateOrder)
    {
        Claim.Release();
        _art = art ?? throw new ArgumentNullException(nameof(art));
        _face = font ?? throw new ArgumentNullException(nameof(font));
        _font = font.Font;
        _messages = messages ?? throw new ArgumentNullException(nameof(messages));
        _dateOrder = dateOrder;
    }

    /// <summary>Shows the rows (the save window's new-save row first) with <paramref name="selected"/> lit; a new opening starts at the
    /// scroll top 0 (0x543380), a changed selection is scrolled into view (MW15) and other renders keep the top (the wheel's too).
    /// <paramref name="blocked"/>: a question is open. ARC-UI-067: the selected save's <paramref name="info"/> and portrait, or
    /// <paramref name="unread"/> when it has a save whose info did not read (neither for none or the new-save row).</summary>
    public void Render(AreaSaveListMode mode, IReadOnlyList<string> rows, int selected, Texture2D? preview, bool blocked, AreaSaveInfo? info = null,
        Texture2D? portrait = null, bool unread = false)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (_font is null) throw new InvalidOperationException("ARC-UI-062: the save window art is not set");
        var opened = !Visible;
        // MW25: the toggle is made anew (up) with the window; the info display keeps its state.
        if (opened) { _top = 0; _hovered = null; _overToggle = false; LetGo(); _toggleDown = false; }
        var follow = opened || selected != _selected;
        (_mode, _rows, _selected, _preview, _blocked, _info, _portrait, _unread) = (mode, rows, selected, preview, blocked, info, portrait, unread);
        if (blocked) LetGo();
        // A drag in progress keeps the live top (the selection does not scroll the list under the thumb).
        if (_bar is { Dragging: true }) _top = Math.Clamp(_top, 0, AreaSaveListArtLayout.MaxScrollTop(rows.Count));
        else _top = follow ? AreaSaveListArtLayout.ScrollTop(_top, selected, rows.Count) : Math.Clamp(_top, 0, AreaSaveListArtLayout.MaxScrollTop(rows.Count));
        MakeBar();
        Visible = true;
        Place();
        QueueRedraw();
    }

    /// <summary>ARC-UI-3511: the bar follows the rows and the scroll top (a drag in progress keeps its own).</summary>
    private void MakeBar()
    {
        if (Art(AreaSaveListArtLayout.UpArrowArt) is not { } up || Art(AreaSaveListArtLayout.DownArrowArt) is not { } down) { _bar = null; return; }
        var max = AreaSaveListArtLayout.MaxScrollTop(_rows.Count);
        if (_bar is { Dragging: true } && _bar.Maximum == max) return;
        if (_bar is not null && _bar.Maximum == max && _bar.Value == _top) return;
        _bar = AreaSaveListArtLayout.MakeBar(_rows.Count, _top, new AreaScrollArrows(up.GetWidth(), up.GetHeight(), down.GetWidth(), down.GetHeight()));
        _bar.Changed += value => { _top = value; QueueRedraw(); };
    }

    /// <summary>The art is dropped (a module whose art did not read): the panel's diagnostic window shows again.</summary>
    public void ClearArt()
    {
        CloseView();
        _bar = null;
        (_art, _font, _face) = (new Dictionary<int, Texture2D[]>(), null, null);
    }

    public void CloseView()
    {
        Visible = false;
        LetGo();
        (_bar, _hoverPart) = (null, AreaSheetScrollBar.Part.None);
        (_hovered, _preview, _portrait, _info) = (null, null, null, null);
        _overToggle = false;
        _kit.Release();
        _faces.Show([]);
        _ownBackdropDrawn = [];
    }

    /// <summary>The screen at the bars' whole factor, centred in the viewport.</summary>
    public void Place()
    {
        var size = GetViewportRect().Size;
        // ARC-UI-2575: with the Steamwoven layout the screen's 800 × 400 body lies in the window zone at the layout's unit scale; ARC-UI-2891: with the column option the whole 800 × 600 screen is fitted to the window's height (SteamwovenColumnMenu.Fit).
        if (AreaGameBarPanel.TwoStripScreen(size) is { } zone)
        {
            Scale = new Vector2((float)zone.Scale, (float)zone.Scale);
            Position = new Vector2((float)zone.X, (float)zone.Y);
            _zoned = true;
            Claim.RedrawIfScaleChanged();
            return;
        }
        if (_zoned) { _zoned = false; Claim.Release(); QueueRedraw(); }
        var factor = AreaGameBarPanel.ScreenFactor(size);
        Scale = new Vector2(factor, factor);
        Position = new Vector2(AreaGameBarPanel.ScreenLeft(size, factor), MathF.Round((size.Y - AreaSaveListArtLayout.ScreenHeight * factor) / 2));
    }

    private Texture2D? Art(int number, int frame = 0) => _art.TryGetValue(number, out var frames) && frame < frames.Length ? frames[frame] : null;

    internal int Frame(AreaSaveListArtButton button)
    {
        var frames = _art.TryGetValue(AreaSaveListArtLayout.Button(button).Art, out var art) ? art.Length : 1;
        // GB3/GB4: a held button shows down over it and idle away from it; another button is not lit while one is held.
        var look = _press.Held is { } held ? held.Button == button && _hovered == button ? AreaBarButtonLook.Down : AreaBarButtonLook.Idle
            : _hovered == button ? AreaBarButtonLook.Hovered : AreaBarButtonLook.Idle;
        return AreaGameBarLayout.Frame(look, Math.Max(1, frames));
    }

    /// <summary>The toggle's frame (GB4): down while on (it stays down under the pointer); its two frames show frame 0 when lit.</summary>
    internal int ToggleFrame()
    {
        var frames = _art.TryGetValue(AreaSaveListArtLayout.ToggleArt, out var art) ? art.Length : 1;
        // GB3: nothing is lit while a button is held.
        return AreaGameBarLayout.Frame(_toggleDown ? AreaBarButtonLook.Down : _overToggle && _press.Held is null ? AreaBarButtonLook.Hovered : AreaBarButtonLook.Idle,
            Math.Max(1, frames));
    }

    private bool ToggleAt(Vector2 at) => Art(AreaSaveListArtLayout.ToggleArt) is { } texture
        && AreaSaveListArtLayout.Contains((AreaSaveListArtLayout.Toggle.X, AreaSaveListArtLayout.Toggle.Y, texture.GetWidth(), texture.GetHeight()), at.X, at.Y);

    /// <summary>MW23/MW24: the info texts while the display is on and the save's info read; 5005 (red) whatever the display when it did
    /// not.</summary>
    internal IReadOnlyList<AreaSaveInfoText> InfoTexts() => _font is not { } font ? []
        : _unread ? [AreaSaveListArtLayout.Unread(font, _messages)]
        : _info is { } info && _infoShown ? AreaSaveListArtLayout.InfoTexts(font, info, _messages, _dateOrder) : [];

    private void DrawText(AreaSaveInfoText text)
    {
        AreaArtTextDraw.Text(this, _face!, text.Text, text.X, text.Y, text.Warning ? AreaSaveListArtLayout.WarningColour : AreaSaveListArtLayout.RowColour);
    }

    public override void _Draw()
    {
        // ARC-UI-2575: the art is shared among the screens of the pre-made family, so the view on screen claims its frames at every draw (only while the Steamwoven layout places it).
        if (_zoned) Claim.Claim(_art.Values.SelectMany(frames => frames));
        if (_font is null || _face is null) { _faces.Show([]); return; }
        DrawRect(new Rect2(0, 0, AreaSaveListArtLayout.ScreenWidth, AreaSaveListArtLayout.ScreenHeight), Colors.Black);
        // ARC-UI-3038: over a complete kit the strips and the body are the kit's and the screen's own arts 336, 335 and 745 are not drawn.
        var kit = _kit.Compose(_zoned, GetViewportRect().Size);
        var own = SteamwovenKitComposer.OwnBackdropArts(SteamwovenKitScreen.SaveLoad, kit);
        var ownDrawn = new List<int>(3);
        _kit.Draw(this, Position, Scale);
        if (own.Contains(AreaSaveListArtLayout.TopStripArt) && Art(AreaSaveListArtLayout.TopStripArt) is { } top) { DrawTextureRect(top, new Rect2(0, 0, top.GetWidth(), top.GetHeight()), false); ownDrawn.Add(AreaSaveListArtLayout.TopStripArt); }
        if (own.Contains(AreaSaveListArtLayout.BottomStripArt) && Art(AreaSaveListArtLayout.BottomStripArt) is { } bottom)
        {
            foreach (var (x, y, width, height) in AreaSaveListArtLayout.BottomStripParts)
                DrawTextureRectRegion(bottom, new Rect2(x, y, width, height), new Rect2(x, 0, width, height));
            ownDrawn.Add(AreaSaveListArtLayout.BottomStripArt);
        }
        var (px, py, pw, ph) = AreaSaveListArtLayout.Preview;
        // The preview's field, picture and frame share one rectangle: over the kit the frame's place on the body as drawn, or a line of the field would show beside the frame.
        var laidCover = _kit.OnBody(AreaSaveListArtLayout.CoverArt, [SteamwovenMenuParts.Cover], Position, Scale);
        var preview = laidCover.Count > 0 ? laidCover[0].Rect : new Rect2(px, py, pw, ph);
        // ARC-UI-3038: the preview's field, which the original's background leaves as a hole over its black, and the bottom strip's message box stand as plain black fields over the kit's background.
        if (kit) AreaKitStandIns.SaveLoad(this, preview);
        // MW23: the picture at its own size (the original's fills the 468 × 300 rectangle from its corner); none, the new-save row or
        // an unread info leave the preview black. PROJECT: the stored picture is the screen fitted into 468 × 300 keeping its shape, so
        // a narrower or lower one is centred; kept within the preview.
        if (_info is not null && !_unread && _preview is not null && _preview.GetWidth() > 0 && _preview.GetHeight() > 0)
        {
            var (w, h) = (Math.Min(pw, _preview.GetWidth()), Math.Min(ph, _preview.GetHeight()));
            DrawTextureRectRegion(_preview, new Rect2(preview.Position + new Vector2((pw - w) / 2, (ph - h) / 2) * preview.Size / new Vector2(pw, ph), new Vector2(w, h) * preview.Size / new Vector2(pw, ph)), new Rect2(0, 0, w, h));
        }
        // The background's preview hole is transparent: the preview shows through it.
        if (own.Contains(AreaSaveListArtLayout.BackgroundArt) && Art(AreaSaveListArtLayout.BackgroundArt) is { } background)
        {
            DrawTextureRect(background, new Rect2(0, AreaSaveListArtLayout.WindowTop, background.GetWidth(), background.GetHeight()), false);
            ownDrawn.Add(AreaSaveListArtLayout.BackgroundArt);
        }
        _ownBackdropDrawn = ownDrawn;
        // MW13: the list's rectangle, five rows taller, is filled black before the rows.
        var (lx, ly, lw, lh) = AreaSaveListArtLayout.List;
        DrawRect(new Rect2(lx, ly, lw, lh + AreaSaveListArtLayout.ListFillExtra), Colors.Black);
        for (var slot = 0; slot < AreaSaveListArtLayout.ShownRows && _top + slot < _rows.Count; slot++)
        {
            var row = _top + slot;
            var (x, y, width, _) = AreaSaveListArtLayout.Row(slot);
            // MW14 fonts carry no flags: the cover blend (MW31).
            AreaArtTextDraw.Text(this, _face, AreaSaveListArtLayout.Fit(_font, _rows[row], width), x, y,
                row == _selected ? AreaSaveListArtLayout.SelectedColour : AreaSaveListArtLayout.RowColour);
        }
        var scroll = new List<AreaKitFaceLayer.Item>();
        if (_bar is { } bar) DrawBar(bar, scroll);
        // MW24: the hero's name, then the portrait at its own size (PO3, size 0), then the other texts.
        var texts = InfoTexts();
        for (var i = 0; i < texts.Count; i++)
        {
            DrawText(texts[i]);
            if (i == 0 && !_unread && _portrait is not null && _info is { Portrait: > 0 })
                DrawTextureRect(_portrait, new Rect2(AreaSaveListArtLayout.Portrait.X, AreaSaveListArtLayout.Portrait.Y, _portrait.GetWidth(), _portrait.GetHeight()), false);
        }
        // MW23: the cover over the preview, whatever it shows.
        var faces = new List<AreaKitFaceLayer.Item>(laidCover);
        if (faces.Count == 0 && Art(AreaSaveListArtLayout.CoverArt) is { } cover) DrawTextureRect(cover, new Rect2(px, py, cover.GetWidth(), cover.GetHeight()), false);
        // MW25, MW34: with no game behind the window (the main menu) the lens shows black; from play the original copies the view around the PC into it
        // (ARC-UI-3510: the picture taken when the window opened).
        var lensRing = _kit.OnBody(AreaSaveListArtLayout.LensArt, [SteamwovenMenuParts.Lens], Position, Scale);
        if (lensRing.Count > 0)
        {
            // The kit's wood has no opening: black up to under the ring, and the view of the world on the ring's middle.
            faces.AddRange(lensRing);
            var middle = lensRing[0].Rect.GetCenter();
            DrawCircle(middle, (float)SteamwovenMenuParts.LensBlackRadius, Colors.Black);
            var side = new Vector2(AreaSaveListArtLayout.Lens.Width, AreaSaveListArtLayout.Lens.Height);
            if (!LensBlack && _lensView is not null) DrawTextureRect(_lensView, new Rect2(middle - side / 2, side), false);
        }
        else if (LensBlack)
        {
            var (lensX, lensY, lensWidth, lensHeight) = AreaSaveListArtLayout.Lens;
            DrawCircle(new Vector2(lensX + lensWidth / 2f, lensY + lensHeight / 2f), lensWidth / 2f - 1, Colors.Black);
        }
        else if (_lensView is not null)
        {
            var (viewX, viewY, viewWidth, viewHeight) = AreaSaveListArtLayout.Lens;
            DrawTextureRect(_lensView, new Rect2(viewX, viewY, viewWidth, viewHeight), false);
        }
        if (lensRing.Count == 0 && Art(AreaSaveListArtLayout.LensArt) is { } lens)
            DrawTextureRect(lens, new Rect2(AreaSaveListArtLayout.Lens.X, AreaSaveListArtLayout.Lens.Y, lens.GetWidth(), lens.GetHeight()), false);
        var rings = new List<AreaKitRoundPartsLayer.Item>();
        foreach (var button in AllButtons)
        {
            var (art, x, y) = AreaSaveListArtLayout.Button(button);
            var frame = Frame(button);
            if (Art(art, frame) is not { } texture) continue;
            if (_kit.OnBody(art, SteamwovenMenuParts.Button(art, x, y, frame), Position, Scale) is { Count: > 0 } socketed) { faces.AddRange(socketed); continue; }
            if (AreaKitRingFaces.Face(art, frame, GetViewportRect().Size) is { } face && AreaKitRoundPartsLayer.KitItem(art, face, (x, y)) is { } ring) rings.Add(_kit.Seat(ring, Position, Scale));
            else DrawTextureRect(texture, new Rect2(x, y, texture.GetWidth(), texture.GetHeight()), false);
        }
        _rings.Show(rings);
        var info = _kit.OnBody(AreaSaveListArtLayout.ToggleArt, [SteamwovenMenuParts.Toggle(ToggleFrame())], Position, Scale);
        faces.AddRange(info);
        faces.AddRange(scroll);
        _faces.Show(faces);
        if (info.Count == 0 && Art(AreaSaveListArtLayout.ToggleArt, ToggleFrame()) is { } toggle)
            DrawTextureRect(toggle, new Rect2(AreaSaveListArtLayout.Toggle.X, AreaSaveListArtLayout.Toggle.Y, toggle.GetWidth(), toggle.GetHeight()), false);
    }

    private void DrawArt(Texture2D? texture, int x, int y, int width = -1, int height = -1)
    {
        if (texture is not null) DrawTextureRect(texture, new Rect2(x, y, width < 0 ? texture.GetWidth() : width, height < 0 ? texture.GetHeight() : height), false);
    }

    /// <summary>The arrow's frame: down while held over it, lit under the pointer; frame 0 for both while the thumb is dragged (0x5807F0).</summary>
    private int ArrowFrame(int art, AreaSheetScrollBar.Part part)
    {
        if (_bar is { Dragging: true }) return 0;
        return AreaCharacterArtDraw.Frame(_art.TryGetValue(art, out var frames) ? frames.Length : 1, _press.Held is not null, _press.Held?.Arrow == part, _hoverPart == part);
    }

    /// <summary>OF5 (0x5807F0): no track art (the window's background is the track); the thumb's cap, one-pixel middle strips and foot stretched to the bar's width, then the arrows.</summary>
    private void DrawBar(AreaSheetScrollBar bar, List<AreaKitFaceLayer.Item> faces)
    {
        var top = bar.DrawnThumbTop(bar.Dragging ? _dragOffset : 0);
        var x = bar.X;
        var width = bar.Width;
        const int capHeight = 5, footHeight = 7;
        if (AreaKitGauges.Thumb(this, x, top, width, bar.ThumbLength) is { Count: > 0 } thumb) faces.AddRange(thumb);
        else
        {
            DrawArt(Art(AreaSaveListArtLayout.ThumbTopArt), x, top, width, capHeight);
            var y = top + capHeight;
            for (var rest = (float)bar.ThumbLength - capHeight; rest > footHeight; rest -= 1f, y++)
                DrawArt(Art(AreaSaveListArtLayout.ThumbMiddleArt), x, y, width, 1);
            DrawArt(Art(AreaSaveListArtLayout.ThumbBottomArt), x, y, width, footHeight);
        }
        DrawArrow(AreaSaveListArtLayout.UpArrowArt, AreaSheetScrollBar.Part.Up, bar.UpArrow, faces);
        DrawArrow(AreaSaveListArtLayout.DownArrowArt, AreaSheetScrollBar.Part.Down, bar.DownArrow, faces);
    }

    private void DrawArrow(int art, AreaSheetScrollBar.Part part, (int X, int Y) at, List<AreaKitFaceLayer.Item> faces)
    {
        var frame = ArrowFrame(art, part);
        if (Art(art, frame) is not { } own) return;
        var kit = AreaKitGauges.Arrow(art, frame, new Rect2(at.X, at.Y, own.GetSize()), this);
        if (kit.Count > 0) faces.AddRange(kit); else DrawArt(own, at.X, at.Y);
    }

    private AreaSaveListArtButton? ButtonAt(Vector2 at)
    {
        foreach (var button in AllButtons)
        {
            var (art, x, y) = AreaSaveListArtLayout.Button(button);
            if (Art(art) is { } texture && AreaSaveListArtLayout.Contains((x, y, texture.GetWidth(), texture.GetHeight()), at.X, at.Y)) return button;
        }
        return null;
    }

    /// <summary>ARC-UI-3503: the window was opened with no game behind it: the lens is black.</summary>
    public bool LensBlack
    {
        get => _lensBlack;
        set { if (_lensBlack == value) return; _lensBlack = value; QueueRedraw(); }
    }

    private bool _lensBlack;

    /// <summary>ARC-UI-3510 (MW34): the world around the player character as it stood when the window opened from play (89 × 89, the lens circle opaque); null shows the background.</summary>
    public Texture2D? LensView
    {
        get => _lensView;
        set { if (ReferenceEquals(_lensView, value)) return; _lensView = value; QueueRedraw(); }
    }

    private Texture2D? _lensView;

    /// <summary>ARC-UI-3503 (MW33): the pointer came over a button or the info toggle (its hint's <c>MainMenu.mes</c> number) or left it (null).</summary>
    public event Action<int?>? HintChanged;

    private int? HintAt(AreaSaveListArtButton? button, bool toggle) => button is { } over ? AreaSaveListArtLayout.Hint(over, _mode) : toggle ? AreaSaveListArtLayout.ToggleHint : null;

    public override void _Notification(int what)
    {
        if (what == NotificationWMWindowFocusOut)
        {
            // ARC-UI-4794: the release never comes; the press goes, nothing is activated.
            LetGo();
            return;
        }
        if (what != NotificationMouseExit || (_hovered is null && !_overToggle && _hoverPart == AreaSheetScrollBar.Part.None)) return;
        (_hovered, _overToggle, _hoverPart) = (null, false, AreaSheetScrollBar.Part.None);
        QueueRedraw();
        HintChanged?.Invoke(null);
    }

    /// <summary>The press and a thumb drag end; nothing is activated and nothing sounds.</summary>
    private void LetGo()
    {
        if (_bar is { Dragging: true } bar) { bar.EndDrag(); _dragOffset = 0; }
        else if (!_press.Down) return;
        _press.Drop();
        QueueRedraw();
    }

    private Hit? HitAt(Vector2 at)
    {
        if (_bar?.PartAt((int)at.X, (int)at.Y) is AreaSheetScrollBar.Part.Up or AreaSheetScrollBar.Part.Down)
            // ALP14: the arrows are hidden while the thumb is dragged.
            return _bar.Dragging ? null : new(null, _bar.PartAt((int)at.X, (int)at.Y));
        return ButtonAt(at) is { } button ? new(button, AreaSheetScrollBar.Part.None) : null;
    }

    /// <summary>ARC-UI-5598: the polled mouse of a held button (ledger CHW29), once a frame while it is down.</summary>
    public override void _Process(double delta)
    {
        // A release that never reached the view must not leave the list moving.
        if (!AreaHeldButton.Down) LetGo();
        PollHeld((long)Time.GetTicksMsec());
    }

    internal void PollHeld(long now)
    {
        // A hidden view gets no release: nothing is held in it any more.
        if (!IsVisibleInTree()) LetGo();
        // Steamwoven: only a press that began on Load, Save, Delete or Back holds it; one that began elsewhere and strays onto it does not press it.
        var at = HitAt(_pointer);
        if (at is { Button: not null } && at != _press.Held && HeldListPressRepeats?.Invoke() != true) at = null;
        var hit = _press.Poll(at, now, out var recorded);
        if (recorded) Record(hit, first: false);
        if (!_press.Down) SetProcess(false);
    }

    /// <summary>A press record (ledger CHW29, ALP16): an arrow steps with its sound, an art button sounds (it acts on its release); the bar reads the record too, whatever is held. True when a button or the bar took it.</summary>
    private bool Record(Hit? hit, bool first)
    {
        if (hit is { Button: null } arrow)
        {
            SoundRequested?.Invoke(AreaSaveListArtLayout.ArrowPressSound);
            _bar?.PressArrow(arrow.Arrow == AreaSheetScrollBar.Part.Up);
        }
        else if (hit is not null) SoundRequested?.Invoke(AreaGameBarLayout.PressSound);
        QueueRedraw();
        if (_bar is not { Dragging: false } bar) return hit is not null;
        _dragOffset = 0;
        return _track.Record(bar, (int)_pointer.X, (int)_pointer.Y, first, HeldListPressRepeats?.Invoke() == true) || hit is not null;
    }

    public override void _GuiInput(InputEvent input)
    {
        if (input is InputEventMouse mouse) _pointer = mouse.Position;
        switch (input)
        {
            case InputEventMouseMotion motion:
                if (_bar is { Dragging: true } dragging && !_blocked)
                {
                    _dragOffset = dragging.Drag((int)motion.Position.Y);
                    QueueRedraw();
                    break;
                }
                var part = _bar is { } hoverBar && !_blocked ? hoverBar.PartAt((int)motion.Position.X, (int)motion.Position.Y) : AreaSheetScrollBar.Part.None;
                if (part is not (AreaSheetScrollBar.Part.Up or AreaSheetScrollBar.Part.Down)) part = AreaSheetScrollBar.Part.None;
                if (part != _hoverPart) { _hoverPart = part; QueueRedraw(); }
                var over = ButtonAt(motion.Position);
                var overToggle = ToggleAt(motion.Position);
                if (over == _hovered && overToggle == _overToggle) break;
                (_hovered, _overToggle) = (over, overToggle);
                QueueRedraw();
                HintChanged?.Invoke(HintAt(over, overToggle));
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel
                when AreaSaveListArtLayout.Contains(AreaSaveListArtLayout.WheelArea, wheel.Position.X, wheel.Position.Y)
                    || _bar is { } wheelBar && wheelBar.InWheelRectangle((int)wheel.Position.X, (int)wheel.Position.Y):
                // ARC-UI-3137: an open question holds the list still.
                if (_blocked) { AcceptEvent(); break; }
                // ARC-UI-3511 (ALP10): the widget's wheel step, three rows, a turn up shows earlier rows.
                if (_bar is { Dragging: false } turning) turning.Turn(wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
                QueueRedraw();
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                var at = ButtonAt(button.Position);
                if (_blocked) { AcceptEvent(); break; }
                // The press lights what is under it even when the pointer did not move since the opening (GB3: down over it), and writes its hint.
                var pressedToggle = ToggleAt(button.Position);
                if (at != _hovered || pressedToggle != _overToggle)
                {
                    (_hovered, _overToggle) = (at, pressedToggle);
                    HintChanged?.Invoke(HintAt(at, pressedToggle));
                }
                QueueRedraw();
                AcceptEvent();
                if (!button.Pressed)
                {
                    // A press taken away meanwhile (the focus went, a question opened) leaves nothing to pick.
                    var held = _press.Down;
                    // GB3: a release elsewhere only lets the button go, silently.
                    var released = _press.Release(HitAt(button.Position));
                    LetGo();
                    if (released is not { } let)
                    {
                        // MW15: silent (the original asks for sound id 0, which no sound table holds).
                        if (held && AreaSaveListArtLayout.RowAt(button.Position.X, button.Position.Y, _top, _rows.Count, _mode) is { } row && row >= 0) RowPicked?.Invoke(row);
                        break;
                    }
                    SoundRequested?.Invoke(let.Button is null ? AreaSaveListArtLayout.ArrowReleaseSound : AreaGameBarLayout.ReleaseSound);
                    if (let.Button is { } acts) ButtonPressed?.Invoke(acts);
                    break;
                }
                // As the world's held press: an event with no button down behind it has no repeats.
                SetProcess(AreaHeldButton.Down);
                if (Record(_press.Press(HitAt(button.Position), (long)Time.GetTicksMsec()), first: true)) break;
                // MW25: a press on the toggle turns it on (the info hidden, 3000) or off (shown again, 3001); its release does nothing.
                if (pressedToggle)
                {
                    _toggleDown = !_toggleDown;
                    _infoShown = !_toggleDown;
                    SoundRequested?.Invoke(_toggleDown ? AreaGameBarLayout.PressSound : AreaGameBarLayout.ReleaseSound);
                }
                break;
        }
    }
}
