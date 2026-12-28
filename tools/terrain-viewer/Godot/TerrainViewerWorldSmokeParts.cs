using Arcanum.Input;
using Arcanum.Input.Godot;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

using Input = global::Godot.Input;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerWorld.cs; the game names none of them.
public partial class ViewerToolsApp
{
    // ARC-WORLD-025: a smoke stage drives the actor on test time, which can run ahead of the wall clock. The time it
    // restores must not be older than the actor's session or the stage's last observation, or the next observation (a
    // quarantine on a pad change, the next frame) is refused as late or non-monotonic (GRID_OBSERVATION_LATE_OR_INVALID,
    // GRID_OBSERVATION_NONMONOTONIC): the clock then stays at the later of the two, possibly for the rest of the smoke.
    // Call it after the stage's last observation (its pad release), never before.
    private void RestoreWorldTestTime(SimulationTime? saved)
    {
        var floor = _worldTestTime;
        if (_worldActor.Session?.State.Time is { } session && (floor is null || floor.Value.Value < session.Value)) floor = session;
        var restored = saved ?? SimulationTime.At(Time.GetTicksUsec(), 1_000_000);
        _worldTestTime = floor is { } latest && restored.Value < latest.Value ? latest : saved;
    }

    // ARC-DEV-2005: a lifted literal frame is told in the log (the first few), so a run that went on past a stalled clock shows it.
    private int _frameLifts;

    private SimulationTime LiftedFrameTime(SimulationTime literal)
    {
        var lifted = SelfTestFrameClock.Frame(literal, _worldGridInput.Newest, _worldActor.Session?.State.Time);
        if (lifted != literal && ++_frameLifts <= 5) GD.Print($"ARC-DEV-2005 frame-lifted literal={ClockSeconds(literal)} to={ClockSeconds(lifted)} (lift {_frameLifts})");
        return lifted;
    }

    internal void WorldFrameForSelfTest(RawInputFrame keyboard, IReadOnlyList<RawInputFrame> controllers, double delta, bool complete = true, SimulationTime? observationTime = null)
    {
        if (!SelfTestBootstrap && !_nativeSmoke) throw new InvalidOperationException("Simulation requires an explicit test launch.");
        // The script clock is independent of camera delta, including zero,
        // invalid and huge zoom deltas. Exact motion tests supply literal times.
        // ARC-DEV-1251: never earlier than what the queue has observed (a quarantine at the wall clock before the first frame).
        // ARC-DEV-2005: a literal time is lifted to what the queue or the session has seen when it lags a little (SelfTestFrameClock.Frame).
        _worldTestTime = observationTime is { } literal ? LiftedFrameTime(literal)
            : SelfTestFrameClock.Next(_worldTestTime ?? _worldActor.Session?.State.Time ?? WorldTime, _worldGridInput.Newest);
        WorldObservation(() => ApplyWorldObservedFrame(delta, complete, keyboard, controllers, "SIMULATION complete-level frame (not physical evidence)"));
        // ARC-DEV-1748: every smoke frame (AreaSmokeFrame, the cast/talk smokes' own frames, the AI stages') ends here, and the frame's view touch may have asked the chart over the loaded sectors for more;
        // the next frame's AI step plans a route into such a sector only once the background read is done, which wall time (machine load) would otherwise decide. Nothing to wait for without a chart.
        if (!SettleSectorChartForSmoke())
        {
            GD.Print("ARC-DEV-1748 smoke frame FAIL: the sector chart's background read did not finish: " + SectorChartState());
            throw new InvalidOperationException("SMOKE_SECTOR_CHART_NOT_SETTLED");
        }
    }

    internal DiagnosticActorState WorldStateForSelfTest => _worldActor.State;

    internal SimulationTime WorldTimeForSelfTest => _worldTestTime ?? WorldTime;

    internal void WorldSettleForSelfTest(params RawInputFrame[] controllers)
    {
        // Bounded independent receipt observations, not camera-delta integration.
        // Live D=1/2 means eight 1/10-second receipts suffice for a fresh neutral
        // to seal, return/finish and close its settlement frontier.
        for (var i = 0; i < 8; i++) WorldFrameForSelfTest(new(-1, default), controllers, .1);
        if (_worldActor.Session?.State.Phase != MovementPhase.Settled)
            throw new InvalidOperationException("GRID_TEST_SETTLEMENT_REQUIRED");
    }

    internal void WorldZoomForSelfTest(double zoom)
    {
        if (!SelfTestBootstrap && !_nativeSmoke) throw new InvalidOperationException("Explicit test launch required.");
        SetPreferredWorldZoom(zoom);
    }

    internal void WorldFitFollowForSelfTest()
    {
        if (!SelfTestBootstrap && !_nativeSmoke) throw new InvalidOperationException("Explicit test launch required.");
        _camera!.Fit(WorldViewport);
        _camera.ResetWorld(WorldAnchor, WorldViewport, _camera.State.Zoom);
    }

    internal void WorldCentreForSelfTest()
    {
        if (!SelfTestBootstrap && !_nativeSmoke) throw new InvalidOperationException("Explicit test launch required.");
        _camera!.ResetWorld(WorldAnchor, WorldViewport, _camera.State.Zoom);
    }

    internal CameraFollowState WorldFollowForSelfTest => _camera!.FollowState;

    internal void WorldFocusForSelfTest(bool focused)
    {
        if (!SelfTestBootstrap && !_nativeSmoke) throw new InvalidOperationException("Simulation requires an explicit test launch.");
        _worldFocused = focused; QuarantineWorld();
    }
}
