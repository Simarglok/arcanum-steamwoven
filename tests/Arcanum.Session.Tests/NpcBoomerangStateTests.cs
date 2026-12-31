using Arcanum.Data.Combat;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Combat;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.NpcShotFlightStateTests;
using static Arcanum.Session.Tests.SavedFlightStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-COMBAT-3848 (ledger BR1-BR10, NB rows): an NPC's boomerang (a wielded weapon of the throwing skill) flies, stays in the hand, turns back at its first end and marks the NPC until it ends;
// the mark and the turn are saved. Values are invented.
[TestClass]
public sealed class NpcBoomerangStateTests
{
    private static CombatFields BoomerangFields()
    {
        var bow = BowFields();
        return bow with { Weapon = bow.Weapon! with { Flags = CombatWeaponFlags.Boomerangs, Skill = CombatWeaponSkill.Throwing } };
    }

    private static SessionCritterCombat Thrower() => Combat(Archer, BoomerangFields());

    [TestMethod]
    public void An_npcs_boomerang_flies_marks_the_thrower_and_turns_back_at_its_strike()
    {
        using var owner = Owner();
        var thrower = Thrower();
        var (result, facts) = Next(owner, Shoot(thrower), hit: true);
        var shot = result.Shot!.Value;
        Assert.AreEqual(12, facts.Range, "the flight ends by the weapon's range, not the thrown range (BR7)");
        Assert.IsTrue(owner.QueryNpcBoomerangInFlight(Archer));
        Assert.IsTrue(owner.QueryShotReturns(shot));
        var before = owner.QueryHeroLife()!.Status.HitPoints;

        var strike = owner.LandNpcShot(owner.Version, shot, new(thrower) { AttackerWorn = Worn() });

        Assert.AreEqual(GameSessionFailure.None, strike.Failure);
        Assert.IsTrue(owner.QueryHeroLife()!.Status.HitPoints < before);
        Assert.IsFalse(owner.QueryShotReturns(shot), "it turned back");
        Assert.IsTrue(owner.QueryNpcBoomerangInFlight(Archer), "the mark stays while it flies back");
        CollectionAssert.Contains(owner.QueryShotsInFlight().ToArray(), shot);
        Assert.AreEqual(GameSessionFailure.InvalidAttack, owner.LandNpcShot(owner.Version, shot, new(thrower) { AttackerWorn = Worn() }).Failure, "a returning boomerang strikes nothing");
        Assert.IsFalse(owner.ReturnShot(shot));
        Assert.IsTrue(owner.EndShot(shot));
        Assert.IsFalse(owner.QueryNpcBoomerangInFlight(Archer));
    }

    // ARC-COMBAT-2979 (RA1): a throwing skill takes the ranged path at any range, so a range-one boomerang flies too and its critical miss hurts nobody.
    [TestMethod]
    public void A_range_one_boomerangs_critical_miss_flies_and_hurts_nobody()
    {
        using var owner = Owner();
        var fields = BoomerangFields();
        var thrower = Combat(Archer, fields with { Weapon = fields.Weapon! with { Range = 1 } });
        for (var attempt = 0; attempt < 2000; attempt++)
        {
            var result = owner.AttackByNpc(owner.Version, Shoot(thrower) with { Distance = 1 });
            Assert.AreEqual(GameSessionFailure.None, result.Failure);
            Assert.IsNotNull(result.Shot, "it flies");
            if (result.Resolution!.Outcome == AttackOutcome.CriticalMiss)
            {
                Assert.IsNull(result.Resolution.Damage);
                Assert.IsTrue(owner.QueryShotTurnedBack(result.Shot.Value));
                return;
            }
            Assert.IsTrue(owner.EndShot(result.Shot.Value));
        }
        Assert.Fail("no critical miss within the bounded run");
    }

    [TestMethod]
    public void A_missed_boomerang_turns_back_at_the_end_of_its_flight()
    {
        using var owner = Owner();
        var (result, _) = Next(owner, Shoot(Thrower()), hit: false);
        var shot = result.Shot!.Value;

        Assert.IsTrue(owner.ReturnShot(shot));

        Assert.IsFalse(owner.QueryShotReturns(shot));
        Assert.IsTrue(owner.QueryNpcBoomerangInFlight(Archer));
    }

    [TestMethod]
    public void A_boomerang_beyond_its_thrown_range_is_not_checked_as_the_weapons_range()
    {
        using var owner = Owner();
        var thrower = Thrower();
        var light = owner.AttackByNpc(owner.Version, Shoot(thrower) with { Distance = 12, BoomerangWeight = 0 });
        Assert.AreEqual(GameSessionFailure.None, light.Failure);
        if (light.Shot is { } first) owner.EndShot(first);
        var heavy = owner.AttackByNpc(owner.Version, Shoot(thrower) with { Distance = 12, BoomerangWeight = ThrowRules.MaxWeight });
        Assert.AreEqual(GameSessionFailure.None, heavy.Failure, "the reach is the weapon's range");
        Assert.AreNotEqual(light.Resolution!.Difficulty!.Range, heavy.Resolution!.Difficulty!.Range, "the check's range is the thrown range of the weight");
    }

    [TestMethod]
    public void A_boomerang_in_flight_is_saved_with_its_turn()
    {
        using var owner = Owner();
        var thrower = Thrower();
        var (result, facts) = Next(owner, Shoot(thrower), hit: true);
        var shot = result.Shot!.Value;
        Fly(owner, shot, AiSchedulerRules.Pc, Archer, critter: false);
        Assert.IsTrue(owner.ReturnShot(shot));
        var capture = owner.Capture();
        Assert.AreEqual((true, true), (capture.Flights.NpcArrows[0].Boomerang, capture.Flights.NpcArrows[0].Returning));
        using var restored = Restore(Decode(GameSessionSnapshotCodec.Encode(capture)));
        Assert.AreEqual(GameSessionFailure.None, restored.AttachMapInventory(Exterior, Seed()).Failure);
        Assert.AreEqual(facts, restored.QueryNpcShot(shot));
        Assert.IsTrue(restored.QueryNpcBoomerangInFlight(Archer));
        Assert.IsFalse(restored.QueryShotReturns(shot));
    }

    [TestMethod]
    public void A_schema_107_save_with_an_npc_arrow_is_upgraded()
    {
        using var owner = Owner();
        var archer = Combat(Archer, BowFields());
        var (result, _) = Next(owner, Shoot(archer), hit: true);
        Fly(owner, result.Shot!.Value, AiSchedulerRules.Pc, Archer, critter: false);
        var text = GameSessionSnapshotCodec.Encode(owner.Capture());
        const string marks = ",\"boomerang\":false,\"returning\":false";
        var at = text.IndexOf("\"npcArrows\"", StringComparison.Ordinal);
        var mark = text.IndexOf(marks, at, StringComparison.Ordinal);
        Assert.IsTrue(mark > 0);
        var old = text.Remove(mark, marks.Length).BeforeKeyRings().Replace("\"schemaVersion\":116", "\"schemaVersion\":107", StringComparison.Ordinal).Replace(",\"npcBodyArt\":[]", "", StringComparison.Ordinal).Replace(",\"npcWornLight\":[]", "", StringComparison.Ordinal).Replace(",\"itemStolen\":false", "", StringComparison.Ordinal).Replace(NoSpellCollege + NoHeroOffset, "", StringComparison.Ordinal);

        var capture = Decode(old);

        Assert.AreEqual((false, false), (capture.Flights.NpcArrows[0].Boomerang, capture.Flights.NpcArrows[0].Returning));
    }
}
