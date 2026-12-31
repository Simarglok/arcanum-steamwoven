using Arcanum.Presentation;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>
/// ARC-UI-1742: the auto-level scheme page of the character sheet in the original's look (<see cref="AreaCharacterSheetSchemesLayout"/>, ledger ALP1..ALP15):
/// a control of 235 × 325 at the sheet's (503, 63), drawn in the page's own coordinates. Art 567, the critter's scheme name centred near the top in
/// Flare12 blue, fifteen rows of scheme names in Flare12 white (blue under the pointer) and the scroll bar at the right: the up and down arrows (art
/// 317, 318) and the thumb (arts 238, 787, 240, stretched to the bar's width). A row writes its scheme into the critter on the press, an arrow steps on the press and at each
/// repeat while held, and a held track pages (ARC-UI-5598, ledger CHW29, ALP16); the NPC
/// sheet (mode 2) hides the row buttons, so nothing answers there but the scroll bar. A button takes the pointer on its rectangle (PROJECT).
/// </summary>
public partial class AreaCharacterSheetSchemesView : Control
{
    private IReadOnlyDictionary<int, Texture2D[]> _art = new Dictionary<int, Texture2D[]>();
    private AreaCharacterSheetFonts? _fonts;
    internal AreaSchemesPageView? _view;
    internal AreaSheetScrollBar? _bar;
    internal int _scroll, _hoverRow = -1, _dragOffset;
    internal AreaSheetScrollBar.Part _hoverPart;
    /// <summary>A push button of the page: a row (its index), or an arrow of the bar (row −1).</summary>
    internal readonly record struct Hit(int Row, AreaSheetScrollBar.Part Arrow);
    internal readonly AreaHeldPress<Hit> _press = new(_ => AreaPressKind.Push);
    private readonly AreaScrollTrackHold _track = new();
    private Vector2 _pointer;

    /// <summary>ARC-UI-5598: whether a held track pages back past the pointer and a held row sets its scheme at every repeat (the Original rules), read at each repeat. Null: no.</summary>
    public Func<bool>? HeldListPressRepeats { get; set; }

    /// <summary>A row pressed: the scheme number it shows.</summary>
    public event Action<int>? SchemeChosen;
    public event Action<int>? SoundRequested;

    /// <summary>ARC-UI-088: the NPC sheet of a dialog (mode 2) hides the row buttons (0x5597C0 hides the fifteen of 0x64C7E8): no hover, no press.</summary>
    public bool ReadOnly { get; set; }

    // ARC-UI-3035: the kit's sheet behind this page (the page draws its own panel art only while the kit has none).
    internal readonly AreaKitSheetView _kitSheet = new();

    /// <summary>The two scroll arrows from the kit, over the page's own drawing. (ARC-UI-5984)</summary>
    internal readonly AreaKitFaceLayer _kitArrows = new() { Name = "KitArrows" };

    public override void _EnterTree() => AreaKitSheets.Changed += QueueRedraw;

    public override void _ExitTree() => AreaKitSheets.Changed -= QueueRedraw;

    public override void _Ready()
    {
        Name = "SheetSchemes";
        var (x, y, width, height) = AreaCharacterSheetArtLayout.Panel;
        Position = new Vector2(x, y);
        Size = new Vector2(width, height);
        MouseFilter = MouseFilterEnum.Stop;
        TextureFilter = TextureFilterEnum.Nearest;
        Visible = false;
        SetProcess(false);
        AreaArtTextDraw.Prepare(this);
        AddChild(_kitSheet);
        AddChild(_kitArrows);
    }

    public void SetArt(IReadOnlyDictionary<int, Texture2D[]> art, AreaCharacterSheetFonts fonts)
    {
        _art = art ?? throw new ArgumentNullException(nameof(art));
        _fonts = fonts ?? throw new ArgumentNullException(nameof(fonts));
        _bar = null;
    }

    /// <summary>The tab's page shows (0x55AC4D): the scroll position is kept while the sheet stays open, as the exe's list offset is (reset at each open).</summary>
    public void ShowPage()
    {
        (_hoverRow, _hoverPart) = (-1, AreaSheetScrollBar.Part.None);
        LetGo();
        Visible = true;
        QueueRedraw();
    }

    public void Render(AreaSchemesPageView? view)
    {
        _view = view;
        if (view is null) _bar = null;
        else if (_bar is null || _bar.Maximum != view.ScrollMaximum)
        {
            _bar = AreaCharacterSheetSchemesLayout.MakeBar(view, Arrows(), Math.Min(_scroll, view.ScrollMaximum));
            _bar.Changed += value => { _scroll = value; QueueRedraw(); };
        }
        QueueRedraw();
    }

    public void CloseView()
    {
        LetGo();
        (_view, _bar, _scroll, _hoverRow, _hoverPart) = (null, null, 0, -1, AreaSheetScrollBar.Part.None);
        Visible = false;
    }

    private Texture2D? Art(int number, int frame = 0) => AreaCharacterArtDraw.Art(_art, number, frame);

    private int Frames(int art) => _art.TryGetValue(art, out var frames) ? frames.Length : 1;

    private AreaScrollArrows Arrows() => new(Art(AreaCharacterSheetSchemesLayout.UpArrowArt)?.GetWidth() ?? 0, Art(AreaCharacterSheetSchemesLayout.UpArrowArt)?.GetHeight() ?? 0,
        Art(AreaCharacterSheetSchemesLayout.DownArrowArt)?.GetWidth() ?? 0, Art(AreaCharacterSheetSchemesLayout.DownArrowArt)?.GetHeight() ?? 0);

    private void DrawArt(Texture2D? texture, int x, int y, int width = -1, int height = -1)
    {
        if (texture is not null) DrawTextureRect(texture, new Rect2(x, y, width < 0 ? texture.GetWidth() : width, height < 0 ? texture.GetHeight() : height), false);
    }

    private void DrawText(string text, int x, int y, AreaSheetColour colour, bool centred)
    {
        if (_fonts?.Flare is not { } face || text.Length == 0) return;
        AreaArtTextDraw.Text(this, face, text, centred ? x - face.Font.Measure(text).Width / 2 : x, y, AreaCharacterSheetArtLayout.Rgb(colour));
    }

    /// <summary>The arrow's frame: down while held over it, lit under the pointer (the buttons' rule); frame 0 for both while the thumb is dragged (0x5807F0
    /// paints the hidden buttons' art).</summary>
    private int ArrowFrame(int art, AreaSheetScrollBar.Part part)
    {
        if (_bar is { Dragging: true }) return 0;
        return AreaCharacterArtDraw.Frame(Frames(art), _press.Held is not null, _press.Held?.Arrow == part, _hoverPart == part);
    }

    public override void _Draw()
    {
        var arrows = new List<AreaKitFaceLayer.Item>();
        DrawPage(arrows);
        _kitArrows.Show(arrows);
    }

    private void DrawPage(List<AreaKitFaceLayer.Item> arrows)
    {
        if (_fonts is null) return;
        // ARC-UI-3035: the kit's sheet for this page, if any, stands behind and the page's own panel art is not drawn.
        _kitSheet.Set(AreaCharacterSheetSchemesLayout.BackgroundArt, Size);
        if (!_kitSheet.Shown) DrawArt(Art(AreaCharacterSheetSchemesLayout.BackgroundArt), 0, 0);
        if (_view is not { } view) return;
        if (view.SchemeName is { } name) DrawText(name, AreaCharacterSheetSchemesLayout.HeaderCentreX, AreaCharacterSheetSchemesLayout.HeaderY, AreaSheetColour.Blue, centred: true);
        for (var row = 0; row < view.ShownRows; row++)
        {
            if (AreaCharacterSheetSchemesLayout.EntryAt(view, _scroll, row) is not { } entry) continue;
            var (x, y, _, _) = AreaCharacterSheetSchemesLayout.Row(row);
            DrawText(entry.Name, x, y, row == _hoverRow && !ReadOnly ? AreaSheetColour.Blue : AreaSheetColour.White, centred: false);
        }
        if (_bar is { } bar) DrawBar(bar, arrows);
    }

    private void DrawBar(AreaSheetScrollBar bar, List<AreaKitFaceLayer.Item> arrows)
    {
        var top = bar.DrawnThumbTop(bar.Dragging ? _dragOffset : 0);
        var (x, _, width, _) = AreaCharacterSheetSchemesLayout.Bar;
        var length = bar.ThumbLength;
        // 0x5807F0: the cap (5 high), one-pixel strips while the length less 5 is more than 7, then the foot (7 high), each stretched to the bar's width.
        if (AreaKitGauges.Thumb(this, x, top, width, length) is { Count: > 0 } thumb) arrows.AddRange(thumb);
        else
        {
            DrawArt(Art(AreaCharacterSheetSchemesLayout.ThumbTopArt), x, top, width, AreaCharacterSheetSchemesLayout.ThumbTopHeight);
            var y = top + AreaCharacterSheetSchemesLayout.ThumbTopHeight;
            for (var rest = (float)length - AreaCharacterSheetSchemesLayout.ThumbTopHeight; rest > AreaCharacterSheetSchemesLayout.ThumbBottomHeight; rest -= 1f, y++)
                DrawArt(Art(AreaCharacterSheetSchemesLayout.ThumbMiddleArt), x, y, width, 1);
            DrawArt(Art(AreaCharacterSheetSchemesLayout.ThumbBottomArt), x, y, width, AreaCharacterSheetSchemesLayout.ThumbBottomHeight);
        }
        DrawArrow(AreaCharacterSheetSchemesLayout.UpArrowArt, AreaSheetScrollBar.Part.Up, bar.UpArrow, arrows);
        DrawArrow(AreaCharacterSheetSchemesLayout.DownArrowArt, AreaSheetScrollBar.Part.Down, bar.DownArrow, arrows);
    }

    // The kit's idle plate in the art's rectangle, over it the plate of the state; without the plate the art's own frame.
    private void DrawArrow(int art, AreaSheetScrollBar.Part part, (int X, int Y) at, List<AreaKitFaceLayer.Item> arrows)
    {
        if (Art(art) is not { } own) return;
        var frame = ArrowFrame(art, part);
        if (AreaKitSheets.Face(art, 0) is not { } idle)
        {
            DrawArt(Art(art, frame), at.X, at.Y);
            return;
        }
        var place = new Rect2(at.X, at.Y, own.GetSize());
        arrows.Add(new(art, idle, place));
        if (AreaKitSheets.Face(art, frame) is { } state && state != idle) arrows.Add(new(art, state, place));
    }

    private int RowAt(Vector2 at) => ReadOnly || _view is null ? -1 : AreaCharacterSheetSchemesLayout.EntryAt(_view, _scroll, AreaCharacterSheetSchemesLayout.RowAt(at.X, at.Y)) is not null
        ? AreaCharacterSheetSchemesLayout.RowAt(at.X, at.Y) : -1;

    private AreaSheetScrollBar.Part PartAt(Vector2 at) => _bar?.PartAt((int)at.X, (int)at.Y) ?? AreaSheetScrollBar.Part.None;

    public override void _Notification(int what)
    {
        // ARC-UI-4836 (as ARC-UI-4794): the release never comes after the window loses the focus; the press goes, nothing is activated and no sound plays.
        if (what == NotificationWMWindowFocusOut)
        {
            LetGo();
            return;
        }
        if (what != NotificationMouseExit) return;
        if (_hoverRow < 0 && _hoverPart == AreaSheetScrollBar.Part.None) return;
        (_hoverRow, _hoverPart) = (-1, AreaSheetScrollBar.Part.None);
        QueueRedraw();
    }

    /// <summary>The press and a thumb drag end; nothing is activated and nothing sounds.</summary>
    private void LetGo()
    {
        if (_bar is { Dragging: true } bar) { bar.EndDrag(); _dragOffset = 0; }
        else if (!_press.Down) return;
        _press.Drop();
        QueueRedraw();
    }

    private Hit? HitAt(Vector2 at) => PartAt(at) is AreaSheetScrollBar.Part.Up or AreaSheetScrollBar.Part.Down
        // ALP14: the arrows are hidden while the thumb is dragged.
        ? _bar is { Dragging: true } ? null : new(-1, PartAt(at))
        : RowAt(at) is var row and >= 0 ? new(row, AreaSheetScrollBar.Part.None) : null;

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
        // Steamwoven sets a scheme on the press alone: no repeat, and no thumb or track hold that strays onto a row, presses one.
        var at = HitAt(_pointer);
        if (at is { Row: >= 0 } && HeldListPressRepeats?.Invoke() != true) at = null;
        var hit = _press.Poll(at, now, out var recorded);
        if (recorded) Record(hit, first: false);
        if (!_press.Down) SetProcess(false);
    }

    /// <summary>A press record: on an arrow a step with its sound, on a row its scheme (silent); the bar reads the record too, whatever is held.</summary>
    private void Record(Hit? hit, bool first)
    {
        if (hit is { Row: < 0 } arrow)
        {
            SoundRequested?.Invoke(AreaCharacterSheetSchemesLayout.ArrowPressSound);
            _bar?.PressArrow(arrow.Arrow == AreaSheetScrollBar.Part.Up);
        }
        else if (hit is { } row && _view is { } view && AreaCharacterSheetSchemesLayout.EntryAt(view, _scroll, row.Row) is { } entry) SchemeChosen?.Invoke(entry.Number);
        if (_bar is { } bar && !bar.Dragging)
        {
            _track.Record(bar, (int)_pointer.X, (int)_pointer.Y, first, HeldListPressRepeats?.Invoke() == true);
            _dragOffset = 0;
        }
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent input)
    {
        if (_bar is null) return;
        if (input is InputEventMouse mouse) _pointer = mouse.Position;
        switch (input)
        {
            case InputEventMouseMotion motion:
                if (_bar.Dragging)
                {
                    _dragOffset = _bar.Drag((int)motion.Position.Y);
                    QueueRedraw();
                    break;
                }
                var (row, part) = (RowAt(motion.Position), PartAt(motion.Position));
                // The wheel rectangle's rows are the buttons; the bar's arrows answer only on the arrows (a thumb or track press is not a button).
                if (part is not (AreaSheetScrollBar.Part.Up or AreaSheetScrollBar.Part.Down)) part = AreaSheetScrollBar.Part.None;
                if (row == _hoverRow && part == _hoverPart) break;
                (_hoverRow, _hoverPart) = (row, part);
                QueueRedraw();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel:
                if (_bar.InWheelRectangle((int)wheel.Position.X, (int)wheel.Position.Y))
                {
                    _bar.Turn(wheel.ButtonIndex == MouseButton.WheelUp ? 1 : -1);
                    QueueRedraw();
                    AcceptEvent();
                }
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                OnButton(button);
                AcceptEvent();
                break;
        }
    }

    private void OnButton(InputEventMouseButton button)
    {
        var at = HitAt(button.Position);
        if (button.Pressed)
        {
            // As the world's held press: an event with no button down behind it has no repeats.
            SetProcess(AreaHeldButton.Down);
            Record(_press.Press(at, (long)Time.GetTicksMsec()), first: true);
            return;
        }
        if (_press.Release(at) is { Row: < 0 }) SoundRequested?.Invoke(AreaCharacterSheetSchemesLayout.ArrowReleaseSound);
        LetGo();
        QueueRedraw();
    }
}
