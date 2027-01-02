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
    /// <param name="keep">What the plate must not cover besides the target, the most important first.</param>
    /// <param name="free">The part of the screen where it may stand.</param>
    /// <param name="shadow">What lies on the ground at its foot: under the target the plate stands under that too.</param>
    public PadBox Place(double width, double height, PadBox target, IReadOnlyList<PadBox> keep, PadBox free, PadBox? shadow = null)
    {
        ArgumentNullException.ThrowIfNull(keep);
        if (_side is { } stands && At(stands) is var same && Fits(same, stands, 0)) return same;
        foreach (var side in Enum.GetValues<PadPlateSide>())
            if (At(side) is var box && Fits(box, side, Gap)) { _side = side; return box; }
        // Nothing is free: a large plate, or the hero in the way on every side. Then it slides along the target to where it covers nothing, else to where what it covers comes last in the list; the target it covers only where that is as large as the view.
        _side = null;
        PadPlateSide[] sides = [PadPlateSide.Right, PadPlateSide.Left, PadPlateSide.Above, PadPlateSide.Below];
        return sides.SelectMany(Slid).Concat(Beyond()).Concat(sides.Select(At)).Select(box => Into(box, free)).Where(box => !Meet(box, target)).DefaultIfEmpty(Into(At(PadPlateSide.Above), free))
            .MaxBy(box => keep.TakeWhile(other => !Meet(box, other)).Count());

        // Beside the target, past the end of its shadow.
        IEnumerable<PadBox> Beyond() => shadow is not { } lies ? [] : [At(PadPlateSide.Right) with { X = Math.Max(target.Right, lies.Right) + Gap }, At(PadPlateSide.Left) with { X = Math.Min(target.X, lies.X) - Gap - width }];

        // The places on this side with an edge at one of the things to keep in view, the nearest to the target's middle first.
        IEnumerable<PadBox> Slid(PadPlateSide side)
        {
            var box = At(side);
            return side is PadPlateSide.Right or PadPlateSide.Left
                ? keep.SelectMany(other => new[] { other.Bottom + Gap, other.Y - Gap - height }).Where(y => y < target.Bottom && y + height > target.Y).OrderBy(y => Math.Abs(y - box.Y)).Select(y => box with { Y = y })
                : keep.SelectMany(other => new[] { other.Right + Gap, other.X - Gap - width }).Where(x => x < target.Right && x + width > target.X).OrderBy(x => Math.Abs(x - box.X)).Select(x => box with { X = x });
        }

        PadBox At(PadPlateSide side)
        {
            var across = Clamp(target.CentreX - width / 2, free.X, free.Right - width);
            var beside = Clamp(target.CentreY - height / 2, free.Y, free.Bottom - height);
            return side switch
            {
                PadPlateSide.Above => new(across, target.Y - Gap - height, width, height),
                PadPlateSide.Over => Over(new(across, target.Y - Gap - height, width, height)),
                PadPlateSide.Below => new(across, Math.Max(target.Bottom, shadow?.Bottom ?? target.Bottom) + Gap, width, height),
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

    /// <summary>The place of a plate with its edge at the end of a blade; null where the blade has no free side.</summary>
    /// <param name="stands">The side it stood on, which it keeps while that is free.</param>
    public static (PadBox Box, PadBladeSide Side)? AtBlade(double width, double height, PadBox target, IReadOnlyList<PadHilt> hilts, IReadOnlyList<PadBox> keep, PadBox free, PadBladeSide stands)
    {
        ArgumentNullException.ThrowIfNull(hilts);
        foreach (var hilt in hilts.OrderBy(hilt => SideOf(hilt) == stands ? 0 : 1))
        {
            var box = new PadBox(hilt.Right ? hilt.X : hilt.X - width, hilt.Y - height / 2, width, height);
            if (box.X >= free.X && box.Y >= free.Y && box.Right <= free.Right && box.Bottom <= free.Bottom && !Meet(box, target) && !keep.Any(other => Meet(box, other))) return (box, SideOf(hilt));
        }
        return null;

        static PadBladeSide SideOf(PadHilt hilt) => hilt.Right ? PadBladeSide.Right : PadBladeSide.Left;
    }

    internal static PadBox Around(PadBox box, double space) => new(box.X - space, box.Y - space, box.Width + 2 * space, box.Height + 2 * space);

    /// <summary>The two boxes have a place in common.</summary>
    public static bool Meet(PadBox a, PadBox b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    private static PadBox Into(PadBox box, PadBox free) => box with { X = Clamp(box.X, free.X, free.Right - box.Width), Y = Clamp(box.Y, free.Y, free.Bottom - box.Height) };

    // The first edge wins where the plate is larger than the free part.
    internal static double Clamp(double value, double least, double most) => Math.Max(least, Math.Min(value, most));
}
