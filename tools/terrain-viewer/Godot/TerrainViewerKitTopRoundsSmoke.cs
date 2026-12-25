using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-UI-5869: the variant "toprounds" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS), with ARC_STEAMWOVEN_BIGBUTTONS=1, ARC_AREA_BAR_CAPTURE and the kit of ARC_STEAMWOVEN_KIT: the top strip's two round buttons
    /// (Fate Points and Sleep, art 137) in their rings, idle, hovered and held, at each size of ARC_STEAMWOVEN_SIZES, in the looks "kit" (the run's own kit, no synthetic part in it) and "original" (HD off); the idle picture also as the whole frame.
    /// The look capture of the variant "kit" (ARC_STEAMWOVEN_KIT_LOOK) lays the HD pack's button into the kit's ring, because the synthetic kit has no plate for it: it does not show these buttons as the game does.
    /// </summary>
    private async Task CaptureTopRoundsAsync(AreaGameBarPanel panel, Window window, Func<int, Task> frames, Action<bool, string> require)
    {
        require(BigButtonsOn && SteamwovenKitStore.Root is not null, "the variant toprounds needs ARC_STEAMWOVEN_BIGBUTTONS=1, ARC_AREA_BAR_CAPTURE and a kit");
        var hudWasShown = _hud?.Visible ?? false;
        if (_hud is not null) _hud.Visible = false;
        try
        {
            foreach (var size in SteamwovenSizes())
            {
                window.ContentScaleSize = size;
                await FitWindowToRenderTargetAsync(panel, window, size, frames, require);
                for (long until = 0; (Vector2I)window.GetVisibleRect().Size != size && SmokeWaiting(ref until);) await frames(1);
                panel.Relayout();
                await frames(3);
                var tag = $"kit-{size.X}x{size.Y}";
                foreach (var button in new[] { AreaBarButton.FatePoints, AreaBarButton.Sleep })
                {
                    var spec = AreaGameBarLayout.Spec(button);
                    using var pointer = new BarSmokePointer(this, panel, button);
                    var held = false;
                    var units = new Rect2(0, 0, (float)SteamwovenKitComposer.TopRingButtonUnits, (float)SteamwovenKitComposer.TopRingButtonUnits);
                    var target = new BigButtonTarget("top", button.ToString(), spec.Art, units, point => panel._buttons[button].GetGlobalTransform() * point,
                        at => { if (units.HasPoint(at)) pointer.Hover(); else pointer.Leave(); },
                        (_, on) => { if (on) pointer.Press(); else { pointer.Leave(); pointer.ReleaseOutside(); } held = on; }, () => { })
                    {
                        Looks = ["kit", "original"],
                        Posed = look =>
                        {
                            require(panel.FrameForSelfTest(button) == (held ? 1 : 0), $"[{tag}] {button} {look} shows its {(held ? "pressed" : "idle")} frame, got {panel.FrameForSelfTest(button)}");
                            require(panel._buttons[button].HasMeta(AreaGameBarPanel.KitMeta) == (look == "kit"), $"[{tag}] {button} {look} is {(look == "kit" ? "the kit's" : "the original's")}");
                            return Task.CompletedTask;
                        },
                    };
                    await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, whole: true);
                }
            }
        }
        finally { if (_hud is not null) _hud.Visible = hudWasShown; }
    }
}
