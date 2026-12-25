using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    /// <summary>
    /// ARC-UI-5869: the variant "toprounds" of the Steamwoven bar smoke (ARC_STEAMWOVEN_VARIANTS), with ARC_STEAMWOVEN_BIGBUTTONS=1, ARC_AREA_BAR_CAPTURE and the kit of ARC_STEAMWOVEN_KIT: the bars' round buttons
    /// (the top strip's Fate Points and Sleep, art 137, and the bottom strip's four) in their rings, idle, hovered and held, at each size of ARC_STEAMWOVEN_SIZES, in the looks "kit" (the run's own kit, no synthetic part in it) and "original" (HD off); the idle picture also as the whole frame.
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
                foreach (var button in RingedBarButtons)
                {
                    var spec = AreaGameBarLayout.Spec(button);
                    using var pointer = new BarSmokePointer(this, panel, button);
                    var (held, over) = (false, false);
                    var side = (float)(spec.Art == 137 ? SteamwovenKitComposer.TopRingButtonUnits : SteamwovenKitComposer.RingButtonUnits);
                    var units = new Rect2(0, 0, side, side);
                    // A press is let go off the button, which acts on nothing; a toggle (Skills, Spells) takes the press at once and is pressed back.
                    void LetGo()
                    {
                        pointer.Leave(); pointer.ReleaseOutside();
                        if (spec.Kind == AreaBarButtonKind.Toggle && _gameBar.IsOn(button)) { pointer.Hover(); pointer.Press(); pointer.ReleaseInside(); pointer.Leave(); }
                    }
                    var target = new BigButtonTarget(spec.Strip == AreaBarStrip.Top ? "top" : "bottom", button.ToString(), spec.Art, units, point => panel._buttons[button].GetGlobalTransform() * point,
                        at => { over = units.HasPoint(at); if (over) pointer.Hover(); else pointer.Leave(); },
                        (_, on) => { if (on) pointer.Press(); else LetGo(); held = on; }, () => { })
                    {
                        Looks = ["kit", "original"],
                        Posed = look =>
                        {
                            // Art 137 has two frames, so its hover look is the idle one; arts 470 to 473 have three.
                            var frame = held ? 1 : over && spec.Art != 137 ? 2 : 0;
                            require(panel.FrameForSelfTest(button) == frame, $"[{tag}] {button} {look} shows its frame {frame}, got {panel.FrameForSelfTest(button)}");
                            require(panel._buttons[button].HasMeta(AreaGameBarPanel.KitMeta) == (look == "kit"), $"[{tag}] {button} {look} is {(look == "kit" ? "the kit's" : "the original's")}");
                            return Task.CompletedTask;
                        },
                    };
                    await CaptureBigButtonStatesAsync(tag, size, panel, target, frames, require, whole: spec.Art == 137);
                }
            }
        }
        finally { if (_hud is not null) _hud.Visible = hudWasShown; }
    }
}
