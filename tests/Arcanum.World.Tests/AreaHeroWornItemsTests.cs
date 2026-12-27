using System.Reflection;
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Ledger CW2 to CW7 for the hero's own gear (invented values, no original data): an item it started with, took from the map or was given made one wears, breaks and is dropped alike, in its own attack and in one on it.</summary>
[TestClass]
public sealed class AreaHeroWornItemsTests
{
    public enum Origin { Kit, Taken, Made }

    private const int HeroItem = 1, NpcWeapon = 2, Prototype = 2001, Metal = 5, Flesh = 4, Sturdy = 30_000;
    private static readonly CellCoord Beside = new(10, 20);

    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private static string Entity(int index) => "oid:" + Key(index).ObjectIdSha256;
    private static AreaFieldValue Field(int slot, long value) => new(slot, AreaPresence.Value, AreaValueOrigin.Instance, value, [], null);
    private static AreaFieldValue Array(int slot, params long[] values) =>
        new(slot, AreaPresence.Array, AreaValueOrigin.Instance, null, [.. values.Select((value, key) => new AreaSparseElement(key, [value]))], null);
    private static AreaFieldValue Empty(int slot) => new(slot, AreaPresence.Empty, AreaValueOrigin.Instance, null, [], null);

    private static AreaObjectRecord Row(int index, int type, int prototype, CellCoord? at, params AreaFieldValue[] fields) => new(Key(index), 0, type, prototype, "p", "p", "r", "s",
        AreaScope.Core, null, at?.X, at?.Y, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);

    private static AreaFieldValue[] ItemBlock(int hitPoints, int location) =>
    [
        Field(0, 0x60000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, hitPoints), Field(27, 0), Field(28, 0), Field(29, Flesh), Array(30, 50), Empty(31),
        Field(36, 0x1), Field(38, 1), Field(39, 0), Field(40, 1), Field(41, 0), Field(42, 0x60000000), Field(43, location), Field(44, 0x60000000), Field(45, 0),
        Field(46, 0), Field(49, 10000), Field(50, 10000), Field(51, 10000), Field(52, 10000), Field(53, 10000), Field(54, 0), Field(55, 0),
    ];

    // The hero's item: its stored condition is what counts here, its wear values are given at the equip.
    private static AreaObjectRecord Held(int hitPoints) => Row(HeroItem, 14, Prototype, Beside, [.. ItemBlock(hitPoints, 0), Field(59, 0x1), Field(60, 0), Field(61, 0)]);

    // The NPC's weapon, which damages armour at every hit (weapon flag 0x100).
    private static AreaObjectRecord ArmourBreaker() => WeaponRow(6100, null, CombatWeaponFlags.DamageArmor, CombatWeaponFields.NoMissileArt);

    /// <summary>A weapon object of <paramref name="prototype"/> with its flags and projectile art (field 127), lying at <paramref name="at"/> or held.</summary>
    internal static AreaObjectRecord WeaponRow(int prototype, CellCoord? at, CombatWeaponFlags flags, int missileArt) => Row(NpcWeapon, 5, prototype, at,
        [.. ItemBlock(Sturdy, 1004), Field(59, (long)flags), Field(61, 100), Field(62, 0), Array(63, 1, 0, 0, 0, 0), Array(64, 2, 0, 0, 0, 0), Array(65, 0, 0, 0, 0, 0),
            Field(66, 10), Field(67, 0), Field(68, 1), Field(69, 0), Field(70, 0), Field(71, 0), Field(72, 0), Field(73, 0), Field(74, missileArt),
            Field(76, 0), Field(77, 0), Field(78, 0), Field(79, 0), Field(80, 0), Field(81, 0)]);

    private static AreaObjectRecord Npc() => Row(0, 16, 28359, Beside,
        Field(0, 0x20000000), Field(18, 0), Field(19, 0), Field(21, 1), Field(22, 2), Field(25, 0), Field(26, 20), Field(27, 5000), Field(28, 0), Field(29, Metal), Array(30), Empty(31),
        Field(36, 0), Field(37, 0), Array(38, 20, 20, 20, 20, 20, 20, 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 20, 1, 0),
        Array(39, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8, 8), Array(40), Array(41), Field(42, 10), Field(43, 0), Field(44, 0), Field(45, 0), Empty(46), Empty(47),
        Field(57, 0), Field(63, 0), Field(69, 0), Field(71, 0), Field(74, 10), Field(75, 10), Field(81, 0), Field(82, 0), Field(84, 0), Field(85, 0), Field(89, 0), Array(92));

    /// <summary>The viewer's side of an attack request: the combat host and the kit's values are the fixture's, everything else answers nothing.</summary>
    public class Live : DispatchProxy
    {
        internal AreaCombatHost? Combat;
        internal IReadOnlyList<SessionWearItem?>? Kit;

        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "get_Combat" => Combat,
            "get_KitDurability" => Kit,
            nameof(IHeroAttackLive.TakingDamageGoesOn) => true,
            nameof(IHeroAttackLive.CellLight) => AttackRules.MaxLightLevel,
            nameof(IProjectileLive.NpcCell) => Beside,
            _ => method.ReturnType is { IsValueType: true } type && type != typeof(void) ? Activator.CreateInstance(type) : null,
        };
    }

    private sealed record Fight(GameSessionOwner Session, AreaCombatHost Combat, IHeroStrikeLive Live, AreaCombatTarget Npc, string Item, SessionWearItem?[] Kit) : IDisposable
    {
        public SessionAttackResult Strike() => Session.AttackCritter(Session.Version, AreaHeroAttackRequests.Critter(Live, Session, Npc, null, 1, null));

        public SessionAttackResult Suffer() => Session.AttackByNpc(Session.Version, new SessionNpcAttack(Npc.Build.Combat!)
            { Distance = 1, AttackerWorn = Combat.WornItems(Session, Npc.Entity), TargetWorn = Combat.HeroWornNow(Session, Kit) });

        public void Heal()
        {
            foreach (var life in new[] { SessionLifeTarget.Hero, Npc.Build.Combat!.Target })
            {
                Session.ClearStun(Session.Version, life);
                Session.Heal(Session.Version, life, new LifeHeal { Full = true });
            }
        }

        public void Dispose() => Session.Dispose();
    }

    private static readonly EquipmentWeapon Blade = new()
    {
        Skill = CombatSkill.Melee, Damage = DamageRanges.None with { Normal = new(1, 2) }, SpeedFactor = 15, MagicToHit = 100,
        CriticalHitChart = CriticalHitChart.Cutting, CriticalMissChart = CriticalMissChart.Bladed,
    };

    private static Fight Open(Origin origin, EquipmentSlot slot, int hitPoints, EquipmentWeapon? weapon = null, int complexity = 0)
    {
        var type = slot == EquipmentSlot.Weapon ? SessionItemType.Weapon : SessionItemType.Armor;
        var kind = new SessionItemKind(type, Prototype, 6000, 6001);
        var held = Held(hitPoints);
        var map = new AreaInventoryMap(1,
            new([new(Entity(0), SessionHolderKind.Npc, false, false, [], [Entity(NpcWeapon)])],
                [new SessionSeedItem(Entity(HeroItem), new(kind, 1, 0, 0, null, []), Beside), new SessionSeedItem(Entity(NpcWeapon), new(new(SessionItemType.Weapon, 6100, 6002, 6003), 1, 0, 1004, null, []), null)]),
            new[] { Npc(), held, ArmourBreaker() }.ToDictionary(row => Entity(row.Key.SourceIndex)));
        var inventory = new AreaInventoryHost([map], prototypeFields: number => number == Prototype ? CombatFieldReader.Read(held).Fields : null);
        var session = ConversationSessionFixture.CreateWithHero(1, kit: origin == Origin.Kit ? [new SessionHeroKitItem(kind)] : null);
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var item = origin switch
        {
            Origin.Kit => "kit:1",
            Origin.Made => session.CreateItemForHero(session.Version, kind, _ => SessionInsertVerdict.Accepted).Item!,
            _ => Entity(HeroItem),
        };
        if (origin == Origin.Taken) Assert.AreEqual(GameSessionDisposition.Changed, session.PickUpItem(session.Version, item, _ => SessionInsertVerdict.Accepted).Disposition);
        var wearable = new EquipmentItem
        {
            Kind = weapon is null ? EquipmentItemKind.Armor : EquipmentItemKind.Weapon, HitPoints = hitPoints, MaxHitPoints = hitPoints, Weapon = weapon, MagickTechComplexity = complexity,
            Armor = weapon is null ? new EquipmentArmor { Coverage = slot == EquipmentSlot.Helmet ? ArmorCoverage.Helmet : ArmorCoverage.Torso, Sizes = ArmorSizes.Small | ArmorSizes.Medium | ArmorSizes.Large } : null,
        };
        var worn = session.Equip(session.Version, item, slot, new(kind, [], false, wearable), (_, _) => true, _ => SessionInsertVerdict.Accepted);
        Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"{worn.Failure} {worn.Verdict}");
        var combat = new AreaCombatHost(inventory, session: () => session);
        SessionWearItem?[] kit = [new("kit:1", new ItemCondition(hitPoints, 0, 0, false))];
        var live = DispatchProxy.Create<IHeroStrikeLive, Live>();
        ((Live)(object)live).Combat = combat;
        ((Live)(object)live).Kit = kit;
        var npc = combat.Target(session, Entity(0))!;
        Assert.IsNotNull(npc.Build.Combat, $"{npc.Build.Failure}");
        return new(session, combat, live, npc, item, kit);
    }

    [TestMethod]
    [DataRow(Origin.Kit)]
    [DataRow(Origin.Taken)]
    [DataRow(Origin.Made)]
    public void The_heros_weapon_wears_on_metal_and_breaks_out_of_its_hand(Origin origin)
    {
        using var fight = Open(origin, EquipmentSlot.Weapon, hitPoints: 10, Blade);
        var damage = new List<int>();
        for (var blow = 0; blow < 200 && fight.Session.QueryEquipment().Worn.Count > 0; blow++)
        {
            var result = fight.Strike();
            Assert.AreEqual((GameSessionFailure.None, GameSessionFailure.None), (result.Failure, result.StepFailure));
            if (result.Wear?.Steps.SingleOrDefault(step => step.Kind == SessionWearStepKind.AttackerWeapon) is { } step)
            {
                Assert.AreEqual((fight.Item, 5, SessionWearSkip.None), (step.Entity, step.Amount, step.Skip));
                damage.Add(fight.Session.QueryItemCondition(fight.Item, fight.Kit[0]!.Baseline)!.Value.Damage);
            }
            fight.Heal();
        }
        CollectionAssert.AreEqual(new[] { 5, 0 }, damage, "5 of its 10 hit points, then the break, which clears the damage");
        Assert.IsTrue(fight.Session.QueryItemCondition(fight.Item, fight.Kit[0]!.Baseline)!.Value.Broken);
        Assert.AreEqual(0, fight.Session.QueryEquipment().Worn.Count, "a broken weapon leaves the hand");
    }

    [TestMethod]
    [DataRow(Origin.Kit)]
    [DataRow(Origin.Taken)]
    [DataRow(Origin.Made)]
    public void A_critical_miss_drops_the_heros_weapon(Origin origin)
    {
        using var fight = Open(origin, EquipmentSlot.Weapon, Sturdy, Blade with { MagicToHit = 0, MagicCriticalHitChance = 100, MagicCriticalHitEffect = 100, MagicCriticalMissChance = 100 });
        for (var blow = 0; blow < 400; blow++)
        {
            var result = fight.Strike();
            Assert.AreEqual((GameSessionFailure.None, GameSessionFailure.None), (result.Failure, result.StepFailure));
            if (result.Criticals.SingleOrDefault(step => step is { Kind: SessionCriticalStepKind.DropWeapon, Whose: DamageRecipient.Attacker }) is { } drop)
            {
                Assert.AreEqual((fight.Item, SessionCriticalStepOutcome.Dropped), (drop.Entity, drop.Outcome));
                Assert.AreEqual(fight.Item, fight.Session.QueryPlacedItems().Single().Entity, "it lies on the ground");
                Assert.IsTrue(AreaHeroAutoSwitch.LostToOwnMiss(true, result.Resolution, result.Criticals, result.Wear), "which asks the auto switch (ledger R6326-1)");
                Assert.IsFalse(AreaHeroAutoSwitch.LostToStrike(true, result), "and is no strike on the hero");
                Assert.AreEqual(0, fight.Session.QueryEquipment().Worn.Count);
                return;
            }
            fight.Heal();
        }
        Assert.Fail("no critical self-hit that drops the weapon within the bounded run");
    }

    [TestMethod]
    public void A_technological_weapon_that_fails_at_a_wall_in_magickal_hands_asks_the_auto_switch()
    {
        using var fight = Open(Origin.Made, EquipmentSlot.Weapon, Sturdy, Blade, complexity: -100);
        fight.Session.HeroGround = () => new(100);
        for (var blow = 0; blow < 4000; blow++)
        {
            var result = fight.Session.AttackObject(fight.Session.Version, new SessionObjectAttack { Wall = true, Distance = 1, HeroWorn = fight.Combat.HeroWornNow(fight.Session, fight.Kit) });
            Assert.AreEqual((GameSessionFailure.None, GameSessionFailure.None, AttackOutcome.CriticalMiss), (result.Failure, result.StepFailure, result.Resolution!.Outcome));
            var asked = AreaHeroAutoSwitch.LostToOwnMiss(true, result.Resolution, result.Criticals, result.Wear);
            if (fight.Session.QueryEquipment().Worn.Count == 0) { Assert.IsTrue(asked, "the weapon left the hand"); return; }
            Assert.IsFalse(asked, "the weapon is still in the hand");
            fight.Heal();
        }
        Assert.Fail("no critical miss that takes the weapon within the bounded run");
    }

    [TestMethod]
    [DataRow(Origin.Kit)]
    [DataRow(Origin.Taken)]
    [DataRow(Origin.Made)]
    public void A_weapon_that_damages_armour_wears_the_heros(Origin origin)
    {
        using var fight = Open(origin, EquipmentSlot.Armor, hitPoints: 25);
        var damage = new List<int>();
        for (var blow = 0; blow < 400 && fight.Session.QueryEquipment().Worn.Count > 0; blow++)
        {
            var result = fight.Suffer();
            Assert.AreEqual((GameSessionFailure.None, GameSessionFailure.None), (result.Failure, result.StepFailure));
            if (result.Wear?.Steps.SingleOrDefault(step => step is { Kind: SessionWearStepKind.Armor, Wearer: DamageRecipient.Target, Slot: EquipmentSlot.Armor }) is { } step)
            {
                Assert.AreEqual((fight.Item, CombatWearRules.ArmorWear, SessionWearSkip.None), (step.Entity, step.Amount, step.Skip));
                damage.Add(fight.Session.QueryItemCondition(fight.Item, fight.Kit[0]!.Baseline)!.Value.Damage);
            }
            fight.Heal();
        }
        CollectionAssert.AreEqual(new[] { 10, 20, 0 }, damage, "10 a hit, then the break");
    }

    [TestMethod]
    [DataRow(Origin.Taken)]
    [DataRow(Origin.Made)]
    public void An_acid_lists_the_heros_acquired_items_and_damages_them(Origin origin)
    {
        using var fight = Open(origin, EquipmentSlot.Armor, hitPoints: 25);
        var steps = new AreaStepSnapshot(new(AreaStepInputKind.Structural, "arc-data-019-whole-map-original-rules-v1", [], "d"), 1, [(0, 0)], new Dictionary<AreaStepCell, AreaStepTerrainEvidence>(),
            new Dictionary<AreaStepCell, AreaStepObjectEvaluation[]>(), new Dictionary<AreaStepCell, AreaStepWallEdge[]>());
        var cast = new AreaSpellCastMap(fight.Session, 1, steps, [], fight.Combat, () => null, () => null, heroKit: () => fight.Kit);
        var listed = cast.WornItems(SessionSpellCaster.Hero).Single();
        Assert.AreEqual((fight.Item, (int)EquipmentSlot.Armor, 50), (listed.Id, listed.Slot, listed.NormalResistance), "with its stored resistance");
        Assert.IsTrue(cast.DamageObject(fight.Item, AttackResolver.DamageStep(new()
            { Attacker = new Combatant(), Target = new Combatant(), TargetKind = AttackTargetKind.OtherObject, Damage = DamageByType.Zero.With(DamageType.Normal, 4) })));
        Assert.AreEqual(4, fight.Session.QueryItemCondition(fight.Item, fight.Kit[0]!.Baseline)!.Value.Damage);
    }
}
