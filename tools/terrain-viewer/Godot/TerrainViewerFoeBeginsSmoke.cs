using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Native observation (ARC_AREA_MAP_SMOKE_ONLY=foe-begins, map mode with --hero, the Crash Site cave): the AI and the turn-based setting on, the hero a few cells from a monstrous NPC that sees him. The NPC is told of
    // the hero's attack, so it goes over to the fight; nobody presses R. The round is on in the frames that follow, the NPC is the first actor, it has not moved and the hero has not been struck; then its first turn plays
    // (it walks up or bites). The NPC, the hero and the settings are restored.
    private Task RunAreaFoeBeginsSmokeAsync(TerrainLoadResult? mapMode = null)
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is null || _readyArea is not { } area) return Task.CompletedTask;
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("foe-begins smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_FOE_BEGINS_SMOKE_FAILED");
        }
        var map = mapMode is { Area: { } loaded, AreaStepSnapshot: { } mapSteps }
            ? new AreaMapRuntime(loaded.Snapshot, mapSteps, loaded.Plan.Chart) : _areaTransitions!.Current;
        var inventory = _inventoryHost!.Maps.Single(m => m.RuntimeMap == map.RuntimeMap);
        var commands = area.Plan.Commands.Where(c => c.Identity is not null).ToDictionary(c => c.Identity!.Value);
        var candidates = session.QueryMapInventory(new(map.RuntimeMap))!.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (Holder: h, Row: inventory.Row(h.Entity), Build: _combatHost.Build(session, map.RuntimeMap, h.Entity)))
            .Where(c => c.Build.Combat is { Monstrous: true } && commands.ContainsKey(c.Row.Key) && c.Row.Scope == AreaScope.Core)
            .OrderBy(c => LifeRules.MaxHitPoints(c.Build.Combat!.Facts, 0)).ThenBy(c => c.Holder.Entity, StringComparer.Ordinal).ToArray();
        ForgetNpcPlacesForSmoke(session, map.RuntimeMap);
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        var setting = _turnBasedSetting;
        var heroBefore = session.QueryHeroLife()!.Record.State;
        SessionLifeTarget? npcLife = null;
        _worldFocusSimulationForSelfTest = true;
        _aiForSmoke = true;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            if (HeroInCombatMode) ToggleCombatMode();
            _turnBasedSetting = false; _roundLog.Clear();
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            var hostMs = 33_000_000L;
            TickAreaClock(hostMs);
            void Frame()
            {
                _areaSmokeTime++;
                TickAreaClock(hostMs += 50);
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            // The map's first ticks move some NPCs (a script's placing), so they pass before one is chosen where it stands.
            Require(AreaAiHostNow() is not null, "the AI host is built");
            for (var i = 0; i < 40; i++) Frame();
            // The first NPC (weakest first) the hero sees by the game's own sight from a standable cell 3 to 6 cells away.
            var target = candidates.FirstOrDefault(); CellCoord? start = null;
            foreach (var (candidate, dx, dy) in candidates.Take(24).SelectMany(c => new[] { (4, 0), (-4, 0), (0, 4), (0, -4), (3, 3), (-3, -3) }.Select(d => (c, d.Item1, d.Item2))))
            {
                if (AreaAiHostNow()!.Tile(candidate.Holder.Entity) is not { } live || !AreaAiHostNow()!.Active(candidate.Holder.Entity)) continue;
                var at = map.Chart.ToChart(new(live.X, live.Y));
                var near = new CellCoord(at.X + dx, at.Y + dy);
                if (!map.Chart.Contains(near)) continue;
                CellCoord cell;
                try { cell = AreaSmokeStandable(map, near, 1); } catch (InvalidOperationException) { continue; }
                if (Math.Max(Math.Abs(cell.X - at.X), Math.Abs(cell.Y - at.Y)) is < 3 or > 6) continue;
                AreaSmokePlace(map, cell);
                if (AreaAiHostNow()?.SeeToward(AiSchedulerRules.Pc, candidate.Holder.Entity).Excess != 0) continue;
                (target, start) = (candidate, cell);
                break;
            }
            if (start is null) { GD.Print($"foe-begins native-smoke NO-TARGET map={map.RuntimeMap}"); return Task.CompletedTask; }
            var entity = target.Holder.Entity;
            var critter = SessionCombatant.Critter(entity);
            npcLife = target.Build.Combat!.Target;
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            PublishWorldSelection();
            var host = AreaAiHostNow();
            Require(host is not null, "the AI host is built");
            var key = new InputEventKey { Keycode = Key.Space, PhysicalKeycode = Key.Space, Pressed = true };
            InputWorld(key); InputWorld(new InputEventKey { Keycode = Key.Space, PhysicalKeycode = Key.Space });
            Require(_turnBasedSetting && session.QueryCombatRound() is null, "Space turned the setting on, no fight yet: " + _turnBasedNotice);
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            var stood = host!.Scene.Npcs.ToDictionary(n => n.Entity, n => host.Tile(n.Entity), StringComparer.Ordinal);
            var damage = session.QueryHeroLife()!.Record.State.HitPointDamage;
            host.HeroAttacked(entity);
            var danger = session.QueryDanger(entity);
            Require(danger.State == DangerState.CombatFocus && danger.Focus == SessionCombatant.Hero, $"the NPC means to attack the hero: {danger.State}");
            Require(!HeroInCombatMode, "nobody is in the fight before the frame");
            var frames = 0;
            for (; frames < 4 && session.QueryCombatRound() is null; frames++) Frame();
            Require(session.QueryCombatRound() is not null && HeroInCombatMode, $"the round is on after {frames} frames: {host.TraceOf(entity)?.Perform} {host.TraceOf(entity)?.Reaction}; rules {session.Rules.Name}, sight {host.SeeToward(AiSchedulerRules.Pc, entity)}, hero {host.Tile(AiSchedulerRules.Pc)}, foe {host.Tile(entity)}, active {host.Active(entity)}, prowls {host.Find(entity)?.Concealed}, hidden {host.Find(entity)?.DontDraw}, stood {stood.GetValueOrDefault(entity)}");
            // The attack's noise may bring another foe over before the victim itself: the first actor is whoever of them went over first.
            var actor = session.QueryCombatRound()!.Actor;
            Require(!_roundLog.Any(e => e.Kind == SessionCombatEventKind.SubturnEnded), "nobody had a turn before");
            Require(actor.Entity is { } first && session.QueryDanger(first) is { State: DangerState.CombatFocus, Focus: { IsHero: true } } && host.SeeToward(AiSchedulerRules.Pc, first).Excess == 0,
                $"the first actor is a foe of the hero in his sight: {actor}, victim {entity}");
            var foe = actor.Entity!;
            Require(session.QueryCombatRound()!.Participants.Contains(critter), "the victim takes part");
            Require(session.QueryHeroLife()!.Record.State.HitPointDamage == damage && host.TraceOf(foe)?.Hit is null, "the hero has not been struck");
            Require(host.Tile(foe) == stood.GetValueOrDefault(foe), $"it has not walked before the round: {stood.GetValueOrDefault(foe)} -> {host.Tile(foe)}");
            var acted = false;
            for (var i = 0; i < 400 && !acted; i++) { Frame(); acted = host.Tile(foe) != stood.GetValueOrDefault(foe) || host.TraceOf(foe)?.Hit is not null; }
            Require(acted, $"it plays its first turn: {host.TraceOf(foe)?.Perform} {host.TraceOf(foe)?.Step}");
            GD.Print("foe-begins native-smoke PASS " + System.Text.Json.JsonSerializer.Serialize(new { map.RuntimeMap, Target = target.Row.PrototypeNumber, Frames = frames, VictimFirst = foe == entity,
                Participants = session.QueryCombatRound()?.Participants.Count }));
        }
        finally
        {
            if (session.QueryCombatRound() is not null) session.EndCombatRound(session.Version);
            _turnBasedSetting = setting;
            if (HeroInCombatMode) session.SetCombatMode(session.Version, SessionCombatant.Hero, false, SessionCombatModeContext.RealTime);
            CancelAreaAttack(null);
            if (npcLife is { } life && session.QueryLife(life).View?.Status is { } now && (now.IsDead || now.HitPoints < now.MaxHitPoints))
                session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            RestoreHeroForSmoke(session, heroBefore);
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            PublishWorldSelection();
        }
        return Task.CompletedTask;
    }
}
