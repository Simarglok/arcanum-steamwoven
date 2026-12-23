using System.Text;
using Arcanum.Data;
using Arcanum.Data.Fixes;
using Arcanum.Data.Messages;
using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Dialog.DialogConversationTests;

namespace Arcanum.Scripting.Tests.Dialog;

// WA and UW through the party port (ARC-WORLD-013). Records and phrases are invented synthetic fixtures.
[TestClass]
public sealed class DialogPartyTests
{
    private static readonly DialogParticipantId Pc = new(800);
    private static readonly DialogParticipantId Npc = new(900);

    [TestMethod]
    public void Wa_selects_replies_by_the_waiting_state()
    {
        var document = Read(
            Record("10", "?")
            + Record("11", "Come along again.", iq: "1", condition: "WA 1", response: "0")
            + Record("12", "Wait here.", iq: "1", condition: "wa 0", response: "0"));
        var party = new Party { Waiting = true };
        var conversation = Start(document, new Ports(), Owner(), party: party);
        Assert.AreEqual("Come along again.", conversation.Options.Single().Text);
        CollectionAssert.AreEqual(new[] { new DialogPartyQuery(Npc, Pc), new DialogPartyQuery(Npc, Pc) }, party.Queries, "one read per WA reply");

        party.Waiting = false;
        conversation.RefreshOptions();
        Assert.AreEqual("Wait here.", conversation.Options.Single().Text);
    }

    [TestMethod]
    public void Uw_continues_at_its_node_and_a_refusal_is_a_frontier()
    {
        var document = Read(
            Record("10", "?")
            + Record("11", "Follow me.", iq: "1", condition: "WA 1", response: "40", action: "LF 1 1, UW 0 30")
            + Record("30", "Again together.", action: "MM 2")
            + Record("40", "unused"));
        var party = new Party { Waiting = true };
        var world = new World();
        var ports = new Ports();
        var conversation = Start(document, ports, Owner(), world: world, party: party);
        var option = conversation.Options.Single();
        Assert.AreEqual(DialogOptionTransition.Join, option.Transition);
        Assert.AreEqual(new DialogNodeId(30), option.Target);

        Assert.AreEqual(DialogConversationSelectStatus.Continued, conversation.Select(option.Token).Status);
        Assert.AreEqual("Again together.", conversation.NpcLine!.Text);
        CollectionAssert.AreEqual(new[] { "UW:900>800" }, party.Commands);
        CollectionAssert.AreEqual(new[] { "MM:2" }, world.Commands);
        CollectionAssert.AreEqual(new[] { "LF:1:1:900" }, ports.Commands);
        Assert.AreEqual(new UnwaitCommand(Npc, Pc), conversation.Effects[1].Command);
        Assert.AreEqual(DialogCommandAttemptOutcome.Applied, conversation.Effects[1].Outcome);

        var refused = Start(document, new Ports(), Owner(), world: new World(), party: new Party { Waiting = true, Result = DialogJoinResult.Refused });
        Assert.AreEqual(DialogConversationSelectStatus.AtFrontier, refused.Select(refused.Options[0].Token).Status);
        Assert.AreEqual(DialogFrontierKind.JoinRefused, refused.Frontier!.Kind);
        Assert.AreEqual(DialogCommandAttemptOutcome.Rejected, refused.Effects.Last().Outcome);

        var rejected = Start(document, new Ports(), Owner(), world: new World(), party: new Party { Waiting = true, Result = DialogJoinResult.Rejected });
        rejected.Select(rejected.Options[0].Token);
        Assert.AreEqual(DialogConversationFailureKind.CommandRejected, rejected.Failure!.Kind);
    }

    [TestMethod]
    public void A_party_port_takes_jo_from_the_world_port()
    {
        var document = Read(Record("10", "?") + Record("11", "Come.", iq: "1", response: "0", action: "JO 0 30") + Record("30", "Together."));
        var party = new Party();
        var world = new World();
        var conversation = Start(document, new Ports(), Owner(), world: world, party: party);
        conversation.Select(conversation.Options[0].Token);
        Assert.AreEqual(new DialogNodeId(30), conversation.CurrentNode);
        CollectionAssert.AreEqual(new[] { "JO:900>800" }, party.Commands);
        Assert.AreEqual(0, world.Commands.Count);

        // JO needs only one of the two ports.
        var partyOnly = Start(document, new Ports(), Owner(), party: new Party());
        Assert.IsNull(partyOnly.Options[0].Block);
        Assert.AreEqual(DialogConversationSelectStatus.Continued, partyOnly.Select(partyOnly.Options[0].Token).Status);
    }

    [TestMethod]
    public void Without_a_party_port_wa_and_uw_stay_unadmitted()
    {
        var uw = Read(Record("10", "?") + Record("11", "x", iq: "1", response: "0", action: "UW 0 30") + Record("30", "!"));
        var blocked = Start(uw, new Ports(), Owner(), world: new World());
        Assert.AreEqual(DialogOptionBlockKind.UnsupportedOperation, blocked.Options[0].Block!.Kind);

        var wa = Read(Record("10", "?") + Record("11", "x", iq: "1", condition: "WA 1", response: "0"));
        Assert.AreEqual(DialogFrontierKind.UnsupportedOperation, Start(wa, new Ports(), Owner(), world: new World()).Frontier!.Kind);
    }

    /// <summary>ARC-SCRIPT-5410 (0x415BA0): the first operand of JO and UW is tested for 0 only; any other number forces. The node is entered as for the unforced form.</summary>
    [TestMethod]
    public void Any_first_operand_but_0_forces_the_join_or_the_unwait()
    {
        foreach (var (action, command) in new (string, DialogCommand)[]
        {
            ("JO 0 30", new JoinCommand(Npc, Pc)),
            ("JO 1 30", new JoinCommand(Npc, Pc, Force: true)),
            ("JO 300 30", new JoinCommand(Npc, Pc, Force: true)),
            ("UW 0 30", new UnwaitCommand(Npc, Pc)),
            ("UW 1 30", new UnwaitCommand(Npc, Pc, Force: true)),
            ("uw1 30", new UnwaitCommand(Npc, Pc, Force: true)),
        })
        {
            var document = Read(Record("10", "?") + Record("11", "x", iq: "1", response: "0", action: action) + Record("30", "!") + Record("31", "Bye.", iq: "1", response: "0"));
            var conversation = Start(document, new Ports(), Owner(), world: new World(), party: new Party());
            Assert.IsNull(conversation.Options[0].Block, action);
            Assert.AreEqual(DialogConversationSelectStatus.Continued, conversation.Select(conversation.Options[0].Token).Status, action);
            Assert.AreEqual(command, conversation.Effects.Single().Command, action);
            Assert.AreEqual(new DialogNodeId(30), conversation.CurrentNode, action);
        }
    }

    /// <summary>ARC-SCRIPT-5410: the original leaves blank reply rows behind a join whose node the DLG lacks; here the accepted join (and what follows it in the string) runs and the talk ends as a response of 0 ends it.</summary>
    [TestMethod]
    [DataRow("JO 1 99", true)]
    [DataRow("JO 300 0", true)]
    [DataRow("JO 300", true)] // no node, which reads 0; the installed 1605:294 as stored, before data fix DF7
    [DataRow("UW 0 99", false)]
    [DataRow("UW 0,30", false)] // the comma hides the node
    public void An_accepted_join_or_unwait_to_a_missing_node_ends_the_talk(string action, bool join)
    {
        var document = Read(Record("10", "?") + Record("11", "x", iq: "1", response: "30", action: action + " lf 5 1") + Record("30", "Not after a join."));
        var ports = new Ports();
        var conversation = Start(document, ports, Owner(), world: new World(), party: new Party());
        Assert.IsNull(conversation.Options[0].Block);
        Assert.AreEqual(DialogConversationSelectStatus.Ended, conversation.Select(conversation.Options[0].Token).Status);
        var exit = Start(Read(Record("10", "?") + Record("11", "x", iq: "1", response: "0")), new Ports(), Owner());
        exit.Select(exit.Options[0].Token);
        Assert.AreEqual(exit.End, conversation.End);
        Assert.AreEqual(join ? new JoinCommand(Npc, Pc, Force: true) : new UnwaitCommand(Npc, Pc), conversation.Effects[0].Command);
        CollectionAssert.AreEqual(new[] { "LF:5:1:900" }, ports.Commands);
    }

    /// <summary>ARC-SCRIPT-5410: a refused join to a missing node is an ordinary refusal: its line, then the reply's own response.</summary>
    [TestMethod]
    public void A_refused_join_to_a_missing_node_goes_on_at_the_replys_own_response()
    {
        var conversation = RefusedTalk(Refusable("40", "JO 300 0"), new Party { Result = DialogJoinResult.Refused, RefusalLines = (2100, 2199) }, new Ports());
        Assert.AreEqual(DialogConversationSelectStatus.Continued, conversation.Select(conversation.Options.Single().Token).Status);
        Assert.AreEqual((DialogNodeId?)new DialogNodeId(40), conversation.Options.Single().Target);
        Assert.AreEqual(DialogConversationSelectStatus.Continued, conversation.Select(conversation.Options.Single().Token).Status);
        Assert.AreEqual("As you wish.", conversation.NpcLine!.Text);
    }

    /// <summary>ARC-SCRIPT-5437 (data fix DF7, owner decision 2026-12-23): a join that lost its first operand is read with its node in both rule modes: the accepted one says the node's line and shows its replies,
    /// the refused one is unchanged.</summary>
    [TestMethod]
    public void A_join_given_its_node_by_the_data_fix_says_the_acceptance_or_the_refusal()
    {
        var stored = Encoding.Latin1.GetBytes(Record("10", "?") + Record("11", "Come.", iq: "1", response: "40", action: "jo 30") + Record("30", "Together.") + Record("31", "Good.", iq: "1", response: "0")
            + Record("40", "As you wish.") + Record("41", "x", iq: "1", response: "0"));
        var catalogue = new DlgDataFixCatalogue([new("DF7", "dlg/00001a.dlg", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stored)).ToLowerInvariant(), DlgFixOperation.NameJoinNode, 11)]);
        foreach (var profile in DataFixProfile.All)
        {
            var replies = Encoding.Latin1.GetString(catalogue.Apply("dlg/00001a.dlg", stored, profile).Bytes)[Record("10", "?").Length..];
            var accepted = RefusedTalk(replies, new Party(), new Ports());
            Assert.AreEqual(DialogConversationSelectStatus.Continued, accepted.Select(accepted.Options.Single().Token).Status, profile.Name);
            Assert.AreEqual(new JoinCommand(Npc, Pc, Force: true), accepted.Effects.Single().Command, "the join stays the forced one");
            Assert.AreEqual(((DialogNodeId?)new DialogNodeId(30), "Together.", "Good."), (accepted.CurrentNode, accepted.NpcLine!.Text, accepted.Options.Single().Text), profile.Name);

            var refused = RefusedTalk(replies, new Party { Result = DialogJoinResult.Refused, RefusalLines = (2100, 2199) }, new Ports());
            Assert.AreEqual(DialogConversationSelectStatus.Continued, refused.Select(refused.Options.Single().Token).Status, profile.Name);
            Assert.AreEqual((DialogNodeId?)new DialogNodeId(40), refused.Options.Single().Target, "the reply's own response");
            Assert.AreEqual(DialogConversationSelectStatus.Continued, refused.Select(refused.Options.Single().Token).Status, profile.Name);
            Assert.AreEqual("As you wish.", refused.NpcLine!.Text, profile.Name);
        }
    }

    [TestMethod]
    public void Unadmitted_party_forms_are_blocked_or_invalid()
    {
        foreach (var (action, kind) in new[]
        {
            ("UW 0 30, MM 1", DialogOptionBlockKind.UnsupportedOperation),
            ("JO 0 30, UW 0 30", DialogOptionBlockKind.UnsupportedOperation),
            ("UW 0 11", DialogOptionBlockKind.TargetUnsupported), // the reply itself as the node: its own uw is no NPC action
            ("WA 1", DialogOptionBlockKind.UnsupportedOperation),
        })
        {
            var document = Read(Record("10", "?") + Record("11", "x", iq: "1", response: "0", action: action) + Record("30", "!"));
            var party = new Party();
            var conversation = Start(document, new Ports(), Owner(), world: new World(), party: party);
            Assert.AreEqual(kind, conversation.Options[0].Block?.Kind, action);
            Assert.AreEqual(0, party.Commands.Count, action);
        }
        foreach (var condition in new[] { "WA 2", "WA -1" })
        {
            var document = Read(Record("10", "?") + Record("11", "x", iq: "1", condition: condition, response: "0"));
            Assert.AreEqual(DialogConversationFailureKind.InvalidOperation, Start(document, new Ports(), Owner(), party: new Party()).Failure!.Kind, condition);
        }
        var npcUnwait = Start(Read(Record("10", "?", action: "UW 0 10") + Record("11", "x", iq: "1", response: "0")), new Ports(), Owner(), party: new Party());
        Assert.AreEqual(DialogFrontierKind.UnsupportedOperation, npcUnwait.Frontier!.Kind);
    }

    [TestMethod]
    public void A_throwing_party_port_fails_the_conversation()
    {
        var wa = Read(Record("10", "?") + Record("11", "x", iq: "1", condition: "WA 1", response: "0"));
        var failed = Start(wa, new Ports(), Owner(), party: new Party { Throw = true });
        Assert.AreEqual(DialogConversationFailureKind.QueryException, failed.Failure!.Kind);

        var uw = Read(Record("10", "?") + Record("11", "x", iq: "1", response: "0", action: "UW 0 30") + Record("30", "!"));
        var party = new Party();
        var conversation = Start(uw, new Ports(), Owner(), party: party);
        party.Throw = true;
        conversation.Select(conversation.Options[0].Token);
        Assert.AreEqual(DialogConversationFailureKind.CommandIndeterminate, conversation.Failure!.Kind);
        Assert.AreEqual(DialogCommandAttemptOutcome.Indeterminate, conversation.Effects.Single().Outcome);
    }

    // ARC-SCRIPT-4639: the generated refusal is one NPC line of the reason (2900: low level) and one PC line 600..699.
    private static DialogConversation RefusedTalk(string replies, Party party, Ports ports, string overrides = "", IDialogHostilePort? hostile = null, IDialogSkillPort? skills = null)
    {
        var mes = MesFile.Parse(Encoding.ASCII.GetBytes("{600}{Fine.}{2900}{You are too green.}{6200}{Practise first.}{6300}{Find a teacher first.}")).File!;
        var files = GeneratedDialogFiles.Create(Enumerable.Repeat(mes, GeneratedDialogFiles.Count).ToArray()!);
        var greeter = new DialogGreetingTests.FakeGreeter(DialogGreetingTests.Facts(),
            new DialogGreetingSources(files, new MesFile?[4], overrides.Length == 0 ? null : Read(overrides)), [], DialogRuleProfile.Steamwoven, []);
        return DialogConversation.Start(Read(Record("10", "?") + replies),
            new DialogConversationRequest(new DialogNodeId(10), new DialogParticipants(new DialogId(700), Pc, Npc),
                new DialogScriptLine(0), new DialogPcFacts(DialogPcGender.Male, 8, false, 0), new DialogSpeakerNames("Ada", "Bram")),
            new DialogConversationPorts(ports, ports, Owner(), new World(), Greeting: greeter, Party: party, Hostile: hostile, Skills: skills));
    }

    private static string Refusable(string response, string action) =>
        Record("11", "Come.", iq: "1", response: response, action: action) + Record("30", "Together.", action: "MM 2")
        + Record("40", "As you wish.") + Record("41", "x", iq: "1", response: "0");

    private static Party Refusing() => new() { Waiting = true, Result = DialogJoinResult.Refused, RefusalLines = (2900, 2999) };

    [TestMethod]
    [DataRow("JO 0 30", "40")]
    [DataRow("UW 0 30", "40")]
    [DataRow("JO 0 30 lf 2 1", "40")]
    public void A_refused_join_says_the_refusal_and_one_reply_follows_the_replys_own_response(string action, string response)
    {
        var ports = new Ports();
        var conversation = RefusedTalk(Refusable(response, "LF 1 1, " + action), Refusing(), ports);

        Assert.AreEqual(DialogConversationSelectStatus.Continued, conversation.Select(conversation.Options.Single().Token).Status);
        Assert.AreEqual("You are too green.", conversation.NpcLine!.Text);
        var reply = conversation.Options.Single();
        Assert.AreEqual(("Fine.", DialogOptionTransition.Direct, (DialogNodeId?)new DialogNodeId(40)), (reply.Text, reply.Transition, reply.Target));
        // The rest of the string ran, the join node did not.
        CollectionAssert.AreEqual(action.Contains("lf", StringComparison.Ordinal) ? new[] { "LF:1:1:900", "LF:2:1:900" } : ["LF:1:1:900"], ports.Commands);
        Assert.AreEqual(DialogCommandAttemptOutcome.Rejected, conversation.Effects[1].Outcome);

        Assert.AreEqual(DialogConversationSelectStatus.Continued, conversation.Select(reply.Token).Status);
        Assert.AreEqual(new DialogNodeId(40), conversation.CurrentNode);
        Assert.AreEqual("As you wish.", conversation.NpcLine!.Text);
    }

    [TestMethod]
    [DataRow("0", DialogEndKind.ReturnToScript, 1)]
    [DataRow("-7", DialogEndKind.ReturnToScript, 7)]
    public void The_reply_after_a_refusal_ends_as_the_clicked_reply_would(string response, DialogEndKind kind, int line)
    {
        var conversation = RefusedTalk(Refusable(response, "JO 0 30"), Refusing(), new Ports());
        conversation.Select(conversation.Options.Single().Token);
        conversation.Select(conversation.Options.Single().Token);
        Assert.AreEqual((kind, line), (conversation.End!.Kind, conversation.End.ScriptLine!.Value.Value));
    }

    [TestMethod]
    public void The_npcs_override_record_speaks_the_refusal()
    {
        var conversation = RefusedTalk(Refusable("40", "JO 0 30"), Refusing(), new Ports(), overrides: Record("12028", "Not yet."));
        conversation.Select(conversation.Options.Single().Token);
        Assert.AreEqual("Not yet.", conversation.NpcLine!.Text);
    }

    [TestMethod]
    public void A_successful_join_runs_the_local_flag_after_it_and_enters_its_node()
    {
        var ports = new Ports();
        var conversation = RefusedTalk(Refusable("40", "JO 0 30 lf 2 1"), new Party(), ports);

        Assert.AreEqual(DialogConversationSelectStatus.Continued, conversation.Select(conversation.Options.Single().Token).Status);
        Assert.AreEqual(new DialogNodeId(30), conversation.CurrentNode);
        CollectionAssert.AreEqual(new[] { "LF:2:1:900" }, ports.Commands);
    }

    // ARC-SCRIPT-4647: a JO returns 0 from the action string, so an insult reply with one joins with no insult.
    [TestMethod]
    public void An_insult_reply_with_a_join_joins_without_the_insult()
    {
        var party = new Party();
        var conversation = RefusedTalk(Record("11", "i:", iq: "1", response: "40", action: "JO 0 30") + Record("30", "Together.")
            + Record("31", "y", iq: "1", response: "0") + Record("40", "x"), party, new Ports());

        Assert.AreEqual(DialogConversationSelectStatus.Continued, conversation.Select(conversation.Options.First().Token).Status);
        Assert.AreEqual(new DialogNodeId(30), conversation.CurrentNode);
        Assert.AreEqual(1, party.Commands.Count);
    }

    // ARC-SCRIPT-5409 (ledger DS5): the level's refusal comes first, then the training's; the ET node is not entered.
    [TestMethod]
    [DataRow(8, 3, "", "Practise first.")]
    [DataRow(8, 0, "", "Practise first.")]
    [DataRow(9, 0, "", "Find a teacher first.")]
    [DataRow(8, 1, "12061", "Not you.")]
    [DataRow(20, 0, "12062", "Not you.")]
    public void A_refused_expert_teacher_says_the_reason_and_one_reply_follows_the_replys_own_response(int level, int training, string overrideRecord, string line)
    {
        var ports = new Ports();
        var skills = new DialogSkillTests.Skills { Levels = { [2] = level }, Trainings = { [2] = training } };
        var conversation = RefusedTalk(Refusable("40", "LF 1 1, ET 2 30"), new Party(), ports,
            overrides: overrideRecord.Length == 0 ? "" : Record(overrideRecord, "Not you."), skills: skills);

        Assert.AreEqual(DialogConversationSelectStatus.Continued, conversation.Select(conversation.Options.Single().Token).Status);
        Assert.AreEqual(line, conversation.NpcLine!.Text);
        var reply = conversation.Options.Single();
        Assert.AreEqual(("Fine.", DialogOptionTransition.Direct, (DialogNodeId?)new DialogNodeId(40)), (reply.Text, reply.Transition, reply.Target));
        CollectionAssert.AreEqual(new[] { "LF:1:1:900" }, ports.Commands);

        Assert.AreEqual(DialogConversationSelectStatus.Continued, conversation.Select(reply.Token).Status);
        Assert.AreEqual("As you wish.", conversation.NpcLine!.Text);
    }

    [TestMethod]
    [DataRow("0", 1)]
    [DataRow("-7", 7)]
    public void The_reply_after_a_refused_expert_teacher_ends_as_the_clicked_reply_would(string response, int line)
    {
        var conversation = RefusedTalk(Refusable(response, "ET 2 30"), new Party(), new Ports(), skills: new DialogSkillTests.Skills());
        conversation.Select(conversation.Options.Single().Token);
        conversation.Select(conversation.Options.Single().Token);
        Assert.AreEqual((DialogEndKind.ReturnToScript, line), (conversation.End!.Kind, conversation.End.ScriptLine!.Value.Value));
    }

    internal sealed class Party : IDialogPartyPort
    {
        public bool Waiting { get; set; }
        public bool Throw { get; set; }
        public DialogJoinResult Result { get; init; } = DialogJoinResult.Accepted;
        public (int First, int Last)? RefusalLines { get; init; }
        public List<DialogPartyQuery> Queries { get; } = [];
        public List<string> Commands { get; } = [];

        public bool IsWaiting(DialogPartyQuery query)
        {
            if (Throw) throw new InvalidOperationException("party");
            Queries.Add(query);
            return Waiting;
        }

        public DialogJoinResult Execute(JoinCommand command) => Run($"JO:{command.Npc.Value}>{command.PlayerCharacter.Value}");
        public DialogJoinResult Execute(UnwaitCommand command) => Run($"UW:{command.Npc.Value}>{command.PlayerCharacter.Value}");

        private DialogJoinResult Run(string command)
        {
            if (Throw) throw new InvalidOperationException("party");
            Commands.Add(command);
            return Result;
        }
    }
}
