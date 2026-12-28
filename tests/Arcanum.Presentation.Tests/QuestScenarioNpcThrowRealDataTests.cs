using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4515 scenario (<c>DAT_ROOT</c>, the game folder; viewer rules slice S3b): the game-state half of the windowed smoke stage <c>npc-throw</c> (ARC-DEV-1762, ARC-COMBAT-2523, ARC-COMBAT-2693), headless over the
/// kit's world on the town sector. A free NPC whose worn weapon is a seed item is lent the installed throwing dagger's own fields (prototype 6072, the "default throws" weapon with a projectile art), the hero stands four to
/// six cells from it and the NPC is told of the hero's attack. The real projectile rules (<see cref="AreaProjectileFlights"/>, the viewer's own) fly the chain: the dagger leaves the NPC's hand and lies hidden on the
/// thrower's cell while it flies, the check the session decided at the throw plays out (a hit at the hero's tile strikes nothing and hurts nobody, a miss scatters within its reach), the dagger lands where the flight ends
/// (listed on the ground, no decay) and nothing is left in flight or in the session. What stays out: the ground body drawn again where it landed and the floaters of a critical miss's self-hit (drawing; the windowed
/// <c>ranged</c> stage draws a landed item), and the flight's pace by the weapon's eye-candy list (the kit has none).
/// </summary>
[TestClass]
public sealed class QuestScenarioNpcThrowRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private const int DaggerPrototype = 6072;
    internal static readonly AreaSectorCoordinate Town = new(1409, 1314);

    private static string Root() => Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root ? root : "";

    [TestMethod, TestCategory("RealData")]
    public void A_free_NPC_throws_its_lent_dagger_which_flies_lands_and_hurts_by_the_decided_check()
    {
        if (Root() is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.StartAi();
        var session = world.Session;
        var runtime = world.MapNumber;
        var flights = world.Flights;
        var daggerFields = new AreaPrototypeItems(world.Stack).Fields(DaggerPrototype);
        Assert.IsTrue(daggerFields is { Item: not null, Weapon: { } w } && w.Flags.HasFlag(CombatWeaponFlags.DefaultThrows) && w.MissileArt != CombatWeaponFields.NoMissileArt, "prototype 6072 is a throwing weapon with a projectile art");

        var holders = session.QueryMapInventory(new(runtime))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free).ToArray();
        var throwers = Throwers(world);
        Assert.IsTrue(throwers.Count > 0, $"a free NPC wields a seed weapon among {holders.Length} free NPCs");

        var judged = 0;
        var decidedHit = false;
        foreach (var thrower in throwers.Take(12))
        {
            if (ThrowOnce(world, thrower, daggerFields!, judged + 1) is not { } hit) continue;
            judged++;
            if (hit) { decidedHit = true; break; }
        }
        Assert.IsTrue(judged > 0, $"a thrower the hero can stand 4..6 cells from and the NPC throws at, among {throwers.Count}");
        Console.WriteLine($"npc-throw judged={judged} decidedHit={decidedHit} launches={flights.NpcThrowLaunches.Count}");
    }

    /// <summary>The wielders: free, living NPCs whose worn weapon is a seed item (it has an object row, whose fields can be lent) with no no-drop flag and no scripts.</summary>
    internal static List<(string Entity, AreaObjectRecord Row, AreaCombatTarget Target, string Dagger)> Throwers(QuestWorld world)
    {
        var session = world.Session;
        var runtime = world.MapNumber;
        var inventory = world.Inventory.Map(runtime) ?? throw new AssertFailedException("the map has an inventory");
        var holders = session.QueryMapInventory(new(runtime))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free).ToArray();
        var throwers = new List<(string Entity, AreaObjectRecord Row, AreaCombatTarget Target, string Dagger)>();
        foreach (var holder in holders)
        {
            if (inventory.Row(holder.Entity) is not { Scope: AreaScope.Core } row || world.Combat.Worn(session, runtime, holder.Entity) is not { } worn) continue;
            foreach (var item in worn)
            {
                if (item.Slot != EquipmentSlot.Weapon || item.Wear.NoDrop || item.Fields.Object.ScriptPoints.Count != 0 || session.QueryNpcInventory(holder.Entity).Any(made => made.Entity == item.Entity)
                    || world.Combat.Target(session, runtime, row.Key) is not { Build.Combat: not null } target || session.QueryLife(target.Build.Combat!.Target).View is not { } life || life.Status.IsDead) continue;
                throwers.Add((holder.Entity, row, target, item.Entity));
            }
        }
        return throwers;
    }

    /// <summary>The cells four to six from <paramref name="at"/>, nearest ring first (the stage's near-target search for the hero's place).</summary>
    internal static List<CellCoord> Starts(CellCoord at)
    {
        var starts = new List<CellCoord>();
        for (var range = 4; range <= 6; range++)
            for (var dx = -range; dx <= range; dx++)
                for (var dy = -range; dy <= range; dy++)
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == range) starts.Add(new(at.X + dx, at.Y + dy));
        return starts;
    }

    /// <summary>ARC-COMBAT-6465: the object that is no critter on the line of fire: a throw past it hits it without a roll, so the throws at the hero's tile judged here need none.</summary>
    internal static AreaObjectRecord? LineObject(QuestWorld world, CellCoord from, CellCoord to) =>
        LineOfFireRules.Trace(from, 0, 0, to, world.LineOfFireNow()!, world.Session.Rules.Combat).Blocker is { Type: not (15 or 16) } thing ? thing : null;

    // One throw of one thrower; true when the session decided it a hit (the hit leg then ran), null when no start cell or no throw.
    private static bool? ThrowOnce(QuestWorld world, (string Entity, AreaObjectRecord Row, AreaCombatTarget Target, string Dagger) thrower, CombatFields daggerFields, int index)
    {
        var session = world.Session;
        var runtime = world.MapNumber;
        var flights = world.Flights;
        var entity = thrower.Entity;
        var dagger = thrower.Dagger;
        var at = world.Ai.Tile(entity) ?? new CellCoord(checked((int)thrower.Row.WorldX!.Value), checked((int)thrower.Row.WorldY!.Value));
        // The hero stands four to six cells from the thrower, on a cell the map admits (the stage's near-target search), nearest first.
        var starts = Starts(at);
        var heroRecord = session.QueryHeroLife()!.Record.State;
        foreach (var start in starts.Take(40))
        {
            if (!world.Actions.Place(start) || LineObject(world, at, start) is not null) continue;
            try
            {
                world.Combat.LendItemFieldsForSmoke(dagger, daggerFields);
                world.Frames(3);
                var host = world.Ai;
                if (session.QueryAiTick(entity) is null || host.ThrowableWeapon(entity) != dagger) continue;
                session.Heal(session.Version, thrower.Target.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                host.HeroAttacked(entity);
                flights.NpcThrowLaunches.Clear(); flights.NpcShotStrikes.Clear(); flights.Ends.Clear(); flights.ThrownLandings.Clear(); flights.ShotEndItemEvents.Clear();
                var frames = 0;
                for (; frames < 1200 && flights.NpcThrowLaunches.Count == 0; frames++) world.Frames(1);
                if (flights.NpcThrowLaunches.Count == 0) continue; // this start cell gives no throw (no line, out of reach): the next one
                var launch = flights.NpcThrowLaunches[0];
                Assert.AreEqual(entity, launch.Thrower, $"throw {index}: the launched throw is the thrower's");
                Assert.AreEqual(dagger, launch.Item, $"throw {index}: the launched throw is the thrower's dagger");
                var heroAtThrow = session.QueryHeroLife()!.Status.HitPoints;
                // The dagger left the NPC's hand at the throw and lies hidden on the thrower's cell while it flies (the shot holds it in both NPC stores).
                Assert.IsFalse(world.Combat.WornItems(session, runtime, entity)?.ContainsKey(EquipmentSlot.Weapon) == true, $"throw {index}: the dagger left the thrower's hand");
                Assert.IsTrue(launch.InFlight && launch.Lying == launch.From, $"throw {index}: it lies hidden on the thrower's cell {launch.From.X},{launch.From.Y} while it flies (in flight {launch.InFlight}, lying {launch.Lying?.X},{launch.Lying?.Y})");
                for (var f = 0; f < 600 && (world.ProjectilesInFlight > 0 || session.QueryShotsInFlight().Count > 0 && flights.ThrownLandings.Count == 0); f++) world.Frames(1);
                Assert.AreEqual(0, world.ProjectilesInFlight, $"throw {index}: the flight ended");
                Assert.IsTrue(flights.ThrownLandings.Count > 0, $"throw {index}: the dagger landed");
                Assert.AreEqual(0, session.QueryShotsInFlight().Count, $"throw {index}: no shot is left in the session");
                var landing = flights.ThrownLandings.FirstOrDefault(l => l.Item == dagger);
                Assert.AreEqual(dagger, landing.Item, $"throw {index}: the dagger's own landing was recorded");
                Assert.AreNotEqual(GameSessionDisposition.Rejected, landing.Disposition, $"throw {index}: the landing was accepted");
                var end = flights.Ends.FirstOrDefault(e => e.Shot.Id == launch.Shot);
                var strike = flights.NpcShotStrikes.FirstOrDefault(s => s.Shot == launch.Shot);
                var lying = session.QueryMapInventory(new(runtime))!.Ground.FirstOrDefault(ground => ground.Item.Entity == dagger)?.Cell;
                Assert.IsTrue(lying == landing.Tile && !session.QueryItemInFlight(dagger) && session.QueryItemDecays().All(d => d.Entity != dagger),
                    $"throw {index}: the dagger lies where the flight ended without decay ({lying?.X},{lying?.Y} vs {landing.Tile.X},{landing.Tile.Y})");
                // ARC-COMBAT-2425 (ledger TW10, TW11): an NPC's throw holds the hero's tile as a location and no object, and the line of fire never names the critter on the target tile, so nothing is struck by name.
                // ARC-COMBAT-2523 (TW11): a hit flies to the hero's tile, lands there and hurts nobody; a miss flies to its scatter tile, where a critter it passes takes a forced hit and a critical miss turns on the thrower.
                var lost = heroAtThrow - session.QueryHeroLife()!.Status.HitPoints;
                // A flight that met a scenery piece on the way ends there (an obstruction): the test judges the hero's tile only when the dagger flew to it.
                var obstructed = end.Strike == ProjectileStrikeKind.Obstruction;
                if (launch.Hit)
                {
                    Assert.IsTrue(strike.Struck is null && end.Strike != ProjectileStrikeKind.Target && (obstructed || end.Struck is null), $"throw {index}: a hit at the hero's tile strikes nothing ({end.Strike} {end.Struck ?? "none"} {strike.Struck ?? "none"})");
                    Assert.IsTrue((obstructed || landing.Tile == launch.To) && lost == 0, $"throw {index}: the dagger landed on the hero's tile (or met an obstruction) and hurt nobody (landed {landing.Tile.X},{landing.Tile.Y} aimed {launch.To.X},{launch.To.Y}, lost {lost})");
                }
                else
                    Assert.IsTrue(obstructed || ProjectileRules.Distance(landing.Tile, launch.To) <= 6, $"throw {index}: a miss lands within its scatter of the hero's tile or where an obstruction stopped its flight (landed {landing.Tile.X},{landing.Tile.Y} aimed {launch.To.X},{launch.To.Y})");
                // ARC-MAGIC-5723: the thrower takes its dagger up again, an item the session added to it now, wields it at its AI gate and throws it as before.
                Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItemByNpc(session.Version, entity, dagger, _ => SessionInsertVerdict.Accepted).Disposition, $"throw {index}: the thrower took it up again");
                var restock = new AreaRestockHost(session, world.Inventory, world.Barter, new QuestScenarioNpcEncumbranceRealDataTests.Offscreen());
                var wields = new AreaEventWorld(() => world.Combat, () => null, restock: () => restock, itemScripts: () => world.Inventory.ItemScripts(session));
                Assert.AreEqual(GameSessionFailure.None, session.RewieldNpc(session.Version, entity, true, wields).Failure);
                Assert.AreEqual(dagger, host.ThrowableWeapon(entity), $"throw {index}: it wields it again");
                Assert.IsTrue(host.ThrowItem(entity, dagger, start), $"throw {index}: {host.TraceOf(entity)?.Throw}");
                Assert.IsFalse(session.QueryHolderItems(entity)!.Any(held => held.Entity == dagger), $"throw {index}: it left the list again");
                for (var f = 0; f < 600 && world.ProjectilesInFlight > 0; f++) world.Frames(1);
                Assert.AreEqual(1, session.QueryMapInventory(new(runtime))!.Ground.Count(ground => ground.Item.Entity == dagger), $"throw {index}: one dagger lies there");
                Console.WriteLine($"npc-throw throw={index} shot={launch.Shot} hit={launch.Hit} from={launch.From.X},{launch.From.Y} to={launch.To.X},{launch.To.Y} strike={end.Strike} landed={landing.Tile.X},{landing.Tile.Y} lost={lost} frames={frames}");
                return launch.Hit;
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
        return null;
    }
}
