namespace Arcanum.Presentation.Hud;

/// <summary>
/// The way of a shown level to a new value: every move takes <see cref="Seconds"/>, however far it goes, fast at first and slow at the end, and ends exactly on the value. A value given on the way starts a
/// new move from the level shown then. Engine-free; the host gives it the time. (ARC-UI-5807)
/// </summary>
public sealed class LevelGlide
{
    /// <summary>How long a move takes.</summary>
    public const double Seconds = 0.3;

    private double _from, _age;

    /// <summary>The value the level goes to or stands at.</summary>
    public double Target { get; private set; }

    /// <summary>The level to show now; the target itself once it stands.</summary>
    public double Shown { get; private set; }

    /// <summary>The level has not reached its target yet.</summary>
    public bool Moving { get; private set; }

    /// <summary>Sends the level to <paramref name="target"/>; <paramref name="atOnce"/> puts it there without a move. The same target again changes nothing, unless it is to stand there at once.</summary>
    public void To(double target, bool atOnce)
    {
        if (!double.IsFinite(target)) throw new ArgumentOutOfRangeException(nameof(target));
        if (atOnce || target == Shown && !Moving) { (Target, Shown, Moving) = (target, target, false); return; }
        if (target == Target) return;
        (_from, _age, Target, Moving) = (Shown, 0, target, true);
    }

    /// <summary>Moves on by <paramref name="seconds"/>; a time that is no number or runs backwards ends the move.</summary>
    public void Step(double seconds)
    {
        if (!Moving) return;
        _age += double.IsFinite(seconds) && seconds >= 0 ? seconds : Seconds;
        if (_age >= Seconds) { (Shown, Moving) = (Target, false); return; }
        var left = 1 - _age / Seconds;
        Shown = Target + (_from - Target) * left * left * left;
    }
}
