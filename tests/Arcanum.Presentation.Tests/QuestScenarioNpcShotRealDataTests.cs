using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Presentation.Scenario;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4550 scenarios (<c>DAT_ROOT</c>, the game folder; viewer rules slice S3 remainder): the game-state half of the windowed smoke stage <c>npc-shot</c> (ARC-DEV-282, ARC-COMBAT-1766, ARC-COMBAT-1140,
/// ARC-COMBAT-3848), headless over the kit's world on the town sector. A free NPC of the map that wields a bow or firearm with a projectile art (no lent weapon) has the hero four to six cells from it and is told of
/// the hero's attack; its arrows fly through the real projectile rules (<see cref="AreaProjectileFlights"/>, the viewer's own). A second scenario sends a missed arrow through a door, container or scenery that stops the
/// line of fire; a third lends the archer's weapon an installed boomerang's fields. What stays out: the arrow drawn in flight (the windowed stub of the stage), and the flight's pace by the weapon's eye-candy list.
/// </summary>
[TestClass]
public sealed class QuestScenarioNpcShotRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    private sealed record Archer(string Entity, AreaObjectRecord Row, AreaCombatTarget Target);

    private static QuestWorld? Open()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.StartAi();
        return world;
    }

    [TestMethod, TestCategory("RealData")]
    public void An_archers_arrows_fly_end_and_hurt_the_hero_only_by_a_decided_hit()
    {
        if (Open() is not { } world) return;
        var session = world.Session;
        var flights = world.Flights;
        var (archer, _) = Engage(world);
        var entity = archer.Entity;

        var seenHit = false;
        var seenMiss = false;
        var judged = 0;
        // Shot after shot of the same archer until both a decided hit and a decided miss have been judged.
        for (var next = 0; judged < 40 && !(seenHit && seenMiss); next++)
        {
            for (var f = 0; f < 1200 && flights.NpcShotLaunches.Count <= next; f++) world.Frames(1);
            Assert.IsTrue(flights.NpcShotLaunches.Count > next, $"the archer shot again after {judged} shots: {world.Ai.TraceOf(entity)?.Perform} {world.Ai.TraceOf(entity)?.Hit} danger={session.QueryDanger(entity).State}");
            var shot = flights.NpcShotLaunches[next];
            Assert.AreEqual(entity, shot.Shooter, "the launched arrow is the archer's");
            var heroAtShot = session.QueryHeroLife()!.Status.HitPoints;
            for (var f = 0; f < 600 && Flying(world, new SessionShot(shot.Shot)); f++) world.Frames(1);
            Assert.IsFalse(Flying(world, new SessionShot(shot.Shot)), "the arrow's flight ended and the session holds no shot");
            Assert.IsTrue(flights.Ends.Any(e => e.Shot.Id == shot.Shot), "the flight's end was recorded");
            var end = flights.Ends.First(e => e.Shot.Id == shot.Shot);
            var lost = heroAtShot - session.QueryHeroLife()!.Status.HitPoints;
            judged++;

            // ARC-COMBAT-1766 (0x4B2870, PF9, PS5): an arrow that ends without a strike asked the bow's end points once with the archer as the shooter and the hero as the extra object; a strike asked none here.
            var asked = flights.ShotEndScripts.Where(e => e.Shot.Id == shot.Shot).ToArray();
            var endedFree = end.Strike is ProjectileStrikeKind.RangeEnd or ProjectileStrikeKind.DestinationEnd;
            Assert.IsTrue(asked.Length <= (endedFree ? 1 : 0) && asked.All(e => e.Attacker == entity && !e.Thrown && e.Target == SessionEventKinds.PlayerEntity && e.Points.Count > 0
                && e.Points[0] == (e.Destination ? Arcanum.Scripting.Scr.ScrPoint.Hit : Arcanum.Scripting.Scr.ScrPoint.Miss)), $"the arrow's end asked the bow's end points for the archer and the hero ({asked.Length} sets, end {end.Strike})");
            // A shot decided as a hit that reached the hero damaged it; a missed shot did not hurt the hero it was aimed at.
            var strikes = flights.NpcShotStrikes.Where(s => s.Shot == shot.Shot && s.Struck == AiSchedulerRules.Pc).ToArray();
            if (shot.Hit && strikes.Length > 0) { Assert.IsTrue(strikes[0].Damage is > 0 || lost > 0, "a hit shot that reached the hero damaged it"); seenHit = true; }
            if (!shot.Hit) { Assert.IsFalse(strikes.Any(s => s.Damage is > 0), "a missed shot did not hurt the hero it was aimed at"); seenMiss = true; }
            Console.WriteLine($"npc-shot shot={shot.Shot} hit={shot.Hit} strike={end.Strike} struck={end.Struck ?? "none"} lost={lost} endScripts={asked.Length}");
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
        }
        Assert.IsTrue(seenHit && seenMiss, $"a hit and a miss were judged (hit {seenHit}, miss {seenMiss} of {judged} shots)");
    }

    // ARC-MAGIC-5631 (PF1, PF2; 0x4B39B0, 0x4B24F0): the attack step of a real archer at a creature the session created launches its arrow; the arrow is in a save made in flight and flies on after the load.
    [TestMethod, TestCategory("RealData")]
    public void An_arrow_at_a_created_creature_flies_and_flies_on_after_a_load()
    {
        if (Open() is not { } world) return;
        using var _ = world;
        var session = world.Session;
        world.Frames(2);
        world.NpcsAct = false; // only the shot asked below
        var prototype = world.WorldData.Encounters.Tables.SelectMany(rows => rows).SelectMany(row => row.Groups).Select(group => group.Prototype).First();
        SessionShot? shot = null;
        string? target = null;
        foreach (var archer in Archers(world))
        {
            if (world.Ai.Tile(archer.Entity) is not { } at) continue;
            foreach (var cell in QuestScenarioNpcThrowRealDataTests.Starts(at).Take(12))
            {
                if (world.Steps.Terrain(new(cell.X, cell.Y))?.Disposition != Arcanum.Data.Traversal.CardinalTraversalDisposition.Open) continue;
                if (session.CreateObject(session.Version, SessionCreatedKind.Critter, prototype, new(world.MapNumber), cell).Object is not { } made) continue;
                world.SyncCreatedCritters();
                var before = world.Flights.NpcShotLaunches.Count;
                world.Ai.Hit(archer.Entity, made.Entity);
                if (world.ProjectileHostNow().Projectiles.FirstOrDefault(p => p.Launched?.Target == made.Entity) is { } arrow)
                {
                    Assert.IsTrue(world.Flights.NpcShotLaunches.Count > before);
                    (shot, target) = (arrow.Shot, made.Entity);
                    break;
                }
                session.DestroyCreatedObject(session.Version, made.Entity);
                world.SyncCreatedCritters();
            }
            if (shot is not null) break;
        }
        Assert.IsNotNull(shot, "an archer of the town shot at the created creature");
        world.Frames(2);
        Assert.IsTrue(world.ProjectileHostNow().Projectiles.Any(p => p.Shot == shot), "it is still in the air");
        var directory = Directory.CreateTempSubdirectory("quest-created-shot-").FullName;
        try
        {
            world.Load(world.QuickSave(directory));
            world.StartAi();
            world.NpcsAct = false;
            var restored = world.ProjectileHostNow().Projectiles.SingleOrDefault(p => p.Shot == shot);
            Assert.IsNotNull(restored, "the arrow is adopted after the load");
            Assert.AreEqual(target, AreaUseScriptHost.EntityId(restored.Target));
            for (var frame = 0; frame < 600 && Flying(world, shot!.Value); frame++) world.Frames(1);
            Assert.IsFalse(Flying(world, shot!.Value), "its flight ended");
            var end = world.Flights.Ends.Single(e => e.Shot == shot);
            Console.WriteLine($"created target={target} shot={shot} end={end.Strike} struck={end.Struck}");
        }
        finally { Directory.Delete(directory, true); }
    }

    // ARC-COMBAT-1140 (PF3, PF8, RH5): a missed arrow of the real archer flies on past its destination and strikes the first object that stops its way. A door, container or scenery of the map that the line map names the
    // blocker of the line from three cells before it to three beyond is struck by the archer's session-decided miss, launched from the cell before it to the next cell (so the object lies beyond the destination).
    [TestMethod, TestCategory("RealData")]
    public void A_missed_arrow_strikes_the_object_that_stops_its_way()
    {
        if (Open() is not { } world) return;
        var session = world.Session;
        var flights = world.Flights;
        var archer = Archers(world)[0];
        var runtime = world.MapNumber;
        world.Frames(3);
        var targets = world.ObjectTargetsNow() ?? throw new AssertFailedException("the map has object targets");
        var lineMap = world.LineOfFireNow() ?? throw new AssertFailedException("the map has a line-of-fire map");
        var combat = world.Combat.Build(session, runtime, archer.Entity).Combat;
        var worn = world.Combat.WornItems(session, runtime, archer.Entity);
        Assert.IsTrue(combat is not null && worn is not null, "the archer has its combat values");

        var candidates = world.Area.Snapshot.Objects.Where(row => row.Scope == AreaScope.Core && row.WorldX is not null && row.WorldY is not null)
            .Select(row => targets.Target(session, row.Key, r => world.Use.IsTrap(r) == true))
            .Where(t => t is { Refusal: null, Object: { } o } && t.Kind is DamageableObjectKind.Portal or DamageableObjectKind.Container or DamageableObjectKind.Scenery
                && !o.Baseline.Invulnerable && !o.Baseline.Busted && !o.Baseline.JunkPile)
            .Select(t => (Target: t!, State: session.QueryObject(t!.Object!))).Where(c => c.State.HitPoints > 0).Take(600).ToArray();
        (AreaObjectAttackTarget Target, SessionObjectState State)? chosen = null;
        CellCoord from = default, to = default;
        foreach (var candidate in candidates)
        {
            var cell = new CellCoord(checked((int)candidate.Target.Row.WorldX!.Value), checked((int)candidate.Target.Row.WorldY!.Value));
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
            {
                var a = new CellCoord(cell.X - 3 * dx, cell.Y - 3 * dy);
                var b = new CellCoord(cell.X + 3 * dx, cell.Y + 3 * dy);
                if (!lineMap.Contains(a) || !lineMap.Contains(b)) continue;
                if (LineOfFireRules.Trace(a, 0, 0, b, lineMap, session.Rules.Combat).Blocker is not { } blocker || blocker.Key != candidate.Target.Row.Key) continue;
                (chosen, from, to) = (candidate, a, new CellCoord(a.X + dx, a.Y + dy));
                break;
            }
            if (chosen is not null) break;
        }
        Assert.IsNotNull(chosen, $"a door, container or scenery of {candidates.Length} stops a straight line of fire at its own cell");
        var picked = chosen.Value;

        var shot = FlyMissedArrow(world, archer, from, to);
        var after = session.QueryObject(picked.Target.Object!);
        var strike = flights.NpcShotStrikes.FirstOrDefault(x => x.Shot == shot.Id);
        var end = flights.Ends.FirstOrDefault(e => e.Shot.Id == shot.Id);
        Console.WriteLine($"npc-shot object target={picked.Target.Entity} kind={picked.Target.Kind} from={from.X},{from.Y} to={to.X},{to.Y} strike={end.Strike} struck={end.Struck ?? "none"} "
            + $"disposition={strike.Disposition} damage={strike.Damage} before={picked.State.Damage}/{picked.State.Condition} after={after.Damage}/{after.Condition}");
        Assert.IsTrue(strike.Struck == picked.Target.Entity && strike.Disposition != GameSessionDisposition.Rejected, "the archer's arrow struck the object through the session");
        Assert.IsTrue(after.Damage > picked.State.Damage || after.Condition != picked.State.Condition, "the arrow changed the object's damage or condition");
    }

    // Ledger R5766: an item on the ground takes the arrow shot at it: a made item lies four to six cells from an archer, whose attack step on it launches the arrow, and the arrow's strike damages it.
    [TestMethod, TestCategory("RealData")]
    public void An_archers_arrow_at_an_item_on_the_ground_strikes_it()
    {
        if (Open() is not { } world) return;
        using var _ = world;
        world.UseSpells();
        world.StartAi();
        var session = world.Session;
        world.Frames(2);
        world.NpcsAct = false; // only the shots asked below
        const int weapon = 15100;
        session.AttachItemWeights(world.Schematics.WeightOf);
        var kind = world.Schematics.Kind(weapon) ?? throw new AssertFailedException("the prototype has a kind");
        var tried = new List<string>();
        foreach (var archer in Archers(world))
        {
            if (world.Ai.Tile(archer.Entity) is not { } at) continue;
            foreach (var cell in QuestScenarioNpcThrowRealDataTests.Starts(at).Take(12))
            {
                if (world.Steps.Terrain(new(cell.X, cell.Y))?.Disposition != Arcanum.Data.Traversal.CardinalTraversalDisposition.Open) continue;
                if (session.CreateGroundItem(session.Version, kind, new(world.MapNumber), cell, world.DropMap(), DropOwner.PcSide).Item is not { } item) continue;
                var baseline = world.SpellCastMap.LyingTarget(item)?.Item?.Baseline ?? throw new AssertFailedException("the item is a target");
                world.Ai.Hit(archer.Entity, item);
                if (world.ProjectileHostNow().Projectiles.FirstOrDefault(p => p.Launched?.Target == item) is not { } arrow) { tried.Add($"{cell}: {world.Ai.TraceOf(archer.Entity)?.Hit}"); continue; }
                for (var frame = 0; frame < 600 && Flying(world, arrow.Shot); frame++) world.Frames(1);
                var strike = world.Flights.NpcShotStrikes.SingleOrDefault(s => s.Shot == arrow.Shot.Id);
                var end = world.Flights.Ends.Single(e => e.Shot == arrow.Shot);
                tried.Add($"{cell}: end={end.Strike} struck={end.Struck} {strike.Disposition}");
                if (strike.Struck != item) continue;
                Assert.AreEqual(GameSessionDisposition.Changed, strike.Disposition, tried[^1]);
                // The item's material may take the whole of a weak arrow off: the next cell's item is tried then.
                if (session.QueryItemCondition(item, baseline) is not { Damage: > 0 }) { tried[^1] += " unhurt"; continue; }
                return;
            }
        }
        Assert.Fail(string.Join("\n", tried.Take(20)));
    }

    // A shot the session decided a miss (an object past the destination is struck by a missed shot only), launched from one cell toward the next and flown to its end.
    private static SessionShot FlyMissedArrow(QuestWorld world, Archer archer, CellCoord from, CellCoord to)
    {
        var session = world.Session;
        var runtime = world.MapNumber;
        var combat = world.Combat.Build(session, runtime, archer.Entity).Combat;
        var worn = world.Combat.WornItems(session, runtime, archer.Entity);
        Assert.IsTrue(combat is not null && worn is not null, "the archer has its combat values");
        SessionAttackResult? decided = null;
        for (var attempt = 0; attempt < 800 && !(decided?.Shot is { } maybe && session.QueryNpcShot(maybe) is { Hit: false }); attempt++)
        {
            foreach (var leaked in decided?.Shots ?? []) session.EndShot(leaked);
            decided = session.AttackByNpc(session.Version, new SessionNpcAttack(combat!) { Distance = 6, LineOfFire = new(0, false), AttackerWorn = worn!, Flight = true });
        }
        Assert.IsTrue(decided?.Shot is { } missed && session.QueryNpcShot(missed) is { Hit: false }, "the session decided a missed flying shot of the archer");
        foreach (var extra in decided!.Shots.Skip(1)) session.EndShot(extra);
        var shot = decided.Shot!.Value;
        Assert.IsTrue(world.Flights.AiLaunchShot(archer.Entity, AiSchedulerRules.Pc, shot, from, to), "the arrow launched toward the destination");
        for (var f = 0; f < 600 && Flying(world, shot); f++) world.Frames(1);
        Assert.IsFalse(Flying(world, shot), "the arrow's flight ended and the session holds no shot");
        return shot;
    }

    [TestMethod, TestCategory("RealData")]
    public void A_missed_arrow_flying_free_strikes_a_closed_door()
    {
        if (Open() is not { } world) return;
        MissedArrowStrikesClosedPortal(world, shootThrough: false);
    }

    // The installed grates (closed portals with the shoot-through object flag) are on a few maps; the first that has an archer and a launch line is judged.
    [TestMethod, TestCategory("RealData")]
    public void A_missed_arrow_flying_free_strikes_a_closed_shoot_through_grate()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var notes = new List<string>();
        foreach (var map in new[] { "bmc", "stonecutter clan", "wheel clan" })
        {
            var world = QuestWorld.Open(root, map, default);
            world.StartAi();
            try { MissedArrowStrikesClosedPortal(world, shootThrough: true); return; }
            catch (AssertInconclusiveException e) { notes.Add(map + ": " + e.Message); }
            catch (AssertFailedException e) when (e.Message.Contains("a free NPC with a bow")) { notes.Add(map + ": no archer"); }
        }
        Assert.Inconclusive(string.Join("; ", notes));
    }

    // ARC-DEV-2629 (viewer wiring of ARC-COMBAT-1725, ledger PF7, VCG4): a missed arrow flying free past its destination is stopped by a closed portal on the edge it crosses (the projectile's own step cost flag 0x1,
    // ProjectileMap.Obstruction), a door and a shoot-through grate alike. The grate is the case that tells the flag: without it the cover test lets a shoot-through portal pass. Every portal of the shown map is tried on
    // its own edges (the line map's pieces name the closed one); the arrow is launched two cells before the edge so it has left its destination, and must end on the portal.
    private static void MissedArrowStrikesClosedPortal(QuestWorld world, bool shootThrough)
    {
        var session = world.Session;
        var archer = Archers(world)[0];
        world.Frames(3);
        var targets = world.ObjectTargetsNow() ?? throw new AssertFailedException("the map has object targets");
        var lineMap = world.LineOfFireNow() ?? throw new AssertFailedException("the map has a line-of-fire map");
        var profile = session.Rules.Combat;
        var tried = 0;
        foreach (var row in world.Area.Snapshot.Objects.Where(r => r.Type == 1 && r.Scope == AreaScope.Core && r.WorldX is not null && r.WorldY is not null))
        {
            if (targets.Target(session, row.Key, r => world.Use.IsTrap(r) == true) is not { Refusal: null, Object: { } portal } target || session.QueryObject(portal).HitPoints <= 0) continue;
            var cell = new CellCoord(checked((int)row.WorldX!.Value), checked((int)row.WorldY!.Value));
            foreach (var t in new[] { cell, new(cell.X + 1, cell.Y), new(cell.X - 1, cell.Y), new(cell.X, cell.Y + 1), new(cell.X, cell.Y - 1) })
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) })
            {
                var next = new CellCoord(t.X + dx, t.Y + dy);
                var rotation = LineOfFireRules.Rotation(t, next);
                var pieces = lineMap.Edge(t, rotation).Where(p => p.Object.Key == row.Key && p.Kind == LineOfFirePieceKind.ClosedPortal && ((p.ObjectFlags & LineOfFireRules.ShootThrough) != 0) == shootThrough).ToArray();
                if (pieces.Length == 0 || !lineMap.Contains(t) || !lineMap.Contains(next)) continue;
                var viewer = LineOfFireRules.StepCost(t, rotation, false, lineMap, profile, portalsBlock: true).Blocker;
                if (viewer is null || viewer.Key != row.Key) continue;
                // The grate: the step cost without the flag does not stop at it; the door (not shoot-through) stops either way.
                var without = LineOfFireRules.StepCost(t, rotation, false, lineMap, profile).Blocker;
                Assert.AreEqual(!shootThrough, without is not null && without.Key == row.Key, $"the cover test alone {(shootThrough ? "lets" : "stops at")} the closed {(shootThrough ? "shoot-through " : "")}portal");
                var from = new CellCoord(t.X - 2 * dx, t.Y - 2 * dy);
                var to = new CellCoord(t.X - dx, t.Y - dy);
                if (!lineMap.Contains(from) || !lineMap.Contains(to)) continue;
                var shot = FlyMissedArrow(world, archer, from, to);
                tried++;
                var end = world.Flights.Ends.FirstOrDefault(e => e.Shot.Id == shot.Id);
                Console.WriteLine($"portal-shot portal={target.Entity} shootThrough={shootThrough} from={from.X},{from.Y} to={to.X},{to.Y} strike={end.Strike} struck={end.Struck ?? "none"}");
                if (end.Strike == ProjectileStrikeKind.Obstruction && end.Struck == target.Entity) return;
                if (tried >= 12) Assert.Fail($"{tried} flights over closed portals ended elsewhere");
            }
        }
        // No eligible portal on this map is the absence of the fixture; a flight that was launched and ended elsewhere is a failure.
        if (tried > 0) Assert.Fail($"{tried} flights over closed portals ended elsewhere");
        Assert.Inconclusive($"no closed {(shootThrough ? "shoot-through " : "")}portal on an edge with a launch line on this map");
    }

    // ARC-COMBAT-3848 (ledger BR1-BR10): the archer's weapon takes the fields of an installed boomerang (prototypes 6184-6191) and the AI host's own attack throws it: the projectile flies out, turns at its first end and
    // flies back to the archer; while it is away the archer throws no other; back, the thrower responds.
    [TestMethod, TestCategory("RealData")]
    public void An_NPCs_boomerang_turns_once_and_comes_back_to_the_thrower()
    {
        if (Open() is not { } world) return;
        var session = world.Session;
        var flights = world.Flights;
        var runtime = world.MapNumber;
        var prototypes = new AreaPrototypeItems(world.Stack);
        var boomerang = Enumerable.Range(6184, 8).Select(prototypes.Fields).FirstOrDefault(fields => fields?.Weapon is { } w && w.Flags.HasFlag(CombatWeaponFlags.Boomerangs) && w.Range >= 12);
        Assert.IsNotNull(boomerang, "an installed boomerang prototype");
        string? weapon = null;
        var (archer, _) = Engage(world, candidate =>
        {
            var held = world.Combat.Worn(session, runtime, candidate.Entity)!.First(item => item.Slot == EquipmentSlot.Weapon && item.Entity is not null);
            weapon = held.Entity!;
            world.Combat.LendItemFieldsForSmoke(weapon, held.Fields with { Weapon = boomerang!.Weapon, Item = boomerang.Item });
        }, () => world.ProjectileHostNow().Projectiles.Any(p => p.Returns && p.Shooter is not null), () => world.Combat.LendItemFieldsForSmoke(weapon!, null));
        try
        {
            var entity = archer.Entity;
            var flying = world.ProjectileHostNow().Projectiles.First(p => p.Returns && p.Shooter is not null);
            var shot = flying.Shot;
            Assert.IsTrue(session.QueryNpcBoomerangInFlight(entity) && session.QueryShotReturns(shot), "the boomerang flies and marks the thrower");
            Assert.IsTrue(world.Combat.Worn(session, runtime, entity)!.Any(item => item.Slot == EquipmentSlot.Weapon && item.Entity == weapon), "it stays in the hand");
            for (var f = 0; f < 600 && world.ProjectileHostNow().Projectiles.Any(p => p.Shot == shot); f++)
            {
                world.Frames(1);
                if (world.ProjectileHostNow().Projectiles.Any(p => p.Shot == shot))
                    Assert.IsTrue(session.QueryNpcBoomerangInFlight(entity) && world.ProjectileHostNow().Projectiles.Count(p => p.Shooter is not null) == 1, "the archer throws no other while it is away");
            }
            Assert.IsTrue(!world.ProjectileHostNow().Projectiles.Any(p => p.Shot == shot) && !session.QueryShotsInFlight().Contains(shot), "the boomerang's flight ended and the session holds no shot");
            Assert.AreEqual(1, flights.BoomerangTurns.Count(t => t.Shot == shot), "it turned once");
            var turn = flights.BoomerangTurns.First(t => t.Shot == shot);
            Assert.IsTrue(world.Ai.Tile(entity) is { } tile && turn.To == tile, $"it turned toward the thrower's tile ({turn.From.X},{turn.From.Y}->{turn.To.X},{turn.To.Y})");
            var response = flights.NpcBoomerangBacks.FirstOrDefault(b => b.Shot == shot.Id);
            Assert.AreEqual(entity, response.Thrower, "the thrower answered the return");
            Console.WriteLine($"npc-shot boomerang turned {turn.From.X},{turn.From.Y}->{turn.To.X},{turn.To.Y} response target={response.Target ?? "none"} reattack={response.Attacks} "
                + $"ends={string.Join(",", flights.Ends.Where(e => e.Shot.Id == shot.Id).Select(e => e.Strike))}");
        }
        finally { world.Combat.LendItemFieldsForSmoke(weapon!, null); }
    }

    // In the air still: the projectile is in the host or the session holds its shot.
    private static bool Flying(QuestWorld world, SessionShot shot) => world.ProjectileHostNow().Projectiles.Any(p => p.Shot == shot) || world.Session.QueryShotsInFlight().Contains(shot);

    /// <summary>The archers: free, living NPCs of the map whose worn weapon has a projectile art and reaches beyond one tile.</summary>
    private static List<Archer> Archers(QuestWorld world)
    {
        var session = world.Session;
        var runtime = world.MapNumber;
        var inventory = world.Inventory.Map(runtime) ?? throw new AssertFailedException("the map has an inventory");
        var holders = session.QueryMapInventory(new(runtime))!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free).ToArray();
        var archers = new List<Archer>();
        foreach (var holder in holders)
        {
            if (inventory.Row(holder.Entity) is not { Scope: AreaScope.Core } row) continue;
            var build = world.Combat.Build(session, runtime, holder.Entity);
            var worn = world.Combat.WornItems(session, runtime, holder.Entity);
            if (build.Combat is not { } combat || worn is null || !worn.TryGetValue(EquipmentSlot.Weapon, out var weapon) || weapon.MissileArt is null
                || session.QueryLife(combat.Target).View is not { } life || life.Status.IsDead) continue;
            try
            {
                var values = combat.AttackValues(life.Status, life.Record.State, session.Rules.Combat, worn.Keys);
                if (values.Range > 1 && values.Supported && world.Combat.Target(session, runtime, row.Key) is { } target) archers.Add(new(holder.Entity, row, target));
            }
            catch (ArgumentException) { }
        }
        Assert.IsTrue(archers.Count > 0, $"a free NPC with a bow or firearm with a projectile art among {holders.Length} free NPCs");
        return archers;
    }

    /// <summary>
    /// Puts the hero four to six cells from the first archer that then launches (<paramref name="launched"/>, an arrow by default) after it is told of the hero's attack, and returns it with the frames it took.
    /// <paramref name="arm"/> and <paramref name="disarm"/> prepare and undo one archer's weapon around its tries.
    /// </summary>
    private static (Archer Archer, int Frames) Engage(QuestWorld world, Action<Archer>? arm = null, Func<bool>? launched = null, Action? disarm = null)
    {
        var session = world.Session;
        launched ??= () => world.Flights.NpcShotLaunches.Count > 0;
        var archers = Archers(world);
        foreach (var archer in archers.Take(12))
        {
            var at = world.Ai.Tile(archer.Entity) ?? new CellCoord(checked((int)archer.Row.WorldX!.Value), checked((int)archer.Row.WorldY!.Value));
            arm?.Invoke(archer);
            foreach (var start in QuestScenarioNpcThrowRealDataTests.Starts(at).Take(40))
            {
                if (!world.Actions.Place(start)) continue;
                world.Frames(3);
                if (session.QueryAiTick(archer.Entity) is null) break;
                session.Heal(session.Version, archer.Target.Build.Combat!.Target, new LifeHeal { Full = true, Fatigue = 1000, Resurrect = true });
                world.Ai.HeroAttacked(archer.Entity);
                for (var frames = 0; frames < 600; frames++)
                {
                    world.Frames(1);
                    if (launched()) return (archer, frames);
                }
            }
            disarm?.Invoke();
        }
        throw new AssertFailedException($"no archer of {archers.Count} shot at the hero placed four to six cells away");
    }
}
