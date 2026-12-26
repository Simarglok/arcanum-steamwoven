using Arcanum.Simulation.Combat;
using Arcanum.Tests.Shared;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Session.Tests.SessionFixtures;

namespace Arcanum.Session.Tests;

/// <summary>The recorder behind `./arcanum session-trace` (ARC-DEV-5901): every session gets one line, and the line changes with its outcome.</summary>
[TestClass]
public sealed class SessionTraceRecorderTests
{
    [TestMethod]
    public void Nothing_is_recorded_without_the_variable() =>
        Assert.AreEqual(Environment.GetEnvironmentVariable(SessionTraceRecorder.Variable) is { Length: > 0 }, GameSessionTrace.Recorder is not null);

    [TestMethod]
    public void Created_and_restored_sessions_reach_the_recorder_and_the_first_dispose_closes_them()
    {
        var before = GameSessionTrace.Recorder;
        var seen = new Calls(before);
        GameSessionOwner created, restored;
        try
        {
            GameSessionTrace.Recorder = seen;
            created = Create();
            restored = Restore(created.Capture());
            created.Dispose();
            created.Dispose();
            Assert.IsNull(GameSessionOwner.Create(null).Owner);
        }
        finally { GameSessionTrace.Recorder = before; }
        CollectionAssert.AreEqual(new[] { (created, "created"), (restored, "restored"), (created, "closing at 0") }, seen.List);
    }

    [TestMethod]
    public void A_session_that_is_never_disposed_is_written_at_the_end_with_the_same_outcome()
    {
        using var closed = Create();
        using var open = Create();
        var recorder = new SessionTraceRecorder(() => "T.A");
        recorder.Opened(closed, restored: false);
        recorder.Opened(open, restored: false);
        recorder.Closing(closed);
        recorder.Closing(closed); // unknown by now: not written again
        var lines = recorder.End();
        Assert.AreEqual(3, lines.Count);
        Assert.AreEqual(lines[0], lines[1]);
        StringAssert.StartsWith(lines[0], "session\tT.A\tcreated\t0\t0\t");
        Assert.AreEqual("end\t2\t2", lines[2]);
    }

    [TestMethod]
    public void New_identities_are_no_difference()
    {
        var descriptor = Descriptor() with { Flags = Flags(new(new(Guid.NewGuid()), new(Guid.NewGuid()))) };
        Assert.AreEqual(Line(_ => { }), Line(_ => { }, descriptor));
    }

    [TestMethod]
    public void One_draw_and_one_lost_event_change_the_line()
    {
        var plain = Line(_ => { });
        Assert.AreNotEqual(plain, Line(s => s.Roll("test", 1, 100)));
        var later = Line(s => Assert.IsTrue(s.ScheduleBodyDecay("G_00000000_0000_0000_0000_000000000001", Exterior.RuntimeMap, 0, new LifeFacts { Traits = LifeTraits.None })));
        Assert.AreNotEqual(plain, later);
    }

    [TestMethod]
    public void A_session_that_cannot_answer_is_written_with_its_failure()
    {
        var gone = Create();
        gone.Dispose();
        var recorder = new SessionTraceRecorder(() => "T.A");
        recorder.Opened(gone, restored: true);
        Assert.AreEqual("session\tT.A\trestored\t-\t-\tcapture failed: ObjectDisposedException", recorder.End()[0]);
    }

    private static string Line(Action<GameSessionOwner> change, GameSessionDescriptor? descriptor = null)
    {
        using var session = GameSessionOwner.Create(descriptor ?? Descriptor()).Owner!;
        var recorder = new SessionTraceRecorder(() => "T.A");
        recorder.Opened(session, restored: false);
        change(session);
        return recorder.End()[0];
    }

    // The calls also reach the recorder of a traced run, which must not lose these sessions.
    private sealed class Calls(IGameSessionRecorder? next) : IGameSessionRecorder
    {
        public List<(GameSessionOwner, string)> List { get; } = [];
        public void Opened(GameSessionOwner session, bool restored)
        {
            List.Add((session, restored ? "restored" : "created"));
            next?.Opened(session, restored);
        }

        public void Closing(GameSessionOwner session)
        {
            List.Add((session, $"closing at {session.Version.Revision}"));
            next?.Closing(session);
        }
    }
}
