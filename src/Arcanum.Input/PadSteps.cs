namespace Arcanum.Input;

/// <summary>A direction of the D-pad, or of a stick used as one.</summary>
public enum PadDirection { None, Up, Down, Left, Right }

/// <summary>
/// Turns a held direction into steps of the focus: one at the press, the next after <see cref="RepeatAfter"/>, then one every <see cref="RepeatEvery"/>
/// (docs/ui/console-interface/rules.md). A long frame gives one step, never a burst.
/// </summary>
public sealed class PadSteps
{
    public const double RepeatAfter = .4, RepeatEvery = .1;
    /// <summary>The stick counts as a direction from this deflection and as let go below the lower one.</summary>
    public const double StickPress = .55, StickRelease = .3;
    // The stick keeps its direction until the other axis is clearly the longer one, so a diagonal does not jump between two.
    private const double OtherAxis = 1.3;

    private PadDirection _held, _stick, _last;
    private double _next;
    private bool _armed, _pushed, _down;

    /// <summary>The step of this frame, or None; <paramref name="again"/> tells a repeat from the press.</summary>
    /// <param name="buttons">The directions of the D-pad that move the focus here; the others have an action of their own.</param>
    /// <param name="stick">The left stick moves the focus too.</param>
    public PadDirection Update(PadFrame frame, ControllerButtons buttons, bool stick, double seconds, out bool again)
    {
        again = false;
        // A stick that is pushed in leans a little: it moves nothing until it is let go and back in the middle.
        _pushed = (frame.Buttons & ControllerButtons.L3) != 0 || _pushed && !(frame.LeftStick.Length < StickRelease);
        _stick = stick && !_pushed ? OfStick(frame) : PadDirection.None;
        var now = OfButtons(frame.Buttons & buttons) is var pressed and not PadDirection.None ? pressed : _stick;
        _last = now;
        if (now == PadDirection.None) { (_held, _armed) = (now, true); return now; }
        if (!_armed) return PadDirection.None;
        if (now != _held) { (_held, _next) = (now, RepeatAfter); return now; }
        _next -= seconds;
        if (_next > 1e-9) return PadDirection.None;
        _next = Math.Max(0, _next + RepeatEvery);
        again = true;
        return now;
    }

    /// <summary>What the D-pad holds, told before the frame's actions: one of them may open another layer by a direction, which then moves nothing there.</summary>
    public void See(PadFrame frame) => _down = OfButtons(frame.Buttons) != PadDirection.None;

    /// <summary>Another layer: a direction still held moves nothing until it is let go.</summary>
    public void Drop() => (_held, _armed) = (PadDirection.None, _last == PadDirection.None && !_down);

    /// <summary>Another device: whatever it holds moves nothing until it is let go.</summary>
    public void Reset() => (_held, _stick, _last, _armed, _down) = (PadDirection.None, PadDirection.None, PadDirection.None, false, false);

    public static ControllerButtons Button(PadDirection direction) => direction switch
    {
        PadDirection.Up => ControllerButtons.DpadUp, PadDirection.Down => ControllerButtons.DpadDown,
        PadDirection.Left => ControllerButtons.DpadLeft, PadDirection.Right => ControllerButtons.DpadRight,
        _ => ControllerButtons.None
    };

    private static PadDirection OfButtons(ControllerButtons down) =>
        (down & ControllerButtons.DpadUp) != 0 ? PadDirection.Up : (down & ControllerButtons.DpadDown) != 0 ? PadDirection.Down
        : (down & ControllerButtons.DpadLeft) != 0 ? PadDirection.Left : (down & ControllerButtons.DpadRight) != 0 ? PadDirection.Right : PadDirection.None;

    private PadDirection OfStick(PadFrame frame)
    {
        var (x, y) = (Math.Abs(frame.LeftStick.X), Math.Abs(frame.LeftStick.Y));
        if (!double.IsFinite(x) || !double.IsFinite(y) || frame.LeftStick.Length < (_stick == PadDirection.None ? StickPress : StickRelease)) return PadDirection.None;
        var across = _stick switch
        {
            PadDirection.Left or PadDirection.Right => x * OtherAxis >= y,
            PadDirection.Up or PadDirection.Down => x > y * OtherAxis,
            _ => x > y
        };
        return across ? frame.LeftStick.X > 0 ? PadDirection.Right : PadDirection.Left : frame.LeftStick.Y > 0 ? PadDirection.Down : PadDirection.Up;
    }
}
