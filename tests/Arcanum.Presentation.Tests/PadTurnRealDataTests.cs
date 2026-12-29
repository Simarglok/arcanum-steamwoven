using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in (<c>DAT_ROOT</c>, the game folder): the plan of a turn (<see cref="PadTurn"/>) against what a round of Shrouded Hills charges, from both sides of its doors, across the ground beside them and against its people,
/// with the bare hand and with a bow lent to the hero. The people's own turns are held.
/// </summary>
[TestClass]
public sealed class PadTurnRealDataTests
{
    private static readonly CellCoord Town = new(90226, 84176);

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Original, true)]
    public void The_round_charges_what_the_plan_said(RuleMode rules, bool fast)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        using var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, Town);
        world.Session.SelectRules(rules);
        var round = world.StartRound();
        world.StartKnockdown();
        world.NpcsAct = false;
        world.StartAi();
        world.Frames(3);
        var grid = (AreaGridSession)world.Hero.Session!;
        grid.CrittersPass = () => false; // as the client in combat mode
        world.Actions.FastTurnBased = fast;
        round.ToggleTurnBased();
        round.ToggleCombatMode();
        var plan = new PadTurn(world.Actions, world.Actions.Adapter, (IHeroStrikeLive)world.HeroPorts);
        var ends = new Dictionary<PadTurnEnd, int>();

        bool Turn() => world.Session.QueryCombatRound() is { Actor.IsHero: true };
        // A fresh turn of the hero on the cell; false when he cannot stand there.
        bool Stand(CellCoord cell)
        {
            var session = world.Session;
            session.Heal(session.Version, SessionLifeTarget.Hero, new LifeHeal { Full = true, Fatigue = 1000 });
            if (!world.Actions.Place(cell)) return false;
            if (Turn()) round.EndSubturn();
            for (var i = 0; i < 100 && !(Turn() && round.HeroIdle); i++) world.Frames(1);
            Assert.IsTrue(Turn() && round.HeroIdle && world.HeroCell == cell, $"his turn on {cell}: {world.TurnBasedNotice} {world.CombatModeNotice}");
            world.Ai.ObserveRound();
            return true;
        }
        void Compare(PadTurnPlan told, Action order, string what)
        {
            var (start, charged, starts) = (world.HeroCell, world.Charges.Count, world.Session.QueryCombatSubturnStarts());
            order();
            // The order runs until the hero stands with nothing under way, or his turn is over.
            for (int still = 0, i = 0; still < 4; i++)
            {
                Assert.IsTrue(i < 1500, $"the order ends: {what}");
                world.Frames(1);
                still = grid.State.Phase == MovementPhase.Settled && round.HeroIdle && world.HeroAttack is null ? still + 1 : 0;
            }
            var charges = world.Charges.Skip(charged).ToArray();
            var at = told.Walked == 0 ? start : HeroAdapter.WorldTile(grid, told.Way[told.Walked - 1]);
            what = $"{what}: {told}, from {start} by {string.Join(' ', told.Way.Select(c => HeroAdapter.WorldTile(grid, c)))}; charged {string.Join(' ', charges)}, at {world.HeroCell}, {world.TurnBasedNotice}";
            Assert.AreEqual(at, world.HeroCell, "the place, " + what);
            var paid = charges.Where(c => c.Charge != AreaHeroCharge.Refused).ToArray();
            if (told.Payment == ActionPointChargeKind.Paid) Assert.AreEqual(told.Points - told.Left, paid.Sum(c => c.Cost), "the points, " + what);
            // The row of Original's fast walk pays the cell that stops it too.
            var stopped = told.End == PadTurnEnd.Blocked && told.Payment == ActionPointChargeKind.Paid && told.Points - told.Left > told.WayCost ? 1 : 0;
            Assert.AreEqual(told.Walked + stopped + (told.End == PadTurnEnd.Strikes ? 1 : 0), paid.Length + Free(told, start), "the payments, " + what);
            Assert.AreEqual(told.ExertsAt is not null, paid.Any(c => c.Charge == AreaHeroCharge.Overexerted), "fatigue for points, " + what);
            if (told.Left > 0) Assert.AreEqual(starts, world.Session.QueryCombatSubturnStarts(), "his turn goes on, " + what);
            ends[told.End] = ends.GetValueOrDefault(told.End) + 1;
        }
        // Under Original a window is jumped for nothing by an ordinary step.
        int Free(PadTurnPlan told, CellCoord start)
        {
            if (rules != RuleMode.Original || fast) return 0;
            var from = grid.Chart.ToChart(new(start.X, start.Y));
            var free = 0;
            foreach (var to in told.Way.Take(told.Walked))
            {
                if (grid.JumpsWindow(from, to, Arcanum.Simulation.Navigation.RoutePlanner.Toward(from, to))) free++;
                from = to;
            }
            return free;
        }

        var town = world.Area.Snapshot.Objects.Where(o => o is { WorldX: not null, WorldY: not null }).Select(o => (Row: o, Cell: new CellCoord(checked((int)o.WorldX!.Value), checked((int)o.WorldY!.Value))))
            .Where(o => Math.Max(Math.Abs(o.Cell.X - Town.X), Math.Abs(o.Cell.Y - Town.Y)) <= 45).ToArray();
        world.Actions.UseGait(MovementGait.Walk);
        var walks = 0;
        foreach (var door in town.Where(o => o.Row.Type == 1).OrderBy(o => o.Row.Key.SourceIndex).Take(14))
            foreach (var (dx, dy, tx, ty) in new[] { (-2, 0, 2, 0), (0, -2, 0, 3), (1, 1, -3, -2) })
            {
                var goal = grid.Chart.ToChart(new(door.Cell.X + tx, door.Cell.Y + ty));
                if (!grid.Snapshot.IsAdmitted(grid.Chart.ToWorld(goal)) || !Stand(new(door.Cell.X + dx, door.Cell.Y + dy))) continue;
                Compare(plan.Walk(goal, run: false)!, () => world.PressCell(HeroAdapter.WorldTile(grid, goal)), $"{rules} door {door.Cell} to {tx},{ty}");
                walks++;
            }
        Assert.IsTrue(walks > 20 && ends.GetValueOrDefault(PadTurnEnd.Arrives) > 5, $"walks: {string.Join(' ', ends)}");

        // The attack runs; slow steps keep the kit's body less than half a step behind its goals.
        world.Actions.UseGait(MovementGait.Run);
        var stride = new GaitStride(20, 20, 40, 20, 40);
        world.Hero.AreaGaitTiming = grid.Timing = new(stride, stride, GaitTiming.BaseSpeed);
        foreach (var bow in new[] { false, true })
        {
            if (bow && world.Session.QueryEquipment().Worn.All(w => w.Slot != Arcanum.Simulation.Equipment.EquipmentSlot.Weapon)) break;
            if (bow) QuestScenarioHeroShotRealDataTests.LendBow(world);
            var blows = 0;
            foreach (var (row, cell) in town.Where(o => o.Row.Type == 16).OrderBy(o => o.Row.Key.SourceIndex))
            {
                if (blows == 6) break;
                if (world.Combat.Target(world.Session, world.MapNumber, row.Key) is not { Dead: false, Follower: false, Build.Combat: not null } foe || world.Removed(foe.Entity)) continue;
                var at = world.CellOf(foe.Entity) ?? cell;
                foreach (var away in bow ? new[] { 12 } : [2, 5])
                    if (grid.Snapshot.IsAdmitted(new(at.X - away, at.Y)) && Stand(new(at.X - away, at.Y)))
                    {
                        Compare(plan.Strike(row.Key)!, () => world.AttackCritter(foe), $"{rules} bow={bow} foe {foe.Entity} at {at} from {away}");
                        blows++;
                    }
            }
            Assert.IsTrue(blows > 0, "a foe");
        }
        Assert.IsTrue(ends.ContainsKey(PadTurnEnd.Strikes), string.Join(' ', ends));
        Console.WriteLine($"{rules} fast={fast}: {string.Join(' ', ends)}");
        // How long the reach takes over real ground.
        Stand(Town);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var reach = plan.Reach()!;
        Console.WriteLine($"reach {reach.Walking.Count} walking, {reach.Running.Count} running in {watch.Elapsed.TotalMilliseconds:0.0} ms at {world.Session.QueryCombatRound()!.ActionPoints} points");
    }
}
