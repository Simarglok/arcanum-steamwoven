using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-WORLD-6786 scenario (<c>DAT_ROOT</c>, the game folder): two creatures of the Crash Site walk two sectors to the east, one dies there, and the hero goes into the cave and comes back. The way out of the cave opens
/// the window around another sector than the start's, which does not hold the cells they went to; each is still where it was, there and after a window move and a save and a load. (The drawing is the smoke stage <c>fallen-place</c>.)
/// </summary>
[TestClass]
public sealed class QuestScenarioFallenPlaceRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private static readonly CellCoord CrashSite = new(92958, 82592);
    private const int Beyond = 93000;

    [TestMethod, TestCategory("RealData")]
    public void A_creature_lies_and_stands_where_it_was_left_after_the_cave_a_window_move_and_a_load()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, CrashSite);
        world.StartRound(); world.StartAi();
        var main = world.MapNumber;
        var walkers = world.Ai.Scene.Npcs.Where(n => n.Origin.X is > 92970 and < 92992 && !world.Session.QueryNpcDeadByLife(n.Entity)).OrderBy(n => n.Entity, StringComparer.Ordinal).Take(2).Select(n => n.Entity).ToArray();
        Assert.AreEqual(2, walkers.Length);
        foreach (var npc in walkers)
            while (world.Ai.Tile(npc) is { } at && at.X < Beyond) world.Ai.BeginCritterUntestedStep(npc, new(at.X + 1, at.Y), true);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, SessionLifeTarget.Critter(walkers[0], new LifeFacts(), LifeState.Unharmed)).Disposition);
        world.Frames(60);
        var left = walkers.ToDictionary(npc => npc, npc => (Cell: world.Ai.Tile(npc)!.Value, Facing: world.Ai.FacingOf(npc)));
        Assert.AreEqual(Beyond, left[walkers[0]].Cell.X);

        var there = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != main) ?? throw new AssertFailedException("the Crash Site has the way into the cave");
        there.StartRound(); there.StartAi(); there.Frames(20);
        var back = QuestScenarioMapChangeRealDataTests.UseExit(there, site => site.DestinationRuntime == main) ?? throw new AssertFailedException("the cave has the way out");
        back.StartRound(); back.StartAi();
        Assert.IsFalse(back.Ai.Scene.Steps.IsAdmitted(new(Beyond, left[walkers[0]].Cell.Y)), "the window of the way out does not hold the cell the creature died on");
        foreach (var (npc, place) in left) Assert.AreEqual(place, (back.Ai.Tile(npc)!.Value, back.Ai.FacingOf(npc)), $"after the cave: {back.Ai.TraceOf(npc)?.Step}");
        Dead(back, "after the cave");

        back.Frames(60);
        back.SaveAndLoad(); back.StartAi();
        Dead(back, "after a load");
        var moved = back.StreamWindow(Map, new(Beyond >> 6, left[walkers[0]].Cell.Y >> 6));
        Assert.IsTrue(moved.Ai.Scene.Steps.IsAdmitted(new(Beyond, left[walkers[0]].Cell.Y)), "the window now holds the cell");
        Dead(moved, "after the window move");

        void Dead(QuestWorld shown, string when)
        {
            var (npc, place) = (walkers[0], left[walkers[0]]);
            Assert.AreEqual(place, (shown.Ai.Tile(npc)!.Value, shown.Ai.FacingOf(npc)), when);
            Assert.AreEqual(place.Cell, shown.Session.QueryNpcPlace(npc)?.World, "the record, " + when);
            Assert.IsTrue(shown.Session.QueryNpcDeadByLife(npc), when);
            Assert.AreEqual(place.Cell, shown.CellOf(npc), "the cell it is searched and hovered on, " + when);
        }
    }

    /// <summary>The kites of the sector to the east of the start's nest outside the window of the way out: led into it, one alive and one dead, each has a body there from its own art, until the window holds its first cell and draws it itself.</summary>
    [TestMethod, TestCategory("RealData")]
    public void A_creature_from_outside_the_window_has_a_body_in_it_after_the_cave_a_load_and_a_window_move()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, CrashSite);
        world.StartRound(); world.StartAi();
        var main = world.MapNumber;
        const int East = 1453, Inner = East * 64 - 6;
        var guests = world.Ai.Scene.Npcs.Where(n => n.Origin.X >> 6 == East && !world.Session.QueryNpcDeadByLife(n.Entity)).OrderBy(n => n.Origin.X).Take(2).Select(n => n.Entity).ToArray();
        Assert.AreEqual(2, guests.Length);
        foreach (var npc in guests)
            while (world.Ai.Tile(npc) is { } at && at.X > Inner) world.Ai.BeginCritterUntestedStep(npc, new(at.X - 1, at.Y), true);
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.Kill(world.Session.Version, SessionLifeTarget.Critter(guests[0], new LifeFacts(), LifeState.Unharmed)).Disposition);

        var there = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != main) ?? throw new AssertFailedException("the Crash Site has the way into the cave");
        there.StartRound(); there.StartAi(); there.Frames(20);
        var back = QuestScenarioMapChangeRealDataTests.UseExit(there, site => site.DestinationRuntime == main) ?? throw new AssertFailedException("the cave has the way out");
        Drawn(back, "after the cave");
        back.StartRound(); back.StartAi();
        back.SaveAndLoad(); back.StartAi();
        Drawn(back, "after a load");
        var moved = back.StreamWindow(Map, new(East - 1, 82592 >> 6));
        Assert.IsFalse(Named(moved).Any(body => guests.Contains(body.Entity)), "the window now holds their first cells: its plan draws them");
        foreach (var npc in guests) Assert.AreEqual(1, moved.Area.Plan.Commands.Count(c => c.Identity == moved.Map.Row(npc).Key), npc);

        static IReadOnlyList<(string Entity, Arcanum.Data.Area.AreaObjectRecord Row)> Named(QuestWorld shown) => new AreaOutsideBodies(shown.Area.Snapshot).Here(shown.Session);
        void Drawn(QuestWorld shown, string when)
        {
            var named = Named(shown);
            foreach (var npc in guests)
            {
                var row = named.Single(body => body.Entity == npc).Row;
                Assert.IsFalse(shown.Area.Plan.Commands.Any(c => c.Identity == row.Key), $"{when}: the plan has no body for {npc}");
                var art = shown.CreatedBody(row);
                Assert.IsNotNull(art, $"{when}: the art of {npc} reads");
                Assert.AreEqual(row.Key, AreaOutsideBodies.Body(shown.Area.Plan.Chart, row, art).Command.Identity);
            }
        }
    }

    [TestMethod, TestCategory("RealData")]
    public void A_creature_from_outside_the_window_that_joins_is_drawn_by_the_group_and_follows_also_after_a_load()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Map, CrashSite);
        world.StartRound(); world.StartAi();
        const int East = 1453, Inner = East * 64 - 6;
        var guest = world.Ai.Scene.Npcs.Where(n => n.Origin.X >> 6 == East && !world.Session.QueryNpcDeadByLife(n.Entity)).OrderBy(n => n.Origin.X).First().Entity;
        while (world.Ai.Tile(guest) is { } at && at.X > Inner) world.Ai.BeginCritterUntestedStep(guest, new(at.X - 1, at.Y), true);
        // The window around the second sector to the west has the creature's first cell in its ring and the cell it stands on inside.
        var shown = world.StreamWindow(Map, new(East - 2, CrashSite.Y >> 6));
        var row = new AreaOutsideBodies(shown.Area.Snapshot).Here(shown.Session).Single(body => body.Entity == guest).Row;
        var stood = shown.Session.QueryNpcPlace(guest)!.Value.World;

        Assert.AreEqual(GameSessionDisposition.Changed, shown.Session.ForceJoinParty(shown.Session.Version, guest).Disposition);
        shown.BindFollowers();
        Assert.AreEqual(stood, Led(shown, "joined"), "it joins where it stands");
        shown.SaveAndLoad(); shown.BindFollowers();
        Assert.AreEqual(stood, Led(shown, "after a load"));
        shown.StartRound(); shown.StartAi(); shown.Frames(240);
        var now = AreaRoundScan.Companions((AreaGridSession)shown.Hero.Session!, shown.Group()).Single(c => c.Entity == guest).World;
        Assert.IsTrue(Math.Abs(now.X - shown.HeroCell.X) < Math.Abs(stood.X - shown.HeroCell.X), $"it comes to the hero at {shown.HeroCell}: from {stood} to {now}");

        CellCoord Led(QuestWorld at, string when)
        {
            var companion = at.Group()?.Companions.SingleOrDefault(c => c.Entity == guest);
            Assert.IsNotNull(companion, when + ": the group has it");
            Assert.IsTrue(companion.Template.Commands.Count > 0, when + ": with a body");
            Assert.IsTrue(companion.Template.Commands.All(c => c.Identity == row.Key), when + ": the one body of its row, so it is not drawn twice");
            return AreaCompanionPlacement.Where(at.Session, new(at.MapNumber), guest).Placement!.Value.World;
        }
    }
}
