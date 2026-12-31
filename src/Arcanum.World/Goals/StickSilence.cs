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

    /// <summary>The stick does not walk the hero, however it is pushed.</summary>
    public bool Silent => _state != State.Heard;

    /// <summary>The player gave an order: a stick that is pushed now is silent.</summary>
    public void Order()
    {
        if (_last != default) (_state, _ordered) = (State.Silent, _last);
    }

    /// <summary>One frame of the stick, pushed by <paramref name="tilt"/>, in which the world listens to it: what of <paramref name="stick"/> walks the hero. A frame of a window or a talk is none and changes nothing.</summary>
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
        return Silent ? default : stick;
    }

    private static bool Turned(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y <= TurnCosine * a.Length * b.Length + 1e-9;
}
