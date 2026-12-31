using Arcanum.Data.Area;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Locks;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Party;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-4308: the parts ARC-SCRIPT-4298 lifted from the viewer into Arcanum.World had only the smoke stages behind them. Their branches, over invented portals and the strict owner fixture's companion
/// (its scenery body at (5,1) stands in for Virgil, as in <see cref="AreaCompanionLoyaltyTests"/>); no original data.
/// </summary>
[TestClass]
public sealed class AreaLiftedPartsTests
{
    private const string DoorA = "oid:door-a", DoorB = "oid:door-b", Walker = "oid:walker";

    // ---- AreaPortalSteps: the doors a walker's steps cross ----

    private static AreaPortal Portal(string entity, long x, int flags = 0)
    {
        var key = new AreaObjectKey(new string('a', 64), 1, AreaSourceKind.Static, null, 0, x, new string('b', 64), 1);
        return new(key, entity, new(x, 5), new(OpenableKind.Portal, flags, 0, 0), new(true, 2, 7), 10, false, []);
    }

    private static AreaStepAssessment Crossing(CardinalTraversalDisposition? disposition, params AreaObjectKey[] portals)
    {
        var context = new CardinalTraversalContext("TEST_CONTEXT", 15, 2, 0, 0, false, false, CardinalTraversalActorState.OrdinaryGround, 0);
        var request = new AreaStepRequest("TEST_PROFILE", "e", 1, new(1, 1), new(2, 1), CardinalTraversalDirection.XPlus, context);
        var identity = new AreaStepInputIdentity(AreaStepInputKind.Structural, "TEST_PROFILE", [], "e");
        return new AreaStepAssessment(request, identity, 1, disposition is null ? CardinalTraversalCoverage.Unsupported : CardinalTraversalCoverage.Supported, disposition,
            "TEST", null, [], [], portals: portals);
    }

    private static GridAdvance Advance(params AreaGridStepEvidence[] evidence) => new(null!, []) { AreaEvidence = evidence };

    private sealed class Doors : IDisposable
    {
        public GameSessionOwner Session { get; } = ConversationSessionFixture.Create();
        public AreaPortals Portals { get; }
        public AreaDoorHost Host { get; }
        public List<string> Trap { get; } = [];
        public bool Stops;
        public Doors()
        {
            Portals = AreaPortals.Of(new(1), [Portal(DoorA, 10), Portal(DoorB, 20)]);
            Host = new AreaDoorHost(Session, Portals, () => [], (_, _) => { }) { OpenerScript = (opener, portal) => { Trap.Add(opener + ">" + portal.Entity); return Stops; } };
        }
        public AreaPortal A => Portals.All.Single(p => p.Entity == DoorA);
        public AreaPortal B => Portals.All.Single(p => p.Entity == DoorB);
        public void Dispose() => Session.Dispose();
    }

    [TestMethod]
    public void OpenCrossed_starts_the_run_of_each_closed_door_an_open_step_crosses_and_skips_the_other_steps()
    {
        using var d = new Doors();
        var open = new AreaGridStepEvidence(default, Crossing(CardinalTraversalDisposition.Open, d.A.Key, d.B.Key));
        var blocked = new AreaGridStepEvidence(default, Crossing(CardinalTraversalDisposition.Blocked, d.A.Key));
        var none = new AreaGridStepEvidence(default, Crossing(CardinalTraversalDisposition.Open));

        Assert.AreEqual(0, AreaPortalSteps.OpenCrossed(d.Portals, d.Session, d.Host, Advance(blocked, none)).Count, "a blocked step and a step with no door open nothing");
        Assert.AreEqual(0, d.Portals.Frame(d.Session, d.A));
        var opened = AreaPortalSteps.OpenCrossed(d.Portals, d.Session, d.Host, Advance(blocked, open));
        CollectionAssert.AreEqual(new[] { DoorA, DoorB }, opened.Select(o => o.Portal.Entity).ToArray(), "in the order the step lists them");
        Assert.IsTrue(opened.All(o => o.Started), "the door's own run started");
        Assert.IsTrue(d.Host.DoorBusy(DoorA) && d.Host.DoorBusy(DoorB));
    }

    [TestMethod]
    public void OpenCrossed_takes_the_live_verdict_over_the_assessment_and_lists_a_door_that_is_already_open_never()
    {
        using var d = new Doors();
        var assessment = Crossing(CardinalTraversalDisposition.Open, d.A.Key);
        // A live overlay that blocked the step (a critter on the tile) opens no door.
        var live = new AreaGridStepEvidence(default, assessment) { Live = new AreaStepVerdict(CardinalTraversalCoverage.Supported, CardinalTraversalDisposition.Blocked, "LIVE", true) };
        Assert.AreEqual(0, AreaPortalSteps.OpenCrossed(d.Portals, d.Session, d.Host, Advance(live)).Count);
        // An open door is not closed any more: the step lists none.
        Assert.IsTrue(d.Host.OpenNow(d.A));
        Assert.AreEqual(0, AreaPortalSteps.OpenCrossed(d.Portals, d.Session, d.Host, Advance(new AreaGridStepEvidence(default, assessment))).Count);
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Steamwoven, false)]
    [DataRow(RuleMode.Original, true)]
    [DataRow(RuleMode.Original, false)]
    public void A_smashed_or_destroyed_leaf_is_no_shut_door_and_the_next_one_is_used(RuleMode rules, bool destroyed)
    {
        using var d = new Doors();
        d.Session.SelectRules(rules);
        var hit = d.Session.DamageObject(d.Session.Version, new(d.Portals.Map, DoorA, new() { Kind = DamageableObjectKind.Portal, Points = 6, Material = ObjectMaterial.Cloth, Window = !destroyed, Openable = d.A.Baseline }), 6);
        Assert.AreEqual(destroyed ? ObjectBreak.Destroyed : ObjectBreak.WindowBusted, hit.Hit?.Break);
        var step = Crossing(CardinalTraversalDisposition.Open, d.A.Key, d.B.Key);
        Assert.AreEqual(DoorB, d.Host.FirstShut(step, Walker)?.Entity);
        var opened = AreaPortalSteps.OpenCrossed(d.Portals, d.Session, d.Host, Advance(new AreaGridStepEvidence(default, step)), "oid:other");
        CollectionAssert.AreEqual(new[] { DoorB }, opened.Select(o => o.Portal.Entity).ToArray());
        Assert.AreEqual(0, d.Portals.Frame(d.Session, d.A), "the frame of a door that is gone is not written");
    }

    private sealed class AnyStart : IGoalStartPorts
    {
        public bool GatePasses(GoalStartRequest request) => true;
        public bool Loading => false;
        public bool IsDestroyed(string owner) => false;
    }

    [TestMethod]
    public void OpenCrossed_opens_a_door_at_once_when_the_table_refuses_its_run()
    {
        using var d = new Doors();
        // Every place of the goal table is taken: the actor must not cross a shut portal, so the door opens at once and the run is reported as not started.
        var taken = 0;
        while (taken < 10_000 && d.Session.StartGoal(new GoalStartRequest("oid:other" + taken, GoalStarters.Generic, new GoalFrame(GoalType.AnimateDoorOpen, "oid:x")), new AnyStart()).Started) taken++;
        Assert.IsTrue(taken is > 0 and < 10_000, "the premise: the table is full");
        var opened = AreaPortalSteps.OpenCrossed(d.Portals, d.Session, d.Host, Advance(new AreaGridStepEvidence(default, Crossing(CardinalTraversalDisposition.Open, d.A.Key))));
        Assert.AreEqual((DoorA, false), (opened.Single().Portal.Entity, opened.Single().Started));
        Assert.AreEqual(d.A.OpenFrame, d.Portals.Frame(d.Session, d.A), "the refused door stands open");
        Assert.ThrowsExactly<ArgumentNullException>(() => AreaPortalSteps.OpenCrossed(null!, d.Session, d.Host, Advance()));
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, false)]
    public void OpenForFollower_uses_the_first_leaf_alone_and_a_refusing_use_leaves_both_shut(RuleMode rules, bool otherOpens)
    {
        using var d = new Doors();
        d.Session.SelectRules(rules);
        var step = Crossing(CardinalTraversalDisposition.Open, d.A.Key, d.B.Key);

        d.Stops = true;
        var refused = AreaPortalSteps.OpenForFollower(d.Portals, d.Session, d.Host, Walker, step);
        Assert.IsFalse(refused.Allowed);
        Assert.AreEqual(0, refused.Opened.Count);
        CollectionAssert.AreEqual(new[] { Walker + ">" + DoorA }, d.Trap);
        Assert.AreEqual((0, 0), (d.Portals.Frame(d.Session, d.A), d.Portals.Frame(d.Session, d.B)), "nothing opened");
        Assert.IsFalse(d.Host.DoorBusy(DoorA));

        d.Stops = false; d.Trap.Clear();
        var allowed = AreaPortalSteps.OpenForFollower(d.Portals, d.Session, d.Host, Walker, step);
        Assert.IsTrue(allowed.Allowed);
        CollectionAssert.AreEqual(otherOpens ? new[] { DoorA, DoorB } : [DoorA], allowed.Opened.Select(o => o.Portal.Entity).ToArray());
        Assert.IsTrue(allowed.Opened.All(o => o.Started));
        CollectionAssert.AreEqual(new[] { Walker + ">" + DoorA }, d.Trap, "one use, one trap meeting");
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, true)]
    [DataRow(RuleMode.Original, false)]
    public void OpenForFollower_leaves_a_busy_door_to_its_run_and_lists_none_for_a_step_without_doors(RuleMode rules, bool otherOpens)
    {
        using var d = new Doors();
        d.Session.SelectRules(rules);
        var step = Crossing(CardinalTraversalDisposition.Open, d.A.Key, d.B.Key);
        Assert.IsTrue(d.Host.Open(d.A, "oid:other"), "door A is already running");
        var result = AreaPortalSteps.OpenForFollower(d.Portals, d.Session, d.Host, Walker, step);
        Assert.IsTrue(result.Allowed);
        CollectionAssert.AreEqual(otherOpens ? new[] { DoorB } : [], result.Opened.Select(o => o.Portal.Entity).ToArray());
        Assert.AreEqual(0, d.Trap.Count, "the first shut leaf has a run, so none is used");
        // No door on the step: allowed, nothing opened.
        var none = AreaPortalSteps.OpenForFollower(d.Portals, d.Session, d.Host, Walker, Crossing(CardinalTraversalDisposition.Open));
        Assert.AreEqual((true, 0), (none.Allowed, none.Opened.Count));
        Assert.ThrowsExactly<ArgumentNullException>(() => AreaPortalSteps.OpenForFollower(d.Portals, null!, d.Host, Walker, step));
    }

    [TestMethod]
    [DataRow(RuleMode.Steamwoven, 2)]
    [DataRow(RuleMode.Original, 1)]
    public void A_body_without_door_goals_opens_one_leaf_in_Original_and_both_in_Steamwoven(RuleMode rules, int opens)
    {
        using var d = new Doors();
        d.Session.SelectRules(rules);
        var step = Crossing(CardinalTraversalDisposition.Open, d.A.Key, d.B.Key);
        Assert.AreEqual(opens, AreaPortalSteps.OpenRest(d.Portals, d.Session, d.Host, step, Walker).Count);
        Assert.AreEqual(0, AreaPortalSteps.OpenRest(d.Portals, d.Session, d.Host, step, Walker).Count, "nothing is left to open");
        Assert.AreEqual((true, opens == 2, 0), (d.Host.DoorBusy(DoorA), d.Host.DoorBusy(DoorB), d.Trap.Count));
    }

    // ---- AreaAiFollowers: the group as the AI host walks it ----

    private sealed record Fixture(AreaStepSnapshot Steps, AreaCompanionTemplate Template);

    private static Fixture Load()
    {
        using var source = new AreaOwnerFixture(motionBodies: true);
        var area = source.Owner.LoadStrict();
        var steps = AreaOwnerFixture.Steps(area, source.Streams[new(AreaSourceRole.Module)].Bytes, 7);
        var scenery = area.Objects.Single(o => o.WorldX == AreaGridSession.ChartOriginX + 5 && o.WorldY == AreaGridSession.ChartOriginY + 1);
        var scripts = new AreaFieldValue(31, AreaPresence.Array, AreaValueOrigin.Instance, null,
            [new AreaSparseElement(ScrPoint.Dialog, [0, 0, AreaCompanionRoster.Virgil.ScriptId])], null);
        var row = scenery with { PrototypeNumber = AreaCompanionRoster.Virgil.Prototype, EffectiveFields = [.. scenery.EffectiveFields.Where(f => f.Slot != 31), scripts] };
        var speaker = new AreaSpeaker(0, row, AreaCompanionRoster.Virgil.ScriptId, scenery.WorldX!.Value, scenery.WorldY!.Value);
        return new(steps, AreaCompanionTemplate.From([speaker], AreaScenePlan.Create(area), area.Visuals, AreaChart.Exterior, new(1)).Single());
    }

    private static CellCoord World(CellCoord chart) { var w = AreaChart.Exterior.ToWorld(chart); return new((int)w.X, (int)w.Y); }

    [TestMethod]
    public void AreaAiFollowers_lists_the_companions_at_their_world_cells_and_walks_the_group_of_the_moment()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create([f.Template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        AreaCompanionGroup? current = group;
        var followers = new AreaAiFollowers(group, () => current, AreaChart.Exterior);

        var npc = followers.Npcs.Single();
        Assert.AreEqual((companion.Entity, f.Template.Speaker.Row), (npc.Entity, npc.Row));
        Assert.AreEqual(World(companion.Origin), npc.Origin, "the T0 cell as a world cell");

        // A step to a world cell is a step of the group's chart cell: the ordered goal starts, a cell outside the evidence is refused, an unknown entity is nobody's.
        Assert.IsTrue(followers.Step(companion.Entity, World(new(6, 1)), running: false));
        Assert.IsTrue(companion.Follow.Ordered);
        Assert.IsFalse(followers.Step("oid:nobody", World(new(6, 1)), running: false));
        // A jump stands it on the cell (the group's rule), refuses a cell it has no evidence for.
        Assert.IsTrue(followers.Jump(companion.Entity, World(new(10, 1))));
        Assert.AreEqual(new CellCoord(10, 1), companion.Grid.State.CommittedCell);
        Assert.IsFalse(followers.Jump(companion.Entity, new(1, 1)));
        // A turn is the group's turn toward the chart cell.
        var before = companion.Grid.State.Facing;
        followers.Face(companion.Entity, World(new(10, 4)));
        Assert.AreNotEqual(before, companion.Grid.State.Facing);

        // The group of the moment is read at each call: none, and the walks answer no and the turn does nothing.
        current = null;
        var facing = companion.Grid.State.Facing;
        Assert.IsFalse(followers.Step(companion.Entity, World(new(6, 1)), running: true));
        Assert.IsFalse(followers.Jump(companion.Entity, World(new(10, 1))));
        followers.Face(companion.Entity, World(new(10, 1)));
        Assert.AreEqual(facing, companion.Grid.State.Facing);
    }

    // ---- AreaCompanionFrame.Loyalty: the loyalty pass of a frame ----

    private static PartyConsentFacts? Facts(AreaCompanion companion, int reaction = 50) => AreaCompanionRoster.Facts(companion.Facts, 0, reaction);

    [TestMethod]
    public void The_frame_loyalty_pass_returns_only_the_steps_that_changed_the_session_and_ends_the_party_of_a_refused_follower()
    {
        var f = Load();
        using var session = ConversationSessionFixture.Create();
        var group = AreaCompanionGroup.Create([f.Template], f.Steps, AreaChart.Exterior, session, new(1), SimulationTime.At(0));
        var companion = group.Companions.Single();
        var pc = new AreaGridSession(f.Steps, SimulationTime.At(0), StepDuration.Of(1)) { Occupancy = group.OccupancyForPc };
        var state = new AreaConversationState(session, new(1), [companion.Entity], 50);

        // A free companion has no tick: nothing to return.
        Assert.AreEqual(0, AreaCompanionFrame.Loyalty(group, session, pc.State, SimulationTime.At(0), state, null).Count);
        Assert.AreEqual(GameSessionDisposition.Changed, session.JoinParty(session.Version, companion.Entity, Facts(companion)!, false).Disposition);

        // A follower whose check passes and that has nothing to settle changes nothing (NoChange is not reported); one with a mark to settle is reported with its result.
        Assert.AreEqual(GameSessionDisposition.Changed, session.AdjustReaction(session.Version, companion.Entity, state.NpcFactsFor(0), state.PcFacts, -5).Disposition);
        Assert.IsNotNull(AreaCompanionLoyalty.Facts(session, companion, state), "facts");
        var stayed = AreaCompanionFrame.Loyalty(group, session, pc.State, SimulationTime.At(0), state, null).Single();
        Assert.AreEqual((companion, GameSessionDisposition.Changed, LoyaltyStepKind.Stayed), (stayed.Companion, stayed.Result.Disposition, stayed.Result.Step!.Value.Kind));
        Assert.AreEqual(0, AreaCompanionFrame.Loyalty(group, session, pc.State, SimulationTime.At(1, 1000), state, null).Count, "not due yet: the same frame asks nothing");
        Assert.AreEqual(1, group.Loyalty(session, pc.State, SimulationTime.At(408, 1000), c => AreaCompanionLoyalty.Facts(session, c, state)).Count, "due again: the group runs the step");
        Assert.AreEqual(0, AreaCompanionFrame.Loyalty(group, session, pc.State, SimulationTime.At(816, 1000), state, null).Count, "due, nothing to settle (NoChange): not reported");

        // A hero too disliked: the follower leaves (no AI host here to float the line: the result still comes back).
        var hated = new AreaConversationState(session, new(1), [companion.Entity], -1000);
        Assert.AreEqual(GameSessionDisposition.Changed, session.AdjustReaction(session.Version, companion.Entity, hated.NpcFactsFor(0), hated.PcFacts, -2000).Disposition);
        var left = AreaCompanionFrame.Loyalty(group, session, pc.State, SimulationTime.At(100), hated, null).Single();
        Assert.AreEqual(LoyaltyStepKind.Left, left.Result.Step!.Value.Kind);
        Assert.AreEqual(CompanionStanding.Free, companion.Standing);
    }
}
