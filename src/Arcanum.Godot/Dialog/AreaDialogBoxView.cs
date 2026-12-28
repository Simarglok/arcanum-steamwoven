using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-WORLD-120: the dialog box's art: the background, the button frames by art number and the font.</summary>
public sealed record AreaDialogBoxArt(Texture2D Background, IReadOnlyDictionary<int, IReadOnlyList<Texture2D>> Buttons, AreaArtFontFace Font,
    int LineHeight);

/// <summary>
/// ARC-WORLD-120: the original's dialog box (<see cref="AreaDialogBoxLayout"/>, ledger DB1–DB4) as a control of the window's own size
/// (325 × 136), placed by its parent on the 800 × 600 screen: the background, the text in white art-font lines and the buttons, which
/// show their frames as GB4 (idle, down while held over them, lit under the pointer), act on the release over the pressed button (GB3)
/// and play no sound. The keys go to the app. ARC-UI-070: the text in the original's blend (the box's font has no flags: the cover, MW31).
/// </summary>
public partial class AreaDialogBoxView : Control
{
    internal AreaDialogBoxArt? _art;
    private AreaDialogBoxKind _kind = AreaDialogBoxKind.YesNo;
    internal string _text = "";
    internal IReadOnlyList<IReadOnlyList<(int X, AreaArtGlyph Glyph)>> _lines = [];
    internal IReadOnlyList<(int Art, bool Yes, int X, int Y)> _buttons = [];
    // _hovered is the button under the pointer, _pressed the one held (-1 none).
    private int _hovered = -1, _pressed = -1;

    /// <summary>A button released over itself: true for the yes (accept) button.</summary>
    public event Action<bool>? AnswerRequested;

    public bool HasArt => _art is not null;

    public override void _Ready()
    {
        Name = "DialogBox";
        Size = new Vector2(AreaDialogBoxLayout.Width, AreaDialogBoxLayout.Height);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AreaArtTextDraw.Prepare(this);
        AddChild(_kitPanel);
        AddChild(_rings);
    }

    public override void _EnterTree() => InterfaceHd.Changed += TextFontChanged;

    public override void _ExitTree()
    {
        InterfaceHd.Changed -= TextFontChanged;
        Release();
    }

    // The HD switch changed the text font's widths too. (ARC-UI-4339)
    private void TextFontChanged() { LayText(); QueueRedraw(); }

    private void LayText() { if (_art is { } art && _text is { Length: > 0 } text) _lines = AreaDialogBoxLayout.Lines(art.Font.Font, text, art.LineHeight); }

    // ARC-UI-3347: the accept and cancel buttons of the kit, through the round-part layer.
    internal readonly AreaKitRoundPartsLayer _rings = new();
    // ARC-UI-3335: the box's panel of the kit and its soft shadow, behind the text and the buttons.
    internal readonly AreaKitPanelLayer _kitPanel = new();

    public void SetArt(AreaDialogBoxArt art)
    {
        ArgumentNullException.ThrowIfNull(art);
        // ARC-UI-1819: the textures of an art this view no longer shows are let go.
        Release();
        if (!ReferenceEquals(_art, art)) _missingSaid.Clear();
        _art = art;
        if (Visible) { LayButtons(); QueueRedraw(); }
    }

    // The button arts the present art set lacks, each said once.
    private readonly HashSet<int> _missingSaid = [];

    /// <summary>The box's buttons that the art set holds frames for: one without its art is neither drawn nor pressed and is said once; the
    /// keys, which the app reads, still answer. The game's own set is read all or nothing (<see cref="AreaDialogBoxContent"/>). (ARC-UI-6454)</summary>
    private void LayButtons()
    {
        if (_art is not { } art) return;
        var all = AreaDialogBoxLayout.Buttons(_kind);
        var shown = all.Where(button => HasFrames(art, button.Art)).ToArray();
        foreach (var (number, _, _, _) in all)
            if (!HasFrames(art, number) && _missingSaid.Add(number)) GD.Print($"ARC-UI-6454 dialog box button art {number} missing: the button is not shown");
        // The held and the lit button are indices into the buttons shown.
        if (!shown.SequenceEqual(_buttons)) { _hovered = -1; _pressed = -1; }
        _buttons = shown;
    }

    private static bool HasFrames(AreaDialogBoxArt art, int number) => art.Buttons.TryGetValue(number, out var frames) && frames.Count > 0;

    /// <summary>ARC-UI-3137: forgets the art (a module switch whose game folder has none), closing the box.</summary>
    public void ClearArt() { Release(); _art = null; Close(); }

    // ARC-UI-1819: the pack's frames of the box and its buttons are area-resampled at the window's own device scale (the shared AreaDeviceScale claim). The box on screen claims the art's textures at
    // its draw (the death panel and the menu share one art) and a frame a worker swaps in redraws it; a change of the window's scale moves no pixel by itself (the canvas item is only
    // stretched), so the box also draws again then.
    private AreaDeviceScale? _claim;
    private AreaDeviceScale Claim => _claim ??= new(this);
    private float _drawnScale;

    internal float DeviceScale() => Claim.Current();

    private void Release() => _claim?.Release();

    private IEnumerable<Texture2D> Textures() => _art is { } art ? art.Buttons.Values.SelectMany(frames => frames).Prepend(art.Background) : [];

    private void ClaimScale()
    {
        Claim.Claim(Textures());
        _drawnScale = DeviceScale();
    }

    public override void _Process(double delta)
    {
        if (IsVisibleInTree() && Math.Abs(DeviceScale() - _drawnScale) >= 0.0005f) QueueRedraw();
    }

    /// <summary>Shows the box with <paramref name="text"/> (a line feed starts a new line) at its window point of the screen.</summary>
    public void Show(string text, AreaDialogBoxKind kind, (int X, int Y) point)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_art is null) throw new InvalidOperationException("ARC-WORLD-120: the dialog box art is not set");
        if (!Visible || kind != _kind) { _hovered = -1; _pressed = -1; }
        (_text, _kind) = (text, kind);
        _lines = [];
        LayText();
        LayButtons();
        Position = new Vector2(point.X, point.Y);
        Visible = true;
        QueueRedraw();
    }

    public void Close() { Visible = false; _hovered = -1; _pressed = -1; }

    internal int Index(bool yes)
    {
        for (var i = 0; i < _buttons.Count; i++) if (_buttons[i].Yes == yes) return i;
        return -1;
    }

    internal Vector2 ButtonSize(AreaDialogBoxArt art, int index) => art.Buttons[_buttons[index].Art][0].GetSize();

    /// <summary>GB4: down while held with the pointer over it, lit under the pointer when none is held, idle otherwise.</summary>
    internal int Frame(int index, int frames) => AreaGameBarLayout.Frame(
        _pressed == index && _hovered == index ? AreaBarButtonLook.Down
        : _pressed < 0 && _hovered == index ? AreaBarButtonLook.Hovered : AreaBarButtonLook.Idle, frames);

    private int HitTest(Vector2 at)
    {
        if (_art is not { } art) return -1;
        for (var i = 0; i < _buttons.Count; i++)
            if (new Rect2(_buttons[i].X, _buttons[i].Y, ButtonSize(art, i)).HasPoint(at)) return i;
        return -1;
    }

    public override void _Draw()
    {
        if (_art is not { } art) return;
        ClaimScale();
        var box = new Vector2(AreaDialogBoxLayout.Width, AreaDialogBoxLayout.Height);
        if (!_kitPanel.Show(AreaDialogBoxLayout.BackgroundArt, box)) DrawTextureRect(art.Background, new Rect2(Vector2.Zero, box), false);
        var (x, y, _, _) = AreaDialogBoxLayout.Text;
        for (var line = 0; line < _lines.Count; line++)
            AreaArtTextDraw.Glyphs(this, art.Font, _lines[line], x, y + line * art.LineHeight, AreaDialogBoxLayout.Face);
        var rings = new List<AreaKitRoundPartsLayer.Item>();
        for (var i = 0; i < _buttons.Count; i++)
        {
            var frames = art.Buttons[_buttons[i].Art];
            var frame = Frame(i, frames.Count);
            var at = (_buttons[i].X, _buttons[i].Y);
            if (AreaKitRingFaces.Face(_buttons[i].Art, frame, GetViewportRect().Size) is { } face && AreaKitRoundPartsLayer.KitItem(_buttons[i].Art, face, at) is { } ring) rings.Add(ring);
            else DrawTextureRect(frames[frame], new Rect2(_buttons[i].X, _buttons[i].Y, frames[frame].GetSize()), false);
        }
        _rings.Show(rings);
    }

    public override void _Notification(int what)
    {
        // ARC-UI-4844 (as ARC-UI-4836): the release never comes after the window loses the focus; the press goes and no answer is raised.
        if (what == NotificationWMWindowFocusOut && _pressed >= 0) { _pressed = -1; QueueRedraw(); return; }
        if (what != NotificationMouseExit || _hovered < 0) return;
        _hovered = -1;
        QueueRedraw();
    }

    public override void _GuiInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseMotion motion:
                // While a button is held no other button takes the pointer (GB3).
                var over = HitTest(motion.Position);
                if (_pressed >= 0 && over != _pressed) over = -1;
                if (over != _hovered) { _hovered = over; QueueRedraw(); }
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                var at = HitTest(button.Position);
                if (button.Pressed) { _pressed = at; _hovered = at; QueueRedraw(); }
                else
                {
                    var chosen = _pressed >= 0 && at == _pressed ? _pressed : -1;
                    _pressed = -1; _hovered = at;
                    QueueRedraw();
                    if (chosen >= 0) AnswerRequested?.Invoke(_buttons[chosen].Yes);
                }
                AcceptEvent();
                break;
        }
    }
}
