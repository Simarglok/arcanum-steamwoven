using Arcanum.Data.Traversal;
using Arcanum.Presentation.Scenario;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Navigation;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4551 scenario (<c>DAT_ROOT</c>, the game folder): the retired windowed smoke stage <c>route-barrel</c> (ARC-DEV-247, B43, B44, SM17), headless. The hero's click on each of up to
/// three barrels of the Crash Site cave, from up to eight start cells spread over the ground the arrival cell reaches, walks to a cell next to the barrel and opens its loot. Every committed cell of
/// the walk is one the map admits, each step is Open over the hero's route source, and the walk takes at most the shortest Open route plus two steps. Ids and counts only; no game text is printed.
/// </summary>
[TestClass]
public sealed class QuestScenarioRouteBarrelRealDataTests
{
    private const string Cave = "crash site cave";
    private static readonly CellCoord Arrival = new(2087, 2018);
    private const int Starts = 8, MaxBarrels = 3, SearchCells = 20000, Frames = 4000, Slack = 2, SettleFrames = 100;

    [TestMethod, TestCategory("RealData")]
    public void A_click_on_a_barrel_walks_next_to_it_and_opens_the_search_from_any_start()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        var world = QuestWorld.Open(root, Cave, Arrival);
        world.StartAi(); // the viewer runs the map with its AI host, which also steps the hero's goal runs
        // ARC-WORLD-5416: the cave's hostile critters attack and kill a hero who only walks, by the luck of the rolls. The scenario measures the route and the open, so they are dead before it (a dead critter holds no step).
        foreach (var critter in world.Ai.Scene.Npcs)
            if (world.Combat.Build(world.Session, world.MapNumber, critter.Entity).Combat is { } life) world.Session.ApplyDamage(world.Session.Version, life.Target, new LifeDamage { HitPoints = 1_000_000 });
        var names = AreaHover.LoadNames(Path.Combine(root, "modules", "Arcanum.dat"));
        Assert.AreEqual(AreaNamesStatus.Ready, names.Status, "the object names load");
        var barrels = world.Containers().Where(t => (AreaHoverIndex.Text(t.Row, names.Catalog) ?? "").Contains("barrel", StringComparison.OrdinalIgnoreCase))
            .OrderBy(t => t.Row.Key.ToString(), StringComparer.Ordinal).Take(MaxBarrels).ToArray();
        Assert.AreEqual(MaxBarrels, barrels.Length, "the cave holds its three barrels");
        var directions = Enum.GetValues<NeighborDirection>();
        var chart = world.Chart;
        AreaGridSession Grid() => (AreaGridSession)world.Hero.Session!;
        var arrival = Grid().State.CommittedCell;
        var exits = new HashSet<AreaStepCell>(world.ExitTiles);

        // Breadth-first depth of every cell reachable over Open steps from a cell, never entering an exit tile (a step onto one starts a transfer).
        Dictionary<CellCoord, int> Reach(CellCoord from)
        {
            var source = world.Actions.RouteSource(Grid());
            var depth = new Dictionary<CellCoord, int> { [from] = 0 }; var queue = new Queue<CellCoord>([from]);
            while (depth.Count < SearchCells && queue.TryDequeue(out var cell))
                foreach (var direction in directions)
                {
                    var next = RoutePlanner.Neighbor(cell, direction);
                    if (depth.ContainsKey(next) || !source.Contains(next) || source.Assess(cell, direction) != RouteStepVerdict.Open || exits.Contains(chart.ToWorld(next))) continue;
                    depth[next] = depth[cell] + 1; queue.Enqueue(next);
                }
            return depth;
        }

        var ground = Reach(arrival);
        Assert.IsTrue(ground.Count > 40, $"the arrival cell has ground to walk on ({ground.Count} cells)");
        var walks = 0; var longest = 0;
        foreach (var target in barrels)
        {
            var center = chart.ToChart(new(target.Row.WorldX!.Value, target.Row.WorldY!.Value));
            var nearBarrel = new HashSet<CellCoord>();
            for (var dy = -AreaInventoryHost.Reach; dy <= AreaInventoryHost.Reach; dy++)
            for (var dx = -AreaInventoryHost.Reach; dx <= AreaInventoryHost.Reach; dx++)
                if ((dx != 0 || dy != 0) && new CellCoord(center.X + dx, center.Y + dy) is var cell && world.Actions.RouteSource(Grid()).Contains(cell)) nearBarrel.Add(cell);
            var fromBarrel = Reach(center);
            var starts = ground.Where(kv => kv.Value >= 3 && kv.Key != center && !nearBarrel.Contains(kv.Key) && fromBarrel.ContainsKey(kv.Key))
                .OrderBy(kv => kv.Value).ThenBy(kv => kv.Key.X).ThenBy(kv => kv.Key.Y).Select(kv => kv.Key).ToArray();
            Assert.IsTrue(starts.Length > 0, $"a start cell reaches the barrel at {center}");
            var count = Math.Min(Starts, starts.Length);
            foreach (var start in Enumerable.Range(0, count).Select(i => starts[(int)((long)i * starts.Length / count)]).Distinct())
            {
                var startWorld = chart.ToWorld(start);
                Assert.IsTrue(world.Actions.Place(new(checked((int)startWorld.X), checked((int)startWorld.Y))), $"the hero is placed on {start}");
                var fromStart = Reach(start);
                // A cell a living critter stands on is no goal of the walk (ledger DC2), so it is no part of the shortest route, nor is a cell with a wall between it and the barrel (ledger R6350).
                var goals = world.Actions.RouteSource(Grid());
                var best = nearBarrel.Where(c => fromStart.ContainsKey(c) && !goals.GoalHoldsCritter(c) && goals.RangeStepClear(c, center, passesDoors: false)).Select(c => fromStart[c]).DefaultIfEmpty(-1).Min();
                Assert.IsTrue(best >= 0, $"a cell next to the barrel at {center} is reachable from {start}");
                var seen = world.Log.Events.Count;
                bool Opened() => world.Log.Events.Skip(seen).Any(e => e.Event.Kind == "container-open" && e.Event.Subject == target.Entity);
                var trail = new List<CellCoord> { start };
                void Frame()
                {
                    world.Frames(1);
                    var at = Grid().State.CommittedCell;
                    if (at == trail[^1]) return;
                    var from = trail[^1];
                    var direction = directions.Where(d => RoutePlanner.Neighbor(from, d) == at).Cast<NeighborDirection?>().FirstOrDefault();
                    Assert.IsNotNull(direction, $"committed cells {from} and {at} are neighbours (from {start})");
                    // The step is assessed in the frame that committed it, over the occupancy of that frame.
                    Assert.AreEqual(RouteStepVerdict.Open, world.Actions.RouteSource(Grid()).Assess(from, direction.Value), $"the step {from} -> {at} of the walk from {start}");
                    Assert.IsFalse(exits.Contains(chart.ToWorld(at)), $"the walk from {start} enters no exit tile ({at})");
                    trail.Add(at);
                }

                Assert.AreEqual(HeroRequestOutcome.Done, world.ClickContainer(target).Outcome, $"the click from {start} starts the use goal");
                var still = 0;
                for (var frame = 0; frame < Frames && !Opened() && still < 100; frame++) { var before = trail.Count; Frame(); still = trail.Count == before ? still + 1 : 0; }
                // The use goal opens the loot when the hero's step toward the barrel starts; the step's cell commits a few frames later.
                for (var settle = 0; settle < SettleFrames; settle++) Frame();
                var end = trail[^1];
                Assert.IsTrue(Opened(), $"the search of the barrel at {center} opened from {start}, the hero ended at {end}");
                Assert.AreEqual("Opened", world.Log.Events.Skip(seen).Last(e => e.Event.Kind == "container-open").Event.Detail, $"the loot opens (from {start})");
                Assert.IsTrue(Math.Max(Math.Abs(end.X - center.X), Math.Abs(end.Y - center.Y)) <= AreaInventoryHost.Reach, $"the walk from {start} ended at {end}, beyond reach of {center}");
                var steps = trail.Count - 1;
                Assert.IsTrue(steps <= best + Slack, $"the walk from {start} took {steps} steps, the shortest Open route is {best}");
                AreaContainerLoot.Close(world.Session, world.Map, target.Entity);
                walks++; longest = Math.Max(longest, steps);
            }
        }
        Assert.IsTrue(walks >= barrels.Length, "every barrel was walked to");
        Console.WriteLine($"ARC-DEV-4551 barrels={barrels.Length} walks={walks} longest={longest} ground={ground.Count}");
    }
}
