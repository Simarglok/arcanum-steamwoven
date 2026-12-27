using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    private const int DisintegrateSpell = 34;

    /// <summary>
    /// ARC-MAGIC-5821 native observation (stage "disintegrate", only when named, map mode with --hero, AI on; it destroys an NPC of the map): the hero's own run of Disintegrate of the module's record, started free
    /// through the session and begun through the cast host, on a living NPC of the map that holds things. The damage kills it (experience and the kill count as at any kill), its body lies while the eye candy plays, the pool of blood comes with
    /// the end of the fall, and at the end of the eye candy the body goes: destroyed in the session, drawn and picked no more, its things neither on the ground nor with the hero, the pool still there. A capture in the middle holds the
    /// eye candy with goal 32 under it. <c>ARC_DISINTEGRATE_CAPTURE</c> names a path prefix for the three pictures of the composite (-before, -during, -after).
    /// </summary>
    private async Task RunAreaDisintegrateSmokeAsync(TerrainLoadResult? mapMode = null)
    {
        const string stage = "ARC-MAGIC-5821 native-smoke disintegrate";
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is null || _readyArea is not { } area)
        { GD.Print($"{stage} SKIP (needs --hero, an area session and its combat host)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-MAGIC-5821 disintegrate smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_DISINTEGRATE_SMOKE_FAILED");
        }
        for (long until = 0; (SpellRecordsNow() is null || ExtraArt() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Require(SpellRecordsNow() is not null, "spell data " + _spellData?.Status + " " + _spellData?.Detail);
        var record = SpellRecordsNow()![DisintegrateSpell]!;
        var map = mapMode is { Area: { } loaded, AreaStepSnapshot: { } mapSteps } ? new AreaMapRuntime(loaded.Snapshot, mapSteps, loaded.Plan.Chart) : _areaTransitions!.Current;
        var mapId = new SessionMapId(map.RuntimeMap);
        var inventory = _inventoryHost!.Maps.Single(m => m.RuntimeMap == map.RuntimeMap);
        var commands = area.Plan.Commands.Where(c => c.Identity is not null).ToDictionary(c => c.Identity!.Value);
        // The holder with the most things first: what is lost is what the stage is about.
        var candidates = session.QueryMapInventory(mapId)!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (Holder: h, Row: inventory.Row(h.Entity), Items: session.QueryHolderItems(h.Entity) ?? [], Build: _combatHost.Build(session, map.RuntimeMap, h.Entity)))
            .Where(c => c.Items.Count > 0 && c.Build.Combat is not null && commands.ContainsKey(c.Row.Key) && !_canvas!.AreaHiddenOf(commands[c.Row.Key]) && c.Row.Scope == AreaScope.Core)
            .OrderByDescending(c => c.Items.Count).ThenBy(c => c.Holder.Entity, StringComparer.Ordinal).ToArray();
        var capture = System.Environment.GetEnvironmentVariable("ARC_DISINTEGRATE_CAPTURE");
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime; var scaled = false;
        var heroBefore = session.QueryHeroLife()!.Record.State; var hudVisible = _hud?.Visible ?? true;
        var willpowerBefore = session.QueryHeroStoredStat(SpellResistanceRules.Willpower);
        try
        {
            _worldFocusSimulationForSelfTest = true;
            _aiForSmoke = true;
            _worldFocused = true;
            SelectSimulatedPadForSelfTest();
            for (long until = 0; (SpellCasterNow() is null || AreaAiHostNow() is null) && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(SpellCasterNow() is not null && AreaAiHostNow() is not null, "the cast host and the AI host");
            _areaSmokeTime *= 20; scaled = true; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            void Frame()
            {
                _areaSmokeTime++;
                SpellSmokeTick();
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                SyncAreaInventory(); // the hidden set and the pools of blood, which the game loop syncs each frame
            }
            // A creature that is off, not drawn or invulnerable is no target of the spell, as a click on it would say.
            bool Fit(string id) => _spellCastMap?.Object(id) is { } facts
                && (facts.ObjectFlags & (SpellTargetObject.Destroyed | SpellTargetObject.Off | SpellTargetObject.DontDraw | SpellTargetObject.Invulnerable)) == 0;
            var targets = candidates.Where(c => Fit(c.Holder.Entity)).ToArray();
            var target = targets.FirstOrDefault(); CellCoord? start = null;
            foreach (var candidate in targets.Take(24))
            {
                var cell = map.Chart.ToChart(new(candidate.Row.WorldX!.Value, candidate.Row.WorldY!.Value));
                if (await AreaSmokeFightableStartAsync(map, commands[candidate.Row.Key], cell, 6, 4, false) is not { } beside) continue;
                // A few frames with the hero beside it: a creature the map's own scripts take away then (prototype 17092 of the crash site) is no target.
                AreaSmokePlace(map, beside);
                _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                PublishWorldSelection();
                for (var f = 0; f < 8; f++) Frame();
                if (!Fit(candidate.Holder.Entity)) continue;
                (target, start) = (candidate, beside);
                break;
            }
            if (start is null) { GD.Print($"{stage} NO-TARGET map={map.RuntimeMap} targets={targets.Length} of {candidates.Length}"); return; }
            var entity = target.Holder.Entity;
            var npc = target.Build.Combat!.Target;
            var things = target.Items.Select(i => i.Entity).ToArray();
            var caster = SpellCasterNow()!;
            async Task Picture(string name)
            {
                if (string.IsNullOrWhiteSpace(capture)) return;
                if (_hud is not null) _hud.Visible = false;
                for (var f = 0; f < 2; f++) { Frame(); await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); }
                using var image = GetViewport().GetTexture().GetImage();
                Require(image.SavePng($"{capture}-{name}.png") == Error.Ok, "the capture was saved");
            }
            bool Drawn() => !_canvas!.AreaHiddenOf(commands[target.Row.Key]);
            SessionBloodPool? Pool() => session.QueryBloodPools(mapId).FirstOrDefault(p => p.Critter == entity);
            GD.Print($"ARC-MAGIC-5821 disintegrate target={entity} prototype={target.Row.PrototypeNumber} things={things.Length} targets={targets.Length} of {candidates.Length}");
            Require(Drawn(), $"the target is drawn before the cast");
            await Picture("before");

            // The spell asks for willpower 18 (rank 5), which the stage's level 1 hero has not.
            Require(session.WriteHeroStat(session.Version, SpellResistanceRules.Willpower, 18).Disposition == GameSessionDisposition.Changed, "the hero gets the willpower the spell asks for");
            var experience = session.QueryHeroExperience()?.Experience;
            var hero = caster.Facts(SessionSpellCaster.Hero)!;
            var at = caster.Facts(entity);
            Require(at is not null, "the cast map finds the target");
            var started = session.StartSpellRun(session.Version, new(new(DisintegrateSpell, hero, hero, at!, at!.Location, ParentIsLocalPlayer: true), Free: true), record.Run, caster.InvocationWorld(), session.SpellRolls);
            Require(started.Disposition == GameSessionDisposition.Changed && started.Creation?.Run is not null, $"the run starts: {started.Failure} {started.Creation?.Status} {started.Creation?.Check}");
            var run = started.Creation!.Run!.Id;
            Require(caster.Act(new(SessionSpellRunActionKind.Begin, run)).Disposition == GameSessionDisposition.Changed, "the BEGIN runs");
            FlushSpellLog(null);
            GD.Print($"ARC-MAGIC-5821 disintegrate run={run} spell-flags caster=0x{hero.SpellFlags:X} target=0x{at.SpellFlags:X} state={session.QuerySpellRuns()[run]?.Action}/{session.QuerySpellRuns()[run]?.Flags}");
            Require(session.QueryLife(npc).View?.Status.IsDead == true, "the damage killed the target: " + string.Join(" ", caster.Log.TakeLast(20).Select(e => $"{e.Kind}:{e.Value}:{e.Object}:{e.Detail}")));
            var gained = session.QueryHeroExperience()?.Experience - experience;
            var overlay = session.QueryGoals().RunsOf(entity).SingleOrDefault(r => r.Bottom.Goal == GoalType.DestroyObject);
            Require(overlay is { Top.Goal: GoalType.EyeCandyCallback }, "the eye candy plays with goal 32 under it");

            var frames = 0; var during = false; var poolAt = -1; var hiddenFrames = 0;
            // frames: the effect's length counted in the stage's own steps of 50 ms
            for (; frames < 120 && !AreaUseScriptHost.Destroyed(session, map.RuntimeMap, entity); frames++)
            {
                Frame();
                if ((session.QueryObjectFlags(entity).Object(0) & AreaBodyStyleRules.DontDraw) != 0 && !AreaUseScriptHost.Destroyed(session, map.RuntimeMap, entity)) hiddenFrames++;
                if (poolAt < 0 && Pool() is not null) poolAt = frames;
                if (frames != 16) continue;
                Require(ShownEyeCandyHost?.Shown().Any(o => o.Owner == entity && o.Eye.Tag == run) == true, "the effect shows on the target");
                Require(Drawn(), "the body lies there while the effect plays");
                // The death leaves the run that killed alone (0x459740), so its CALLBACK hides the body at the action frame, the effect's last (ARC-MAGIC-6274).
                Require(hiddenFrames == 0 && session.QuerySpellRuns()[run] is not null, $"the run waits for the action frame: hidden for {hiddenFrames} frames, run {session.QuerySpellRuns()[run]?.Action}");
                var snapshot = session.Capture();
                var saved = snapshot.Goals.Runs.SingleOrDefault(r => r.Owner == entity && r.Bottom.Goal == GoalType.DestroyObject);
                Require(saved?.Top.EyeCandy?.Tag == run && snapshot.Spells.Runs.Any(r => r.Id == run), "a save in the middle keeps the destroy and the spell run that waits for the action frame");
                await Picture("during");
                during = true;
            }
            Require(hiddenFrames <= 1, $"the body is hidden with the effect's last frame, not before it: {hiddenFrames} of {frames} frames");
            Require(session.QuerySpellRuns()[run] is null && caster.Log.Any(e => e.Run == run && e.Object == entity && e.Kind == SpellCastEventKind.ObjectFlagWritten), "the action frame ran the CALLBACK, which hid the body and ended the run");
            Require(during, $"the effect lasted past its middle ({frames} frames)");
            Require(AreaUseScriptHost.Destroyed(session, map.RuntimeMap, entity), $"the target was destroyed within {frames} frames of 50 ms");
            for (var f = 0; f < 6; f++) Frame();
            Require(!Drawn() && AreaObjectAtScreen(GetViewport().GetMousePosition()) != target.Row.Key, "its body is neither drawn nor picked");
            Require(AreaAiHostNow()!.Scene.Npcs.All(n => n.Entity != entity) || !session.QueryGoals().RunsOf(entity).Any(), "nothing of it runs");
            var lying = things.Where(item => session.QueryDroppedItem(item) is not null || session.QueryPlacedItems().Any(p => p.Entity == item)).ToArray();
            var expected = things.Where(item => inventory.Seed.Items.Any(i => i.Entity == item && i.Facts is { Invulnerable: true })).ToArray();
            Require(lying.ToHashSet().SetEquals(expected), $"only invulnerable things lie on the ground: {string.Join(",", lying)} of {things.Length}");
            await Picture("after");
            GD.Print("ARC-MAGIC-5821 native-smoke disintegrate PASS " + System.Text.Json.JsonSerializer.Serialize(new { map.RuntimeMap, Target = target.Row.PrototypeNumber, Things = things.Length, Kept = lying.Length, Experience = gained, DestroyedAfterMs = frames * 50, HiddenFrames = hiddenFrames,
                PoolAfterMs = poolAt < 0 ? (int?)null : poolAt * 50, PoolStays = Pool() is not null, Parity = "NOT_VERIFIED (rules read in the original executable; no original-runtime run)" }));
        }
        finally
        {
            // The other stages of the process find the hero, the clock, the pad and the AI as they were; the target and its things are gone for good.
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            if (scaled) _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            if (willpowerBefore is { } will) session.WriteHeroStat(session.Version, SpellResistanceRules.Willpower, will);
            RestoreHeroForSmoke(session, heroBefore);
            if (_hud is not null) _hud.Visible = hudVisible;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            PublishWorldSelection();
            CalmNpcsForSmoke(session, candidates.Select(c => c.Holder.Entity));
        }
    }
}
