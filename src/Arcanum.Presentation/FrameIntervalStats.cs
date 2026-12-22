namespace Arcanum.Presentation;

/// <summary>ARC-RENDER-3413: frame-interval statistics for the pacing probe. Collects intervals in
/// milliseconds (invalid values are dropped and counted) and reports percentiles plus how the
/// intervals fall on the display's vblank grid, which separates a limiter that lands between vblanks
/// (intervals of 1, 2, 3 vblanks mixed) from a measuring-clock jitter (intervals off the grid).</summary>
public sealed class FrameIntervalStats
{
    private readonly List<double> _ms = new();
    public int Dropped { get; private set; }
    public int Count => _ms.Count;

    public void Add(double intervalMs)
    {
        if (double.IsFinite(intervalMs) && intervalMs > 0 && intervalMs < 10_000) _ms.Add(intervalMs); else Dropped++;
    }

    public void Clear() { _ms.Clear(); Dropped = 0; }

    /// <summary>Nearest-rank percentile (0..1) of the collected intervals; NaN when there are none.</summary>
    public double Percentile(double p)
    {
        if (_ms.Count == 0 || !double.IsFinite(p)) return double.NaN;
        var sorted = _ms.OrderBy(v => v).ToArray();
        var rank = (int)Math.Ceiling(Math.Clamp(p, 0, 1) * sorted.Length);
        return sorted[Math.Clamp(rank - 1, 0, sorted.Length - 1)];
    }

    public double Max => _ms.Count == 0 ? double.NaN : _ms.Max();

    /// <summary>Counts of intervals by whole vblanks (rounded) on a display of <paramref name="displayHz"/>:
    /// key 3 at 180 Hz is an interval of about 16.7 ms, key 0 one shorter than half a vblank. Empty when the rate is unusable.</summary>
    public SortedDictionary<int, int> VblankHistogram(double displayHz)
    {
        var h = new SortedDictionary<int, int>();
        if (!double.IsFinite(displayHz) || displayHz < 1) return h;
        var vblankMs = 1000.0 / displayHz;
        foreach (var v in _ms) { var k = (int)Math.Round(v / vblankMs); h[k] = h.GetValueOrDefault(k) + 1; }
        return h;
    }

    /// <summary>Largest distance (ms) of an interval from the nearest vblank multiple: near 0 when the
    /// intervals sit on the grid, up to half a vblank when they do not.</summary>
    public double MaxGridError(double displayHz)
    {
        if (_ms.Count == 0 || !double.IsFinite(displayHz) || displayHz < 1) return double.NaN;
        var vblankMs = 1000.0 / displayHz;
        return _ms.Max(v => Math.Abs(v - Math.Round(v / vblankMs) * vblankMs));
    }

    public string Format(double displayHz)
    {
        var hist = string.Join(",", VblankHistogram(displayHz).Select(kv => $"{kv.Key}v:{kv.Value}"));
        return FormattableString.Invariant($"n={Count} drop={Dropped} p50={Percentile(.5):F2} p95={Percentile(.95):F2} p99={Percentile(.99):F2} max={Max:F2} gridErr={MaxGridError(displayHz):F2} vblanks[{hist}]");
    }
}
