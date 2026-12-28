using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // Stage "bed-blow" (only when named, with --hero, on the Crash Site cave): the viewer glue of the hero's press on an occupied bed (ledger R6465-8, R6487-1). A living cave NPC is put on the tile of one of the cave's beds and seated in it
    // with the sleeping flags 0x1000 and 0x100 (what the host's standpoint seat writes; its bed record and latch are not), the hero stands next to the bed in combat mode and Alt-clicks it. The goal holds the sleeper, not the bed: the blow's
    // check carries the sleeper's -50 and no -30, and, the bed standing at none of the NPC's standpoints, the sleeper stays in it and takes the next blow too. The bed takes nothing. Emptied, the same press attacks the bed as a scenery. NONE
    // without a bed the hero can reach and see under the pointer, or without a living NPC with combat values. Numbers only; no original content in the output.
    private async Task RunAreaBedBlowSmokeAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || ObjectTargets() is not { } targets || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid
            || _combatHost is not { } combat || _mapTransfers is not { } transfers || session.QueryHeroAttack() is not { } heroAttack)
        { GD.Print($"ARC-COMBAT-2167 native-smoke bed-blow NONE map={_readyMapName} (needs --hero and an attack map)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-2167 bed-blow smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_BED_BLOW_SMOKE_FAILED");
        }
        var runtimeMap = CurrentAreaMap;
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var commands = area.Plan.Commands.Where(c => c.Identity is not null).GroupBy(c => c.Identity!.Value).ToDictionary(g => g.Key, g => g.First());
        var pickable = HoverIndex()?.Bodies.Select(body => body.Identity).ToHashSet() ?? [];
        var beds = transfers.Beds.Select(key => transfers.Object(key))
            .Where(row => row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null && commands.ContainsKey(row.Key) && pickable.Contains(row.Key) && _canvas?.AreaRoofCovers(row.Key) != true
                && targets.Target(session, row.Key, AreaTrapped) is { Refusal: null, Object: { } o } && !o.Baseline.Busted && !o.Baseline.JunkPile && session.QueryObject(o).HitPoints > 0)
            .OrderBy(row => targets.Target(session, row.Key, AreaTrapped)!.Object!.Baseline.Invulnerable).ToArray();
        // The NPC with the most hit points that is no companion: one blow must leave it standing.
        var sleepers = session.QueryMapInventory(new(runtimeMap))?.Holders
            .Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free)
            .Select(h => (h.Entity, Build: combat.Build(session, runtimeMap, h.Entity), Row: combat.Target(session, h.Entity)?.Row!))
            .Where(c => c.Build.Combat is not null && c.Row is not null)
            .OrderByDescending(c => LifeRules.MaxHitPoints(c.Build.Combat!.Facts, 0)).ThenBy(c => c.Entity, StringComparer.Ordinal).ToArray() ?? [];
        if (beds.Length == 0 || sleepers.Length == 0)
        { GD.Print($"ARC-COMBAT-2167 native-smoke bed-blow NONE map={_readyMapName} beds={beds.Length} (reachable, drawn, attackable) npcs={sleepers.Length} (living, not companions, with combat values)"); return; }
        var sleeper = sleepers[0];
        var npc = sleeper.Entity;
        var occupancy = BedOccupancyForSelfTest;

        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime; var aiBefore = _aiForSmoke;
        var combatModeBefore = HeroInCombatMode;
        var seatedBed = default(AreaObjectKey?);
        var sleeperHome = default(CellCoord?);
        var scaled = false;
        bool PlacedAt(AreaAiHost at, CellCoord cell) { at.PlaceTeleported(npc, cell); return at.Tile(npc) == cell; }
        void WakeSleeper()
        {
            if (seatedBed is not { } bed || occupancy.Occupant(bed) != npc) return;
            occupancy.Unseat(bed, npc);
            session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Critter, 0x1000, false, false);
            session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Object, 0x100, false, false);
        }
        _worldFocusSimulationForSelfTest = true;
        _aiForSmoke = true;
        try
        {
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            CalmNpcsForSmoke(session, [npc]);
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            session.Heal(session.Version, sleeper.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            if (!HeroInCombatMode) ToggleCombatMode();
            Require(HeroInCombatMode, "the hero is in combat mode");

            // The first bed with a cell the hero can stand on next to it, a clear swing from there and a point under the pointer.
            AreaObjectRecord? chosen = null; CellCoord standing = default; Vector2 point = default; var skipped = new List<string>();
            foreach (var bed in beds.Take(8))
            {
                CellCoord standable;
                try { standable = AreaSmokeStandable(map, map.Chart.ToChart(new(bed.WorldX!.Value, bed.WorldY!.Value)), 1); }
                catch (InvalidOperationException) { skipped.Add($"{bed.Key.SourceIndex}:no standable cell"); continue; }
                var world = map.Chart.ToWorld(standable);
                if (!RangedPath(heroAttack) && !InAttackReach(bed, new(checked((int)world.X), checked((int)world.Y)), heroAttack)) { skipped.Add($"{bed.Key.SourceIndex}:no clear swing"); continue; }
                _areaSmokeTime = (_areaSmokeTime + 19) / 20;
                AreaSmokePlace(map, standable);
                _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
                scaled = true;
                _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                PublishWorldSelection();
                if (await HoverPointAsync(this, commands[bed.Key]) is not { } found) { skipped.Add($"{bed.Key.SourceIndex}:not under the pointer"); continue; }
                (chosen, standing, point) = (bed, standable, found);
                break;
            }
            if (chosen is null) { GD.Print($"ARC-COMBAT-2167 native-smoke bed-blow NONE map={_readyMapName} (every bed skipped: {string.Join("; ", skipped)})"); return; }
            var target = targets.Target(session, chosen.Key, AreaTrapped)!;
            var bedKey = chosen.Key;

            // The AI host reconciles the occupancy with the NPCs' sleeping state on its first bed question (an empty bed answers nobody), so the seat comes after it.
            var host = AreaAiHostNow();
            Require(host is not null, "the AI host is built");
            Require(host!.Tile(npc) is not null, "the AI host runs the sleeper");
            Require(host.HeroBlowOccupant(target.Entity) is null, "an empty bed gives no occupant");
            Require(HeldThrowPressAt(point, grid) is { Pressed: { } emptyPress } && emptyPress == bedKey, "a held item pressed on the empty bed names the bed");
            Require(occupancy.Seat(bedKey, npc), "the sleeper takes the bed");
            seatedBed = bedKey;
            sleeperHome = host.Tile(npc);
            CellCoord bedCell = new(checked((int)chosen.WorldX!.Value), checked((int)chosen.WorldY!.Value));
            Require(PlacedAt(host, bedCell), "the sleeper lies on the bed's tile");
            Require(session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Critter, 0x1000, true, false).Failure == GameSessionFailure.None
                && session.WriteObjectFlag(session.Version, npc, SessionObjectFlagField.Object, 0x100, true, false).Failure == GameSessionFailure.None, "the sleeper's flags are written");
            ProcessAreaSceneryAnimation();
            Require(_sceneryBodies.ContainsKey(bedKey), "the occupied bed is drawn at its next frame");
            if (await HoverPointAsync(this, commands[bedKey]) is not { } occupiedPoint) { Require(false, "the occupied bed is under the pointer"); return; }
            point = occupiedPoint;
            HoverAtForSelfTest(point);
            Require(HoverActionForSelfTest == AreaHoverAction.Attack, $"the hover over the occupied bed shows the attack: {HoverActionForSelfTest}");
            // The same press on the occupied bed names the sleeper and its tile, and takes nobody out (ARC-COMBAT-6470).
            var press = HeldThrowPressAt(point, grid);
            Require(press?.Pressed == sleeper.Row.Key && press?.Tile == host.Tile(npc) && occupancy.Occupant(bedKey) == npc, $"a held item pressed on the occupied bed names the sleeper: {press}");

            var hpBefore = session.QueryLife(sleeper.Build.Combat!.Target).View!.Record.State.HitPointDamage;
            var bedBefore = session.QueryObject(target.Object!);
            _lastCritterAttackForSelfTest = null;
            CancelAreaAttack(null);
            _UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = point, GlobalPosition = point, AltPressed = true });
            Require(_attack is { Object: null, Target: not null } && _attack.Entity == npc, "the Alt-click on the occupied bed attacks the sleeper: " + _attackNotice);
            AttackSettleForSelfTest();
            var goal = _attack!;
            var frames = 0;
            void Frame()
            {
                _areaSmokeTime++; SmokeTickHeroRuns();
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            for (; frames < 4000 && _attack is not null && goal.Attacks == 0; frames++) Frame();
            Require(goal.Attacks > 0, "the hero's first blow landed on the sleeper: " + _attackNotice);
            var firstBlow = _lastCritterAttackForSelfTest;
            Require(firstBlow is not null, "the first blow struck a critter, not the bed: " + _attackNotice);
            Require(occupancy.Occupant(bedKey) == npc, "a bed at none of the sleeper's standpoints keeps it: " + occupancy.Occupant(bedKey));
            var (invocation, awareness) = (firstBlow!.Resolution?.Difficulty?.Invocation, firstBlow.Resolution?.Difficulty?.Awareness);
            Require((invocation, awareness) == (0, -50), $"the check is one at a sleeper, without the bed's modifier: {invocation} {awareness} {firstBlow.Resolution?.Outcome}");
            var hit = firstBlow.Resolution?.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit;
            // The struck sleeper fights back from here on (the host is on): calm again, and the hero healed, so the second blow is not cut short by the fight.
            CalmNpcsForSmoke(session, [npc]);
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            var hpAfter = session.QueryLife(sleeper.Build.Combat!.Target).View!.Record.State.HitPointDamage;
            Require(!hit || hpAfter > hpBefore || firstBlow.Resolution?.Damage?.Prevented > 0, $"a hit hurt the sleeper: {hpBefore} -> {hpAfter}");
            Require(session.QueryObject(target.Object!).Damage == bedBefore.Damage, "the bed itself took nothing from the first blow");

            // The next blow strikes the sleeper again: the goal holds it.
            for (; frames < 4000 && _attack is not null && goal.Attacks < 2; frames++) Frame();
            Require(goal.Attacks >= 2 && !ReferenceEquals(_lastCritterAttackForSelfTest, firstBlow), $"a second blow struck the sleeper (attacks {goal.Attacks}, notice {_attackNotice})");
            Require(session.QueryObject(target.Object!).Damage == bedBefore.Damage, "the bed took nothing from the second blow");
            CancelAreaAttack(null);

            // The sleeper gone, the same press attacks the bed as a scenery. A bed the data makes invulnerable (the cave's) takes no damage: the blow still goes the object path, and the notice says so.
            WakeSleeper();
            Require(PlacedAt(host, sleeperHome!.Value), "the sleeper is back where it stood");
            ProcessAreaSceneryAnimation();
            Require(!_sceneryBodies.ContainsKey(bedKey), "the emptied bed is drawn at its own frame again");
            CalmNpcsForSmoke(session, [npc]);
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            if (!HeroInCombatMode) ToggleCombatMode();
            if (await HoverPointAsync(this, commands[bedKey]) is not { } emptyPoint) { Require(false, "the emptied bed is under the pointer"); return; }
            var lastCritterBlow = _lastCritterAttackForSelfTest;
            _UnhandledInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = emptyPoint, GlobalPosition = emptyPoint, AltPressed = true });
            Require(_attack is { Object: not null }, "the Alt-click on the empty bed started an object attack: " + _attackNotice);
            AttackSettleForSelfTest();
            var bedGoal = _attack!;
            for (; frames < 8000 && _attack is not null && bedGoal.Attacks == 0; frames++) Frame();
            var bedAfter = session.QueryObject(target.Object!);
            Require(bedGoal.Attacks > 0 && !bedGoal.Stop && !string.IsNullOrEmpty(_attackNotice), $"a blow landed on the empty bed (attacks {bedGoal.Attacks}, notice '{_attackNotice}')");
            Require(ReferenceEquals(_lastCritterAttackForSelfTest, lastCritterBlow), "the blow on the empty bed struck no critter");
            var invulnerable = target.Object!.Baseline.Invulnerable;
            Require(invulnerable || bedAfter.Damage > bedBefore.Damage || bedAfter.Condition != bedBefore.Condition, $"the blow struck the empty bed (notice {_attackNotice})");
            CancelAreaAttack(null);
            GD.Print("ARC-COMBAT-2167 native-smoke bed-blow PASS " + System.Text.Json.JsonSerializer.Serialize(new
            {
                Map = _readyMapName, Bed = target.Entity, Invocation = invocation, Awareness = awareness, Outcome = firstBlow.Resolution?.Outcome.ToString(), Hit = hit, SleeperHp = new[] { hpBefore, hpAfter },
                BedDamage = new[] { bedBefore.Damage, bedAfter.Damage }, BedInvulnerable = invulnerable, Attacks = goal.Attacks, Frames = frames, Skipped = skipped.Count,
            }));
        }
        finally
        {
            CancelAreaAttack(null); _attackAimForSelfTest = null;
            // A failed run leaves the sleeper in the bed: the seat, the flags and the place go back so the next stage finds the map as it was.
            WakeSleeper();
            if (sleeperHome is { } home && AreaAiHostNow() is { } last && last.Tile(npc) != home) PlacedAt(last, home);
            if (!combatModeBefore && HeroInCombatMode) ToggleCombatMode();
            HoverReleaseForSelfTest();
            if (scaled) _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
            if (!aiBefore) { _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null; }
        }
    }
}
