namespace Arcanum.Input;

/// <summary>
/// The gait the left stick asks for with the gamepad interface. By its tilt: a push up to the border walks and beyond it runs, with a gap, so
/// a hand that rests on the border does not flicker between the two. By a switch: a press of the stick changes it. What the hero then does is the game's
/// matter (load, prowling, fatigue).
/// </summary>
public sealed class PadGait
{
    /// <summary>The push, 0 to 1 from the edge of the deadzone, that starts to run, and the lower one below which a run becomes a walk again.</summary>
    public const double RunFrom = .8, WalkBelow = .7;

    /// <summary>
    /// The way a second, in whole pushes, of a stick that is on its way to somewhere else: a third of a second from rest to the edge. So fast outward from rest it runs from <see cref="WalkBelow"/> on; so fast inward it
    /// keeps the run, since it is most likely let go, and the last tile is not walked.
    /// </summary>
    public const double Quick = 3;

    private bool _tilted, _switched, _outward;
    private double _last;

    /// <summary>Whether a stick pushed this far asks to run. <paramref name="seconds"/>: the time since the frame before; 0 tells nothing of its speed.</summary>
    public bool Runs(double tilt, PadGaitChoice choice, double seconds = 0)
    {
        if (!double.IsFinite(tilt)) tilt = 0;
        var speed = seconds > 0 ? (tilt - _last) / seconds : 0;
        _outward = tilt > _last && (_last == 0 || _outward);
        _last = tilt;
        _tilted = tilt >= (_tilted ? WalkBelow : RunFrom) || _tilted && tilt > 0 && speed <= -Quick;
        if (choice == PadGaitChoice.Tilt) { _switched = false; return _tilted || _outward && speed >= Quick && tilt >= WalkBelow; }
        return _switched;
    }

    /// <summary>
    /// The gait of a stick that moves the hero, or null when the game's option decides: the stick rests, or the line Controls keeps the original's windows. Which device is in hand
    /// does not count: the prompts take a moment to follow the pad and leave out a light push, and the hero walks by it all the same.
    /// </summary>
    public bool? Chosen(double tilt, ControlSchemeSettings settings, double seconds = 0)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var plays = settings.Choice == ControlChoice.Gamepad && tilt > 0;
        var runs = Runs(plays ? tilt : 0, settings.Preferences.Gait, seconds);
        return plays ? runs : null;
    }

    /// <summary>The switch: the other gait from now on.</summary>
    public void Switch() => _switched = !_switched;
}
