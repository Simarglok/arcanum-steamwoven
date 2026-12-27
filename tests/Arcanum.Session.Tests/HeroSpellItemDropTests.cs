using Arcanum.Data.Combat;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>
/// A worn item with item spells falls to a critical hit as any other (0x461AB0 → 0x466E00 → 0x467860, ledger IU9, PI2): its runs end and its unwear spells fire while it is worn, then wield off (25), the drop's spells and
/// remove item (28). The host only writes down what it is asked; items and values are invented.
/// </summary>
[TestClass]
public sealed class HeroSpellItemDropTests
{
    private const string Blade = "kit:1", Cap = "kit:2", Ogre = "oid:ogre";
    private static readonly ItemCondition Sturdy = new(30_000, 0, 0, false);
    private static readonly int[] Points = [SessionScriptPoint.WieldOff, SessionScriptPoint.RemoveItem];

    private static EquipmentItem Sword => new()
    {
        Kind = EquipmentItemKind.Weapon, HitPoints = 30_000, MaxHitPoints = 30_000,
        Weapon = new EquipmentWeapon { Skill = CombatSkill.Melee, Damage = DamageRanges.None with { Normal = new(1, 2) }, SpeedFactor = 15 },
    };

    private static EquipmentItem Helmet => new()
    {
        Kind = EquipmentItemKind.Armor, HitPoints = 30_000, MaxHitPoints = 30_000, Armor = new EquipmentArmor { Coverage = ArmorCoverage.Helmet, Sizes = ArmorSizes.Medium },
    };

    private static GameSessionOwner Wearing(string entity, EquipmentSlot slot, EquipmentItem item, int[] points, List<string> log, out BreakTakeOffTests.Host host)
    {
        var owner = CreateWith(HalfElf());
        host = new BreakTakeOffTests.Host(log);
        var worn = owner.Equip(owner.Version, entity, slot, new(Kit[entity == Blade ? 0 : 1].Kind, points, true, item), (_, _) => true, _ => SessionInsertVerdict.Accepted, host, host);
        Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"{worn.Failure}");
        log.Clear();
        return owner;
    }

    private static SessionCriticalStepOutcome Disarm(GameSessionOwner owner, bool noDrop = false)
    {
        var steps = owner.SpellWeaponDrop(SessionLifeTarget.Hero, new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Weapon] = new(Blade, Sturdy) { NoDrop = noDrop } }, null, null, out var failure);
        Assert.AreEqual(GameSessionFailure.None, failure);
        return steps.Single().Outcome;
    }

    private static string[] Steps(string item, params int[] points) =>
    [
        $"end runs {item}", $"unwear {item} {SessionEventKinds.PlayerEntity} True", .. points.Where(point => point == SessionScriptPoint.WieldOff).Select(point => $"point {point}"),
        $"drop spells {item} {SessionEventKinds.PlayerEntity}", .. points.Where(point => point == SessionScriptPoint.RemoveItem).Select(point => $"point {point}"),
    ];

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AWeaponWithSpellsFallsWithItsSpellStepsInTheOriginalsOrder(bool scripts)
    {
        var log = new List<string>();
        using var owner = Wearing(Blade, EquipmentSlot.Weapon, Sword, scripts ? Points : [], log, out var host);
        owner.HeroWearerScripts = () => host;
        owner.StandingItemTriggers = () => host;
        Assert.AreEqual(SessionCriticalStepOutcome.Dropped, Disarm(owner));
        CollectionAssert.AreEqual(Steps(Blade, scripts ? Points : []), log, string.Join(", ", log));
        Assert.AreEqual(0, owner.QueryEquipment().Worn.Count);
        Assert.AreEqual(Blade, owner.QueryPlacedItems().Single().Entity);
        Assert.AreEqual(Blade, owner.QueryItemDecays().Single().Entity);
    }

    [TestMethod]
    public void AHeadBlowOfAClubDropsTheHerosHelmetWithSpells()
    {
        var log = new List<string>();
        using var owner = Wearing(Cap, EquipmentSlot.Helmet, Helmet, [], log, out var host);
        owner.StandingItemTriggers = () => host;
        var club = new CombatFields(CombatFieldOrigin.AreaObject, new CombatObjectFields(5, 5000, 0, 0, 0, 0, 0, 10, 0, 0, 4, [0, 0, 0, 0, 0], 0),
            new CombatItemFields(0, 1, 1, 0, 0, 0, (int)EquipmentSlot.Weapon, [10000, 10000, 10000, 10000, 10000], 0, 0, 0, 0),
            new CombatWeaponFields(0, CombatWeaponSkill.Melee, 100, 0, [new(1, 2), new(0, 0), new(0, 0), new(0, 0), new(0, 0)], [0, 0, 0, 0, 0], 10, 0, 1, 0, 0, 0, 0, 0,
                (int)CriticalHitChart.Crushing, 100, 100, 0, 0, 0), null, null, null, null, null);
        var ogre = SessionCritterCombat.From(Ogre, AttackStateTests.Npc(hpAdjustment: 5000, critterFlags: 0), [club]).Combat!;
        for (var blow = 0; blow < 4000; blow++)
        {
            var result = owner.AttackByNpc(owner.Version, new SessionNpcAttack(ogre) { TargetWorn = new Dictionary<EquipmentSlot, SessionWearItem> { [EquipmentSlot.Helmet] = new(Cap, Sturdy) } });
            Assert.AreEqual((GameSessionFailure.None, GameSessionFailure.None), (result.Failure, result.StepFailure));
            if (result.Criticals.SingleOrDefault(step => step is { Kind: SessionCriticalStepKind.DropHelmet, Whose: DamageRecipient.Target }) is { } drop)
            {
                Assert.AreEqual((Cap, SessionCriticalStepOutcome.Dropped), (drop.Entity, drop.Outcome));
                CollectionAssert.AreEqual(Steps(Cap), log, string.Join(", ", log));
                Assert.AreEqual(Cap, owner.QueryPlacedItems().Single().Entity);
                return;
            }
            owner.ClearStun(owner.Version, SessionLifeTarget.Hero);
            owner.Heal(owner.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true });
        }
        Assert.Fail("no crushing head blow within the bounded run");
    }

    [TestMethod]
    public void WithoutASpellHostTheWeaponStaysAndARefusedDropFiresNothing()
    {
        var log = new List<string>();
        using var owner = Wearing(Blade, EquipmentSlot.Weapon, Sword, [], log, out var host);
        Assert.AreEqual(SessionCriticalStepOutcome.ItemSpellsUnsupported, Disarm(owner));
        owner.StandingItemTriggers = () => host;
        Assert.AreEqual(SessionCriticalStepOutcome.Refused, Disarm(owner, noDrop: true));
        Assert.AreEqual(0, log.Count, string.Join(", ", log));
        Assert.AreEqual(Blade, owner.QueryEquipment().Worn.Single().Entity);
    }

    [TestMethod]
    public void AnUnwearSpellThatTakesTheWeaponOffLeavesNothingToDrop()
    {
        var log = new List<string>();
        using var owner = Wearing(Blade, EquipmentSlot.Weapon, Sword, [], log, out var host);
        // The executors of the drop run once the host is asked; this one puts the weapon away at that moment.
        owner.StandingItemTriggers = () => new PutsAway(owner, host);
        Assert.AreEqual(SessionCriticalStepOutcome.NoItem, Disarm(owner));
        Assert.AreEqual(0, owner.QueryPlacedItems().Count);
        Assert.IsTrue(owner.QueryHeroKit().Any(item => item.Entity == Blade), "still the hero's");
    }

    private sealed class PutsAway(GameSessionOwner owner, ISessionItemTriggers inner) : ISessionItemTriggers
    {
        public bool Supports(string item) => true;
        public SessionItemTriggerResult Fire(uint eventMask, string item, string holder, string? other = null, Arcanum.Simulation.Magic.SpellLocation tile = default, string? runOther = null) => inner.Fire(eventMask, item, holder, other, tile, runOther);
        public SessionItemTriggerResult Remove(string item, string holder) => inner.Remove(item, holder);
        public SessionItemTriggerResult Withdraw(uint eventMask, string item, string holder)
        {
            Assert.AreEqual(GameSessionDisposition.Changed, owner.Unequip(owner.Version, EquipmentSlot.Weapon, _ => SessionInsertVerdict.Accepted, null, inner).Disposition);
            return SessionItemTriggerResult.None;
        }
    }
}
