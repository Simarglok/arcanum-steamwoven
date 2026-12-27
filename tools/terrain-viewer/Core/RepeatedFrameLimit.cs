namespace Arcanum.TerrainViewer.Core;

/// <summary>
/// A frame time against a limit that one slow frame of a busy machine does not fail. The limit guards a drawing that takes too long
/// every time it is drawn; a process the machine did not run for a second takes one long frame and then an ordinary one. So a frame over the
/// limit is measured once more, and only a second frame over it is a failure. A first frame within the limit is not repeated (ARC-DEV-6300).
/// </summary>
public static class RepeatedFrameLimit
{
    /// <summary>The time measured first and, when that was over the limit, the time measured again.</summary>
    public sealed record Result(double FirstMs, double? AgainMs, double LimitMs)
    {
        /// <summary>Whether the last measurement is within the limit (a time that is not a number is not).</summary>
        public bool Within => (AgainMs ?? FirstMs) < LimitMs;

        /// <summary>Every time measured and the limit, for the log.</summary>
        public string Times => FormattableString.Invariant($"first={FirstMs:0.0} ms")
            + (AgainMs is { } again ? FormattableString.Invariant($" again={again:0.0} ms") : "") + FormattableString.Invariant($" limit={LimitMs:0} ms");
    }

    /// <summary>Measures with <paramref name="first"/>, and with <paramref name="again"/> only when that time is not below the limit. The second
    /// measurement must do the work of the first anew: a steady frame after it would hide a drawing that is slow when it is built.</summary>
    public static async Task<Result> MeasureAsync(Func<Task<double>> first, Func<Task<double>> again, double limitMs)
    {
        ArgumentNullException.ThrowIfNull(first); ArgumentNullException.ThrowIfNull(again);
        var time = await first();
        return new(time, time < limitMs ? null : await again(), limitMs);
    }
}
