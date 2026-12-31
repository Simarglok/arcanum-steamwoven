using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // The random position of the frame the archer shoots in: its strike takes the first draws (hit location 15, technology failure 92, magick cancel 93, attack check 2, critical 87, dodge 94, dodge critical 95),
    // a plain hit for any archer with a skill of 2 or more. Another order of the draws needs another value.
    private const ulong NpcShotSeed = 123976;

    // ARC-DEV-282 native observation (stage "npc-shot", only when named, map mode with --hero), a stub since ARC-DEV-4550: an NPC of the map that wields a bow or firearm with a projectile art (a real archer of the
    // installed data, no lent weapon) and the hero five cells from it with a clear line; the NPC is told of the hero's attack and shoots through the viewer's own wiring, and the arrow is drawn in flight, strikes the hero (its rolls are pinned, NpcShotSeed) and sounds.
    // The rules of the shot (the hit and miss legs, the end scripts, the object blocker, the boomerang) are judged by the headless QuestScenarioNpcShotRealDataTests. NONE on a map with no such NPC.
    private async Task RunAreaNpcShotSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is null || _readyArea is not { } area || _inventoryHost is null
            || _worldActor.Session is not AreaGridSession grid)
        { GD.Print($"ARC-DEV-282 native-smoke npc-shot NONE map={_readyMapName} (no hero, combat values or attack map)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-DEV-282 npc-shot smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_NPC_SHOT_SMOKE_FAILED");
        }
        var runtime = CurrentAreaMap;
        if (_inventoryHost.Map(runtime) is not { } inventory) { GD.Print($"ARC-DEV-282 native-smoke npc-shot NONE map={_readyMapName} (no inventory)"); return; }
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var commands = area.Plan.Commands.Where(c => c.Identity is not null).ToDictionary(c => c.Identity!.Value);
        // The archers: free NPCs of the map whose worn weapon has a projectile art and reaches beyond one tile.
        var holders = session.QueryMapInventory(new(runtime))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free).ToArray();
        var archers = new List<(string Entity, AreaObjectRecord Row, AreaCombatTarget Target)>();
        foreach (var holder in holders)
        {
            if (inventory.Row(holder.Entity) is not { Scope: AreaScope.Core } row || !commands.ContainsKey(row.Key)) continue;
            var build = _combatHost.Build(session, runtime, holder.Entity);
            var worn = _combatHost.WornItems(session, runtime, holder.Entity);
            if (build.Combat is not { } combat || worn is null || !worn.TryGetValue(EquipmentSlot.Weapon, out var weapon) || weapon.MissileArt is null
                || session.QueryLife(combat.Target).View is not { } life || life.Status.IsDead) continue;
            try
            {
                var values = combat.AttackValues(life.Status, life.Record.State, session.Rules.Combat, worn.Keys);
                if (values.Range > 1 && values.Supported && _combatHost.Target(session, runtime, row.Key) is { } target) archers.Add((holder.Entity, row, target));
            }
            catch (ArgumentException) { }
        }
        if (archers.Count == 0) { GD.Print($"ARC-DEV-282 native-smoke npc-shot NONE map={_readyMapName} (no NPC with a bow or firearm with a projectile art among {holders.Length} free NPCs)"); return; }
        ForgetNpcPlacesForSmoke(session, runtime);
        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        _aiForSmoke = true;
        var heroBefore = session.QueryHeroLife()!.Record.State;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            (string Entity, AreaObjectRecord Row, AreaCombatTarget Target)? chosen = null; CellCoord? start = null;
            foreach (var archer in archers.Take(12))
            {
                var at = map.Chart.ToChart(new(archer.Row.WorldX!.Value, archer.Row.WorldY!.Value));
                start = await AreaSmokeFightableStartAsync(map, commands[archer.Row.Key], at, 6, 4, false);
                if (start is not null) { chosen = archer; break; }
            }
            if (chosen is not { } shooter || start is null) { GD.Print($"ARC-DEV-282 native-smoke npc-shot NONE map={_readyMapName} (no archer the hero can stand 4..6 cells from and see among {archers.Count})"); return; }
            var entity = shooter.Entity;
            AreaSmokePlace(map, start.Value);
            if (!HeroInCombatMode) ToggleCombatMode();
            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
            PublishWorldSelection();
            var host = AreaAiHostNow();
            Require(host is not null && session.QueryAiTick(entity) is not null, "the AI host is built and the archer has its AI tick");
            session.Heal(session.Version, shooter.Target.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            host!.HeroAttacked(entity);
            // Both lists outlive the session reset between stages, and the shot numbers start again with it: an earlier stage's strike would pass for this shot's.
            _npcShotLaunchesForSelfTest.Clear(); _npcShotStrikesForSelfTest.Clear();

            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            var hostMs = 30_000_000L;
            TickAreaClock(hostMs);
            void Frame()
            {
                _areaSmokeTime++;
                TickAreaClock(hostMs += 50);
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            var frames = 0;
            var pinned = new SessionRandomState(NpcShotSeed, 0);
            for (; frames < 6000 && _npcShotLaunchesForSelfTest.Count == 0; frames++)
            {
                // Each frame starts from the pinned position, so the frame of the shot rolls the same whatever was drawn before it.
                Require(session.RestoreRandom(pinned), "the shot's random position is set");
                Frame();
            }
            Require(_npcShotLaunchesForSelfTest.Count > 0, $"the archer shot after {frames} frames: {host.TraceOf(entity)?.Perform} {host.TraceOf(entity)?.Hit} danger={session.QueryDanger(entity).State}");
            var first = _npcShotLaunchesForSelfTest[0];
            var drawn = _projectileBodies.Count;
            Require(drawn > 0, "the arrow is drawn in flight");
            bool Flying() => _projectiles.Any(p => p.Shot.Id == first.Shot) || session.QueryShotsInFlight().Contains(new SessionShot(first.Shot));
            Require(first.Hit, $"the pinned shot hits ({host.TraceOf(entity)?.Hit}; if the shot now draws in another order, NpcShotSeed needs another value)");
            Require(_audio is not null, "an audio backend, without which no sound of the strike is judged");
            bool Struck() => _npcShotStrikesForSelfTest.Any(strike => strike.Shot == first.Shot && strike.Struck == Arcanum.Simulation.Ai.AiSchedulerRules.Pc && strike.Disposition != GameSessionDisposition.Rejected);
            // The sounds of the frame of the strike alone: another NPC's blow in an earlier or later frame does not pass for the arrow's.
            var sounded = 0; var free = true;
            // frames: steps of the stage's own clock, one an iteration; only the wait for the voices is real time
            for (var f = 0; f < 3000 && Flying(); f++)
            {
                if (free) free = await FreeVoicesAsync(4);
                var (before, played) = (Struck(), _cuePlays.GetValueOrDefault("npc attack"));
                Frame();
                if (!before && Struck()) sounded = _cuePlays.GetValueOrDefault("npc attack") - played;
            }
            Require(!Flying(), "the arrow's flight ended and the session holds no shot");
            // ARC-UI-5858 (SN41): an arrow that struck sounds as its bow's hit on the archer.
            Require(Struck(), "the arrow struck the hero: " + string.Join("; ", _npcShotStrikesForSelfTest));
            Require(sounded > 0, "the arrow's strike played its sound: " + _cueNotice);
            GD.Print("ARC-DEV-282 native-smoke npc-shot PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                RuntimeMap = runtime, Archer = shooter.Row.PrototypeNumber, Shots = _npcShotLaunchesForSelfTest.Count, Hit = first.Hit, Drawn = drawn, Struck = Struck(), Sounded = sounded }));
        }
        finally
        {
            RestoreHeroForSmoke(session, heroBefore);
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            PublishWorldSelection();
        }
    }
}
