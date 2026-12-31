using System.Text;
using Arcanum.Data;
using Arcanum.Data.Messages;
using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Dialog.DialogConversationTests;

namespace Arcanum.Scripting.Tests.Dialog;

/// <summary>ARC-SCRIPT-6927 (ledger IQ1, R6927-1 to R6927-4): a talk reads its PC's facts anew for every reply list and every generated phrase, and a picked reply is not measured against them again. Invented dialog records.</summary>
[TestClass]
public sealed class DialogPresentPcFactsTests
{
    // Node 10: a reply for intelligence 5 and up and one for 4 and below, both to node 20; node 20 asks for 12 and up, 11 and below, 4 and below.
    private const string Records = "{10}{Hello.}{}{}{}{}{}{11}{Clever.}{}{5}{}{20}{}{12}{Dull.}{}{-4}{}{20}{}"
        + "{20}{Well?}{}{}{}{}{}{21}{Twelve.}{}{12}{}{0}{}{22}{Eleven.}{}{-11}{}{0}{}{23}{Four.}{}{-4}{}{0}{}";

    private DialogPcFacts _pc = new(DialogPcGender.Male, 8, false, 0);

    private DialogConversation Start(string records, IDialogGreetingPort? port = null)
    {
        var ports = new Ports();
        return DialogConversation.Start(Read(records),
            new DialogConversationRequest(new DialogNodeId(10), new DialogParticipants(new DialogId(700), new DialogParticipantId(800), new DialogParticipantId(900)),
                new DialogScriptLine(0), new DialogPcSource(() => _pc), new DialogSpeakerNames("Ada", "Bram")),
            new DialogConversationPorts(ports, ports, Owner(), new World(), Greeting: port));
    }

    private static string Offered(DialogConversation talk) => string.Join("|", talk.Options.Select(option => option.Text));

    [TestMethod]
    [DataRow(12, "Twelve.")]
    [DataRow(8, "Eleven.")]
    [DataRow(4, "Eleven.|Four.")]
    public void The_next_node_lists_the_replies_of_the_intelligence_the_pc_has_by_then(int later, string expected)
    {
        var talk = Start(Records);
        Assert.AreEqual("Clever.", Offered(talk));
        _pc = _pc with { Intelligence = later };
        Assert.AreEqual(DialogConversationSelectStatus.Continued, talk.Select(talk.Options.Single().Token).Status, "a listed reply is not measured again (0x413130)");
        Assert.AreEqual(new DialogNodeId(20), talk.CurrentNode);
        Assert.AreEqual(expected, Offered(talk));
    }

    [TestMethod]
    public void A_dumb_background_lists_the_replies_of_intelligence_1()
    {
        _pc = _pc with { Intelligence = 14, IsDumb = true };
        var talk = Start(Records);
        Assert.AreEqual("Dull.", Offered(talk));
        talk.Select(talk.Options.Single().Token);
        Assert.AreEqual("Eleven.|Four.", Offered(talk));
    }

    [TestMethod]
    public void A_generated_phrase_is_dull_or_not_by_the_intelligence_at_its_node()
    {
        var files = new MesFile?[GeneratedDialogFiles.Count];
        files[(int)GeneratedDialogFile.PcToMale] = MesFile.Parse(Encoding.Latin1.GetBytes("{400}{clever bye}")).File!;
        files[(int)GeneratedDialogFile.DumbPcToMale] = MesFile.Parse(Encoding.Latin1.GetBytes("{400}{dull bye}")).File!;
        var greeter = new DialogGreetingTests.FakeGreeter(DialogGreetingTests.Facts(), new DialogGreetingSources(GeneratedDialogFiles.Create(files), new MesFile?[4], null), [], DialogRuleProfile.Steamwoven, []);
        var talk = Start("{10}{Hello.}{}{}{}{}{}{11}{Go on.}{}{1}{}{20}{}{20}{Well?}{}{}{}{}{}{21}{e:}{}{1}{}{0}{}{22}{Back.}{}{1}{}{30}{}{30}{So?}{}{}{}{}{}{31}{e:}{}{1}{}{0}{}", greeter);
        talk.Select(talk.Options.Single().Token);
        Assert.AreEqual("clever bye|Back.", Offered(talk));
        _pc = _pc with { Intelligence = 4 };
        talk.Select(talk.Options[1].Token);
        Assert.AreEqual("dull bye", Offered(talk));
    }
}
