using Arcanum.Data.Hd;
using Arcanum.Presentation;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    // An item's picture draws the HD pack's one from the copy a worker makes for its size, each palette its own, on a premultiplied canvas too; the original's pixels until then, without a picture in
    // the pack, for a damaged file and with HD off; the copies are bounded and one a visible control draws stays. Synthetic 8 x 4 pictures, a 4x pack.
    private static async Task AssertItemPicturesAsync(Node host)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-UI-6180 item pictures self-test: " + why); }
        const int W = 8, H = 4;
        static AreaInterfaceFrame Frame(string file, int palette, byte red)
        {
            var rgba = new byte[W * H * 4];
            for (var i = 0; i < W * H; i++) (rgba[i * 4], rgba[i * 4 + 3]) = (red, i == 0 ? (byte)0 : (byte)255);
            return new(W, H, rgba, Hd: HdInterfaceKey.Query(HdInterfaceKey.Identity("art/item/" + file, new byte[160]), 0, W, H, rgba, palette));
        }
        AreaInterfaceFrame first = Frame("i_test.art", 0, 200), second = Frame("i_test.art", 1, 90), absent = Frame("i_test.art", 2, 30), damaged = Frame("i_test.art", 3, 60);
        HdBuiltItem Built(AreaInterfaceFrame frame, int palette, byte green)
        {
            var hd = HdNearestPack.Replicate(frame.Rgba, W, H, 4, parentTint: (_, _) => 0xFF);
            for (var i = 0; i < hd.Length; i += 4) if (hd[i + 3] > 0) hd[i + 1] = green;
            return new("art/item/i_test.art", new(HdInterfaceKey.Identity("art/item/i_test.art", new byte[160]), palette, W, H, frame.Rgba), hd, 0);
        }
        var root = ViewerAutomatedStorage.TempFolder("arc-ui-6180-selftest-");
        var control = new Control { Size = new(64, 64) };
        try
        {
            var directory = System.IO.Path.Combine(root, "pack");
            var written = HdInterfacePackWriter.Write(directory, "items-selftest", 4, [], DateTimeOffset.UnixEpoch, items: [Built(first, 0, 111), Built(second, 1, 222), Built(damaged, 3, 33)]);
            Require(written.Status == HdInterfaceWriteStatus.Written, "the synthetic pack is written: " + written.Detail);
            var pack = HdPack.Open(directory).Pack!;
            Require(pack.ItemPictureCount == 3, "the pack counts its item pictures");
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(directory, pack.Entries.Single(e => e.Key!.Value.Palette == 3).File), [1, 2, 3]);
            host.AddChild(control);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            // 1.8 device pixels to an original one, whatever the headless window's stretch is.
            control.Scale = new Vector2(1.8f, 1.8f) / control.GetViewport().GetStretchTransform().Scale;

            InterfaceHd.Configure(pack, false);
            var requests = InterfaceHd.DirectRequests;
            HdInterfaceTexture Of(AreaInterfaceFrame frame, bool premultiplied = false) => (HdInterfaceTexture)ItemPictures.Texture(frame, premultiplied);
            HdInterfaceTexture one = Of(first), two = Of(second), none = Of(absent), bad = Of(damaged), inked = Of(first, true);
            HdInterfaceTexture[] all = [one, two, none, bad, inked];
            void DrawAll(float ratio = 1) { foreach (var texture in all) ItemPictures.DrawnBy(control, texture, ratio); }
            async Task Made()
            {
                for (long until = 0; ViewerToolsApp.SmokeWaiting(ref until) && InterfaceHd.DirectPending > 0;) await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            async Task Settle()
            {
                DrawAll();
                await Made();
            }
            await Settle();
            Require(all.All(t => !t.IsHd) && InterfaceHd.DirectRequests == requests, "with HD off the original draws and the pack is asked nothing");

            InterfaceHd.Configure(pack, true);
            var decodes = InterfaceHd.DirectMainDecodes;
            await Settle();
            Require(one.IsHd && two.IsHd && inked.IsHd && one.IsAreaResampled && inked.IsAreaResampled, "with HD on the pack's pictures draw from the workers' copies: "
                + string.Join(", ", all.Select(t => $"hd={t.IsHd} copy={t.IsAreaResampled} scale={t.AreaScale} asked={t.ScaleSource?.Invoke()} pending={t.CopyPending}")));
            Require(!none.IsHd && !bad.IsHd, "no picture in the pack, and a damaged one, draw the original");
            Require(InterfaceHd.DirectMainDecodes == decodes, "nothing is decoded on the main thread");
            var (width, height) = InterfaceResample.PixelSize(W, H, one.AreaScale ?? 0);
            Require(one.AreaPixelSize == new Vector2I(width, height) && one.GetWidth() == W && one.GetHeight() == H, "the copy has the drawn size and the texture keeps the original's");
            static byte Green(HdInterfaceTexture texture) => texture.AreaImageBytes() is { } bytes ? bytes[^3] : (byte)0;
            Require(Green(one) == 111 && Green(two) == 222, "each palette of the file draws its own picture");
            Require(ReferenceEquals(Of(Frame("i_test.art", 0, 200)).FrameForBoard, one.FrameForBoard), "two readers of one file share the picture's copies");

            // Another size: the copy there is stands in, the original never shows again. The workers are held, so its own is not made before the check, and the texture always takes it after. (ARC-DEV-6567)
            var full = one.AreaScale;
            using (InterfaceHd.HoldItemWorkers())
            {
                ItemPictures.DrawnBy(control, one, 0.5f);
                Require(one.IsHd && !one.CopyPending && one.AreaScale == full, "a new size draws the copy at hand until its own is made");
            }
            await Made();
            ItemPictures.DrawnBy(control, one, 0.5f);
            Require(one.IsHd && one.AreaScale == InterfaceHd.DirectScaleFirst(one.ScaleSource!(), pack.Scale) && one.AreaScale != full, "and its own once that is made");
            await Settle();
            using (var cursor = ItemPictures.CursorImage(one)!) Require(cursor.GetWidth() == W && cursor.GetHeight() == H && cursor.GetPixel(W - 1, H - 1).G8 == 111, "the cursor takes the HD picture at the original's size");
            using (var cursor = ItemPictures.CursorImage(none)!) Require(cursor.GetPixel(W - 1, H - 1).R8 == 30, "and the original's where the pack has none");

            // A dragged edge of the window: more sizes than copies are kept, none finished. The copy there was stays, so a picture made anew meanwhile never shows the original; at rest only the new size's copy is kept. (ARC-UI-6513)
            var originals = ItemPictures.OriginalDraws;
            HdInterfaceTexture anew;
            using (InterfaceHd.HoldItemWorkers())
            {
                foreach (var ratio in new[] { 0.55f, 0.6f, 0.65f, 0.7f, 0.8f, 0.85f, 0.9f, 0.95f }) DrawAll(ratio);
                anew = Of(first);
                ItemPictures.DrawnBy(control, anew, 0.95f);
                Require(anew.IsHd && one.IsHd && two.IsHd && !anew.CopyPending && ItemPictures.OriginalDraws == originals, $"while many sizes wait for their copy the one at hand draws ({ItemPictures.OriginalDraws - originals} draws of the original)");
            }
            // The picture made anew comes to rest with the others: drawn last at 0.95 it would rightly keep the copy of that size too. (ARC-DEV-6567)
            ItemPictures.DrawnBy(control, anew);
            await Settle();
            var settled = InterfaceHd.DirectScaleFirst(one.ScaleSource!(), pack.Scale);
            Require(settled is not null && one.AreaScale == settled && anew.IsHd && anew.AreaScale == settled && ItemPictures.OriginalDraws == originals, "the copy for the size at rest replaces it");
            var before = InterfaceHd.CopyBytes(one.FrameForBoard!);
            ItemPictures.DropEarlierSizes(settled);
            var after = InterfaceHd.CopyBytes(one.FrameForBoard!);
            Require(after < before && after == 4L * one.AreaPixelSize.X * one.AreaPixelSize.Y && one.IsHd && InterfaceHd.ReadyCopy(one.FrameForBoard!, pack)?.Scale == settled,
                $"the copies of the sizes gone through are let go ({before} bytes, then {after})");

            // The bound: a picture on screen stays, one nobody shows goes and comes back when it is drawn.
            ItemPictures.BudgetForSelfTest(1);
            ItemPictures.DrawnBy(control, one, 0.75f);
            await Settle();
            Require(one.IsHd && two.IsHd, "a picture a visible control draws is kept over the bound");
            control.Visible = false;
            ItemPictures.DrawnBy(control, two, 0.7f);
            await Made();
            Require(one.AreaPixelSize == default && InterfaceHd.ReadyCopy(one.FrameForBoard!, pack) is null, "past the bound the copies of a hidden picture are let go");
            ItemPictures.BudgetForSelfTest(null);
            control.Visible = true;
            await Settle();
            Require(one.IsHd, "and made again for the next draw");

            // A texture nobody holds is collected, although its handler is connected (the windows make new ones all the time).
            static List<WeakReference> Dropped(Control control, AreaInterfaceFrame frame) => [.. Enumerable.Range(0, 20).Select(_ =>
            {
                var texture = ItemPictures.Texture(frame);
                ItemPictures.DrawnBy(control, texture);
                return new WeakReference(texture);
            })];
            var dropped = Dropped(control, first);
            for (long until = 0; dropped.Any(t => t.IsAlive) && ViewerToolsApp.SmokeWaiting(ref until);)
            {
                GC.Collect(); GC.WaitForPendingFinalizers();
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            Require(dropped.Count(t => t.IsAlive) <= 1, $"textures nobody holds are collected ({dropped.Count(t => t.IsAlive)} of {dropped.Count} stay)");
            DrawAll();
            InterfaceHd.Configure(pack, false);
            DrawAll();
            Require(all.All(t => !t.IsHd), "HD off draws the originals again");
        }
        finally
        {
            ItemPictures.BudgetForSelfTest(null);
            InterfaceHd.Configure(null, false);
            control.QueueFree();
            System.IO.Directory.Delete(root, recursive: true);
        }
    }
}
