using GamepadLab.Core;

namespace Arcanum.World;

/// <summary>
/// The last thing the player asked of the hero wins: an order he gives while the stick is pushed (a click, a touch, a button of the pad) takes the hero from the stick. The stick is silent from then on
/// until it was let go and pushed again, or is turned clearly away from where it was at the order. The original has no stick.
/// </summary>
public sealed class StickSilence
{
    /// <summary>How far it has to turn, in degrees: a whole one of the eight directions, so that a thumb that shakes on the border between two of them is no turn, and every turn is another direction.</summary>
    public const double TurnDegrees = 45;

    /// <summary>The push, 0 to 1 from the edge of the deadzone, a turn needs: the angle of a stick on its way back to the middle says nothing.</summary>
    public const double TurnPush = .5;

    /// <summary>The push that counts as a new one after it was let go: a stick that swings past the middle or trembles there is none.</summary>
    public const double NewPush = .2;

    private static readonly double TurnCosine = Math.Cos(TurnDegrees * Math.PI / 180);

    private enum State { Heard, Silent, LetGo }

    private State _state;
    private Vec2 _last, _ordered;
    private bool _walks, _begins;

    /// <summary>The stick does not walk the hero, however it is pushed.</summary>
    public bool Silent => _state != State.Heard;

    /// <summary>The hero got an order: a stick that is pushed now is silent. One whose push begins in this frame and does not steer yet (<paramref name="steers"/>) is the later wish: what is asked before it is a repeat
    /// of the mouse button or the next blow of a fight.</summary>
    public void Order(bool steers)
    {
        if (_last != default && (steers || !_begins)) (_state, _ordered, _walks) = (State.Silent, _last, false);
    }

    /// <summary>One frame in which a window or a talk has the input: <paramref name="push"/> is the stick itself. It wakes no silent stick, but one that is let go here was let go.</summary>
    public void Seen(Vec2 push)
    {
        (_last, _walks, _begins) = (push, false, false);
        if (_state == State.Silent && push == default) _state = State.LetGo;
    }

    /// <summary>One frame of the stick, pushed by <paramref name="tilt"/>, in which the world listens to it: what of <paramref name="stick"/> walks the hero.</summary>
    public Vec2 Heard(Vec2 stick, double tilt)
    {
        _last = tilt > 0 ? stick : default;
        _state = _state switch
        {
            State.Silent when _last == default => State.LetGo,
            State.Silent when tilt >= TurnPush && Turned(stick, _ordered) => State.Heard,
            State.LetGo when tilt >= NewPush => State.Heard,
            var same => same,
        };
        var walks = !Silent && _last != default;
        (_walks, _begins) = (walks, walks && !_walks);
        return Silent ? default : stick;
    }

    private static bool Turned(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y <= TurnCosine * a.Length * b.Length + 1e-9;
}
