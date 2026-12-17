using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;
using ScrPoint = Arcanum.Scripting.Scr.ScrPoint;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{

    private const int LentBowRange = 10;
    // ARC-COMBAT-016: the projectile art the smoke lends its bow: scenery number 0, the art of every installed bow (combat census).
    private const int LentMissileArt = 0x40000000;

    // ARC-COMBAT-1766 (0x4B2870, ledger PF9, PS5): checks the weapon's end points the viewer asked for the hero's flight that just ended (<see cref="_shotEndScriptsForSelfTest"/>, cleared before the shot): a crossing end without a
    // strike (the range end or the destination) asks them once, with the hero as the shooter; the first of an ordinary shot is the hit point (7) at the destination or the miss point (8) at the range end, and the hero's thrown item
    // leaves those two to the thrown-item host (the guard against a double run). A strike, or the goal's own end (a flight that never took a step: crossed false), asks none here.
    private void RequireShotEndScripts(ProjectileStrikeKind end, bool crossed, bool thrown, string? wieldedWeapon, string label)
    {
        var expected = crossed && end is ProjectileStrikeKind.RangeEnd or ProjectileStrikeKind.DestinationEnd ? 1 : 0;
        var asked = _shotEndScriptsForSelfTest.ToArray();
        var ok = asked.Length == expected && asked.All(e => e.Attacker == SessionEventKinds.PlayerEntity && e.Thrown == thrown && (wieldedWeapon is null || e.Weapon == wieldedWeapon)
            && e.Destination == (end == ProjectileStrikeKind.DestinationEnd)
            && (thrown ? e.Points.All(point => point is not (ScrPoint.Hit or ScrPoint.Miss)) : e.Points.Count > 0 && e.Points[0] == (e.Destination ? ScrPoint.Hit : ScrPoint.Miss)));
        if (ok) return;
        GD.Print($"ARC-COMBAT-1766 ranged smoke FAIL: {label} end {end} asked {asked.Length} of {expected} end-script sets ({string.Join(",", asked.Select(e => $"{e.Attacker}:{e.Weapon}:thrown={e.Thrown}:{(e.Destination ? "dest" : "range")}:{string.Join("/", e.Points)}"))})");
        throw new InvalidOperationException("AREA_RANGED_SMOKE_FAILED");
    }

    // Native observation with --hero, in map mode (or alone with ARC_AREA_MAP_SMOKE_ONLY=ranged): what of the hero's ranged attack is still windowed. No kit holds a bow, so the stage lends the wielded kit weapon
    // a bow's values (range 10, no ammunition) and restores the weapon afterwards; the hero stands 3..6 cells from a living NPC with combat values on a cell with a clear shot. The arrow is checked to be drawn
    // while it flies; then the trap's shot, the throws, the boomerang and the throws from the cursor. The shot, the approach, the projectile rules, the saved flight and the expert bow are headless
    // (ARC-DEV-4762, QuestScenarioHeroShotRealDataTests). NONE on a map without such cells.
    private async Task RunAreaRangedSmokeAsync()
    {
        // ARC-WORLD-1149: this stage judges strikes and wear; at night a shot would meet the darkness penalty (FR-LIGHT-011) and miss, so its checks read full light.
        _cellLightForSelfTest = Arcanum.Simulation.Combat.AttackRules.MaxLightLevel;
        try { await RunAreaRangedSmokeCoreAsync(); }
        finally { _cellLightForSelfTest = null; }
    }

    private async Task RunAreaRangedSmokeCoreAsync()
    {
        if (_areaSession is not { } session || session.QueryHero() is null || _combatHost is null || _readyArea is not { } area
            || _worldActor.Session is not AreaGridSession grid || AreaLineOfFireNow() is not { } lineMap)
        { GD.Print($"ARC-COMBAT-015 native-smoke ranged NONE map={_readyMapName} (no hero or no attack map)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-COMBAT-015 ranged smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_RANGED_SMOKE_FAILED");
        }
        if (session.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == EquipmentSlot.Weapon) is not { Item.Weapon: not null } wielded
            || session.QueryHeroKit().Where(k => k.Entity == wielded.Entity).Select(k => (SessionKitItem?)k).FirstOrDefault() is not { } kit)
        { GD.Print($"ARC-COMBAT-015 native-smoke ranged NONE map={_readyMapName} (the hero wields no kit weapon to lend a bow's values)"); return; }
        var map = new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart);
        var runtime = CurrentAreaMap;
        // ARC-RENDER-039: the animation and drawn action of the last attack ShootOnce started.
        (int Animation, ActorDiagnosticAction Action) lastStart = default;
        var npcs = area.Snapshot.Objects.Where(row => row.Type == 16 && row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null
                && !IsAreaCompanion(row.Key))
            .Select(row => _combatHost.Target(session, runtime, row.Key))
            .Where(t => t is { Dead: false, Follower: false, Build.Combat: not null } && session.QueryLife(t.Build.Combat!.Target).View?.Status.IsDead != true)
            .Select(t => t!).OrderBy(t => t.Entity, StringComparer.Ordinal).ToArray();
        static CellCoord World(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));
        var profile = session.Rules.Combat;
        // A cell the hero can stand on (ApproachCell's step test) at a distance in the band whose line can be built; within the bow's
        // range also with a clear shot.
        CellCoord? Shooting(AreaCombatTarget target, int near, int far) => Shootings(target, near, far).Cast<CellCoord?>().FirstOrDefault();
        IEnumerable<CellCoord> Shootings(AreaCombatTarget target, int near, int far)
        {
            var at = World(target.Row);
            for (var d = near; d <= far; d++)
            for (var dy = -d; dy <= d; dy++)
            for (var dx = -d; dx <= d; dx++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != d) continue;
                var hero = new CellCoord(at.X + dx, at.Y + dy);
                if (!lineMap.Contains(hero)) continue;
                var trace = LineOfFireRules.Trace(hero, 0, 0, at, lineMap, profile);
                if (trace.LineFailed || d <= LentBowRange && !LineOfFireRules.InReach(d, LentBowRange, trace, trace.Blocker is { } b && b.Key == target.Row.Key ? b : target.Row))
                    continue;
                var chart = map.Chart.ToChart(new(hero.X, hero.Y));
                if (!map.Chart.Contains(chart) || ApproachCell(grid, at.X, at.Y, far, cell => cell == chart) != chart) continue;
                yield return hero;
            }
        }
        (AreaCombatTarget Target, CellCoord Hero)? shot = null;
        foreach (var target in npcs) if (Shooting(target, 3, 6) is { } cell) { shot = (target, cell); break; }
        if (shot is not { } pick)
        { GD.Print($"ARC-COMBAT-015 native-smoke ranged NONE map={_readyMapName} npcs={npcs.Length} (no clear shot 3..6 cells from an NPC)"); return; }

        var simulatedFocus = _worldFocusSimulationForSelfTest; var focused = _worldFocused; var testTime = _worldTestTime;
        _worldFocusSimulationForSelfTest = true;
        var lent = false;
        bool Wear(EquipmentItem item)
        {
            if (session.Unequip(session.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted, null, ItemTriggersNow()).Disposition == GameSessionDisposition.Rejected) return false;
            return session.Equip(session.Version, wielded.Entity, EquipmentSlot.Weapon, new(kit.Kind, [], false, item), (_, _) => true,
                _ => SessionInsertVerdict.Accepted, null, ItemTriggersNow()).Disposition == GameSessionDisposition.Changed;
        }
        try
        {
            var bow = wielded.Item with
            {
                Weapon = wielded.Item.Weapon! with
                {
                    Skill = CombatSkill.Bow, Range = LentBowRange, MagicRange = 0, AmmoType = null, AmmoConsumption = 0,
                    CriticalMissChart = CriticalMissChart.Bows,
                },
            };
            Require(lent = Wear(bow), "the kit weapon takes the lent bow's values");
            var hero = session.QueryHeroAttack()!;
            Require(hero is { Skill: CombatSkill.Bow, Range: LentBowRange, Supported: true, RangedSkill: true }, $"the hero shoots a bow ({hero.Skill} {hero.Range})");
            _worldFocused = true; SelectSimulatedPadForSelfTest();
            if (!HeroInCombatMode) ToggleCombatMode();
            Require(HeroInCombatMode, "the hero is in combat mode");

            var flights = await DrawnArrow();
            // ARC-DEV-1803: the trap leg's shooting cells are traced on the lines of the session this leg started with (their closures read it),
            // so they are read out here, before the saved-flight load disposes that session.
            var trapCells = session.QueryHeroAttack() is { Skill: CombatSkill.Bow } ? Shootings(pick.Target, 3, 6).Take(40).ToArray() : [];
            // ARC-TECHNOLOGY-1635: a trap's shot of the default projectile art (the lent bow's), the leg saves and loads, so the session is read again after it.
            var trapShots = session.QueryHeroAttack() is { Skill: CombatSkill.Bow } ? await TrapShotSmokeLegAsync(map, pick.Hero, trapCells) : "NONE (a critical miss took the bow)";
            session = _areaSession!;
            var throws = session.QueryHeroAttack() is { Skill: CombatSkill.Bow } ? await Throws() : "NONE (a critical miss took the bow)";
            // ARC-COMBAT-3666: the response to a returned boomerang is the AI host's, which a smoke runs only when asked: it is lent for the response alone (a running host's NPC heartbeats would remake this
            // stage's targets).
            _aiLentForReturnSelfTest = true;
            var boomerangs = session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == wielded.Entity) ? await Boomerangs()
                : "NONE (a critical miss took the lent weapon)";
            _aiLentForReturnSelfTest = false;
            var cursorThrows = session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == wielded.Entity) ? await CursorThrows()
                : "NONE (a critical miss took the lent weapon)";
            ToggleCombatMode();
            GD.Print("ARC-COMBAT-015 native-smoke ranged PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Map = _readyMapName, Target = pick.Target.Entity, Hero = new[] { pick.Hero.X, pick.Hero.Y }, Npcs = npcs.Length,
                Arrow = flights, TrapShots = trapShots, Throws = throws, Boomerangs = boomerangs, CursorThrows = cursorThrows,
                Parity = "NOT_VERIFIED (rules read in the original executable; no original-runtime run)" }));
        }
        finally
        {
            CancelAreaAttack(null);
            PutBackGameCursorItem("the smoke ended");
            _lentMissileArtForSelfTest = null;
            _lentThrowWeightForSelfTest = null;
            ClearAreaProjectiles("the smoke ended");
            // A thrown kit weapon still on the ground goes back to the hand before the kit weapon is restored.
            if (lent && !session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon)
                && session.PickUpItem(session.Version, wielded.Entity, _ => SessionInsertVerdict.Accepted).Disposition == GameSessionDisposition.Changed)
                session.Equip(session.Version, wielded.Entity, EquipmentSlot.Weapon, new(kit.Kind, [], false, wielded.Item), (_, _) => true, _ => SessionInsertVerdict.Accepted, null, ItemTriggersNow());
            if (lent && !Wear(wielded.Item)) GD.Print("ARC-COMBAT-015 ranged smoke could not restore the kit weapon");
            Heal();
            _areaSmokeTime = (_areaSmokeTime + 19) / 20;
            ReleaseSimulatedPadForSelfTest(); _worldFocusSimulationForSelfTest = simulatedFocus;
            _worldFocused = focused; RestoreWorldTestTime(testTime);
        }

        // ARC-COMBAT-016 (drawing only; the flight's rules are headless): with the lent bow's projectile art a shot's arrow is drawn while it flies.
        async Task<object> DrawnArrow()
        {
            _lentMissileArtForSelfTest = LentMissileArt;
            Heal();
            AreaSmokePlace(map, map.Chart.ToChart(new(pick.Hero.X, pick.Hero.Y)));
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            PublishWorldSelection();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var result = await ShootOnce(pick.Target);
            Require(result?.Shot is { } && _projectiles.Count == 1, $"the shot flies ({result?.Failure} {result?.Resolution?.Outcome}, {_projectiles.Count} in flight)");
            var drawn = 0;
            for (var frames = 0; frames < 400 && _projectiles.Count > 0; frames++)
            {
                if (_projectileBodies.Count > 0) drawn++;
                _areaSmokeTime++;
                SpellSmokeTick();
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            Require(_projectiles.Count == 0 && drawn > 0, $"the arrow was drawn while it flew ({drawn} frames, {_projectiles.Count} in flight)");
            GD.Print($"ARC-COMBAT-016 native-smoke drawn-arrow PASS map={_readyMapName} target={pick.Target.Entity} drawn={drawn}");
            return new { DrawnFrames = drawn };
        }

        // ARC-COMBAT-017: the lent bow becomes a throwing dagger (melee skill, "default throws", the installed 6072's weight 15) with the
        // same projectile art. ARC-COMBAT-2524 (RH2, TW1, TW11): the combat click on the target starts the throw goal at the target's tile (no attack goal,
        // the throw rolls as a throw at a location). Each throw leaves the hand at the shot (the item lies hidden on the hero's cell and is not drawn), flies,
        // and lands on the tile its projectile ends on (the target's tile for a hit, which strikes nothing, or a miss's scattered tile), drawn again and
        // without decay; it is picked up and wielded again for the next throw. Throws until one has hit (at most 12; a hit is reported,
        // not required).
        async Task<object> Throws()
        {
            var dagger = wielded.Item with
            {
                Weapon = wielded.Item.Weapon! with
                {
                    Skill = CombatSkill.Melee, Range = LentBowRange, MagicRange = 0, AmmoType = null, AmmoConsumption = 0,
                    CriticalMissChart = wielded.Item.Weapon.CriticalMissChart,
                },
            };
            Require(Wear(dagger), "the kit weapon takes the lent throwing dagger's values");
            _lentMissileArtForSelfTest = LentMissileArt;
            // ARC-COMBAT-3862 (ATB5): the attacked hero's response with a "default throws" weapon whose throw does not start (here: a weight past the throw's limit, so no item answers the query) starts no
            // attack. The same response with the installed weight starts the throw goal, which shows the call reaches the starter.
            Heal();
            AreaSmokePlace(map, map.Chart.ToChart(new(pick.Hero.X, pick.Hero.Y)));
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            PublishWorldSelection();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            CancelAreaAttack(null);
            _lentThrowWeightForSelfTest = Arcanum.Simulation.Combat.ThrowRules.MaxWeight + 1;
            AttackBackWithAi();
            Require(_attack is null && HeroRunsHost() is { ThrowRun: null, AttackRun: null } && _gameCursorItem is null,
                $"a default throw that does not start leads to no attack ({_attackNotice} {_heldThrowNotice})");
            // ARC-COMBAT-3981 (0x54ED30): the attack click on the critter takes the same branch: no throw to start, and no attack goal either.
            Require(AttackCritterClick(pick.Target, false, false) && _attack is null && HeroRunsHost() is { ThrowRun: null, AttackRun: null } && _gameCursorItem is null,
                $"the click with a default throw that does not start leads to no attack ({_attackNotice} {_heldThrowNotice})");
            GD.Print($"ARC-COMBAT-3981 native-smoke default-throw-click PASS map={_readyMapName} target={pick.Target.Entity}");
            _lentThrowWeightForSelfTest = 15;
            AttackBackWithAi();
            Require(_attack is null && HeroRunsHost()?.ThrowRun is not null, $"the response with the dagger starts the throw goal ({_attackNotice} {_heldThrowNotice})");
            HeroRunsHost()?.LoseAll("SMOKE_ATTACK_BACK_CUT");
            PutBackGameCursorItem("the attack-back check ended");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            GD.Print($"ARC-COMBAT-3862 native-smoke default-throw-attack-back PASS map={_readyMapName} target={pick.Target.Entity}");
            var landings = new List<string>();
            var hit = false; var hiddenChecked = false; var scatters = new List<string>();
            // ARC-DEV-140 (B14, PF10, GT63): the lent dagger carries an item spell with the attacks-a-location trigger (0x800000, the grenade's), taken from the installed spell
            // records; the end of each throw that ends on a crossing (a strike, the range, the destination) must fire it at the tile it ended on. The thrown dagger lies on the map
            // when the event fires, so the cast host finds its lent spell facts and the executor starts the run; this checks the viewer's chain from the projectile's end to a started spell.
            for (long until = 0; SpellRecordsNow() is null && SmokeWaiting(ref until);) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            int? lentSpell = null;
            if (SpellRecordsNow() is { } spellRecords)
                for (var n = 0; n < spellRecords.Length && lentSpell is null; n++)
                    if (spellRecords[n] is { } candidate && (candidate.Data.ItemTriggers & 0x800000) != 0) lentSpell = n;
            if (lentSpell is { } lentNumber)
                _lentItemSpellsForSelfTest = new(wielded.Entity, SessionSpellCaster.Hero, 14, [lentNumber, 10000, 10000, 10000, 10000], -1, 0);
            var shotEndEvents = 0;
            // frames: counts throws
            for (var throws = 0; throws < 12 && !hit; throws++)
            {
                Heal();
                AreaSmokePlace(map, map.Chart.ToChart(new(pick.Hero.X, pick.Hero.Y)));
                _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
                PublishWorldSelection();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _projectileEndsForSelfTest.Clear(); _thrownLandingsForSelfTest.Clear(); _shotEndItemEventsForSelfTest.Clear(); _shotEndScriptsForSelfTest.Clear();
                var unlaunched = _projectilesUnlaunchedForSelfTest;
                var result = await ThrowClickOnce(pick.Target);
                var heroCell = session.QueryActor().Cell;
                // ARC-COMBAT-2524: the click named no critter: the throw is at the target's tile, never at the critter itself (the roll of a throw at a location).
                Require(result is { Failure: GameSessionFailure.None, Attack.Resolution: not null }, $"the click threw the dagger at the location ({result?.Failure} {result?.Disposition})");
                var shot = result!.Shots.Count == 1 ? result.Shots[0] : (SessionShot?)null;
                // ARC-COMBAT-018: a miss that scatters back onto the hero's own cell has no line to fly and lands at once.
                // ARC-COMBAT-3481: a flight may also end before the click helper returns (a wall at the hero's own tile on the first crossing): the shot is gone, its end and the dagger's landing are recorded.
                var endedAtOnce = shot is { } gone && _projectileEndsForSelfTest.Any(e => e.Shot == gone && e.Strike != ProjectileStrikeKind.None)
                    && _thrownLandingsForSelfTest.Any(l => l.Item == wielded.Entity);
                Require(shot is { } flying && session.QueryThrownShot(flying) is { Item: var item } && item == wielded.Entity || endedAtOnce || result.Destination == heroCell,
                    $"the dagger is thrown ({result.Failure} {result.Attack?.Resolution?.Outcome}, shots {result.Shots.Count}, destination {result.Destination}, ends {string.Join(",", _projectileEndsForSelfTest.Select(e => e.Strike))})");
                Require(result.Attack!.Resolution!.Difficulty is not null && !session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon),
                    "the dagger left the hand at the shot");
                if (_projectiles.Count == 1)
                {
                    SyncAreaGroundBodies();
                    Require(session.QueryItemInFlight(wielded.Entity) && session.QueryPlacedItems().Single(p => p.Entity == wielded.Entity).Cell == heroCell
                        && !_groundBodies.ContainsKey(PlacedKey(runtime, wielded.Entity)), "it lies hidden on the hero's cell while it flies");
                    hiddenChecked = true;
                }
                for (var frames = 0; frames < 1500 && _projectiles.Count > 0; frames++)
                {
                    _areaSmokeTime++;
                    SpellSmokeTick();
                    WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                }
                Require(_projectiles.Count == 0 && _thrownLandingsForSelfTest.Count == 1 && _thrownLandingsForSelfTest[0].Disposition != GameSessionDisposition.Rejected,
                    $"the flight ended and the dagger landed ({_projectiles.Count} in flight, {_thrownLandingsForSelfTest.Count} landings)");
                var landing = _thrownLandingsForSelfTest[0];
                var placed = session.QueryPlacedItems().Single(p => p.Entity == wielded.Entity);
                Require(placed.Cell == landing.Tile && !session.QueryItemInFlight(wielded.Entity) && session.QueryShotsInFlight().Count == 0
                    && session.QueryItemDecays().All(d => d.Entity != wielded.Entity), $"it lies where the projectile ended, without decay ({placed.Cell} vs {landing.Tile})");
                var end = _projectileEndsForSelfTest.Single();
                // ARC-COMBAT-1766: the hero's thrown item leaves its hit and miss scripts (7, 8) to the thrown-item host (the guard against a double run): only its critical points are asked here.
                RequireShotEndScripts(end.Strike, unlaunched == _projectilesUnlaunchedForSelfTest, thrown: true, wieldedWeapon: wielded.Entity, $"throw {throws}");
                // A throw whose flight goal ended before its first tick (the scatter back onto the hero's own cell) ends through the end node, which fires no item event.
                if (lentSpell is { } expected && end.Strike != ProjectileStrikeKind.None && unlaunched == _projectilesUnlaunchedForSelfTest)
                {
                    Require(_shotEndItemEventsForSelfTest.Count == 1 && _shotEndItemEventsForSelfTest[0].Item == wielded.Entity && _shotEndItemEventsForSelfTest[0].Tile == landing.Tile
                        && _shotEndItemEventsForSelfTest[0].Spells.Contains(expected) && _shotEndItemEventsForSelfTest[0].Started >= 1, $"the throw's end fired and started the item's attacks-a-location spell {expected} at the landing tile ({_shotEndItemEventsForSelfTest.Count} events, end {end.Strike})");
                    shotEndEvents++;
                }
                hit = result.Attack.Resolution.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit;
                // ARC-COMBAT-2524 (TW10, TW11): a hit with no struck critter flies to the target's tile and lands there striking nothing (the line of fire never names the critter on the target's own tile).
                if (hit) Require(end.Strike == ProjectileStrikeKind.DestinationEnd && landing.Tile == World(pick.Target.Row), $"a hit lands on its target's tile, striking nothing ({end.Strike} {landing.Tile})");
                // ARC-COMBAT-018: a missed throw flies to its scattered tile and lands there unless it strikes a critter on the way.
                else Require(result.Destination is { } scatter && (end.Strike != ProjectileStrikeKind.DestinationEnd || landing.Tile == scatter), $"a miss scatters ({end.Strike} {landing.Tile} vs {result.Destination})");
                if (!hit) scatters.Add($"{result.Destination!.Value.X},{result.Destination.Value.Y}:{end.Strike}");
                SyncAreaGroundBodies();
                landings.Add($"{end.Strike}:{landing.Tile.X},{landing.Tile.Y}:drawn={_groundBodies.ContainsKey(PlacedKey(runtime, wielded.Entity))}");
                // The viewer's wield passes the item-trigger host (ItemTriggersNow); a thrown dagger whose end spell (a Summon run) is still alive is not wielded without it.
                Require(session.PickUpItem(session.Version, wielded.Entity, _ => SessionInsertVerdict.Accepted).Disposition == GameSessionDisposition.Changed
                    && session.Equip(session.Version, wielded.Entity, EquipmentSlot.Weapon, new(kit.Kind, [], false, dagger), (_, _) => true,
                        _ => SessionInsertVerdict.Accepted, null, ItemTriggersNow()).Disposition == GameSessionDisposition.Changed, "the dagger is picked up and wielded again");
            }
            // The pre-made heroes barely train throwing: a hit is reported, not required (the session's tests strike with one).
            Require(hiddenChecked, $"a throw was seen in flight ({string.Join(",", landings)})");
            // ARC-COMBAT-2735 (RH2, TW1): the Alt attack click on an object (a door, container, scenery or wall) with the default-throw weapon starts the throw goal at the object's tile, no attack goal and no object strike.
            if (ObjectTargets() is { } objectTargets)
            {
                var heroAt = new CellCoord(pick.Hero.X, pick.Hero.Y);
                var objectRow = area.Snapshot.Objects.Where(row => row.Scope == AreaScope.Core && row.Type is 1 or 2 or 3 && row.WorldX is not null && row.WorldY is not null
                        && objectTargets.Target(session, row.Key, AreaTrapped) is { Refusal: null, Kind: DamageableObjectKind.Portal or DamageableObjectKind.Container or DamageableObjectKind.Scenery }
                        && LiveCell(session, row) is { } c && c != heroAt && Math.Max(Math.Abs(c.X - heroAt.X), Math.Abs(c.Y - heroAt.Y)) is >= 2 and <= LentBowRange)
                    .OrderBy(row => Math.Max(Math.Abs(row.WorldX!.Value - heroAt.X), Math.Abs(row.WorldY!.Value - heroAt.Y))).ThenBy(row => row.Key.Offset).FirstOrDefault();
                if (objectRow is null) GD.Print($"ARC-COMBAT-2735 native-smoke object-throw NONE map={_readyMapName} (no attackable object 2..{LentBowRange} cells from the hero)");
                else
                {
                    Heal();
                    AreaSmokePlace(map, map.Chart.ToChart(new(pick.Hero.X, pick.Hero.Y)));
                    _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
                    PublishWorldSelection();
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    // ARC-COMBAT-3981: the Alt object click whose throw does not start leads to no attack goal.
                    _lentThrowWeightForSelfTest = Arcanum.Simulation.Combat.ThrowRules.MaxWeight + 1;
                    Require(AreaObjectAttackClick(objectRow.Key, false) && _attack is null && HeroRunsHost() is { ThrowRun: null, AttackRun: null } && _gameCursorItem is null,
                        $"the object click with a default throw that does not start leads to no attack ({_attackNotice} {_heldThrowNotice})");
                    GD.Print($"ARC-COMBAT-3981 native-smoke default-throw-object-click PASS map={_readyMapName} object={World(objectRow)}");
                    _lentThrowWeightForSelfTest = 15;
                    var result = await ThrowClickOnceBy(() => AreaObjectAttackClick(objectRow.Key, false));
                    Require(result is { Failure: GameSessionFailure.None, Attack: not null } && _attack is null, $"the click on the object threw the item at its tile ({result?.Failure} {result?.Disposition})");
                    GD.Print($"ARC-COMBAT-2735 native-smoke object-throw PASS map={_readyMapName} object={World(objectRow)} destination={result!.Destination} outcome={result.Attack!.Resolution?.Outcome}");
                    for (var frames = 0; frames < 1500 && _projectiles.Count > 0; frames++)
                    {
                        _areaSmokeTime++;
                        SpellSmokeTick();
                        WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                    }
                    SyncAreaGroundBodies();
                    Require(session.PickUpItem(session.Version, wielded.Entity, _ => SessionInsertVerdict.Accepted).Disposition == GameSessionDisposition.Changed
                        && session.Equip(session.Version, wielded.Entity, EquipmentSlot.Weapon, new(kit.Kind, [], false, dagger), (_, _) => true,
                            _ => SessionInsertVerdict.Accepted, null, ItemTriggersNow()).Disposition == GameSessionDisposition.Changed, "the dagger is picked up and wielded again after the object throw");
                }
            }
            _lentThrowWeightForSelfTest = null; _lentItemSpellsForSelfTest = null;
            GD.Print(lentSpell is null ? "ARC-DEV-140 native-smoke shot-end-item-event NONE (no installed spell record carries the attacks-a-location trigger)"
                : $"ARC-DEV-140 native-smoke shot-end-item-event PASS map={_readyMapName} spell={lentSpell} events={shotEndEvents}");
            GD.Print($"ARC-COMBAT-017 native-smoke throw PASS map={_readyMapName} target={pick.Target.Entity} hit={hit} landings={string.Join(",", landings)}");
            if (scatters.Count > 0) GD.Print($"ARC-COMBAT-018 native-smoke scatter PASS map={_readyMapName} misses={string.Join(",", scatters)}");
            return new { Throws = landings.Count, Hit = hit, Landings = landings, Scatters = scatters };
        }

        // ARC-COMBAT-3862: the hero's response to the target's attack, with the AI host lent for it alone (as for a returned boomerang).
        void AttackBackWithAi()
        {
            var lentAi = !_aiForSmoke;
            if (lentAi) _aiForSmoke = true;
            try
            {
                Require(AreaAiHostNow() is { } ai && ReferenceEquals(ai.Session, session) && ai.HeroMayAttackBack(), "the AI host lets the hero answer");
                HeroAttacksBack(pick.Target.Entity);
            }
            finally { if (lentAi) { _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null; } }
        }

        // ARC-COMBAT-019: the lent weapon becomes a boomerang (the throwing skill, range 10, the bow's projectile art) and stays wielded.
        // Each throw marks the hero (a second attack is refused while it flies), turns once at its first end (its strike, or the end of
        // its range) toward the hero's tile, flies back and ends there, which clears the mark; then the auto attack starts a new attack
        // goal on the target. Throws until one has hit (at most 6; a hit is reported, not required).
        async Task<object> Boomerangs()
        {
            var boomerang = wielded.Item with
            {
                Weapon = wielded.Item.Weapon! with
                {
                    Skill = CombatSkill.Throwing, Range = LentBowRange, MagicRange = 0, AmmoType = null, AmmoConsumption = 0,
                },
            };
            Require(Wear(boomerang), "the kit weapon takes the lent boomerang's values");
            _lentMissileArtForSelfTest = LentMissileArt;
            Require(session.QueryHeroAttack() is { Skill: CombatSkill.Throwing, Supported: true }, "the hero throws a boomerang");
            var at = World(pick.Target.Row);
            var distance = Math.Max(Math.Abs(at.X - pick.Hero.X), Math.Abs(at.Y - pick.Hero.Y));
            var flights = new List<string>();
            var hit = false; var refused = false; var reattacks = 0;
            // frames: counts throws
            for (var throws = 0; throws < 6 && !hit; throws++)
            {
                Heal();
                AreaSmokePlace(map, map.Chart.ToChart(new(pick.Hero.X, pick.Hero.Y)));
                _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
                PublishWorldSelection();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                _projectileEndsForSelfTest.Clear(); _boomerangTurnsForSelfTest.Clear(); _shotEndScriptsForSelfTest.Clear();
                var unlaunchedBoomerang = _projectilesUnlaunchedForSelfTest;
                var result = await ShootOnce(pick.Target);
                // ARC-RENDER-039: a returning weapon attacks with the throw (WA4), drawn with the body's throw ART.
                Require(lastStart == (Arcanum.Simulation.Equipment.WeaponArtRules.ThrowAnimation, ActorDiagnosticAction.Throw),
                    $"the boomerang plays the throw ({lastStart.Animation} {lastStart.Action}, throw ART {_worldActor.Profile.Throw is not null})");
                // A critical miss may drop or break the lent boomerang: the check ends there.
                if (session.QueryHeroAttack() is not { Skill: CombatSkill.Throwing }) { ClearAreaProjectiles("the boomerang was lost"); break; }
                Require(result?.Shot is { } shot && session.QueryShotReturns(shot) && session.QueryBoomerangInFlight() && _projectiles.Count == 1
                    && _projectiles[0].Returns && session.QueryThrownShot(shot) is null,
                    $"the boomerang flies and marks the hero ({result?.Failure} {result?.Resolution?.Outcome}, {_projectiles.Count} in flight)");
                Require(session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == wielded.Entity), "it stays in the hand");
                if (!refused)
                {
                    var again = session.AttackCritter(session.Version, CritterAttack(new AttackGoal(pick.Target, pick.Target.Build.Combat!, null), distance, null) with { Flight = true });
                    Require(again.Failure == GameSessionFailure.WeaponInFlight, $"no attack starts while it is away ({again.Failure})");
                    refused = true;
                }
                for (var frames = 0; frames < 1500 && _projectiles.Count > 0; frames++)
                {
                    _areaSmokeTime++;
                    SpellSmokeTick();
                    WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                }
                Require(_projectiles.Count == 0 && session.QueryShotsInFlight().Count == 0 && !session.QueryBoomerangInFlight(),
                    $"the boomerang came back ({_projectiles.Count} in flight, away {session.QueryBoomerangInFlight()})");
                Require(_boomerangTurnsForSelfTest.Count == 1 && _boomerangTurnsForSelfTest[0].To == pick.Hero,
                    $"it turned once toward the hero's tile ({string.Join(",", _boomerangTurnsForSelfTest.Select(t => $"{t.From}->{t.To}"))})");
                Require(_projectileEndsForSelfTest.Count == 2 && _projectileEndsForSelfTest[1].Strike == ProjectileStrikeKind.DestinationEnd,
                    $"its first end and its return ({string.Join(",", _projectileEndsForSelfTest.Select(e => $"{e.Strike}:{e.Struck}"))})");
                var first = _projectileEndsForSelfTest[0];
                // ARC-COMBAT-1766 (0x4B2870, 0x4B2690): the first end without a strike turns the boomerang back and then runs the end points; its return runs them once more, also when it turned on the hero's own tile (ARC-COMBAT-1971: the original returns through the tile it entered, then ends with the hit script).
                var turn = _boomerangTurnsForSelfTest[0];
                var firstScripts = first.Strike is ProjectileStrikeKind.RangeEnd or ProjectileStrikeKind.DestinationEnd ? 1 : 0;
                var returnScripts = 1;
                // A flight that never took a step ends through the goal's own end, which asks no scripts (ARC-DEV-140, GT53): the exact count holds only for crossing ends.
                if (unlaunchedBoomerang != _projectilesUnlaunchedForSelfTest) { returnScripts = 0; firstScripts = Math.Min(firstScripts, _shotEndScriptsForSelfTest.Count); }
                Require(_shotEndScriptsForSelfTest.Count == firstScripts + returnScripts
                    && _shotEndScriptsForSelfTest.All(e => e.Attacker == SessionEventKinds.PlayerEntity && e.Weapon == wielded.Entity && !e.Thrown && e.Points.Count > 0 && e.Points[0] is ScrPoint.Hit or ScrPoint.Miss)
                    && (returnScripts == 0 || _shotEndScriptsForSelfTest[^1].Destination && _shotEndScriptsForSelfTest[^1].Points[0] == ScrPoint.Hit),
                    $"the boomerang's ends ran the weapon's end points ({string.Join(",", _shotEndScriptsForSelfTest.Select(e => $"{(e.Destination ? "dest" : "range")}:{string.Join("/", e.Points)}"))} for first {first.Strike}, turn {turn.From}->{turn.To})");
                hit = result!.Resolution!.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit;
                if (hit) Require(first.Strike == ProjectileStrikeKind.Target && first.Struck == pick.Target.Entity, $"a hit turns at its target ({first.Strike} {first.Struck})");
                else Require(first.Strike != ProjectileStrikeKind.Target, "a miss never strikes its target");
                // 0x4A9AD0: back in the hand, the auto attack starts a new attack goal on the target (it may have fallen to the hit).
                if (_attack is { } again2 && again2.Entity == pick.Target.Entity) reattacks++;
                CancelAreaAttack(null);
                flights.Add($"{first.Strike}:{first.Struck ?? "none"}:{_boomerangTurnsForSelfTest[0].From.X},{_boomerangTurnsForSelfTest[0].From.Y}");
            }
            if (flights.Count == 0)
            {
                GD.Print("ARC-COMBAT-019 native-smoke boomerang NONE (a critical miss took the boomerang before its first flight)");
                return "NONE (a critical miss took the boomerang first)";
            }
            Require(reattacks > 0 || !_gameSettings.AutoAttack || _combatHost!.Target(session, runtime, pick.Target.Row.Key) is { Dead: true },
                $"the auto attack started again after a return ({reattacks} of {flights.Count})");
            GD.Print($"ARC-COMBAT-019 native-smoke boomerang PASS map={_readyMapName} target={pick.Target.Entity} hit={hit} reattacks={reattacks}"
                + $" flights={string.Join(",", flights)}");
            return new { Throws = flights.Count, Hit = hit, Reattacks = reattacks, Flights = flights };
        }

        // ARC-UI-063: the kit weapon, with its own values back, is lifted onto the game cursor: from the inventory window's round view in
        // its original look (IW18), or straight from the window without the art. A window opened while it is held puts it back (the item
        // never left the slot). Then it is thrown at the target's tile from the game cursor: it leaves the slot at the throw, flies on the
        // projectile host and lands where the flight ends; it is picked up and wielded again. Three throws; a hit is reported, not required.
        async Task<object> CursorThrows()
        {
            Require(Wear(wielded.Item), "the kit weapon has its own values back");
            var throws = new List<string>(); var lifts = new List<string>(); var cursorShown = false; var hit = false;
            async Task Lift()
            {
                OpenInventory();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(InventoryOpen, "the inventory window opened");
                var area = _inventoryPanel!.GridAreaForSelfTest;
                if (area.Look is not null && _inventoryPanel.ArtMode)
                {
                    area.PressAt(AreaInventoryGridArea.SlotCentre(EquipmentSlot.Weapon));
                    Require(area.Held?.Entity == wielded.Entity, $"the wielded weapon is held in the window ({area.Held?.Entity})");
                    var (x, y) = AreaInventoryHole.Corner(AreaInventoryMode.Own);
                    area.ReleaseAt(new(x + AreaInventoryHole.Side / 2f, y + AreaInventoryHole.Side / 2f));
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    lifts.Add("round-view");
                }
                else { LiftToGameCursor(wielded.Entity, "smoke"); lifts.Add("direct"); }
                Require(GameCursorItemForSelfTest == wielded.Entity && !InventoryOpen,
                    $"the weapon is on the game cursor and the window closed ({GameCursorItemForSelfTest}, open {InventoryOpen}, {_inventoryStatus})");
                Require(session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == wielded.Entity), "it stays wielded until the throw");
                SyncCursorArt();
                if (CursorShownForSelfTest is not null && CursorHeldShownForSelfTest == wielded.Entity) cursorShown = true;
            }
            await Lift();
            OpenInventory();
            ProcessGameCursorItem();
            Require(GameCursorItemForSelfTest is null && session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == wielded.Entity),
                $"a window opened puts it back ({HeldThrowNoticeForSelfTest})");
            EndInventory();
            for (var attempt = 0; attempt < 4; attempt++)
            {
                // ARC-COMBAT-2425 (TT6, TW11): the first three throws press the critter itself (the object is the goal's target); the fourth presses its tile (a location only: the item lands there striking nothing).
                var tilePress = attempt == 3;
                Heal();
                AreaSmokePlace(map, map.Chart.ToChart(new(pick.Hero.X, pick.Hero.Y)));
                _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
                PublishWorldSelection();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                await Lift();
                _projectileEndsForSelfTest.Clear(); _thrownLandingsForSelfTest.Clear();
                _lastHeldThrowForSelfTest = null;
                HeroThrowSwingsForSelfTest.Clear(); ProjectileStepsForSelfTest.Clear();
                var started = ThrowGameCursorItem(World(pick.Target.Row), tilePress ? null : pick.Target.Row.Key);
                // ARC-DEV-182: the throw is goal 37 of the table: its swing plays to the action frame, then the session throws.
                for (var frames = 0; frames < 1500 && started && _lastHeldThrowForSelfTest is null && HeroRunsHost() is { ThrowRun: not null }; frames++)
                {
                    _areaSmokeTime++;
                    SpellSmokeTick();
                    WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                }
                var result = _lastHeldThrowForSelfTest;
                Require(started && result is { Disposition: GameSessionDisposition.Changed } && GameCursorItemForSelfTest is null
                    && !session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon),
                    $"the weapon is thrown from the cursor ({result?.Disposition} {result?.Failure}, {HeldThrowNoticeForSelfTest})");
                // ARC-RENDER-2035 (RH10, PF4): the thrown weapon object asks the weapon list's swing entry once (the entry plays when it has art) and its flight takes the steps of its projectile-speed entry (4 for none).
                var weaponProto = kit.Kind.Type == SessionItemType.Weapon ? (int?)kit.Kind.Prototype : null;
                var swingEntry = weaponProto is { } wp && WeaponHitEffectRules.Index(wp, WeaponHitEffectRules.Swing) is { } swingAt && _spellData?.WeaponEyeCandy is { } weaponList ? weaponList.At(swingAt) : null;
                Require(HeroThrowSwingsForSelfTest.Count == (weaponProto is null ? 0 : 1) && (weaponProto is null || HeroThrowSwingsForSelfTest[0].Prototype == weaponProto && ((!HeroThrowSwingsForSelfTest[0].Played || swingEntry?.Art is not null))),
                    $"the thrown weapon's swing entry was asked once for prototype {weaponProto} (asked {string.Join(",", HeroThrowSwingsForSelfTest)}, entry art {swingEntry?.Art})");
                Require(ProjectileStepsForSelfTest.Count == 1 && ProjectileStepsForSelfTest[0] == WeaponFlightSteps(weaponProto),
                    $"the flight takes the weapon's projectile-speed steps ({string.Join(",", ProjectileStepsForSelfTest)} for {WeaponFlightSteps(weaponProto)}, prototype {weaponProto})");
                for (var frames = 0; frames < 1500 && (_projectiles.Count > 0 || HeroRunsHost() is { ThrowRun: not null }); frames++)
                {
                    _areaSmokeTime++;
                    SpellSmokeTick();
                    WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                }
                Require(_projectiles.Count == 0 && _thrownLandingsForSelfTest.Count == 1 && _thrownLandingsForSelfTest[0].Disposition != GameSessionDisposition.Rejected,
                    $"the flight ended and the weapon landed ({_projectiles.Count} in flight, {_thrownLandingsForSelfTest.Count} landings)");
                var landing = _thrownLandingsForSelfTest[0];
                Require(session.QueryPlacedItems().Single(p => p.Entity == wielded.Entity).Cell == landing.Tile && !session.QueryItemInFlight(wielded.Entity)
                    && session.QueryShotsInFlight().Count == 0, $"it lies where the flight ended ({landing.Tile})");
                if (tilePress)
                {
                    // ARC-COMBAT-2435 (TW11): a throw that names no critter rolls as a throw at a location: a hit lands on the tile striking nothing, a miss flies toward its scattered tile.
                    var located = result!.Attack?.Resolution is { Refusal: AttackRefusal.None } rolled && rolled.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit;
                    Require(result.AtLocation && result.Attack?.Resolution is not null && (!located || landing.Tile == World(pick.Target.Row) && _projectileEndsForSelfTest.LastOrDefault().Struck is null),
                        $"a press on the critter's tile names no struck critter: it is rolled as a location throw and a hit lands on the tile, striking nothing (at location {result.AtLocation}, outcome {result.Attack?.Resolution?.Outcome}, landed {landing.Tile.X},{landing.Tile.Y})");
                    throws.Add($"tile-press:none:{landing.Tile.X},{landing.Tile.Y}");
                    Require(session.PickUpItem(session.Version, wielded.Entity, _ => SessionInsertVerdict.Accepted).Disposition == GameSessionDisposition.Changed
                        && session.Equip(session.Version, wielded.Entity, EquipmentSlot.Weapon, new(kit.Kind, [], false, wielded.Item), (_, _) => true,
                            _ => SessionInsertVerdict.Accepted, null, ItemTriggersNow()).Disposition == GameSessionDisposition.Changed, "the weapon is picked up and wielded again");
                    continue;
                }
                var outcome = result!.Attack?.Resolution?.Outcome;
                hit |= outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit;
                throws.Add($"{outcome?.ToString() ?? "unrolled"}:{_projectileEndsForSelfTest.LastOrDefault().Strike}:{landing.Tile.X},{landing.Tile.Y}");
                Require(session.PickUpItem(session.Version, wielded.Entity, _ => SessionInsertVerdict.Accepted).Disposition == GameSessionDisposition.Changed
                    && session.Equip(session.Version, wielded.Entity, EquipmentSlot.Weapon, new(kit.Kind, [], false, wielded.Item), (_, _) => true,
                        _ => SessionInsertVerdict.Accepted, null, ItemTriggersNow()).Disposition == GameSessionDisposition.Changed, "the weapon is picked up and wielded again");
            }
            GD.Print($"ARC-UI-063 native-smoke cursor-throw PASS map={_readyMapName} target={pick.Target.Entity} lifts={string.Join(",", lifts)}"
                + $" cursor={(cursorShown ? "held-art" : "NONE (no cursor or item art)")} hit={hit} throws={string.Join(",", throws)}");
            return new { Lifts = lifts, CursorShown = cursorShown, Hit = hit, Throws = throws };
        }

        void Heal()
        {
            // ARC-DEV-1839: a critical miss of a shot hurts the hero (5..12 hit points against the hero's 30), and the legs make dozens of shots, so the hero is healed with the target; unhealed, the
            // misses of the throws and boomerang legs add up on a map battery's hero until one kills it and the next attack click is refused (the hero cannot act).
            if (session.QueryHeroLife() is { Status.IsDead: false }) session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            var healed = session.Heal(session.Version, pick.Target.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            if (healed.Disposition == GameSessionDisposition.Rejected) GD.Print($"ARC-COMBAT-015 ranged smoke heal refused failure={healed.Failure}");
            SyncAreaCombatBodies();
        }

        // ARC-COMBAT-2524: the combat click on the target with the lent default-throw dagger wielded, run frame by frame until the throw goal's action frame threw the item: the session's throw (no attack goal is made).
        async Task<SessionHeroThrowResult?> ThrowClickOnce(AreaCombatTarget target) => await ThrowClickOnceBy(() => AttackCritterClick(target, false, false));

        async Task<SessionHeroThrowResult?> ThrowClickOnceBy(Func<bool> click)
        {
            _lastHeldThrowForSelfTest = null;
            CancelAreaAttack(null);
            Require(click(), "the click belongs to combat");
            Require(_attack is null && HeroRunsHost()?.ThrowRun is not null, $"the click starts the throw goal, no attack goal: {_attackNotice} {_heldThrowNotice}");
            for (var frames = 0; frames < 4000 && _lastHeldThrowForSelfTest is null; frames++)
            {
                _areaSmokeTime++; SmokeTickHeroRuns();
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            var thrown = _lastHeldThrowForSelfTest;
            // A critical miss stunned the hero: as ShootOnce, the smoke cuts the run so the next throw can start.
            HeroRunsHost()?.LoseAll("SMOKE_STUN_CUT");
            Require(thrown is not null, $"the throw goal threw ({_heldThrowNotice})");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            return thrown;
        }

        // One attack goal on the target, run frame by frame until its first hit.
        async Task<SessionAttackResult?> ShootOnce(AreaCombatTarget target)
        {
            _lastCritterAttackForSelfTest = null;
            CancelAreaAttack(null);
            _attack = new(target, target.Build.Combat!, null);
            StartAttackGoal(_attack);
            AttackSettleForSelfTest();
            Require(_attack is not null && !AttackApproaching && _attack.Player is not null, $"the attack starts without a walk: {_attackNotice}");
            if (_attack!.Player is not null) lastStart = (_attack.Animation, _attack.Action);
            // ARC-DEV-237: the goal is kept by reference: a critical miss that stuns the hero (a run of the table since ARC-DEV-187) interrupts the attack run and clears _attack at once, after the hit was counted.
            var shot = _attack!;
            for (var frames = 0; frames < 4000 && _attack is not null && shot.Attacks == 0; frames++)
            {
                _areaSmokeTime++; SmokeTickHeroRuns();
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            var attacks = shot.Attacks;
            CancelAreaAttack(null);
            // A critical miss stunned the hero: the goal's own step needs the area clock, so the smoke cuts the stun run (its end node clears the bit) and the next shot can start.
            HeroRunsHost()?.LoseAll("SMOKE_STUN_CUT");
            Require(attacks == 1, $"one hit ran (attacks {attacks}, notice {_attackNotice})");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            return _lastCritterAttackForSelfTest;
        }
    }
}
