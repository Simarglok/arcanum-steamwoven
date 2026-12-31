using System.Diagnostics;
using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Residency;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenarios (<c>DAT_ROOT</c>, the game folder; ledger R6846-1 to R6846-4): an NPC the hero's return sends to a place in a sector that is not loaded. The creature is one the installed tile
/// script 1629 makes, put beside the cave of the Crash Site, whose way out is near; play reaches the case on the maps of ledger R6846-3.
/// </summary>
[TestClass]
public sealed class QuestScenarioSentHomeSectorRealDataTests
{
    private const string Main = "Arcanum1-024-fixed";
    private const int East = 1453, TwigCreature = 28464;

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void A_creature_of_the_snapping_twig_led_away_is_at_home_when_the_hero_returns_and_after_a_load(RuleMode mode)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Main, new(92958, 82592));
        world.UseRules(mode);
        world.UseResidency();
        world.StartRound(); world.StartAi();
        var (session, map) = (world.Session, new SessionMapId(world.MapNumber));
        var beside = world.Ai.Scene.Npcs.Where(n => n.Origin.X >> 6 == East).OrderBy(n => n.Origin.X).First().Origin;
        var made = session.CreateCritterNear(session.Version, TwigCreature, map, new(beside.X + 4, beside.Y), world.DropMap());
        Assert.AreEqual(GameSessionFailure.None, made.Failure);
        var (creature, home) = (made.Object!.Entity, made.Object.Cell);
        Assert.AreEqual(East, home.X >> 6);
        world.SyncCreatedCritters();
        Assert.IsTrue(world.Ai.IsEncounterCreature(creature));
        while (world.Ai.Tile(creature) is { } at && at.X > East * 64 - 6) world.Ai.BeginCritterUntestedStep(creature, new(at.X - 1, at.Y), true);
        var led = world.Ai.Tile(creature)!.Value;

        var there = QuestScenarioMapChangeRealDataTests.UseExit(world, site => site.DestinationRuntime != map.RuntimeMap) ?? throw new AssertFailedException("the Crash Site has the way into the cave");
        there.StartRound(); there.StartAi(); there.Frames(5);
        var back = QuestScenarioMapChangeRealDataTests.UseExit(there, site => site.DestinationRuntime == map.RuntimeMap) ?? throw new AssertFailedException("the cave has the way out");
        back.UseResidency();
        back.StartRound(); back.StartAi();
        Assert.AreEqual((true, false), (back.SectorLoaded(led), back.SectorLoaded(home)), $"the sector it was led to {led} is loaded, the one of its own place {home} is not; the hero is at {back.HeroCell}, {back.Ai.TraceOf(creature)?.Route}");
        back.Frames(5);
        AtHome("after the cave");
        Assert.AreEqual(true, back.SectorLoaded(home), "its sector was loaded by the move");
        back.SaveAndLoad(); back.UseResidency(); back.StartAi(); back.Frames(400);
        AtHome("twenty seconds after a load");

        void AtHome(string when)
        {
            Assert.AreEqual(0, back.Ai.TakeDestroyedCreated().Count, $"{when}: {back.Ai.TraceOf(creature)?.Route}");
            Assert.IsNotNull(back.Session.QueryCreatedObject(creature), when);
            Assert.AreEqual(home, back.Session.QueryNpcPlace(creature)?.World, $"{when}: {back.Ai.TraceOf(creature)?.Route}");
        }
    }

    /// <summary>What one arrival costs: the sectors its NPCs load by going to their places, and whether the nine sectors around the hero stay in the cache.</summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow("Tarant", 970, 1026, 12)]
    [DataRow("Tarant", 970, 1026, 23)]
    [DataRow("Shrouded Hills", 1409, 1314, 12)]
    [DataRow("Shrouded Hills", 1409, 1314, 23)]
    [DataRow("Ashbury", 505, 976, 23)]
    [DataRow("Crash Site", 1452, 1290, 12)]
    [DataRow("Crash Site", 1452, 1290, 23)]
    public void An_arrival_keeps_the_sectors_around_the_hero(string place, int sectorX, int sectorY, int hour)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, Main, default, sector: new AreaSectorCoordinate(sectorX, sectorY));
        var clock = world.Session.QueryClockSnapshot();
        Assert.AreEqual(ClockMutationDisposition.Changed, world.Session.AdvanceGameTime(clock.Token, ((hour - clock.Hour + 24) % 24 + 24) * 3_600_000L, ClockAdvanceReason.ExplicitWait).Disposition);
        world.UseResidency();
        world.StartAi();
        var map = new SessionMapId(world.MapNumber);
        HashSet<long> Slots() => [.. world.Session.QuerySectors(map)!.Slots.Select(s => s.Sector)];
        var around = AreaResidency.ArrivalCells(world.HeroCell).Select(c => SectorCacheRules.SectorId(c.X >> 6, c.Y >> 6)).ToHashSet();
        var held = Slots();
        Assert.IsTrue(around.IsSubsetOf(held));
        var (loaded, lost, worst, worstLoading) = (0, new HashSet<long>(), 0.0, 0.0);
        for (var frame = 0; frame < 400; frame++)
        {
            var watch = Stopwatch.StartNew();
            world.Frames(1);
            var took = watch.Elapsed.TotalMilliseconds;
            var now = Slots();
            var fresh = now.Except(held).Count();
            loaded += fresh; lost.UnionWith(around.Except(now)); held = now;
            worst = Math.Max(worst, took); if (fresh > 0) { worstLoading = Math.Max(worstLoading, took); Console.WriteLine($"  frame {frame}: {fresh} new, {took:F1} ms"); }
        }
        var relocated = world.Ai.RouteOutcomes.GetValueOrDefault(Simulation.Ai.NpcRouteOutcome.Relocate);
        Console.WriteLine($"arrival {place} hour={world.Session.QueryClockSnapshot().Hour} relocated={relocated} loaded={loaded} lost-around-hero={lost.Count} slots={held.Count} worst-frame={worst:F1} ms worst-loading-frame={worstLoading:F1} ms");
        // The touch alone: sixteen sectors of the same neighbourhood that are not loaded, one after another, each with its fold.
        var others = Enumerable.Range(-3, 7).SelectMany(x => Enumerable.Range(-3, 7).Select(y => new CellCoord((sectorX + x) << 6, (sectorY + y) << 6))).Where(c => world.SectorLoaded(c) == false).Take(16).ToArray();
        var times = others.Select(c => { var one = Stopwatch.StartNew(); var folds = world.Session.TouchSectors(world.Session.Version, map, [c]).Folds; one.Stop(); return (Ms: one.Elapsed.TotalMilliseconds, Npcs: folds.Sum(f => f.Npcs.Count)); }).ToArray();
        Console.WriteLine($"arrival touch {place} sectors={times.Length} npcs={times.Sum(t => t.Npcs)} median={times.Select(t => t.Ms).Order().ElementAt(times.Length / 2):F2} ms worst={times.Max(t => t.Ms):F2} ms");
        Assert.AreEqual(0, lost.Count, "the sectors around the hero stay in the cache");
    }
}
