using GamepadLab.Core;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The view a load, a landing or a window's opening just centred on the hero: it stays there while the hero walks by a mouse or
    /// keyboard order, and the left stick still makes it follow (ledger CF2, CF5). Moves only the camera and leaves it as it found it.</summary>
    internal void RequireViewRests(string after)
    {
        void Require(bool value, string why) { if (!value) throw new InvalidOperationException($"ARC-INPUT-6383 view after {after}: {why}"); }
        var camera = _camera!;
        var at = camera.State; var anchor = WorldAnchor; var walked = anchor + new Vec2(240, 0);
        camera.UpdateWorld(walked, default, false, false, WorldViewport);
        Require(camera.State == at && !camera.FollowState.TrackingActor, $"a walk without the stick moved it: {at} -> {camera.State} {camera.FollowState}");
        camera.UpdateWorld(walked, default, true, false, WorldViewport);
        Require(camera.FollowState.TrackingActor, "a walk with the stick is not followed");
        camera.EndStickFollow();
        Require(!camera.FollowState.TrackingActor, "the follow outlives a mouse press");
        camera.ResetWorld(anchor, WorldViewport, at.Zoom);
        Require(camera.State == at, $"it was not centred on the hero: {at}, centred {camera.State}");
        Godot.GD.Print("ARC-INPUT-6383 view rests after " + after);
    }
}
