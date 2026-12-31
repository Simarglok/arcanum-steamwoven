using Arcanum.Data.Terrain;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-COMBAT-5605 native observation (stage "stun-stand", only when named, map mode with --hero, AI on, any map: it makes a lizard man, whose body has no stunned ART), only what proves drawing: the stunned
    // NPC is drawn with later frames of its stand while the stun runs, and as before once it is cut. How long the stun lasts is headless (QuestScenarioHeroKnockdownRealDataTests).
    // ARC_STUN_STAND_CAPTURE (a path prefix) saves views; they stay local (derived from the player's art).
    private async Task RunStunStandSmokeAsync()
    {
        const int LizardMan = 28475;
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is not { } combat || _readyArea is not { } area || _canvas is null)
        { GD.Print("ARC-COMBAT-5605 native-smoke stun-stand NONE (needs --hero, an area session and its combat host)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-5605 stun-stand smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_STUN_STAND_SMOKE_FAILED");
        }
        var aiBefore = _aiForSmoke;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        var hudWas = _hud?.Visible ?? false;
        // The view stays where the smoke puts it (as WithAreaSmokeCameraHeld), not on the hero.
        _worldFocusSimulationForSelfTest = true; _worldFocused = false;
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
        void Look(string entity)
        {
            if (AreaAiHostNow()?.Tile(entity) is not { } cell) return;
            var tile = TerrainGeometry.Project(checked((int)(cell.X - area.Plan.Chart.OriginX)), checked((int)(cell.Y - area.Plan.Chart.OriginY)));
            _camera!.ResetWorld(new GamepadLab.Core.Vec2(tile.X + 40d, tile.Y + 20d), WorldViewport, 2);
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
        // Ledger R6881-1: a stun on a hero in the fall of a conscious knock-down is lost at once in Original, and he is drawn standing; in Steamwoven he is drawn lying while it lasts. Only this stage has the AI host that plays the hero's stun.
        async Task StunOnTheLyingHero()
        {
            var (mode, testTime, ms) = (session.Rules, _worldTestTime, WorldMilliseconds());
            async Task Step() { _worldTestTime = SimulationTime.At((ms += 50) / 50, 20); await Settle(1); }
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            async Task Until(Func<bool> done, string what) { for (var i = 0; i < 200 && !done(); i++) await Step(); Require(done(), $"{what}: {_heroKnockdown.Stage}"); }
            SyncHeroBody();
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 2);
            try
            {
                foreach (var original in new[] { true, false })
                {
                    session.SelectRules(original ? RuleMode.Original : RuleMode.Steamwoven);
                    session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Knockdown });
                    await Until(() => _heroKnockdown is { Stage: AreaKnockdownStage.Falling, Pose.Frame: > 1 }, "the hero falls");
                    var stun = session.ApplyDamage(session.Version, SessionLifeTarget.Hero, new LifeDamage { Effects = CriticalHitEffects.Stun });
                    Require(stun.Outcome?.Events.HasFlag(LifeEvents.Stunned) == true, $"the hero's stun landed: {stun.Disposition} {stun.Failure}");
                    // frames: 1.2 s of the same clock, past the end of the fall and the 200 ms after it.
                    for (var i = 0; i < 24; i++) await Step();
                    await Shot($"lying-hero-{(original ? "original" : "steamwoven")}");
                    var stunned = HeroRunsHost()?.StunRun is not null;
                    Require((stunned, _heroKnockdown.Lying, _worldActor.DownPose is null) == (!original, !original, original), $"original={original}: stunned {stunned}, {_heroKnockdown.Stage} {_worldActor.DownPose}");
                    HeroRunsHost()?.Interrupt(GoalInterruptRules.MaxLevel, "SMOKE_DONE");
                    await Until(() => !_heroKnockdown.Lying && session.QueryHeroLife()!.Status.IsActive, "the hero stands");
                }
            }
            finally { session.SelectRules(mode); RestoreWorldTestTime(testTime); }
        }
        SessionCreatedObject? made = null;
        try
        {
            for (long until = 0; AreaAiHostNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(AreaAiHostNow() is not null, "the AI host is built");
            var host = AreaAiHostNow()!;
            AreaFrameKey? OnCanvas(AreaAiNpc who) => _canvas!.AreaVisibleCommands.FirstOrDefault(c => c.Identity == who.Row.Key)?.Frame;
            // The clip read notes whether the body has a stunned ART.
            bool NoStunnedArt(string entity) => NpcAnimationClip(entity, AreaFallenPoses.Stunned) is { Frames: > 2 } && _fallenPoses.Any(p => p.Key.Entity == entity && AreaFallenPoses.StandsIn(p.Key.Animation, p.Value));
            // A lizard man of the session beside the hero: the ones of the map data are switched off, and any map holds this one.
            Require(HeroPoolPlace() is not null, "the hero has a committed cell");
            var hero = HeroPoolPlace()!.Value.Cell;
            made = session.CreateObject(session.Version, SessionCreatedKind.Critter, LizardMan, new SessionMapId(CurrentAreaMap), new CellCoord(hero.X + 3, hero.Y)).Object;
            Require(made is not null, "the session created a lizard man");
            // Stunned as soon as its body is there, so it attacks nobody of a map other stages share.
            // frames: each iteration steps the synthetic world clock and the host's sync, which makes the body.
            for (var i = 0; i < 10 && !NoStunnedArt(made!.Entity); i++) await Settle(1);
            var npc = AreaAiHostNow()!.Scene.Npcs.FirstOrDefault(n => n.Entity == made!.Entity);
            Require(npc is not null && NoStunnedArt(npc.Entity), "the AI host holds the lizard man, whose body has no stunned ART and a stand with several frames");
            host = AreaAiHostNow()!;
            Require(combat.Build(session, npc!.Entity).Combat is not null, "the NPC has no combat values");
            var life = combat.Build(session, npc.Entity).Combat!.Target;
            var stun = session.ApplyDamage(session.Version, life, new LifeDamage { Effects = CriticalHitEffects.Stun });
            Look(npc.Entity);
            Require(stun.Outcome?.Events.HasFlag(LifeEvents.Stunned) == true, $"the stun landed: {stun.Disposition} {stun.Failure}");
            bool Running() => session.QueryGoals().RunsOf(npc.Entity).Any(r => r.Bottom.Goal == GoalType.AnimateStunned);
            var frames = new HashSet<int>(); var stand = AreaBodyMoveArt.Policy; var shots = 0; int? before = null;
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            for (var steps = 0; steps < 200 && frames.Count < 11 && Running(); steps++)
            {
                await Settle(1);
                if (!Running() || OnCanvas(npc) is not { } key || host.ArtOf(npc.Entity) is not { Animation: AreaFallenPoses.Stunned } art) continue;
                // The canvas shows the submission of the frame before; the first may still be a fidget's.
                if (before is null) { before = art.Frame; continue; }
                Require(key.Policy == stand && (key.Frame == art.Frame || key.Frame == before), $"the stunned NPC is drawn with frame {key.Frame} of {key.Policy}, the stun shows {art.Frame} after {before}");
                before = art.Frame;
                if (frames.Add(key.Frame) && frames.Count % 5 == 0 && shots < 2) await Shot("stun-" + ++shots);
            }
            Require(frames.Count > 2, $"the stunned NPC was drawn with {frames.Count} stand frames");
            // The rest of the stun is not waited for: the run is cut, and its end node shows the standing art again.
            if (Running()) host.InterruptForTalk(npc.Entity);
            Require(!Running(), "the stun was cut");
            await Settle(1);
            Require(host.ArtOf(npc.Entity) is not { Animation: AreaFallenPoses.Stunned }, "the stunned art was left");
            await Shot("after");
            // The lizard man goes first: it would attack the hero.
            session.DestroyCreatedObject(session.Version, npc.Entity);
            host.Movers.Remove(npc.Entity);
            SyncAreaInventory();
            await Settle(2);
            await StunOnTheLyingHero();
            GD.Print("ARC-COMBAT-5605 native-smoke stun-stand PASS " + $"{_readyMapName} proto={npc.Row.PrototypeNumber} frames={frames.Count} npc={host.Tile(npc.Entity)} hero={HeroWorldCell()}");
        }
        finally
        {
            if (_hud is not null) _hud.Visible = hudWas;
            if (made is not null && session.QueryCreatedObject(made.Entity) is not null) session.DestroyCreatedObject(session.Version, made.Entity);
            if (AreaAiHostNow() is { } after) after.Movers.Remove(made?.Entity ?? "");
            SyncAreaInventory();
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            _aiForSmoke = aiBefore; _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }
}
