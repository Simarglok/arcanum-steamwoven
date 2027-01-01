using Arcanum.Presentation;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The view stands on this place, as one centring leaves it, and follows nobody (ledger CF5). Leaves the camera as it found it.</summary>
    private void RequireViewOn(Vec2 place, string when)
    {
        var camera = _camera!;
        var (at, follow) = (camera.State, camera.FollowState);
        camera.ResetWorld(place, WorldViewport, at.Zoom);
        if (camera.State != at || follow.TrackingActor) throw new InvalidOperationException($"ARC-UI-6946 view {when}: it stands on {at}, centred it is {camera.State}, follow {follow}");
    }

    /// <summary>A talk has just opened with this speaker: the view is on the lower one of the two.</summary>
    private void RequireTalkView(AreaSpeaker speaker, string when)
    {
        var grid = (AreaGridSession)_worldActor.Session!;
        var (hero, npc) = (grid.Chart.ToWorld(grid.State.CommittedCell), SpeakerCell(speaker));
        RequireViewOn(AreaCellPicking.Center(npc.X + npc.Y > hero.X + hero.Y ? grid.Chart.ToChart(new(npc.X, npc.Y)) : grid.State.CommittedCell), when);
        GD.Print($"ARC-UI-6946 native-smoke talk view {when} script={speaker.ScriptId} hero={hero.X},{hero.Y} speaker={npc.X},{npc.Y}");
    }

    /// <summary>The player has scrolled the view away from the hero, as far as the map lets it.</summary>
    private void ScrollViewAway()
    {
        var camera = _camera!;
        var hero = camera.State;
        foreach (var (x, y) in new[] { (900, 500), (-900, -500), (900, -500), (-900, 500) })
        {
            camera.ResetWorld(WorldAnchor + new Vec2(x, y), WorldViewport, hero.Zoom);
            if (Math.Abs(camera.State.X - hero.X) > 200 || Math.Abs(camera.State.Y - hero.Y) > 200) return;
        }
        throw new InvalidOperationException("ARC-UI-6946: the map has no room to scroll the view away from the hero");
    }

    /// <summary>With ARC_AREA_TALK_VIEW_CAPTURE set to a folder: the open talk as it is (after.png), and with the view put back to where it was scrolled before the talk (before.png).</summary>
    private async Task CaptureTalkViewAsync(CameraState scrolled)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_TALK_VIEW_CAPTURE") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        var talk = _camera!.State; var hud = _hud!.Visible; _hud.Visible = false;
        foreach (var (name, view) in new[] { ("after", talk), ("before", scrolled), ("", talk) })
        {
            _camera.ResetWorld(new(view.X, view.Y), WorldViewport, view.Zoom); PublishWorldSelection();
            if (name.Length == 0) { _hud.Visible = hud; return; }
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            image.SavePng(System.IO.Path.Combine(folder, name + ".png"));
        }
    }
}
