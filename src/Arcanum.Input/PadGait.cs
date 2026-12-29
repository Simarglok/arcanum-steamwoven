namespace Arcanum.Input;

/// <summary>
/// The gait the left stick asks for while the gamepad interface has the pad. By its tilt: a push up to the border walks and beyond it runs, with a gap, so
/// a hand that rests on the border does not flicker between the two. By a switch: a press of the stick changes it. What the hero then does is the game's
/// matter (load, prowling, fatigue).
/// </summary>
public sealed class PadGait
{
    /// <summary>The push, 0 to 1 from the edge of the deadzone, that starts to run, and the lower one below which a run becomes a walk again.</summary>
    public const double RunFrom = .8, WalkBelow = .7;

    private bool _tilted, _switched;

    /// <summary>Whether a stick pushed this far asks to run.</summary>
    public bool Runs(double tilt, PadGaitChoice choice)
    {
        _tilted = double.IsFinite(tilt) && tilt >= (_tilted ? WalkBelow : RunFrom);
        if (choice == PadGaitChoice.Tilt) { _switched = false; return _tilted; }
        return _switched;
    }

    /// <summary>The switch: the other gait from now on.</summary>
    public void Switch() => _switched = !_switched;
}
