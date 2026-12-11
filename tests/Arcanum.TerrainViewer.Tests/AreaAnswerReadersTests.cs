using System.Buffers.Binary;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4463 (ledger IAT33, IAD4, IAT28): the readers of a run's skip-default answer other than the destroy, dying, damage, will-KOS and examine readers of #4378 read the answer of a run the host refused after a line applied at
/// its line, as the original's dispatcher returns it (0x441980 has no refusal). Scripts: 870 sets flag 2370, asks for a teleport of its attachee (refused by this host after the flag applied) and skips the default; 871 the same with
/// flag 2371 and run default; 872 asks the teleport first (nothing applied before the refusal); 873 sets a flag, then calls the unreadable 874 (a call stop after an applied line: no answer of the script) and ends run default.</summary>
[TestClass]
public sealed class AreaAnswerReadersTests
{
    private const byte Attachee = 1, Number = 3;
    private const int Npc = 16, Scenery = 3, ContainerType = 2, ItemType = 5;
    private static AreaObjectKey Key(int index) => new(new string('a', 64), 1, AreaSourceKind.Mobile, 1, index, index * 100L, new string((char)('a' + index), 64), 100);
    private readonly record struct Clause(int Type, params (byte Kind, int Value)[] Operands);
    private static (byte, int) N(int value) => (Number, value);
    private static (Clause, Clause, Clause) Do(Clause action) => (new(0), action, new(0));

    private static byte[] Program(uint headerFlags, params (Clause Condition, Clause OnTrue, Clause OnFalse)[] lines)
    {
        var bytes = new byte[64 + lines.Length * 132];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(48), headerFlags);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(52), lines.Length);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(56), lines.Length);
        for (var line = 0; line < lines.Length; line++)
            foreach (var (offset, clause) in new[] { (0, lines[line].Condition), (44, lines[line].OnTrue), (88, lines[line].OnFalse) })
            {
                var slot = bytes.AsSpan(64 + line * 132 + offset, 44);
                BinaryPrimitives.WriteInt32LittleEndian(slot, clause.Type);
                for (var i = 0; i < clause.Operands.Length; i++) { slot[4 + i] = clause.Operands[i].Kind; BinaryPrimitives.WriteInt32LittleEndian(slot[(12 + 4 * i)..], clause.Operands[i].Value); }
            }
        return bytes;
    }

    private static void WithContent(Action<ScriptContent> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-4463-");
        try
        {
            void Write(string relative, byte[] bytes)
            {
                var path = Path.Combine(root.FullName, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }
            Write("tig.dat", AreaOwnerFixture.Dat());
            Write("modules/Syn.dat", AreaOwnerFixture.Dat());
            var skip = ScrCatalogue.Action.ReturnSkipDefault;
            Write("scr/00870refusedskip.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2370))), Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5000), N(30), N(40))), Do(new(skip))));
            Write("scr/00871refuseddefault.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2371))), Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5000), N(30), N(40))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00873callstop.scr", Program(0, Do(new(ScrCatalogue.Action.SetGlobalFlag, N(2373))), Do(new(ScrCatalogue.Action.CallScript, N(874), N(0), (Attachee, -1), (Attachee, -1))), Do(new(ScrCatalogue.Action.ReturnRunDefault))));
            Write("scr/00874unreadable.scr", [1, 2, 3]);
            Write("scr/00872refusedfirst.scr", Program(0, Do(new(ScrCatalogue.Action.Teleport, (Attachee, -1), N(5000), N(30), N(40))), Do(new(skip))));
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Syn").Plan!).Content!;
            test(content);
        }
        finally { root.Delete(true); }
    }

    private static AreaObjectRecord PointRow(int index, int type, int point, int script)
    {
        var fields = new List<AreaFieldValue> { new(31, AreaPresence.Array, AreaValueOrigin.Instance, null, [new(point, [0, 0, script])], null) };
        return new(Key(index), 0, type, 0, "p", "p", "r", "s", AreaScope.Core, null, 10 + index, 20, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], fields, true, true, true);
    }

    private static AreaUseScriptHost Host(GameSessionOwner session, ScriptContent content, params AreaObjectRecord[] shown) =>
        new(session, 1, shown, [], content, new AreaScriptWorld(() => null, _ => false, _ => null, () => null));

    // Runs a point with the refused-after-a-line script pair and the refused-first script: the answer of the pair stands at the reader, the refused-first run has none.
    // answer: the reader's answer for a run (true: it stops / refuses / skips); noAnswer: what it gives for a run that applied nothing before its refusal.
    private static void Check<T>(string name, int type, int point, Func<AreaUseScriptHost, AreaObjectRecord, GameSessionOwner, AreaScriptedUse> run, Func<AreaScriptedUse, T> answer, T onSkip, T onDefault, T noAnswer)
    {
        WithContent(content =>
        {
            foreach (var (script, flag, expected) in new[] { (870, 2370, onSkip), (871, 2371, onDefault) })
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                var row = PointRow(1, type, point, script);
                var host = Host(session, content, row);
                var ran = run(host, row, session);
                Assert.IsTrue(ran.AppliedAtLine, $"{name} {script}: {ran.Detail}");
                Assert.AreNotEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, $"{name} {script}: the run is refused, not applied");
                Assert.IsTrue(host.GlobalFlag(flag), $"{name} {script}: the flag applied at its line");
                Assert.AreEqual(expected, answer(ran), $"{name} {script}: the script's own answer stands");
            }
            using var untouched = ConversationSessionFixture.CreateWithHero();
            var first = PointRow(1, type, point, 872);
            var firstRan = run(Host(untouched, content, first), first, untouched);
            Assert.IsFalse(firstRan.AppliedAtLine, name);
            Assert.AreEqual(noAnswer, answer(firstRan), $"{name}: nothing applied before the refusal, no answer");
        });
    }

    private static string E(AreaObjectRecord row) => AreaUseScriptHost.EntityId(row);

    [TestMethod]
    public void A_use_run_refused_after_a_line_stops_or_goes_on_as_its_script_answers()
    {
        Check("use", Scenery, ScrPoint.Use, (h, r, s) => h.RunUseScript(E(r), h.Pc, h.Pc, s.Rules.Scripts), AreaUseScriptHost.UseStops, true, false, false);
    }

    [TestMethod]
    public void An_unlock_run_refused_after_a_line_refuses_the_opening_or_goes_on_as_its_script_answers()
    {
        Check("unlock", ContainerType, ScrPoint.Unlock, (h, r, s) => h.RunUnlock(E(r), h.Pc, s.Rules.Scripts), AreaUseScriptHost.UnlockRefused, (bool?)true, (bool?)false, (bool?)null);
    }

    [TestMethod]
    public void A_heartbeat_run_refused_after_a_line_ends_or_continues_the_tick_as_its_script_answers()
    {
        Check("heartbeat", Npc, ScrPoint.Heartbeat, (h, r, s) => h.RunHeartbeat(r, ScrPoint.Heartbeat, s.Rules.Scripts), AreaScriptHooks.RefusedHeartbeatGoesOn, false, true, true);
    }

    [TestMethod]
    public void A_bed_run_refused_after_a_line_answers_as_its_script_does()
    {
        WithContent(content =>
        {
            foreach (var (script, expected) in new[] { (870, AreaBedAnswer.SkipDefault), (871, AreaBedAnswer.RunDefault) })
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                var row = PointRow(1, Scenery, ScrPoint.Use, script);
                Assert.AreEqual(expected, Host(session, content, row).RunBed(row, session.Rules.Scripts).Answer, $"bed {script}");
            }
            using var untouched = ConversationSessionFixture.CreateWithHero();
            var first = PointRow(1, Scenery, ScrPoint.Use, 872);
            Assert.AreEqual(AreaBedAnswer.NotModelled, Host(untouched, content, first).RunBed(first, untouched.Rules.Scripts).Answer, "nothing applied before the refusal, no answer");
        });
    }

    [TestMethod]
    public void An_item_drop_run_refused_after_a_line_is_modelled_and_refuses_or_allows_the_drop_as_its_script_answers()
    {
        Check("drop", ItemType, ScrPoint.Drop, (h, r, s) => h.RunItemDrop(h.ObjectRef(E(r)), h.Pc, s.Rules.Scripts), ran => (AreaUseScriptHost.ItemDropModelled(ran), AreaUseScriptHost.ItemDropRefuses(ran)),
            (true, true), (true, false), (false, false));
    }

    [TestMethod]
    public void A_container_use_run_refused_after_a_line_stops_the_open_or_lets_it_go_on_as_its_script_answers()
    {
        Check("container use", ContainerType, ScrPoint.Use, (h, r, s) => h.RunUseScript(E(r), h.Pc, h.Pc, s.Rules.Scripts), ran => AreaContainerLoot.UseScriptRefusal(ran)?.Outcome,
            AreaContainerOpenOutcome.UseScriptStopped, null, AreaContainerOpenOutcome.UseScriptUnsupported);
    }

    [TestMethod]
    public void A_catching_thief_run_refused_after_a_line_stops_or_continues_the_caught_thief_as_its_script_answers()
    {
        WithContent(content =>
        {
            foreach (var (script, stops) in new[] { (870, true), (871, false) })
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                var victim = PointRow(1, Npc, AreaUseScriptHost.CatchingThiefPoint, script);
                var host = Host(session, content, victim);
                var attacks = new List<string>();
                var caught = AreaPickPocket.Caught(session, victim, E(victim), row => host.RunCatchingThief(row, session.Rules.Scripts), attacks.Add);
                Assert.IsTrue(caught.Script!.AppliedAtLine, $"{script}: {caught.Script.Detail}");
                Assert.AreEqual(!stops, caught.AttackEvent, $"{script}: the script's own answer is read ({caught.Detail})");
            }
            using var untouched = ConversationSessionFixture.CreateWithHero();
            var first = PointRow(1, Npc, AreaUseScriptHost.CatchingThiefPoint, 872);
            var firstHost = Host(untouched, content, first);
            var notReady = AreaPickPocket.Caught(untouched, first, E(first), row => firstHost.RunCatchingThief(row, untouched.Rules.Scripts), _ => { });
            Assert.IsFalse(notReady.Script!.AppliedAtLine);
            Assert.IsFalse(notReady.AttackEvent, "nothing applied before the refusal: Not ready, no answer");
        });
    }

    // A run a call ended applied its lines, but the answer is not the script's (the original skips the callee and goes on), so no reader takes it: the door opens, the reading goes on, the death goes on.
    [TestMethod]
    public void A_run_a_call_ended_after_an_applied_line_has_no_answer_at_any_reader()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var row = PointRow(1, Scenery, ScrPoint.Use, 873);
            var host = Host(session, content, row);
            var ran = host.RunUseScript(E(row), host.Pc, host.Pc, session.Rules.Scripts);
            Assert.AreEqual(AreaScriptedUseOutcome.Refused, ran.Outcome, ran.Detail);
            Assert.AreEqual(ScrStop.UnreadableScript, ran.Run!.Stop);
            Assert.IsTrue(ran.AppliedAtLine);
            Assert.IsTrue(host.GlobalFlag(2373), "the flag applied at its line");
            Assert.IsFalse(AreaUseScriptHost.AnswerStands(ran));
            Assert.IsFalse(AreaUseScriptHost.UseStops(ran));
            Assert.IsFalse(AreaUseScriptHost.DyingStops(ran));
            Assert.IsTrue(AreaUseScriptHost.ReadingGoesOn(ran));
            Assert.IsTrue(AreaScriptHooks.RefusedHeartbeatGoesOn(ran));
        });
    }

    // ReadingGoesOn of a written item reads the answer of an effects-rejected run after an applied line, as of an applied one; a refused teleport keeps the reading stopped (NpcItemUseGoesOn does the same).
    [TestMethod]
    public void A_reading_goes_on_as_the_answer_of_a_refused_run_after_an_applied_line_says()
    {
        WithContent(content =>
        {
            foreach (var (script, goesOn) in new[] { (870, false), (871, true) })
            {
                using var session = ConversationSessionFixture.CreateWithHero();
                var row = PointRow(1, Scenery, ScrPoint.Use, script);
                var host = Host(session, content, row);
                var ran = host.RunUseScript(E(row), host.Pc, host.Pc, session.Rules.Scripts);
                Assert.IsTrue(ran.AppliedAtLine, ran.Detail);
                Assert.AreEqual(AreaScriptedUseOutcome.EffectsRejected, ran.Outcome, ran.Detail);
                Assert.AreEqual(goesOn, AreaUseScriptHost.ReadingGoesOn(ran), $"{script}: an effects-rejected run after an applied line answers as its script does");
                Assert.IsFalse(AreaUseScriptHost.ReadingGoesOn(ran with { Outcome = AreaScriptedUseOutcome.TeleportRefused }), $"{script}: a refused teleport stops the reading whatever the answer");
            }
            using var untouched = ConversationSessionFixture.CreateWithHero();
            var first = PointRow(1, Scenery, ScrPoint.Use, 872);
            var firstHost = Host(untouched, content, first);
            var firstRan = firstHost.RunUseScript(E(first), firstHost.Pc, firstHost.Pc, untouched.Rules.Scripts);
            Assert.IsFalse(firstRan.AppliedAtLine);
            Assert.IsFalse(AreaUseScriptHost.ReadingGoesOn(firstRan), $"nothing applied: {firstRan.Outcome} stops the reading as before");
        });
    }

    [TestMethod]
    public void The_answer_of_a_refused_run_with_a_run_stands_only_after_an_applied_line()
    {
        WithContent(content =>
        {
            using var session = ConversationSessionFixture.CreateWithHero();
            var row = PointRow(1, Scenery, ScrPoint.Use, 870);
            var ran = Host(session, content, row).RunUseScript(E(row), null, null, session.Rules.Scripts);
            var refused = new AreaScriptedUse(AreaScriptedUseOutcome.Refused, null, [], ran.Run, "an absent dialog NPC") { AppliedAtLine = true };
            Assert.IsTrue(AreaUseScriptHost.AnswerStands(refused), "refused after an applied line, with a run");
            Assert.IsFalse(AreaUseScriptHost.ReadingGoesOn(refused), "skip default stops the reading");
            Assert.IsFalse(AreaUseScriptHost.AnswerStands(refused with { AppliedAtLine = false }), "nothing applied: no answer");
            Assert.IsFalse(AreaUseScriptHost.AnswerStands(refused with { Run = null }), "an early refusal has no run");
        });
    }
}
