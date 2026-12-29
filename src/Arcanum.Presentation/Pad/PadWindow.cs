namespace Arcanum.Presentation.Pad;

/// <summary>
/// Whether the game takes the whole window for the pad's interface (owner decision 2026-12-29: no 4:3 picture with the pad). It follows the device in hand, but only one that stayed there:
/// two devices touched in turn change nothing, so the picture never flickers between its two sizes.
/// </summary>
public sealed class PadWindow
{
    /// <summary>The one delay: how long, in seconds, the pad's interface must be in force, or be gone, before the picture follows. It comes after the device tracker's own quarter of a second.</summary>
    public const double Settles = .75;

    private double? _since;

    public bool Whole { get; private set; }

    /// <summary>Once a frame.</summary>
    /// <param name="plays">The pad's interface is in force now.</param>
    /// <param name="now">The time in seconds.</param>
    public void Update(bool plays, double now)
    {
        if (plays == Whole) { _since = null; return; }
        if (_since is not { } since || now < since) { _since = now; return; }
        if (now - since < Settles) return;
        (Whole, _since) = (plays, null);
    }
}
