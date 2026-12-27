using Arcanum.Simulation.Movement;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Locks;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-WORLD-5755 scenario (<c>DAT_ROOT</c>, the game folder, ledger R5755-1): the one joinable companion of the map data that holds keys opens its always locked doors and its chest for the hero, and not when it has
/// left. Ids and counts only; no game text is read or printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioFollowerKeysRealDataTests
{
    private const int KeyHolder = 1066, DoorKey = 29, ChestKey = 39;
    private static readonly CellCoord Home = new(20704, 55934);

    [TestMethod, TestCategory("RealData")]
    public void The_companion_with_two_keys_opens_its_doors_and_its_chest_for_the_hero()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, "Arcanum1-024-fixed", Home);
        var session = world.Session;
        var doors = world.Portals.All.Where(portal => portal.Baseline.LockKey == DoorKey).ToArray();
        var chest = world.Containers().Single(target => AreaObjectTargets.ContainerBaseline(target.Row, Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(target.Row).Fields!).LockKey == ChestKey);
        Assert.AreEqual(4, doors.Length);
        AreaPortalUse?[] Refusals() => [.. doors.Select(door => world.Portals.OpenRefusal(session, door))];
        CollectionAssert.AreEqual(Enumerable.Repeat<AreaPortalUse?>(AreaPortalUse.Locked, 4).ToArray(), Refusals(), "the hero alone");
        Assert.AreEqual(AreaContainerOpenOutcome.Locked, world.OpenContainer(chest).Outcome);

        var companion = world.AddCompanion(KeyHolder);
        CollectionAssert.AreEqual(new AreaPortalUse?[4], Refusals(), "with the companion");
        Assert.AreEqual(OpenAttempt.Opens.ToString(), world.Admits(chest));

        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, companion, new(Force: true)).Disposition);
        CollectionAssert.AreEqual(Enumerable.Repeat<AreaPortalUse?>(AreaPortalUse.Locked, 4).ToArray(), Refusals(), "the companion left");
        Assert.AreEqual(OpenAttempt.Locked.ToString(), world.Admits(chest));

        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, companion).Disposition);
        Assert.AreEqual(AreaContainerOpenOutcome.Opened, world.OpenContainer(chest).Outcome, "the chest opens at the hero's click");
        Assert.AreEqual(0, session.QueryHeroKeys()!.Count, "the keys stay the companion's");
    }
}
