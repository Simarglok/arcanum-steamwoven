using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-MAGIC-5460 scenario (<c>DAT_ROOT</c>, the game folder): the installed Wall of Stone (17), Wall of Force (32) and Wall of Fire (21) on the Crash Site, over the kit's world. A wall is raised across the
/// hero's way: the hero and an NPC walk around the first two and through the third; a wall raised on a walk under way is walked through in Original and gone around in Steamwoven; a save and a load keep it standing in
/// the way; the way is free when the spell ends.
/// </summary>
[TestClass]
public sealed class QuestScenarioWallsBlockRealDataTests
{
    private const int Stone = 17, Force = 32, Fire = 21;
    private static readonly CellCoord CrashSite = new(92958, 82592);

    [TestMethod, TestCategory("RealData")]
    [DataRow(Stone, 4052, true)]
    [DataRow(Force, 4050, true)]
    [DataRow(Fire, 4051, false)]
    public void A_wall_across_the_way(int spell, int file, bool blocks)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, CrashSite);
        world.UseSpells();
        world.StartAi();
        world.Frames(5);
        var map = new SessionMapId(world.MapNumber);
        SessionCreatedObject[] Pieces() => [.. world.Session.QueryCreatedObjects(map).Where(o => o.Prototype == file)];
        int Raise(CellCoord tile)
        {
            var caster = world.SpellCaster;
            var record = world.SpellRecords[spell];
            var hero = caster.Facts(SessionSpellCaster.Hero)!;
            var started = world.Session.StartSpellRun(world.Session.Version, new(new(spell, hero, null, null, new((uint)tile.X, (uint)tile.Y)), Free: true), record.Run, caster.InvocationWorld(), world.Session.SpellRolls);
            Assert.IsNotNull(started.Creation?.Run, $"{started.Failure} {started.Creation?.Status} {started.Creation?.Check}");
            Assert.AreEqual(GameSessionDisposition.Changed, caster.Act(new(SessionSpellRunActionKind.Begin, started.Creation!.Run!.Id)).Disposition);
            return started.Creation.Run.Id;
        }
        HashSet<CellCoord> Walked(CellCoord goal, Func<CellCoord?> at, Action<int>? each = null, Func<string>? why = null)
        {
            var seen = new HashSet<CellCoord>();
            for (var i = 0; i < 1200 && at() != goal; i++) { world.Frames(1); if (at() is { } cell) seen.Add(cell); each?.Invoke(i); }
            Assert.AreEqual(goal, at(), why?.Invoke());
            return seen;
        }
        HashSet<CellCoord> Hero(CellCoord goal, Action<int>? each = null)
        {
            Assert.AreEqual(HeroRequestOutcome.Done, world.Actions.Requests.Apply(new WalkRequest(world.Chart.ToChart(new(goal.X, goal.Y)), false)).Outcome);
            var seen = Walked(goal, () => world.HeroCell, each, () => $"run {world.Actions.Runs.WalkRun?.Top} route {world.Actions.FollowedRoute?.Status} {world.Actions.FollowedRoute?.StopReason} life {world.Session.QueryHeroLife()?.Status} combat {world.Session.QueryCombatMode(SessionCombatant.Hero)} round {world.Session.QueryCombatRound() is not null}");
            world.WaitUntil(() => world.Actions.Runs.WalkRun is null, 200);
            return seen;
        }
        // A straight open way of eight tiles with open ground around it.
        var (from, step) = OpenWay(world);
        CellCoord On(int n) => new(from.X + step.X * n, from.Y + step.Y * n);
        Assert.IsTrue(world.Actions.Place(from));
        world.Frames(1);
        var straight = Hero(On(8));
        CollectionAssert.IsSubsetOf(Enumerable.Range(1, 8).Select(On).ToArray(), straight.ToArray(), "the way is straight without a wall");
        Hero(from);

        var run = Raise(On(4));
        world.Frames(2);
        var pieces = Pieces();
        Console.WriteLine($"spell {spell} pieces {string.Join(" ", pieces.Select(p => $"{p.Cell.X - from.X},{p.Cell.Y - from.Y}"))} step {step}");
        Assert.IsTrue(pieces.Length >= 3 && pieces.Any(p => p.Cell == On(4)), "the wall stands across the way");
        bool Touches(IEnumerable<CellCoord> cells) => cells.Any(c => Pieces().Any(p => p.Cell == c));
        Assert.AreEqual(!blocks, Touches(Hero(On(8))), "the hero");
        Hero(from);

        world.SaveAndLoad();
        world.StartAi();
        world.Frames(5);
        Assert.AreEqual(pieces.Length, Pieces().Length, "the wall stands after a load");
        Assert.AreEqual(!blocks, Touches(Hero(On(8))), "the hero after a load");
        Hero(from);

        // A peaceful NPC of the map, stood beside the hero (one that attacks it goes back to its place).
        string? npc = null;
        foreach (var holder in world.Session.QueryMapInventory(map)!.Holders.Where(h => h.Kind == SessionHolderKind.Npc && !h.Dead && world.Session.QueryCompanion(h.Entity).Standing == CompanionStanding.Free))
        {
            if (world.Ai.Tile(holder.Entity) is not { } home) continue;
            world.Ai.PlaceTeleported(holder.Entity, On(1));
            world.Frames(30);
            if (world.Ai.Tile(holder.Entity) == On(1) && !world.Session.QueryCombatMode(SessionCombatant.Critter(holder.Entity))) { npc = holder.Entity; break; }
            world.Ai.PlaceTeleported(holder.Entity, home);
        }
        Assert.IsNotNull(npc, "a peaceful NPC");
        // Its own routine may take the walk over on the way: it is ordered again, as a script would.
        var orders = new List<string>();
        void Order() { orders.Add(world.Ai.OrderWalk(npc, On(7)) + " at " + world.Ai.Tile(npc) + " " + world.Ai.TraceOf(npc)?.Step); }
        Order();
        var walked = Walked(On(7), () => world.Ai.Tile(npc), i => { if (i % 40 == 39) Order(); }, () => string.Join("; ", orders.Take(12)));
        Assert.AreEqual(!blocks, Touches(walked), "the NPC");
        world.Ai.PlaceTeleported(npc, new(from.X + step.X * 8 + step.Y * 4, from.Y + step.Y * 8 + step.X * 4));

        var ends = world.SpellCaster.Act(new(SessionSpellRunActionKind.Interrupt, run));
        Assert.AreEqual(GameSessionDisposition.Changed, ends.Disposition);
        world.Frames(3);
        Assert.AreEqual(0, Pieces().Length, "the spell's end destroys the pieces");
        CollectionAssert.IsSubsetOf(Enumerable.Range(1, 8).Select(On).ToArray(), Hero(On(8)).ToArray(), "the way is free again");
        Hero(from);
        if (!blocks) return;

        // Raised three tiles ahead of a walk under way.
        foreach (var mode in new[] { RuleMode.Original, RuleMode.Steamwoven })
        {
            world.UseRules(mode);
            var late = -1;
            var seen = Hero(On(8), _ => { if (late < 0 && world.HeroCell == On(1)) late = Raise(On(4)); });
            Assert.IsTrue(late >= 0 && Pieces().Any(p => p.Cell == On(4)), $"{mode}: the wall came on the way");
            Assert.AreEqual(mode == RuleMode.Original, Touches(seen), $"{mode}: {string.Join(" ", seen.Select(c => $"{c.X - from.X},{c.Y - from.Y}"))}");
            world.SpellCaster.Act(new(SessionSpellRunActionKind.Interrupt, late));
            world.Frames(3);
            Assert.AreEqual(0, Pieces().Length);
            Hero(from);
        }
    }

    // The first cell near the arrival with nine open tiles in a row along an axis and four open tiles to both sides of each.
    internal static (CellCoord From, CellCoord Step) OpenWay(QuestWorld world)
    {
        var grid = (AreaGridSession)world.Hero.Session!;
        var source = new AreaRouteSource(grid.Snapshot, grid.Chart, grid.Occupancy);
        bool Open(CellCoord cell)
        {
            var chart = grid.Chart.ToChart(new(cell.X, cell.Y));
            return source.Contains(chart) && Enum.GetValues<NeighborDirection>().All(d => source.Contains(Arcanum.Simulation.Navigation.RoutePlanner.Neighbor(chart, d)) && source.Assess(chart, d) == Arcanum.Simulation.Navigation.RouteStepVerdict.Open);
        }
        for (var r = 0; r <= 60; r++)
            for (var x = -r; x <= r; x++)
                for (var y = -r; y <= r; y++)
                {
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) != r) continue;
                    var from = new CellCoord(CrashSite.X + x, CrashSite.Y + y);
                    foreach (var step in new[] { new CellCoord(1, 0), new CellCoord(0, 1) })
                        if (Enumerable.Range(0, 9).All(n => Enumerable.Range(-4, 9).All(w => Open(new(from.X + step.X * n + step.Y * w, from.Y + step.Y * n + step.X * w))))) return (from, step);
                }
        throw new AssertFailedException("no open ground near the arrival");
    }
}
