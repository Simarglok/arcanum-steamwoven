using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    // Copies made for a frame's place: a control under a watched root gets one at rest at a fractional scale, none while it moves, at a whole scale or outside the root; the HD picture draws throughout. (ARC-RENDER-3085)
    private static async Task AssertPlacedFramesAsync(Node host, AreaInterfaceFrame frame)
    {
        static void Require(bool value, string why) { if (!value) throw new InvalidOperationException("ARC-RENDER-3085 placed frame self-test: " + why); }
        async Task Frames(int count) { for (var i = 0; i < count; i++) await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame); }
        // The self-test's window is not the size of the canvas: one device pixel in its units.
        var unit = 1 / host.GetViewport().GetStretchTransform().Scale.X;
        var root = new Control { Name = "Placed", Scale = new Vector2(1.8f, 1.8f) * unit, Position = new Vector2(3, 5) };
        var texture = (HdInterfaceTexture)InterfaceHd.Texture(frame);
        var outside = (HdInterfaceTexture)InterfaceHd.Texture(frame);
        TextureRect[] rects = [new() { Texture = texture, Position = new Vector2(1, 2) }, new() { Texture = texture, Position = new Vector2(12, 2) }];
        var stray = new TextureRect { Texture = outside, Scale = new Vector2(1.8f, 1.8f) * unit, Position = new Vector2(100, 3) };
        foreach (var rect in rects) root.AddChild(rect);
        try
        {
            host.AddChild(root); host.AddChild(stray);
            HdFramePlaces.Watch(root);
            async Task Settled() { await Frames(HdFramePlaces.RestFrames + 4); await InterfaceHdSmokeWaits.WaitDirectDrawnAsync(Frames); }
            await Settled();
            Require(texture.PlacedCount == (2, 0), $"two places at rest have a copy each: {texture.PlacedCount}");
            Require(outside.PlacedCount == (0, 0) && outside.IsHd, "a control outside the watched windows draws as before");
            // At rest a frame costs a look at the places: no copy, no memory.
            var requests = InterfaceHd.DirectRequests;
            HdFramePlaces.Tick();
            var memory = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++) HdFramePlaces.Tick();
            memory = GC.GetAllocatedBytesForCurrentThread() - memory;
            Require(memory == 0 && InterfaceHd.DirectRequests == requests, $"100 frames at rest: {memory} bytes, {InterfaceHd.DirectRequests - requests} copies");
            var decodes = InterfaceHd.DirectMainDecodes;
            var asked = InterfaceHd.DirectRequests;
            for (var i = 0; i < 12; i++)
            {
                root.Position += new Vector2(0.3f * unit, 0);
                await Frames(1);
                Require(texture.IsHd, "a moving frame draws in HD");
            }
            Require(InterfaceHd.DirectRequests == asked, $"a moving frame asks for no copies ({InterfaceHd.DirectRequests - asked})");
            await Settled();
            Require(texture.PlacedCount.Ready > 2 && texture.IsHd, $"at rest again it has copies for the new places: {texture.PlacedCount}");
            Require(InterfaceHd.DirectMainDecodes == decodes, "nothing was decoded on the main thread");
            Require(rects.All(rect => HdFramePlaces.Keeps(rect.GetCanvasItem())), "what a control at rest shows is kept, also when the texture lets its copy go");
            // HD off and on again, with the controls at rest: the copies are asked for anew.
            var pack = InterfaceHd.Pack;
            InterfaceHd.Configure(pack, false);
            await Frames(2);
            Require(!texture.IsHd && texture.PlacedCount == (0, 0), "HD off lets the copies go");
            InterfaceHd.Configure(pack, true);
            await Settled();
            Require(texture.PlacedCount == (2, 0), $"HD on again: both places have their copy: {texture.PlacedCount}");
            // Another size of the window: every copy left was drawn in it.
            root.Scale = new Vector2(1.4f, 1.4f) * unit;
            host.GetTree().Root.EmitSignal(Viewport.SignalName.SizeChanged);
            await Settled();
            for (long until = 0; texture.PlacedCount.Ready > 2 && ViewerToolsApp.SmokeWaiting(ref until);) await Frames(1);
            Require(texture.PlacedCount == (2, 0) && texture.IsHd, $"the copies of the earlier size are gone: {texture.PlacedCount}");
            // A texture new to a control at rest.
            var next = (HdInterfaceTexture)InterfaceHd.Texture(frame);
            rects[1].Texture = next;
            await Settled();
            Require(next.PlacedCount == (1, 0), $"a new texture of a control at rest gets its copy: {next.PlacedCount}");
            // Two controls of one texture at the same place inside a pixel share its copy, and both draw it. (ARC-RENDER-3085)
            var shared = (HdInterfaceTexture)InterfaceHd.Texture(frame);
            root.Scale = new Vector2(1.8f, 1.8f) * unit;
            (rects[0].Texture, rects[1].Texture) = (shared, shared);
            (rects[0].Position, rects[1].Position) = (new Vector2(1, 2), new Vector2(6, 2));
            await Settled();
            var (one, two) = (HdFramePlaces.ShownBy(rects[0].GetCanvasItem()), HdFramePlaces.ShownBy(rects[1].GetCanvasItem()));
            Require(shared.PlacedCount == (1, 0) && one.Count == 1 && two.Count == 1 && ReferenceEquals(one[0], two[0]) && one[0] is CanvasTexture { TextureFilter: CanvasItem.TextureFilterEnum.Nearest },
                $"both controls draw the shared copy: {shared.PlacedCount}, {one.Count}, {two.Count}");
            // The same texture in a control outside the watched windows, whose picture nobody keeps: the mip chain draws, not a copy that may go.
            Require(shared.IsHd && shared.HdScale != 4, "the mip chain went when the copy came");
            stray.Texture = shared;
            await Frames(2);
            Require(shared.IsHd && shared.HdScale == 4, $"the control outside draws the mip chain ({shared.HdScale})");
            stray.Texture = outside;
            (rects[0].Texture, rects[1].Texture) = (texture, next);
            (rects[0].Position, rects[1].Position) = (new Vector2(1, 2), new Vector2(12, 2));
            await Settled();
            // No room for copies: the ordinary picture draws, not the copy of another size.
            DirectFrameWarm.BudgetForSelfTest(0);
            root.Scale = new Vector2(2.6f, 2.6f) * unit;
            await Settled();
            Require(texture.PlacedCount.Waiting == 0 && texture.IsHd && texture.HdScale == 4, $"without room the mip chain draws ({texture.PlacedCount}, {texture.HdScale})");
            DirectFrameWarm.BudgetForSelfTest(null);
            // Drawn at half the size its window claims: a copy also where that size is a whole scale.
            var half = (HdInterfaceTexture)InterfaceHd.Texture(frame);
            half.ScaleSource = () => 2;
            rects[1].Texture = half;
            rects[1].ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
            root.Scale = new Vector2(2, 2) * unit;
            rects[1].Size = new Vector2(frame.Width, frame.Height) / 2;
            await Settled();
            Require(half.PlacedCount == (1, 0), $"the half-size picture has its own copy at scale 2: {half.PlacedCount}");
            // Marked as drawn at half the size it has the exact level of the chain instead. (ARC-RENDER-3085)
            var marked = (HdInterfaceTexture)InterfaceHd.Texture(frame);
            (marked.ScaleSource, marked.HalfSize) = (() => 2, true);
            rects[1].Texture = marked;
            await Settled();
            Require(marked.PlacedCount == (0, 0) && marked.AreaPixelSize == new Vector2I(frame.Width, frame.Height), $"the marked half-size picture draws its level at scale 2: {marked.PlacedCount}, {marked.AreaPixelSize}");
            root.Scale = new Vector2(1.8f, 1.8f) * unit;
            await Settled();
            asked = InterfaceHd.DirectRequests;
            rects[1].Texture = null;
            root.Scale = new Vector2(2, 2) * unit;
            await Settled();
            Require(InterfaceHd.DirectRequests == asked && texture.IsHd && texture.HdScale == 4, "a whole scale draws from the mip chain as before");
        }
        finally { DirectFrameWarm.BudgetForSelfTest(null); root.QueueFree(); stray.QueueFree(); await Frames(2); }
    }
}
