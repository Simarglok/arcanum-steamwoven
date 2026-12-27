using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerDyingAnimation.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-RENDER-040 smoke: the NPC the stage just killed plays its dying animation (its frames on the world clock, its last
    /// frame kept) and leaves no pool of blood before its dying goal ends; the world clock is stepped until it has.</summary>
    private void RequireDyingAnimation(Arcanum.Session.GameSessionOwner session, int runtimeMap, string npc, Arcanum.Data.Area.AreaObjectKey key)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-RENDER-040 dying smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_DYING_SMOKE_FAILED");
        }
        Require(_lyingShows.TryGetValue((runtimeMap, npc), out var show) && (show.StartMs is not null || show.FallKept) && show.EndsAtMs is not null,
            "the death started its dying animation: " + show);
        // A death of an NPC the attacks had already knocked out (the staff's stun can do that before the killing blow) is not played (0x45D730):
        // it keeps its fall and its dying goal ends at once (FallKept), so there are no dying frames to see; the rule is what is checked then
        // (the goal ended, no pool before it, and the body lies on the fall's last frame at once, below).
        var fallKept = show!.FallKept;
        // ARC-DEV-296 (B38, SN26): a death whose animation plays barks once, where the animation starts; a death in the fall (FallKept) is silent.
        Require(_dyingBarked.ContainsKey((runtimeMap, npc)) == !show.FallKept, $"the dying bark follows the animation's start (barked {_dyingBarked.ContainsKey((runtimeMap, npc))}, fall kept {show.FallKept})");
        var frames = new SortedSet<int>();
        var poolBeforeEnd = false;
        var steps = 0;
        for (; steps < 400 && DyingPending(runtimeMap, npc, WorldMilliseconds()); steps++)
        {
            frames.Add(_fallenBodies[key].Frame.Frame);
            _areaSmokeTime++;
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            if (DyingPending(runtimeMap, npc, WorldMilliseconds()))
            {
                SyncAreaInventory();
                poolBeforeEnd |= session.QueryBloodPools(new Arcanum.Session.SessionMapId(runtimeMap)).Any(p => p.Critter == npc);
            }
        }
        SyncAreaInventory();
        frames.Add(_fallenBodies[key].Frame.Frame);
        show = _lyingShows[(runtimeMap, npc)];
        GD.Print($"ARC-RENDER-040 smoke dying npc={npc} animation={show.Load.Pose!.Animation} frames={show.Frames} delay={show.DelayMs} drawn={string.Join(",", frames)} steps={steps}");
        Require(!DyingPending(runtimeMap, npc, WorldMilliseconds()), $"the dying goal ended within {steps} world frames");
        Require(!poolBeforeEnd, "no pool of blood before the dying animation has played");
        if (fallKept) GD.Print($"ARC-RENDER-040 smoke dying npc={npc} fall-kept (the target lay knocked out when it was killed)");
        // The killing attack's own last frames already moved the clock on: the frames drawn here are the rest of the animation.
        Require(fallKept || show.Frames <= 4 || frames.Count > 1, $"the dying animation's frames were drawn: {string.Join(",", frames)}");
        Require(frames.Max == show.Frames - 1 && _fallenBodies[key].Frame.Frame == show.Frames - 1, "the last frame is kept");
    }

    /// <summary>The NPC is knocked out and killed by a head blow at a middle frame of its fall: the body lies on the fall's last frame at once and the kill's own animation is not played; then it is brought back and stands at once.
    /// <c>ARC_AREA_FALL_KILL_CAPTURE=PREFIX</c> saves the view at the kill, after it and after the raise (a windowed run).</summary>
    private async Task RequireKillInTheFallAsync(Arcanum.Session.GameSessionOwner session, int runtimeMap, string npc, Arcanum.Data.Area.AreaObjectKey key, Arcanum.Session.SessionLifeTarget target)
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-5781 fall-kill smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_FALL_KILL_SMOKE_FAILED");
        }
        void Tick()
        {
            // The AI host's goals run on the session's clock, which the smoke's own frames do not move.
            if (AreaAiHostNow() is not null) TickAreaClock(_talkSmokeHostMs += 50);
            _areaSmokeTime++;
            WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
        }
        async Task Shot(string name)
        {
            if (System.Environment.GetEnvironmentVariable("ARC_AREA_FALL_KILL_CAPTURE") is not { Length: > 0 } prefix || DisplayServer.GetName() == "headless") return;
            // The body where it is drawn now: with the AI host a walked NPC lies and stands away from its first cell.
            var drawn = AreaMovingCommands()?.FirstOrDefault(c => c.Identity == key) ?? (_fallenBodies.TryGetValue(key, out var lying) ? lying : NpcT0Body(key));
            var point = drawn is null ? null : await HoverPointAsync(this, drawn);
            GD.Print($"ARC-COMBAT-5781 smoke capture {name} body={point} host={AreaAiHostNow() is not null}");
            var hud = _hud?.Visible ?? false;
            if (_hud is not null) _hud.Visible = false;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hud;
            Require(image.SavePng($"{prefix}-{(_aiHost is null ? "plain" : "ai")}-{name}.png") == Error.Ok, "the view was saved: " + name);
        }
        // The goals that kills and wakings without an AI host left on the table: no host has stepped them, and a dying one refuses the fall.
        foreach (var left in session.QueryGoals().RunsOf(npc).ToArray()) session.InterruptGoal(left.Handle, Arcanum.Simulation.Goals.GoalInterruptRules.MaxLevel);
        Require(session.ApplyDamage(session.Version, target, new LifeDamage { Fatigue = 1000 }).Disposition != Arcanum.Session.GameSessionDisposition.Rejected, "the NPC takes the fatigue");
        PublishWorldSelection();
        for (var i = 0; i < 200 && !(_fallenBodies.TryGetValue(key, out var body) && _lyingShows[(runtimeMap, npc)].StartMs is not null && body.Frame.Frame is >= 3 and < 8); i++) Tick();
        Require(_lyingShows.TryGetValue((runtimeMap, npc), out var fall) && _fallenBodies[key].Frame.Frame < fall.Frames - 1, "the fall is under way: " + fall);
        var at = _fallenBodies[key].Frame.Frame;
        Require(_aiHost is null || _aiHost.ArtOf(npc) is (AreaFallenPoses.FallDown, var step) && step == at, "the AI host's goal plays the fall: " + _aiHost?.ArtOf(npc));
        await Shot("kill");
        var killed = session.ApplyDamage(session.Version, target, new LifeDamage { HitPoints = 5000, Location = HitLocation.Head });
        Require(killed.Outcome is { } blow && blow.Events.HasFlag(LifeEvents.Died), "the blow kills: " + killed.Failure);
        _deathAnimations[(runtimeMap, npc)] = AreaFallenPoses.Decapitation;
        PublishWorldSelection();
        for (var i = 0; i < 4; i++) Tick();
        await Shot("after");
        var show = _lyingShows[(runtimeMap, npc)];
        var last = _fallenBodies[key].Frame.Frame;
        GD.Print($"ARC-COMBAT-5781 smoke fall-kill npc={npc} killed-at={at} lies-at={last} frames={show.Frames} animation={show.Load.Pose!.Animation} kept={show.FallKept} host={AreaAiHostNow() is not null}");
        Require(show.FallKept && show.Load.Pose.Animation == AreaFallenPoses.FallDown && last == show.Frames - 1, "the body lies on the last frame of its fall");
        Require(!DyingPending(runtimeMap, npc, WorldMilliseconds()), "the dying goal is over");
        var raised = session.Heal(session.Version, target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        Require(raised.Disposition != Arcanum.Session.GameSessionDisposition.Rejected, "the NPC is brought back: " + raised.Failure);
        PublishWorldSelection();
        await Shot("raised");
        Require(_aiHost?.ArtOf(npc) is null, "the raised NPC shows its standing art: " + _aiHost?.ArtOf(npc));
        Require(!_fallenBodies.ContainsKey(key), "the body stands again");
    }

    /// <summary><see cref="RequireKillInTheFallAsync"/> as in play: with the AI host, whose goals set the art, on the session's clock (it stands still in a window without the focus).</summary>
    private async Task RequireKillInTheFallWithAiAsync(Arcanum.Session.GameSessionOwner session, int runtimeMap, string npc, Arcanum.Data.Area.AreaObjectKey key, Arcanum.Session.SessionLifeTarget target)
    {
        var (aiBefore, simulated, focused) = (_aiForSmoke, _worldFocusSimulationForSelfTest, _worldFocused);
        _aiForSmoke = _worldFocusSimulationForSelfTest = _worldFocused = true;
        try
        {
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (AreaAiHostNow() is null) throw new InvalidOperationException("AREA_FALL_KILL_SMOKE_NO_AI_HOST");
            TickAreaClock(_talkSmokeHostMs += 50);
            await RequireKillInTheFallAsync(session, runtimeMap, npc, key, target);
        }
        finally
        {
            (_aiForSmoke, _worldFocusSimulationForSelfTest, _worldFocused) = (aiBefore, simulated, focused);
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }
}
