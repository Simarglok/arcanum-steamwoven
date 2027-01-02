using Arcanum.Input;
using Arcanum.Presentation.Pad;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // The play screen is drawn with the kit in the theme of wood, whatever HD and the rules are: its plates, signs, bars, prompts and the strip of the experience are parts.
    private void PadKitDrawn(string look, Action<bool, string> require)
    {
        var (hud, above) = (_pad.Hud.Canvas!, _pad.Canvas!);
        require(hud.Parts is { Kit: { } kit } parts && ReferenceEquals(parts, above.Parts) && kit.Theme == PadKitFiles.Theme, $"{look}: one kit for both canvases, in the theme in use");
        var drawn = hud.Marks.Concat(above.Marks).ToArray();
        string[] names = [.. drawn.Where(mark => mark.Kind == PadMarkKind.Part).Select(mark => mark.Text).Distinct()];
        require(new[] { "plate", "sign", "trough", "fill", "fill.off", "long.off", "line.off" }.All(names.Contains), $"{look}: the play screen has the parts of the kit: {string.Join(", ", names)}");
        require(drawn.Where(mark => mark.Kind == PadMarkKind.Sign).All(mark => mark.Bare), $"{look}: every sign lies on its part");
        require(!drawn.Any(mark => mark.Kind == PadMarkKind.Frame || mark.Kind == PadMarkKind.Fill && mark.Colour != PadPicture.Well with { A = mark.Colour.A }), $"{look}: nothing is plain but the ground under a number");
    }

    // The signs of each family on the slots, the prompts and the tabs, and what a frame of the play screen and of the bag takes to draw: for the pictures of the kit, with and without it (ARC_PAD_KIT, ARC_PAD_THEME).
    private async Task PadKitPicturesAsync(string size, Action<bool, string> require, Func<int, Task> frames, Func<Task> hold, Func<Task> release, Func<JoyButton, Task> press, Func<string, Task> picture)
    {
        var settings = _gameSettings;
        foreach (var family in new[] { PromptStyle.Xbox, PromptStyle.PlayStation, PromptStyle.SteamDeck, PromptStyle.Nintendo })
        {
            _gameSettings = settings with { Prompts = family }; ConfigureControllers(); await frames(4);
            await hold(); await picture($"{size}-{family}-slots"); await release(); await frames(4);
            await PadGoToAsync(PadTab.Logbook, require, press); await picture($"{size}-{family}-tabs");
            await press(JoyButton.B); await frames(4);
            await PadSignsAsync($"{size}-{family}-signs", frames, picture);
        }
        _gameSettings = settings; ConfigureControllers(); await frames(30);
        await PadFrameCostAsync(size + " play", frames);
        await PadGoToAsync(PadTab.Inventory, require, press); await frames(30);
        await picture(size + "-bag");
        await PadFrameCostAsync(size + " inventory", frames);
        await press(JoyButton.B); await frames(4);
    }

    // All signs of the family side by side, usual and off, with their plates on a canvas of their own.
    private async Task PadSignsAsync(string name, Func<int, Task> frames, Func<string, Task> picture)
    {
        ControllerButtons[] buttons = [ControllerButtons.A, ControllerButtons.B, ControllerButtons.X, ControllerButtons.Y, ControllerButtons.LB, ControllerButtons.RB, ControllerButtons.None, ControllerButtons.None, ControllerButtons.L3, ControllerButtons.R3,
            ControllerButtons.View, ControllerButtons.Menu, ControllerButtons.DpadUp, ControllerButtons.DpadDown, ControllerButtons.DpadLeft, ControllerButtons.DpadRight];
        var signs = new PadCanvas("PadSigns", 30) { Parts = _pad.Canvas!.Parts };
        ((IViewerPadPort)this).AddLayer(signs);
        signs.ShowHud(_ => [.. buttons.SelectMany((button, at) => new[] { false, true }.Select(grey => new PadElement($"sign {at} {grey}", PadElementKind.Label, new(160 + at * 100, grey ? 160 : 100, 96, 52), " ", 22)
            { Button = button, Trigger = button != ControllerButtons.None ? PromptTrigger.None : at == 6 ? PromptTrigger.Left : PromptTrigger.Right, Grey = grey }))], _pad.Controllers.PadFamily, PadLook.Usual);
        signs.Stand(1); await picture(name);
        signs.QueueFree(); await frames(2);
    }

    private async Task PadFrameCostAsync(string what, Func<int, Task> frames)
    {
        var view = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        var (processor, graphics) = (new List<double>(), new List<double>());
        await frames(10);
        for (var i = 0; i < 300; i++)
        {
            await frames(1);
            processor.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(view)); graphics.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(view));
        }
        RenderingServer.ViewportSetMeasureRenderTime(view, false);
        // Every mark is laid out anew and compared in each frame, also when nothing changed.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 500; i++) _ = PadPicture.Draw(_pad.Layers, _pad.Controllers.PadFamily, default, _pad.Canvas!.Measure, _pad.Canvas!.Parts?.Kit);
        var marks = clock.Elapsed.TotalMilliseconds / 500;
        static double Middle(List<double> of) { of.Sort(); return of[of.Count / 2]; }
        GD.Print($"ARC-GPAD-7027 frame {what}: kit {_pad.Canvas!.Parts?.Kit?.Theme ?? "none"}, render {Middle(processor):F3} ms, graphics {Middle(graphics):F3} ms, marks {marks:F3} ms, draw calls {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)}");
    }
}
