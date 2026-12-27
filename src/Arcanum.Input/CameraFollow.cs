namespace GamepadLab.Core;

public enum CameraMode { Follow, Manual }

/// <summary>
/// Synthetic camera policy, independent of Godot. Input vectors have already passed
/// their per-domain circular deadzones; a zero vector is therefore the policy's
/// neutral sample and filters ordinary stick drift.
/// </summary>
public sealed record CameraFollowState(
    CameraMode Mode = CameraMode.Follow,
    bool RecenterArmed = false,
    bool TrackingActor = true);

public sealed record CameraBounds(Vec2 Minimum, Vec2 Maximum, Vec2 ViewportPixels, double Zoom)
{
    public Vec2 ClampCenter(Vec2 center)
    {
        var zoom = Math.Max(Zoom, .001);
        var halfViewport = new Vec2(ViewportPixels.X / zoom / 2d, ViewportPixels.Y / zoom / 2d);
        double ClampAxis(double value, double minimum, double maximum, double half)
        {
            // A world smaller than the viewport has exactly one legal center: its
            // midpoint. This avoids an inverted clamp range and deterministicly
            // exposes the whole synthetic map rather than choosing an arbitrary edge.
            if (maximum - minimum <= half * 2d) return (minimum + maximum) / 2d;
            return Math.Clamp(value, minimum + half, maximum - half);
        }
        return new(ClampAxis(center.X, Minimum.X, Maximum.X, halfViewport.X), ClampAxis(center.Y, Minimum.Y, Maximum.Y, halfViewport.Y));
    }
}

public sealed record CameraFollowStep(CameraFollowState State, Vec2 Center, string Note);

public sealed class CameraFollowEngine
{
    /// <summary>A reset (a map load, a landing, a window that centres the view) centres on the actor once. The view then stays: only a fresh
    /// actor movement sample (the stick) follows, a walk ordered with the mouse does not, as in the original (ledger CF2, CF5).</summary>
    public CameraFollowStep ResetCentered(Vec2 actorPosition, CameraBounds bounds) =>
        new(new CameraFollowState(TrackingActor: false), bounds.ClampCenter(actorPosition), "reset centers on the actor once; Follow awaits fresh actor movement");

    /// <summary>The player took another device than the pad in hand: a view the stick made follow stops following and stays where it is.</summary>
    public CameraFollowState PadLeft(CameraFollowState previous) => previous.TrackingActor ? SafetyReset(previous) : previous;

    /// <summary>
    /// A lifecycle quarantine clears stale right-stick/recenter edges without moving
    /// the image. Follow resumes only on a fresh actor movement sample, preventing a
    /// focus/modal/disconnect/reconnect transition from snapping a preserved view.
    /// </summary>
    public CameraFollowState SafetyReset(CameraFollowState previous) =>
        previous with { Mode = CameraMode.Follow, RecenterArmed = false, TrackingActor = false };

    public CameraFollowStep Update(CameraFollowState previous, Vec2 actorPosition, Vec2 currentCenter, Vec2 actorInput, Vec2 worldImagePan, CameraBounds bounds)
        => Update(previous, actorPosition, currentCenter, worldImagePan, bounds, actorInput.Length > 0, worldImagePan.Length > 0);

    /// <summary>Accepted activity is independent of delta, cancellation and clamped displacement.</summary>
    public CameraFollowStep Update(CameraFollowState previous, Vec2 actorPosition, Vec2 currentCenter, Vec2 worldImagePan,
        CameraBounds bounds, bool actorActive, bool manualActive)
    {
        // The reducer already divides image translation by zoom. WorldRoot's Canvas
        // transform scales that translation back to the same visual pan speed, so
        // its inverse center adjustment remains in unscaled world coordinates.
        var manualCenter = bounds.ClampCenter(currentCenter - worldImagePan);

        // Pan always wins a simultaneous edge. It never changes actor intent, and
        // neither an old neutral sample nor a held actor stick may immediately undo it.
        if (manualActive)
            return new(new CameraFollowState(CameraMode.Manual, false, false), manualCenter, "manual pan has priority");

        if (previous.Mode == CameraMode.Follow)
        {
            if (previous.TrackingActor || actorActive)
                return new(previous with { Mode = CameraMode.Follow, RecenterArmed = false, TrackingActor = true }, bounds.ClampCenter(actorPosition), "following actor");
            return new(previous with { RecenterArmed = false }, bounds.ClampCenter(currentCenter), "safety-reset Follow awaits fresh actor movement");
        }

        // In Manual, release alone changes nothing. Only a full neutral sample arms
        // resumption; a later actor-only neutral-to-active edge returns to Follow.
        if (!actorActive)
            return new(previous with { RecenterArmed = true, TrackingActor = false }, bounds.ClampCenter(currentCenter), "manual neutral sample armed recenter");
        if (previous.RecenterArmed)
            return new(new CameraFollowState(CameraMode.Follow, false, true), bounds.ClampCenter(actorPosition), "fresh actor-only input resumed Follow");
        return new(previous with { TrackingActor = false }, bounds.ClampCenter(currentCenter), "manual persists while actor is held");
    }
}
