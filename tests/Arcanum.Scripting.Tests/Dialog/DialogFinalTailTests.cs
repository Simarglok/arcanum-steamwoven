using Arcanum.Data;
using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Dialog.DialogConversationTests;

namespace Arcanum.Scripting.Tests.Dialog;

// ARC-SCRIPT-5411 (0x415BA0 case 3, 0x413A30; ledger FLT1-FLT3): the string of a reply goes on behind its final line. The records are invented synthetic fixtures in the forms of the installed replies.
[TestClass]
public sealed class DialogFinalTailTests
{
    private static DialogConversation Begin(string action, Ports ports, World world, DialogGoldTests.Gold gold, DialogReputationTests.Reputations reputations, DialogCombatTests.Combat combat,
        DialogConversationOptions? options = null) =>
        DialogConversation.Start(
            Read(Record("10", "?") + Record("11", "Take it.", iq: "1", response: "20", action: action) + Record("20", "Unused.") + Record("40", "Farewell.", action: "qu 1005 2") + Record("41", "Fight!", action: "co, lf 7 1")),
            new DialogConversationRequest(new DialogNodeId(10), new DialogParticipants(new DialogId(700), new DialogParticipantId(800), new DialogParticipantId(900)),
                new DialogScriptLine(0), new DialogPcFacts(DialogPcGender.Male, 8, false, 0), new DialogSpeakerNames("Ada", "Bram")),
            new DialogConversationPorts(ports, ports, Owner(), world, Gold: gold, Combat: combat, Reputations: reputations), options);

    private static string Name(DialogCommand command) => command.GetType().Name.Replace("Command", string.Empty, StringComparison.Ordinal);

    [TestMethod]
    [DataRow("$$-500, fl 40, co, gf 4 1", "Gold QuestState GlobalFlagWrite StartCombat", "Farewell.")]
    [DataRow("fl 40, co, rp 1001", "QuestState Reputation StartCombat", "Farewell.")]
    [DataRow("lf 1 1, fl 40, co, lf 3 1", "LocalFlagWrite QuestState LocalFlagWrite StartCombat", "Farewell.")]
    [DataRow("fl 40, lf 3 1", "QuestState LocalFlagWrite", "Farewell.")]
    [DataRow("fl 40 lf 3 1", "QuestState LocalFlagWrite", "Farewell.")]
    [DataRow("lf 1 1, fl, re -10", "LocalFlagWrite Reaction", "", DisplayName = "behind a final line without a node")]
    [DataRow("co, fl 40, gf 4 1", "QuestState GlobalFlagWrite StartCombat", "Farewell.")]
    [DataRow("fl 41, co, gf 4 1", "LocalFlagWrite StartCombat GlobalFlagWrite StartCombat", "Fight!", DisplayName = "the final record's own string ends, with its attack, before the tail")]
    [DataRow("fl 40, co, lf 3 1, st 5", "QuestState LocalFlagWrite", "Farewell.", DisplayName = "an unknown code behind the tail drops the co (DSC2)")]
    public void The_operations_behind_a_final_line_run_after_it_and_the_attack_last(string action, string order, string line)
    {
        var gold = new DialogGoldTests.Gold(1000);
        var conversation = Begin(action, new Ports(), new World(), gold, new DialogReputationTests.Reputations(), new DialogCombatTests.Combat());
        Assert.IsNull(conversation.Options[0].Block);
        Assert.AreEqual(DialogOptionTransition.FinalLine, conversation.Options[0].Transition);
        Assert.AreEqual(DialogConversationSelectStatus.Ended, conversation.Select(conversation.Options[0].Token).Status);
        Assert.AreEqual(DialogEndKind.NpcFinalLine, conversation.End!.Kind);
        Assert.AreEqual(line, conversation.NpcLine!.Text);
        Assert.AreEqual(order, string.Join(' ', conversation.Effects.Select(effect => Name(effect.Command))));
    }

    [TestMethod]
    public void A_payment_and_the_tail_happen_once()
    {
        var (ports, world, gold, reputations, combat) = (new Ports(), new World(), new DialogGoldTests.Gold(1000), new DialogReputationTests.Reputations(), new DialogCombatTests.Combat());
        var conversation = Begin("$$-500, fl 40, co, rp 1001, lf 3 1, re -10", ports, world, gold, reputations, combat);
        var token = conversation.Options[0].Token;
        conversation.Select(token);
        Assert.AreNotEqual(DialogConversationSelectStatus.Ended, conversation.Select(token).Status, "the reply is spent");
        Assert.AreEqual(-500, gold.Moved.Single().Amount);
        CollectionAssert.AreEqual(new[] { "+1001" }, reputations.Commands);
        CollectionAssert.AreEqual(new[] { "QU:1005:2:900", "LF:3:1:900" }, ports.Commands);
        CollectionAssert.AreEqual(new[] { "RE:Adjust:-10" }, world.Commands);
        Assert.AreEqual(1, combat.Started.Count);
    }

    [TestMethod]
    public void A_refused_operation_of_the_tail_fails_the_talk_without_the_attack()
    {
        var combat = new DialogCombatTests.Combat();
        var conversation = Begin("fl 40, co, lf 3 1", new Ports { RejectAt = 2 }, new World(), new DialogGoldTests.Gold(0), new DialogReputationTests.Reputations(), combat);
        conversation.Select(conversation.Options[0].Token);
        Assert.AreEqual(DialogConversationFailureKind.CommandRejected, conversation.Failure?.Kind);
        Assert.AreEqual(0, combat.Started.Count);
    }

    [TestMethod]
    public void The_effects_of_the_tail_count_before_anything_runs()
    {
        // The final line's own effect, the co and the tail's flag: three effects.
        foreach (var (budget, runs) in new[] { (2, false), (3, true) })
        {
            var ports = new Ports();
            var conversation = Begin("fl 40, co, lf 3 1", ports, new World(), new DialogGoldTests.Gold(0), new DialogReputationTests.Reputations(), new DialogCombatTests.Combat(),
                new DialogConversationOptions { MaxEffects = budget });
            conversation.Select(conversation.Options[0].Token);
            Assert.AreEqual(runs ? null : DialogFrontierKind.EffectLimit, conversation.Frontier?.Kind);
            Assert.AreEqual(runs ? 2 : 0, ports.Commands.Count);
        }
    }

    [TestMethod]
    [DataRow("fl 40, fl 41")]
    [DataRow("fl 40, jo 0 20")]
    [DataRow("fl 40, qu 1005 2")]
    [DataRow("fl 40, $$ 5")]
    public void A_tail_no_installed_reply_has_stays_blocked(string action)
    {
        var conversation = Begin(action, new Ports(), new World(), new DialogGoldTests.Gold(0), new DialogReputationTests.Reputations(), new DialogCombatTests.Combat());
        Assert.AreEqual(DialogOptionBlockKind.UnsupportedOperation, conversation.Options[0].Block?.Kind);
    }
}
