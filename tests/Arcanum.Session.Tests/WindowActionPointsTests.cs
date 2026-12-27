using Arcanum.Data.Technology;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Technology;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.HeroStateTests;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>The window actions the original charges nothing for in a turn-based round (ledger ARC-COMBAT-5764): they go ahead on the hero's
/// subturn, with no action points left too, and the round stays as it was. Every item and value is invented.</summary>
[TestClass]
public sealed class WindowActionPointsTests
{
    private static readonly SessionItemKind Part = new(SessionItemType.Generic, 2120, 1, 2);
    private static readonly SessionItemKind Product = new(SessionItemType.Generic, 2320, 5, 6);
    private static readonly SessionItemKind Sword = new(SessionItemType.Weapon, 4027, 6000, 6001);

    private sealed class NoOneElse : ISessionCombatWorld
    {
        public IReadOnlyList<SessionCombatCandidate> ScanCombatants(SessionMapId map) => [new(SessionCombatant.Hero, new(0, 0))];
        public SessionCombatantFacts? CombatantFacts(SessionMapId map, string entity) => null;
    }

    // A hero on its subturn that has spent all but `left` of its action points.
    private static GameSessionOwner InRound(int left)
    {
        var stats = Defaults();
        stats[4] = 15;
        var owner = CreateWith(HalfElf(stats) with { Kit = [new(Part), new(Part), new(Sword)] });
        var world = new NoOneElse();
        Assert.AreEqual(GameSessionDisposition.Changed, owner.StartCombatRound(owner.Version, world).Disposition);
        var points = owner.QueryCombatRound()!.ActionPoints;
        Assert.AreEqual(SessionActionPointUse.Paid, owner.ConsumeActionPoints(owner.Version, SessionCombatant.Hero, points - left, world).Charge);
        return owner;
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    [DataRow(5)]
    public void ARepairWithTheSkillIsFree(int left)
    {
        using var owner = InRound(left);
        var result = owner.RepairWithSkill(owner.Version, "kit:3", new ItemCondition(40, 10, 30, false));
        Assert.AreEqual((GameSessionDisposition.Changed, ItemRepairStatus.Repaired), (result.Disposition, result.Repair));
        AssertStill(owner, left);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    [DataRow(5)]
    public void AnAssemblyIsFree(int left)
    {
        using var owner = InRound(left);
        SchematicAlternatives Of(int prototype) => new(Array.AsReadOnly([prototype]), 1);
        var schematic = new SchematicRecord
        {
            Number = 2000, Kind = SchematicKind.Learned, NameText = 1, DescriptionText = 2, Art = 3, Component1 = Of(2100), Component2 = Of(2100), Product = Of(2300),
            Quantity = 1, MissingLines = Array.AsReadOnly(new bool[7]),
        };
        var result = owner.AssembleSchematic(owner.Version, schematic, _ => new SessionCraftFacts(10), prototype => prototype == 2120 ? new ComponentFacts(0, 3) : null,
            prototype => prototype == 2320 ? Product : null, _ => SessionInsertVerdict.Accepted);
        Assert.AreEqual((GameSessionDisposition.Changed, 1), (result.Disposition, result.Made.Count));
        AssertStill(owner, left);
    }

    private static void AssertStill(GameSessionOwner owner, int left)
    {
        var round = owner.QueryCombatRound();
        Assert.IsTrue(round is { Actor.IsHero: true } && round.ActionPoints == left, $"the hero keeps its subturn and its {left} action points: {round?.Actor} {round?.ActionPoints}");
    }
}
