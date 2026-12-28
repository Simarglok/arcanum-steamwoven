using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Skills;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-COMBAT-6465 (0x4B3170, ledger R6465-2, R6465-4): the hero's throw launched at an object that is no critter hits it without the skill roll, whatever the light, cover and range; its shot strikes the object and the item
// lands on the object's tile. Objects, materials and hit points are invented.
[TestClass]
public sealed class ThrowAtObjectStateTests
{
    private const int Seeds = 60;

    private static GameSessionOwner Owner(ulong seed)
    {
        var owner = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf() with { Kit = [new(Kit[0].Kind) { Weight = new(15) }, new(Kit[1].Kind) { Weight = new(150) }, new(Kit[2].Kind)] } }).Owner!;
        Assert.IsTrue(owner.RestoreRandom(new(seed, 0)));
        return owner;
    }

    private static SessionObjectTarget Door(bool invulnerable = false) => new(Exterior, "sector:1:7", new SessionObjectBaseline
    {
        Kind = DamageableObjectKind.Portal, Points = 60, Material = ObjectMaterial.Cloth, Invulnerable = invulnerable,
        Openable = new SessionOpenableBaseline(Arcanum.Simulation.Locks.OpenableKind.Portal, 0, 0, 0),
    });

    private static CellCoord Here(GameSessionOwner owner, int dx) => new(owner.QueryActor().Cell.X + dx, owner.QueryActor().Cell.Y);

    // The armour of weight 150 thrown so far, in the dark and behind cover, that a roll at the location always fails (the thrown range).
    private static SessionHeroThrow Far(GameSessionOwner owner, SessionThrowObject? at) =>
        new("kit:2", new(Kit[1].Kind, false, []), Here(owner, 60)) { StruckObject = at, TargetLight = 0, LineOfFire = new(25, false) };

    [TestMethod]
    public void AThrowAtADoorHitsWithoutARollWhereOneAtItsTileMisses()
    {
        for (ulong seed = 1; seed <= Seeds; seed++)
        {
            using var tile = Owner(seed);
            var rolled = tile.ThrowHeroItem(tile.Version, Far(tile, null));
            Assert.IsFalse(rolled.Attack!.Resolution!.Outcome is AttackOutcome.Hit or AttackOutcome.CriticalHit, "a throw at the tile rolls and misses beyond the thrown range");
            Assert.IsTrue(rolled.AtLocation);

            using var owner = Owner(seed);
            var door = Door();
            var thrown = owner.ThrowHeroItem(owner.Version, Far(owner, new() { Target = door }));
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (thrown.Disposition, thrown.Failure));
            Assert.AreEqual((AttackOutcome.Hit, (SkillCheck?)null), (thrown.Attack!.Resolution!.Outcome, thrown.Attack.Resolution.AttackCheck), "no skill check ran");
            Assert.AreEqual(((CellCoord?)null, (CellCoord?)null, false), (thrown.Attack.Scatter, thrown.Destination, thrown.AtLocation));

            var struck = owner.LandShotOnObject(owner.Version, thrown.Shots.Single(), new SessionObjectAttack { Target = door });
            Assert.AreEqual((GameSessionFailure.None, thrown.Attack.Resolution.HitLocation), (struck.Failure, struck.Resolution!.HitLocation), "the carried hit, not a forced one");
            Assert.IsTrue(struck.Resolution.Damage!.Rolled.Normal is >= 2 and <= 3, "the damage of the item's weight (WB8)");
            Assert.AreEqual(struck.Object!.Damage, owner.QueryObject(door).Damage);
            Assert.AreEqual(GameSessionDisposition.Changed, owner.LandThrownItem(owner.Version, thrown.Shots[0], Here(owner, 60)).Disposition);
            Assert.AreEqual((Here(owner, 60), 0), (owner.QueryPlacedItems().Single().Cell, owner.QueryShotsInFlight().Count), "the item lies on the door's tile");
        }
    }

    [TestMethod]
    public void AThrowAtAWallHitsAndTheWallTakesNothing()
    {
        using var owner = Owner(3);
        var thrown = owner.ThrowHeroItem(owner.Version, Far(owner, new() { Wall = true }));
        Assert.AreEqual((AttackOutcome.Hit, (CellCoord?)null), (thrown.Attack!.Resolution!.Outcome, thrown.Destination));
        var struck = owner.LandShotOnObject(owner.Version, thrown.Shots.Single(), new SessionObjectAttack { Wall = true });
        Assert.AreEqual((GameSessionFailure.None, (ObjectHitOutcome?)null), (struck.Failure, struck.Object));
    }

    [TestMethod]
    public void AnObjectTheSessionLostOrOneNamedBesideACritterIsNoTarget()
    {
        using var owner = Owner(1);
        var thrown = owner.ThrowHeroItem(owner.Version, Far(owner, new()));
        Assert.IsTrue(thrown.AtLocation, "nothing named: a throw at the location");
        using var both = Owner(1);
        var rat = SessionCritterCombat.From("oid:rat", AttackStateTests.Npc(hpAdjustment: 5000)).Combat!;
        Assert.AreEqual(GameSessionFailure.InvalidAttack, both.ThrowHeroItem(both.Version, Far(both, new() { Wall = true }) with { Struck = rat, StruckCell = Here(both, 60) }).Failure);
    }

    [TestMethod]
    public void AnInvulnerableDoorTakesNothing()
    {
        using var owner = Owner(2);
        var door = Door(invulnerable: true);
        var thrown = owner.ThrowHeroItem(owner.Version, Far(owner, new() { Target = door }));
        Assert.AreEqual(AttackOutcome.Hit, thrown.Attack!.Resolution!.Outcome);
        Assert.IsNull(owner.LandShotOnObject(owner.Version, thrown.Shots.Single(), new SessionObjectAttack { Target = door }).Object);
        Assert.AreEqual(0, owner.QueryObject(door).Damage);
    }
}
