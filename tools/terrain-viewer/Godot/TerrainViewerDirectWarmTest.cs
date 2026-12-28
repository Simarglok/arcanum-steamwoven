using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    // ARC-RENDER-3095: copies made ahead (DirectFrameWarm). The first draw of a warmed frame takes the copy (no mip chain, no main-thread decode), byte for byte the one a draw would have asked for; a
    // scale change keeps the earlier copy on screen; the copies nobody drew stay within the budget and go with their target. Synthetic 8 x 4 frames, a 4x pack.
    private static async Task AssertDirectFrameWarmAsync(Node host)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-RENDER-3095 direct frame warm self-test: " + why); }
        const int W = 8, H = 4, Count = 6;
        var root = ViewerAutomatedStorage.TempFolder("arc-render-3095-selftest-");
        var item = new Node2D();
        host.AddChild(item);
        try
        {
            var identity = HdInterfaceKey.Identity("synthetic3095.art", new byte[160]);
            var legacy = Enumerable.Range(0, Count).Select(n => Enumerable.Range(0, W * H * 4).Select(i => i % 4 == 3 ? (byte)(i / 4 == n ? 0 : 255) : (byte)(i * 7 + n * 31)).ToArray()).ToArray();
            var redraw = legacy.Select(rgba => HdNearestPack.Replicate(rgba, W, H, 4, parentTint: (_, _) => 0xFF)).ToArray();
            var art = new HdInterfaceArt("synthetic3095.art", identity, [.. legacy.Select(rgba => new HdLegacyRaster(W, H, rgba))]);
            var written = HdInterfacePackWriter.Write(System.IO.Path.Combine(root, "pack"), "warm-selftest", 4,
                [.. redraw.Select((rgba, n) => new HdBuiltInterfaceFrame(art, n, W, H, rgba, new(1, 1, 0, 0, 1)))], DateTimeOffset.UnixEpoch);
            Require(written.Status == HdInterfaceWriteStatus.Written, "the synthetic pack is written: " + written.Status + " " + written.Detail);
            var pack = HdPack.Open(System.IO.Path.Combine(root, "pack")).Pack ?? throw new InvalidOperationException("ARC-RENDER-3095 self-test: the pack does not open");
            var frames = legacy.Select((rgba, n) => new AreaInterfaceFrame(W, H, rgba, Hd: HdInterfaceKey.Query(identity, n, W, H, rgba))).ToArray();
            InterfaceHd.Configure(pack, true);
            var device = 1.8f;
            HdInterfaceTexture Claimed(AreaInterfaceFrame frame) { var texture = (HdInterfaceTexture)InterfaceHd.Texture(frame); texture.ScaleSource = () => device; return texture; }
            void Draw(HdInterfaceTexture texture) => texture._DrawRect(item.GetCanvasItem(), new Rect2(0, 0, W, H), false, Colors.White, false);
            async Task Settle() { for (long until = 0; !DirectFrameWarm.Idle && ViewerToolsApp.SmokeWaiting(ref until);) { DirectFrameWarm.Pump(); await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame); } }
            byte[] Expected(int n, double scale) { var (w, h) = InterfaceResample.PixelSize(W, H, scale); return InterfaceResample.ResampleStraight(redraw[n], W * 4, H * 4, w, h); }

            // The counters see what the warm-up is for: a first draw with nothing ready decodes on the main thread and draws the chain.
            var (chains, decodes) = (InterfaceHd.DirectChainDraws, InterfaceHd.DirectMainDecodes);
            (long Chains, long Decodes) Since() => (InterfaceHd.DirectChainDraws - chains, InterfaceHd.DirectMainDecodes - decodes);
            using (InterfaceHd.HoldDirectWorkers()) Draw(Claimed(frames[5]));
            Require(Since() == (1, 1), $"a cold first draw is counted ({Since()})");
            for (long until = 0; InterfaceHd.DirectPending > 0 && ViewerToolsApp.SmokeWaiting(ref until);) await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);

            // AC1, AC5: warmed, then drawn for the first time.
            (chains, decodes) = (InterfaceHd.DirectChainDraws, InterfaceHd.DirectMainDecodes);
            DirectFrameWarm.Target(pack, InterfaceHd.DirectScale(device, 4));
            DirectFrameWarm.Add(frames.Take(3)); DirectFrameWarm.Add(frames.Take(3));
            using (InterfaceHd.HoldDirectWorkers())
            {
                DirectFrameWarm.Pump();
                Require(InterfaceHd.DirectPending == 3, "the small frames start as one batch, each once");
                DirectFrameWarm.Add([frames[3]]);
                DirectFrameWarm.Pump();
                Require(InterfaceHd.DirectPending == 3, "AC3: no batch starts while a copy is being made");
            }
            await Settle();
            var (width, height) = InterfaceResample.PixelSize(W, H, 1.8);
            Require(DirectFrameWarm.Idle && DirectFrameWarm.Warmed == 4 && DirectFrameWarm.AheadBytes == 4L * 4 * width * height, $"four copies wait for their draw ({DirectFrameWarm.Warmed}, {DirectFrameWarm.AheadBytes})");
            var textures = frames.Take(3).Select(Claimed).ToArray();
            foreach (var texture in textures) Draw(texture);
            Require(Since() == (0, 0), $"AC1: the first draws take the copies ({Since()})");
            for (var n = 0; n < 3; n++) Require(textures[n].IsAreaResampled && textures[n].AreaImageBytes() is { } bytes && bytes.AsSpan().SequenceEqual(Expected(n, 1.8)), $"AC5: copy {n} is the area resample");
            Require(DirectFrameWarm.AheadBytes == 4L * width * height, "a drawn copy no longer counts against the budget");

            // AC2: another scale. The windows' textures keep the earlier copy until the new one is there; the frame nobody drew loses its copy of the old scale.
            device = 2.4f;
            foreach (var texture in textures) Draw(texture);
            Require(Since() == (0, 0) && textures.All(texture => texture.IsHd), $"AC2: a scale change draws the earlier copies ({Since()})");
            DirectFrameWarm.Target(pack, InterfaceHd.DirectScale(device, 4));
            DirectFrameWarm.Add(frames.Take(4));
            await Settle();
            Require(InterfaceHd.DirectTotals.Frames == 1 + 3 * 2 + 1, $"the undrawn copy of the old scale is gone ({InterfaceHd.DirectTotals.Frames})");
            var late = Claimed(frames[3]);
            Draw(late);
            foreach (var texture in textures) Draw(texture);
            Require(Since() == (0, 0) && late.AreaScale == 2.4 && textures.All(texture => texture.AreaScale == 2.4), $"AC2: after the warm-up every frame draws the new scale's copy ({Since()})");

            // The same at a whole scale of the chain (2 and 1): the earlier copy meanwhile, then the level, no decode on the main thread, the bytes counted against the budget. (ARC-RENDER-5636)
            foreach (var whole in new[] { 2, 1 })
            {
                device = whole;
                using (InterfaceHd.HoldDirectWorkers())
                {
                    foreach (var texture in textures) Draw(texture);
                    Require(Since() == (0, 0) && textures.All(texture => texture.IsAreaResampled && texture.AreaScale != whole), $"scale {whole}: the earlier copies draw while the levels are made ({Since()})");
                }
                DirectFrameWarm.Target(pack, InterfaceHd.DirectScale(device, 4));
                DirectFrameWarm.Add(frames.Take(5));
                await Settle();
                Require(DirectFrameWarm.Warmed == 5 && DirectFrameWarm.AheadBytes == 2L * 4 * W * whole * H * whole, $"scale {whole}: two undrawn levels wait ({DirectFrameWarm.Warmed}, {DirectFrameWarm.AheadBytes})");
                foreach (var texture in textures.Append(late)) Draw(texture);
                var opened = Claimed(frames[4]);
                Draw(opened);
                Require(Since() == (0, 0) && textures.Append(late).Append(opened).All(texture => texture.AreaScale == whole) && DirectFrameWarm.AheadBytes == 0, $"scale {whole}: every draw takes its level ({Since()})");
            }

            // The bound holds for the levels too (frames of their own, which have no copy yet).
            DirectFrameWarm.BudgetForSelfTest(2L * 4 * W * 2 * H * 2);
            DirectFrameWarm.Target(pack, 2);
            DirectFrameWarm.Add([.. frames.Take(3).Select(frame => frame with { })]);
            await Settle();
            Require(DirectFrameWarm.Warmed == 2 && DirectFrameWarm.OverBudget == 1 && DirectFrameWarm.AheadBytes == 2L * 4 * W * 2 * H * 2, $"scale 2: the budget is kept ({DirectFrameWarm.Warmed}, {DirectFrameWarm.OverBudget}, {DirectFrameWarm.AheadBytes})");

            // AC4: the budget holds two copies of three; a frame left out is made at its draw as before.
            (width, height) = InterfaceResample.PixelSize(W, H, 1.333);
            DirectFrameWarm.BudgetForSelfTest(2L * 4 * width * height);
            DirectFrameWarm.Target(pack, 1.333);
            DirectFrameWarm.Add(frames.Take(3));
            await Settle();
            Require(DirectFrameWarm.Warmed == 2 && DirectFrameWarm.OverBudget == 1 && DirectFrameWarm.AheadBytes == 2L * 4 * width * height, $"AC4: the budget is kept ({DirectFrameWarm.Warmed}, {DirectFrameWarm.OverBudget})");
            Require(DirectFrameWarm.IsLeftOut(frames[2]), "the last one is left out");
            // The frames taken back give their room to the ones named first now.
            DirectFrameWarm.Remove([frames[1], frames[2]]);
            DirectFrameWarm.Add([frames[2], frames[1]]);
            await Settle();
            Require(DirectFrameWarm.IsLeftOut(frames[1]) && !DirectFrameWarm.IsLeftOut(frames[2]) && DirectFrameWarm.AheadBytes == 2L * 4 * width * height, "named again in another order, the first ones get the room");
            var held = InterfaceHd.DirectTotals.Frames;
            DirectFrameWarm.Target(pack, null);
            Require(DirectFrameWarm.AheadBytes == 0 && InterfaceHd.DirectTotals.Frames == held - 2, "no target: the copies nobody drew are dropped");
            DirectFrameWarm.Add(frames); DirectFrameWarm.Pump();
            Require(InterfaceHd.DirectPending == 0, "and nothing is made ahead");
        }
        finally
        {
            DirectFrameWarm.BudgetForSelfTest(null);
            DirectFrameWarm.Target(null, null);
            InterfaceHd.Configure(null, false);
            item.QueueFree();
            System.IO.Directory.Delete(root, recursive: true);
        }
        GD.Print("ARC-RENDER-3095 self-test direct frame warm PASS");
    }
}
