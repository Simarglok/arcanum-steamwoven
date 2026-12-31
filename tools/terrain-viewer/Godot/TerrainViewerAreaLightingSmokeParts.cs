using Arcanum.Data.Area;
using Arcanum.Data.Lighting;
using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaLighting.cs; the game names none of them.
public partial class ViewerToolsApp
{
    // Native smoke: ordinary source-pixel gates run unlit; this phase then checks lit pixels
    // against source * ambient / 255 at several whole hours, through the same compositor path.
    private async Task RunAreaLightingSmokeAsync(AreaLoadResult area)
    {
        if (_areaAmbient is not { } driver || area.Lighting is not { } lighting) throw new InvalidOperationException("AREA_LIGHTING_REQUIRED");
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_LIGHTING_CAPTURE");
        // Spread terrain candidates across the whole chart (fixed stride): edge cells can be
        // uniformly black, where no tint is observable.
        var lit = area.Plan.Commands.Where(command => command.Identity is null && lighting.Channels[command.Visual] != AreaAmbientChannel.Unlit).ToArray();
        var terrain = lit.Where((_, index) => index % Math.Max(1, lit.Length / 64) == 0).Take(64).ToArray();
        var bodies = area.Plan.Commands.Where(command => command.Identity is not null && !command.Blended
            && lighting.Channels[command.Visual] != AreaAmbientChannel.Unlit)
            .OrderByDescending(command => (long)command.Destination.Width * command.Destination.Height).Take(64).ToArray();
        driver.Enabled = true;
        var hours = new List<int>(); var tinted = new int[2]; var neutral = new List<string>();
        // A channel this close to white changes source pixels by at most 15/255, often within the
        // observation tolerance; such an hour is recorded as near-neutral for that group if no
        // tinted pixel is found, instead of passing vacuously. Darker hours must be observed.
        static bool NearNeutral(AmbientColor color) => color.R >= 240 && color.G >= 240 && color.B >= 240;
        // ARC-RENDER-029: the samples hold the camera, as the blend samples do (ARC-RENDER-023).
        await WithAreaSmokeCameraHeld(async () =>
        {
            foreach (var advance in new[] { 0, 6, 9, 6 })
            {
                if (advance > 0) driver.AdvanceHours(advance, ActiveAreaSector());
                var selection = driver.Selection;
                if (selection.Hour != driver.Clock.Hour || selection.Pair != lighting.Source.Schemes[selection.SchemeId].At(driver.Clock.Hour))
                    throw new InvalidOperationException("AREA_LIGHTING_HOURLY_SELECTION");
                PushAreaAmbient();
                foreach (var (group, groupIndex) in new[] { terrain, bodies }.Select((group, index) => (group, index)))
                {
                    var found = false; var rejections = new List<Dictionary<string, int>>();
                    foreach (var command in group)
                    {
                        _camera!.ResetWorld(new GamepadLab.Core.Vec2(command.Destination.X + command.Destination.Width / 2d,
                            command.Destination.Y + command.Destination.Height / 2d), WorldViewport, 1);
                        var view = _camera.State;
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        if (_camera.State != view) throw new InvalidOperationException($"AREA_LIGHTING_CAMERA_MOVED {view} {_camera.State}");
                        var channel = lighting.Channels[command.Visual];
                        var ambient = channel == AreaAmbientChannel.Indoor ? selection.Pair.Indoor : selection.Pair.Outdoor;
                        if (!TryAreaPixel(command, AreaFramesOf(area), _canvas!.AreaVisibleCommands, image, GetViewport(), _hud!.Rect,
                            _readyActor is { } actor ? new Rect2(actor.Destination.X - 5, actor.Destination.Y - 5, actor.Destination.Width + 10, actor.Destination.Height + 10) : null,
                            1, out _, out var diagnostics, ambient, covers: _canvas.AreaVisibleCovers, shadows: _canvas.AreaVisibleShadows)) { rejections.Add(diagnostics.Rejections); continue; }
                        found = true; break;
                    }
                    if (found) { tinted[groupIndex]++; continue; }
                    var channels = group.Select(command => lighting.Channels[command.Visual]).Distinct()
                        .Select(channel => channel == AreaAmbientChannel.Indoor ? selection.Pair.Indoor : selection.Pair.Outdoor);
                    if (!channels.All(NearNeutral)) GD.Print("ARC-RENDER-010 lighting-rejections " + System.Text.Json.JsonSerializer.Serialize(rejections
                        .SelectMany(row => row).GroupBy(pair => pair.Key).ToDictionary(group => group.Key, group => group.Sum(pair => pair.Value))));
                    if (!channels.All(NearNeutral)) throw new InvalidOperationException($"AREA_LIGHTING_PIXEL_NOT_OBSERVED_{(groupIndex == 0 ? "TERRAIN" : "BODY")}_HOUR{driver.Clock.Hour:00}");
                    neutral.Add($"{(groupIndex == 0 ? "terrain" : "body")}@{driver.Clock.Hour:00}");
                }
                hours.Add(driver.Clock.Hour);
                if (!string.IsNullOrWhiteSpace(capture))
                {
                    _camera!.ResetWorld(WorldAnchor, WorldViewport, _worldPreferredZoom); RefreshAreaStatus();
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                    using var shot = GetViewport().GetTexture().GetImage();
                    if (shot.SavePng(System.IO.Path.Combine(capture, $"area-lighting-hour{driver.Clock.Hour:00}.png")) != Error.Ok)
                        throw new InvalidOperationException("AREA_LIGHTING_CAPTURE_FAILED");
                }
            }
            return hours.Count;
        });
        if (tinted[0] == 0 || tinted[1] == 0) throw new InvalidOperationException("AREA_LIGHTING_TINT_NEVER_OBSERVED");
        GD.Print($"ARC-RENDER-010 native-smoke lighting PASS hours={string.Join(',', hours)} tinted terrain={tinted[0]} body={tinted[1]} neutral=[{string.Join(',', neutral)}] " + AreaAmbientReceipt());
    }

    // ARC-WORLD-010 native smoke: the production tick at literal host times (no live flow in automation).
    // Time flows to the next hour boundary at 8x and the scheme follows; the palette and a dialog do not pause it (MIG12 S7);
    // the palette's +1 hour is an explicit wait on top of the flow; a capture carries
    // the time and applied scheme and a restore of it (a separate owner, the live session untouched) agrees.
    private void RunAreaClockSmoke()
    {
        if (_areaAmbient is not { } driver || _areaSession is not { } session || _conversationPanel is null) throw new InvalidOperationException("AREA_CLOCK_REQUIRED");
        if (WorldModal) ToggleWorldSettings();
        // After the quick-load phase the session is a restored one: the driver must be bound to it.
        if (!ReferenceEquals(driver.Clock.OwnerIdentity, session.QueryClockSnapshot().OwnerIdentity)) throw new InvalidOperationException("AREA_CLOCK_DRIVER_NOT_REBOUND");
        var host = 10_000_000L;
        TickAreaClock(host);
        var start = driver.Clock;
        if (start.PauseDisposition.Paused) throw new InvalidOperationException("AREA_CLOCK_PAUSED_AT_START");
        var remaining = AreaAmbientDriver.HourMilliseconds - start.MillisecondOfDay % AreaAmbientDriver.HourMilliseconds;
        var frames = 0;
        while (driver.Clock.Hour == start.Hour)
        {
            if (++frames > 2_000) throw new InvalidOperationException("AREA_CLOCK_DID_NOT_FLOW");
            TickAreaClock(host += 250);
        }
        var flowed = driver.Clock;
        if (frames != (remaining + 1_999) / 2_000 || flowed.GameTimestampMs != start.GameTimestampMs + frames * 2_000L
            || driver.Selection.Hour != flowed.Hour || session.QueryLighting() != new SessionLightingState(driver.Selection.SchemeId, flowed.Hour))
            throw new InvalidOperationException($"AREA_CLOCK_HOUR_FLOW frames={frames} remaining={remaining}");

        // ARC-DEV-126 (MIG12 S7, GQ3 A): the palette and a dialog are not pause raisers; game time flows behind them at the same 8x, and the palette's
        // +1 hour is an explicit wait on top of it. Only the Esc menu pauses (the frame clock smoke opens the menu on the map stage).
        const long behind = 400 * 2_000L;
        ToggleWorldSettings();
        if (!PaletteOpen) throw new InvalidOperationException("AREA_CLOCK_PALETTE_NOT_OPEN");
        for (var i = 0; i < 400; i++) TickAreaClock(host += 250);
        var palette = driver.Clock;
        if (driver.MenuPaused || palette.PauseDisposition.Paused || palette.GameTimestampMs != flowed.GameTimestampMs + behind) throw new InvalidOperationException("AREA_CLOCK_PALETTE_PAUSED");
        PaletteGameHour();
        var waited = driver.Clock;
        if (waited.GameTimestampMs != palette.GameTimestampMs + AreaAmbientDriver.HourMilliseconds || driver.MenuPaused
            || session.QueryLighting() != new SessionLightingState(driver.Selection.SchemeId, waited.Hour)) throw new InvalidOperationException("AREA_CLOCK_WAIT");
        ToggleWorldSettings();
        TickAreaClock(host += 100);
        var resumed = driver.Clock;
        if (driver.MenuPaused || resumed.GameTimestampMs != waited.GameTimestampMs + 800) throw new InvalidOperationException("AREA_CLOCK_PALETTE_FLOW");

        if (!ShowConversationPanel("ARC-WORLD-010 smoke", null, "[clock pause check]")) throw new InvalidOperationException("AREA_CLOCK_DIALOG_NOT_OPENED");
        for (var i = 0; i < 400; i++) TickAreaClock(host += 250);
        var dialog = driver.Clock;
        if (!ConversationOpen || driver.MenuPaused || dialog.GameTimestampMs != resumed.GameTimestampMs + behind) throw new InvalidOperationException("AREA_CLOCK_DIALOG_PAUSED");
        EndConversation();
        TickAreaClock(host += 100);
        var after = driver.Clock;
        if (driver.MenuPaused || after.GameTimestampMs != dialog.GameTimestampMs + 800) throw new InvalidOperationException("AREA_CLOCK_DIALOG_FLOW");

        var snapshot = session.Capture();
        var text = GameSessionSnapshotCodec.Encode(snapshot);
        var decoded = GameSessionSnapshotCodec.TryDecode(text);
        if (decoded.Snapshot is not { } saved || saved.Clock.GameTimestampMs != after.GameTimestampMs || saved.Lighting != session.QueryLighting())
            throw new InvalidOperationException("AREA_CLOCK_SNAPSHOT " + decoded.Failure);
        var restored = GameSessionOwner.Restore(saved, new(saved.Identity, after.ProfileBinding, new(Guid.NewGuid())));
        using (var owner = restored.Owner ?? throw new InvalidOperationException("AREA_CLOCK_RESTORE_" + restored.Failure))
            if (owner.QueryClockSnapshot().GameTimestampMs != after.GameTimestampMs || owner.QueryLighting() != saved.Lighting)
                throw new InvalidOperationException("AREA_CLOCK_RESTORE_STATE");
        GD.Print("ARC-WORLD-010 native-smoke clock PASS " + System.Text.Json.JsonSerializer.Serialize(new {
            Start = start.GameTimestampMs, FlowFrames = frames, Flowed = flowed.GameTimestampMs, FlowedHour = flowed.Hour,
            PaletteWait = waited.GameTimestampMs, Resumed = resumed.GameTimestampMs, DialogFlowed = dialog.GameTimestampMs,
            After = after.GameTimestampMs, saved.Lighting, SnapshotSchema = saved.SchemaVersion, SnapshotChars = text.Length }));
    }
}
