using Arcanum.Presentation;
using Arcanum.Presentation.Hud;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-UI-5206 (ICON2): the bottom bar's spell and skill icon buttons draw frame 1 of their art while a button is held over them (GB4, CHW27). With
    // ARC_AREA_HELD_ICON_CAPTURE=PREFIX the hotkey-bar smoke (cast stage) holds one button of each kind (the skill pane's, the spell pane's, the recent
    // action's), saves the bottom strip idle and held as PREFIX-NAME-idle.png and -down.png, and requires the held frame to be a different texture; under
    // ARC_HD_PACK it also requires both to be HD redraws (the pack's frame 1, or the kit's part once one exists), so a held button that fell back to Legacy
    // or to the raised frame fails. The press is released off the button, which cancels it.
    private async Task CaptureHeldIconAsync(string name, Control control, Func<Texture2D?> shown, Func<int, Task> frames)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_AREA_HELD_ICON_CAPTURE") is not { Length: > 0 } capture) return;
        var verifyHd = !string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("ARC_HD_PACK"));
        // The strip's place is read at each save: the HD look lays the bars out again.
        var strip = _gameBarPanel!.StripRectForSelfTest(AreaBarStrip.Bottom);
        async Task<Texture2D?> Save(string state)
        {
            await frames(3);
            strip = _gameBarPanel!.StripRectForSelfTest(AreaBarStrip.Bottom);
            var path = System.IO.Path.GetFullPath(capture) + $"-{name}-{state}.png";
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            using var image = GetViewport().GetTexture().GetImage();
            using var region = image?.GetRegion(new Rect2I((int)strip.Position.X, (int)strip.Position.Y, (int)strip.Size.X, (int)strip.Size.Y));
            if (region is null || region.SavePng(path) != Error.Ok) throw new InvalidOperationException("ARC-UI-5206 capture not saved: " + path);
            return shown();
        }
        void Fail(string why) { GD.Print("ARC-UI-5206 held-icon smoke FAIL " + name + ": " + why); throw new InvalidOperationException("ARC-UI-5206 held-icon smoke: " + name + ": " + why); }
        // The cast smoke runs the Original look; the HD look is turned on for this capture alone, as the bar and sheet smokes do, and put back after.
        var interfaceHd = _gameSettings.HdInterface;
        if (verifyHd)
        {
            if (_canvas?.HdSource?.Pack is null) Fail("HD verification needs ARC_HD_PACK");
            _gameSettings = _gameSettings with { HdInterface = true };
            SyncInterfaceHd();
        }
        Texture2D? idle, down;
        bool idleHd, downHd;
        try
        {
            idle = await Save("idle");
            idleHd = idle is HdInterfaceTexture { IsHd: true };
            // Press on the button, hold it over a frame, save; then move off it and release there (no action).
            // The button's own enter signal (as the game bar smoke does, ARC-DEV-3746: the engine's pointer is not the smoke's), then the press: Down is held
            // and hovered; the enter is raised again before the frame is read, since the engine can take a hover away.
            control.EmitSignal(Control.SignalName.MouseEntered);
            void Send(bool pressed, Vector2 local) => control.EmitSignal(Control.SignalName.GuiInput, new InputEventMouseButton
            {
                ButtonIndex = MouseButton.Left, Pressed = pressed, Position = local, ButtonMask = pressed ? MouseButtonMask.Left : 0,
            });
            Send(true, control.Size / 2);
            control.EmitSignal(Control.SignalName.MouseEntered);
            var immediate = shown();
            down = await Save("down");
            GD.Print($"ARC-UI-5206 held {name}: immediate==idle {ReferenceEquals(immediate, idle)} after-frames==idle {ReferenceEquals(down, idle)}");
            if (ReferenceEquals(down, idle) && !ReferenceEquals(immediate, idle)) down = immediate;
            downHd = down is HdInterfaceTexture { IsHd: true };
            // Released outside the button (the view takes it as no click) and the pointer has left it.
            control.EmitSignal(Control.SignalName.MouseExited);
            Send(false, new Vector2(control.Size.X + 2, control.Size.Y / 2));
            await frames(2);
        }
        finally
        {
            if (verifyHd) { _gameSettings = _gameSettings with { HdInterface = interfaceHd }; SyncInterfaceHd(); await frames(2); }
        }
        if (idle is null || down is null) Fail("the button's texture was not read");
        if (ReferenceEquals(idle, down)) Fail("held shows the idle frame (frame 1 was not drawn)");
        if (verifyHd && !(idleHd && downHd)) Fail($"held or idle is not an HD frame: idle={idle?.GetType().Name} hd={idleHd} down={down?.GetType().Name} hd={downHd}");
        GD.Print($"ARC-UI-5206 held-icon {name} PASS idle={idle!.GetType().Name} down={down!.GetType().Name} idleHd={idleHd} downHd={downHd} rect-in-strip={control.GetGlobalRect().Position - strip.Position} size={control.Size}");
    }
}
