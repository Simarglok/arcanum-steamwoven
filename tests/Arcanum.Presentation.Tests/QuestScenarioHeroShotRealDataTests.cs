using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ScrPoint = Arcanum.Scripting.Scr.ScrPoint;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4762 scenarios (<c>DAT_ROOT</c>, the game folder; viewer rules slice S3): the ranged shot, approach, projectile, saved-flight and expert-bow parts of the windowed smoke stage <c>ranged</c>
/// (ARC-COMBAT-015, ARC-COMBAT-016, ARC-COMBAT-018, ARC-DEV-270, ARC-DEV-288, ARC-COMBAT-1766), headless in the quest kit's world on the town sector. The goal's steps, the hit and the flight are the viewer's
/// own (<see cref="AreaHeroAttackSteps"/>, <see cref="AreaHeroBlows"/>, <see cref="AreaProjectileFlights"/>). As in the smoke the wielded kit weapon is lent a bow's values and a projectile art.
/// What stays out: the drawn arrow (the windowed stage), the attack's animation.
/// </summary>
[TestClass]
public sealed class QuestScenarioHeroShotRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);
    private const string Hero = "dwarf-male";
    private const int BowRange = 10;
    // The art of every installed bow (combat census).
    private const int MissileArt = 0x40000000;
    // The hit chance is a seeded roll, 25 % at the hero's bow level.
    private const int MaxShots = 60;

    private sealed record Scene(QuestWorld World, AreaCombatTarget Target, CellCoord Hero);

    private static AreaGridSession Grid(QuestWorld world) => (AreaGridSession)world.Hero.Session!;

    private static CellCoord At(AreaObjectRecord row) => new(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));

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
    private static Scene? Open()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, Map, default, sector: Town, premade: Hero);
        world.StartAi();
        // As in the smoke, no NPC acts: a wandering target would leave the tile the arrow flies to.
        world.NpcsAct = false;
        world.Frames(3);
        LendBow(world);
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

    // As in the smoke, the wielded kit weapon is lent a bow's values.
    private static void LendBow(QuestWorld world)
    {
        var session = world.Session;
        var wielded = session.QueryEquipment().Worn.FirstOrDefault(w => w.Slot == EquipmentSlot.Weapon && w.Item.Weapon is not null);
        Assert.IsNotNull(wielded?.Entity, "the pre-made hero wields a kit weapon");
        var kit = session.QueryHeroKit().Single(k => k.Entity == wielded!.Entity);
        var bow = wielded!.Item with
        {
            Weapon = wielded.Item.Weapon! with { Skill = CombatSkill.Bow, Range = BowRange, MagicRange = 0, AmmoType = null, AmmoConsumption = 0, CriticalMissChart = CriticalMissChart.Bows },
        };
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.Unequip(session.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.Equip(session.Version, wielded.Entity!, EquipmentSlot.Weapon, new(kit.Kind, [], false, bow), (_, _) => true,
            _ => SessionInsertVerdict.Accepted).Disposition);
        var hero = session.QueryHeroAttack()!;
        Assert.IsTrue(hero is { Skill: CombatSkill.Bow, Range: BowRange, Supported: true, RangedSkill: true }, $"the hero shoots a bow ({hero.Skill} {hero.Range})");
    }

    private static void Heal(Scene scene)
    {
        var session = scene.World.Session;
        if (session.QueryHeroLife() is { Status.IsDead: false }) session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
        Assert.AreNotEqual(GameSessionDisposition.Rejected, session.Heal(session.Version, scene.Target.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true }).Disposition);
    }

    private static void Stand(Scene scene, CellCoord cell)
    {
        Assert.IsTrue(scene.World.Actions.Place(cell), "the hero is placed");
        scene.World.Frames(1);
    }

    // One attack goal on the target, run until its first hit; a critical miss stuns the hero, so the stun run is cut for the next shot.
    private static SessionAttackResult? ShootOnce(Scene scene, AreaHeroAttackGoal? started = null)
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

    private static void Fly(QuestWorld world, int limit = 400)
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
            var shotFrom = Chebyshev(at, world.HeroCell);
            Assert.IsTrue(goal.ClearShotStop && shotFrom is >= 2 and <= BowRange, $"the walk stopped at a clear shot and the hit ran from {shotFrom} cells");
            approached = true;
            break;
        }
        Assert.IsTrue(approached || tried == 0, $"an approach ran from one of {tried} far cells");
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
        for (var shots = 0; shots < MaxShots && (hits == 0 || misses == 0); shots++)
        {
            if (session.QueryHeroAttack() is not { Skill: CombatSkill.Bow }) { bowLost = true; break; }
            Heal(scene);
            Stand(scene, hero);
            world.Flights.Ends.Clear(); world.Flights.ShotEndScripts.Clear();
            var unlaunched = world.Flights.Unlaunched;
            var result = ShootOnce(scene)!;
            Assert.IsTrue(result.Shot is { } && world.ProjectilesInFlight == 1, $"the shot flies ({result.Failure} {result.Resolution?.Outcome}, {world.ProjectilesInFlight} in flight)");
            var hit = Hit(result);
            var before = Hp();
            Assert.IsTrue(!hit || result.Life is null, "a hit deals nothing at the shot");
            for (var frames = 0; frames < 400 && world.ProjectilesInFlight > 0; frames++)
            {
                steps = Math.Max(steps, world.ProjectileHostNow().Projectiles[0].Flight.Steps);
                world.Frames(1);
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
            if (hit)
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
}
