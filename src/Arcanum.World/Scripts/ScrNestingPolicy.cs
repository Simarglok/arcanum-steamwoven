using Arcanum.Scripting.Scr;

namespace Arcanum.World;

/// <summary>What <see cref="ScrNestingPolicy"/> says about a trigger fired while other triggered scripts may be running.</summary>
public enum ScrNestingVerdict
{
    /// <summary>The script runs, nested if another one is running.</summary>
    Run,
    /// <summary>A taking-damage script (23) is running: the original's one flag (0x5FC26C) skips the script of any damage until it returns, and the damage goes on.</summary>
    DamageGuard,
    /// <summary>The same object's destroy (2) or unlock (3) script is running: it is not run again (a project limit; the original runs it again).</summary>
    SameObject,
    /// <summary><see cref="ScrNestingPolicy.MaxDepth"/> triggered scripts are running (a project limit; the original is bounded only by its stack).</summary>
    DepthBound,
}

/// <summary>
/// ARC-SCRIPT-3529 (ledger NSC1-NSC9): the one nesting policy for scripts that a running script's effects fire (taking damage, dying, destroy, danger and the other object
/// points a host runs from inside an apply). The original runs each at once, inside the action that raised it (0x441980 has no guard and no depth count, and the executor
/// 0x4449B0 shares no run state with the outer run); its only re-entry test among the triggers is the taking-damage flag. The project adds a same-object rule for the destroy
/// and unlock points and one depth bound over every triggered script, which end chains the original would only end with its stack. One instance per script host; not thread
/// safe (hosts run on the frame thread).
/// </summary>
public sealed class ScrNestingPolicy
{
    /// <summary>How many triggered scripts may run inside one another (the dispatcher's own call bound, <see cref="ScrRunOptions.MaxCallDepth"/>'s default).</summary>
    public const int MaxDepth = 16;

    private readonly List<(int Point, string Object)> _running = [];

    /// <summary>The triggered scripts running now.</summary>
    public int Depth => _running.Count;

    /// <summary>Whether a script of <paramref name="point"/> is running, on <paramref name="obj"/> or, with none named, on any object.</summary>
    public bool IsRunning(int point, string? obj = null)
    {
        foreach (var run in _running)
            if (run.Point == point && (obj is null || string.Equals(run.Object, obj, StringComparison.Ordinal))) return true;
        return false;
    }

    /// <summary>Whether the script of <paramref name="point"/> on <paramref name="obj"/> may start now.</summary>
    public ScrNestingVerdict Check(int point, string obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        if (point == ScrPoint.TakingDamage && IsRunning(point)) return ScrNestingVerdict.DamageGuard;
        if (point is ScrPoint.Destroy or ScrPoint.Unlock && IsRunning(point, obj)) return ScrNestingVerdict.SameObject;
        return _running.Count >= MaxDepth || !ScrStackBudget.HasRoom ? ScrNestingVerdict.DepthBound : ScrNestingVerdict.Run;
    }

    /// <summary>Starts the script when <see cref="Check"/> allows it; disposing the answer ends it. A refused answer holds nothing.</summary>
    public Lease Enter(int point, string obj)
    {
        var verdict = Check(point, obj);
        if (verdict != ScrNestingVerdict.Run) return new(null, verdict, 0);
        _running.Add((point, obj));
        return new(this, verdict, _running.Count);
    }

    /// <summary>The answer of <see cref="Enter"/>.</summary>
    public readonly struct Lease : IDisposable
    {
        private readonly ScrNestingPolicy? _owner;
        private readonly int _depth;

        internal Lease(ScrNestingPolicy? owner, ScrNestingVerdict verdict, int depth) => (_owner, Verdict, _depth) = (owner, verdict, depth);

        public ScrNestingVerdict Verdict { get; }

        /// <summary>Ends this script and any entered inside it that was not ended.</summary>
        public void Dispose()
        {
            if (_owner is { } owner && owner._running.Count >= _depth) owner._running.RemoveRange(_depth - 1, owner._running.Count - _depth + 1);
        }
    }
}
