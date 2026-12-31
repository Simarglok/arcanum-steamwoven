using Arcanum.Data.Area;
using Arcanum.Presentation.Scenario;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>Opt-in (<c>DAT_ROOT</c>): the hero's ordinary click on a container beside it with a wall between (0x425840, ledger R6350). Ids and cells only.</summary>
[TestClass]
public sealed class QuestScenarioReachThroughWallRealDataTests
{
    // The way round leads through a window whose far tile is beside the container: in Original that jump ends the order (ledger R6303-4), so the hero opens it at the second click.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, 2)]
    [DataRow(RuleMode.Steamwoven, 1)]
    public void A_click_on_a_container_behind_a_wall_leads_the_hero_round_to_it(RuleMode rules, int clicks)
    {
        if (Open(rules, new(1179, 1464), new(75482, 93726), new(75481, 93725)) is not { } opened) return;
        using var world = opened.World;
        for (var click = 1; click <= clicks; click++)
        {
            Assert.AreEqual(0, Opened(opened), $"before click {click}");
            world.ClickContainer(opened.Container);
            world.Frames(300);
            Assert.AreEqual(new CellCoord(75482, 93727), world.HeroCell, "the cell behind the window");
        }
        Assert.AreEqual(1, Opened(opened), "the container opened");
        Assert.IsTrue(world.Actions.Adapter.StepTowardClear(opened.Container.Entity));
    }

    // The container stands in a locked house and the hero outside, beside its wall or some tiles off: he walks up to the wall and the order ends (ledger R6276-2).
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, 102701, 116853)]
    [DataRow(RuleMode.Steamwoven, 102701, 116853)]
    [DataRow(RuleMode.Original, 102701, 116847)]
    [DataRow(RuleMode.Steamwoven, 102701, 116847)]
    public void A_click_from_outside_a_locked_house_does_not_open_a_container_in_it(RuleMode rules, int x, int y)
    {
        if (Open(rules, new(1604, 1824), new(102700, 116854), new(x, y)) is not { } opened) return;
        using var world = opened.World;
        world.ClickContainer(opened.Container);
        world.Frames(300);
        Assert.AreEqual((0, 1), (Opened(opened), AiExecutorRules.Distance(world.HeroCell, new(102700, 116854))), $"{world.HeroCell}");
        Assert.IsNull(world.Actions.Runs.UseRun, "the order ended");
    }

    // The skill goal 33 and the item goal 39 from the same cell, beside the container with the wall between. The clicks count as those of the container above.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, false, 2)]
    [DataRow(RuleMode.Steamwoven, false, 1)]
    [DataRow(RuleMode.Original, true, 2)]
    [DataRow(RuleMode.Steamwoven, true, 1)]
    public void Lockpicks_and_an_item_used_on_a_container_behind_a_wall_lead_the_hero_round_to_it(RuleMode rules, bool item, int orders)
    {
        if (Open(rules, new(1179, 1464), new(75482, 93726), new(75481, 93725)) is not { } opened) return;
        using var world = opened.World;
        for (var order = 1; order <= orders; order++)
        {
            var done = Order(opened, item);
            Assert.IsFalse(done(), $"before order {order}");
            world.Frames(300);
            Assert.AreEqual(new CellCoord(75482, 93727), world.HeroCell, $"the cell behind the window, order {order}");
            Assert.AreEqual(order == orders, done(), $"made by order {order}");
            if (item && order < orders) StringAssert.Contains(world.ItemAim.Last, "behind the window", "the end is told");
        }
    }

    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original, false)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Steamwoven, true)]
    public void Lockpicks_and_an_item_do_nothing_to_a_container_in_a_locked_house_from_outside(RuleMode rules, bool item)
    {
        if (Open(rules, new(1604, 1824), new(102700, 116854), new(102701, 116853)) is not { } opened) return;
        using var world = opened.World;
        var done = Order(opened, item);
        world.Frames(300);
        Assert.AreEqual((false, 1), (done(), AiExecutorRules.Distance(world.HeroCell, new(102700, 116854))), $"{world.HeroCell}");
        Assert.IsTrue(world.Actions.Runs.SkillRun is null && world.Actions.Runs.ItemUseRun is null, "the order ended");
    }

    // The door is the target itself: it never stands in its own way, in Steamwoven too.
    [TestMethod, TestCategory("RealData")]
    [DataRow(RuleMode.Original)]
    [DataRow(RuleMode.Steamwoven)]
    public void A_locked_door_is_picked_from_outside_without_a_step(RuleMode rules)
    {
        if (Open(rules, new(1604, 1824), new(102700, 116854), new(102701, 116853)) is not { } opened) return;
        using var world = opened.World;
        var source = world.Actions.RouteSource((AreaGridSession)world.Hero.Session!);
        var found = world.Portals.All.Where(p => p.Art.Door && world.Portals.OpenRefusal(world.Session, p) == AreaPortalUse.Locked)
            .SelectMany(p => Enumerable.Range(0, 9).Select(i => (Door: p, At: new CellCoord((int)p.Cell.X + i % 3 - 1, (int)p.Cell.Y + i / 3 - 1))))
            .Where(c => world.Chart.ToChart(new(c.At.X, c.At.Y)) is var from && world.Chart.ToChart(new(c.Door.Cell.X, c.Door.Cell.Y)) is var to && source.Contains(from)
                && source.RangeStepClear(from, to, passesDoors: true, blockedGround: true) && !source.RangeStepClear(from, to, passesDoors: false, blockedGround: true)).ToArray();
        Assert.AreNotEqual(0, found.Length, "a cell with the locked door between");
        var (door, at) = found.First(c => world.Actions.Place(c.At));
        world.Frames(2);
        var picks = world.Give(Lockpicks);
        Assert.AreEqual(HeroRequestOutcome.Done, world.Actions.Requests.Apply(new LockpickRequest(door.Entity, picks)).Outcome);
        world.Frames(60);
        Assert.AreEqual((at, door.Entity), (world.HeroCell, world.LockpickAsked?.Target));
    }

    private const int Lockpicks = 15101;

    // Asks for the lock pick or the item's use on the container; the answer tells whether it was made.
    private static Func<bool> Order((QuestWorld World, AreaInventoryTarget Container) opened, bool item)
    {
        var world = opened.World;
        var thing = world.Give(Lockpicks);
        world.ItemAim.ForgetLast();
        var target = item ? world.AimLive.CastMap!.IdOf(opened.Container.Row.Key)! : "inv:kit:" + opened.Container.Entity;
        // The kit's hero knows a container of the lock pick by a registered cell.
        if (!item) world.TargetCells[target] = new(checked((int)opened.Container.Row.WorldX!.Value), checked((int)opened.Container.Row.WorldY!.Value));
        Assert.AreEqual(HeroRequestOutcome.Done, world.Actions.Requests.Apply(item ? new UseItemRequest(thing, target, Ctrl: false, Shift: false) : new LockpickRequest(target, thing)).Outcome);
        Assert.IsNotNull(item ? world.Actions.Runs.ItemUseRun : world.Actions.Runs.SkillRun, "the hero holds the order");
        return () => item ? world.AimLive.LastUse is not null : world.LockpickAsked is not null;
    }

    private static int Opened((QuestWorld World, AreaInventoryTarget Container) opened) => opened.World.Log.Of("container-open").Count(e => e.Subject == opened.Container.Entity);

    private static (QuestWorld World, AreaInventoryTarget Container)? Open(RuleMode rules, AreaSectorCoordinate sector, CellCoord at, CellCoord stand)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return null; }
        var world = QuestWorld.Open(root, QuestScenarioWindowWalkRealDataTests.Map, default, sector: sector);
        world.UseRules(rules);
        world.StartAi();
        world.Frames(10);
        var container = world.Containers().Single(c => c.Row.WorldX == at.X && c.Row.WorldY == at.Y);
        Assert.IsTrue(world.Actions.Place(stand), "the hero's cell");
        world.Frames(2);
        return (world, container);
    }
}
