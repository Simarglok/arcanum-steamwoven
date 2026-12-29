using Arcanum.Presentation.Hud;
using Arcanum.Presentation.Steamwoven;
using Arcanum.Session.Settings;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;
using GamepadLab.Core;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// The variant "screen" of the Steamwoven bar smoke with ARC_HD_SCREEN_BUBBLES=1: a talk whose speaker stands right of, left of, above and below the hero and at the view's edges, with a long line, the bars shown and hidden,
    /// and the same lines over the heads without a talk, in the three looks at each size of ARC_STEAMWOVEN_SIZES. Each bubble's slot, its place on the original's screen and what it covers of the reply rows is printed. (ARC-UI-6562)
    /// </summary>
    private async Task CaptureBubbleSlotsAsync(AreaGameBarPanel panel, Func<int, Task> frames, Action<bool, string> require)
    {
        const string Long = "I have walked these hills for many a year, traveller, and never have I seen a flying ship fall burning from the sky. Tell me what you saw, and spare me no part of it.";
        var template = _companionTemplates.First(t => t.Home.RuntimeMap == CurrentAreaMap && !SpeakerDead(t.Speaker));
        var speaker = AreaConversationState.EntityId(template.Speaker.Row);
        var home = template.HomeOrigin;
        var (focus, takes, clock) = (_worldFocusSimulationForSelfTest, _smokeTakesScriptedConversations, _floaterClockForSelfTest);
        try
        {
            _worldFocusSimulationForSelfTest = _smokeTakesScriptedConversations = true; _worldFocused = true;
            foreach (var size in SteamwovenSizes())
                foreach (var (look, screen, hd) in new[] { ("original", HdScreen.Full, false), ("full", HdScreen.Full, true), ("43", HdScreen.Original, true) })
                {
                    await HdScreenAsync(panel, frames, require, size, screen, hd);
                    // A step of (1, -1) is 80 px to the right on the screen, one of (1, 1) 40 px down.
                    foreach (var (side, x, y) in new[] { ("right", 1, -1), ("left", -1, 1), ("above", 1, 1), ("below", -1, -1) })
                    {
                        AreaSmokePlace(_mapTransfers!.Map, Beside(x, y));
                        await frames(4);
                        Look(0, 0);
                        await frames(2);
                        BeginConversation(template.Speaker);
                        AreaSmokeFramesUntilConversation();
                        Look(0, 0);
                        require(ConversationOpen, "a talk opened: " + _conversationNotice);
                        await Line("talk-" + side, shot: true);
                        if (side == "right")
                        {
                            await Line("talk-short", "Good day.", shot: false);
                            foreach (var (edge, ex, ey) in new[] { ("w", -1, 0), ("e", 1, 0), ("n", 0, -1), ("s", 0, 1) }) await AtEdge(edge, ex, ey);
                            // The camera follows with a free zone, so the speaker often stands in the view's middle column itself.
                            foreach (var (column, down) in new[] { ("mid", 0), ("up", -60), ("down", 45) })
                            {
                                Look(0, 0, speaker, down);
                                await Line("talk-column-" + column, shot: true);
                            }
                            Look(0, 0);
                        }
                        await HdScreenBarsAsync(frames);
                        await Line("talk-" + side + "-hidden", shot: side == "right");
                        await HdScreenBarsAsync(frames);
                        CloseWindowMode(InterfaceMode.Dialog);
                        await frames(3);
                        Look(0, 0);
                        await Line("head-" + side, shot: side is "right" or "above");
                        if (side != "right") continue;
                        Look(0, 0, speaker);
                        await Line("head-column", shot: true);
                    }
                    // The nearest cell on that side the hero can stand on (a neighbour cell reaches it with the range 1 when the cell itself is taken).
                    CellCoord Beside(int x, int y)
                    {
                        var map = _mapTransfers!.Map;
                        var probe = new AreaGridSession(map.Steps, SimulationTime.At(0), chart: map.Chart, start: map.Chart.Spawn);
                        for (var step = 1; step <= 4; step++)
                            foreach (var range in new[] { 0, 1 })
                            {
                                var world = map.Chart.ToWorld(new CellCoord(home.X + x * step, home.Y + y * step));
                                if (ApproachCell(probe, world.X, world.Y, range) is { } at && Math.Sign(at.X - home.X) == x && Math.Sign(at.Y - home.Y) == y) return at;
                            }
                        throw new InvalidOperationException($"no place for the hero beside {home} on the side ({x}, {y})");
                    }
                    async Task AtEdge(string edge, int ex, int ey)
                    {
                        Look(ex, ey);
                        await Line("talk-edge-" + edge, shot: edge is "w" or "s");
                        Look(0, 0);
                    }
                    // The hero stands in the middle of the view, or near an edge of it as at the map's end or after a scroll.
                    void Look(int ex, int ey, string owner = HeroFloater, int down = 0)
                    {
                        var view = GetViewport().GetVisibleRect().Size;
                        var (camera, zoom) = (_camera!, _camera!.Camera.Zoom.X);
                        var middle = new Vec2(camera.State.X, camera.State.Y);
                        var off = (TextAnchor(owner)!.Value - _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)middle.X, (float)middle.Y)) / zoom - new Vector2(ex * view.X * .4f, ey * view.Y * .22f + down * AreaGameBarPanel.ScreenScale(view)) / zoom;
                        camera.RestoreView(camera.KeepView(middle)!.Value with { Held = true, FromActor = new(off.X, off.Y) }, middle, view);
                    }
                    async Task Line(string place, string text = Long, bool shot = false)
                    {
                        var layer = FloaterLayer();
                        layer.Bubbles.Clear();
                        Bubble(speaker, text, persistent: true);
                        await frames(4);
                        var (origin, scale) = AreaOverWorldScreen.Frame(GetViewport().GetVisibleRect().Size);
                        var bubble = layer.LayOutBubbles().Single(b => b.Owner == speaker);
                        var rows = _conversationPanel is { IsOpen: true } dialog ? dialog.ButtonsForSelfTest().Select(row => row.GetGlobalRect()).ToArray() : [];
                        GD.Print($"ARC-UI-6562 bubble {size.X}x{size.Y} {look} {place}: slot={bubble.Slot} speaker={Units(TextAnchor(speaker)!.Value)} hero={Units(TextAnchor(HeroFloater)!.Value)} at={Units(bubble.Rect.Position)} size={(bubble.Rect.Size / scale).Round()} rows={rows.Length} covered={rows.Count(row => row.Intersects(bubble.Rect))}");
                        if (shot) { await WaitFramesResampledAsync(frames); await CaptureHudAsync($"bubble-{size.X}x{size.Y}-{look}-{place}", frames); }
                        layer.Bubbles.Clear(); layer.Redraw();

                        Vector2 Units(Vector2 at) => ((at - origin) / scale).Round();
                    }
                }
        }
        finally
        {
            if (ConversationOpen) CloseWindowMode(InterfaceMode.Dialog);
            (_worldFocusSimulationForSelfTest, _smokeTakesScriptedConversations, _floaterClockForSelfTest) = (focus, takes, clock);
            _floaters?.Bubbles.Clear(); _floaters?.Redraw();
        }
    }
}
