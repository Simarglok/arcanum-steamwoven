using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.Simulation.Traps;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ScrPoint = Arcanum.Scripting.Scr.ScrPoint;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4762 scenarios (<c>DAT_ROOT</c>, the game folder; viewer rules slice S3): the ranged shot, approach, projectile, saved-flight and expert-bow parts of the windowed smoke stage <c>ranged</c>
/// (ARC-COMBAT-015, ARC-COMBAT-016, ARC-COMBAT-018, ARC-DEV-270, ARC-DEV-288, ARC-COMBAT-1766) and (ARC-DEV-4774) its trap-shot and boomerang parts (ARC-TECHNOLOGY-1635, ARC-COMBAT-019), headless in the quest kit's world on the town sector. The goal's steps, the hit and the flight are the viewer's
/// own (<see cref="AreaHeroAttackSteps"/>, <see cref="AreaHeroBlows"/>, <see cref="AreaProjectileFlights"/>). As in the smoke the wielded kit weapon is lent a bow's values and a projectile art.
/// What stays out: the drawn arrow and the attack's animation, a returning weapon's throw included (the windowed stage). A trap's missile is drawn from the same art (0x40000000) by the same body sync as the lent arrow, so its
/// drawing is that stage's drawn-arrow check.
/// </summary>
[TestClass]
public sealed class QuestScenarioHeroShotRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);
    private const string Hero = "dwarf-male";
    internal const int BowRange = 10;
    // The art of every installed bow (combat census).
    internal const int MissileArt = 0x40000000;
    // The hit chance is a seeded roll, 25 % at the hero's bow level.
    private const int MaxShots = 60;

    internal sealed record Scene(QuestWorld World, AreaCombatTarget Target, CellCoord Hero);

    private static AreaGridSession Grid(QuestWorld world) => (AreaGridSession)world.Hero.Session!;

    internal static CellCoord At(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));

    private static int Chebyshev(CellCoord a, CellCoord b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    // Cells the hero can stand on at a distance in the band whose line to the target can be built; within the bow's range also with a clear shot.
    private static IEnumerable<CellCoord> Shootings(QuestWorld world, AreaCombatTarget target, int near, int far)
    {
        var at = At(target.Row);
        for (var d = near; d <= far; d++)
        for (var dy = -d; dy <= d; dy++)
        for (var dx = -d; dx <= d; dx++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != d) continue;
            var hero = new CellCoord(at.X + dx, at.Y + dy);
            var lines = world.LineOfFireNow()!;
            if (!lines.Contains(hero)) continue;
            var trace = LineOfFireRules.Trace(hero, 0, 0, at, lines, world.Session.Rules.Combat);
            if (trace.LineFailed || d <= BowRange && !LineOfFireRules.InReach(d, BowRange, trace, trace.Blocker is { } b && b.Key == target.Row.Key ? b : target.Row)) continue;
            var chart = Grid(world).Chart.ToChart(new(hero.X, hero.Y));
            if (!Grid(world).Chart.Contains(chart) || !world.Actions.Place(hero)) continue;
            yield return hero;
        }
    }

    // The world with the hero's kit weapon lent a bow's values, standing 3..6 cells from a living NPC with a clear shot.
    internal static Scene? Open(bool spells = false, bool lendBow = true)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, Map, default, sector: Town, premade: Hero);
        if (spells) world.UseSpells();
        world.StartAi();
        // As in the smoke, no NPC acts: a wandering target would leave the tile the arrow flies to.
        world.NpcsAct = false;
        world.Frames(3);
        if (lendBow) LendBow(world);
        var targets = world.Area.Snapshot.Objects.Where(row => row.Type == 16 && row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null)
            .Select(row => world.Combat.Target(world.Session, world.MapNumber, row.Key))
            .Where(t => t is { Dead: false, Follower: false, Build.Combat: not null } && world.Session.QueryLife(t.Build.Combat!.Target).View?.Status.IsDead != true)
            .Select(t => t!).OrderBy(t => t.Entity, StringComparer.Ordinal).ToArray();
        foreach (var target in targets)
            foreach (var cell in Shootings(world, target, 3, 6).Take(1))
            {
                world.Frames(1);
                return new(world, target, cell);
            }
        Assert.Fail($"no clear shot 3..6 cells from one of {targets.Length} NPCs");
        return null;
    }

    // As in the smoke, the wielded kit weapon is lent a bow's values (or another skill's, for a returning weapon).
    internal static void LendBow(QuestWorld world, CombatSkill skill = CombatSkill.Bow)
    {
        var session = world.Session;
        var wielded = session.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == EquipmentSlot.Weapon && w.Item.Weapon is not null);
        Assert.IsNotNull(wielded?.Entity, "the pre-made hero wields a kit weapon");
        var kit = session.QueryHeroKit().Single(k => k.Entity == wielded!.Entity);
        var bow = wielded!.Item with
        {
            Weapon = wielded.Item.Weapon! with { Skill = skill, Range = BowRange, MagicRange = 0, AmmoType = null, AmmoConsumption = 0, CriticalMissChart = CriticalMissChart.Bows },
        };
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.Unequip(session.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, wielded.Entity!, EquipmentSlot.Weapon, new(kit.Kind, [], false, bow), (_, _) => true,
            _ => SessionInsertVerdict.Accepted).Disposition);
        var hero = session.QueryHeroAttack()!;
        Assert.IsTrue(hero.Skill == skill && hero is { Range: BowRange, Supported: true } && (skill != CombatSkill.Bow || hero.RangedSkill), $"the hero holds the lent weapon ({hero.Skill} {hero.Range})");
    }

    internal static void Heal(Scene scene)
    {
        var session = scene.World.Session;
        if (session.QueryHeroLife() is { Status.IsDead: false }) session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.Heal(session.Version, scene.Target.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);
    }

    internal static void Stand(Scene scene, CellCoord cell)
    {
        Assert.IsTrue(scene.World.Actions.Place(cell), "the hero is placed");
        scene.World.Frames(1);
    }

    // One attack goal on the target, run until its first hit; a critical miss stuns the hero, so the stun run is cut for the next shot.
    internal static SessionAttackResult? ShootOnce(Scene scene, AreaHeroAttackGoal? started = null)
    {
        var world = scene.World;
        if (started is null) world.CancelAttack();
        var goal = started ?? world.AttackCritter(scene.Target);
        Assert.IsNotNull(goal, "the attack goal started");
        for (var frames = 0; frames < 4000 && world.HeroAttack is not null && goal.Attacks == 0; frames++) world.Frames(1);
        var attacks = goal.Attacks;
        world.CancelAttack();
        world.Actions.Runs.LoseAll("TEST_STUN_CUT");
        Assert.AreEqual(1, attacks, "one hit ran");
        return world.HeroAttackResult;
    }

    internal static void Fly(QuestWorld world, int limit = 400)
    {
        for (var frames = 0; frames < limit && world.ProjectilesInFlight > 0; frames++) world.Frames(1);
    }

    private static bool Hit(SessionAttackResult result) => result.Resolution!.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit;

    // ARC-COMBAT-015, ARC-DEV-270: in reach the shot starts without a walk and carries the range penalty and the cover; from 12..16 cells the walk stops at the first clear shot within the range (Steamwoven, EX9);
    // a Shift click from there starts no walk.
    [TestMethod, TestCategory("RealData")]
    public void The_shot_carries_range_and_cover_and_the_approach_stops_at_a_clear_shot()
    {
        if (Open() is not { } scene) return;
        var (world, target, hero) = scene;
        var session = world.Session;
        var at = At(target.Row);
        var trace = LineOfFireRules.Trace(hero, 0, 0, at, world.LineOfFireNow()!, session.Rules.Combat);
        var perception = session.QueryHeroStats(new(0))!.Value.Snapshot!.GetEffective(CharacterStat.Perception);
        var result = ShootOnce(scene);
        Assert.AreEqual(hero, world.HeroCell, "the shot starts without a walk");
        Assert.AreEqual(AttackRefusal.None, result!.Resolution!.Refusal);
        var difficulty = result.Resolution.Difficulty!;
        Assert.AreEqual(5 * Math.Max(0, Chebyshev(at, hero) - perception / 2), difficulty.Range, "the range penalty");
        Assert.AreEqual(trace.Cost, difficulty.Cover, "the line's cost is the cover");
        Assert.IsFalse(session.Rules.Combat.RangedApproachSkipsClearShot);

        var approached = false;
        var tried = 0;
        foreach (var far in Shootings(world, target, 12, 16).Take(5).ToArray())
        {
            if (session.QueryHeroAttack() is not { Skill: CombatSkill.Bow }) break; // a critical miss took the bow
            Heal(scene);
            world.CancelAttack();
            Stand(scene, far);
            if (tried++ == 0)
            {
                Assert.IsNotNull(world.AttackCritter(target, shift: true));
                world.Frames(40);
                Assert.IsNull(world.HeroAttack, "a Shift click from a far cell ends without a walk");
                Assert.AreEqual(far, world.HeroCell);
            }
            var goal = world.AttackCritter(target)!;
            for (var frames = 0; frames < 60 && world.HeroAttack is not null && world.HeroCell == far; frames++) world.Frames(1);
            if (world.HeroAttack is null || world.HeroCell == far) continue; // no route from here
            var walked = ShootOnce(scene, goal);
            Assert.AreEqual(GameSessionFailure.None, walked!.Failure);
            Assert.AreEqual(AttackRefusal.None, walked.Resolution!.Refusal);
            // ARC-WORLD-5458: the target the first shot angered walks up to the hero at its own Speed, so the range is to where it stands now.
            var shotFrom = Chebyshev(world.CellOf(target.Entity) ?? at, world.HeroCell);
            Assert.IsTrue(goal.ClearShotStop && shotFrom is >= 2 and <= BowRange, $"the walk stopped at a clear shot and the hit ran from {shotFrom} cells");
            approached = true;
            break;
        }
        Assert.IsTrue(approached || tried == 0, $"an approach ran from one of {tried} far cells");
    }

    // Ledger ARC-COMBAT-6797: the hero's bow fires on within one swing with the auto-attack option off, each shot with its own hit step, and stops when the target dies.
    [TestMethod, TestCategory("RealData")]
    public void A_bow_fires_on_within_one_swing_until_the_target_is_dead()
    {
        if (Open() is not { } scene) return;
        var (world, target, hero) = scene;
        var session = world.Session;
        world.AutoAttack = false;
        var life = target.Build.Combat!.Target;
        // One frame of the kit is 50 ms: a bow's clip with a pause of 100 ms shoots every 8 frames.
        world.HeroAttackClip = new(12, 5, 100, AttackArtWeapon.Bow);
        var fired = 0;
        for (var tries = 0; tries < 12 && fired == 0; tries++)
        {
            if (session.QueryHeroAttack() is not { Skill: CombatSkill.Bow }) break; // a critical miss took the bow
            Heal(scene);
            Stand(scene, hero);
            var goal = world.AttackCritter(target);
            Assert.IsNotNull(goal);
            for (var frames = 0; frames < 400 && world.HeroAttack is not null && goal.Attacks < 3; frames++) { world.Frames(1); session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000 }); }
            if (goal.Attacks < 3) { world.CancelAttack(); world.Actions.Runs.LoseAll("TEST_STUN_CUT"); continue; } // a critical miss stunned the hero
            fired = goal.Attacks;
            session.ApplyDamage(session.Version, life, new LifeDamage { HitPoints = 100_000 });
            for (var frames = 0; frames < 60 && world.HeroAttack is not null; frames++) world.Frames(1);
            Assert.AreEqual((fired, true), (goal.Attacks, world.HeroAttack is null), "the swing plays to its end without another shot at the dead");
            // Without a bow's clip one swing is one shot.
            Heal(scene);
            Stand(scene, hero);
            world.HeroAttackClip = new(12, 5, 100, AttackArtWeapon.Sword);
            if (world.AttackCritter(target) is not { } blow) break;
            for (var frames = 0; frames < 200 && world.HeroAttack is not null; frames++) world.Frames(1);
            Assert.IsTrue(blow.Attacks <= 1, $"{blow.Attacks} blows of one swing");
        }
        Assert.AreEqual(3, fired, "three shots of one swing");
    }

    // ARC-COMBAT-016, ARC-COMBAT-1766: the hit decided at the shot deals nothing until the arrow arrives; a missed arrow flies on; an end without a strike runs the weapon's end points once.
    [TestMethod, TestCategory("RealData")]
    public void The_arrow_flies_and_a_hit_strikes_on_arrival()
    {
        if (Open() is not { } scene) return;
        var (world, target, hero) = scene;
        var session = world.Session;
        world.LentMissileArt = MissileArt;
        var life = target.Build.Combat!.Target;
        int Hp() => session.QueryLife(life).View!.Status.HitPoints;
        var hits = 0; var misses = 0; var steps = 0L; var bowLost = false;
        var post = world.Ai.Tile(target.Entity)!.Value;
        for (var shots = 0; shots < MaxShots && (hits == 0 || misses == 0); shots++)
        {
            if (session.QueryHeroAttack() is not { Skill: CombatSkill.Bow }) { bowLost = true; break; }
            Heal(scene);
            Stand(scene, hero);
            // ARC-WORLD-5416: the NPC an earlier shot attacked walks up to the hero; each shot starts with it at peace on its own cell.
            if (session.QueryDanger(target.Entity).State != DangerState.None) session.SetDangerState(session.Version, new SessionDangerRequest { Entity = target.Entity, State = DangerState.None });
            if (world.Ai.Tile(target.Entity) != post) world.Ai.PlaceTeleported(target.Entity, post);
            world.Flights.Ends.Clear(); world.Flights.ShotEndScripts.Clear();
            var unlaunched = world.Flights.Unlaunched;
            var result = ShootOnce(scene)!;
            // ARC-WORLD-5416: at a target that came up beside the hero during the aim the flight may already have ended in the frame of the shot.
            Assert.IsTrue(result.Shot is { } && world.ProjectilesInFlight + world.Flights.Ends.Count == 1, $"the shot flies ({result.Failure} {result.Resolution?.Outcome}, {world.ProjectilesInFlight} in flight)");
            var hit = Hit(result);
            var before = Hp();
            // The flight goes to the tile the target stood on at the shot; the target's own goals (it answers an earlier hit with an attack) may take it off that tile before the arrow leaves it.
            CellCoord? aimedAt = world.ProjectilesInFlight > 0 ? world.ProjectileHostNow().Projectiles[0].Flight.Destination : null;
            var (passed, leftInTime) = (false, aimedAt is { } to && world.Ai.Tile(target.Entity) != to);
            Assert.IsTrue(!hit || result.Life is null, "a hit deals nothing at the shot");
            for (var frames = 0; frames < 400 && world.ProjectilesInFlight > 0; frames++)
            {
                steps = Math.Max(steps, world.ProjectileHostNow().Projectiles[0].Flight.Steps);
                world.Frames(1);
                // Watched until the frame in which the arrow leaves its destination (the shot flies free from there).
                if (!passed && world.Ai.Tile(target.Entity) != aimedAt) leftInTime = true;
                passed |= world.ProjectilesInFlight == 0 || world.ProjectileHostNow().Projectiles[0].State.FreeFlight;
            }
            Assert.AreEqual(0, world.ProjectilesInFlight);
            var end = world.Flights.Ends.Single();
            var expected = unlaunched == world.Flights.Unlaunched && end.Strike is ProjectileStrikeKind.RangeEnd or ProjectileStrikeKind.DestinationEnd ? 1 : 0;
            Assert.AreEqual(expected, world.Flights.ShotEndScripts.Count, $"the end points of a {end.Strike} end");
            foreach (var asked in world.Flights.ShotEndScripts)
            {
                Assert.AreEqual(SessionEventKinds.PlayerEntity, asked.Attacker);
                Assert.IsFalse(asked.Thrown);
                Assert.AreEqual(end.Strike == ProjectileStrikeKind.DestinationEnd, asked.Destination);
                Assert.AreEqual(asked.Destination ? ScrPoint.Hit : ScrPoint.Miss, asked.Points[0]);
            }
            if (hit && end.Strike != ProjectileStrikeKind.Target && leftInTime)
            {
                // ARC-WORLD-5416 (0x4B2870, ProjectileRules.Cross): a target that left the line is not struck; the shot flies on past its destination as a miss.
                Assert.AreNotEqual(ProjectileStrikeKind.DestinationEnd, end.Strike, "a shot with a target does not end at its destination");
                Assert.AreEqual(before, Hp(), "a hit whose target left the line deals nothing");
            }
            else if (hit)
            {
                Assert.IsTrue(end.Strike == ProjectileStrikeKind.Target && end.Struck == target.Entity && Hp() <= before, $"the hit struck its target on arrival ({end.Strike} {end.Struck}, hp {before} -> {Hp()}) hero {hero.X},{hero.Y} target {At(target.Row).X},{At(target.Row).Y} {target.Entity} outcome {result.Resolution!.Outcome} shot {shots}");
                hits++;
            }
            else
            {
                Assert.AreNotEqual(ProjectileStrikeKind.Target, end.Strike, "a miss never strikes its target");
                misses++;
            }
            Assert.AreEqual(0, session.QueryShotsInFlight().Count);
        }
        if (hits == 0 && bowLost) Assert.Inconclusive($"a critical miss took the bow after {misses} misses");
        Assert.IsTrue(hits >= 1, $"a hit landed within {MaxShots} shots ({misses} misses)");
        Assert.IsTrue(steps >= ProjectileRules.DefaultStepsPerTick, $"the arrow's flight stepped ({steps} steps)");
    }

    // ARC-DEV-288 (saved-runs.md §3.5, SV5, SV6): an arrow in flight is saved, the live flight ends, and after the load the restored arrow is the saved one, flies on and ends as the live one did.
    [TestMethod, TestCategory("RealData")]
    public void An_arrow_in_flight_survives_a_save_and_a_load()
    {
        if (Open() is not { } scene) return;
        var (world, target, hero) = scene;
        world.LentMissileArt = MissileArt;
        var life = target.Build.Combat!.Target;
        // A flight that ends within three frames (a miss scattered next to the hero) is shot again, up to five times.
        for (var tries = 0; ; tries++)
        {
            Heal(scene);
            Stand(scene, hero);
            world.Flights.Ends.Clear();
            var result = ShootOnce(scene)!;
            Assert.IsTrue(result.Shot is { } && world.ProjectilesInFlight == 1, $"the shot to save flies ({result.Failure} {result.Resolution?.Outcome})");
            world.Frames(3);
            if (world.ProjectilesInFlight == 1 || tries >= 4) break;
        }
        Assert.AreEqual(1, world.ProjectilesInFlight, "the arrow still flies a few frames on");
        var entity = world.ProjectileHostNow().Projectiles[0].Entity;
        var directory = Directory.CreateTempSubdirectory("quest-shot-").FullName;
        try
        {
            var slot = world.QuickSave(directory);
            var atSave = world.Session.QueryProjectile(entity);
            var flights = world.Session.Capture().Flights;
            Assert.IsTrue(atSave?.Flight is not null && flights.Projectiles.Single().Entity == entity && flights.HeroShots.Count == 1, "the snapshot holds the arrow, its flight and its shot");
            Fly(world);
            var live = world.Flights.Ends.Single();
            var liveHp = world.Session.QueryLife(life).View!.Status.HitPoints;
            var running = world.Session;
            world.Load(slot);
            world.StartAi();
            var session = world.Session;
            Assert.AreNotSame(running, session);
            Assert.AreEqual(atSave, session.QueryProjectile(entity), "after the load the arrow is the saved one, its flight field for field");
            Assert.AreEqual(1, session.QueryGoals().RunsOf(entity).Count(), "after the load the arrow's flight run is in the table");
            for (var frames = 0; frames < 400 && (world.Flights.Ends.Count == 0 || world.ProjectilesInFlight > 0); frames++) world.Frames(1);
            var restored = world.Flights.Ends.Single();
            Assert.AreEqual((live.Strike, live.Struck), (restored.Strike, restored.Struck), "the restored arrow ends as the live one");
            Assert.AreEqual(liveHp, session.QueryLife(life).View!.Status.HitPoints);
            Assert.AreEqual(0, session.QueryShotsInFlight().Count);
            Assert.AreEqual(0, session.QueryProjectiles().Count);
        }
        finally { Directory.Delete(directory, true); }
    }

    // ARC-COMBAT-018: an expert bow shoots two projectiles on one line, each ending on its own: both strike the target of a hit, both fly on past it after a miss.
    [TestMethod, TestCategory("RealData")]
    public void An_expert_bow_shoots_two_arrows()
    {
        if (Open() is not { } scene) return;
        var (world, target, hero) = scene;
        var session = world.Session;
        world.LentMissileArt = MissileArt;
        const Skill Bow = Skill.Bow;
        // The pre-made hero holds no unspent point (the smoke's expert leg found the same and asserted nothing): with no auto-level scheme, experience gives levels whose points are spent here.
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.SetAutoLevelScheme(session.Version, SessionSchemeTarget.Hero, 0).Disposition);
        session.AwardHeroExperience(session.Version, 100_000);
        session.OpenHeroEditor();
        // Dexterity is the bow's key stat: it caps the skill's level.
        for (var spent = 0; spent < 10 && session.QueryHeroStats(new(0))!.Value.Snapshot!.GetEffective(CharacterStat.Dexterity) < 14
            && session.SpendHeroPoint(session.Version, AdvancementTrack.Stat, (int)CharacterStat.Dexterity).Disposition == GameSessionDisposition.Changed; spent++) { }
        for (var spent = 0; spent < 5 && session.QueryHeroSkills()![Bow].Level < SkillRules.MinimumLevel(SkillTraining.Expert)
            && session.SpendHeroPoint(session.Version, AdvancementTrack.BasicSkill, (int)Bow).Disposition == GameSessionDisposition.Changed; spent++) { }
        foreach (var tier in new[] { SkillTraining.Apprentice, SkillTraining.Expert })
            if (session.QueryHeroSkills()![Bow].Training < tier) session.SetHeroSkillTraining(session.Version, Bow, tier);
        session.CloseHeroEditor();
        Assert.IsTrue(session.QueryHeroAttack() is { Training: >= SkillTraining.Expert }, $"the hero is an expert with the bow (level {session.QueryHeroSkills()![Bow].Level}, training {session.QueryHeroSkills()![Bow].Training})");
        var shots = 0; var hit = false;
        for (var i = 0; i < 12 && !hit && session.QueryHeroAttack() is { Training: >= SkillTraining.Expert }; i++)
        {
            Heal(scene);
            Stand(scene, hero);
            world.Flights.Ends.Clear();
            var result = ShootOnce(scene)!;
            if (session.QueryHeroAttack() is not { Skill: CombatSkill.Bow }) break; // a critical miss took the bow
            Assert.AreEqual(2, result.Shots.Count, "the expert shot is two projectiles");
            var projectiles = world.ProjectileHostNow().Projectiles;
            Assert.AreEqual(2, projectiles.Count);
            Assert.AreEqual(projectiles[0].Destination, projectiles[1].Destination, "on one line");
            hit = Hit(result);
            Fly(world);
            Assert.AreEqual(0, world.ProjectilesInFlight);
            Assert.AreEqual(2, world.Flights.Ends.Count);
            Assert.AreEqual(0, session.QueryShotsInFlight().Count);
            if (hit) Assert.IsTrue(world.Flights.Ends.All(e => e.Strike == ProjectileStrikeKind.Target && e.Struck == target.Entity), "both arrows of a hit strike its target");
            else Assert.IsTrue(world.Flights.Ends.All(e => e.Strike != ProjectileStrikeKind.Target), "a miss's arrows never strike its target");
            shots++;
        }
        if (shots == 0) Assert.Inconclusive("a critical miss took the bow before an expert shot flew");
    }

    // ARC-COMBAT-019, ARC-COMBAT-3666, ARC-COMBAT-1766, ARC-COMBAT-1971: the lent weapon becomes a boomerang (the throwing skill) and stays wielded. Each throw marks the hero (a second attack is refused while it flies),
    // turns once at its first end toward the hero's tile, flies back and ends there, which clears the mark; then the hero's response starts a new attack goal on the target.
    [TestMethod, TestCategory("RealData")]
    public void A_boomerang_flies_back_and_the_hero_attacks_again()
    {
        if (Open() is not { } scene) return;
        var (world, target, hero) = scene;
        var session = world.Session;
        LendBow(world, CombatSkill.Throwing);
        world.LentMissileArt = MissileArt;
        var wielded = session.QueryEquipment().Worn.Single(w => w.Slot == EquipmentSlot.Weapon).Entity!;
        var distance = Chebyshev(At(target.Row), hero);
        var throws = 0; var reattacks = 0; var hit = false;
        for (; throws < MaxShots && !hit; throws++)
        {
            // A critical miss may drop or break the lent boomerang: the check ends there.
            if (session.QueryHeroAttack() is not { Skill: CombatSkill.Throwing }) break;
            Heal(scene);
            Stand(scene, hero);
            world.Flights.Ends.Clear(); world.Flights.BoomerangTurns.Clear(); world.Flights.ShotEndScripts.Clear();
            var unlaunched = world.Flights.Unlaunched;
            var result = ShootOnce(scene)!;
            if (session.QueryHeroAttack() is not { Skill: CombatSkill.Throwing }) break;
            // The flight may have turned already: it steps while the swing ends.
            Assert.IsTrue(result.Shot is { } shot && (session.QueryShotReturns(shot) || world.Flights.BoomerangTurns.Count == 1) && session.QueryThrownShot(shot) is null, $"the shot returns ({result.Failure} {result.Resolution?.Outcome})");
            Assert.IsTrue(session.QueryBoomerangInFlight() && world.ProjectilesInFlight == 1 && world.ProjectileHostNow().Projectiles[0].Returns, "the boomerang flies and marks the hero");
            Assert.AreEqual(wielded, session.QueryEquipment().Worn.Single(w => w.Slot == EquipmentSlot.Weapon).Entity, "it stays in the hand");
            if (throws == 0)
            {
                var again = session.AttackCritter(session.Version, AreaHeroAttackRequests.Critter(world.HeroPorts, session, target, null, distance, null) with { Flight = true });
                Assert.AreEqual(GameSessionFailure.WeaponInFlight, again.Failure, "no attack starts while it is away");
            }
            Fly(world, 1500);
            Assert.IsTrue(world.ProjectilesInFlight == 0 && session.QueryShotsInFlight().Count == 0 && !session.QueryBoomerangInFlight(), "the boomerang came back");
            var turn = world.Flights.BoomerangTurns.Single();
            Assert.AreEqual(hero, turn.To, "it turned once toward the hero's tile");
            Assert.AreEqual(2, world.Flights.Ends.Count, "its first end and its return");
            var first = world.Flights.Ends[0];
            Assert.AreEqual(ProjectileStrikeKind.DestinationEnd, world.Flights.Ends[1].Strike);
            // 0x4B2870, 0x4B2690: a first end without a strike turns the boomerang back and then runs the end points; its return runs them once more. A flight that never took a step ends through the goal's own end, which asks none.
            var returns = unlaunched == world.Flights.Unlaunched;
            var firsts = first.Strike is ProjectileStrikeKind.RangeEnd or ProjectileStrikeKind.DestinationEnd ? 1 : 0;
            if (!returns) firsts = Math.Min(firsts, world.Flights.ShotEndScripts.Count);
            Assert.AreEqual(firsts + (returns ? 1 : 0), world.Flights.ShotEndScripts.Count, $"the end points of first {first.Strike}");
            Assert.IsTrue(world.Flights.ShotEndScripts.All(e => e.Attacker == SessionEventKinds.PlayerEntity && e.Weapon == wielded && !e.Thrown && e.Points[0] is ScrPoint.Hit or ScrPoint.Miss));
            if (returns) Assert.IsTrue(world.Flights.ShotEndScripts[^1] is { Destination: true } last && last.Points[0] == ScrPoint.Hit, "the return runs the hit script");
            hit = Hit(result);
            if (hit) Assert.IsTrue(first.Strike == ProjectileStrikeKind.Target && first.Struck == target.Entity, $"a hit turns at its target ({first.Strike} {first.Struck})");
            else Assert.AreNotEqual(ProjectileStrikeKind.Target, first.Strike, "a miss never strikes its target");
            // 0x4A9AD0: back in the hand, the response starts a new attack goal on the target (it may have fallen to the hit).
            if (world.HeroAttack is { } goal && goal.Entity == target.Entity) reattacks++;
            world.CancelAttack();
            world.Actions.Runs.LoseAll("TEST_RESPONSE_CUT");
        }
        if (throws == 0) Assert.Inconclusive("a critical miss took the boomerang before its first flight");
        Assert.IsTrue(reattacks > 0 || world.Combat.Target(session, world.MapNumber, target.Row.Key) is { Dead: true }, $"the response attacked again after a return ({reattacks} of {throws})");
    }

    // ARC-TECHNOLOGY-1635 (TT15): a trap's shot (script 30002) from a scenery, portal or trap object 3..8 cells from the hero, fired through the cast host as a trap would: it flies as a projectile and hurts the hero by
    // the drawn amount only where it meets them; a hero that left the line is not struck; a shot in flight survives a save and a load and strikes as the live one did.
    [TestMethod, TestCategory("RealData")]
    public void A_traps_shot_flies_strikes_and_survives_a_save()
    {
        if (Open(spells: true) is not { } scene) return;
        var (world, target, hero) = scene;
        var lines = world.LineOfFireNow()!;
        var shooter = world.Area.Snapshot.Objects.Where(r => r.Scope == AreaScope.Core && r.Type is 1 or 3 or 17 && r.WorldX is not null && r.WorldY is not null && world.SpellCastMap.IdOf(r.Key) is not null)
            .Select(r => (Row: r, Cell: At(r)))
            .Where(c => ProjectileRules.Distance(c.Cell, hero) is >= 3 and <= 8 && lines.Contains(c.Cell))
            .OrderByDescending(c => ProjectileRules.Distance(c.Cell, hero)).ThenBy(c => world.SpellCastMap.IdOf(c.Row.Key), StringComparer.Ordinal)
            .Select(c => ((AreaObjectRecord Row, CellCoord Cell)?)c).FirstOrDefault();
        Assert.IsNotNull(shooter, "a scenery, portal or trap object stands 3..8 cells from the hero");
        var (row, shooterCell) = shooter.Value;
        var id = world.SpellCastMap.IdOf(row.Key)!;
        var aside = Shootings(world, target, 3, 6).Take(40).ToArray().Where(c =>
        {
            double ax = hero.X - shooterCell.X, ay = hero.Y - shooterCell.Y, length = Math.Sqrt(ax * ax + ay * ay);
            return Math.Abs((c.X - shooterCell.X) * ay - (c.Y - shooterCell.Y) * ax) / length >= 2.0;
        }).Select(c => (CellCoord?)c).FirstOrDefault();
        // The trap's counters: no spell, the shooter's tag 5, amounts 1..2 (the hero is healed between the parts).
        var firing = new SessionTrapFiring(id, SessionSpellCaster.Hero, TrapRules.NativeRun(30002, TrapRules.NonmagicalFlag)!.Value, unchecked((int)(5u << 16 | 2u << 8 | 1u)), 0)
        {
            Shooters = [new(id, TrapEffectRules.ShooterScript, unchecked((int)(5u << 16)))],
        };
        int HeroHp() => world.Session.QueryHeroLife()!.Status.HitPoints;
        SessionTrapVictim Fire()
        {
            world.Flights.TrapShotLaunches.Clear(); world.Flights.TrapShotEnds.Clear();
            var fired = world.FireTrapShot(firing);
            Assert.IsTrue(fired.Hit == SessionTrapHit.InFlight && world.Flights.TrapShotLaunches.Count == 1 && world.ProjectilesInFlight == 1 && world.Session.QueryShotsInFlight().Count == 1,
                $"the shot flies as a projectile ({fired.Hit}, {world.ProjectilesInFlight} in flight)");
            return fired;
        }
        void Flown()
        {
            Fly(world, 1200);
            Assert.IsTrue(world.ProjectilesInFlight == 0 && world.Session.QueryShotsInFlight().Count == 0, "the missile ended");
        }

        Heal(scene);
        Stand(scene, hero);
        var hp = HeroHp();
        var struck = Fire();
        Assert.IsTrue(HeroHp() == hp && world.Flights.TrapShotEnds.Count == 0, "no damage and no strike while it flies");
        Flown();
        var end = world.Flights.TrapShotEnds.Single();
        Assert.IsTrue(end is { Strike: ProjectileStrikeKind.Target, Struck: SessionSpellCaster.Hero, Hit: SessionTrapHit.Damaged }, $"the missile struck the hero where it met it ({end.Strike}:{end.Struck} {end.Hit})");
        Assert.AreEqual(struck.Amount, hp - HeroHp(), "for the drawn amount");
        Assert.AreEqual($"{SessionSpellCaster.Hero} 30002", string.Join(' ', world.Log.Of("trap-fires").Select(e => $"{e.Subject} {e.Detail}")), "the host hears of the run once, for its bow");
        // The hit is heard once, from the shooter object.
        string[] Heard() => world.Log.Of("trap-shot-hit").Select(e => $"{e.Subject}: {e.Detail}").ToArray();
        CollectionAssert.AreEqual(new[] { $"{id}: 15 from {shooterCell.X},{shooterCell.Y}" }, Heard());

        // A hero that left the line is not struck.
        Assert.IsNotNull(aside, "a standable cell lies two cells off the line");
        Heal(scene);
        hp = HeroHp();
        Fire();
        Stand(scene, aside.Value);
        Flown();
        var passed = world.Flights.TrapShotEnds.Single();
        Assert.IsTrue(passed.Struck != SessionSpellCaster.Hero && HeroHp() == hp, $"the hero that left the line was not struck ({passed.Strike}:{passed.Struck ?? "none"})");
        Assert.AreEqual(passed.Strike is ProjectileStrikeKind.Stray or ProjectileStrikeKind.Obstruction ? 2 : 1, Heard().Length, "a shot that met nothing is silent");

        // A shot in flight is saved, and after the load strikes as the live one did.
        for (var tries = 0; ; tries++)
        {
            Heal(scene);
            Stand(scene, hero);
            hp = HeroHp();
            Fire();
            world.Frames(2);
            if (world.ProjectilesInFlight == 1 || tries >= 4) break;
        }
        Assert.AreEqual(1, world.ProjectilesInFlight, "the shot to save still flies");
        var entity = world.ProjectileHostNow().Projectiles[0].Entity;
        var shot = new SessionShot(world.Flights.TrapShotLaunches[0].Shot);
        var directory = Directory.CreateTempSubdirectory("quest-trap-shot-").FullName;
        try
        {
            var slot = world.QuickSave(directory);
            var atSave = world.Session.QueryProjectile(entity);
            var facts = world.Session.QueryTrapShot(shot);
            Assert.IsTrue(atSave?.Flight is not null && facts is not null && world.Session.Capture().Flights.TrapShots.Count == 1, "the snapshot holds the shot, its projectile and its flight");
            Flown();
            var live = world.Flights.TrapShotEnds.Single();
            var liveHp = HeroHp();
            var running = world.Session;
            world.Load(slot);
            world.StartAi();
            Assert.AreNotSame(running, world.Session);
            Assert.AreEqual(facts, world.Session.QueryTrapShot(shot), "after the load the shot is the saved one");
            Assert.AreEqual(atSave, world.Session.QueryProjectile(entity), "and so is its projectile");
            world.Flights.TrapShotEnds.Clear();
            for (var frames = 0; frames < 800 && (world.Flights.TrapShotEnds.Count == 0 || world.ProjectilesInFlight > 0); frames++) world.Frames(1);
            var restored = world.Flights.TrapShotEnds.Single();
            Assert.AreEqual((live.Strike, live.Struck, live.Hit), (restored.Strike, restored.Struck, restored.Hit), "the restored shot ends as the live one");
            Assert.AreEqual(liveHp, HeroHp());
            Assert.AreEqual(0, world.Session.QueryShotsInFlight().Count);
            Assert.AreEqual(0, world.Session.QueryProjectiles().Count);
        }
        finally { Directory.Delete(directory, true); }
    }
}
