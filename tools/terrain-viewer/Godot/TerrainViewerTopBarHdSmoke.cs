using Arcanum.Data.Hd;
using Arcanum.TerrainViewer.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-UI-116: opt-in extension of the native bar smoke. The pack and captures stay local.
    // The existing smoke supplies isolated settings; no game settings are saved here.
    private async Task VerifyTopBarHdAsync(AreaGameBarPanel panel, Func<int, Task> frames)
    {
        static void Require(bool ok, string why)
        {
            // ARC-DEV-3093: print the check's own sentence (the frontier fault withholds a message that is not a closed code), as the bar smoke's Require does.
            if (!ok) { GD.Print("ARC-UI-116 top bar HD smoke FAIL " + why); throw new InvalidOperationException("ARC-UI-116 top bar HD smoke: " + why); }
        }
        var pack = InterfaceHd.Pack;
        Require(InterfaceHd.Enabled && pack is not null, "HD interface enabled with a pack");
        var numbers = new[] { 185, 169, 187, 193, 186 };
        var count = 0;
        foreach (var number in numbers)
        {
            Require(_gameBarContent!.Art.TryGetValue(number, out var art) && art.Status == AreaInterfaceArtStatus.Ready,
                $"art {number} is loaded");
            Require(art!.Frames.Count == (number == 185 ? 1 : 3), $"art {number} has its expected states");
            foreach (var frame in art.Frames)
            {
                Require(frame.Hd is not null, $"art {number} has a runtime key");
                var resolved = pack!.ResolveSprite(frame.Hd!, frame.Rgba);
                Require(resolved.Status == HdFrameStatus.Hd && resolved.Width == frame.Width * pack.Scale
                    && resolved.Height == frame.Height * pack.Scale, $"art {number} frame {count} resolves at pack scale");
                count++;
            }
        }
        Require(count == 13, "13 bounded frames resolved");
        var strip = panel.StripRectForSelfTest(AreaBarStrip.Top);
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_BAR_CAPTURE");
        var geometry = new List<object>();
        foreach (var spec in AreaGameBarLayout.Buttons.Where(s => numbers.Contains(s.Art)))
        {
            // ARC-DEV-3691: the held frame outlives frames, so it is driven by the button's own signals (see BarSmokePointer).
            using var pointer = new BarSmokePointer(this, panel, spec.Button);
            pointer.Park();
            await Observe("idle", 0);
            pointer.Hover();
            await Observe("hover", 2);
            pointer.Press();
            pointer.ProbeOutsideEvents();
            await Observe("down", 1);
            // Release outside the button: exercise its held frame without opening a window.
            pointer.Leave();
            pointer.ReleaseOutside();
            Require(_gameBar.Held is null, $"release outside clears the held button: {pointer.State()}");

            async Task Observe(string state, int expected)
            {
                await frames(2);
                Require(panel.FrameForSelfTest(spec.Button) == expected, $"{spec.Button} {state} uses frame {expected}: {pointer.State()}");
                var control = pointer.Control;
                Require(control.Texture is HdInterfaceTexture hd && hd.IsHd, $"{spec.Button} {state} draws HD: {pointer.State()}");
                Require(panel.GetNode<TextureRect>("TopStrip/Art").Texture is HdInterfaceTexture top && top.IsHd,
                    "the strip draws HD");
                var rect = control.GetGlobalRect();
                geometry.Add(new { art = spec.Art, state, frame = expected, x = rect.Position.X, y = rect.Position.Y,
                    width = rect.Size.X, height = rect.Size.Y, factor = panel.Factor });
                if (string.IsNullOrEmpty(capture)) return;
                var path = System.IO.Path.GetFullPath(capture);
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                using var image = GetViewport().GetTexture().GetImage();
                using var crop = image.GetRegion(new Rect2I((int)strip.Position.X, (int)strip.Position.Y,
                    (int)strip.Size.X, (int)strip.Size.Y));
                Require(crop.SavePng(path + $"-{spec.Art}-{state}.png") == Error.Ok, "top strip readback saved");
            }
        }
        if (!string.IsNullOrEmpty(capture))
            System.IO.File.WriteAllText(capture + "-geometry.json", System.Text.Json.JsonSerializer.Serialize(geometry));
        GD.Print($"ARC-UI-116 native top bar HD PASS frames={count} states={geometry.Count} factor={panel.Factor}");
    }
}
