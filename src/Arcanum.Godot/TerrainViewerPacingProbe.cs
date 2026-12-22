using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-RENDER-3413: measurement of the frame intervals under the pacing cap. Off unless
    // ARCANUM_PACING_PROBE is set to a comma list of: "vsync-off" (vsync disabled), "cap0" (no engine cap),
    // "cap60" (a fixed engine cap of 60, no correction), "record" (only record). Every ProbeSeconds a summary
    // line "ARC-RENDER-3413 probe ..." is printed with the intervals of two clocks (the frame-start ticks and the
    // engine's own delta), the cap in force and the vsync mode. Compare modes run after run: the same intervals with
    // vsync off point away from vsync; a delta that disagrees with the ticks points at the measuring clock. The
    // bins are rounded callback-to-callback intervals, not presentation times: they bound, not prove, a cause.
    private const double ProbeSeconds = 5;
    private string[] _probeModes = Array.Empty<string>(); private bool _probeRead;
    private readonly FrameIntervalStats _probeTicks = new(), _probeDelta = new();
    private double _probeLastTicks = double.NaN, _probeWindowStart;

    /// <summary>Whether the probe overrides the engine cap (the pacing policy then leaves it alone).</summary>
    private bool ProbeOwnsCap { get { ProbeRead(); return _probeModes.Contains("cap0") || ProbeFixedCap > 0; } }

    /// <summary>The fixed cap of a "cap60" or "cap=N" mode, else 0.</summary>
    private int ProbeFixedCap
    {
        get
        {
            ProbeRead();
            foreach (var m in _probeModes)
            {
                if (m == "cap60") return 60;
                if (m.StartsWith("cap=", StringComparison.Ordinal) && int.TryParse(m.AsSpan(4), out var n) && n > 0) return n;
            }
            return 0;
        }
    }

    private void ProbeRead()
    {
        if (_probeRead) return;
        _probeRead = true;
        var v = System.Environment.GetEnvironmentVariable("ARCANUM_PACING_PROBE");
        _probeModes = string.IsNullOrWhiteSpace(v) ? Array.Empty<string>() : v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (_probeModes.Contains("vsync-off")) DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
    }

    /// <summary>Called once per frame before <see cref="PaceFrames"/>.</summary>
    private void ProbeFrame(double delta)
    {
        ProbeRead();
        if (_probeModes.Length == 0) return;
        var now = PacingNow();
        // Both clocks start with the second frame, so their windows hold the same frames.
        if (!double.IsNaN(_probeLastTicks)) { _probeTicks.Add((now - _probeLastTicks) * 1000); _probeDelta.Add(delta * 1000); }
        _probeLastTicks = now;
        if (_probeWindowStart == 0) _probeWindowStart = now;
        if (now - _probeWindowStart < ProbeSeconds) return;
        var hz = DisplayServer.ScreenGetRefreshRate(DisplayServer.WindowGetCurrentScreen());
        GD.Print($"ARC-RENDER-3413 probe modes={string.Join('+', _probeModes)} vsync={DisplayServer.WindowGetVsyncMode()} hz={hz:F1} maxFps={Engine.MaxFps} fps={Engine.GetFramesPerSecond():F1} ticks[{_probeTicks.Format(hz)}] delta[{_probeDelta.Format(hz)}]");
        _probeTicks.Clear(); _probeDelta.Clear(); _probeWindowStart = now;
    }
}
