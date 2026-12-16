using Arcanum.Data.Maps;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4093 (ledger IAT7-IAT10): the heartbeat, new-sector, tile, sector and slide runs apply a fade and a make follow inside the action, as the dialog host's do, over an
/// invented content stack and map (no original data); and the engine asserts its frame thread.</summary>
[TestClass, DoNotParallelize]
public sealed class AreaImmediateHostRunTests
{
    private const int FadeSeconds = 2000, FadeThenCall = 920, CallThenFade = 921, FollowThenLoop = 922, ChosenFlag = 2350, KillThenFlag = 923, FlagThenKill = 924, ToggleThenRead = 925, DestroyThenFlag = 926, UnreadableCall = 927, BadFlag = 928;

    private static AreaUseScriptHost Host(GameSessionOwner session, Arcanum.Data.Scripts.ScriptContent content, params Arcanum.Data.Area.AreaObjectRecord[] shown) =>
        new(session, 1, shown, [], content, new AreaScriptWorld(() => new CellCoord(12, 20), _ => false, _ => null, () => null));

    private static long Time(GameSessionOwner session) => session.QueryClockSnapshot().GameTimestampMs;
    private static long Deadline(GameSessionOwner session) => session.QueryEvents().Single(e => e.Kind == SessionEventKinds.ScriptCall).DeadlineMs;

    public enum Kind { Heartbeat, NewSector, Tile, Sector }

    // Runs a script of the given kind and returns (clock before, clock after, the queued call's deadline).
    private static (long Before, long After, long Deadline) Run(Kind kind, int script)
    {
        (long, long, long) result = default;
        AreaHeartbeatScriptTests.WithContent(content =>
        {
            using var session = ConversationSessionFixture.Create();
            var point = kind == Kind.NewSector ? ScrPoint.NewSector : ScrPoint.Heartbeat;
            var row = AreaHeartbeatScriptTests.Row(1, 16, script, point: point);
            var host = Host(session, content, row);
            var before = Time(session);
            AreaScriptedUse ran = kind switch
            {
                Kind.Heartbeat => host.RunHeartbeat(row, ScrPoint.Heartbeat, session.Rules.Scripts),
                Kind.NewSector => host.RunNewSector(new(1, AreaHeartbeatScriptTests.Entity(1)), session.Rules.Scripts),
                _ => host.RunPlaced(new MapPlacedScript(kind == Kind.Tile ? MapTransitionTrigger.TileEntry : MapTransitionTrigger.SectorEntry, new(0, 0), -1, new(0, 0), 0, 0, script), session.Rules.Scripts),
            };
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            result = (before, Time(session), Deadline(session));
        });
        return result;
    }

    [TestMethod, DataRow(Kind.Heartbeat), DataRow(Kind.NewSector), DataRow(Kind.Tile), DataRow(Kind.Sector)]
    public void A_call_script_in_after_a_fade_counts_from_the_jumped_clock_and_one_before_it_from_the_clock_before(Kind kind)
    {
        var (before, after, early) = Run(kind, CallThenFade);
        Assert.AreEqual(before + FadeSeconds * 1000L, after, "the fade jumped the clock");
        Assert.IsTrue(early > before && early < after, "queued before the jump: overdue at the next ping");
        var (before2, after2, late) = Run(kind, FadeThenCall);
        Assert.AreEqual(before2 + FadeSeconds * 1000L, after2);
        Assert.AreEqual(after2 + (early - before), late, "the delay counts from the jumped clock");
    }

    // The loop runs over the triggerer's followers: the heartbeat's triggerer is its NPC (a new-sector run's is the PC).
    [TestMethod]
    public void A_heartbeat_follower_loop_after_a_make_follow_of_the_run_holds_the_new_follower() => AreaHeartbeatScriptTests.WithContent(content =>
    {
        using var session = ConversationSessionFixture.Create();
        var row = AreaHeartbeatScriptTests.Row(1, 16, FollowThenLoop);
        var host = Host(session, content, row, AreaHeartbeatScriptTests.Row(2, 16, 0));
        var ran = host.RunHeartbeat(row, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.IsTrue(host.GlobalFlag(ChosenFlag), "the loop ran over the new follower");
    });

    // ARC-SCRIPT-4357 (ledger IAT11): a kill, a toggle state and a destroy of these runs apply at their line: they are no collected request, and they happen before a later line's effect.
    [TestMethod, DataRow(Kind.Heartbeat), DataRow(Kind.NewSector)]
    public void A_kill_applies_at_its_line_before_a_later_flag_write_and_after_an_earlier_one(Kind kind) => AreaHeartbeatScriptTests.WithContent(content =>
    {
        foreach (var (script, flagAtKill) in new[] { (KillThenFlag, false), (FlagThenKill, true) })
        {
            using var session = ConversationSessionFixture.Create();
            var row = AreaHeartbeatScriptTests.Row(1, 16, script, point: kind == Kind.NewSector ? ScrPoint.NewSector : ScrPoint.Heartbeat);
            AreaUseScriptHost? host = null;
            var seen = new List<bool>();
            host = new(session, 1, [row], [], content, new AreaScriptWorld(() => new CellCoord(12, 20), _ => false, _ => null, () => null, obj => { seen.Add(host!.GlobalFlag(ChosenFlag)); return true; }));
            var ran = kind == Kind.NewSector ? host.RunNewSector(new(1, AreaHeartbeatScriptTests.Entity(1)), session.Rules.Scripts) : host.RunHeartbeat(row, ScrPoint.Heartbeat, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
            CollectionAssert.AreEqual(new[] { flagAtKill }, seen, script == KillThenFlag ? "the kill is applied at its line, before the later flag write" : "the earlier flag write applied at its line (ARC-SCRIPT-4359), so the kill sees it");
            Assert.AreEqual(0, ran.Run!.Effects.ObjectStates.Count, "a kill applied at its line is no collected request");
            Assert.AreEqual(0, ran.Run.Effects.GlobalFlags.Count, "the flag write applied at its line is no collected write");
            Assert.IsTrue(host.GlobalFlag(ChosenFlag));
        }
    });

    [TestMethod]
    public void A_toggle_state_applies_at_its_line_so_the_next_line_reads_the_host() => AreaHeartbeatScriptTests.WithContent(content =>
    {
        using var session = ConversationSessionFixture.Create();
        var row = AreaHeartbeatScriptTests.Row(1, 16, ToggleThenRead);
        var host = Host(session, content, row);
        var ran = host.RunHeartbeat(row, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.AreEqual(0, ran.Run!.Effects.ObjectStates.Count, "applied at its line, not collected");
        Assert.IsTrue(host.GlobalFlag(ChosenFlag), "the next line read the switched-off state");
        Assert.AreEqual(true, host.IsSwitchedOff(AreaHeartbeatScriptTests.Ref(1)));
    });

    [TestMethod]
    public void A_destroy_applies_at_its_line_and_the_run_goes_on_with_the_same_handle() => AreaHeartbeatScriptTests.WithContent(content =>
    {
        using var session = ConversationSessionFixture.Create();
        var row = AreaHeartbeatScriptTests.Row(1, 16, DestroyThenFlag);
        var host = Host(session, content, row);
        var ran = host.RunHeartbeat(row, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.IsFalse(ran.Run!.Effects.ObjectStates.Any(r => r.Change == ScrObjectStateChange.Destroy), "applied at its line, not collected");
        Assert.IsTrue(host.GlobalFlag(ChosenFlag), "the run went on after the destroy (NSC7)");
        Assert.IsTrue(AreaUseScriptHost.Destroyed(session, 1, AreaHeartbeatScriptTests.Entity(1)));
    });

    // ARC-SCRIPT-4357 review nit: a request the host planned whose apply fails at its line refuses the run at its finish (it is not collected again), and the failure is the run's own: the next run of the host is clean.
    [TestMethod, DataRow(Kind.Heartbeat), DataRow(Kind.NewSector)]
    public void A_request_planned_but_failed_at_its_line_refuses_that_run_only(Kind kind) => AreaHeartbeatScriptTests.WithContent(content =>
    {
        using var session = ConversationSessionFixture.Create();
        var row = AreaHeartbeatScriptTests.Row(1, 16, KillThenFlag, point: kind == Kind.NewSector ? ScrPoint.NewSector : ScrPoint.Heartbeat);
        var refuse = true;
        var host = new AreaUseScriptHost(session, 1, [row], [], content, new AreaScriptWorld(() => new CellCoord(12, 20), _ => false, _ => null, () => null, _ => !refuse));
        AreaScriptedUse Go() => kind == Kind.NewSector ? host.RunNewSector(new(1, AreaHeartbeatScriptTests.Entity(1)), session.Rules.Scripts) : host.RunHeartbeat(row, ScrPoint.Heartbeat, session.Rules.Scripts);
        var failed = Go();
        Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, failed.Outcome, failed.Detail);
        StringAssert.Contains(failed.Detail, "failed at its line");
        Assert.IsFalse(host.GlobalFlag(ChosenFlag), "the rest of the refused run is left unapplied");
        refuse = false;
        var clean = Go();
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, clean.Outcome, clean.Detail);
        Assert.IsTrue(host.GlobalFlag(ChosenFlag));
    });

    // ARC-SCRIPT-4377: a run that applied a flag at its line and set a local flag, then stopped on an unreadable callee, keeps its own slot (the local flag), as a refused run does.
    [TestMethod]
    public void A_run_that_applied_lines_and_then_stopped_on_an_unreadable_callee_keeps_its_own_slot() => AreaHeartbeatScriptTests.WithContent(content =>
    {
        using var session = ConversationSessionFixture.Create();
        var row = AreaHeartbeatScriptTests.Row(1, 16, UnreadableCall);
        var host = Host(session, content, row);
        var ran = host.RunHeartbeat(row, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.Refused, ran.Outcome, ran.Detail);
        Assert.IsTrue(host.GlobalFlag(ChosenFlag), "the flag applied at its line stands (IAD4)");
        Assert.AreEqual(1u << 1, host.Slot(AreaHeartbeatScriptTests.Ref(1), ScrPoint.Heartbeat)!.Value.LocalFlags & (1u << 1), "the local flag of the run is kept");
    });

    // ARC-SCRIPT-4377: the reason the failed apply gave is the refusal's, not cleared by the finish.
    [TestMethod]
    public void A_request_failed_at_its_line_keeps_the_applys_reason_in_the_record() => AreaHeartbeatScriptTests.WithContent(content =>
    {
        using var session = ConversationSessionFixture.Create();
        var row = AreaHeartbeatScriptTests.Row(1, 16, BadFlag);
        var host = Host(session, content, row);
        ScrRefusalRecord.Shared.Clear();
        var failed = host.RunHeartbeat(row, ScrPoint.Heartbeat, session.Rules.Scripts);
        Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, failed.Outcome, failed.Detail);
        var entry = ScrRefusalRecord.Shared.Entries().Single(e => e.Kind == ScrRecordKind.EffectsRejected && e.Script == BadFlag);
        StringAssert.Contains(entry.Reason, "the session refused the story step", "the record carries the applier's reason");
    });

    [TestMethod]
    public void The_engine_refuses_a_dispatch_off_the_bound_frame_thread_and_takes_one_on_it() => AreaHeartbeatScriptTests.WithContent(content =>
    {
        using var session = ConversationSessionFixture.Create();
        var row = AreaHeartbeatScriptTests.Row(1, 16, FadeThenCall);
        var host = Host(session, content, row);
        using (ScrEngineThread.BindCurrent())
        {
            Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, host.RunHeartbeat(row, ScrPoint.Heartbeat, session.Rules.Scripts).Outcome);
            var off = Task.Run(() => Assert.ThrowsExactly<InvalidOperationException>(() => host.RunHeartbeat(row, ScrPoint.Heartbeat, session.Rules.Scripts)));
            StringAssert.Contains(off.GetAwaiter().GetResult().Message, "off the frame thread");
            // The tile, sector and call entries assert it too (the dialog and deferred-call hosts and the slide run reach the engine through RunCall).
            foreach (var trigger in new[] { MapTransitionTrigger.TileEntry, MapTransitionTrigger.SectorEntry })
            {
                var placed = new MapPlacedScript(trigger, new(0, 0), -1, new(0, 0), 0, 0, FadeThenCall);
                Task.Run(() => Assert.ThrowsExactly<InvalidOperationException>(() => host.RunPlaced(placed, session.Rules.Scripts))).GetAwaiter().GetResult();
            }
            Task.Run(() => Assert.ThrowsExactly<InvalidOperationException>(() => host.RunSlideScript(FadeThenCall, ScrAdmissionSet.SlideScripts))).GetAwaiter().GetResult();
        }
        Assert.IsFalse(ScrEngineThread.IsBound);
        Task.Run(() => host.RunHeartbeat(row, ScrPoint.Heartbeat, session.Rules.Scripts)).GetAwaiter().GetResult();
    });
}
