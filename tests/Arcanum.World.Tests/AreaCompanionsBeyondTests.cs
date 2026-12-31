using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>A follower a script sends alone to a place of the map outside the loaded window (ledger STF2, CX9): the session has it there, the group no body, and the catch-up brings it back to the hero.</summary>
[TestClass]
public sealed class AreaCompanionsBeyondTests
{
    private static readonly SessionMapId Map = new(1);
    private static readonly CellCoord Far = new(5000, 6000);

    private sealed class World : IDisposable
    {
        private readonly AreaStepSnapshot _steps;
        private readonly AreaCompanionTemplate _template;
        private readonly AreaGridSession _pc;
        private int _quarters;

        public World(RuleMode mode)
        {
            (_steps, _template) = AreaCompanionTests.SyntheticGround();
            Session.SelectRules(mode);
            Assert.AreEqual(GameSessionDisposition.Changed, Session.ForceJoinParty(Session.Version, Entity).Disposition);
            _pc = new(_steps, SimulationTime.At(0), StepDuration.Of(1));
            Bodies = new(new AreaBodyStrideTests.Live());
            Bind();
        }

        public GameSessionOwner Session { get; } = ConversationSessionFixture.Create();
        public AreaCompanionBodies Bodies { get; }
        public string Entity => _template.Entity;
        public CellCoord Hero => AreaChart.Exterior.ToWorld(_pc.State.CommittedCell) is var at ? new((int)at.X, (int)at.Y) : default;
        public CellCoord? Stands => AreaCompanionPlacement.StandingCell(Session, Map, Entity);
        public AreaCompanionGroup Group => Bodies.Group!;
        public void Bind() => Bodies.Bind([_template], Session, _pc, Map, null);

        /// <summary>One frame of a quarter second, as the hosts make it: the group is built again when asked, then driven. True when it was built again.</summary>
        public bool Frame(out IReadOnlyList<(AreaCompanion Companion, AreaStepCell Cell)> entered)
        {
            var now = SimulationTime.At(++_quarters, 4);
            _pc.Advance(now, []);
            var again = Bodies.RosterChanged(Session, _pc.State, now);
            if (again) { Group.Record(Session); Bind(); }
            entered = Bodies.Drive(Session, _pc.State, now, AreaChart.Exterior, null, null)!.Driven.Entered;
            return again;
        }

        public void Send()
        {
            Assert.IsTrue(new AreaAiFollowers(Group, () => Group, AreaChart.Exterior).SendBeyond(Session, Entity, Far));
            Group.Record(Session);
            Assert.AreEqual(Far, Stands, "a record of the old group leaves the place alone");
            Bind();
            Assert.AreEqual(0, Group.Companions.Count, "no body of it here");
            CollectionAssert.AreEqual(new[] { _template.Key }, Group.Absent.ToArray(), "nor is its map row, whose cell this window has, a body");
        }

        public void Dispose() => Session.Dispose();
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven)]
    [DataRow(RuleMode.Original)]
    public void One_who_was_sent_away_is_stood_on_the_heros_tile_as_one_left_behind_is(RuleMode mode)
    {
        using var world = new World(mode);
        for (var i = 0; i < 8; i++) world.Frame(out _);
        world.Send();
        Assert.IsTrue(world.Session.QueryCompanion(world.Entity).LedByPc, "still the hero's");
        var frames = 1;
        IReadOnlyList<(AreaCompanion Companion, AreaStepCell Cell)> entered;
        while (!world.Frame(out entered)) { Assert.AreEqual(Far, world.Stands); Assert.IsTrue(++frames <= 21, "within the longest delay of a pass, 5 seconds"); }
        if (mode == RuleMode.Steamwoven) Assert.AreEqual(1, frames); else Assert.IsTrue(frames > 1, "Original waits for its AI pass");
        Assert.AreEqual(world.Hero, world.Stands);
        Assert.AreEqual(1, world.Group.Companions.Count, "with a body again");
        Assert.AreEqual((world.Entity, new AreaStepCell(world.Hero.X, world.Hero.Y)), entered.Select(e => (e.Companion.Entity, e.Cell)).First(), "the move tells the tile it ends on");
        Assert.IsFalse(world.Frame(out _), "once");
    }

    [TestMethod]
    public void A_pass_that_is_not_known_after_a_load_comes_within_five_seconds()
    {
        using var world = new World(RuleMode.Original);
        world.Send();
        var frames = 1;
        while (!world.Frame(out _)) Assert.IsTrue(++frames <= 30);
        Assert.AreEqual(21, frames, "5 seconds from the first frame that looks, in quarters");
    }

    [TestMethod]
    public void One_who_waits_stays_where_he_was_sent()
    {
        using var world = new World(RuleMode.Steamwoven);
        world.Send();
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.WaitParty(world.Session.Version, world.Entity).Disposition);
        for (var i = 0; i < 40; i++) Assert.IsFalse(world.Frame(out _));
        Assert.AreEqual(Far, world.Stands, "who waits is not caught up");
        CollectionAssert.AreEqual(world.Group.Absent.ToArray(), world.Group.HeldRows(world.Session).ToArray(), "his row is none of the AI host's");
        Assert.AreEqual(GameSessionDisposition.Changed, world.Session.LeaveParty(world.Session.Version, world.Entity, new PartyLeave(Force: true)).Disposition);
        Assert.AreEqual(1, world.Group.Absent.Count, "the group is not built again yet");
        Assert.AreEqual(0, world.Group.HeldRows(world.Session).Count, "but the AI host, asked before that, gets his row back");
        world.Bind();
        Assert.AreEqual(0, world.Group.Absent.Count, "one the hero leads no more is the AI host's, who has him where he stands");
    }

    [TestMethod]
    public void The_hero_who_leaves_takes_one_beyond_the_window_along()
    {
        using var world = new World(RuleMode.Original);
        world.Send();
        var found = AreaLedMapNpcs.Bodyless(world.Session, Map, [world.Entity], _ => false, _ => null, _ => null).Single();
        Assert.AreEqual((world.Entity, Map), (found.Entity, found.Home), "the map has no row of it in the window; its stored cell was recorded with its place");
    }
}
