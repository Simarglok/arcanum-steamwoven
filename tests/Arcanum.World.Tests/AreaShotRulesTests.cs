using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.World.Tests.AreaCompositionFixture;

namespace Arcanum.World.Tests;

/// <summary>ARC-DEV-4747: the rules of the hero's shot and of where a row stands, which the viewer and the quest kit share.</summary>
[TestClass]
public sealed class AreaShotRulesTests
{
    [TestMethod]
    public void AShotFliesOnTheRangedPathWithAProjectileArtOnly()
    {
        var thrown = new SessionHeroAttack(new Combatant(), new CombatWeapon(), CombatSkill.Throwing, 1, default, 0, 0, 1, true);
        Assert.AreEqual((7, AreaHeroBlows.Reach(thrown)), AreaHeroBlows.ShotFlight(thrown, 7));
        Assert.IsNull(AreaHeroBlows.ShotFlight(thrown, null), "no art: it hits at once");
        Assert.IsNull(AreaHeroBlows.ShotFlight(thrown with { Skill = CombatSkill.Melee }, 7), "a blow within reach does not fly");
    }

    private static readonly SessionItemKind BowKind = new(SessionItemType.Weapon, 6049, 4021, 101);

    private static readonly SessionWearableItem Bow = new(BowKind, [], false, new EquipmentItem { Kind = EquipmentItemKind.Weapon, HitPoints = 10, MaxHitPoints = 10, Weapon = new EquipmentWeapon() });

    // The host program of the rules with nothing flying: every ask answers nothing.
    public class QuietLive : System.Reflection.DispatchProxy
    {
        protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args) => null;
    }

    // A hero whose one kit item is a weapon, not yet wielded.
    private static GameSessionOwner ArmedHero()
    {
        var hero = new SessionHeroDefinition(16089, CharacterRace.HalfElf, CharacterGender.Male, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 5, 0, null, null, 385, [new SessionHeroKitItem(BowKind)]);
        var load = new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, hero, 2352, 0, null, "synthetic");
        var created = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1, load);
        return created.Owner ?? throw new InvalidOperationException("SESSION_" + created.Failure);
    }

    private static void Wield(GameSessionOwner session)
    {
        var worn = session.Equip(session.Version, "kit:1", EquipmentSlot.Weapon, Bow, (_, _) => true, AreaInventoryHost.DiagnosticInsertCheck);
        Assert.AreEqual(GameSessionDisposition.Changed, worn.Disposition, $"{worn}");
    }

    [TestMethod]
    public void TheWieldedKitWeaponGivesItsArtUnlessLentOrNone()
    {
        using var session = ArmedHero();
        var host = new AreaInventoryHost([]);
        SessionWearItem?[] Kit(uint? art) => [new SessionWearItem("kit:1", new ItemCondition(10, 0, 0, false)) { MissileArt = art }];
        Assert.IsNull(AreaDefaultThrow.MissileArt(session, null, host, Kit(5)), "nothing wielded");
        Wield(session);
        Assert.AreEqual(5, AreaDefaultThrow.MissileArt(session, null, host, Kit(5)));
        Assert.AreEqual(9, AreaDefaultThrow.MissileArt(session, 9, host, Kit(5)), "a lent art wins");
        Assert.IsNull(AreaDefaultThrow.MissileArt(session, null, host, Kit(null)), "a weapon with no projectile art");
    }

    [TestMethod]
    public void TheHeroAttacksWithTheLoudnessOfTheWieldedWeaponAndBareHandsAreNormal()
    {
        using var session = ArmedHero();
        var host = new AreaInventoryHost([]);
        SessionWearItem?[] loud = [new SessionWearItem("kit:1", new ItemCondition(10, 0, 0, false)) { Noise = Loudness.Loud }];
        Assert.AreEqual(Loudness.Normal, host.HeroWeaponNoise(session, loud), "bare hands");
        Wield(session);
        Assert.AreEqual(Loudness.Loud, host.HeroWeaponNoise(session, loud));
        Assert.AreEqual(Loudness.Normal, host.HeroWeaponNoise(session, null), "an item it cannot read");
    }

    [TestMethod]
    public void TheShotOfADefaultThrowCarriesTheWeightAndTheGoalsTile()
    {
        var goal = new AreaHeroAttackGoal(Body(0) with { Type = 0, WorldX = 10, WorldY = 20 }, null);
        Assert.IsNull(AreaDefaultThrow.OfGoal(null, goal), "the weapon stays in the hand");
        var thrown = AreaDefaultThrow.OfGoal(40, goal)!;
        Assert.AreEqual(40, thrown.Weight);
        Assert.AreEqual(new CellCoord(10, 20), thrown.Target);
    }

    [TestMethod]
    public void ASessionKeepsItsProjectileHostAndAnotherSessionGetsANewOne()
    {
        using var first = ConversationSessionFixture.Create();
        using var second = ConversationSessionFixture.Create();
        var flights = new AreaProjectileFlights(System.Reflection.DispatchProxy.Create<IProjectileLive, QuietLive>());
        var host = flights.HostFor(null, first);
        Assert.AreSame(host, flights.HostFor(host, first));
        var next = flights.HostFor(host, second);
        Assert.AreNotSame(host, next);
        Assert.AreSame(second, next.Session);
        Assert.IsFalse(AreaProjectileFlights.HoldsRestoredFlights(second, second.QueryActor().Map.RuntimeMap), "nothing flies");
    }

    [TestMethod]
    public void ARowStandsWhereItsKindSaysAndAGoneOneNowhere()
    {
        var row = Body(0) with { Type = 1, WorldX = 10, WorldY = 20 };
        CellCoord Npc(AreaObjectRecord r) => new(1, 2);
        Assert.AreEqual(new CellCoord(10, 20), AreaProjectileFlights.LiveCellOf(row, null, () => null, () => false, Npc));
        Assert.IsNull(AreaProjectileFlights.LiveCellOf(row, null, () => null, () => true, Npc), "gone");
        Assert.AreEqual(new CellCoord(1, 2), AreaProjectileFlights.LiveCellOf(row with { Type = 16 }, null, () => null, () => false, Npc), "a critter stands where the AI walked it");
        Assert.AreEqual(new CellCoord(3, 4), AreaProjectileFlights.LiveCellOf(AreaProjectileFlights.HeroRow, null, () => new(3, 4), () => false, Npc));
        Assert.IsNull(AreaProjectileFlights.LiveCellOf(AreaProjectileFlights.HeroRow, null, () => null, () => false, Npc), "no hero actor");
    }
}
