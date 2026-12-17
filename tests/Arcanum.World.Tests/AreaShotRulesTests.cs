using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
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

    [TestMethod]
    public void TheWieldedKitWeaponGivesItsArtUnlessLentOrNone()
    {
        using var session = ConversationSessionFixture.Create();
        Assert.AreEqual(9, AreaDefaultThrow.MissileArt(session, 9, null), "a lent art wins");
        Assert.IsNull(AreaDefaultThrow.MissileArt(session, null, [CombatWeaponFields.NoMissileArt]), "nothing wielded");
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
