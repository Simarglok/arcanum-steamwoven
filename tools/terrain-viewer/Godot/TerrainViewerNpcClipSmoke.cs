using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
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

    // Part of the stage "npc-cast": Kerghan's fighting form (prototype file 27388), made beside the hero, casts his Attack Spell (208) at an NPC, and its body, a created critter's, shows the casting animation 14 of its own ART
    // (ledger R6284). When the spell leaves is the headless QuestScenarioKerghanCastRealDataTests'.
    private async Task<string> KerghanCastClipAsync(AreaAiHost host, string target, Action frame, Action<bool, string> require)
    {
        const int form = 27388, spell = 208;
        var session = _areaSession!;
        var at = HeroWorldCell()!.Value;
        var made = session.CreateObject(session.Version, SessionCreatedKind.Critter, form, new(host.Scene.RuntimeMap), new CellCoord(at.X + 3, at.Y + 3)).Object?.Entity;
        require(made is not null, "his form is made");
        try
        {
            SyncCreatedCritters(session, host);
            // frames: the new body is drawn within a few of them
            for (var i = 0; i < 10; i++) { frame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            _bodies.ActionFramesOf = [];
            await NpcClipShotAsync("cast-stand", require);
            var answer = host.ScriptCast(made!, target, spell, free: true, unresistable: true);
            // frames: each iteration is a synthetic world frame of the caller's
            for (var i = 0; i < 40 && host.ActionPose(made!, host.NowMs) is null; i++) frame();
            require(host.ActionPose(made!, host.NowMs) is { Play.Clip.Frames: 10 }, $"the casting clip of his own ART began: {answer} {host.TraceOf(made!)?.Cast}");
            await WatchNpcClipAsync(host, made!, "cast", frame, require);
            var clip = DrawnNpcClip(made!, 14, 9, "cast", require);
            return $"{clip} {await KerghanThirdFormAsync(host, made!, frame, require)}";
        }
        finally
        {
            _bodies.ActionFramesOf = null;
            foreach (var left in KerghanForms(session, host)) session.DestroyCreatedObject(session.Version, left.Entity);
            SyncCreatedCritters(session, host);
        }
    }

    // His created forms: the fighting one and the third.
    private static SessionCreatedObject[] KerghanForms(GameSessionOwner session, AreaAiHost host) =>
        [.. session.QueryCreatedObjects(new(host.Scene.RuntimeMap)).Where(o => o.Kind == SessionCreatedKind.Critter && o.Prototype is 27388 or 27389)];

    // Then damage at the 50 hit points his taking-damage script 3087 asks for makes his third form (prototype file 27389) on his tile, and the view shows that body in place of the last (ledger R6309). The whole fight is the headless
    // QuestScenarioKerghanFormsRealDataTests'.
    private async Task<string> KerghanThirdFormAsync(AreaAiHost host, string second, Action frame, Action<bool, string> require)
    {
        var session = _areaSession!;
        var life = _combatHost!.Build(session, second).Combat!.Target;
        require(session.QueryLife(life).View is { Status.HitPoints: > 50 } view && session.ApplyDamage(session.Version, life, new() { HitPoints = view.Status.HitPoints - 50 }).Disposition == GameSessionDisposition.Changed, "he is hurt to 50 hit points");
        for (var i = 0; i < 3; i++) { frame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        await NpcClipShotAsync("form-second", require);
        var stood = host.Scene.Npcs.First(n => n.Entity == second);
        var (key, cell) = (stood.Row.Key, host.Movers.CellOf(second, stood.Origin)); // he may have walked since he was made
        var answer = DamageByScript(second, 1, 0, true);
        // frames: the new body is drawn within a few of them
        for (var i = 0; i < 10; i++) { frame(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
        await NpcClipShotAsync("form-third", require);
        var forms = KerghanForms(session, host);
        require(forms is [{ Prototype: 27389 }], $"one more blow makes his third form: {answer}, {string.Join(",", forms.Select(f => $"{f.Entity}:{f.Prototype}"))}");
        require(forms[0].Cell == cell, $"on his tile {cell}: {forms[0].Cell}");
        var body = host.Scene.Npcs.FirstOrDefault(n => n.Entity == forms[0].Entity)?.Row.Key;
        require(body is { } shown && NpcT0Body(shown) is not null, "the third form is drawn");
        require(NpcT0Body(key) is null && AreaMovingCommands()?.Any(c => c.Identity == key) != true, "and the second is not");
        return "third form";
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
