using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Dialog.DialogConversationTests;

namespace Arcanum.Scripting.Tests.Dialog;

// The can-speak test of the reply step (0x413130 asks 0x4AD800 before the action string, ledger R6888-3) through the speech port. Records are invented synthetic fixtures.
[TestClass]
public sealed class DialogSpeechTests
{
    internal sealed class Speech : IDialogSpeechPort
    {
        public bool Speaks { get; set; } = true;
        public bool Throws { get; set; }
        public List<DialogSpeechQuery> Asked { get; } = [];
        public bool CanSpeak(DialogSpeechQuery query)
        {
            Asked.Add(query);
            return Throws ? throw new InvalidOperationException() : Speaks;
        }
    }

    private static DialogConversation Talk(Ports ports, IDialogSpeechPort? speech, string response = "20", IDialogHostilePort? hostile = null) =>
        Start(Read(Record("10", "?") + Record("11", "Go on.", iq: "1", response: response, action: "lf 3 1") + Record("20", "Bye.", action: "lf 4 1") + Record("21", "And?", iq: "1", response: "0", action: "lf 5 1")),
            ports, Owner(), world: new World(), callerLine: 6, hostile: hostile, speech: speech);

    [TestMethod]
    [DataRow("20", DisplayName = "a node")]
    [DataRow("0", DisplayName = "an exit")]
    [DataRow("-9", DisplayName = "a line of the script")]
    public void A_reply_to_a_silent_npc_runs_nothing_and_ends_the_talk_at_the_scripts_next_line(string response)
    {
        var ports = new Ports();
        var speech = new Speech();
        var hostility = new DialogHostileTests.Hostility();
        var talk = Talk(ports, speech, response, hostility);
        Assert.AreEqual(0, speech.Asked.Count, "the start is the host's to refuse");
        var line = talk.NpcLine;
        speech.Speaks = false;
        Assert.AreEqual(DialogConversationSelectStatus.Ended, talk.Select(talk.Options[0].Token).Status);
        Assert.AreEqual(new DialogConversationEnd(DialogEndKind.ReturnToScript, new DialogScriptLine(7)), talk.End, "its own response is not followed");
        Assert.AreSame(line, talk.NpcLine);
        Assert.AreEqual(0, ports.Commands.Count + talk.Effects.Count + talk.Options.Count);
        Assert.AreEqual(0, hostility.Asked.Count, "no last words either");
        Assert.AreEqual(new DialogSpeechQuery(new DialogParticipantId(900), new DialogParticipantId(800)), speech.Asked.Single());
        Assert.AreEqual(DialogConversationSelectStatus.WrongPhase, talk.Select(default).Status);
    }

    [TestMethod]
    public void A_npc_that_falls_later_in_the_talk_keeps_what_was_done_before()
    {
        var ports = new Ports();
        var speech = new Speech();
        var talk = Talk(ports, speech);
        Assert.AreEqual(DialogConversationSelectStatus.Continued, talk.Select(talk.Options[0].Token).Status);
        speech.Speaks = false;
        Assert.AreEqual(DialogConversationSelectStatus.Ended, talk.Select(talk.Options[0].Token).Status);
        CollectionAssert.AreEqual(new[] { "LF:3:1:900", "LF:4:1:900" }, ports.Commands);
        Assert.AreEqual("Bye.", talk.NpcLine!.Text);
    }

    [TestMethod]
    public void The_generated_way_out_is_asked_and_a_stale_token_is_not()
    {
        var speech = new Speech();
        var talk = Start(Read(Record("10", "?")), new Ports(), Owner(), world: new World(), callerLine: 6, speech: speech);
        Assert.AreEqual(DialogOptionTextKind.Fallback, talk.Options.Single().TextKind);
        var old = talk.Options[0].Token;
        talk.RefreshOptions();
        Assert.AreEqual(DialogConversationSelectStatus.NotOffered, talk.Select(old).Status);
        Assert.AreEqual(0, speech.Asked.Count);
        speech.Speaks = false;
        talk.Select(talk.Options[0].Token);
        Assert.AreEqual(1, speech.Asked.Count);
        Assert.AreEqual(new DialogConversationEnd(DialogEndKind.ReturnToScript, new DialogScriptLine(7)), talk.End);
    }

    [TestMethod]
    public void Without_the_port_the_reply_runs_and_a_throwing_port_fails_the_talk()
    {
        var ports = new Ports();
        var plain = Talk(ports, null);
        plain.Select(plain.Options[0].Token);
        Assert.AreEqual("Bye.", plain.NpcLine!.Text);

        var untouched = new Ports();
        var failing = Talk(untouched, new Speech { Throws = true });
        Assert.AreEqual(DialogConversationSelectStatus.Failed, failing.Select(failing.Options[0].Token).Status);
        Assert.AreEqual(DialogConversationFailureKind.QueryException, failing.Failure!.Kind);
        Assert.AreEqual(0, untouched.Commands.Count);
    }
}
