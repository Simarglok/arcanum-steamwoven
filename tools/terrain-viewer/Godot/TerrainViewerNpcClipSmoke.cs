using Arcanum.Simulation.Ai;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Part of the stage "npc-throw": the body clips of an NPC's action goals (ledger R5754), drawn from its own ART. The NPC uses its heal skill on the hero (it holds no kit, so nobody is healed; the clip is the same) and its body
    // shows the skill clip in the order of its frames, then stands; its throw plays animation 14. ARC_NPC_CLIP_CAPTURE=PREFIX saves the drawn view of the frames.
    private async Task<string> NpcSkillClipAsync(AreaAiHost host, string npc, Action frame, Action<bool, string> require)
    {
        _bodies.ActionFramesOf = [];
        await NpcClipShotAsync("skill-stand", require);
        host.PerformSkill(npc, AiSchedulerRules.Pc, AiPassChoice.HealSkill, null);
        // frames: each iteration is a synthetic world frame of the caller's
        for (var i = 0; i < 1200 && host.ActionPose(npc, host.NowMs) is null; i++) frame();
        require(host.ActionPose(npc, host.NowMs) is not null, $"the skill clip began: {host.TraceOf(npc)?.Perform} {host.TraceOf(npc)?.Step}");
        await WatchNpcClipAsync(host, npc, "skill", frame, require);
        return DrawnNpcClip(npc, 12, 8, "skill", require);
    }

    // Runs the clip on the NPC's body to its end, with a picture of each new frame when asked for.
    private async Task WatchNpcClipAsync(AreaAiHost host, string npc, string name, Action frame, Action<bool, string> require)
    {
        var shown = -1;
        // frames: each iteration is a synthetic world frame of the caller's
        for (var i = 0; i < 400 && host.ActionPose(npc, host.NowMs) is { } pose; i++)
        {
            if (pose.Frame != shown) { shown = pose.Frame; await NpcClipShotAsync($"{name}-{shown:00}", require); }
            frame();
        }
        require(host.ActionPose(npc, host.NowMs) is null, $"the {name} clip ended");
        frame();
        await NpcClipShotAsync(name + "-after", require);
    }

    // The frames of the clip the viewer drew: all of them up to the action frame, in their ART's order.
    private string DrawnNpcClip(string npc, int animation, int actionFrame, string name, Action<bool, string> require)
    {
        var drawn = _bodies.ActionFramesOf?.GetValueOrDefault((npc, animation)) ?? [];
        require(Enumerable.Range(2, actionFrame - 1).All(drawn.Contains), $"the {name} clip of animation {animation} was drawn: {string.Join(",", drawn)}");
        return $"{name} {string.Join(",", drawn)}";
    }

    private async Task NpcClipShotAsync(string name, Action<bool, string> require)
    {
        if (System.Environment.GetEnvironmentVariable("ARC_NPC_CLIP_CAPTURE") is not { Length: > 0 } capture) return;
        _camera!.ResetWorld(new(WorldAnchor.X, WorldAnchor.Y - 60), WorldViewport, 2); // below the diagnostic palette
        for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        using var image = GetViewport().GetTexture().GetImage();
        require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
    }
}
