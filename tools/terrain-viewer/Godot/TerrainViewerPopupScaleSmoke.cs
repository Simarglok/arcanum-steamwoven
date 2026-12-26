using Arcanum.Presentation;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>The fate and sleep windows open together under the top strip, the pointer over a row of each: their place, size and scale in the original's units (printed), wholly on the screen and, in the
    /// Steamwoven layout, at the strips' scale. The whole screen is saved as <c>popups-TAG</c> with ARC_AREA_BAR_CAPTURE. The sleep window is a view of the check's own, bound as the game binds it: the
    /// smoke's hero may have no place to sleep (ARC-UI-6067).</summary>
    private async Task CheckPopupScaleAsync(string tag, SteamwovenHudPlan? plan, Func<int, Task> frames, Action<bool, string> require)
    {
        if (AnyWindowOpen) { CloseOtherInterfaceWindows(); await frames(2); }
        for (long until = 0; !(FateArtReadyForSelfTest && SleepArtReadyForSelfTest) && SmokeWaiting(ref until);) await frames(1);
        require(FateArtReadyForSelfTest && SleepArtReadyForSelfTest, $"[{tag}] the windows' art is read");
        var layer = new CanvasLayer { Name = "PopupScaleSmoke", Layer = AreaSleepPanel.WindowLayer };
        AddChild(layer);
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        if (!FateOpen) ToggleFate("smoke");
        try
        {
            var sleep = new AreaSleepView();
            layer.AddChild(sleep);
            var art = _sleepArtTask!.Result;
            sleep.SetArt(AreaSleepLayout.ArtNumbers.Where(number => number != AreaSleepLayout.FontArt).ToDictionary(number => number,
                number => art.Art[number].Frames.Select(frame => (Texture2D)InterfaceHd.Texture(frame, premultipliedAlpha: true)).ToArray()), new AreaArtFontFace(art.Art[AreaSleepLayout.FontArt].Frames));
            sleep.Open([.. Enumerable.Range(0, AreaRestRules.ButtonCount(false)).Select(i => SleepTexts().Label(i, false))]);
            await frames(3);
            var fate = FateViewForSelfTest!;
            require(FateOpen, $"[{tag}] the Fate window opened: {_gameBarNotice}");
            sleep.HoverForSelfTest(2);
            var (x, y) = AreaFateLayout.ButtonAt(2);
            fate._GuiInput(new InputEventMouseMotion { Position = new Vector2(x + 9, y + 6) });
            await frames(2);
            await WaitFramesResampledAsync(frames);
            await CaptureHudAsync("popups-" + tag, frames);
            var size = GetViewport().GetVisibleRect().Size;
            var whole = AreaGameBarPanel.ScreenFactor(size);
            var (origin, strips) = plan is null ? (new Vector2(AreaGameBarPanel.ScreenLeft(size, whole), 0), whole) : (new Vector2(plan.StripLeft, plan.TopStripY), (float)plan.StripScale);
            foreach (var (name, view, left, top) in new (string, Control, int, int)[] { ("fate", fate, AreaFateLayout.ScreenX, AreaFateLayout.ScreenY), ("sleep", sleep, AreaSleepLayout.ScreenX, AreaSleepLayout.ScreenY) })
            {
                var rect = new Rect2((view.Position - origin) / strips, view.Size * view.Scale / strips);
                GD.Print(FormattableString.Invariant($"ARC-UI-6067 {tag} {name} strips={strips:0.####} scale={view.Scale.X:0.####} units={rect.Position.X:0.##},{rect.Position.Y:0.##} {rect.Size.X:0.##}x{rect.Size.Y:0.##} pixels={view.Position.X:0.##},{view.Position.Y:0.##} {view.Size.X * view.Scale.X:0.##}x{view.Size.Y * view.Scale.Y:0.##}"));
                require(Math.Abs(view.Scale.X - strips) < 1e-4f && view.Position == (origin + new Vector2(left, top) * strips).Round(), $"[{tag}] the {name} window hangs at ({left}, {top}) of the strips' screen on a whole pixel at their scale {strips} (got {rect.Position} at {view.Scale.X})");
                var end = view.Position + view.Size * view.Scale;
                require(view.Position.X >= 0 && view.Position.Y >= 0 && end.X <= size.X + .01f && end.Y <= size.Y + .01f, $"[{tag}] the {name} window lies on the screen {size} (got {view.Position} to {end})");
            }

            // The same rows held down: a fate point is granted for the toggle and used up again.
            var session = _areaSession!;
            require(session.GrantHeroFatePoint(session.Version).Disposition == GameSessionDisposition.Changed, $"[{tag}] a fate point was granted for the pressed row");
            fate._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = new Vector2(x + 9, y + 6) });
            var (rowX, rowY) = AreaSleepLayout.ButtonAt(2);
            sleep._GuiInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = new Vector2(rowX + 9, rowY + 6) });
            await frames(2);
            require(fate.FrameForSelfTest(2) == 1 && sleep.FrameForSelfTest(2) == 1, $"[{tag}] the pressed rows show the pressed frame (fate {fate.FrameForSelfTest(2)}, sleep {sleep.FrameForSelfTest(2)})");
            await CaptureHudAsync("popups-" + tag + "-pressed", frames);
            require(session.UseHeroFate(session.Version, FateKind.CriticalHit).Disposition == GameSessionDisposition.Changed, $"[{tag}] the armed fate was used up");
            await frames(2);
        }
        finally
        {
            layer.QueueFree();
            if (_hud is not null) _hud.Visible = hudWasShown;
            if (FateOpen) ToggleFate("smoke");
            await frames(2);
        }
    }
}
