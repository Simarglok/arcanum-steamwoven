using System.Buffers.Binary;
using System.Text;
using Arcanum.Data.Area;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>ARC-SCRIPT-4143 (ledger SU15): a talk whose dialog script skips default without a dialog action starts no conversation, so the viewer opens no window, over an
/// invented content stack and map (no original data).</summary>
[TestClass]
public sealed class AreaSkipDefaultTalkTests
{
    private const byte Attachee = 1, Number = 3;
    private const int AtOnce = 850, AfterFloat = 851, RunsDefault = 852, Opens = 853;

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

    private static void Talk(int dialog, Action<AreaConversationHost, AreaSpeaker> test)
    {
        var root = Directory.CreateTempSubdirectory("arc-script-4143-");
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
            var done = (ScrCatalogue.Action.ReturnSkipDefault, Array.Empty<(byte, int)>());
            // The installed shapes: skip default as the first line, and a float line before it (1280 and 2786).
            Write("scr/00850once.scr", Program(done));
            Write("scr/00851float.scr", Program((ScrCatalogue.Action.FloatLine, [(Number, 1), (Attachee, -1)]), done));
            Write("scr/00852run.scr", Program((ScrCatalogue.Action.ReturnRunDefault, [])));
            Write("scr/00853open.scr", Program((ScrCatalogue.Action.FloatLine, [(Number, 1), (Attachee, -1)]), (ScrCatalogue.Action.Dialog, [(Number, 1)])));
            Write("dlg/00853open.dlg", Encoding.Latin1.GetBytes("{1}{Before the talk.}{}{}{}{}{}\n"));
            // Both have a dialog file with a node: skip default still starts none.
            Write("dlg/00850once.dlg", Encoding.Latin1.GetBytes("{1}{Hello.}{}{}{}{}{}\n"));
            Write("dlg/00851float.dlg", Encoding.Latin1.GetBytes("{1}{Meet me outside.}{}{}{}{}{}\n"));
            using var source = new AreaOwnerFixture(motionBodies: true);
            var snapshot = source.Owner.LoadStrict();
            using var content = AreaContentRoot.OpenScripts(Path.Combine(root.FullName, "modules", "Syn.dat")).Content!;
            using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
            var row = Npc(snapshot.RuntimeMap, dialog);
            var speaker = new AreaSpeaker(0, row, dialog, row.WorldX!.Value, row.WorldY!.Value);
            var host = new AreaConversationHost(snapshot, [speaker], content, session);
            var use = new AreaUseScriptHost(session, snapshot.RuntimeMap, [row], [], content, new AreaScriptWorld(() => new(12, 20), _ => false, _ => null, () => null));
            host.Scripts.QueryHost = () => use;
            test(host, speaker);
        }
        finally { root.Delete(true); }
    }

    [TestMethod]
    public void Skip_default_at_the_first_line_starts_no_conversation_and_says_nothing() => Talk(AtOnce, (host, speaker) =>
    {
        var start = host.Begin(speaker);
        Assert.AreEqual(AreaConversationStartStatus.ScriptEnded, start.Status, start.Detail);
        Assert.IsNull(start.Conversation);
        Assert.IsNull(host.ReactionOpen);
        Assert.AreEqual(0, host.Scripts.TakeFloats().Count);
    });

    [TestMethod]
    public void Skip_default_after_a_float_line_floats_it_and_starts_no_conversation() => Talk(AfterFloat, (host, speaker) =>
    {
        var start = host.Begin(speaker);
        Assert.AreEqual(AreaConversationStartStatus.ScriptEnded, start.Status, start.Detail);
        Assert.IsNull(start.Conversation);
        Assert.IsNull(host.ReactionOpen);
        Assert.AreEqual("Meet me outside.", host.Scripts.TakeFloats().Select(f => f.Text).SingleOrDefault(), string.Join("; ", host.LastRun!.LineFailures.Select(f => f.Refusal.ToString())));
    });

    // ARC-SCRIPT-4156 (SU21): the talk request asks nothing before point 9; what each way the script ends asks after it.
    [TestMethod]
    [DataRow(AtOnce)]
    [DataRow(AfterFloat)]
    public void Skip_default_without_a_dialog_action_asks_neither_the_dialog_start_nor_the_greeting(int dialog) => Talk(dialog, (host, speaker) =>
    {
        var start = host.Begin(speaker, startRefused: _ => throw new AssertFailedException("the dialog start was asked"),
            greetingRefused: _ => throw new AssertFailedException("the greeting's can-speak was asked"));
        Assert.AreEqual(AreaConversationStartStatus.ScriptEnded, start.Status, start.Detail);
    });

    [TestMethod]
    public void Run_default_asks_only_the_greetings_can_speak_and_a_refusal_is_the_empty_line() => Talk(RunsDefault, (host, speaker) =>
    {
        var asked = 0;
        var start = host.Begin(speaker, startRefused: _ => throw new AssertFailedException("the dialog start was asked"), greetingRefused: _ => { asked++; return true; });
        Assert.AreEqual(AreaConversationStartStatus.GenericGreeting, start.Status, start.Detail);
        Assert.AreEqual(1, asked);
        Assert.IsTrue(start.EmptyLine);
        Assert.IsNull(start.GreetingLine);
        Assert.AreEqual(0, host.Scripts.TakeFloats().Count);
    });

    [TestMethod]
    public void A_dialog_action_asks_the_dialog_start_after_the_runs_effects() => Talk(Opens, (host, speaker) =>
    {
        var floated = 0;
        var start = host.Begin(speaker, startRefused: _ => { floated = host.Scripts.TakeFloats().Count; return true; },
            greetingRefused: _ => throw new AssertFailedException("the greeting's can-speak was asked"));
        Assert.AreEqual(AreaConversationStartStatus.DialogStartRefused, start.Status, start.Detail);
        Assert.AreEqual(1, floated, "the float line before the dialog action stands when the start is asked");
        Assert.IsNull(host.ReactionOpen);
    });
}
