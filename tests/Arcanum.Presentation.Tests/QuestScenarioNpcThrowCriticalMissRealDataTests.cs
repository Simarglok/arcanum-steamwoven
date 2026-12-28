using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4556 scenario (<c>DAT_ROOT</c>; viewer rules epic #4415): the critical-miss leg of an NPC's thrown dagger, headless over the kit's world on the town sector and the real flight rules
/// (<see cref="AreaProjectileFlights"/>). It ran only in the windowed <c>npc-throw</c> stage, and only when the roll gave a critical miss, until ARC-DEV-4515 cut that stage to one throw. The lent dagger's own fields are
/// made certain to miss critically (a large to-hit penalty and critical-miss chance), so the check the session decides at the throw is a critical miss every time.
/// <para>ARC-COMBAT-2979 (ledger TQ31): the original never hurts the thrower on a critical miss of a throw: the flight ends at its first step on the thrower's own tile, with no hit step and no damage, and the dagger lands there.</para>
/// </summary>
[TestClass]
public sealed class QuestScenarioNpcThrowCriticalMissRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private const int DaggerPrototype = 6072;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : "";

    [TestMethod, TestCategory("RealData")]
    public void A_critical_miss_of_an_NPCs_thrown_dagger_hurts_nobody_and_the_dagger_lands_on_the_throwers_tile()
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
            if (!world.Actions.Place(start) || QuestScenarioNpcThrowRealDataTests.LineObject(world, at, start) is not null) continue;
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
                // The check the session decided at the throw was a miss (the lent fields make it certain) and it hurt nobody.
                Assert.IsFalse(launch.Hit, "the throw was decided a miss");
                Assert.AreEqual(thrownAt, after.HitPoints, "the thrower is not hurt");
                Assert.AreEqual(0, heroAtThrow - session.QueryHeroLife()!.Status.HitPoints, "nor is the hero it aimed at");
                Assert.IsTrue(end.Struck is null && strike.Struck is null, $"nothing was struck ({end.Strike} {end.Struck ?? "none"} {strike.Struck ?? "none"})");
                // The flight never leaves the thrower's tile and the dagger lands there.
                Assert.AreEqual(launch.From, launch.To, "the thrower's own tile is the destination");
                Assert.AreEqual(dagger, landing.Item, "the dagger's landing was recorded");
                Assert.AreNotEqual(GameSessionDisposition.Rejected, landing.Disposition, "the landing was accepted");
                Assert.AreEqual(launch.From, landing.Tile, "the dagger lands on the thrower's tile");
                Assert.IsFalse(flights.ShotEndItemEvents.Any(e => e.Shot.Id == launch.Shot), "no item event");
                Assert.IsFalse(flights.ShotEndScripts.Any(e => e.Shot.Id == launch.Shot), "no weapon script");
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
