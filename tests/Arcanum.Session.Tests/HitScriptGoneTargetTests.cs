using Arcanum.Simulation;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.ProjectileStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>The damage step reads what the hit's own scripts left of the target (0x4B2F60, 0x4B4390; ledger R6517-2, R6517-3): a dead, destroyed or broken one takes nothing; only Original still asks its taking-damage script.</summary>
[TestClass]
public sealed class HitScriptGoneTargetTests
{
    [TestMethod]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void AHeroShotTakesNothingFromACritterItsScriptKilledOrDestroyed(RuleMode mode, bool destroyed)
    {
        using var owner = Owner(experience: true);
        owner.SelectRules(mode);
        var rat = Rat();
        var shot = ShootUntil(owner, rat, hit: true);
        var asked = 0;
        SessionLifeView? left = null;
        var landed = owner.LandShot(owner.Version, shot.Shot!.Value, new(rat)
        {
            HitScripts = _ => { Gone(owner, rat, destroyed); left = owner.QueryLife(rat.Target).View; },
            TakingDamage = _ => { asked++; return true; },
        });
        Check(landed, mode, destroyed, asked);
        Assert.AreEqual(left, owner.QueryLife(rat.Target).View);
    }

    [TestMethod]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void AnNpcsShotTakesNothingFromACritterItsScriptKilledOrDestroyed(RuleMode mode, bool destroyed)
    {
        using var owner = NpcShotFlightStateTests.Owner();
        owner.SelectRules(mode);
        var archer = NpcShotFlightStateTests.Combat(NpcShotFlightStateTests.Archer, NpcShotFlightStateTests.BowFields());
        var victim = NpcShotFlightStateTests.Combat(NpcShotFlightStateTests.Other);
        var (shot, _) = NpcShotFlightStateTests.Next(owner, NpcShotFlightStateTests.Shoot(archer, target: victim), hit: true);
        var asked = 0;
        SessionLifeView? left = null;
        var landed = owner.LandNpcShot(owner.Version, shot.Shot!.Value, NpcShotFlightStateTests.Shoot(archer, target: victim) with
        {
            Distance = 1, HitScripts = _ => { Gone(owner, victim, destroyed); left = owner.QueryLife(victim.Target).View; }, TakingDamage = _ => { asked++; return true; },
        });
        Check(landed, mode, destroyed, asked);
        Assert.AreEqual(left, owner.QueryLife(victim.Target).View);
    }

    [TestMethod]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void AnObjectItsHitScriptBrokeIsNotBrokenAgain(RuleMode mode)
    {
        using var owner = Owner();
        owner.SelectRules(mode);
        var trap = new SessionObjectTarget(Exterior, "trap", new() { Kind = DamageableObjectKind.Trap, Points = 1 });
        var shot = owner.AttackObject(owner.Version, new() { Target = trap, Distance = 3, Flight = true });
        var asked = 0;
        var landed = owner.LandShotOnObject(owner.Version, shot.Shot!.Value, new()
        {
            Target = trap, TakingDamage = () => { asked++; return true; },
            HitScripts = _ => Assert.AreEqual(GameSessionDisposition.Changed, owner.ApplyChanges(owner.Version, null, [new(Exterior, MapChangeKey.ForEntity("trap", GameSessionOwner.ObjectConditionProperty), (long)SessionObjectCondition.Destroyed)]).Disposition),
        });
        Assert.AreEqual((GameSessionFailure.None, true, null, mode == RuleMode.Original ? 1 : 0), (landed.Failure, landed.Vetoed, landed.Object, asked));
    }

    private static void Gone(GameSessionOwner owner, SessionCritterCombat critter, bool destroyed)
    {
        var done = destroyed ? owner.ApplyChanges(owner.Version, null, [new(owner.QueryActor().Map, MapChangeKey.ForEntity(critter.Entity, GameSessionOwner.ObjectDestroyedProperty), 1)]).Disposition
            : owner.ApplyDamage(owner.Version, critter.Target, new LifeDamage { HitPoints = 100_000 }).Disposition;
        Assert.AreEqual(GameSessionDisposition.Changed, done);
    }

    private static void Check(SessionAttackResult landed, RuleMode mode, bool destroyed, int asked)
    {
        Assert.AreEqual((GameSessionFailure.None, !destroyed, destroyed, mode == RuleMode.Original ? 1 : 0), (landed.Failure, landed.Corpse, landed.Vetoed, asked));
        Assert.AreEqual((null, null, null, null), (landed.Life, landed.Wear, landed.HitAward, landed.KillAward));
    }
}
