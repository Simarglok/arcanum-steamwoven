using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Goals;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    private string? _timedFidgetNpc;
    // ARC-COMBAT-3979 native observation (stage "fidget", only when named, map mode with --hero, AI on, the start map): the chain arms by itself and its event falls due within the first 4 s
    // of real time, an NPC picked plays its stand frames and stands again, and a Wine drinker hero picked shows the stunned art. ARC_AREA_FIDGET_CAPTURE (a path prefix) saves views.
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
        // The saved views leave the diagnostic panel out; the critter's tile is printed as a screen point.
        async Task Shot(string name, string of)
        {
            if (capture is not { Length: > 0 }) return;
            var hudShown = _hud?.Visible ?? false;
            if (_hud is not null) _hud.Visible = false;
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            if (_hud is not null) _hud.Visible = hudShown;
            Require(image is not null && image.SavePng($"{capture}-{name}.png") == Error.Ok, "the view was not saved: " + name);
            if (AreaAiHostNow()?.Tile(of) is not { } tile || _readyArea is not { } shownArea) return;
            var centre = AreaCellPicking.Center(new((int)(tile.X - shownArea.Plan.Chart.OriginX), (int)(tile.Y - shownArea.Plan.Chart.OriginY)));
            var screen = _canvas!.GetGlobalTransformWithCanvas() * new Vector2((float)centre.X, (float)centre.Y);
            GD.Print($"ARC-COMBAT-3979 fidget shot={name} tile-on-screen={(int)screen.X},{(int)screen.Y}");
        }
        try
        {
            for (long until = 0; (AreaAiHostNow() is null || SpellCasterNow() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(AreaAiHostNow() is not null && SpellCasterNow() is not null, "the AI host and the cast host are built");
            await Settle(10);
            await ObserveAutoAnimatorFidgetAsync(session, Settle, Shot, Require);
            // 1. The chain's own event: armed by the frames, due 4 s of real time later.
            var events = _timedFidget.Events;
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            for (var i = 0; i < 100 && _timedFidget.Events == events; i++) await Settle(1);
            Require(_timedFidget.Listed > 0, $"the chain's event fell due and listed (events {_timedFidget.Events}, ended {_timedFidget.Ended}, pending {session.QueryRealStep(SessionRealStep.Fidget)})");
            var host = AreaAiHostNow()!;
            bool Running(string who) => session.QueryGoals().RunsOf(who).Any(r => r.Bottom.Goal == GoalType.Fidget);
            string[] Holders() => host.Scene.Npcs.Select(n => n.Entity).Append(AiSchedulerRules.Pc).Where(Running).ToArray();
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            for (var i = 0; i < 200 && Holders().Length > 0; i++) await Settle(1);

            // The event's own path, asked until it picks a wanted critter (the runs it gives the others are ended again).
            AreaTimedFidgetResult? PickUntil(Func<string, bool> wanted)
            {
                var chain = new AreaTimedFidget();
                for (var i = 0; i < 80 && TimedFidgetCells() is { } cells; i++)
                {
                    var result = host.TimedFidget(cells, chain);
                    if (result.Picked is null) { GD.Print("ARC-COMBAT-3979 fidget candidates=0"); return null; }
                    if (result.Started && wanted(result.Picked)) return result;
                    if (result.Started) host.InterruptForTalk(result.Picked);
                }
                return null;
            }

            // 2. An NPC's play. Human stand arts have one frame, so the hero is put beside a living critter whose stand art animates (the monsters').
            var area = _readyArea!;
            var animated = host.Scene.Npcs.Where(n => !session.QueryNpcDead(n.Entity) && n.Row.WorldX is not null)
                .Select(n => (n.Entity, n.Row, Clip: FidgetStandClip(n.Entity)))
                .Where(n => n.Clip is { Frames: > 2 }).OrderBy(n => n.Entity, StringComparer.Ordinal).ToArray();
            GD.Print($"ARC-COMBAT-3979 fidget animated-stand npcs={animated.Length} of {host.Scene.Npcs.Count}");
            // Some monsters beside the hero attack before their play is over (an attack interrupts the fidget), so each is tried until one plays to its last frame.
            var played = new SortedSet<int>();
            foreach (var near in animated)
            {
                if (_worldActor.Session is not AreaGridSession grid) break;
                var at = LiveWorldCell(near.Row);
                var place = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
                try { AreaSmokePlace(place, AreaSmokeStandable(place, new(checked((int)(at.X - grid.Chart.OriginX)), checked((int)(at.Y - grid.Chart.OriginY))), 7)); }
                catch (InvalidOperationException) { continue; }
                PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                // A few frames only: the monsters take their heartbeat soon, and a fighting critter is no candidate.
                await Settle(1);
                host = AreaAiHostNow()!;
                if (PickUntil(id => id == near.Entity) is not { } picked) continue;
                var npc = near.Entity;
                var clip = FidgetStandClip(npc)!.Value;
                GD.Print($"ARC-COMBAT-3979 fidget npc={npc} frames={clip.Frames} fps={clip.FramesPerSecond} candidates={picked.Candidates.Count}");
                var drawnBefore = _timedFidgetFrames.Count;
                var shown = new SortedSet<int> { 0 };
                await Shot($"npc-{npc[^4..]}-0", npc);
                // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
                for (var i = 0; i < 300 && Running(npc); i++)
                {
                    await Settle(1);
                    if (host.ArtOf(npc) is { Animation: 0 } art && shown.Add(art.Frame)) await Shot($"npc-{npc[^4..]}-{art.Frame}", npc);
                }
                Require(!Running(npc) && host.ArtOf(npc) is null, "the play ended and the NPC stands again");
                GD.Print($"ARC-COMBAT-3979 fidget npc={npc} shown={string.Join(",", shown)}");
                if (shown.Max != clip.Frames - 1) continue;
                Require(_timedFidgetFrames.Count > drawnBefore, "the stand frames were drawn");
                played = shown; _timedFidgetNpc = npc; break;
            }
            if (played.Count == 0) { GD.Print($"ARC-COMBAT-3979 native-smoke fidget NONE (no living critter with an animated stand art played it to the end; {animated.Length} on the window)"); return; }

            // ARC-COMBAT-4061: the same critter entering combat mode holds a fidget run at once, and leaving combat mode ends it. A calm critter's own heartbeat leaves combat mode within a few
            // synthetic frames, so the loop is asked of an auto-animating critter below.
            var fighter = _timedFidgetNpc!;
            host = AreaAiHostNow()!;
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            for (var i = 0; i < 200 && session.QueryGoals().RunsOf(fighter).Length > 0; i++) await Settle(1);
            host.InterruptLowerAnimations(fighter);
            Require(host.EnterCombatMode(fighter)?.InCombatMode == true, "the critter entered combat mode");
            Require(Running(fighter), "the entry gave it a held fidget run: " + string.Join(",", session.QueryGoals().RunsOf(fighter).Select(r => $"{r.Bottom.Goal}")));
            host.LeaveCombatMode(fighter);
            Require(!Running(fighter), "leaving combat mode ended the held run");
            await Settle(2);
            GD.Print($"ARC-COMBAT-4061 fidget combat npc={fighter} held-at-entry=True ended-at-leave=True");

            // 3. A Wine drinker hero: the stunned art.
            var wine = SpellCasterNow()!.CastByScript(null, TimedFidgetRules.WineSpell, SessionSpellCaster.Hero, free: true, unresistable: true);
            GD.Print($"ARC-COMBAT-3979 fidget wine outcome={wine.Outcome}");
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            for (var i = 0; i < 60 && !Arcanum.Simulation.Magic.SpellRunRules.UnderInfluence(session.QuerySpellRuns(), AiSchedulerRules.Pc, TimedFidgetRules.WineSpell); i++) await Settle(1);
            Require(Arcanum.Simulation.Magic.SpellRunRules.UnderInfluence(session.QuerySpellRuns(), AiSchedulerRules.Pc, TimedFidgetRules.WineSpell), "the hero is under the Wine run");
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            for (var i = 0; i < 300 && Holders().Length > 0; i++) await Settle(1);
            await Shot("hero-before", AiSchedulerRules.Pc);
            var heroSounds = _heroFidgetSounds;
            var heroPick = PickUntil(id => id == AiSchedulerRules.Pc);
            Require(heroPick is { UnderWine: true }, $"the hero was picked under the Wine run: {heroPick}");
            var stunned = new SortedSet<int>();
            // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
            for (var i = 0; i < 300 && Running(AiSchedulerRules.Pc); i++)
            {
                await Settle(1);
                if (host.ArtOf(AiSchedulerRules.Pc) is { Animation: AiExecutorRules.StunAnimation } art && stunned.Add(art.Frame))
                {
                    Require(_worldActor.DownPose is { Action: Arcanum.World.ActorDiagnosticAction.Stunned }, "the hero is drawn in the stunned pose");
                    await Shot($"hero-{art.Frame}", AiSchedulerRules.Pc);
                }
            }
            Require(!Running(AiSchedulerRules.Pc) && host.ArtOf(AiSchedulerRules.Pc) is null, "the hero's play ended and it stands again");
            Require(stunned.Count > 2, "the hero's stunned frames showed: " + string.Join(",", stunned));
            // ARC-COMBAT-4060: the step leaving frame 1 asked for the hero's fidget sound, its race and gender's base + 3.
            var sounded = session.QueryHero()!;
            var expected = Arcanum.Simulation.Sound.SoundCueRules.PcSoundBase(sounded.Race, sounded.Gender) + (int)Arcanum.Simulation.Sound.CritterSoundAction.Fidget;
            Require(_heroFidgetSounds > heroSounds && _heroFidgetSoundId == expected,
                $"the hero's fidget asked for sound {expected} (asked {_heroFidgetSounds - heroSounds}, last {_heroFidgetSoundId})");
            await Settle(4);
            Require(_worldActor.DownPose is null, "the hero is drawn standing again");
            await ObserveSavedFidgetAsync(PickUntil, Settle, Require);
            GD.Print("ARC-COMBAT-3979 native-smoke fidget PASS " + System.Text.Json.JsonSerializer.Serialize(new
            {
                events = _timedFidget.Events, starts = _timedFidgetStarts, sounds = _timedFidgetSounds, npcFrames = played, heroStunFrames = stunned,
                heroSounds = _heroFidgetSounds - heroSounds, heroSoundId = _heroFidgetSoundId,
                heroStandFrames = _worldActor.Profile.Idle.FramesPerGroup, drawn = _timedFidgetFrames.Count,
            }));
        }
        finally
        {
            _aiForSmoke = aiBefore; _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused;
            if (!aiBefore) { RetireAiHost(); _aiHostStamp = null; }
        }
    }

    // ARC-COMBAT-4099 (ATB34, SV2): the hero's next fidget under the Wine run is saved in the middle of its play (F7) and loaded (F8): the loaded session holds that run alone, the host built for it
    // shows the stunned art the save was made in, and the play goes on to its end. It replaces the session, so it is the smoke's last step.
    private async Task ObserveSavedFidgetAsync(Func<Func<string, bool>, AreaTimedFidgetResult?> pickUntil, Func<int, Task> settle, Action<bool, string> require)
    {
        const string pc = AiSchedulerRules.Pc;
        GoalRun[] Held() => _areaSession!.QueryGoals().RunsOf(pc).Where(r => r.Bottom.Goal == GoalType.Fidget).ToArray();
        var pick = pickUntil(id => id == pc);
        require(pick is { Started: true, UnderWine: true }, $"the hero was picked for the saved fidget: {pick}");
        // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
        for (var i = 0; i < 200 && Held() is [var run] && run.Bottom.FrameIndex < 2; i++) await settle(1);
        require(Held() is [{ Bottom.FrameIndex: >= 2 }], "the hero's fidget is in the middle of its play");
        var saved = Held()[0];
        var before = _areaSession;
        QuickKey(Key.F7);
        require(_quickSaveStatus?.StartsWith("F7 quick saved", StringComparison.Ordinal) == true, "F7 saved during the fidget: " + _quickSaveStatus);
        QuickKey(Key.F8);
        require(_areaSession is not null && !ReferenceEquals(before, _areaSession), "F8 loaded a new session: " + _quickSaveStatus);
        require(Held() is [var loaded] && loaded.Handle == saved.Handle && loaded.Bottom.FrameIndex == saved.Bottom.FrameIndex, "the load restored the saved fidget run");
        await settle(1);
        require(AreaAiHostNow()?.ArtOf(pc) is { Animation: AiExecutorRules.StunAnimation } art && art.Frame >= saved.Bottom.FrameIndex,
            $"the loaded host shows the saved fidget's art ({AreaAiHostNow()?.ArtOf(pc)}, saved frame {saved.Bottom.FrameIndex})");
        // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
        for (var i = 0; i < 300 && Held().Length > 0; i++) await settle(1);
        require(Held().Length == 0 && AreaAiHostNow()?.ArtOf(pc) is null, "the loaded fidget played to its end and the hero stands");
        GD.Print($"ARC-COMBAT-4099 fidget saved-and-loaded frame={saved.Bottom.FrameIndex}");
    }

    // ARC-COMBAT-4061 (ATB25, ATB26): the first auto-animating critter of the window whose stand art animates is put beside the hero and holds one fidget run that plays over and over. A window
    // without one says so (ARC_AREA_SECTOR 1695,1317 of the start map has four).
    private async Task ObserveAutoAnimatorFidgetAsync(GameSessionOwner session, Func<int, Task> settle, Func<string, string, Task> shot, Action<bool, string> require)
    {
        var host = AreaAiHostNow()!;
        var found = host.Scene.Npcs.Where(n => host.AutoAnimates(n.Entity) && !session.QueryNpcDead(n.Entity) && n.Row.WorldX is not null && FidgetStandClip(n.Entity) is { Frames: > 2 })
            .OrderBy(n => n.Entity, StringComparer.Ordinal).FirstOrDefault();
        if (found is null) { GD.Print("ARC-COMBAT-4061 fidget auto-animator NONE on this window"); return; }
        if (_worldActor.Session is not AreaGridSession grid || _readyArea is not { } area) return;
        var at = LiveWorldCell(found.Row);
        var place = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        AreaSmokePlace(place, AreaSmokeStandable(place, new(checked((int)(at.X - grid.Chart.OriginX)), checked((int)(at.Y - grid.Chart.OriginY))), 7));
        PublishWorldSelection(); _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
        await settle(4);
        host = AreaAiHostNow()!;
        var npc = found.Entity;
        GoalHandle? handle = null; int wraps = 0, last = 0; var shown = new SortedSet<int>();
        // frames: the synthetic world clock steps 50 ms per iteration, so the count bounds the simulated time.
        for (var i = 0; i < 400 && wraps < 2; i++)
        {
            var held = session.QueryGoals().RunsOf(npc).FirstOrDefault(r => r.Bottom.Goal == GoalType.Fidget)?.Handle;
            if (held != handle) { handle = held; wraps = 0; last = 0; }
            await settle(1);
            var frame = host.ArtOf(npc)?.Frame ?? 0;
            if (frame < last) wraps++;
            if (handle is not null && shown.Add(frame)) await shot($"auto-{frame}", npc);
            last = frame;
        }
        require(handle is not null && wraps >= 2, $"the auto-animator's held run played its stand art over twice (wraps {wraps}, frames {string.Join(",", shown)}, {host.TraceOf(npc)?.Step})");
        require(_timedFidgetFrames.Count > 0, "the auto-animator's stand frames were drawn");
        GD.Print($"ARC-COMBAT-4061 fidget auto-animator npc={npc} wraps={wraps} frames={string.Join(",", shown)}");
    }
}
