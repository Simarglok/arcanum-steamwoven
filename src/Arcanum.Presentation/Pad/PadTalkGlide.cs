namespace Arcanum.Presentation.Pad;

/// <summary>
/// How the picture of the world goes up behind a talk and comes back: little by little, never with a jump. What stands over the heads is laid out for the end of the way (<see cref="ToGo"/>), so it stands still while the world moves. No clock of its own, no Godot.
/// </summary>
public sealed class PadTalkGlide
{
    /// <summary>Units of 1920 × 1080 a second.</summary>
    public const double Speed = 700;
    // A frame that took longer moves no further than this one.
    private const double LongestFrame = .1;

    private double _last;

    /// <summary>How far the world still has to go up, in pixels of the view; less than nothing when it goes down.</summary>
    public double ToGo { get; private set; }

    /// <summary>One frame.</summary>
    /// <param name="was">How high the world stands, in pixels.</param>
    /// <param name="wanted">How high it is to stand.</param>
    /// <param name="scale">Pixels for one unit.</param>
    /// <returns>How high it stands now.</returns>
    public double Go(double now, double was, double wanted, double scale)
    {
        var seconds = Math.Clamp(now - _last, 0, LongestFrame);
        (_last, ToGo) = (now, 0);
        // The places are read from the lifted picture, so the last pixel may waver.
        if (wanted > 0 && Math.Abs(wanted - was) <= 1) return was;
        var step = Math.Max(1, Math.Round(Speed * scale * seconds));
        var at = was < wanted ? Math.Min(wanted, was + step) : Math.Max(wanted, was - step);
        ToGo = wanted - at;
        return at;
    }

    /// <summary>The world stands where it is to stand: without a talk, or with another device in hand.</summary>
    public void Rest(double now) => (_last, ToGo) = (now, 0);
}
