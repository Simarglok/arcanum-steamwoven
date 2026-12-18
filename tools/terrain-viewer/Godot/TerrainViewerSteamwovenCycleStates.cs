using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-4801: with ARC_STEAMWOVEN_CYCLE_STATES=1 the steamwoven window pass also captures the follower's barter window with each cycle button (arts 757 and 758) idle, hovered and held, as
    // PREFIX-hud-steamwoven-TAG-cycle-SIDE-STATE.png, so the buttons' three looks can be set beside the original's. The window is shown as the follower's (art 825) and put back as it was.
    private static bool CycleStatesWanted => System.Environment.GetEnvironmentVariable("ARC_STEAMWOVEN_CYCLE_STATES") == "1";

    private async Task CaptureBarterCycleStatesAsync(string tag, Func<int, Task> frames, Action<bool, string> require)
    {
        if (!CycleStatesWanted || _barterPanel is not { } panel || panel.ArtForSelfTest() is not { Frame.Background: AreaBarterArtLayout.BarterArt } plain || panel.View is not { } shown) return;
        panel.Render(shown, null, (plain.Inventory, plain.Frame with { Background = AreaBarterArtLayout.FollowerArt }));
        await frames(4);
        var area = panel._area;
        AreaKitFixturesProbes.ResetForSelfTest();
        area.QueueRedraw();
        await frames(3);
        require(area.CycleShown, $"[{tag}] the follower's barter window shows its cycle buttons");
        foreach (var (side, corner) in new[] { ("left", AreaBarterArtLayout.CycleLeft), ("right", AreaBarterArtLayout.CycleRight) })
        {
            var inside = new Vector2(corner.X + 11.5f, corner.Y + 11.5f);
            area.MoveAt(new Vector2(-40, -40)); area.QueueRedraw(); await frames(3);
            await CaptureHudAsync($"steamwoven-{tag}-cycle-{side}-idle", frames);
            area.MoveAt(inside); area.QueueRedraw(); await frames(3);
            await CaptureHudAsync($"steamwoven-{tag}-cycle-{side}-hover", frames);
            area.PressAt(inside); await frames(3);
            await CaptureHudAsync($"steamwoven-{tag}-cycle-{side}-pressed", frames);
            area.ReleaseAt(new Vector2(-40, -40)); await frames(2);   // released off the button: nothing is cycled
        }
        area.MoveAt(new Vector2(-40, -40));
        panel.Render(shown, null, plain);
        await frames(4);
    }
}
