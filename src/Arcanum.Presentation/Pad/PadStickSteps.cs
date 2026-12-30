using Arcanum.Input;
using Arcanum.Simulation.Movement;
using GamepadLab.Core;

namespace Arcanum.Presentation.Pad;

/// <summary>
/// Turns the left stick into single steps in eight directions, by the same border between them that walks the hero (<see cref="DiagnosticGridActor.Resolve"/>). A push steps at once and, held, goes on after a while. A new
/// direction of a stick that is still held waits for the next step, so a push between two directions does not step twice.
/// </summary>
/// <param name="every">The seconds from one step to the next while the stick is held.</param>
public sealed class PadStickSteps(double every = PadSteps.RepeatEvery)
{
    private bool _held, _armed;
    private double _next;

    /// <summary>The step of this frame, or null.</summary>
    public NeighborDirection? Update(Vec2 stick, double seconds)
    {
        if (!double.IsFinite(stick.X) || !double.IsFinite(stick.Y) || stick.Length < (_held ? PadSteps.StickRelease : PadSteps.StickPress))
        {
            _held = false;
            // Only a stick at rest makes the next push count.
            if (!(stick.Length >= PadSteps.StickRelease)) _armed = true;
            return null;
        }
        if (!_armed) return null;
        if (!_held) (_held, _next) = (true, Math.Max(PadSteps.RepeatAfter, every));
        else
        {
            _next -= seconds;
            if (_next > 1e-9) return null;
            _next = Math.Max(0, _next + every);
        }
        return DiagnosticGridActor.Resolve(stick);
    }

    /// <summary>What is held now steps nothing until it is let go.</summary>
    public void Drop() => (_held, _armed) = (false, false);
}
