using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.World.Tests.AreaAiHostRebindTests;
using static Arcanum.World.Tests.CreatedCritterFlight5631Tests;

using FlightWorld = Arcanum.World.Tests.CreatedCritterFlight5631Tests.World;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-COMBAT-5823 (ledger PF1, PF2; 0x4B39B0, 0x4B24F0): the shot and the throw of a companion the hero carried from another map, and those at it, fly as they do on its home map, and the flight goes on after a load. Every case
/// runs at home and away. Synthetic rows on invented cells.
/// </summary>
[TestClass]
public sealed class CarriedCompanionFlight5823Tests
{
    private const int Shown = 1, Other = 2, Third = 3, WeaponPrototype = 1000, MissileArt = 0x40000000;
    private static readonly CellCoord To = new(10, 26);

    private static AreaObjectKey KeyOf(char id, int map) => new(new(id, 64), map, AreaSourceKind.Mobile, 1, id, 500 + id, new(id, 64), 100);
    private static string Id(char id) => "oid:" + new string(id, 64);
    private static readonly string Shooter = Id('a'), Thrower = Id('b'), Companion = Id('c');

    // A bow whose own row names its projectile art and its prototype.
    private static AreaObjectRecord WeaponRow(char id, int map) => new(KeyOf(id, map), 0, 5, WeaponPrototype, "p", "p", "r", "s", AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [],
        [
            .. Enumerable.Range(0, 86).Where(slot => slot is not (30 or 31 or 63 or 64 or 65 or 74)).Select(slot => Field(slot, slot switch { 0 => 0x60000000, 26 => 100, 43 => (int)EquipmentSlot.Weapon, >= 49 and <= 53 => 10000, _ => 0 })),
            Array(30, 0, 0, 0, 0, 0), Empty(31), Array(63, 1, 0, 0, 0, 0), Array(64, 2, 0, 0, 0, 0), Array(65, 0, 0, 0, 0, 0), Field(74, MissileArt),
        ], true, true, true);

    // The rows of one map: its critters, each with the weapon it wields.
    private static AreaInventoryMap MapOf(int number, params (char Critter, char Weapon, CellCoord Cell)[] critters) => new(number,
        new([.. critters.Select(c => new SessionSeedHolder(Id(c.Critter), SessionHolderKind.Npc, false, false, [], [Id(c.Weapon)]))],
            [.. critters.Select(c => new SessionSeedItem(Id(c.Weapon), new SessionItemFacts(Dagger, 1, 0, (int)EquipmentSlot.Weapon, null, []), null))]),
        critters.SelectMany(c => new[] { (Id(c.Critter), NpcWith(KeyOf(c.Critter, number), c.Cell, (1, 1))), (Id(c.Weapon), WeaponRow(c.Weapon, number)) }).ToDictionary(p => p.Item1, p => p.Item2));

    private static AreaInventoryMap OtherMap(int number = Other) => MapOf(number, ('c', 'f', new(40, 40)));

    private sealed class Records : IMapRecordSource
    {
        public MapRecordsLoad Load(int runtimeMap, CancellationToken token) => runtimeMap == Other ? new(OtherMap(), string.Empty) : new(null, "only the companion's home map is read");
        // The other window of the shown map's own number.
        public MapRecordsLoad LoadAround(int runtimeMap, string entity, CancellationToken token) => runtimeMap == Shown && entity == Companion ? new(OtherMap(Shown), string.Empty) : new(null, "not read");
    }

    // The shown map with a shooter and a thrower of its own, and the companion on `stood`: of this map, or carried here from the other one (`window`: from another window of the shown map's number).
    private static FlightWorld Open(bool away, CellCoord stood, bool window = false)
    {
        var contents = away ? MapOf(Shown, ('a', 'd', From), ('b', 'e', From)) : MapOf(Shown, ('a', 'd', From), ('b', 'e', From), ('c', 'f', new(40, 40)));
        var home = away && !window ? Other : Shown;
        var session = ConversationSessionFixture.CreateWithHero(Shown, kit: [new SessionHeroKitItem(HeroBow)]);
        Changed(session.ForceJoinParty(session.Version, Companion).Disposition);
        MapChangeEdit[] placed = [.. AreaCompanionPlacement.Edits(Companion, new(home), new(40, 40), new(Shown), stood, NeighborDirection.XPlus)];
        Changed(session.ApplyChanges(session.Version, null, home == Other ? [.. placed, new(new(Other), AreaCompanionPlacement.MapKey(Companion), Shown)] : placed).Disposition);
        AreaInventoryHost Hosts(GameSessionOwner owner)
        {
            var inventory = new AreaInventoryHost([contents], records: new Records());
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(owner));
            inventory.AttachCompanionHome(owner, Companion, home);
            return inventory;
        }
        var world = new FlightWorld(Fixture.Over(session, contents, contents.Row(Shooter), contents.Row(Thrower), Hosts)) { Party = [Companion] };
        (world.Cells[Shooter], world.Cells[Thrower], world.Cells[Companion]) = (From, From, stood);
        return world;
    }

    private static void Changed(GameSessionDisposition disposition) => Assert.AreEqual(GameSessionDisposition.Changed, disposition);

    // An arrow or a thrown weapon decided a hit, not launched yet: the companion's at the hero, or an NPC's of the shown map at the companion.
    private static (FlightWorld World, string Attacker, string Target, SessionShot Shot) Decided(bool away, bool byCompanion, bool thrown, bool window = false)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            var world = Open(away, byCompanion ? From : To, window);
            var (attacker, target) = byCompanion ? (Companion, AiSchedulerRules.Pc) : (thrown ? Thrower : Shooter, Companion);
            // The throw has one weapon, so each attempt spends one more shot of the session's die before it.
            for (var spent = 0; spent < (thrown ? attempt : 0); spent++) world.Session.EndShot(Shoot(world, Shooter, Id('d'), AiSchedulerRules.Pc));
            var shot = thrown ? Throw(world, attacker, target) : Shoot(world, attacker, Id(byCompanion ? 'f' : 'd'), target);
            for (var tries = 0; !thrown && tries < 300 && world.Session.QueryNpcShot(shot) is { Hit: false }; tries++)
            {
                world.Session.EndShot(shot);
                shot = Shoot(world, attacker, Id(byCompanion ? 'f' : 'd'), target);
            }
            if (world.Session.QueryNpcShot(shot) is { Hit: true }) return (world, attacker, target, shot);
            world.Dispose();
        }
        throw new AssertFailedException("no hit within the bounded run");
    }

    private static SessionShot Throw(FlightWorld world, string attacker, string target)
    {
        var item = Id(attacker == Companion ? 'f' : 'e');
        var hero = target == AiSchedulerRules.Pc;
        var result = world.Session.ThrowByNpc(world.Session.Version, new SessionNpcThrow(Armed(RowOf(world, attacker), attacker, true), item, 1, From, To)
        {
            Struck = hero ? null : Armed(RowOf(world, target), target, false), StruckHero = hero, StruckCell = To, Flight = true, LineOfFire = new(0, false),
            ThrowerWorn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(item, new(1000, 0, 0, false)) { MissileArt = Art } },
        });
        Assert.AreEqual(GameSessionFailure.None, result.Failure);
        return result.Shots.Single();
    }

    // What one flight was from its launch to its strike, in play and after a load, with no word on the map its companion comes from.
    private static List<string> Flown(bool away, bool byCompanion, bool thrown)
    {
        var (world, attacker, target, shot) = Decided(away, byCompanion, thrown);
        using var _ = world;
        Assert.IsTrue(CreatedCritterFlight5631Tests.Launch(world, attacker, target, shot, thrown), "launched");
        Assert.AreEqual(away, !world.MapRows.TryGetRow(Companion, out var _), "the shown map lists it at home only");
        static string? Who(AreaObjectRecord? row) => row is null ? null : AreaConversationState.EntityId(row) is var id && row.Key == AreaProjectileFlights.HeroRow.Key ? "hero" : id;
        static string Told(AreaProjectile p) => $"{Who(p.Shooter)} threw {Who(p.Thrower)} at {Who(p.Target)} seen {p.TargetSeen} art {p.Art:X8} pace {p.StepsPerTick} launch {p.Launched}";
        List<string> said = [Told(world.Host.Projectiles.Single()), "arts " + string.Join(" ", world.Live.ItemArts.Select(row => row.Key.ObjectIdSha256[0])), "paces " + string.Join(" ", world.Live.Paces)];
        using var loaded = world.Reload();
        Assert.AreEqual(1, loaded.Host.Projectiles.Count, "adopted after the load");
        said.Add(Told(loaded.Host.Projectiles.Single()));
        foreach (var run in new[] { world, loaded })
        {
            run.Fly();
            var end = run.Flights.Ends.Single();
            Assert.AreEqual((shot, ProjectileStrikeKind.Target), (end.Shot, end.Strike), ReferenceEquals(run, world) ? "in play" : "after the load");
        }
        return said;
    }

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(true, true)]
    [DataRow(false, false)]
    [DataRow(false, true)]
    public void It_flies_away_from_home_as_at_home_and_so_it_does_after_a_load(bool byCompanion, bool thrown)
    {
        var home = Flown(false, byCompanion, thrown);
        CollectionAssert.AreEqual(home, Flown(true, byCompanion, thrown));
        StringAssert.Contains(home[0], $"at {(byCompanion ? "hero" : Companion)}");
        if (!thrown) StringAssert.Contains(home[0], "art 4", "the projectile art of the bow it wields");
        Assert.AreEqual(thrown ? "arts " + (byCompanion ? 'f' : 'e') : "arts ", home[1], "a thrown item's art is asked of its own row");
        Assert.AreEqual("paces " + WeaponPrototype, home[2], "the pace of the weapon itself");
    }

    // The hero's own arrow (0x4B39B0 is the hero's path too): the save keeps the companion it was shot at by its entity.
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void The_heros_arrow_at_it_flies_on_after_a_load(bool away)
    {
        using var world = Open(away, From);
        var (aimed, shot) = HeroShot(world, Companion);
        world.Flights.FlyHeroShot(shot, From, Art, false, 10, true, aimed.Row, new HeroShotCritter(aimed, null), null, false);
        Assert.AreEqual(Companion, world.Host.Projectiles.Single().Launched!.Target);
        using var loaded = world.Reload();
        var restored = loaded.Host.Projectiles.SingleOrDefault();
        Assert.IsNotNull(restored, "adopted after the load");
        Assert.AreEqual((aimed.Row.Key, Companion), (restored.Target.Key, ((HeroShotCritter)restored.Critter!).Target.Entity));
        loaded.Fly();
        Assert.AreEqual(ProjectileStrikeKind.Target, loaded.Flights.Ends.Single().Strike);
    }

    // The second arrow of a volley: the first one killed the companion, so the group holds it no longer and its row has the cell of its home map.
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void An_arrow_at_it_strikes_the_body_where_it_fell(bool window, bool afterLoad)
    {
        var (world, attacker, target, shot) = Decided(true, false, false, window);
        using var _ = world;
        Assert.IsTrue(CreatedCritterFlight5631Tests.Launch(world, attacker, target, shot, false));
        Changed(world.Session.Kill(world.Session.Version, world.Fixture.Combat.Critter(Companion)!.Target).Disposition);
        world.Party.Clear();
        // The host program finds no companion any more and answers the row's own cell.
        world.Cells[Companion] = new(40, 40);
        using var loaded = afterLoad ? world.Reload() : null;
        var run = loaded ?? world;
        run.Fly();
        Assert.AreEqual(ProjectileStrikeKind.Target, run.Flights.Ends.Single().Strike);
        Assert.IsNotNull(run.Flights.CritterRow(run.Session, Companion), "its body is still an object of the shown map");
    }

    [TestMethod]
    public void One_that_left_for_a_third_map_is_no_target_and_no_shooter()
    {
        var (world, attacker, target, shot) = Decided(true, true, false);
        using var _ = world;
        var row = RowOf(world, Companion);
        Assert.AreEqual(AreaProjectileFlights.CritterPresence.Here, AreaProjectileFlights.PresenceOf(world.Session, Shown, false, row));
        Assert.IsTrue(CreatedCritterFlight5631Tests.Launch(world, attacker, target, shot, false));
        Changed(world.Session.ApplyChanges(world.Session.Version, null, [new(new(Other), AreaCompanionPlacement.MapKey(Companion), Third)]).Disposition);
        Assert.AreEqual(AreaProjectileFlights.CritterPresence.Away, AreaProjectileFlights.PresenceOf(world.Session, Shown, false, row));
        Assert.IsNull(world.Flights.CritterRow(world.Session, Companion));
        using var loaded = world.Reload();
        Assert.AreEqual((0, 0), (loaded.Host.Count, loaded.Session.QueryProjectiles().Count), "a flight whose shooter is not here is given up");
    }
}
