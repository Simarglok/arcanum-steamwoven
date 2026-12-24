using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Dialog.DialogConversationTests;

namespace Arcanum.Scripting.Tests.Dialog;

// The hostile check of the dialog start (ARC-AI-5477, ledger DR2) and of the reply step (ARC-DEV-193, ledger HR1–HR4, SU10) through the hostility port. The reply tests' port is calm at the start. Records and phrases are invented synthetic fixtures.
[TestClass]
public sealed class DialogHostileTests
{
    /// <summary>Calm at the dialog start, which is counted apart, then <see cref="Answer"/> at each picked reply.</summary>
    internal sealed class Hostility : IDialogHostilePort
    {
        public int Starts { get; private set; }
        public List<DialogHostileQuery> Asked { get; } = [];
        public Func<bool> Answer { get; init; } = () => true;
        public bool Hostile(DialogHostileQuery query)
        {
            if (Starts == 0) { Starts++; return false; }
            Asked.Add(query);
            return Answer();
        }
    }

    private sealed class Throwing : IDialogHostilePort
    {
        public bool Calm { get; set; }
        public bool Hostile(DialogHostileQuery query) => Calm ? Calm = false : throw new InvalidOperationException();
    }

    private sealed class HostileAtStart : IDialogHostilePort
    {
        public List<DialogHostileQuery> Asked { get; } = [];
        public bool Hostile(DialogHostileQuery query) { Asked.Add(query); return true; }
    }

    [TestMethod]
    public void A_npc_hostile_at_the_start_ends_the_talk_before_its_first_node()
    {
        // The entry node has an action and a reply: neither is reached (0x412FD0 returns before the node walk).
        var document = Read(Record("10", "?", action: "lf 3 1") + Record("11", "Go on.", iq: "1", response: "20") + Record("20", "Bye."));
        var ports = new Ports();
        var hostility = new HostileAtStart();
        var conversation = Start(document, ports, Owner(), world: new World(), hostile: hostility);
        Assert.IsNull(conversation.Failure);
        Assert.AreEqual(new DialogConversationEnd(DialogEndKind.HostileRefusal, null), conversation.End);
        Assert.AreEqual(0, conversation.Options.Count);
        Assert.AreEqual(0, ports.Commands.Count, "the first node's action did not run");
        Assert.AreEqual(0, conversation.Turn);
        Assert.IsNull(conversation.NpcLine, "without the greeting port there is no race line");
        Assert.AreEqual(new DialogHostileQuery(new DialogParticipantId(900), new DialogParticipantId(800)), hostility.Asked.Single());

        // The entry node is not read at all: a missing one makes no difference to a hostile NPC.
        Assert.AreEqual(DialogEndKind.HostileRefusal, Start(Read(Record("20", "Bye.")), new Ports(), Owner(), world: new World(), hostile: new HostileAtStart()).End?.Kind);

        var calmPorts = new Ports();
        var calm = Start(document, calmPorts, Owner(), world: new World(), hostile: new Hostility());
        Assert.AreEqual("?", calm.NpcLine!.Text);
        CollectionAssert.AreEqual(new[] { "LF:3:1:900" }, calmPorts.Commands);
    }

    [TestMethod]
    public void A_throwing_port_fails_the_start()
    {
        var conversation = Start(Read(Record("10", "?")), new Ports(), Owner(), world: new World(), hostile: new Throwing());
        Assert.AreEqual(DialogConversationFailureKind.QueryException, conversation.Failure!.Kind);
    }

    // NPC 10 offers one reply with the given text, response and action, next to the node 20 ("Bye.") and the final line node 40.
    private static DialogConversation Pick(string response, string action, IDialogHostilePort? hostile, Ports? ports = null, World? world = null,
        IDialogCombatPort? combat = null, IDialogBarterPort? barter = null, IDialogSchematicPort? schematics = null, string text = "Go on.")
    {
        var document = Read(Record("10", "?") + Record("11", text, iq: "1", response: response, action: action)
            + Record("20", "Bye.") + Record("40", "Farewell."));
        var conversation = Start(document, ports ?? new Ports(), Owner(), world: world ?? new World(), combat: combat, barter: barter, schematics: schematics, hostile: hostile);
        Assert.IsNull(conversation.Failure, action);
        Assert.IsNull(conversation.Options[0].Block, action);
        conversation.Select(conversation.Options[0].Token);
        return conversation;
    }

    [TestMethod]
    public void A_hostile_npc_ends_the_talk_instead_of_entering_the_next_node()
    {
        var hostility = new Hostility();
        var conversation = Pick("20", "", hostility);
        Assert.IsNull(conversation.Failure);
        Assert.AreEqual(new DialogConversationEnd(DialogEndKind.HostileRefusal, null), conversation.End);
        Assert.AreEqual("?", conversation.NpcLine!.Text, "the generated group 1000 line is not loaded, the next node is not entered");
        // The NPC (900) is asked about the PC (800).
        Assert.AreEqual(new DialogHostileQuery(new DialogParticipantId(900), new DialogParticipantId(800)), hostility.Asked.Single());
    }

    [TestMethod]
    public void A_npc_that_is_not_hostile_lets_the_reply_continue_as_before()
    {
        var hostility = new Hostility { Answer = () => false };
        var conversation = Pick("20", "", hostility);
        Assert.AreEqual(1, hostility.Asked.Count);
        Assert.AreEqual("Bye.", conversation.NpcLine!.Text);
        Assert.IsNull(conversation.End);
    }

    [TestMethod]
    public void The_check_runs_after_the_attack_event_of_the_same_string()
    {
        // co sets a flag and the event runs at the string's end (CA2); the check follows it, so the NPC the attack made hostile turns on the PC.
        var combat = new DialogCombatTests.Combat();
        var hostility = new Hostility { Answer = () => combat.Started.Count > 0 };
        var conversation = Pick("20", "co", hostility, combat: combat);
        Assert.AreEqual(1, combat.Started.Count);
        Assert.AreEqual(new DialogConversationEnd(DialogEndKind.HostileRefusal, null), conversation.End);
        Assert.AreEqual("?", conversation.NpcLine!.Text);

        // The actions of the string ran before it; the effects stay.
        var ports = new Ports();
        var late = Pick("20", "lf 3 1, co", new Hostility { Answer = () => ports.Commands.Count > 0 && combat.Started.Count > 1 }, ports, combat: combat);
        CollectionAssert.AreEqual(new[] { "LF:3:1:900" }, ports.Commands);
        Assert.AreEqual(DialogEndKind.HostileRefusal, late.End!.Kind);
    }

    [TestMethod]
    public void An_exit_and_a_script_line_also_end_as_the_hostile_refusal_without_the_script_continuation()
    {
        foreach (var response in new[] { "0", "-7" })
        {
            var refused = Pick(response, "", new Hostility());
            Assert.AreEqual(new DialogConversationEnd(DialogEndKind.HostileRefusal, null), refused.End, response);
            var calm = Pick(response, "", new Hostility { Answer = () => false });
            Assert.AreEqual(DialogEndKind.ReturnToScript, calm.End!.Kind, response);
        }
    }

    [TestMethod]
    public void A_barter_reply_is_checked_and_does_not_open_the_window_for_a_hostile_npc()
    {
        var barter = new DialogBarterTests.Barter();
        var refused = Pick("20", "", new Hostility(), barter: barter, text: "b:");
        Assert.AreEqual(DialogEndKind.HostileRefusal, refused.End!.Kind);
        Assert.AreEqual(0, barter.Opened.Count);
        var calm = Pick("20", "", new Hostility { Answer = () => false }, barter: barter, text: "b:");
        Assert.AreEqual(DialogEndKind.BarterWindow, calm.End!.Kind);
        Assert.AreEqual(1, barter.Opened.Count);
    }

    [TestMethod]
    public void The_check_precedes_the_insult()
    {
        // The insult would change the reaction by -10; a hostile NPC ends the talk first, so the reaction stays.
        var world = new World { Reaction = DialogReactionReadResult.Of(40) };
        var refused = Pick("20", "", new Hostility(), world: world, text: "i:");
        Assert.AreEqual(DialogEndKind.HostileRefusal, refused.End!.Kind);
        Assert.AreEqual(40, world.Reaction.Value);
        var calmWorld = new World { Reaction = DialogReactionReadResult.Of(40) };
        Pick("20", "", new Hostility { Answer = () => false }, world: calmWorld, text: "i:");
        Assert.AreEqual(30, calmWorld.Reaction.Value);
    }

    [TestMethod]
    public void A_string_that_moves_the_dialog_itself_returns_0_and_skips_the_check()
    {
        // FL and SU return 0 from the action interpreter (0x4164B9 and the other state stores), so the reply step returns before the check.
        var finalLine = new Hostility();
        var spoken = Pick("20", "fl 40", finalLine);
        Assert.AreEqual(0, finalLine.Asked.Count);
        Assert.AreEqual(DialogEndKind.NpcFinalLine, spoken.End!.Kind);
        Assert.AreEqual("Farewell.", spoken.NpcLine!.Text);

        var window = new Hostility();
        var schematics = new DialogSchematicsTests.Schematics();
        var opened = Pick("20", "su", window, schematics: schematics);
        Assert.AreEqual(0, window.Asked.Count);
        Assert.AreEqual(DialogEndKind.SchematicWindow, opened.End!.Kind);
        Assert.AreEqual(1, schematics.Opened.Count);
    }

    [TestMethod]
    public void Jo_uw_and_et_return_0_and_skip_the_check_as_fl_and_su_do()
    {
        // The other codes that move the dialog (0x4162A4, 0x41635C, 0x4163B1, 0x4166EA): the target node is entered whatever the hostility port would say.
        foreach (var action in new[] { "JO 0 40", "UW 0 40", "ET 2 40" })
        {
            var hostility = new Hostility();
            var skills = new DialogSkillTests.Skills();
            skills.Levels[2] = 9;
            skills.Trainings[2] = 1;
            var document = Read(Record("10", "?") + Record("11", "Go on.", iq: "1", response: "0", action: action) + Record("40", "Farewell."));
            var conversation = Start(document, new Ports(), Owner(), world: new World(), party: new DialogPartyTests.Party { Waiting = true }, skills: skills, hostile: hostility);
            Assert.IsNull(conversation.Failure, action);
            Assert.IsNull(conversation.Options[0].Block, action);
            conversation.Select(conversation.Options[0].Token);
            Assert.AreEqual(0, hostility.Asked.Count, action);
            Assert.AreEqual("Farewell.", conversation.NpcLine!.Text, action);
        }

        // A co before an fl in the same string returns 0 as well.
        var combat = new DialogCombatTests.Combat();
        var asked = new Hostility();
        var spoken = Pick("20", "co, fl 40", asked, combat: combat);
        Assert.AreEqual(0, asked.Asked.Count);
        Assert.AreEqual(DialogEndKind.NpcFinalLine, spoken.End!.Kind);
    }

    [TestMethod]
    public void The_reply_that_offers_no_choice_is_checked_too()
    {
        // No reply qualifies: the one fallback exit option is picked like a reply with an empty action string (GP5); the check still runs.
        var document = Read(Record("10", "?"));
        var hostility = new Hostility();
        var conversation = Start(document, new Ports(), Owner(), world: new World(), hostile: hostility);
        Assert.AreEqual(DialogOptionTextKind.Fallback, conversation.Options.Single().TextKind);
        conversation.Select(conversation.Options[0].Token);
        Assert.AreEqual(1, hostility.Asked.Count);
        Assert.AreEqual(DialogEndKind.HostileRefusal, conversation.End!.Kind);
    }

    [TestMethod]
    public void A_throwing_port_fails_the_conversation_and_without_the_port_nothing_is_checked()
    {
        var failed = Pick("20", "", new Throwing { Calm = true });
        Assert.AreEqual(DialogConversationFailureKind.QueryException, failed.Failure!.Kind);
        Assert.IsNull(failed.End);
        var unchecked_ = Pick("20", "", null);
        Assert.AreEqual("Bye.", unchecked_.NpcLine!.Text, "without the port the reply goes on as before");
    }
}
