using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4092 (ledger NSC1, IAD1-IAD3): a talk's dialog script and a deferred call apply a fade and a make follow inside the action, over an invented content stack
/// and map (no original data).</summary>
[TestClass]
public sealed class AreaImmediateDialogScriptTests
{
    private const byte Triggerer = 0, Attachee = 1, EveryFollower = 2, Number = 3;
    private const int FadeThenCall = 840, CallThenFade = 841, FollowThenLoop = 842, FadeThenRefused = 843, Called = 844, Followed = 100, FadeSeconds = 2000, CreateRefused = 845;

    private static (int, (byte, int)[]) A(int action, params (byte, int)[] operands) => (action, operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (byte, int) Obj(byte kind) => (kind, -1);

    // Every line's condition is true; a line is its action.
    private static byte[] Program(params (int Action, (byte Kind, int Value)[] Operands)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
        {
            var clause = bytes.AsSpan(64 + line * 132 + 44, 44);
            BinaryPrimitives.WriteInt32LittleEndian(clause, lines[line].Action);
            for (var i = 0; i < lines[line].Operands.Length; i++)
            {
                clause[4 + i] = lines[line].Operands[i].Kind;
                BinaryPrimitives.WriteInt32LittleEndian(clause[(12 + 4 * i)..], lines[line].Operands[i].Value);
            }
        }
        Assert.AreEqual(ScrReadStatus.Read, ScrProgram.Read(bytes).Status);
        return bytes;
    }

    private static AreaObjectRecord Npc(int map, int dialog)
    {
        var key = new AreaObjectKey(new string('a', 64), map, AreaSourceKind.Mobile, 1, 1, 100L, new string('b', 64), 100);
        var fields = new List<AreaFieldValue> { new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new AreaSparseElement(ScrPoint.Dialog, [0, 0, dialog])], null) };
        return new(key, 0, 16, 0, "p", "p", "r", "s", AreaScope.Core, null, 11, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private sealed record Rig(GameSessionOwner Session, AreaConversationHost Host, AreaSpeaker Speaker)
    {
        public SessionScriptRole Pc => new(Session.QueryHero() is null ? default : new(Host.Scripts.Pc.Map), SessionEventKinds.PlayerEntity);
        public SessionScriptRole Talker => new(new(Host.Scripts.Pc.Map), AreaConversationState.EntityId(Speaker.Row));
        public long Time => Session.QueryClockSnapshot().GameTimestampMs;
        public long Deadline => Session.QueryEvents().Single(e => e.Kind == SessionEventKinds.ScriptCall).DeadlineMs;
    }

    private static void With(int dialog, Action<Rig> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-4092-");
        try
        {
            File.WriteAllBytes(Path.Combine(root.FullName, "tig.dat"), AreaOwnerFixture.Dat());
            Directory.CreateDirectory(Path.Combine(root.FullName, "modules"));
            File.WriteAllBytes(Path.Combine(root.FullName, "modules", "Syn.dat"), AreaOwnerFixture.Dat());
            Directory.CreateDirectory(Path.Combine(root.FullName, "scr"));
            void Write(string name, params (int, (byte, int)[])[] lines) => File.WriteAllBytes(Path.Combine(root.FullName, "scr", name), Program(lines));
            var fade = A(ScrCatalogue.Action.Fade, N(FadeSeconds), N(0), N(0), N(0));
            var call = A(ScrCatalogue.Action.CallScriptIn, N(Called), N(0), Obj(Triggerer), Obj(Attachee), N(5));
            var done = A(ScrCatalogue.Action.ReturnSkipDefault);
            // The installed shapes: 1098 line 12 and 1875 line 8 (fade, then call script in), and 1116 line 22 (make follow, then a loop over the followers).
            Write("00840fade.scr", fade, call, done);
            Write("00841call.scr", call, fade, done);
            Write("00842follow.scr", A(ScrCatalogue.Action.MakeFollow, Obj(Attachee), Obj(Triggerer)), A(ScrCatalogue.Action.LoopFor, Obj(EveryFollower)),
                A(ScrCatalogue.Action.SetGlobalFlag, N(Followed)), A(ScrCatalogue.Action.LoopEnd), done);
            // A queue slide (131) refuses a talk run whole, after the fade applied at its line.
            Write("00843refused.scr", fade, A(ScrCatalogue.Action.QueueSlide, N(1)), done);
            Write("00844called.scr", done);
            // ARC-SCRIPT-4217: line 1 creates an item whose prototype no host has: the use host's planner refuses the talk run.
            Write("00845create.scr", A(ScrCatalogue.Action.SetGlobalFlag, N(Followed)), A(ScrCatalogue.Action.CreateItem, N(8278), Obj(Triggerer)), done);
            using var source = new AreaOwnerFixture(motionBodies: true);
            var snapshot = source.Owner.LoadStrict();
            using var content = AreaContentRoot.OpenScripts(Path.Combine(root.FullName, "modules", "Syn.dat")).Content!;
            using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
            var row = Npc(snapshot.RuntimeMap, dialog);
            var speaker = new AreaSpeaker(0, row, dialog, row.WorldX!.Value, row.WorldY!.Value);
            var host = new AreaConversationHost(snapshot, [speaker], content, session);
            var use = new AreaUseScriptHost(session, snapshot.RuntimeMap, [row], [], content, new AreaScriptWorld(() => new(12, 20), _ => false, _ => null, () => null));
            host.Scripts.QueryHost = () => use;
            test(new(session, host, speaker));
        }
        finally { root.Delete(true); }
    }

    // A talk runs the speaker's dialog slot; a deferred call runs the same script with the speaker as its attachee.
    private static void Run(Rig rig, int script, bool talk)
    {
        if (talk) { var start = rig.Host.Begin(rig.Speaker); Assert.AreEqual(AreaConversationStartStatus.ScriptEnded, start.Status, start.Detail); }
        else { Assert.IsTrue(rig.Host.RunCall(new(script, 0, rig.Pc, rig.Talker), out var detail), detail); }
    }

    [TestMethod, DataRow(true), DataRow(false)]
    public void A_call_script_in_after_a_fade_counts_from_the_jumped_clock_and_one_before_it_from_the_clock_before(bool talk)
    {
        long delay = 0;
        With(CallThenFade, rig =>
        {
            var before = rig.Time;
            Run(rig, CallThenFade, talk);
            Assert.AreEqual(before + FadeSeconds * 1000L, rig.Time, "the fade jumped the clock");
            delay = rig.Deadline - before;
            Assert.IsTrue(delay > 0 && rig.Deadline < rig.Time, "queued before the jump: overdue at the next ping");
        });
        With(FadeThenCall, rig =>
        {
            var before = rig.Time;
            Run(rig, FadeThenCall, talk);
            Assert.AreEqual(before + FadeSeconds * 1000L, rig.Time);
            Assert.AreEqual(rig.Time + delay, rig.Deadline, "the delay counts from the jumped clock");
        });
    }

    [TestMethod, DataRow(true), DataRow(false)]
    public void A_follower_loop_after_a_make_follow_of_the_run_holds_the_new_follower(bool talk) => With(FollowThenLoop, rig =>
    {
        Run(rig, FollowThenLoop, talk);
        Assert.IsTrue(rig.Host.Scripts.GlobalFlag(Followed), "the loop ran over the new follower");
        var follower = rig.Session.QueryParty().Followers.Single();
        Assert.AreEqual((rig.Talker.Entity, true), (follower.Entity, follower.Forced));
    });

    [TestMethod]
    public void A_fade_applied_at_its_line_stays_applied_when_the_run_is_refused() => With(FadeThenRefused, rig =>
    {
        var before = rig.Time;
        var start = rig.Host.Begin(rig.Speaker);
        Assert.AreEqual(AreaConversationStartStatus.ScriptEffectsRejected, start.Status, start.Detail);
        Assert.AreEqual(before + FadeSeconds * 1000L, rig.Time);
    });

    // ARC-SCRIPT-4217: the record the log and the Ctrl+B report read names the refused line, its command and the planner's own reason.
    [TestMethod]
    [DataRow(true, "dialog")]
    [DataRow(false, "dialog-call")]
    public void A_refused_talk_run_records_the_planners_reason_with_its_line_and_command(bool talk, string hostName) => With(CreateRefused, rig =>
    {
        var added = new List<ScrRefusalEntry>();
        void Keep(ScrRefusalEntry entry) { if (entry.Script == CreateRefused) added.Add(entry); }
        ScrRefusalRecord.Shared.Clear();
        ScrRefusalRecord.Shared.Added += Keep;
        try
        {
            if (talk) Assert.AreEqual(AreaConversationStartStatus.ScriptEffectsRejected, rig.Host.Begin(rig.Speaker).Status);
            else Assert.IsFalse(rig.Host.RunCall(new(CreateRefused, 0, rig.Pc, rig.Talker), out _));
        }
        finally { ScrRefusalRecord.Shared.Added -= Keep; }
        var entry = added.Single();
        Assert.AreEqual((ScrRecordKind.EffectsRejected, hostName, 1, "action " + ScrCatalogue.Action.CreateItem), (entry.Kind, entry.Host, entry.Line, entry.Command), entry.Reason);
        StringAssert.Contains(entry.Reason, "the session refused its effects: ");
        StringAssert.Contains(entry.Reason, "8278");
    });
}
