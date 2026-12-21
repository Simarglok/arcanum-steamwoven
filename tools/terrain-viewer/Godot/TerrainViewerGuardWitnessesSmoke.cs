using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    internal const string GuardWitnessesCode = "ARC-AI-2113";

    // ARC-AI-2113 (follow-up of ARC-AI-2084) native observation (stage "guard-witness", only when named, with --hero, on a whole map whose guards stand within 10 tiles of a portal, container or scenery): the viewer's own
    // chain of the guard witnesses (0x4AEE50). The hero stands beside such an object, in combat mode, and attacks it through the production click path (AreaObjectAttackClick). The first object (the sturdiest first)
    // whose blow leaves it whole and is heard by an awake guard or notify NPC is the observation: the viewer's ask (LastGuardWitnessesForSelfTest: the damage caller, the object, the hero as actor, mode 1 attempt, loud, at
    // least one witness), the witness's line as a text bubble over its head (the 2079 bubble, line range 4000-4099) and the witness's lowered reaction or attack event. ARC_GUARD_WITNESS_CAPTURE=PREFIX saves PREFIX-before.png and
    // PREFIX-after.png readbacks (the composite with English labels is made from them by hand and never committed). The stage ends with the object hurt; the game state half stays AreaAiGuardWitnessTests.
    private async Task RunAreaGuardWitnessSmokeAsync()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"{GuardWitnessesCode} guard-witness smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_GUARD_WITNESS_SMOKE_FAILED");
        }
        if (_areaSession is not { } session || session.QueryHero() is null || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid || ObjectTargets() is not { } targets)
        { GD.Print($"{GuardWitnessesCode} native-smoke guard-witness NONE map={_readyMapName} (needs --hero, an area session with its object targets)"); return; }
        var capture = System.Environment.GetEnvironmentVariable("ARC_GUARD_WITNESS_CAPTURE");
        async Task Capture(string name)
        {
            if (string.IsNullOrWhiteSpace(capture)) return;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using var image = GetViewport().GetTexture().GetImage();
            Require(image.SavePng($"{capture}-{name}.png") == Error.Ok, "capture saved");
        }
        var aiBefore = _aiForSmoke;
        _aiForSmoke = true; // the witnesses are the AI host's rule
        if (AreaAiHostNow() is null) { _aiForSmoke = aiBefore; GD.Print($"{GuardWitnessesCode} native-smoke guard-witness NONE map={_readyMapName} (no AI host)"); return; }
        var host = AreaAiHostNow()!;
        var barks = new List<(string Speaker, LoyaltyLines Lines, string? Listener)>();
        var previousBarks = host.AiBarks;
        host.AiBarks = (npc, lines, listener) => { barks.Add((npc, lines, listener)); previousBarks?.Invoke(npc, lines, listener); };
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var guards = area.Snapshot.Objects.Where(o => o.Type == 16 && o.WorldX is not null && o.EffectiveFields.Any(f => f.Slot == 85 && f.Presence == AreaPresence.Value && f.Number == 5)).ToArray();
        bool NearGuard(AreaObjectRecord o) => guards.Any(g => Math.Abs(g.WorldX!.Value - o.WorldX!.Value) <= 8 && Math.Abs(g.WorldY!.Value - o.WorldY!.Value) <= 8);
        var candidates = area.Snapshot.Objects.Where(o => o.Scope == AreaScope.Core && o.Type is 1 or 2 && o.WorldX is not null && NearGuard(o))
            .Select(o => targets.Target(session, o.Key, AreaTrapped))
            .Where(t => t is { Refusal: null, Object: { } obj } && !obj.Baseline.Invulnerable)
            .OrderByDescending(t => session.QueryObject(t!.Object!).HitPoints).ThenBy(t => t!.Entity, StringComparer.Ordinal).Take(24).ToArray();
        if (candidates.Length == 0) { host.AiBarks = previousBarks; _aiForSmoke = aiBefore; GD.Print($"{GuardWitnessesCode} native-smoke guard-witness NONE map={_readyMapName} (no door or container within 8 tiles of a guard; guards {guards.Length})"); return; }
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            if (InventoryOpen) EndInventory();
            var tried = 0;
            foreach (var target in candidates)
            {
                tried++;
                var row = target!.Row;
                var cell = map.Chart.ToChart(new(row.WorldX!.Value, row.WorldY!.Value));
                CellCoord stand;
                try { stand = AreaSmokeStandable(map, cell, 1); } catch (InvalidOperationException) { continue; }
                AreaSmokePlace(map, stand);
                if (!HeroInCombatMode) ToggleCombatMode();
                if (!HeroInCombatMode) continue;
                _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                PublishWorldSelection();
                _floaters?.Bubbles.Clear(); _lastGuardWitnessesForSelfTest = null; _lastGuardWitnessAskForSelfTest = null; barks.Clear();
                _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
                for (var i = 0; i < 20; i++) { _areaSmokeTime++; SmokeTickHeroRuns(); WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20)); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
                await Capture("before");
                if (!AreaObjectAttackClick(row.Key, false)) continue;
                AttackSettleForSelfTest();
                for (var frames = 0; frames < 600 && _lastGuardWitnessesForSelfTest is null && _attack is not null; frames++)
                {
                    _areaSmokeTime++; SmokeTickHeroRuns();
                    WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                }
                _areaSmokeTime = (_areaSmokeTime + 19) / 20;
                CancelAreaAttack(null);
                if (_lastGuardWitnessesForSelfTest is not { Witnesses: > 0, Mode: GuardWitnessMode.Attempt } ask)
                { GD.Print($"{GuardWitnessesCode} guard-witness candidate {target.Entity} no attempt witnessed: {_lastGuardWitnessesForSelfTest}"); continue; }
                Require(ask.Why == "damage" && ask.Entity == target.Entity && ask.Actor == AiSchedulerRules.Pc && ask.Loudness == Loudness.Loud, $"the ask of the blow: {ask}");
                for (var i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                var reports = _lastGuardWitnessAskForSelfTest?.Reports ?? [];
                var shouter = reports.FirstOrDefault(r => r.Shouted);
                Require(shouter is not null && shouter.ReactionLowered, $"an awake witness lowered its reaction and shouted: {string.Join(",", reports.Select(r => $"{r.Witness}:{r.ReactionLowered}:{r.Attacked}:{r.Shouted}"))}");
                Require(barks.Count(b => b.Speaker == shouter!.Witness && b.Lines == GuardWitnessRules.ShoutLines && b.Listener == AiSchedulerRules.Pc) == 1, $"the line callback got the witness as speaker, the shout range and the hero as listener: {string.Join(",", barks.Select(b => $"{b.Speaker}:{b.Lines}:{b.Listener}"))}");
                // The fixture's pin (the installed map and its first blow): the witness's reaction toward the hero stays above its hostile threshold after the -20, so no attack event follows (an awake witness of an attempt attacks only below it).
                Require(!shouter!.Attacked, "the witness of the attempt did not attack at its lowered reaction");
                var shouts = _floaters?.Bubbles.Bubbles.Where(b => b.Owner == shouter!.Witness && !string.IsNullOrWhiteSpace(b.Text)).ToArray() ?? [];
                Require(shouts.Length > 0, $"the shouting witness's line stands as a bubble over its head (witnesses {ask.Witnesses}, bubbles {_floaters?.Bubbles.Count})");
                await Capture("after");
                GD.Print("ARC-AI-2113 native-smoke guard-witness PASS " + System.Text.Json.JsonSerializer.Serialize(new { map = _readyMapName, Object = target.Entity, Proto = row.PrototypeNumber, ask.Witnesses, Shouter = shouts[0].Owner, Line = shouts[0].Text, Tried = tried, ShouterAt = _floaters?.BubbleAnchor?.Invoke(shouts[0].Owner)?.ToString(), HeroAt = _floaters?.BubbleAnchor?.Invoke(HeroFloater)?.ToString() }));
                return;
            }
            GD.Print($"{GuardWitnessesCode} native-smoke guard-witness NONE map={_readyMapName} (no blow of {tried} objects near a guard was witnessed as an attempt)");
        }
        finally
        {
            CancelAreaAttack(null);
            host.AiBarks = previousBarks;
            _aiForSmoke = aiBefore;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }
    }
}
