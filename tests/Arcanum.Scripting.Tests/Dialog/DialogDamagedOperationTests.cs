using System.Text;
using Arcanum.Data;
using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static Arcanum.Scripting.Tests.Dialog.DialogConversationTests;

namespace Arcanum.Scripting.Tests.Dialog;

// ARC-SCRIPT-5413 (ledger DSC1-DSC7): damaged operation strings are read as the original's scanner (0x4150D0, 0x415BA0, 0x4167C0) reads them. Each form is one the installed
// files hold; the records here are invented synthetic fixtures.
[TestClass]
public sealed class DialogDamagedOperationTests
{
    [TestMethod]
    [DataRow("lf61", "LocalFlag 29 0", DisplayName = "the value glued to the number: it reads 0, and the number wraps onto the 32 flags")]
    [DataRow("lf241 1, gf2471 1", "LocalFlag 17 1, GlobalFlag 2471 True", DisplayName = "a flag number out of range wraps")]
    [DataRow("lf 14", "LocalFlag 14 0", DisplayName = "a missing second operand is 0")]
    [DataRow("gf????", "GlobalFlag 0 False", DisplayName = "no number at all is 0")]
    [DataRow("rq - 1143", "QuellGate 0", DisplayName = "a sign apart from its number reads 0")]
    [DataRow("qb1001 1ch -14", "QuestGate 1001 1 AtMost, StatGate 7 -14 Signed", DisplayName = "the next code glued to the operand")]
    [DataRow("qa1043, 1lf3 0", "QuestGate 1043 0 AtLeast, LocalFlag 3 0", DisplayName = "a comma ends the operands and a stray number is skipped")]
    [DataRow("0", "", DisplayName = "a stray number alone is no condition")]
    [DataRow("ss12, 22-13", "StoryGate 12", DisplayName = "stray numbers are skipped")]
    [DataRow("ss 8.ss -8", "StoryGate 8, StoryGate -8", DisplayName = "a point is skipped")]
    [DataRow("in 5604, l9 1", "ItemGate 5604 False False, Never", DisplayName = "a lone letter makes an unknown code")]
    [DataRow("$500", "Never", DisplayName = "a single money sign makes an unknown code")]
    [DataRow("st 15, lf1 1", "Never", DisplayName = "an unknown code is false and ends the reading")]
    [DataRow("mm10", "Never", DisplayName = "an action's code in a condition")]
    [DataRow("gf5 2", "Never", DisplayName = "a value a flag cannot have")]
    [DataRow("lf1 1 q", "LocalFlag 1 1, Never", DisplayName = "one character left at the end")]
    public void A_damaged_condition_reads_as_the_original_scans_it(string text, string expected) => Assert.AreEqual(expected, Describe(text, ConversationField.PlayerCondition));

    [TestMethod]
    [DataRow("re - 5", "Reaction Adjust 0", DisplayName = "a sign apart from its number: an adjustment of 0")]
    [DataRow("re+ 5 ", "Reaction Adjust 0")]
    [DataRow("re + 15, lf 13 1", "Reaction Adjust 0, LocalFlag 13 1")]
    [DataRow("tr 2 2, $$ - 500, rq2179", "SkillTraining 2 2, Gold 0, QuellRumor 2179")]
    [DataRow("$$-500qu1042 2", "Gold -500, Quest 1042 2", DisplayName = "the next code glued to the operand")]
    [DataRow("lf13 0. Lf9 1", "LocalFlag 13 0, LocalFlag 9 1", DisplayName = "a point is skipped")]
    [DataRow("co.fl 522", "Combat, FinalLine 522")]
    [DataRow("lv, fl", "CompanionAction Leave, FinalLine 0", DisplayName = "a final line without a node")]
    [DataRow("fl  ,co", "FinalLine 0, Combat")]
    [DataRow("qu10361 ", "", DisplayName = "a quest number glued to its state raises nothing")]
    [DataRow("gf1046 2", "GlobalFlag 1046 False, GlobalFlag 1047 True", DisplayName = "a flag value of 2 is the next flag's bit")]
    [DataRow("ma + 200", "", DisplayName = "a condition's code in an action")]
    [DataRow("lf1 1, co, st 5, lf2 1", "LocalFlag 1 1", DisplayName = "an unknown code ends the string and drops the co before it")]
    [DataRow("70 ", "", DisplayName = "a stray number alone is no action")]
    [DataRow("ADD BLESSING", "", DisplayName = "words are a remark")]
    [DataRow("script-walk away ", "", DisplayName = "words are a remark, not sc and ri")]
    public void A_damaged_action_reads_as_the_original_scans_it(string text, string expected) => Assert.AreEqual(expected, Describe(text, ConversationField.PlayerAction));

    [TestMethod]
    public void A_damaged_condition_hides_its_own_reply_and_the_talk_goes_on()
    {
        var conversation = Start(Read(Record("10", "?") + Record("11", "Strong.", iq: "1", condition: "st 15", response: "0") + Record("12", "Bye.", iq: "1", condition: "0", response: "0")), new Ports(), Owner());
        Assert.IsNull(conversation.Failure);
        Assert.IsNull(conversation.Frontier);
        Assert.AreEqual("Bye.", conversation.Options.Single().Text);
    }

    [TestMethod]
    public void A_remark_in_an_action_leaves_the_reply_its_own_response()
    {
        // The original opens the repair window here (sc, ri, unknown); both modes run the response instead (owner decision 2026-12-23).
        var windows = new DialogWindowTests.Windows(DialogWindowKind.ItemRepair);
        var conversation = Start(Read(Record("10", "?") + Record("11", "Farewell.", iq: "1", response: "-6", action: "script-walk away ")), new Ports(), Owner(), windows: windows);
        conversation.Select(conversation.Options.Single().Token);
        Assert.AreEqual(new DialogConversationEnd(DialogEndKind.ReturnToScript, new DialogScriptLine(6)), conversation.End);
        Assert.AreEqual(0, windows.Opened.Count);
    }

    [TestMethod]
    public void A_final_line_without_a_node_ends_the_talk_blank()
    {
        var conversation = Start(Read(Record("10", "?") + Record("11", "Go.", iq: "1", response: "10", action: "fl")), new Ports(), Owner());
        Assert.AreEqual(DialogConversationSelectStatus.Ended, conversation.Select(conversation.Options.Single().Token).Status);
        Assert.AreEqual((DialogEndKind.NpcFinalLine, string.Empty), (conversation.End!.Kind, conversation.NpcLine!.Text));
    }

    [TestMethod]
    [DataRow("20", "")]
    [DataRow("0", "jo 0 20")]
    public void A_reply_to_a_players_record_says_its_text_and_offers_the_replies_behind_it(string response, string action)
    {
        // 0x416840 has no role test. The original crashes for a female PC, whose text slot holds the gender number: both genders get the record's text.
        foreach (var gender in new[] { DialogPcGender.Male, DialogPcGender.Female })
        {
            var world = new World();
            var conversation = Start(Read(Record("10", "?") + Record("11", "Go.", iq: "1", response: response, action: action)
                + Record("19", "!") + Record("20", "Taken as a line.", iq: "5", condition: "ar-21", response: "10", action: "mm 7") + Record("21", "Next.", iq: "1", response: "0")),
                new Ports(), Owner(), world: world, gender: gender);
            Assert.IsNull(conversation.Options.Single().Block);
            conversation.Select(conversation.Options.Single().Token);
            Assert.AreEqual("Taken as a line.", conversation.NpcLine!.Text);
            Assert.AreEqual("Next.", conversation.Options.Single().Text);
            Assert.AreEqual("MM:7", world.Commands[^1]);
        }
    }

    [TestMethod]
    public void A_gender_field_is_read_as_a_number()
    {
        // An operation in the gender field reads 0: a reply of the female PC only. 2 is nobody's.
        foreach (var (gender, expected) in new[] { (DialogPcGender.Male, "Any."), (DialogPcGender.Female, "Her.|Any.") })
        {
            var conversation = Start(Read(Record("10", "?", "?") + Record("11", "Her.", "lf1 1", "1", response: "0") + Record("12", "None.", "2", "1", response: "0") + Record("13", "Any.", iq: "1", response: "0")),
                new Ports(), Owner(), gender: gender);
            Assert.AreEqual(expected, string.Join('|', conversation.Options.Select(o => o.Text)));
        }
    }

    [TestMethod]
    public void A_lone_at_sign_is_text()
    {
        var conversation = Start(Read(Record("10", "@pcname@, write to someone@example.org") + Record("11", "a@b", iq: "1", response: "0")), new Ports(), Owner());
        StringAssert.EndsWith(conversation.NpcLine!.Text, ", write to someone@example.org");
        Assert.IsFalse(conversation.NpcLine.Text.Contains("pcname", StringComparison.Ordinal));
        Assert.AreEqual("a@b", conversation.Options.Single().Text);
    }

    [TestMethod, TestCategory("RealData"), TestCategory("DlgRealData")]
    public void No_installed_condition_or_npc_action_is_refused_and_the_remark_rule_reads_three_actions()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in DLG check; this is not a synthetic pass.");
        using var stack = Arcanum.Data.Content.ContentStack.Open(Arcanum.Data.Content.ContentMountPlan.Discover(root).Plan!).Stack!;
        var remarks = new List<string>();
        var refused = new List<string>();
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".dlg", StringComparison.Ordinal)))
        {
            var file = key[(key.LastIndexOf('/') + 1)..][..5];
            foreach (var record in DlgReader.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!, new DlgReaderOptions { Mode = DlgReadMode.Original }).Records)
            {
                var npc = record.Role == DlgRecordRole.Npc;
                var bytes = record.Action.Bytes;
                if (Enumerable.Range(0, bytes.Count).Any(i => DialogConversationGrammar.WordEnd(bytes, i) - i > 2)) remarks.Add($"{file}:{record.Id}");
                try { Parse(record, npc ? record.Action : record.Condition, npc ? ConversationField.NpcAction : ConversationField.PlayerCondition); }
                catch (DialogOperationParseException exception) { refused.Add($"{file}:{record.Id} {exception.Kind}"); }
            }
        }
        CollectionAssert.AreEqual(new[] { "01941:79", "02343:81", "02343:111" }, remarks);
        Assert.AreEqual(string.Empty, string.Join(", ", refused));
    }

    private static IReadOnlyList<ConversationOperation> Parse(DlgRecord record, DlgField field, ConversationField role) =>
        DialogConversationGrammar.Parse(record, field, role, new DialogConversationOptions(), party: true, skills: true, fate: true, reputations: true, schematics: true, stores: true, gold: true, quests: true,
            combat: true, story: true, areas: true, mapArea: true, stats: true, items: true, itemTake: true, companion: true, counters: true, colleges: true, followerNames: true, kill: true, experience: true,
            windows: true, newspaper: true, origin: true);

    // The operations as "Name operand operand": the record type without its prefix and its values without the source.
    private static string Describe(string text, ConversationField role)
    {
        var record = Read(Record("10", "?") + Record("11", "x", iq: "1", condition: text, action: text)).Records[1];
        var parsed = Parse(record, role == ConversationField.PlayerCondition ? record.Condition : record.Action, role);
        return string.Join(", ", parsed.Select(operation => operation.GetType().Name["Conversation".Length..] + string.Concat(
            operation.GetType().GetProperties().Where(p => p.Name != "Source").Select(p => new StringBuilder(" ").Append(p.GetValue(operation)).ToString()))));
    }
}
