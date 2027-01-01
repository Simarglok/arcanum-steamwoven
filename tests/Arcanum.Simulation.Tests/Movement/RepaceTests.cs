using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Simulation.Tests.Fixtures;

namespace Arcanum.Simulation.Tests.Movement;

/// <summary>A step under way that goes on at another pace (<see cref="MovementRuntime.Repace"/>).</summary>
[TestClass]
public sealed class RepaceTests
{
    private static readonly string[] Faster = ["SYNTHETIC_FASTER"];

    // A step of 8 along x, begun at 0.
    private static MovementState Stepping(long until) =>
        Complete(Initial(), Request(until, [Batch(0, Press(0))], [Open(Key())])).State!;

    private static MovementState Paced(MovementState state, long duration, long? after = null) =>
        MovementRuntime.Repace(state, StepDuration.Of(duration), Faster, T(after ?? 0)) ?? throw new AssertFailedException("not paced");

    [TestMethod]
    public void TheRestOfTheWayTakesTheNewPaceFromWhereTheActorIs()
    {
        var state = Paced(Stepping(2), 4);
        Assert.AreEqual(Q(1, 4), state.Anchor.U);
        Assert.AreEqual((T(3), T(5)), (state.Segment!.EntryTime, state.Segment.EndTime));
        Assert.AreEqual((new CellCoord(0, 0), MovementPhase.OutboundBeforeEntry), (state.CommittedCell, state.Phase));
        CollectionAssert.AreEqual(Faster, state.Segment.Assessment.Provenance.ToArray());
        var entered = Complete(state, Request(3));
        Assert.AreEqual((new CellCoord(1, 0), Q(1, 2)), (entered.State!.CommittedCell, entered.State.Anchor.U));
        Assert.AreEqual(1, entered.Events.Count(e => e.Kind == MovementEventKind.CellCommitted));
    }

    [TestMethod]
    public void PastItsEntryTheCellIsNotEnteredAgainAndASlowerPaceTakesLonger()
    {
        var state = Paced(Stepping(6), 16);
        Assert.AreEqual((Q(3, 4), T(4), T(10)), (state.Anchor.U, state.Segment!.EntryTime, state.Segment.EndTime));
        var faster = Paced(state, 4);
        Assert.AreEqual((Q(3, 4), T(4), T(7)), (faster.Anchor.U, faster.Segment!.EntryTime, faster.Segment.EndTime));
        var rest = Complete(state, Request(9));
        Assert.AreEqual(0, rest.Events.Count);
        Assert.AreEqual(Q(15, 16), rest.State!.Anchor.U);
    }

    [TestMethod]
    public void ItEndsAfterTheTimeTheHostWorksAt()
    {
        var state = Paced(Stepping(7), 1, after: 9);
        Assert.AreEqual(new SimulationTime(Q(9001, 1000)), state.Segment!.EndTime);
        Assert.AreEqual(Q(7, 8), state.Anchor.U);
    }

    [TestMethod]
    public void AStepLetGoGoesBackTheWayItCameAtItsPaceNow()
    {
        var back = Complete(Paced(Stepping(1), 4), Request(2, [Batch(2, Neutral(1))])).State!;
        Assert.AreEqual((MovementPhase.Returning, Q(3, 8)), (back.Phase, back.Anchor.U));
        Assert.AreEqual(new SimulationTime(Q(7, 2)), back.Segment!.EndTime);
        Assert.AreEqual(Q(1, 8), Complete(back, Request(3)).State!.Anchor.U);
        Assert.IsNull(MovementRuntime.Repace(back, StepDuration.Of(8), Faster, T(2)), "a step that goes back keeps its pace");
    }

    [TestMethod]
    public void NoStepAndAStepWithAnEntryOfItsOwnKeepTheirTimes()
    {
        Assert.IsNull(MovementRuntime.Repace(Initial(), StepDuration.Of(4), Faster, T(0)));
        var vault = new StepAssessmentTiming(Key(), AssessmentCoverage.Supported, AssessmentDisposition.Open, StepDuration.Of(8), ["SYNTHETIC_OPEN"], ["SYNTHETIC_POLICY"], StepDuration.Of(1));
        Assert.IsNull(MovementRuntime.Repace(Complete(Initial(), Request(2, [Batch(0, Press(0))], [vault])).State!, StepDuration.Of(4), Faster, T(2)));
    }

    // The fractions of the times stay small, however often the pace changes on the way.
    [TestMethod]
    public void AThousandChangesLeaveTheTimesExact()
    {
        var state = Complete(Initial(), new(new SimulationTime(Q(1, 60)), [Batch(0, Press(0))], [Open(Key(), StepDuration.Of(29, 53))])).State!;
        for (var i = 2; i < 1000; i++)
        {
            state = MovementRuntime.Repace(state, i % 2 == 0 ? StepDuration.Of(2500, 149) : StepDuration.Of(2900, 53), Faster, state.Time) ?? throw new AssertFailedException($"change {i}");
            state = MovementRuntime.AdvanceTo(state, new(new SimulationTime(Q(i, 60)), [], [])).State!;
            Assert.AreNotEqual(MovementPhase.Settled, state.Phase);
            Assert.IsTrue(state.Anchor.U.Denominator < 1_000_000_000_000L, $"{state.Anchor.U.Denominator}");
        }
    }
}
