using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core.Scenario;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-DEV-4556 scenario (<c>DAT_ROOT</c>; viewer rules epic #4415): the critical-miss leg of an NPC's thrown dagger, headless over the kit's world on the town sector and the real flight rules
/// (<see cref="AreaProjectileFlights"/>). It ran only in the windowed <c>npc-throw</c> stage, and only when the roll gave a critical miss, until ARC-DEV-4515 cut that stage to one throw. The lent dagger's own fields are
/// made certain to miss critically (a large to-hit penalty and critical-miss chance), so the check the session decides at the throw is a critical miss every time.
/// <para>It pins what the code does NOW, not what the original does. The original never hurts the thrower on a critical miss of a throw (0x4B3170 turns the context on the attacker, the flight ends on its first step, no hit step,
/// no damage; ledger TQ31, issue #2979): Steamwoven applies the self-hit at the throw and then still flies the dagger to its scatter tile. When #2979 is fixed this test fails on the thrower's damage and the flight and is to be
/// rewritten with it. A thrower that dies of its own self-hit keeps flying and its stray strike gets a kill credit with no life gate (issue #2725): not pinned here, no seed of the kit's rolls gives a lethal self-hit at full
/// health, so the kill credit asserted is the absence of one (the hero's kill total and the thrower stay as they were).</para>
/// </summary>
[TestClass]
public sealed class QuestScenarioNpcThrowCriticalMissRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private const int DaggerPrototype = 6072;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : "";

    [TestMethod, TestCategory("RealData")]
    public void A_critical_miss_of_an_NPCs_thrown_dagger_hurts_the_thrower_and_the_dagger_still_flies_to_its_scatter_tile()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.StartAi();
        var session = world.Session;
        var runtime = world.MapNumber;
        var flights = world.Flights;
        var plain = new AreaPrototypeItems(world.Stack).Fields(DaggerPrototype);
        Assert.IsTrue(plain is { Item: not null, Weapon: not null }, "prototype 6072 is a weapon");
        // Certain to miss, and to miss critically: the check's critical-miss chance is the weapon's magic chance added to the skill's own.
        var lent = plain! with { Weapon = plain.Weapon! with { BonusToHit = -1000, MagicCriticalMissChance = 1000 } };
        var judged = 0;
        foreach (var thrower in QuestScenarioNpcThrowRealDataTests.Throwers(world).Take(12))
        {
            if (!ThrowOnce(world, thrower, lent)) continue;
            judged++;
            break;
        }
        Assert.AreEqual(1, judged, "a thrower the hero can stand 4..6 cells from and the NPC throws at");
        Console.WriteLine($"npc-throw-critical-miss judged={judged} launches={flights.NpcThrowLaunches.Count} runtime={runtime} kills={session.QueryHeroKillLog()?.Total}");
    }

    private static bool ThrowOnce(QuestWorld world, (string Entity, AreaObjectRecord Row, AreaCombatTarget Target, string Dagger) thrower, CombatFields lent)
    {
        var session = world.Session;
        var flights = world.Flights;
        var entity = thrower.Entity;
        var dagger = thrower.Dagger;
        var life = thrower.Target.Build.Combat!.Target;
        var at = world.Ai.Tile(entity) ?? new CellCoord(checked((int)thrower.Row.WorldX!.Value), checked((int)thrower.Row.WorldY!.Value));
        var heroRecord = session.QueryHeroLife()!.Record.State;
        foreach (var start in QuestScenarioNpcThrowRealDataTests.Starts(at).Take(40))
        {
            if (!world.Actions.Place(start)) continue;
            try
            {
                world.Combat.LendItemFieldsForSmoke(dagger, lent);
                world.Frames(3);
                var host = world.Ai;
                if (session.QueryAiTick(entity) is null || host.ThrowableWeapon(entity) != dagger) continue;
                session.Heal(session.Version, life, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                var thrownAt = session.QueryLife(life).View!.Status.HitPoints;
                var killsBefore = session.QueryHeroKillLog()!.Total;
                host.HeroAttacked(entity);
                flights.NpcThrowLaunches.Clear(); flights.NpcShotStrikes.Clear(); flights.Ends.Clear(); flights.ThrownLandings.Clear(); flights.ShotEndItemEvents.Clear();
                var frames = 0;
                for (; frames < 1200 && flights.NpcThrowLaunches.Count == 0; frames++) world.Frames(1);
                if (flights.NpcThrowLaunches.Count == 0) continue; // this start cell gives no throw: the next one
                var launch = flights.NpcThrowLaunches[0];
                Assert.AreEqual(dagger, launch.Item, "the launched throw is the thrower's dagger");
                var heroAtThrow = session.QueryHeroLife()!.Status.HitPoints;
                for (var f = 0; f < 600 && (world.ProjectilesInFlight > 0 || session.QueryShotsInFlight().Count > 0 && flights.ThrownLandings.Count == 0); f++) world.Frames(1);
                Assert.AreEqual(0, world.ProjectilesInFlight, "the flight ended");
                var landing = flights.ThrownLandings.FirstOrDefault(l => l.Item == dagger);
                var end = flights.Ends.FirstOrDefault(e => e.Shot.Id == launch.Shot);
                var strike = flights.NpcShotStrikes.FirstOrDefault(s => s.Shot == launch.Shot);
                Assert.IsTrue(flights.Ends.Any(e => e.Shot.Id == launch.Shot), "the flight's end was recorded");
                var after = session.QueryLife(life).View!.Status;
                Console.WriteLine($"npc-throw-critical-miss shot={launch.Shot} hit={launch.Hit} thrower-hp={thrownAt}->{after.HitPoints} from={launch.From.X},{launch.From.Y} to={launch.To.X},{launch.To.Y} strike={end.Strike} struck={end.Struck ?? "none"} landed={landing.Tile.X},{landing.Tile.Y}");
                // The check the session decided at the throw was a miss (the lent fields make it certain) and its critical self-hit hurt the thrower (current behaviour: #2979, ledger TQ31 says the original never does).
                Assert.IsFalse(launch.Hit, "the throw was decided a miss");
                Assert.IsTrue(after.HitPoints < thrownAt, $"the critical miss turned on the thrower (hp {thrownAt} -> {after.HitPoints}); if this fails the self-hit is gone: #2979 is fixed, rewrite this test with it");
                Assert.IsFalse(after.IsDead, "the thrower survived its own self-hit (the dead-thrower stray strike of #2725 is not pinned here)");
                // Who is struck: no critter. The flight meets nothing living (a wall or scenery it ends on is an obstruction, not a strike of a critter), and the hero, the aimed tile only, loses nothing.
                Assert.IsTrue((end.Struck is null || end.Struck.StartsWith("wall:", StringComparison.Ordinal)) && (strike.Struck is null || strike.Struck.StartsWith("wall:", StringComparison.Ordinal))
                    && heroAtThrow - session.QueryHeroLife()!.Status.HitPoints == 0, $"no critter was struck ({end.Strike} {end.Struck ?? "none"} {strike.Struck ?? "none"})");
                // The end tile: the dagger flew on and landed where the flight ended (an obstruction, or within the scatter of the hero's tile), not on the thrower's tile as the original lands it.
                Assert.AreEqual(dagger, landing.Item, "the dagger's landing was recorded");
                Assert.AreNotEqual(GameSessionDisposition.Rejected, landing.Disposition, "the landing was accepted");
                Assert.IsTrue(end.Strike == ProjectileStrikeKind.Obstruction || ProjectileRules.Distance(landing.Tile, launch.To) <= 6, $"the dagger ended within its scatter of the aimed tile ({landing.Tile.X},{landing.Tile.Y} vs {launch.To.X},{launch.To.Y})");
                Assert.AreNotEqual(launch.From, landing.Tile, "the dagger did not land on the thrower's tile (the original lands it there, TQ31)");
                // The kill credit: none (no kill happened; a kill credited to the PC would raise the total).
                Assert.AreEqual(killsBefore, session.QueryHeroKillLog()!.Total, "no kill was credited");
                Assert.AreEqual(0, session.QueryShotsInFlight().Count, "no shot is left in the session");
                return true;
            }
            finally
            {
                world.Combat.LendItemFieldsForSmoke(dagger, null);
                if (session.QueryHeroLife()!.Status.IsDead) session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                var now = session.QueryHeroLife()!.Record.State;
                if (now.HitPointDamage > heroRecord.HitPointDamage || now.FatigueDamage > heroRecord.FatigueDamage)
                    session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { HitPoints = now.HitPointDamage - heroRecord.HitPointDamage, Fatigue = now.FatigueDamage - heroRecord.FatigueDamage });
            }
        }
        return false;
    }
}
