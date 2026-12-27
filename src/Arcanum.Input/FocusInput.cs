using GamepadLab.Core;

namespace Arcanum.Input;

public enum FocusCommand { Up, Down, Left, Right, PreviousSection, NextSection, Press, Secondary, Back }

/// <summary>The times (seconds) and the stick travel of the steps: a held direction steps again after the delay and then at the interval; the stick steps past <paramref name="StickOn"/> and is let
/// go below <paramref name="StickOff"/>.</summary>
public sealed record FocusInputOptions(double RepeatDelay = .4, double RepeatInterval = .12, double StickOn = .6, double StickOff = .4)
{
    /// <summary>A direction not seen for so long was let go unseen (the window lost the input meanwhile).</summary>
    public double Forget { get; init; } = .25;
}

/// <summary>
/// Turns the pad's reduced input into steps through a window: the D-pad and the left stick are directions, LB and RB sections, A the press, X the second action, B back. Buttons act on their press
/// edge; a direction acts when it is pressed or turned, and again while it is held.
/// </summary>
public sealed class FocusInput(FocusInputOptions? options = null)
{
    private readonly FocusInputOptions _options = options ?? new();
    private FocusCommand? _held;
    private bool _heldByStick;
    private bool _waitForRelease;
    private double _next, _seen = double.NegativeInfinity;

    /// <summary>A window opened: a direction still held from before does nothing in it until it is let go.</summary>
    public void Reset() { _held = null; _waitForRelease = true; }

    /// <param name="intent">One reduced frame or event; the keyboard's carry no direction and end no hold.</param>
    /// <param name="now">The host's time in seconds.</param>
    /// <param name="stick">Whether the left stick steps too (a scheme that moves a pointer with it keeps it).</param>
    public IReadOnlyList<FocusCommand> Read(IntentFrame intent, double now, bool stick = true)
    {
        ArgumentNullException.ThrowIfNull(intent);
        if (intent.Cancel) return [FocusCommand.Back];
        var commands = new List<FocusCommand>();
        if (intent.Previous) commands.Add(FocusCommand.PreviousSection);
        if (intent.Next) commands.Add(FocusCommand.NextSection);
        if (intent.SourceDeviceId >= 0 && Step(intent, now, stick) is { } step) commands.Add(step);
        if (intent.Confirm) commands.Add(FocusCommand.Press);
        else if (intent.Inspect) commands.Add(FocusCommand.Secondary);
        return commands;
    }

    private FocusCommand? Step(IntentFrame intent, double now, bool stick)
    {
        if (now - _seen > _options.Forget) _held = null;
        _seen = now;
        var pad = intent.MenuDirection != 0 ? intent.MenuDirection < 0 ? FocusCommand.Up : FocusCommand.Down
            : intent.MenuSide != 0 ? intent.MenuSide < 0 ? FocusCommand.Left : FocusCommand.Right : (FocusCommand?)null;
        var direction = pad ?? (stick ? StickDirection(intent.MenuStick) : null);
        if (direction is null) { _held = null; _waitForRelease = false; return null; }
        if (_waitForRelease) return null;
        if (direction != _held)
        {
            (_held, _heldByStick, _next) = (direction, pad is null, now + _options.RepeatDelay);
            return direction;
        }
        if (now < _next) return null;
        _next = now + _options.RepeatInterval;
        return direction;
    }

    // The longer axis decides. A direction the stick holds stays until the stick is well back, so a stick that trembles at the edge steps once.
    private FocusCommand? StickDirection(Vec2 stick)
    {
        var (x, y) = (Math.Abs(stick.X), Math.Abs(stick.Y));
        var travel = Math.Max(x, y);
        if (!(travel >= (_heldByStick && _held is not null ? _options.StickOff : _options.StickOn))) return null;
        if (y >= x) return stick.Y < 0 ? FocusCommand.Up : FocusCommand.Down;
        return stick.X < 0 ? FocusCommand.Left : FocusCommand.Right;
    }
}
