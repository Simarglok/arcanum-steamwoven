using Arcanum.Input;
using Arcanum.Presentation;
using Arcanum.Presentation.Launcher;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

// The presses of the launcher that belong to no single control: left and right on a line of values, the pages on LB and RB or Q and E, back on B or Esc, and what follows from the time that passed. The engine moves the focus
// and A or Enter presses.
public partial class LauncherPanel
{
    private static readonly Color FocusRed = new(.45f, .1f, .05f), FocusDark = new(.05f, .03f, .02f);
    private static readonly StringName Accept = "ui_accept", Cancel = "ui_cancel", Left = "ui_left", Right = "ui_right";
    private readonly StyleBoxFlat _focusFrame = MakeFocusFrame(ofPad: false);
    private readonly InputEventJoypadButton _padAccept = new() { ButtonIndex = JoyButton.A, Device = -1 }, _padCancel = new() { ButtonIndex = JoyButton.B, Device = -1 };
    // The drop-down list that was open in the last frame: the B that closed it, or finds it open still, is for it alone.
    private OptionButton? _openList;
    private float _reading;
    private bool _padAccepts, _pointerDown, _stale, _stickAside;
    private (LauncherHand Hand, GlyphFamily? Pad, Vector2 Size, bool List, bool Asked, bool OnDo, bool FolderCancel, int FolderRow) _drawnFor;

    /// <summary>The signs of the pad in hand; null while the mouse or the keyboard is.</summary>
    internal Func<GlyphFamily?> Pad { get; set; } = () => null;

    private bool SystemWindowOpen => DialogOpen && _folderPage.List is null && DisplayServer.HasFeature(DisplayServer.Feature.NativeDialogFile);

    public override void _Input(InputEvent input)
    {
        if (!IsOpen) return;
        // The engine gives a finger to the buttons as a mouse of its own number.
        var hand = input switch
        {
            InputEventJoypadButton { Pressed: true } => LauncherHand.Pad,
            InputEventKey { Pressed: true } => LauncherHand.Keys,
            InputEventScreenTouch { Pressed: true } or InputEventMouseButton { Pressed: true, Device: (int)InputEvent.DeviceIdEmulation } => LauncherHand.Touch,
            InputEventMouseButton { Pressed: true } => LauncherHand.Mouse,
            _ => (LauncherHand?)null,
        };
        if (input is InputEventJoypadMotion { Axis: JoyAxis.RightY } right) _reading = Math.Abs(right.AxisValue) >= .2f ? right.AxisValue : 0;
        if (input is InputEventMouseButton { ButtonIndex: MouseButton.Left } mouse) _pointerDown = mouse.Pressed;
        if (hand is not null)
        {
            _pressedWith = hand;
            if (_question.Takes(input) || _quiet.IsNow && Presses(input)) { GetViewport().SetInputAsHandled(); return; }
        }
        if (_question.Asked is not null)
        {
            // The box has taken what is its own; no other button of the pad reaches what lies under it.
            if (input is InputEventJoypadButton { ButtonIndex: not (JoyButton.A or JoyButton.DpadLeft or JoyButton.DpadRight or JoyButton.DpadUp or JoyButton.DpadDown) }) GetViewport().SetInputAsHandled();
            return;
        }
        if (!SystemWindowOpen && (ChangesValue(input) || Leads(input))) GetViewport().SetInputAsHandled();
    }

    /// <summary>A press that would do what has the focus or lies under it; it counts only when it began a moment after the press that brought this screen.</summary>
    private static bool Presses(InputEvent input) => input is InputEventMouseButton { ButtonIndex: MouseButton.Left } or InputEventScreenTouch || input.IsActionPressed(Accept);

    /// <summary>Left and right on a line of values take the next one; held they take one.</summary>
    private bool ChangesValue(InputEvent input)
    {
        var by = 0;
        if (input is InputEventJoypadMotion { Axis: JoyAxis.LeftX } stick)
        {
            // A stick gives many events for one move of it.
            var aside = Math.Abs(stick.AxisValue) >= .5f;
            if (aside && !_stickAside) by = Math.Sign(stick.AxisValue);
            _stickAside = aside;
        }
        else if (input.IsActionPressed(Left, allowEcho: true)) by = -1;
        else if (input.IsActionPressed(Right, allowEcho: true)) by = 1;
        else return false;
        if (_work is not null || _focus is not { Spot: LauncherSpot.Line } focus || _view.Row(focus) is not { Focused: true } || State is not { } state || LauncherModel.Page(_way.Page, state).Line(focus.Line) is not { Choices.Count: > 0 } line) return false;
        if (by != 0 && !input.IsEcho() && line.Step(by) is { } at) Choose(line, at, rests: true);
        return true;
    }

    /// <summary>Back, and the page before or after.</summary>
    private bool Leads(InputEvent input)
    {
        var (back, by) = input switch
        {
            InputEventJoypadButton { Pressed: true } pad => (pad.ButtonIndex == JoyButton.B, pad.ButtonIndex == JoyButton.LeftShoulder ? -1 : pad.ButtonIndex == JoyButton.RightShoulder ? 1 : 0),
            InputEventKey { Pressed: true, Echo: false, CtrlPressed: false, AltPressed: false, MetaPressed: false } key => (key.Keycode == Key.Escape, Letter(key) switch { Key.Q => -1, Key.E => 1, _ => 0 }),
            _ => (false, 0),
        };
        if (!back && by == 0) return false;
        if (_folderPage.List is not null)
        {
            if (back) _folderPage.Back(); else _folderPage.Leap(by);
            return true;
        }
        if (_openList is { } list)
        {
            if (back) { list.GetPopup().Hide(); _openList = null; }
            return true;
        }
        if (back) return StepBack();
        if (_work is null) Turn(by);
        return true;
    }

    /// <summary>The letter of a key; on a keyboard without Latin letters the place it has on one with them.</summary>
    private static Key Letter(InputEventKey key) => key.Keycode is >= Key.A and <= Key.Z ? key.Keycode : key.PhysicalKeycode;

    public override void _Process(double delta)
    {
        if (!IsOpen) return;
        if (_windowWanted is not null && Clock.GetElapsedTime(_windowSince) >= WindowRest) StoreWindow();
        _question.Follow();
        if (_reading != 0 && _question.Asked is null && !_view.Covered && !SystemWindowOpen) _view.Read(_reading * delta);
        var owner = GetViewport().GuiGetFocusOwner();
        _openList = owner is OptionButton button && button.GetPopup().Visible ? button : null;
        // The window of the system lies over this screen: no press of the pad may act behind it.
        PadAccepts(!SystemWindowOpen);
        HoldFocus(owner);
        var family = Pad();
        DressFocus(_focusFrame, ofPad: family is not null);
        var now = (Hand, family, GetViewport().GetVisibleRect().Size, _openList is not null, _question.Asked is not null, _question.OnDo, _folderPage.OnCancel, _folderPage.RowInFocus);
        // Under a finger or a mouse button that is down nothing moves.
        if ((_stale || now != _drawnFor) && !_pointerDown)
        {
            (_stale, _drawnFor) = (false, now);
            if (_way.Page == LauncherPage.Folders) _focus = new(LauncherSpot.Line, Line: new(LauncherLineId.FolderRow, _folderPage.RowInFocus));
            Draw();
        }
        Place();
        _view.KeepInSight();
    }

    /// <summary>A control that went away with the focus on it leaves none, and the engine would then take no direction.</summary>
    private void HoldFocus(Control? owner)
    {
        if (_question.Asked is not null) return;
        if (_folderPage.List is not null) { _folderPage.HoldFocus(); return; }
        if (_keptShown is { } kept)
        {
            if (owner is null) FocusKept();
            else if (_focus != InKept && (kept.IsAncestorOf(owner) || owner == _view._back)) MoveTo(InKept);
        }
        else if (owner is null || !_view.IsAncestorOf(owner)) TakeFocus();
    }

    /// <summary>The focus lies in a page with controls of its own, which the model knows nothing of.</summary>
    private static readonly LauncherFocus InKept = new(LauncherSpot.Line, Line: new(LauncherLineId.FolderRow, -1));

    private void FocusKept()
    {
        _focus = InKept;
        _view.FirstKept.GrabFocus();
    }

    private void Place()
    {
        var size = GetViewport().GetVisibleRect().Size;
        (_backdrop.Position, _backdrop.Size) = (Vector2.Zero, size);
        if (_look is null || _laidOut != (size, Look)) { (_look, _laidOut) = (LauncherLook.For(size, Look), (size, Look)); _question.Dress(_look); }
        _view.Place(_look, size);
        _folderPage.Place(size, 24, Look.Television ? _look : null);
    }

    private LauncherLook? _look;
    private (Vector2 Size, PadLook Look) _laidOut;

    /// <summary>While the screen is open the gamepad's lower button (of any pad) presses what has the focus, in an open list too, and the right one closes the list; the engine gives it only to the
    /// keys, and the game's own windows read the pad themselves.</summary>
    private void PadAccepts(bool on)
    {
        if (on == _padAccepts || on && InputMap.ActionHasEvent(Accept, _padAccept)) return;
        _padAccepts = on;
        if (on) { InputMap.ActionAddEvent(Accept, _padAccept); InputMap.ActionAddEvent(Cancel, _padCancel); }
        else { InputMap.ActionEraseEvent(Accept, _padAccept); InputMap.ActionEraseEvent(Cancel, _padCancel); }
    }

    public override void _ExitTree()
    {
        PadAccepts(false);
        if (_stretched is { } window && IsInstanceValid(window)) window.ContentScaleAspect = _aspect;
    }

    /// <summary>The frame inside the control that has the focus, on the pages with controls of their own: a thin one for the keys, and for the pad a thick one that stands out from the buttons and the paper on a small screen.</summary>
    private static StyleBoxFlat MakeFocusFrame(bool ofPad)
    {
        var frame = new StyleBoxFlat { DrawCenter = false };
        frame.SetCornerRadiusAll(3);
        DressFocus(frame, ofPad);
        return frame;
    }

    private static void DressFocus(StyleBoxFlat frame, bool ofPad)
    {
        var width = ofPad ? 4 : 2;
        if (frame.BorderWidthTop == width) return;
        frame.BorderColor = ofPad ? FocusDark : FocusRed;
        frame.SetBorderWidthAll(width);
    }

    /// <summary>The pad's frame around a fill of its own, for the rows of the list of folders.</summary>
    internal static Theme FilledFocusTheme()
    {
        var frame = MakeFocusFrame(ofPad: true);
        (frame.DrawCenter, frame.BgColor) = (true, FocusRed);
        return FocusTheme(frame);
    }

    private static Theme FocusTheme(StyleBoxFlat frame)
    {
        var theme = new Theme();
        foreach (var type in new[] { nameof(Button), nameof(CheckBox), nameof(OptionButton) }) theme.SetStylebox("focus", type, frame);
        return theme;
    }
}
