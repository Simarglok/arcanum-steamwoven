using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-COMBAT-3979 native observation (stage "fidget", only when named, map mode with --hero, AI on, the start map), only what proves drawing: an NPC's stand frames are drawn and a Wine
    // drinker hero is drawn in the stunned pose. The chain, the plays, the held fidgets, the right release, the save and load and the sound are headless (ARC-DEV-4743,
    // QuestScenarioFidgetRealDataTests). ARC_AREA_FIDGET_CAPTURE (a path prefix) saves views.
    private async Task RunAreaTimedFidgetSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is null || _readyArea is null)
        { GD.Print("ARC-COMBAT-3979 native-smoke fidget SKIP (needs --hero, an area session and its combat host)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-3979 fidget smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_FIDGET_SMOKE_FAILED");
        }
        var aiBefore = _aiForSmoke;
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true;
        _aiForSmoke = true;
        var capture = System.Environment.GetEnvironmentVariable("ARC_AREA_FIDGET_CAPTURE");
        async Task Settle(int frames)
        {
            for (var i = 0; i < frames; i++)
            {
                TickAreaClock(_talkSmokeHostMs += 50);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                SyncAreaInventory(); FlushSpellLog(null); ProcessAreaAi(); ProcessHeroKnockdown();
            }
        }
        // The saved views leave the diagnostic panel out.
        async Task Shot(string name)
        {
            if (capture is not { Length: > 0 }) return;
            var hudShown = _hud?.Visible ?? false;
            if (_hud is not null) _hud.Visible = false;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudShown;
            Require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
        }
        try
        {
            for (long until = 0; (AreaAiHostNow() is null || SpellCasterNow() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(AreaAiHostNow() is not null && SpellCasterNow() is not null, "the AI host and the cast host are built");
            await Settle(10);
            var host = AreaAiHostNow()!;
            bool Running(string who) => session.QueryGoals().RunsOf(who).Any(r => r.Bottom.Goal == GoalType.Fidget);

            // The event's own path, asked until it picks a wanted critter (the runs it gives the others are ended again).
            bool Pick(string wanted)
            {
                var chain = new AreaTimedFidget();
                for (var i = 0; i < 80 && TimedFidgetCells() is { } cells; i++)
                {
                    var result = host.TimedFidget(cells, chain);
                    if (result.Picked is null) return false;
                    if (result.Started && result.Picked == wanted) return true;
                    if (result.Started) host.InterruptForTalk(result.Picked);
                }
                return false;
            }

            // An NPC's play. Human stand arts have one frame, so the hero is put beside a living critter whose stand art animates (the monsters').
            var area = _readyArea!;
            var animated = host.Scene.Npcs.Where(n => !session.QueryNpcDead(n.Entity) && n.Row.WorldX is not null && FidgetStandClip(n.Entity) is { Frames: > 2 })
                .OrderBy(n => n.Entity, StringComparer.Ordinal).ToArray();
            var npcDrawn = false;
            // Some monsters beside the hero attack at once (an attack interrupts the fidget), so each is tried until one plays a drawn stand frame.
            foreach (var near in animated)
            {
                if (_worldActor.Session is not AreaGridSession grid) break;
                var at = LiveWorldCell(near.Row);
                var place = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
                try { AreaSmokePlace(place, AreaSmokeStandable(place, new(checked((int)(at.X - grid.Chart.OriginX)), checked((int)(at.Y - grid.Chart.OriginY))), 7)); }
                catch (InvalidOperationException) { continue; }
                PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                await Settle(1);
                host = AreaAiHostNow()!;
                if (!Pick(near.Entity)) continue;
                var drawnBefore = _timedFidgetFrames.Count;
                // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
                for (var i = 0; i < 300 && Running(near.Entity) && !npcDrawn; i++)
                {
                    await Settle(1);
                    npcDrawn = _timedFidgetFrames.Count > drawnBefore;
                }
                if (!npcDrawn) continue;
                await Shot("npc");
                break;
            }
            if (!npcDrawn) { GD.Print($"ARC-COMBAT-3979 native-smoke fidget NONE (no living critter with an animated stand art drew a stand frame; {animated.Length} on the window)"); return; }

            // A Wine drinker hero: the stunned art.
            SpellCasterNow()!.CastByScript(null, TimedFidgetRules.WineSpell, SessionSpellCaster.Hero, free: true, unresistable: true);
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            for (var i = 0; i < 60 && !Arcanum.Simulation.Magic.SpellRunRules.UnderInfluence(session.QuerySpellRuns(), AiSchedulerRules.Pc, TimedFidgetRules.WineSpell); i++) await Settle(1);
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            for (var i = 0; i < 300 && host.Scene.Npcs.Select(n => n.Entity).Append(AiSchedulerRules.Pc).Any(Running); i++) await Settle(1);
            var stunnedDrawn = false;
            if (Pick(AiSchedulerRules.Pc))
                // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
                for (var i = 0; i < 100 && !stunnedDrawn; i++)
                {
                    await Settle(1);
                    stunnedDrawn = _worldActor.DownPose is { Action: Arcanum.World.ActorDiagnosticAction.Stunned };
                }
            Require(stunnedDrawn, "the Wine drinker hero is drawn in the stunned pose");
            await Shot("hero");
            GD.Print($"ARC-COMBAT-3979 native-smoke fidget PASS drawn={_timedFidgetFrames.Count}");
        }
        finally
        {
            _aiForSmoke = aiBefore; _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }
}
