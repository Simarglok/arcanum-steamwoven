using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-AI-6481 scenario (<c>DAT_ROOT</c>, the game folder): a critter made by a script that joins the hero outside a dialog is a companion of the quest kit as it is of the viewer
/// (<c>SyncCreatedCompanions</c>): it has a body, its AI pass runs, it follows the hero, it is one right after a load, and it is the map's own NPC again when it leaves.
/// </summary>
[TestClass]
public sealed class QuestScenarioCreatedCompanionRealDataTests
{
    private const string Map = QuestScenarioWindowWalkRealDataTests.Map;
    // The creature of the pet item's script (ARC-MAGIC-042).
    private const int Creature = 28460 + AreaPrototypeItems.PrototypeOffset;
    private static readonly AreaSectorCoordinate Town = new(1409, 1314);

    private static int Distance(CellCoord a, CellCoord b) => (int)Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    [TestMethod, TestCategory("RealData")]
    public void A_created_critter_that_joined_runs_its_pass_and_follows_the_hero()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, default, sector: Town);
        world.StartAi();
        world.Frames(2);
        var (session, hero) = (world.Session, world.HeroCell);
        var cell = new[] { new CellCoord(hero.X + 2, hero.Y), new(hero.X - 2, hero.Y), new(hero.X, hero.Y + 2), new(hero.X, hero.Y - 2) }
            .First(c => world.Steps.Terrain(new(c.X, c.Y))?.Disposition == CardinalTraversalDisposition.Open);
        var made = session.CreateObject(session.Version, SessionCreatedKind.Critter, Creature, new(world.MapNumber), cell);
        Assert.IsNotNull(made.Object, $"the creature is made: {made.Disposition} {made.Failure}");
        var pet = made.Object.Entity;
        world.Frames(2);
        Assert.IsTrue(world.Ai.Scene.Npcs.Any(n => n.Entity == pet) && !InGroup(world, pet), "free, it is the AI host's own NPC");

        var host = world.Ai;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, pet).Disposition, "it joins as a script joins it");
        world.Frames(2);
        AssertCompanion(world, pet, "joined");
        Assert.AreSame(host, world.Ai, "the AI host goes on, so no other critter's run ends");

        var start = world.HeroCell;
        var walked = (from d in new[] { 14, 11, 8 } from s in new (int X, int Y)[] { (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (-1, -1), (1, -1), (-1, 1) } select new CellCoord(start.X + s.X * d, start.Y + s.Y * d))
            .Any(to => world.WalkTo(to, 600));
        Assert.IsTrue(walked && Distance(start, world.HeroCell) >= 8, $"the hero walked away: {start} to {world.HeroCell}");
        world.Frames(400);
        var stands = world.CellOf(pet)!.Value;
        Assert.AreNotEqual(cell, stands, "it left its creation cell");
        Assert.IsTrue(Distance(stands, world.HeroCell) <= 6, $"it followed the hero: {stands} hero {world.HeroCell}");

        world.SaveAndLoad();
        world.StartAi();
        AssertCompanion(world, pet, "loaded, before the first frame");

        session = world.Session;
        Assert.AreEqual(GameSessionDisposition.Changed, session.LeaveParty(session.Version, pet, new(Force: true)).Disposition, "it leaves");
        world.Frames(2);
        Assert.IsTrue(world.Ai.Scene.Npcs.Any(n => n.Entity == pet) && !InGroup(world, pet), "free again, it is the AI host's own NPC");
        Assert.AreNotEqual(AiGateStop.Dead, Pass(world, pet), "and its pass does not end as dead");

        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, pet).Disposition, "it joins again");
        world.Frames(2);
        AssertCompanion(world, pet, "joined again");
        host = world.Ai;
        Assert.AreEqual(GameSessionDisposition.Changed, session.Kill(session.Version, world.Combat.Build(session, pet).Combat!.Target).Disposition, "it dies");
        world.Frames(2);
        Assert.IsFalse(InGroup(world, pet), "a dead one is no body of the group");
        Assert.AreEqual(AiGateStop.Dead, Pass(world, pet), "its pass ends as dead");
        Assert.AreSame(host, world.Ai, "its death keeps the AI host");

        var other = session.CreateObject(session.Version, SessionCreatedKind.Critter, Creature, new(world.MapNumber), world.HeroCell).Object!.Entity;
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, other).Disposition, "another joins");
        world.Frames(2);
        AssertCompanion(world, other, "the other");
        Assert.AreEqual(GameSessionDisposition.Changed, session.DestroyCreatedObject(session.Version, other).Disposition, "a script destroys it");
        world.Frames(1);
        Assert.IsTrue(!InGroup(world, other) && world.Ai.NpcCell(other) is null && !world.Ai.RunCompanions.Contains(other), "the frame after, neither the group nor the AI host holds it");
    }

    private static bool InGroup(QuestWorld world, string entity) => world.Group()?.Companions.Any(c => c.Entity == entity) == true;

    private static AiGateStop? Pass(QuestWorld world, string entity)
    {
        var result = world.Session.RunAiPass(world.Session.Version, entity, world.Ai);
        Assert.IsNotNull(result.Pass, $"the pass ran: {result.Failure}");
        return result.Pass.Gate?.Stop;
    }

    private static void AssertCompanion(QuestWorld world, string entity, string when)
    {
        Assert.AreNotEqual(AiGateStop.Dead, Pass(world, entity), $"{when}: its pass does not end as dead");
        Assert.IsTrue(InGroup(world, entity), $"{when}: it has a body in the companion group");
        Assert.IsTrue(world.Ai.RunCompanions.Contains(entity) && world.Ai.Scene.Npcs.All(n => n.Entity != entity), $"{when}: the AI host runs it as a follower");
    }
}
