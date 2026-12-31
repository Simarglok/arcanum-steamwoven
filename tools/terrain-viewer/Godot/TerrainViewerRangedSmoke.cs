using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{

    private const int LentBowRange = 10;
    // ARC-COMBAT-016: the projectile art the smoke lends its bow: scenery number 0, the art of every installed bow (combat census).
    private const int LentMissileArt = 0x40000000;

    // Native observation with --hero, in map mode (or alone with ARC_AREA_MAP_SMOKE_ONLY=ranged): what of the hero's ranged attack is still windowed. No kit holds a bow, so the stage lends the wielded kit weapon
    // a bow's values (range 10, no ammunition) and restores the weapon afterwards; the hero stands 3..6 cells from a living NPC with combat values on a cell with a clear shot. The arrow is checked to be drawn
    // while it flies; then the boomerang's drawn attack and one throw from the cursor (the inventory lift, the cursor art, the swing effect, the item's drawing). The shot, the approach, the projectile rules,
    // the saved flight, the expert bow, the trap's shot and the boomerang's flight (ARC-DEV-4762, ARC-DEV-4774, QuestScenarioHeroShotRealDataTests) and the "default throws" and cursor throws (ARC-DEV-4777,
    // QuestScenarioDefaultThrowRealDataTests) are headless. NONE on a map without such cells.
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
            var firesOn = await FiresOnInOneSwing();
            Require(Wear(bow), "the kit weapon takes the lent bow's values again");
            var made = await MadeBowsArrow();
            Require(Wear(bow), "the kit weapon takes the lent bow's values again");
            var corpse = session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == wielded.Entity) ? await ArrowAtCorpse()
                : "NONE (a critical miss took the lent weapon)";
            var boomerangs = session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == wielded.Entity) ? await DrawnBoomerang()
                : "NONE (a critical miss took the lent weapon)";
            var cursorThrow = session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == wielded.Entity) ? await CursorThrow()
                : "NONE (a critical miss took the lent weapon)";
            ToggleCombatMode();
            GD.Print("ARC-COMBAT-015 native-smoke ranged PASS " + System.Text.Json.JsonSerializer.Serialize(new {
                Map = _readyMapName, Target = pick.Target.Entity, Hero = new[] { pick.Hero.X, pick.Hero.Y }, Npcs = npcs.Length,
                Arrow = flights, FiresOn = firesOn, MadeBow = made, Corpse = corpse, Boomerangs = boomerangs, CursorThrow = cursorThrow,
                Parity = "NOT_VERIFIED (rules read in the original executable; no original-runtime run)" }));
        }
        finally
        {
            CancelAreaAttack(null);
            PutBackGameCursorItem("the smoke ended");
            _lentMissileArtForSelfTest = null;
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

        // Ledger ARC-COMBAT-6797: an installed bow fires on within one swing and turns to the target each time; in a round the same swing gives one shot (the rule's test). ARC_FIRES_ON_CAPTURE names a path
        // prefix: the swing's frames as they are, and with the repeat held back, for the before and after picture.
        async Task<object> FiresOnInOneSwing()
        {
            _lentMissileArtForSelfTest = LentMissileArt;
            var capture = System.Environment.GetEnvironmentVariable("ARC_FIRES_ON_CAPTURE");
            var (_, item, wearable) = WieldInstalledBow();
            async Task<(int Shots, int Swings, int Turns, long[] AtMs)> Swing(string name, bool held, int wanted)
            {
                // frames: counts tries, not time; a critical miss takes the bow or stuns the hero, and the swing is made again
                for (var tries = 0; tries < 20; tries++)
                {
                    Heal(); ClearAreaProjectiles("the next swing");
                    // A critical miss took the bow of the try before.
                    if (!session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == item)) (_, item, wearable) = WieldInstalledBow();
                    AreaSmokePlace(map, map.Chart.ToChart(new(pick.Hero.X, pick.Hero.Y)));
                    PublishWorldSelection();
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    CancelAreaAttack(null);
                    // The count goes on from the time the world has seen, else the world's clock, and the drawn swing with it, stands still until the count has caught up.
                    _areaSmokeTime = Math.Max(_areaSmokeTime, SelfTestFrameClock.StageStart(0, WorldTime, _worldGridInput.Newest, _worldActor.Session?.State.Time) * 20);
                    var goal = _attack = new(pick.Target, pick.Target.Build.Combat!, null);
                    StartAttackGoal(goal);
                    AttackSettleForSelfTest();
                    Require(goal.Player is not null, $"the attack starts without a walk: {_attackNotice}");
                    if (goal.Player!.FireOnTiming is null) return (0, 0, 0, []);
                    if (held) goal.SwingWeapon = "-";
                    var (player, began, turns, swings) = (goal.Player, _areaSmokeTime, 0, 1);
                    var at = new List<long>();
                    var away = false;
                    // frames: each iteration steps the smoke's own clocks by 50 ms
                    for (var frames = 0; frames < 400 && _attack == goal && goal.Attacks < wanted; frames++)
                    {
                        var before = goal.Attacks;
                        _areaSmokeTime++; SmokeTickHeroRuns();
                        WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                        if (goal.Player is { } playing && !ReferenceEquals(playing, player)) { player = playing; swings++; if (held) goal.SwingWeapon = "-"; }
                        // Turned away after a shot, the hero comes round at the rewind and not before.
                        if (away && _worldActor.StandingFacing == HeroOctantToward(pick.Target.Row)) { turns++; away = false; }
                        if (goal.Attacks > before)
                        {
                            at.Add((_areaSmokeTime - began) * 50L);
                            var (shownFrame, action) = (goal.Player?.Playback.Frame ?? -1, goal.Player?.Clip.ActionFrame ?? -1);
                            // A critical miss that stuns the hero ends the attack and its pose in the same frame.
                            Require(_attack != goal || Math.Abs(shownFrame - action) <= 1 && _worldActor.AttackPose?.Frame is { } posed && Math.Abs(posed - action) <= 1, $"shot {goal.Attacks} is drawn on the action frame ({shownFrame}, pose {_worldActor.AttackPose}, action {action})");
                            if (!held) { _worldActor.TurnInPlace((HeroOctantToward(pick.Target.Row) + 4) % 8); away = true; }
                        }
                        if (string.IsNullOrWhiteSpace(capture) || frames >= 60) continue;
                        SyncAreaCombatBodies();
                        _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                        if (_hud is not null) _hud.Visible = false;
                        for (var shown = 0; shown < 2; shown++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                        using var image = GetViewport().GetTexture().GetImage();
                        Require(image.SavePng($"{capture}-{name}-{frames:00}.png") == Error.Ok, "the capture was saved");
                    }
                    CancelAreaAttack(null);
                    HeroRunsHost()?.LoseAll("SMOKE_STUN_CUT");
                    if (goal.Attacks >= wanted) return (goal.Attacks, swings, turns, [.. at]);
                }
                return (0, 0, 0, []);
            }
            var hud = _hud?.Visible ?? true;
            try
            {
                var on = await Swing("after", held: false, 3);
                if (on.Shots == 0) { GD.Print($"ARC-COMBAT-6797 native-smoke fires-on NONE map={_readyMapName} (the body has no bow ART that fires on, or a critical miss took the weapon)"); return "NONE"; }
                Require(on is { Shots: 3, Swings: 1, Turns: 2 }, $"three shots of one swing, each after a turn to the target ({on.Shots} shots, {on.Swings} swings, {on.Turns} turns)");
                if (!string.IsNullOrWhiteSpace(capture)) await Swing("before", held: true, 3);
                GD.Print($"ARC-COMBAT-6797 native-smoke fires-on PASS map={_readyMapName} shots={on.Shots} swings={on.Swings} at={string.Join(",", on.AtMs)}");
                return new { on.Shots, on.Swings, on.AtMs };
            }
            finally { if (_hud is not null) _hud.Visible = hud; ClearAreaProjectiles("the swing was seen"); DropInstalledBow(item, wearable); }
        }

        // The hero is given the first plain installed bow and wields it, without a need for arrows.
        (int Number, string Item, SessionWearableItem Wearable) WieldInstalledBow()
        {
            if (session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon))
                Require(session.Unequip(session.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted, null, ItemTriggersNow()).Disposition == GameSessionDisposition.Changed, "the lent bow is put away");
            // The first plain bow of the installed weapon prototypes (6001 up): no script, no spell.
            var (number, fields) = Enumerable.Range(6001, 200).Select(prototype => (Number: prototype, Fields: PrototypeItems()?.Fields(prototype)))
                .FirstOrDefault(bow => bow.Fields is { Weapon: { Skill: Arcanum.Data.Combat.CombatWeaponSkill.Bow, MissileArt: not Arcanum.Data.Combat.CombatWeaponFields.NoMissileArt }, Object.ScriptPoints.Count: 0 });
            Require(fields is not null, "an installed bow has a projectile art");
            var item = session.CreateItemForHero(session.Version, new(SessionItemType.Weapon, number, fields!.Object.Name, fields.Object.Description), _ => SessionInsertVerdict.Accepted).Item;
            var wearable = item is null ? null : _inventoryHost!.Wearable(session, item, _areaKitWear);
            Require(wearable?.Item.Weapon is not null, $"the hero holds the bow ({item})");
            // The stage carries no arrows.
            var worn = session.Equip(session.Version, item!, EquipmentSlot.Weapon, wearable! with { Item = wearable.Item with { Weapon = wearable.Item.Weapon! with { AmmoType = null, AmmoConsumption = 0 } } }, (_, _) => true,
                _ => SessionInsertVerdict.Accepted, null, ItemTriggersNow());
            Require(worn.Disposition == GameSessionDisposition.Changed, $"the hero wields the bow ({worn.Failure} {worn.Verdict})");
            return (number, item!, wearable!);
        }

        void DropInstalledBow(string item, SessionWearableItem wearable)
        {
            if (session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon)) session.Unequip(session.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted, null, ItemTriggersNow());
            if (!session.IsItemDestroyed(item)) session.DestroyItem(session.Version, item, new(wearable.Item.HitPoints, 0, 0, false));
        }

        // Ledger PF2: an installed bow the hero was given, no art lent: its arrow comes from the bow's own values through the viewer's hosts. ARC_RANGED_CAPTURE names a path prefix for the first frames after the shot.
        async Task<object> MadeBowsArrow()
        {
            _lentMissileArtForSelfTest = null;
            Heal();
            AreaSmokePlace(map, map.Chart.ToChart(new(pick.Hero.X, pick.Hero.Y)));
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            var (number, item, wearable) = WieldInstalledBow();
            PublishWorldSelection();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var result = await ShootOnce(pick.Target);
            var flew = result?.Shot is { } && _projectiles.Count == 1;
            var (drawn, frames) = (0, 0);
            async Task Frame()
            {
                if (_projectileBodies.Count > 0) drawn++;
                _areaSmokeTime++; frames++;
                SpellSmokeTick();
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
                if (frames > 12 || System.Environment.GetEnvironmentVariable("ARC_RANGED_CAPTURE") is not { Length: > 0 } capture) return;
                var hud = _hud?.Visible ?? true;
                if (_hud is not null) _hud.Visible = false;
                _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                for (var shown = 0; shown < 2; shown++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using var image = GetViewport().GetTexture().GetImage();
                Require(image.SavePng($"{capture}-made-bow-{frames:00}.png") == Error.Ok, "the capture was saved");
                if (_hud is not null) _hud.Visible = hud;
            }
            while (frames < 12 || frames < 400 && _projectiles.Count > 0) await Frame();
            Require(flew, $"the made bow's shot flies ({result?.Failure} {result?.Resolution?.Outcome})");
            Require(_projectiles.Count == 0 && drawn > 0, $"its arrow was drawn while it flew ({drawn} frames, {_projectiles.Count} in flight)");
            DropInstalledBow(item, wearable);
            _lentMissileArtForSelfTest = LentMissileArt;
            Heal();
            GD.Print($"ARC-COMBAT-016 native-smoke made-bow PASS map={_readyMapName} prototype={number} target={pick.Target.Entity} drawn={drawn}");
            return new { Prototype = number, DrawnFrames = drawn };
        }

        // ARC-MAGIC-5736 (PF17): an arrow decided a hit meets a target that died on the way: Original strikes the corpse (its blood shows, nothing is hurt), Steamwoven refuses. ARC_RANGED_CAPTURE names a path prefix for the first frames after the strike in each mode.
        async Task<object> ArrowAtCorpse()
        {
            // The target must rise again for the next shot; a map without such a one in reach has none.
            (AreaCombatTarget Target, CellCoord Hero)? found = null;
            var commands = area.Plan.Commands.Where(c => c.Identity is not null).ToDictionary(c => c.Identity!.Value);
            foreach (var target in npcs.Where(t => commands.TryGetValue(t.Row.Key, out var body) && !_canvas!.AreaHiddenOf(body)))
                if (target.Build.Combat!.Target.Facts!.Traits is var traits && (traits & (LifeTraits.Unresurrectable | LifeTraits.Unrevivifiable | LifeTraits.Invulnerable | LifeTraits.Stoned)) == 0 && Shooting(target, 3, 6) is { } cell)
                { found = (target, cell); break; }
            if (found is not { } prey) return "NONE (no target that can rise again in reach)";
            var before = session.Rules.Mode;
            void Raise()
            {
                Heal();
                session.Heal(session.Version, prey.Target.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                SyncAreaCombatBodies();
            }
            var capture = System.Environment.GetEnvironmentVariable("ARC_RANGED_CAPTURE");
            var seen = new List<string>();
            var hud = _hud?.Visible ?? true;
            void Frame()
            {
                _areaSmokeTime++;
                SpellSmokeTick();
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            bool Blood() => ShownEyeCandyHost?.Shown().Any(o => o.Owner == prey.Target.Entity) == true;
            try
            {
                foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
                {
                    session.SelectRules(mode);
                    // The hosts of the other mode are built again before an attack starts.
                    for (var f = 0; f < 4; f++) Frame();
                    // frames: counts shots, not time; a miss or a critical hit is shot again, and each flight runs on the smoke's own clock
                    for (var attempt = 0; attempt < 30; attempt++)
                    {
                        if (!session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == wielded.Entity)) return "NONE (a critical miss took the lent weapon)";
                        Raise();
                        // frames: the blood of an earlier hit (the drawn arrow's, when it hit this target) ends before the shot, so that blood seen later is the corpse's
                        var cleared = 0;
                        while (cleared < 400 && Blood()) { Frame(); cleared++; }
                        Require(!Blood(), "the blood of an earlier hit ended");
                        if (cleared > 0) GD.Print($"ARC-MAGIC-5736 arrow-at-corpse waited {cleared} frames for the blood of an earlier hit");
                        Require(session.QueryLife(prey.Target.Build.Combat!.Target).View!.Status.IsDead == false, "the target stands");
                        AreaSmokePlace(map, map.Chart.ToChart(new(prey.Hero.X, prey.Hero.Y)));
                        PublishWorldSelection();
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                        if (await ShootOnce(prey.Target) is not { Resolution.Outcome: AttackOutcome.Hit, Shot: not null } || _projectiles.Count != 1) { ClearAreaProjectiles("no plain hit"); continue; }
                        session.ApplyDamage(session.Version, prey.Target.Build.Combat!.Target, new LifeDamage { HitPoints = 100_000 });
                        SyncAreaCombatBodies();
                        Require(session.QueryLife(prey.Target.Build.Combat!.Target).View!.Status.IsDead, "the target died before the arrow arrived");
                        Require(!Blood(), "no blood shows before the arrow arrives");
                        // The launch left its own result here; only the arrow's strike may fill it again.
                        _lastCritterAttackForSelfTest = null;
                        for (var frames = 0; frames < 400 && _projectiles.Count > 0; frames++) Frame();
                        Require(_projectiles.Count == 0, $"{mode}: the arrow arrived");
                        FlushSpellLog(null);
                        var strike = _lastCritterAttackForSelfTest;
                        var original = mode == RuleMode.Original;
                        Require(strike is not null && strike.Corpse == original && strike.Life is null, $"{mode}: corpse={strike?.Corpse} {strike?.Resolution?.Refusal}");
                        Require(Blood() == original, $"{mode}: blood on the corpse: {Blood()}");
                        if (!string.IsNullOrWhiteSpace(capture))
                        {
                            if (_hud is not null) _hud.Visible = false;
                            _camera!.ResetWorld(WorldAnchor, WorldViewport, 1);
                            for (var f = 0; f < 6; f++)
                            {
                                Frame();
                                for (var shown = 0; shown < 2; shown++) await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                                using var image = GetViewport().GetTexture().GetImage();
                                Require(image.SavePng($"{capture}-{mode}-{f}.png") == Error.Ok, "the capture was saved");
                            }
                        }
                        // The blood and the fall end before the target is raised for the next shot.
                        for (var f = 0; f < 80; f++) Frame();
                        seen.Add(mode.ToString());
                        break;
                    }
                }
            }
            finally { session.SelectRules(before); if (_hud is not null) _hud.Visible = hud; Raise(); }
            Require(seen.Count == 2, $"a plain hit in each mode ({string.Join(",", seen)})");
            GD.Print($"ARC-MAGIC-5736 native-smoke arrow-at-corpse PASS map={_readyMapName} target={prey.Target.Entity}");
            return seen;
        }

        // ARC-COMBAT-019 (drawing only; the flight, the return and the hero's response are headless): the lent boomerang attacks with the body's throw ART (ARC-RENDER-039, a returning weapon, WA4).
        async Task<object> DrawnBoomerang()
        {
            Require(Wear(wielded.Item with { Weapon = wielded.Item.Weapon! with { Skill = CombatSkill.Throwing, Range = LentBowRange, MagicRange = 0, AmmoType = null, AmmoConsumption = 0 } }),
                "the kit weapon takes the lent boomerang's values");
            _lentMissileArtForSelfTest = LentMissileArt;
            Heal();
            AreaSmokePlace(map, map.Chart.ToChart(new(pick.Hero.X, pick.Hero.Y)));
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            PublishWorldSelection();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ShootOnce(pick.Target);
            Require(lastStart == (Arcanum.Simulation.Equipment.WeaponArtRules.ThrowAnimation, ActorDiagnosticAction.Throw),
                $"the boomerang plays the throw ({lastStart.Animation} {lastStart.Action}, throw ART {_worldActor.Profile.Throw is not null})");
            ClearAreaProjectiles("the drawn boomerang was seen");
            GD.Print($"ARC-COMBAT-019 native-smoke boomerang-art PASS map={_readyMapName} target={pick.Target.Entity}");
            return "throw ART";
        }

        // ARC-UI-063 (windowed stub; the throws themselves are headless, ARC-DEV-4777): the kit weapon, with its own values back, is lifted onto the game cursor: from the inventory window's round view in its
        // original look (IW18), or straight from the window without the art. A window opened while it is held puts it back (the item never left the slot). Then it is thrown once at the target: the weapon's
        // swing entry is asked, the item is not drawn while it flies and is drawn where it lands.
        async Task<object> CursorThrow()
        {
            Require(Wear(wielded.Item), "the kit weapon has its own values back");
            var lift = ""; var cursorShown = false;
            async Task Lift()
            {
                OpenInventory();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Require(InventoryOpen, "the inventory window opened");
                var area = _inventoryPanel!._area;
                if (area.Look is not null && _inventoryPanel.ArtMode)
                {
                    area.PressAt(AreaInventoryGridArea.SlotCentre(EquipmentSlot.Weapon));
                    Require(area.Held?.Entity == wielded.Entity, $"the wielded weapon is held in the window ({area.Held?.Entity})");
                    var (x, y) = AreaInventoryHole.Corner(AreaInventoryMode.Own);
                    area.ReleaseAt(new(x + AreaInventoryHole.Side / 2f, y + AreaInventoryHole.Side / 2f));
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    lift = "round-view";
                }
                else { LiftToGameCursor(wielded.Entity, "smoke"); lift = "direct"; }
                Require(GameCursorItemForSelfTest == wielded.Entity && !InventoryOpen,
                    $"the weapon is on the game cursor and the window closed ({GameCursorItemForSelfTest}, open {InventoryOpen}, {_inventoryStatus})");
                Require(session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == wielded.Entity), "it stays wielded until the throw");
                SyncCursorArt();
                if (CursorShownForSelfTest is not null && CursorHeldShownForSelfTest == wielded.Entity) cursorShown = true;
            }
            await Lift();
            _itemSounds.Clear();
            OpenInventory();
            ProcessGameCursorItem();
            Require(GameCursorItemForSelfTest is null && session.QueryEquipment().Worn.Any(w => w.Slot == EquipmentSlot.Weapon && w.Entity == wielded.Entity),
                $"a window opened puts it back ({HeldThrowNoticeForSelfTest})");
            RequireHeardItemSounds("a window opened over the held item", $"drop {wielded.Entity}");
            EndInventory();
            Heal();
            AreaSmokePlace(map, map.Chart.ToChart(new(pick.Hero.X, pick.Hero.Y)));
            _areaSmokeTime *= 20; _worldTestTime = SimulationTime.At(_areaSmokeTime, 20);
            PublishWorldSelection();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            // A right click, and another item lifted from the bar (here the same one, which goes back first; ARC-UI-6493).
            await Lift();
            _itemSounds.Clear();
            // The world's input opens again a few neutral frames after the window closed.
            for (var frames = 0; frames < 60 && !WorldClickInputOpen; frames++)
            {
                _areaSmokeTime++;
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            Require(WorldClickInputOpen, $"the game view takes a right click (focused={_worldFocused} gameView={GameViewModeOpen} uiFocus={WorldUiFocus} plan={_readyActorPlan is not null} gate={_worldGate.IsOpen} lifecycle={_worldLifecycleSession is not null})");
            GameCursorRightRelease();
            Require(GameCursorItemForSelfTest is null, "a right click puts it back");
            RequireHeardItemSounds("a right click", $"drop {wielded.Entity}");
            Require(HoldItemOnGameCursor(wielded.Entity, "smoke") is null, "the weapon is lifted from the bar");
            RequireHeardItemSounds("a lift from the bar");
            Require(HoldItemOnGameCursor(wielded.Entity, "smoke") is null && GameCursorItemForSelfTest == wielded.Entity, "it is lifted again");
            RequireHeardItemSounds("another lift", $"drop {wielded.Entity}");
            PutBackGameCursorItem("smoke");
            // Dragged off the hotkey bar: the press that throws it puts it back first (ledger ARC-UI-6502).
            Require(HoldItemOnGameCursor(wielded.Entity, "hotkey-drag") is null && _gameCursorItem is { Dragged: true }, "the weapon is on the cursor as dragged off the bar");
            _itemSounds.Clear();
            _thrownLandingsForSelfTest.Clear();
            _lastHeldThrowForSelfTest = null;
            HeroThrowSwingsForSelfTest.Clear();
            _worldActor.TurnInPlace((HeroOctantToward(pick.Target.Row) + 4) % 8);
            var started = ThrowGameCursorItem(World(pick.Target.Row), pick.Target.Row.Key);
            RequireHeardItemSounds("the throw of an item dragged off the hotkey bar", $"drop {wielded.Entity}");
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
            // ARC-RENDER-2035 (RH10, PF4): the thrown weapon object asks the weapon list's swing entry once (the entry plays when it has art).
            var weaponProto = kit.Kind.Type == SessionItemType.Weapon ? (int?)kit.Kind.Prototype : null;
            var swingEntry = weaponProto is { } wp && WeaponHitEffectRules.Index(wp, WeaponHitEffectRules.Swing) is { } swingAt && _spellData?.WeaponEyeCandy is { } weaponList ? weaponList.At(swingAt) : null;
            Require(HeroThrowSwingsForSelfTest.Count == (weaponProto is null ? 0 : 1) && (weaponProto is null || HeroThrowSwingsForSelfTest[0].Prototype == weaponProto && ((!HeroThrowSwingsForSelfTest[0].Played || swingEntry?.Art is not null))),
                $"the thrown weapon's swing entry was asked once for prototype {weaponProto} (asked {string.Join(",", HeroThrowSwingsForSelfTest)}, entry art {swingEntry?.Art})");
            var hidden = false;
            if (_projectiles.Count > 0)
            {
                SyncAreaGroundBodies();
                Require(!_groundBodies.ContainsKey(PlacedKey(runtime, wielded.Entity)), "the thrown weapon is not drawn on the ground while it flies");
                hidden = true;
            }
            for (var frames = 0; frames < 1500 && (_projectiles.Count > 0 || HeroRunsHost() is { ThrowRun: not null }); frames++)
            {
                _areaSmokeTime++;
                SpellSmokeTick();
                WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .05, true, SimulationTime.At(_areaSmokeTime, 20));
            }
            RequireHeroFaces(pick.Target.Row, "after the throw");
            Require(_projectiles.Count == 0 && _thrownLandingsForSelfTest.Count == 1, $"the flight ended and the weapon landed ({_projectiles.Count} in flight, {_thrownLandingsForSelfTest.Count} landings)");
            SyncAreaGroundBodies();
            var drawn = _groundBodies.ContainsKey(PlacedKey(runtime, wielded.Entity));
            // The kit item has no row on the map; a throw pressed on its drawn body names it where it lies.
            Require(!drawn || Flights.PressedRow(session, PlacedKey(runtime, wielded.Entity)) is { } lying && session.QueryPlacedItems().Single(p => p.Entity == wielded.Entity).Cell is var lies
                && lying.WorldX == lies.X && lying.WorldY == lies.Y && Flights.HeroThrowThing(session, lies, lies, PlacedKey(runtime, wielded.Entity))?.Object?.Entity == wielded.Entity,
                "a throw at the landed weapon names it");
            Require(session.PickUpItem(session.Version, wielded.Entity, _ => SessionInsertVerdict.Accepted).Disposition == GameSessionDisposition.Changed
                && session.Equip(session.Version, wielded.Entity, EquipmentSlot.Weapon, new(kit.Kind, [], false, wielded.Item), (_, _) => true,
                    _ => SessionInsertVerdict.Accepted, null, ItemTriggersNow()).Disposition == GameSessionDisposition.Changed, "the weapon is picked up and wielded again");
            GD.Print($"ARC-UI-063 native-smoke cursor-throw PASS map={_readyMapName} target={pick.Target.Entity} lift={lift}"
                + $" cursor={(cursorShown ? "held-art" : "NONE (no cursor or item art)")} hidden={hidden} drawn={drawn}");
            return new { Lift = lift, CursorShown = cursorShown, Hidden = hidden, Drawn = drawn };
        }

        void Heal()
        {
            // ARC-DEV-1839: a critical miss of a shot hurts the hero (5..12 hit points against the hero's 30), and the legs make several shots, so the hero is healed with the target; unhealed, the
            // misses of the shots and throws add up on a map battery's hero until one kills it and the next attack click is refused (the hero cannot act).
            if (session.QueryHeroLife() is { Status.IsDead: false }) session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            var healed = session.Heal(session.Version, pick.Target.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
            if (healed.Disposition == GameSessionDisposition.Rejected) GD.Print($"ARC-COMBAT-015 ranged smoke heal refused failure={healed.Failure}");
            SyncAreaCombatBodies();
        }

        // One attack goal on the target, run frame by frame until its first hit.
        async Task<SessionAttackResult?> ShootOnce(AreaCombatTarget target)
        {
            _lastCritterAttackForSelfTest = null;
            CancelAreaAttack(null);
            _attack = new(target, target.Build.Combat!, null);
            _worldActor.TurnInPlace((HeroOctantToward(target.Row) + 4) % 8);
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
            RequireHeroFaces(target.Row, "after the shot");
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            return _lastCritterAttackForSelfTest;
        }
    }

    // The octant from the hero's tile toward the row's live one, as an act turns him.
    private int HeroOctantToward(AreaObjectRecord row) =>
        LineOfFireRules.Rotation(HeroWorldCell()!.Value, LiveWorldCell(row) is var (x, y) ? new CellCoord(checked((int)x), checked((int)y)) : default);

    // With no pose left the hero is drawn facing whom he struck, and the session holds the same direction (a save, a blow from behind).
    private void RequireHeroFaces(AreaObjectRecord row, string when)
    {
        var (toward, drawn, stored) = (HeroOctantToward(row), _worldActor.State.Facing, _areaSession!.QueryActor().Facing);
        if (_worldActor.AttackPose is not null || drawn != toward || (int)stored != toward)
            throw new InvalidOperationException($"ARC-COMBAT-6782 smoke: {when} the hero faces {drawn} (stored {stored}, pose {_worldActor.AttackPose}) and not {toward}");
        GD.Print($"ARC-COMBAT-6782 hero-faces {when} octant={drawn}");
    }
}
