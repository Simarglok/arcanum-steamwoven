using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4455 scenarios (<c>DAT_ROOT</c>, the game folder; viewer rules S1b): the game-state half of the retired windowed smoke stage <c>item-aim</c> (ARC-DEV-365), headless over the kit's world: the item
/// cursor's mask and pick (IA3, IA5, IA6, IA8), the use goals 39 and 41 on a tile or an NPC, the script trap device arming a marker on a free tile and its refusals (mes\trap.mes 2 and 3), the timed bomb, the healing
/// kit on a hurt NPC and the lockpicks on a locked container (goal 33). The decisions are <see cref="AreaItemAimHost"/>'s (Arcanum.World), the viewer's own class; the cursor's drawing, the pixel pick, mode 16 and the
/// Identify sheet stay in the windowed stub. Ids, counts and outcomes only.
/// </summary>
[TestClass]
public sealed class QuestScenarioItemAimRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    // The stage's hero: the town window's revealed cell (the stage runs on the town sector of the main map).
    private static readonly CellCoord Town = new(90208, 84128);

    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : "";

    private static int Distance(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    private static CellCoord WorldOf(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));

    // The nearest living NPC of the window that has a cell on the cast host and (optionally) can be hurt: the stage's patient and target.
    private static (AreaObjectRecord Row, string Id) NearestNpc(QuestWorld world, bool hurtable)
    {
        var caster = world.Caster!;
        var map = world.AimLive.CastMap!;
        return world.Area.Snapshot.Objects.Where(row => row.Type == 16 && row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null)
            .Select(row => (Row: row, Id: map.IdOf(row.Key)))
            .Where(o => o.Id is not null && caster.Facts(o.Id) is { } facts && facts.Location != SpellLocation.None
                && (!hurtable || ((facts.ObjectFlags & SpellTargetObject.Invulnerable) == 0
                    && caster.LifeTarget(o.Id) is { } life && world.Session.QueryLife(life).View is { Status: { IsDead: false, MaxHitPoints: > 10 } })))
            .OrderBy(o => Distance(WorldOf(o.Row), world.HeroCell)).Select(o => (o.Row, o.Id!)).FirstOrDefault();
    }

    private static void OpenCursor(QuestWorld world, string item)
    {
        var live = world.AimLive;
        live.WindowIsOpen = true;
        var facts = world.Inventory.UseFacts(world.Session, item, null)!;
        world.ItemAim.Open(item, facts);
        Assert.IsFalse(live.WindowIsOpen, $"the use icon closed the window: {world.ItemAim.Last}");
        Assert.IsTrue(world.ItemAim.Current is { } aim && aim.Item == item && live.CursorIsOpen, $"the use icon opened the item cursor: {world.ItemAim.Last}");
    }

    [TestMethod, TestCategory("RealData")]
    public void The_item_cursor_picks_a_tile_and_an_NPC_and_the_script_trap_the_bomb_and_their_refusals_run()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, Town);
        world.StartAi(); // the frame's goal steps of the hero's runs are routed once the AI host is up, as in the viewer
        var session = world.Session;
        var aim = world.ItemAim;
        var caster = world.Caster;
        Assert.IsNotNull(caster, "the module's spell data loads and the cast host stands on the shown map");
        var mapId = new SessionMapId(world.MapNumber);
        var trap = world.Give(15100);
        Assert.IsTrue(world.Inventory.UseFacts(session, trap, null) is { NeedsTarget: true, TrapDevice: true, NoRangedUse: true }, "prototype 15100 reads as a trap device that needs a target and has no ranged use");

        // 1. The cursor opens from the use icon (mode 16, mask object or tile, IA3) and a right press cancels it (IA5).
        OpenCursor(world, trap);
        Assert.AreEqual(SpellUiRules.ObjectBit | SpellUiRules.TileBit, aim.Current!.Mask, "the mask is object or tile (IA3)");
        world.AimLive.CloseCursor();
        Assert.IsTrue(aim.Current is null && !world.AimLive.CursorIsOpen, "the cancel closed the cursor");
        Assert.IsTrue(world.Held().Contains(trap), "the cancelled use keeps the device");

        // 2. A press on a tile three to eight cells away (the pick of the cursor's mask): the cursor closes, goal 41 walks the hero next to it and the device is used there (IA6, IA9).
        var hero = world.HeroCell;
        CellCoord? tile = null;
        for (var d = 3; d <= 8 && tile is null; d++)
            for (var dx = -d; dx <= d && tile is null; dx++)
                for (var dy = -d; dy <= d && tile is null; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != d) continue;
                    var candidate = new CellCoord(hero.X + dx, hero.Y + dy);
                    if (world.Chart.Contains(world.Chart.ToChart(new(candidate.X, candidate.Y))) && aim.TileApproach(candidate, 1) is { } approach && approach != hero) tile = candidate;
                }
        Assert.IsNotNull(tile, "a standable tile three to eight cells from the hero");
        var spot = tile.Value;
        OpenCursor(world, trap);
        aim.ForgetLast(); aim.ForgetScriptTrap();
        Assert.AreEqual(new AreaItemAimForecast(spot, 0) { OnGround = true }, aim.Forecast(aim.Current!, null, new SpellLocation(checked((uint)spot.X), checked((uint)spot.Y))), "it is told that he walks up to the tile and pays nothing for the use");
        aim.Press(aim.PickAt(aim.Current!, null, new SpellLocation(checked((uint)spot.X), checked((uint)spot.Y))), false, false);
        Assert.IsTrue(!world.AimLive.CursorIsOpen && aim.Current is null, "the press closed the cursor (IA5)");
        Assert.IsTrue(aim.Last is { } pressed && pressed.Contains("goal 41", StringComparison.Ordinal), $"the press started the tile use, goal 41: {aim.Last}");
        Assert.AreEqual(GoalType.UseItemOnTile, world.Actions.Runs.ItemUseRun?.Bottom.Goal, "the hero holds the item-use run");
        Assert.IsTrue(world.WaitUntil(() => aim.LastScriptTrapUse is not null, 6000), $"the use ran at the end of the walk: run {world.Actions.Runs.ItemUseRun?.Bottom.Goal} hero {world.HeroCell} -> {spot} notices {string.Join(" | ", world.AimLive.Notices)} refused {string.Join(",", world.Log.Events.Where(e => e.Event.Kind == "refused").Select(e => e.Event.Detail).Take(3))}");
        Assert.IsNull(world.Actions.Runs.ItemUseRun, "the run ended");
        Assert.IsTrue(aim.LastScriptTrapUse is { Outcome: SessionScriptTrapOutcome.Armed or SessionScriptTrapOutcome.TileRefused }, $"the press's use answered: {aim.LastScriptTrapUse?.Outcome}");
        Assert.AreEqual(aim.LastScriptTrapUse!.Outcome != SessionScriptTrapOutcome.Armed, world.Held().Contains(trap), "the device is spent exactly when the trap was armed");
        if (!world.Held().Contains(trap)) trap = world.Give(15100);
        Assert.IsTrue(Distance(world.HeroCell, spot) <= 1, $"the hero stands next to the tile ({world.HeroCell.X},{world.HeroCell.Y} -> {spot.X},{spot.Y})");

        // 3. A press on an NPC (an object target with OIF_NO_RANGED_USE, IA8) starts goal 39: the hero walks next to it and the use is refused with mes\trap.mes 2; the device stays.
        var npc = NearestNpc(world, hurtable: false);
        Assert.IsNotNull(npc.Id, "an NPC with a cell to walk to");
        OpenCursor(world, trap);
        Assert.IsTrue(aim.Forecast(aim.Current!, npc.Id, SpellLocation.None) is { WalksTo: { } npcTile, Cost: 0, OnGround: false, Portal: false } && Distance(npcTile, WorldOf(npc.Row)) <= 1, "it is told that he walks up to the NPC");
        aim.Apply(aim.Current!, npc.Id, SpellLocation.None, false, false);
        Assert.IsTrue(aim.Current is null && !world.AimLive.CursorIsOpen, "the apply closed the cursor");
        Assert.IsTrue(Distance(WorldOf(npc.Row), world.HeroCell) <= 1 || world.Actions.Runs.ItemUseRun is { Bottom.Goal: GoalType.UseItem }, $"the NPC's press started goal 39: {aim.Last}");
        Assert.IsTrue(world.WaitUntil(() => aim.LastScriptTrapUse is { Outcome: SessionScriptTrapOutcome.TargetRefused }, 6000), "goal 39 used the device at the NPC: refused with mes\\trap.mes 2");
        Assert.AreEqual(2, aim.LastScriptTrapUse!.Plan.RefusalLine, "the refusal is line 2");
        Assert.IsTrue(world.Actions.Runs.ItemUseRun is null && world.Held().Contains(trap), "goal 39 ended and the device stays");

        // 4. A timed bomb (item 15154, record 176) used on the tile of step 2 is destroyed, leaves its marker (prototype file 4067) and sets the 88 s fuse; when the fuse ends the cast host casts the record at the tile.
        var bomb = world.Give(15154);
        Assert.IsTrue(world.Inventory.UseFacts(session, bomb, null) is { TrapDevice: true }, "prototype 15154 reads as a trap device");
        var markers = session.QueryCreatedObjects(mapId).Count;
        var placedLine = aim.PlaceTrapDeviceUse(bomb, null, new SpellLocation(checked((uint)spot.X), checked((uint)spot.Y)));
        Assert.IsTrue(aim.LastTrapDeviceUse is { Outcome: SessionTrapDeviceOutcome.Placed, Marker.Prototype: 4067 } && !world.Held().Contains(bomb), $"the bomb was placed and spent: {placedLine}");
        Assert.IsTrue(session.QueryCreatedObjects(mapId).Count == markers + 1 && session.QueryTrapDevices().Count == 1, "the marker and the fuse are in the session");
        var casts = new List<SessionTrapDeviceCast>();
        Assert.AreEqual(Arcanum.Simulation.Clock.ClockMutationDisposition.Changed, session.JumpClocks(session.QueryClockSnapshot().Token, Arcanum.Simulation.Traps.TrapDeviceRules.FuseMs).Disposition, "the game clock moved by the fuse");
        caster!.ProcessEvents();
        Assert.IsTrue(world.WaitUntil(() => { caster.ProcessEvents(); casts.AddRange(caster.TakeTrapDeviceCasts()); return casts.Count > 0; }, 6000), "the fuse ran");
        Assert.IsTrue(session.QueryTrapDevices().Count == 0 && session.QueryCreatedObjects(mapId).Count == markers, "the fuse is spent and the marker destroyed");
        Assert.AreEqual(SpellCastAttemptOutcome.Started, casts[0].Outcome, "the record's cast at the tile started");

        // 5. Two script trap devices on the same tile: the first arms a marker of its script's prototype (26020..26027), the second is refused with line 3 and stays.
        var free = new SpellLocation(checked((uint)(spot.X + 1)), checked((uint)spot.Y));
        var first = world.Give(15100);
        aim.PlaceTrapDeviceUse(first, null, free);
        var armed = aim.LastScriptTrapUse;
        Assert.IsTrue(armed is { Outcome: SessionScriptTrapOutcome.Armed or SessionScriptTrapOutcome.TileRefused }, $"the first device answered: {armed?.Outcome} {armed?.Failure}");
        if (armed!.Outcome == SessionScriptTrapOutcome.Armed)
        {
            var marker = armed.Marker!;
            Assert.IsTrue(marker.Prototype is >= 26020 and <= 26027 && !world.Held().Contains(first), $"a marker of the script's prototype was made and the device spent: {marker.Prototype}");
            Assert.IsTrue(session.QueryPlacedTrapScript(marker.Map, marker.Entity) is { Script: not 0 }, "the marker carries the script");
            Assert.AreEqual(1, session.QueryScriptTrapMarkers(marker.Map, new(spot.X + 1, spot.Y)).Count, "the session lists the marker on its tile");
        }
        var second = world.Give(15100);
        aim.PlaceTrapDeviceUse(second, null, free);
        Assert.IsTrue(aim.LastScriptTrapUse is { Outcome: SessionScriptTrapOutcome.TileRefused, Plan.RefusalLine: 3 } && world.Held().Contains(second), $"the second device was refused with line 3 and stays: {aim.LastScriptTrapUse?.Outcome}");

        // 6. ARC-TECHNOLOGY-5459: an NPC steps onto the marker: the installed script (15..25 normal damage, the one who stepped only) hurts it with the hero as the damage source, and the marker is gone.
        Assert.AreEqual(SessionScriptTrapOutcome.Armed, armed.Outcome, "the tile next to the hero takes the first device on this map");
        var laid = session.QueryScriptTrapMarkers(mapId, new(spot.X + 1, spot.Y)).Single();
        var (_, victim) = NearestNpc(world, hurtable: true);
        SessionTrapEffectResult? effect = null;
        var traps = new AreaTraps(session, world.Use, world.Area.Snapshot.Objects, _ => false, () => new((_, _, _, _) => SessionTrapEffectResult.None, 0)
        {
            ApplyByCritter = (who, row, run, counters, flags) => effect = caster.ApplyTrapEffect(new(world.AimLive.CastMap!.Id(row), who, run, counters, flags)),
        });
        var met = traps.StepNpc(new(victim, false, null), laid.Cell);
        Assert.IsTrue(met is { Outcome: SessionTrapOutcome.Fired, Result.State.Removed: true }, met?.Describe());
        Assert.IsTrue(effect is { Killer: SessionSpellCaster.Hero, Victims: [{ Amount: >= 15 and <= 25 } hurt] } && hurt.Entity == victim, met!.Describe());
        Assert.IsTrue(session.QueryCreatedObject(laid.Entity) is null && traps.StepNpc(new(victim, false, null), laid.Cell) is null, "the marker is gone and the trap does not go off again");
    }

    [TestMethod, TestCategory("RealData")]
    public void Explosions_damage_a_laid_trap_until_it_goes_off_with_no_victim_and_is_gone()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, Town);
        var session = world.Session;
        var mapId = new SessionMapId(world.MapNumber);
        world.StartAi();
        world.UseSpells();
        var caster = world.SpellCaster!;
        var map = world.SpellCastMap;
        // A tile no critter stands near, so the blasts reach the marker and the objects of the map only.
        var spot = new CellCoord(world.HeroCell.X + 6, world.HeroCell.Y);
        var device = world.Give(15100);
        var placed = session.PlaceScriptTrapDevice(session.Version, device, mapId, spot, null, new(30001, 0, 0x0000_190F), 26021);
        Assert.AreEqual(GameSessionDisposition.Changed, placed.Disposition, placed.Failure.ToString());
        var marker = placed.Marker!.Entity;
        var effects = new List<SessionTrapEffectResult>();
        var traps = new AreaTraps(session, world.Use, world.Area.Snapshot.Objects, _ => false, () => new((_, _, _, _) => throw new InvalidOperationException("no triggerer"), 0)
        {
            ApplyWithoutTriggerer = (row, run, counters, flags) => { var effect = caster.ApplyTrapEffect(new(map.Id(row), null, run, counters, flags)); effects.Add(effect); return effect; },
        });
        var target = map.CreatedTarget!(marker)!.Object!;
        Assert.AreEqual((100, true, false), (target.Baseline.Points + target.Baseline.Adjustment, target.Baseline.Trapped, target.Baseline.HasDestroyedArt), "prototype 26021");

        AreaObjectHit Blast(int record, bool breaks)
        {
            // Two tiles away: the marker is inside the radius of 2.
            var (outcome, _) = caster.CastAtTileWithoutCaster(record, new((uint)spot.X + 2, (uint)spot.Y));
            Assert.AreEqual(SpellCastAttemptOutcome.Started, outcome, $"record {record}");
            AreaObjectHit? reached = null;
            Assert.IsTrue(world.WaitUntil(() => { caster.ProcessEvents(); reached ??= map.TakeObjectHits().FirstOrDefault(hit => hit.Id == marker && hit.Hit.Broken == breaks); return reached is not null; }, 6000), $"record {record} reached the marker");
            return reached!;
        }

        // Fireflash (15..45 fire, scaled; no resistance and no material reduction): the damage stays and the trap stays armed.
        var fireflash = Blast(22, breaks: false);
        Assert.IsTrue(fireflash.Hit is { Broken: false, Damage: > 0 and < 100 }, $"{fireflash.Hit}");
        Assert.AreEqual(100 - fireflash.Hit.Damage, session.QueryObject(target).HitPoints);
        Assert.AreEqual(1, session.QueryScriptTrapMarkers(mapId, spot).Count);
        // Dynamite (5 to 20 fire, then 100 to 200 normal) breaks it: the script runs with no triggerer, and 30001 has no radius, so it hurts nobody; the marker is destroyed.
        var dynamite = Blast(176, breaks: true);
        Assert.AreEqual(ObjectBreak.Destroyed, dynamite.Hit.Break);
        var ran = AreaObjectBreakHost.Run(world.Use, traps, map.Row(marker)!, dynamite.Host, false, false, session.Rules.Scripts, dynamite.Breaker);
        Assert.IsTrue(ran is { Trap.Outcome: SessionTrapOutcome.Fired, Bust: null }, ran.Describe());
        Assert.AreEqual(0, effects.Single().Victims.Count, "no triggerer, no victim");
        Assert.IsNull(session.QueryCreatedObject(marker));
        Assert.IsNull(traps.Step(spot));
    }

    [TestMethod, TestCategory("RealData")]
    public void A_healing_kit_aimed_at_a_hurt_NPC_walks_the_hero_next_to_it_and_the_session_heals_it()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, Town);
        world.StartAi(); // the frame's goal steps of the hero's runs are routed once the AI host is up, as in the viewer
        var session = world.Session;
        var aim = world.ItemAim;
        Assert.IsNotNull(world.Caster, "the cast host stands on the shown map");
        var barter = world.Barter;
        var kitNumber = Enumerable.Range(6049, 15213 - 6049 + 1).FirstOrDefault(n => barter.Prototype(n) is { } p && AreaItemUseFacts.From("kit", p) is { HealingKit: true, NeedsTarget: true, UseScript: false }
            && AreaHealingItems.From("kit", p) is { } healing && !healing.ScriptPoints.Contains(SessionHealingItem.UseScript) && !healing.ScriptPoints.Contains(SessionHealingItem.DestroyScript));
        // The points of a use are told as one payment (AreaItemAimHost.Forecast).
        var (records, magic) = (world.AimLive.Records!, 0);
        foreach (var n in Enumerable.Range(6049, 15213 - 6049 + 1))
        {
            if (barter.Prototype(n) is not { Item: { } item } p || AreaItemUseFacts.From("item", p) is not { NeedsTarget: true, TrapDevice: false }) continue;
            var casts = item.Spells.TakeWhile(spell => spell != ItemSpellTriggerRules.NoSpell).Where((spell, slot) => spell >= 0 && spell < records.Length
                && (records[spell].Data.ItemTriggers == 0 ? slot == 0 : (records[spell].Data.ItemTriggers & ItemSpellTriggerRules.ItemUsed) != 0)).Count();
            Assert.IsTrue(casts <= 1, $"prototype {n} begins {casts} casts");
            magic += casts;
        }
        Assert.IsTrue(magic > 0, "installed things that cast at a target");
        Assert.AreNotEqual(0, kitNumber, "an installed healing item with the target flag and no script");
        var fields = barter.Prototype(kitNumber)!;
        var kit = world.Give(kitNumber, new SessionItemKind(SessionItemType.Generic, kitNumber, fields.Object.Name, fields.Object.Description));
        Assert.IsTrue(world.Inventory.UseFacts(session, kit, null) is { HealingKit: true, NeedsTarget: true }, $"prototype {kitNumber} reads as a healing kit that needs a target");
        var patientNpc = NearestNpc(world, hurtable: true);
        Assert.IsNotNull(patientNpc.Id, "a living NPC that the heal can change");
        var patient = world.Caster!.LifeTarget(patientNpc.Id);
        Assert.IsNotNull(patient, "the NPC has a life target on the cast host");
        var hurt = session.ApplyDamage(session.Version, patient, new LifeDamage { HitPoints = 10 });
        Assert.AreEqual(GameSessionDisposition.Changed, hurt.Disposition, $"the NPC was hurt: {hurt.Failure}");
        var hpBefore = session.QueryLife(patient).View!.Status.HitPoints;
        OpenCursor(world, kit);
        aim.ForgetLast();
        Assert.IsTrue(aim.Forecast(aim.Current!, patientNpc.Id, SpellLocation.None) is { WalksTo: not null, Cost: TurnBasedRules.UseItemCost, Skill: true }, "it is told that he walks up to heal another");
        Assert.AreEqual(new AreaItemAimForecast(null, TurnBasedRules.UseItemCost), aim.Forecast(aim.Current!, SessionSpellCaster.Hero, SpellLocation.None), "himself he heals where he stands");
        aim.Apply(aim.Current!, patientNpc.Id, SpellLocation.None, false, false);
        Assert.IsTrue(aim.Current is null && !world.AimLive.CursorIsOpen, "the apply closed the cursor");
        Assert.IsTrue(world.Actions.Runs.ItemUseRun is { Bottom.Goal: GoalType.UseItem } || (aim.Last?.Contains("goal 39", StringComparison.Ordinal) ?? false), $"the kit aimed at another critter walks with goal 39: {aim.Last}");
        Assert.IsTrue(world.WaitUntil(() => aim.LastHeal is { } last && last.Target == patientNpc.Id, 6000), $"goal 39 ended in the heal of the NPC: run {world.Actions.Runs.ItemUseRun?.Bottom.Goal} hero {world.HeroCell} npc {WorldOf(patientNpc.Row)} notices {string.Join(" | ", world.AimLive.Notices)}");
        var heal = aim.LastHeal!.Value.Result;
        Assert.IsTrue(heal.Disposition != GameSessionDisposition.Rejected && heal.Check is not null, $"the session ran the heal: {heal.Disposition} {heal.Failure}");
        var hpAfter = session.QueryLife(patient).View!.Status.HitPoints;
        Assert.IsTrue(!heal.Check!.Success || hpAfter >= hpBefore, $"a successful heal never lowers the NPC's hit points ({hpBefore} -> {hpAfter})");
        Assert.IsTrue(world.Actions.Runs.ItemUseRun is null && aim.Last is { Length: > 0 }, "the use run ended and the HUD answered");
    }

    private static bool NoWall(QuestWorld world, CellCoord from, AreaObjectRecord target) =>
        world.Actions.RouteSource((AreaGridSession)world.Hero.Session!).RangeStepClear(from, world.Chart.ToChart(new(target.WorldX!.Value, target.WorldY!.Value)), passesDoors: false);

    [TestMethod, TestCategory("RealData")]
    public void Lockpicks_on_the_nearest_locked_container_walk_the_hero_to_it_and_the_session_picks_its_lock()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Map, Town);
        world.StartAi(); // the frame's goal steps of the hero's runs are routed once the AI host is up, as in the viewer
        var session = world.Session;
        var mapId = new SessionMapId(world.MapNumber);
        var loot = world.Inventory.Map(world.MapNumber)!;
        var hero = world.HeroCell;
        var locked = world.Area.Snapshot.Objects.Where(row => row.Scope == AreaScope.Core && row.Type == 2 && row.WorldX is not null && row.WorldY is not null && loot.TryGetEntity(row.Key, out _))
            .Select(row => world.Inventory.Target(session, world.MapNumber, row.Key)).OfType<AreaInventoryTarget>().Where(t => t.Kind == AreaInventoryTargetKind.Container)
            .Where(t => !Arcanum.Data.Traversal.AreaStepInspector.HasUnlockScript(t.Row) && Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(t.Row).Fields is { } box
                && session.AttemptOpen(new(mapId, t.Entity), AreaObjectTargets.ContainerBaseline(t.Row, box), false) == OpenAttempt.Locked
                && world.Actions.Adapter.ApproachCell((AreaGridSession)world.Hero.Session!, t.Row.WorldX!.Value, t.Row.WorldY!.Value, 1, cell => NoWall(world, cell, t.Row)) is not null)
            .OrderBy(t => Distance(WorldOf(t.Row), hero)).FirstOrDefault();
        Assert.IsNotNull(locked, "a locked container with a standable cell next to it and no wall between in the window");
        var picks = world.Give(15101);
        var lockpick = world.Inventory.Lockpick(session, picks, null);
        Assert.IsNotNull(lockpick, "prototype 15101 reads as lockpicks");
        // The lock pick goal names a container by its "inv:" string; the kit registers the string's cell for the hero's ports.
        var target = "inv:kit:" + locked.Entity;
        world.TargetCells[target] = WorldOf(locked.Row);
        var started = world.Actions.Requests.Apply(new LockpickRequest(target, picks));
        Assert.AreEqual(HeroRequestOutcome.Done, started.Outcome, "the pick on the container started goal 33");
        Assert.IsTrue(world.Actions.Runs.SkillRun is { Bottom.Goal: GoalType.UseSkill or GoalType.AttemptPickLocks }, "the hero holds the skill run");
        Assert.IsTrue(world.WaitUntil(() => world.LockpickAsked is not null, 6000), "the hero walked to the container and asked for the pick");
        Assert.AreEqual(target, world.LockpickAsked!.Value.Target, "the pick names the container");
        // The frame's safe point of the pick (the viewer's PickContainer): the session's pick on the container's lock with the lockpicks.
        var pick = AreaContainerLoot.Pick(session, loot, locked.Entity, lockpick);
        Assert.IsNotNull(pick, "the container's lock is there to pick");
        Assert.IsTrue(pick.Disposition != GameSessionDisposition.Rejected && pick.Outcome is not null, $"the session ran the pick: {pick.Disposition} {pick.Failure}");
        var opened = pick.Outcome!.Value.Result == Arcanum.Simulation.Skills.PickLockResult.Unlocked;
        var attempt = session.AttemptOpen(new(mapId, locked.Entity), AreaObjectTargets.ContainerBaseline(locked.Row, Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(locked.Row).Fields!), false);
        Assert.AreEqual(opened, attempt == OpenAttempt.Opens, $"the container's open attempt follows the pick ({pick.Outcome.Value.Result})");
        Assert.IsTrue(Distance(world.HeroCell, WorldOf(locked.Row)) <= 2, "the hero stands next to the container");
    }
}
