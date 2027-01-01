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
    private static readonly StringName Accept = "ui_accept", Left = "ui_left", Right = "ui_right";
    private readonly InputEventJoypadButton _padAccept = new() { ButtonIndex = JoyButton.A, Device = -1 };
    private float _reading;
    private bool _padAccepts, _pointerDown, _stale, _stickAside;
    // The line on which left or right went down: held, they go on through its values alone. A key repeats by itself, the pad by these steps.
    private (int By, LauncherLineKey Line)? _held;
    private const ControllerButtons PadDirections = ControllerButtons.DpadUp | ControllerButtons.DpadDown | ControllerButtons.DpadLeft | ControllerButtons.DpadRight;
    private readonly PadSteps _steps = new();
    private ControllerButtons _cross;
    private Vector2 _stick;
    private (LauncherPage, LauncherFolderList?, string?, LauncherWorkKind?, bool) _heldOn;
    private (LauncherHand Hand, GlyphFamily? Pad, LauncherLook? Look, bool Asked, bool OnDo) _drawnFor;

    /// <summary>The signs of the pad in hand; null while the mouse or the keyboard is.</summary>
    internal Func<GlyphFamily?> Pad { get; set; } = () => null;

    private bool SystemWindowOpen => DialogOpen && _folders is null && DisplayServer.HasFeature(DisplayServer.Feature.NativeDialogFile);

    public override void _Input(InputEvent input)
    {
        SeePad(input);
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

    /// <summary>Left and right on a line of values take the next one; held they go on with the repeat of the lists.</summary>
    private bool ChangesValue(InputEvent input)
    {
        var by = 0;
        if (input is InputEventJoypadMotion { Axis: JoyAxis.LeftX or JoyAxis.LeftY } stick)
        {
            // A stick gives many events for one move of it, and one pushed down leans a little to a side.
            var aside = Math.Abs(_stick.X) >= (_stickAside ? PadSteps.StickRelease : PadSteps.StickPress) && Math.Abs(_stick.X) > Math.Abs(_stick.Y);
            if (aside && !_stickAside) by = Math.Sign(_stick.X);
            _stickAside = aside;
            if (stick.Axis == JoyAxis.LeftY && by == 0) return false;
        }
        else if (input.IsActionPressed(Left, allowEcho: true)) by = -1;
        else if (input.IsActionPressed(Right, allowEcho: true)) by = 1;
        else return false;
        var line = LineOfValues();
        if (by != 0 && !input.IsEcho()) _held = line is null ? null : (by, line.Key);
        if (line is null) return false;
        // A key that was already down when this line took the focus changes nothing in it.
        if (by != 0 && _held == (by, line.Key) && line.Step(by) is { } at) Choose(line, at, rests: true);
        return true;
    }

    /// <summary>The line in focus while left and right change its value.</summary>
    private LauncherLine? LineOfValues() => _work is null && _focus is { Spot: LauncherSpot.Line } focus && _view.Row(focus) is { Focused: true } && State is { } state
        && LauncherModel.Page(_way.Page, state).Line(focus.Line) is { Choices.Count: > 0 } line ? line : null;

    /// <summary>What the pad's cross and left stick hold now, whatever else the presses meet.</summary>
    private void SeePad(InputEvent input)
    {
        if (input is InputEventJoypadMotion { Axis: JoyAxis.LeftX or JoyAxis.LeftY } motion) _stick = motion.Axis == JoyAxis.LeftX ? _stick with { X = motion.AxisValue } : _stick with { Y = motion.AxisValue };
        if (input is not InputEventJoypadButton press) return;
        var button = press.ButtonIndex switch
        {
            JoyButton.DpadUp => ControllerButtons.DpadUp, JoyButton.DpadDown => ControllerButtons.DpadDown, JoyButton.DpadLeft => ControllerButtons.DpadLeft, JoyButton.DpadRight => ControllerButtons.DpadRight, _ => ControllerButtons.None,
        };
        _cross = press.Pressed ? _cross | button : _cross & ~button;
    }

    /// <summary>A pad that went away tells nothing of what it held.</summary>
    internal void PadChanged(long device, bool connected)
    {
        if (connected) return;
        (_cross, _stick, _stickAside, _reading, _held) = (ControllerButtons.None, Vector2.Zero, false, 0, null);
        _steps.Reset();
    }

    /// <summary>A direction of the pad that is held goes on, as in the game's own lists: up and down through the rows, left and right through the values of the line they began on. The engine gives only the press.</summary>
    private void GoOn(double seconds)
    {
        var on = (_way.Page, _folders, _folders?.Folder, _work?.Kind, _question.Asked is not null);
        if (on != _heldOn)
        {
            // Another page, another folder, a question: what is still held does nothing there until it is let go.
            (_heldOn, _held) = (on, null);
            _steps.See(new PadFrame(_cross)); // also what went down in this very frame
            _steps.Drop();
        }
        var way = _steps.Update(new PadFrame(_cross) { LeftStick = new(_stick.X, _stick.Y) }, PadDirections, stick: true, seconds, out var again);
        if (!again || _question.Asked is not null || SystemWindowOpen) return;
        if (way is PadDirection.Up or PadDirection.Down) _view.Step(way == PadDirection.Up ? Side.Top : Side.Bottom);
        else if (_held is { } held && held.By == (way == PadDirection.Left ? -1 : 1) && LineOfValues() is { } line && line.Key == held.Line && line.Step(held.By) is { } at) Choose(line, at, rests: true);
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
        if (_folders is not null)
        {
            if (back) StepBack(); else LeapFolders(by);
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
        if (_reading != 0 && _question.Asked is null && !SystemWindowOpen) _view.Read(_reading * delta);
        var owner = GetViewport().GuiGetFocusOwner();
        // The window of the system lies over this screen: no press of the pad may act behind it.
        PadAccepts(!SystemWindowOpen);
        // A row that went away with the focus on it leaves none, and the engine would then take no direction.
        if (owner is null || !_view.IsAncestorOf(owner)) TakeFocus();
        GoOn(delta);
        if (!_pointerDown) Measure();
        var now = (Hand, Pad(), _look, _question.Asked is not null, _question.OnDo);
        // Under a finger or a mouse button that is down nothing moves.
        if ((_stale || now != _drawnFor) && !_pointerDown)
        {
            (_stale, _drawnFor) = (false, now);
            Draw();
        }
        Place();
        _view.KeepInSight();
        if (_pictured) return;
        _pictured = true;
        RenderingServer.Singleton.Connect(RenderingServer.SignalName.FramePostDraw, Callable.From(() => GD.Print($"ARC-UI-6420 launcher first picture (ms since start {Time.GetTicksMsec()}, since the launcher was asked for {Time.GetTicksMsec() - Kit.Begun})")), (uint)ConnectFlags.OneShot);
    }

    private bool _pictured;

    private void Place()
    {
        var size = GetViewport().GetVisibleRect().Size;
        (_backdrop.Position, _backdrop.Size) = (Vector2.Zero, size);
        _view.Place(Measure(), size);
    }

    /// <summary>The sizes, colours and parts for the window as it is. The parts for a window that was just changed come some frames later.</summary>
    private LauncherLook Measure()
    {
        var (size, device) = (GetViewport().GetVisibleRect().Size, GetViewport().GetStretchTransform().Scale.X);
        var kit = IsOpen ? Kit : null;
        if (_look is { } had && _laidOut == (size, Look) && had.Device == device && had.PartsOf(kit) == had.Parts) return had;
        (_look, _laidOut) = (LauncherLook.For(size, Look, kit, device), (size, Look));
        _question.Dress(_look);
        return _look;
    }

    /// <summary>The parts the launcher is drawn with; a test gives it others.</summary>
    internal LauncherKit Kit { get; init; } = new();

    private LauncherLook? _look;
    private (Vector2 Size, PadLook Look) _laidOut;

    /// <summary>While the screen is open the gamepad's lower button (of any pad) presses what has the focus; the engine gives it only to the keys, and the game's own windows read the pad themselves.</summary>
    private void PadAccepts(bool on)
    {
        if (on == _padAccepts || on && InputMap.ActionHasEvent(Accept, _padAccept)) return;
        _padAccepts = on;
        if (on) InputMap.ActionAddEvent(Accept, _padAccept); else InputMap.ActionEraseEvent(Accept, _padAccept);
    }

    public override void _ExitTree()
    {
        global::Godot.Input.JoyConnectionChanged -= PadChanged;
        PadAccepts(false);
        if (_stretched is { } window && IsInstanceValid(window)) window.ContentScaleAspect = _aspect;
    }
}
