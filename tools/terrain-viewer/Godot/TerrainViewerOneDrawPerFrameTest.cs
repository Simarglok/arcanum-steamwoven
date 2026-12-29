using Godot;

namespace Arcanum.TerrainViewer;

public static partial class TerrainViewerSelfTest
{
    /// <summary>
    /// A frame is drawn once while <see cref="HiddenWindowDrawKeeper"/> draws. A released texture makes the engine draw the frame itself although nothing is presented; a second draw of that frame ended a
    /// FramePostDraw wait begun in the first before any node was updated, and the caller read the picture before its change (ARC-DEV-6652).
    /// </summary>
    private static async Task AssertOneDrawPerFrameAsync(Node host)
    {
        if (host.GetNodeOrNull<HiddenWindowDrawKeeper>(HiddenWindowDrawKeeper.NodeName) is null || RenderingServer.RenderLoopEnabled) return;
        // The engine draws by itself for as many frames as its device queues (two or three) after a release, so a period has frames of both kinds.
        const int Frames = 32, Period = 8;
        var draws = new Dictionary<ulong, int>();
        void Drawn() => draws[Engine.GetProcessFrames()] = draws.GetValueOrDefault(Engine.GetProcessFrames()) + 1;
        await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
        var (first, own, forced) = (Engine.GetProcessFrames(), Engine.GetFramesDrawn(), HiddenWindowDrawKeeper.ForcedDraws);
        RenderingServer.FramePostDraw += Drawn;
        try
        {
            for (var i = 0; i < Frames; i++)
            {
                if (i % Period == 0)
                {
                    using var image = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
                    ImageTexture.CreateFromImage(image).Dispose();
                }
                await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
        finally { RenderingServer.FramePostDraw -= Drawn; }
        own = Engine.GetFramesDrawn() - own; forced = HiddenWindowDrawKeeper.ForcedDraws - forced;
        var wrong = Enumerable.Range(0, Frames).Select(i => draws.GetValueOrDefault(first + (ulong)i)).Count(count => count != 1);
        GD.Print($"ARC-DEV-6652 self-test one draw per frame: frames={Frames} engine={own} keeper={forced} not-once={wrong}");
        if (wrong > 0) throw new InvalidOperationException("SELF_TEST_FRAME_NOT_DRAWN_ONCE");
        // Without a rendering device (OpenGL) the engine has no release to draw for: then every frame is the keeper's.
        if (forced == 0 || own == 0 && RenderingServer.GetRenderingDevice() is not null) throw new InvalidOperationException("SELF_TEST_ONE_DRAW_CASES_MISSING");
    }
}
