using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>What the quantity pane shows besides its state: the background art, each button's frames (a null entry: the button's art did not read) and the count's font (null: no count).</summary>
public sealed record AreaQuantityPaneLook(Texture2D? Background, IReadOnlyList<Texture2D[]?> Buttons, AreaArtFontFace? CountFont);

/// <summary>
/// ARC-UI-1884: the original's quantity pane (bar mode 9, ledger QW3, QW3a) drawn in the bottom strip over the message window: art 298, the five push buttons
/// (All, up, down, Accept, Cancel; the bar's buttons: down while held over them, lit under the pointer), the kind's icon at (269, 534) and the count in six
/// digits of the roller font (art 25) from (404, 545). It raises what the pointer does on the buttons; the app decides (up and down act on
/// the press and at each repeat while held, ARC-UI-5598, the rest on a release over the button).
/// </summary>
public partial class AreaQuantityPaneView : Control
{
    internal TextureRect _background = null!, _icon = null!;
    internal CountLayer _count = null!;
    internal readonly TextureRect[] _buttons = new TextureRect[QuantityPaneRules.Buttons.Count];
    private AreaQuantityPaneLook? _look;
    internal int _value;
    private int? _hovered;
    // ARC-UI-5598 (ledger CHW29): the five are push buttons of one layer; the pointer in the pane's own coordinates.
    internal readonly AreaHeldPress<int> _press = new(_ => AreaPressKind.Push);
    private Vector2 _pointer;

    /// <summary>A left press on a button of <see cref="QuantityPaneRules.Buttons"/>, again at each repeat while it is held, and the release of the held one (over the button or not).</summary>
    public event Action<QuantityPaneAction>? ButtonPressed;
    public event Action<QuantityPaneAction, bool>? ButtonReleased;

    // ARC-UI-3347: the All button of the kit over the pane's own art, through the round-part layer (its rect stays for the pointer); over the kit's panel it is one of the pane's faces.
    internal readonly AreaKitRoundPartsLayer _rings = new();

    internal readonly AreaKitPane _kit;

    public AreaQuantityPaneView() => _kit = new(Render);

    public override void _Ready()
    {
        Name = "QuantityPane";
        SetProcess(false);
        MouseFilter = MouseFilterEnum.Ignore;
        Size = new Vector2(AreaGameBarLayout.ScreenWidth, AreaGameBarLayout.BottomHeight);
        // The background takes the clicks over the pane, so the message window under it does not scroll its entries.
        _background = new TextureRect { Name = "Background", Position = Local(QuantityPaneRules.BackgroundX, QuantityPaneRules.BackgroundY), MouseFilter = MouseFilterEnum.Stop };
        _background.GuiInput += input => PaneInput(_background, input);
        AddChild(_background);
        AddChild(_kit);
        _icon = new TextureRect { Name = "Icon", Position = Local(QuantityPaneRules.IconX, QuantityPaneRules.IconY), MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        AddChild(_icon);
        _count = new CountLayer { Name = "Count", MouseFilter = MouseFilterEnum.Ignore, Size = Size };
        AreaArtTextDraw.Prepare(_count);
        AddChild(_count);
        for (var b = 0; b < _buttons.Length; b++)
        {
            var button = QuantityPaneRules.Buttons[b];
            var rect = new TextureRect { Name = "Quantity" + button.Action, Position = Local(button.X, button.Y), MouseFilter = MouseFilterEnum.Stop, Visible = false };
            var index = b;
            rect.GuiInput += input => PaneInput(rect, input);
            rect.MouseEntered += () => { _hovered = index; Render(); };
            rect.MouseExited += () => { if (_hovered == index) _hovered = null; Render(); };
            AddChild(rect);
            _buttons[b] = rect;
        }
        AddChild(_rings);
        AddChild(_kit.Faces);
        // Hidden mid-press (the bars went away): no release reaches the view, so the press and the hover are forgotten.
        VisibilityChanged += () => { if (!Visible) { _press.Drop(); _hovered = null; Render(); } };
        Render();
    }

    /// <summary>The strip is the bottom one (origin 0, 441): screen coordinates become the strip's own.</summary>
    private static Vector2 Local(int x, int y) => new(x, y - AreaGameBarLayout.BottomTop);

    /// <summary>The button at a point of the pane.</summary>
    private int? ButtonAt(Vector2 at)
    {
        for (var b = 0; b < _buttons.Length; b++) if (_buttons[b].Visible && _buttons[b].GetRect().HasPoint(at)) return b;
        return null;
    }

    // Godot sends the moves and the release to the control that took the press.
    private void PaneInput(Control rect, InputEvent input)
    {
        if (input is InputEventMouse mouse) _pointer = rect.Position + mouse.Position;
        if (input is not InputEventMouseButton { ButtonIndex: MouseButton.Left } click) return;
        rect.AcceptEvent();
        var at = ButtonAt(_pointer);
        if (click.Pressed)
        {
            // As the world's held press: an event with no button down behind it has no repeats.
            SetProcess(AreaHeldButton.Down);
            if (_press.Press(at, (long)Time.GetTicksMsec()) is { } button) PressOn(button);
            return;
        }
        var held = _press.Held;
        var over = _press.Release(at) is not null;
        Render();
        if (held is { } let) ButtonReleased?.Invoke(QuantityPaneRules.Buttons[let].Action, over);
    }

    private void PressOn(int button)
    {
        Render();
        ButtonPressed?.Invoke(QuantityPaneRules.Buttons[button].Action);
    }

    /// <summary>ARC-UI-5598: the polled mouse of a held button (ledger CHW29), once a frame while it is down.</summary>
    public override void _Process(double delta)
    {
        // A release that never reached the pane must not leave the count running.
        if (!AreaHeldButton.Down) { _press.Drop(); Render(); }
        PollHeld((long)Time.GetTicksMsec());
    }

    internal void PollHeld(long now)
    {
        // A hidden pane gets no release: nothing is held in it any more.
        if (!IsVisibleInTree()) _press.Drop();
        if (_press.Poll(ButtonAt(_pointer), now) is { } button) PressOn(button);
        if (!_press.Down) SetProcess(false);
    }

    /// <summary>ARC-UI-4794 (as ARC-UI-3690): a window that loses the focus during a press gets no release through <c>gui_input</c>, so the press is let go here, over nothing: nothing is activated and no sound plays.</summary>
    public override void _Notification(int what)
    {
        if (what != NotificationWMWindowFocusOut || !_press.Down) return;
        var held = _press.Held;
        _press.Drop();
        Render();
        if (held is { } button) ButtonReleased?.Invoke(QuantityPaneRules.Buttons[button].Action, false);
    }

    /// <summary>Draws <paramref name="look"/>.</summary>
    public void Bind(AreaQuantityPaneLook look)
    {
        _look = look ?? throw new ArgumentNullException(nameof(look));
        if (IsNodeReady()) Render();
    }

    /// <summary>The count shown and the kind's icon (null: unset, nothing is drawn there).</summary>
    public void SetState(int count, Texture2D? icon)
    {
        _value = count;
        _icon.Texture = icon;
        _icon.Visible = icon is not null;
        if (icon is not null)
        {
            _icon.Size = icon.GetSize();
            ItemPictures.DrawnBy(_icon, icon);
        }
        _count.Set(_look?.CountFont, count);
    }

    private void Render()
    {
        var look = _look;
        _background.Texture = look?.Background;
        _background.Visible = look?.Background is not null;
        if (look?.Background is { } background) _background.Size = background.GetSize();
        _kit.Show(QuantityPaneRules.BackgroundArt, _background);
        _count.Set(look?.CountFont, _value);
        var rings = new List<AreaKitRoundPartsLayer.Item>();
        var flat = new List<(TextureRect Rect, int Art, int Frame)>();
        for (var b = 0; b < _buttons.Length; b++)
        {
            var frame = DrawButton(_buttons[b], look?.Buttons.ElementAtOrDefault(b), b);
            if (SteamwovenKitTable.FlatFaces.ContainsKey(QuantityPaneRules.Buttons[b].Art)) flat.Add((_buttons[b], QuantityPaneRules.Buttons[b].Art, frame));
            if (!_kit.Lay(_buttons[b], QuantityPaneRules.Buttons[b].Art, frame)) AreaKitRingButtonRect.Apply(_buttons[b], QuantityPaneRules.Buttons[b].Art, frame, rings);
        }
        _rings.Show(rings);
        // The plus and the minus stand in no well: their faces take the arts' places. (ARC-UI-5986)
        _kit.LayFlat(flat);
        _kit.ShowFaces();
    }

    // A button's frame (GB4): down while held with the pointer over it; lit (two steps) under the pointer; else idle. A button whose art did not read is
    // not shown (no invisible area takes the pointer).
    private int DrawButton(TextureRect rect, Texture2D[]? frames, int button)
    {
        rect.Visible = frames is { Length: > 0 };
        if (frames is not { Length: > 0 }) return 0;
        var held = _press.Held == button;
        var hovered = _hovered == button;
        var look = held && hovered ? AreaBarButtonLook.Down : hovered && !held ? AreaBarButtonLook.Hovered : AreaBarButtonLook.Idle;
        var frame = AreaGameBarLayout.Frame(look, frames.Length);
        rect.Texture = frames[frame];
        rect.Size = frames[0].GetSize();
        return frame;
    }

    /// <summary>The count: its digits right-aligned in six cells of the roller font's "0" width (0x56A300), black.</summary>
    internal sealed partial class CountLayer : Control
    {
        private AreaArtFontFace? _face;
        private int _count;

        public AreaArtFontFace? Font => _face;

        public void Set(AreaArtFontFace? face, int count)
        {
            if (ReferenceEquals(face, _face) && count == _count) return;
            _face = face; _count = count;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_face is not { } face) return;
            var cell = face.Font.Layout("0") is { Count: > 0 } zero ? zero[0].Glyph.Advance : 0;
            var cells = QuantityPaneRules.Cells(_count);
            for (var k = 0; k < cells.Count; k++)
                if (cells[k] is { } digit)
                    AreaArtTextDraw.Text(this, face, digit.ToString(), QuantityPaneRules.CountX + (cells.Count - 1 - k) * cell, QuantityPaneRules.CountY - AreaGameBarLayout.BottomTop, (0, 0, 0));
        }
    }
}
