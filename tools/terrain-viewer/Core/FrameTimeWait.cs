namespace Arcanum.TerrainViewer.Core;

/// <summary>
/// The bound of a smoke's wait for a timer that the game moves by its frames' time (ARC-DEV-6666). The engine shortens the time of a frame that
/// took too long (8 physics steps, 133 ms, by default), so on a busy machine such a timer falls behind the wall clock, and a wait of a few
/// seconds on the wall clock fails although the timer runs as it should. The limit is therefore the frame time that passed: slow or few frames do not use it up, and a
/// timer that stopped while the frames go on still does. The wall clock only ends a wait whose frames bring almost no time.
/// </summary>
public sealed class FrameTimeWait
{
    /// <summary>The wall time after which any wait gives up. It is not a limit on the timer: at the frames of 1.5 s seen on a loaded Mac the longest timer waited for (5 s) takes about 56 s.</summary>
    public const double GiveUpMs = 120_000;

    private readonly double _limitMs;

    public FrameTimeWait(double limitMs)
    {
        if (!double.IsFinite(limitMs) || limitMs <= 0) throw new ArgumentOutOfRangeException(nameof(limitMs));
        _limitMs = limitMs;
    }

    public int Frames { get; private set; }
    /// <summary>The frame time that passed: the sum of what the frames gave the game.</summary>
    public double FrameMs { get; private set; }

    /// <summary>One frame passed and gave the game <paramref name="milliseconds"/>.</summary>
    public void Frame(double milliseconds)
    {
        if (!double.IsFinite(milliseconds) || milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
        Frames++; FrameMs += milliseconds;
    }

    /// <summary>Whether the wait may go on after <paramref name="wallMs"/> of wall time.</summary>
    public bool MayGoOn(double wallMs) => FrameMs < _limitMs && wallMs < GiveUpMs;

    /// <summary>What passed so far, for the log and a failure's message.</summary>
    public string Passed(double wallMs) => FormattableString.Invariant($"{Frames} frames, {FrameMs:0} ms of frame time, {wallMs:0} ms on the wall clock");
}
