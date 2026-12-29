namespace Arcanum.Presentation.Pad;

/// <summary>Where a plate stands beside the thing it names: over it, over it and whatever stands in the way there, under it, or at one of its sides.</summary>
public enum PadPlateSide { Above, Over, Below, Right, Left }

/// <summary>
/// The place of the plate with a target's name. It covers neither the target nor what is to stay in view (the hero, a text over a head), and it keeps its side while
/// that still fits, so it does not jump while the hero walks around. Units of 1920 × 1080.
/// </summary>
public sealed class PadPlate
{
    /// <summary>The free space between the plate and the target; another side is only taken where this much is free around the plate.</summary>
    public const double Gap = 14;
    // Farther over the target than this the name would no longer seem to be its own.
    internal const double MostOver = 240;

    private PadPlateSide? _side;

    /// <summary>The side the plate stands on now; null before it stood.</summary>
    public PadPlateSide? Side => _side;

    /// <summary>Another target: the side is chosen anew.</summary>
    public void Forget() => _side = null;

    /// <summary>The place of a plate of this size.</summary>
    /// <param name="keep">What the plate must not cover besides the target.</param>
    /// <param name="free">The part of the screen where it may stand.</param>
    public PadBox Place(double width, double height, PadBox target, IReadOnlyList<PadBox> keep, PadBox free)
    {
        ArgumentNullException.ThrowIfNull(keep);
        if (_side is { } stands && At(stands) is var same && Fits(same, stands, 0)) return same;
        foreach (var side in Enum.GetValues<PadPlateSide>())
            if (At(side) is var box && Fits(box, side, Gap)) { _side = side; return box; }
        // Nothing is free: a target as large as the view, or the hero in the way on every side.
        _side = null;
        return Into(At(PadPlateSide.Above), free);

        PadBox At(PadPlateSide side)
        {
            var across = Clamp(target.CentreX - width / 2, free.X, free.Right - width);
            var beside = Clamp(target.CentreY - height / 2, free.Y, free.Bottom - height);
            return side switch
            {
                PadPlateSide.Above => new(across, target.Y - Gap - height, width, height),
                PadPlateSide.Over => Over(new(across, target.Y - Gap - height, width, height)),
                PadPlateSide.Below => new(across, target.Bottom + Gap, width, height),
                PadPlateSide.Right => new(target.Right + Gap, beside, width, height),
                _ => new(target.X - Gap - width, beside, width, height),
            };
        }

        // Up over what stands in the way there, and over what then does; what is farther up stays out of it.
        PadBox Over(PadBox box)
        {
            for (var i = 0; i < keep.Count && keep.Where(other => Meet(Around(box, Gap), other)).Select(other => (double?)other.Y).Min() is { } top; i++) box = box with { Y = top - Gap - height };
            return box;
        }

        bool Fits(PadBox box, PadPlateSide side, double around) =>
            box.X >= free.X && box.Y >= free.Y && box.Right <= free.Right && box.Bottom <= free.Bottom && !Meet(box, target)
            && (side != PadPlateSide.Over || target.Y - box.Bottom <= MostOver) && !keep.Any(other => Meet(Around(box, around), other));
    }

    internal static PadBox Around(PadBox box, double space) => new(box.X - space, box.Y - space, box.Width + 2 * space, box.Height + 2 * space);

    internal static bool Meet(PadBox a, PadBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    private static PadBox Into(PadBox box, PadBox free) => box with { X = Clamp(box.X, free.X, free.Right - box.Width), Y = Clamp(box.Y, free.Y, free.Bottom - box.Height) };

    // The first edge wins where the plate is larger than the free part.
    internal static double Clamp(double value, double least, double most) => Math.Max(least, Math.Min(value, most));
}
