using System.Diagnostics;
using Arcanum.Data.Lighting;
using Arcanum.Presentation.Scenario;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder) for the way through the dark (ledger LR9) on the lit streets of Tarant at midnight: the plans of a walker that keeps to the dark step into the light less often than those of one that
/// does not, and their cost is printed. The kit has no carried lights, so the light here is the map's own lamps.
/// </summary>
[TestClass]
public sealed class QuestScenarioDarkWay6995RealDataTests
{
    private const int Reach = 28;
    private static readonly CellCoord Centre = new(62120, 65600);

    [TestMethod, TestCategory("RealData")]
    public void Ways_through_Tarant_at_midnight_keep_to_the_dark()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, Centre);
        var ambient = new AmbientLightingState(world.Area.Lighting!.Source);
        Assert.AreEqual(LightingFailure.None, ambient.Apply(0, AreaAmbientDriver.SectorOf(Centre.X, Centre.Y), out _));
        var night = ambient.Current!.Value.Pair;
        var lighting = world.Area.Lighting.Local!.AtHour(0);
        var grid = (AreaGridSession)world.Hero.Session!;
        Func<CellCoord, int> Levels(int time)
        {
            var now = lighting.AtAnimation(time);
            return cell => grid.Chart.ToWorld(cell) is var at && now.HasTile(at.X, at.Y) ? now.LightLevel(at.X, at.Y, night) : 255;
        }
        AreaRouteSource Source(Func<CellCoord, int>? light) => new(grid.Snapshot, grid.Chart, crittersPass: () => true, light: () => light);
        var plain = Source(null);
        var ways = new List<(CellCoord From, CellCoord To)>();
        for (var y = -40; y <= 40; y += 8)
            for (var x = -40; x <= 12; x += 8)
            {
                var (from, to) = (grid.Chart.ToChart(new(Centre.X + x, Centre.Y + y)), grid.Chart.ToChart(new(Centre.X + x + Reach, Centre.Y + y + (x + y) % 16)));
                if (RoutePlanner.Plan(plain, from, to, Budget(from, to)).Outcome == RouteOutcome.Found) ways.Add((from, to));
            }
        Assert.IsTrue(ways.Count >= 10, $"{ways.Count} ways");

        static RouteLimits Budget(CellCoord from, CellCoord to) => new RouteLimits().WithBudget(RouteLimits.WalkBudget(from, to));
        (double Mean, double Most, int Found, int Brighter, int Expansions) Run(Func<int, Func<CellCoord, int>?> light)
        {
            (double Sum, double Most, int Found, int Brighter, int Expansions) result = default;
            var read = Levels(0);
            for (var i = 0; i < ways.Count; i++)
            {
                var (from, to) = ways[i];
                var took = double.MaxValue;
                RoutePlan plan = null!;
                // The least of three: what else the machine does is no part of a plan.
                for (var n = 0; n < 3; n++)
                {
                    var start = Stopwatch.GetTimestamp();
                    plan = RoutePlanner.Plan(Source(light(i)), from, to, Budget(from, to));
                    took = Math.Min(took, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                }
                result.Sum += took; result.Most = Math.Max(result.Most, took); result.Expansions += plan.Expansions;
                if (plan.Outcome != RouteOutcome.Found) continue;
                result.Found++;
                var before = read(from);
                foreach (var cell in plan.Cells) { var level = read(cell); if (level - before > OriginalPathRequest.LightStep) result.Brighter++; before = level; }
            }
            return (result.Sum / ways.Count, result.Most, result.Found, result.Brighter, result.Expansions);
        }
        Run(Levels);
        var (open, even, dark) = (Run(_ => null), Run(_ => static _ => 100), Run(Levels));
        foreach (var (name, run) in new[] { ("not hidden", open), ("hidden, even light", even), ("hidden, the town's light", dark) })
            Console.WriteLine($"{name}: {ways.Count} ways of {Reach} tiles, {run.Found} found, {run.Mean:0.00} ms a plan, {run.Most:0.00} ms the longest, {run.Expansions} tiles expanded, {run.Brighter} steps into the light");
        Console.WriteLine($"lights {lighting.LightCount}, animated {lighting.Field.Animated.Count}");
        Assert.IsTrue(open.Brighter > 0, "the ways of a walker that does not hide cross the lamps' light");
        Assert.IsTrue(dark.Brighter * 2 < open.Brighter, $"{dark.Brighter} against {open.Brighter}");
    }
}
