using Arcanum.Data.Combat;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.AttackStateTests;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.NpcShotFlightStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

// ARC-SCRIPT-4204 (ledger WM1–WM6; 0x4B3770, 0x4B2F60): a swing or an instant shot that misses with a weapon item tells the host (SessionHitScriptEvent.Miss) for the weapon's miss script; a critical miss is the self-hit, not a miss,
// and a flying shot's miss waits for its range end.
[TestClass]
public sealed class WeaponMissScriptStateTests
{
    [TestMethod]
    public void AHerosMissedSwingNamesItsWeaponAndItsCriticalMissIsTheSelfHitInstead()
    {
        using var hero = GameSessionOwner.Create(Descriptor() with { Hero = HalfElf(), Experience = ExperienceStateTests.Rules() }).Owner!;
        var blade = new EquipmentItem
        {
            Kind = EquipmentItemKind.Weapon, HitPoints = 20, MaxHitPoints = 20,
            Weapon = new EquipmentWeapon { Skill = CombatSkill.Melee, Damage = DamageRanges.None with { Normal = new(4, 9) }, SpeedFactor = 15, DamagesArmor = true, CriticalHitChart = CriticalHitChart.Cutting, CriticalMissChart = CriticalMissChart.Bladed },
        };
        Assert.AreEqual(GameSessionFailure.None, hero.Equip(hero.Version, "kit:1", EquipmentSlot.Weapon, new(Kit[0].Kind, [], false, blade), (_, _) => true, _ => SessionInsertVerdict.Accepted).Failure);
        var worn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new("kit:1", new(1000, 0, 0, false)) };
        var victim = SessionCritterCombat.From("oid:victim", Npc(hpAdjustment: 5000)).Combat!;
        int misses = 0, selfHits = 0;
        for (var attempt = 0; attempt < 6000 && (misses < 20 || selfHits < 1); attempt++)
        {
            var heard = new List<SessionHitScriptEvent>();
            var result = hero.AttackCritter(hero.Version, new SessionAttack(victim) { HeroWorn = worn, HitScripts = heard.Add });
            if (result.Resolution?.Refusal != AttackRefusal.None) continue;
            if (result.Resolution!.Outcome == AttackOutcome.Miss)
            {
                misses++;
                CollectionAssert.AreEqual(new[] { new SessionHitScriptEvent("kit:1", false, false, Miss: true) }, heard, $"{result.Resolution.MissCause}");
            }
            else
            {
                if (result.Resolution.Outcome == AttackOutcome.CriticalMiss) selfHits++;
                Assert.IsFalse(heard.Any(hit => hit.Miss), $"{result.Resolution.Outcome} is not a miss");
            }
        }
        Assert.IsTrue(misses >= 20 && selfHits >= 1, $"misses {misses}, self-hits {selfHits}");
    }

    [TestMethod]
    public void AnNpcsInstantShotThatMissesNamesItsWeaponAndAFlyingOneTellsNothingAtTheShot()
    {
        using var owner = Owner();
        var archer = Combat(Archer, BowFields());
        // A shot of a bow with no projectile art, and one whose host cannot fly it, are resolved at once; a bow with an art flies.
        foreach (var (art, flight, instant) in new[] { (false, true, true), (true, false, true), (true, true, false) })
        {
            var misses = 0;
            for (var attempt = 0; attempt < 600 && misses < 3; attempt++)
            {
                var heard = new List<SessionHitScriptEvent>();
                var result = owner.AttackByNpc(owner.Version, Shoot(archer, art, flight, Combat(Other)) with { HitScripts = heard.Add });
                foreach (var shot in result.Shots) Assert.IsTrue(owner.EndShot(shot));
                if (result.Resolution is not { Refusal: AttackRefusal.None, Outcome: AttackOutcome.Miss }) continue;
                misses++;
                if (instant) CollectionAssert.AreEqual(new[] { new SessionHitScriptEvent(Bow, false, false, Miss: true) }, heard, $"art {art}, flight {flight}");
                else Assert.AreEqual(0, heard.Count, "a flying shot's miss runs at its range end");
            }
            Assert.IsTrue(misses >= 3, $"art {art}, flight {flight}: misses {misses}");
        }
    }

    [TestMethod]
    public void AnNpcsMissedSwingNamesItsWeapon()
    {
        using var owner = Owner();
        var bow = BowFields();
        var striker = Combat(Archer, bow with { Weapon = bow.Weapon! with { Skill = CombatWeaponSkill.Melee, Range = 1, MissileArt = CombatWeaponFields.NoMissileArt } });
        var misses = 0;
        for (var attempt = 0; attempt < 600 && misses < 3; attempt++)
        {
            var heard = new List<SessionHitScriptEvent>();
            var result = owner.AttackByNpc(owner.Version, new SessionNpcAttack(striker) { Target = Combat(Other), AttackerWorn = Worn(art: false), HitScripts = heard.Add });
            if (result.Resolution is not { Refusal: AttackRefusal.None, Outcome: AttackOutcome.Miss }) continue;
            misses++;
            CollectionAssert.AreEqual(new[] { new SessionHitScriptEvent(Bow, false, false, Miss: true) }, heard);
        }
        Assert.IsTrue(misses >= 3, $"misses {misses}");
    }
}
