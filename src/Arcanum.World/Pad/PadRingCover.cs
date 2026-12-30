using Arcanum.Data.Area;

namespace Arcanum.World;

/// <summary>Points spread evenly over a picture, at most <paramref name="Most"/> along each side; each is the middle of its part, so that none lies on the empty edge of the picture.</summary>
public readonly record struct PadPictureNet(PadScreenBox Box, int Most)
{
    /// <summary>A few points, which settle nearly every question, and a close net for a thin or half hidden picture.</summary>
    public const int Coarse = 4, Close = 12;

    private int Width => Box.Right - Box.Left;
    private int Height => Box.Bottom - Box.Top;
    public int Columns => Math.Min(Most, Width);
    public int Rows => Math.Min(Most, Height);

    public (int X, int Y) At(int column, int row) => (Box.Left + (2 * column + 1) * Width / (2 * Columns), Box.Top + (2 * row + 1) * Height / (2 * Rows));
}

/// <summary>
/// Whether the whole ring of the pad's target lies over the bodies: while what is drawn over the target hides its whole picture, and for <see cref="Hold"/> seconds after that. The hero stands beside whom he
/// strikes and covers him with one frame of a walk or a turn and not with the next, so the ring goes up at once and comes down only when the target stayed in view. It never tells what the pad may name (<see cref="PadNear"/>).
/// </summary>
/// <remarks>One thread, one target at a time; it holds nothing of the map but the key.</remarks>
public sealed class PadRingCover
{
    /// <summary>The seconds after which the pictures are asked again, and those the ring stays up for after the target came into view.</summary>
    public const double AskAgain = .1, Hold = .5;

    private AreaObjectKey? _key;
    private double _askedAt, _hiddenAt;

    /// <summary>The ring of the target goes over the bodies now.</summary>
    /// <param name="hidden">Whether what is drawn over the target hides its whole picture.</param>
    public bool Over(AreaObjectKey? target, double now, Func<AreaObjectKey, bool> hidden)
    {
        ArgumentNullException.ThrowIfNull(hidden);
        if (target is not { } key) { _key = null; return false; }
        // A clock that went back asks anew too.
        if (_key != key || now < _askedAt) (_key, _askedAt, _hiddenAt) = (key, double.NegativeInfinity, double.NegativeInfinity);
        if (now - _askedAt >= AskAgain)
        {
            _askedAt = now;
            if (hidden(key)) _hiddenAt = now;
        }
        return now - _hiddenAt < Hold;
    }

    /// <summary>No tried point of a picture is seen, and a body and no roof covers at least one of them: under a roof alone the ring, which roofs cover too, gains nothing.</summary>
    /// <param name="opaque">The picture has a pixel there.</param>
    /// <param name="covered">A body drawn over it has one there.</param>
    /// <param name="roofed">A drawn roof has one there.</param>
    public static bool Hidden(PadScreenBox box, Func<int, int, bool> opaque, Func<int, int, bool> covered, Func<int, int, bool> roofed)
    {
        ArgumentNullException.ThrowIfNull(opaque); ArgumentNullException.ThrowIfNull(covered); ArgumentNullException.ThrowIfNull(roofed);
        if (box.IsEmpty) return false;
        var any = false;
        foreach (var most in (ReadOnlySpan<int>)[PadPictureNet.Coarse, PadPictureNet.Close])
        {
            var net = new PadPictureNet(box, most);
            for (var row = 0; row < net.Rows; row++)
                for (var column = 0; column < net.Columns; column++)
                {
                    var (x, y) = net.At(column, row);
                    if (!opaque(x, y)) continue;
                    var roof = roofed(x, y);
                    if (!roof && !covered(x, y)) return false;
                    any |= !roof;
                }
        }
        return any;
    }
}
