namespace Arcanum.Input;

/// <summary>
/// The gait the left stick asks for while the gamepad interface is chosen. By its tilt: a push up to the border walks and beyond it runs, with a gap, so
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

    /// <summary>
    /// The gait of a stick that moves the hero, or null when the game's option decides: the stick rests, or "A Direct" is not chosen. Which device is in hand
    /// does not count: the prompts take a moment to follow the pad and leave out a light push, and the hero walks by it all the same.
    /// </summary>
    public bool? Chosen(double tilt, ControlSchemeSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var plays = settings.Pad == PadScheme.Direct && settings.Touch == TouchScheme.Off && tilt > 0;
        var runs = Runs(plays ? tilt : 0, settings.Preferences.Gait);
        return plays ? runs : null;
    }

    /// <summary>The switch: the other gait from now on.</summary>
    public void Switch() => _switched = !_switched;
}
