using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-COMBAT-5605 native observation (stage "stun-stand", only when named, map mode with --hero, AI on, a window with a living NPC whose body has no stunned ART), only what proves drawing: the stunned
    // NPC is drawn with later frames of its stand while the stun runs, and as before once it ended. How long the stun lasts is headless (QuestScenarioHeroKnockdownRealDataTests).
    // ARC_STUN_STAND_CAPTURE (a path prefix) saves views; they stay local (derived from the player's art).
    private async Task RunStunStandSmokeAsync()
    {
        const string Name = "ARC-COMBAT-5605 native-smoke stun-stand ";
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is not { } combat || _readyArea is not { } area || _canvas is null)
        { GD.Print(Name + "NONE (needs --hero, an area session and its combat host)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-5605 stun-stand smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_STUN_STAND_SMOKE_FAILED");
        }
        var aiBefore = _aiForSmoke;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        var hudWas = _hud?.Visible ?? false;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        _aiForSmoke = true;
        var capture = System.Environment.GetEnvironmentVariable("ARC_STUN_STAND_CAPTURE");
        async Task Settle(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                TickAreaClock(_talkSmokeHostMs += 50);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                SyncAreaInventory(); FlushSpellLog(null); ProcessAreaAi(); ProcessHeroKnockdown();
            }
        }
        async Task Shot(string name)
        {
            if (capture is not { Length: > 0 }) return;
            if (_hud is not null) _hud.Visible = false;
            for (var i = 0; i < 2; i++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudWas;
            Require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        try
        {
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(AreaAiHostNow() is not null, "the AI host is built");
            var host = AreaAiHostNow()!;
            // The clip read notes whether the body has a stunned ART.
            bool NoStunnedArt(string entity) => NpcAnimationClip(entity, AreaFallenPoses.Stunned) is { Frames: > 2 } && _fallenPoses.Any(p => p.Key.Entity == entity && AreaFallenPoses.StandsIn(p.Key.Animation, p.Value));
            var npc = host.Scene.Npcs.FirstOrDefault(n => !session.QueryNpcDead(n.Entity) && host.Tile(n.Entity) is not null && NoStunnedArt(n.Entity));
            if (npc is null) { GD.Print(Name + $"NONE map={_readyMapName} (no living NPC whose body has no stunned ART)"); return; }
            if (_worldActor.Session is AreaGridSession grid)
            {
                var at = host.Tile(npc.Entity)!.Value;
                var place = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
                AreaSmokePlace(place, AreaSmokeStandable(place, new(checked((int)(at.X - grid.Chart.OriginX)), checked((int)(at.Y - grid.Chart.OriginY))), 7));
                PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            }
            await Settle(1);
            host = AreaAiHostNow()!;
            Require(combat.Build(session, area.Snapshot.RuntimeMap, npc.Entity).Combat is not null, "the NPC has no combat values");
            var life = combat.Build(session, area.Snapshot.RuntimeMap, npc.Entity).Combat!.Target;
            var stun = session.ApplyDamage(session.Version, life, new LifeDamage { Effects = CriticalHitEffects.Stun });
            Require(stun.Outcome?.Events.HasFlag(LifeEvents.Stunned) == true, $"the stun landed: {stun.Disposition} {stun.Failure}");
            bool Running() => session.QueryGoals().RunsOf(npc.Entity).Any(r => r.Bottom.Goal == GoalType.AnimateStunned);
            AreaFrameKey? Drawn() => AiMoverCommands().FirstOrDefault(c => c.Identity == npc.Row.Key)?.Frame;
            var frames = new HashSet<int>(); var stand = AreaBodyMoveArt.Policy; var shots = 0;
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            for (var i = 0; i < 1200 && Running(); i++)
            {
                await Settle(1);
                if (!Running() || Drawn() is not { } key || host.ArtOf(npc.Entity) is not { Animation: AreaFallenPoses.Stunned } art) continue;
                Require(key.Policy == stand && key.Frame == art.Frame, $"the stunned NPC is drawn with frame {key.Frame} of {key.Policy}, the stun shows {art.Frame}");
                if (frames.Add(key.Frame) && frames.Count % 5 == 0 && shots < 2) await Shot("stun-" + ++shots);
            }
            Require(!Running(), "the stun ended");
            Require(frames.Count > 2, $"the stunned NPC was drawn with {frames.Count} stand frames");
            await Settle(1);
            Require(host.ArtOf(npc.Entity) is not { Animation: AreaFallenPoses.Stunned }, "the stunned art was left");
            await Shot("after");
            GD.Print(Name + $"PASS {_readyMapName} proto={npc.Row.PrototypeNumber} frames={frames.Count}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            _aiForSmoke = aiBefore; _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }
}
