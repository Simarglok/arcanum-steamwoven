using System.Security.Cryptography;
using System.Text;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Data.Scripts;
using Arcanum.Data.Tests.Area;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Fixes;

/// <summary>ARC-DATA-022: DLG data fixes over invented synthetic files.</summary>
[TestClass]
public sealed class DataFixTests
{
    private static readonly byte[] SixFields = Encoding.Latin1.GetBytes("{1}{Six fields only.}{}{}{}{}\r\n");
    private static readonly byte[] EffectsInResponse = Encoding.Latin1.GetBytes(
        "{1}{Npc line.}{}{}{}{gf 7 1}{}\r\n{2}{Reply.}{}{1}{}{fl 3}{re -10}\r\n{3}{Last.}{}{}{}{}{}\r\n{4}{Plain.}{}{1}{}{0}{}\r\n{5}{Jump.}{}{1}{}{12 fl 3}{re 1}\r\n");

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    [TestMethod]
    public void Profiles_enable_every_fix_in_Steamwoven_and_none_in_Original()
    {
        foreach (var id in new[] { "DF1", "DF2", "DF3", "DF4", "DF5", "DF11", "DF13", "DF14", "MP7" })
        {
            Assert.IsTrue(DataFixProfile.Steamwoven.Applies(id), id);
            Assert.IsFalse(DataFixProfile.Original.Applies(id), id);
        }
        Assert.IsFalse(DataFixProfile.Steamwoven.Applies("DF99"));
        foreach (var id in new[] { "DF6", "DF7", "DF8", "DF9", "DF10", "DF12" }) Assert.IsTrue(DataFixProfile.All.All(profile => profile.Applies(id)), $"{id} has no switch");
        CollectionAssert.AreEquivalent(new[] { "DF6", "DF7", "DF8", "DF9", "DF10", "DF12" }, DataFixProfile.BothModesRows.ToArray());
        CollectionAssert.AreEquivalent(new[] { "DF1", "DF2", "DF3", "DF4", "DF5", "DF11", "DF13", "DF14", "MP7" }, DataFixProfile.Rows.ToArray(), "every switch row, and only those");
        Assert.IsFalse((DataFixProfile.Steamwoven with { Name = "mix", NpcLineEffectsInResponseLost = true }).Applies("DF2"));
        Assert.IsFalse((DataFixProfile.Steamwoven with { Name = "mix", MapPatchScriptZeroIgnored = true }).Applies("MP7"));
        Assert.IsFalse((DataFixProfile.Steamwoven with { Name = "mix", RepeatedDamageFlagsLost = true }).Applies("DF4"));
        // MP7 is the map patch's switch: a DLG catalogue entry for it is refused.
        Assert.ThrowsExactly<ArgumentException>(() => new DlgDataFixCatalogue([new("MP7", "dlg/00001a.dlg", Sha(SixFields), DlgFixOperation.CompleteLastRecord)]));
    }

    [TestMethod]
    public void A_fix_applies_only_to_the_exact_copy_it_was_written_for()
    {
        var catalogue = new DlgDataFixCatalogue([new("DF1", "dlg/00001a.dlg", Sha(SixFields), DlgFixOperation.CompleteLastRecord)]);
        var result = catalogue.Apply("dlg/00001a.dlg", SixFields, DataFixProfile.Steamwoven);
        Assert.AreEqual(DlgFixOutcome.Applied, result.Attempts.Single().Outcome);
        var document = DlgReader.Read(result.Bytes, ScriptContent.OriginalDialogs);
        Assert.AreEqual((1, DlgStopReason.EndOfInput), (document.Records.Count, document.StopReason));
        Assert.AreEqual(0, document.Records[0].Action.Length);
        Assert.AreEqual(0, DlgReader.Read(SixFields, ScriptContent.OriginalDialogs).Records.Count, "the input is not changed");

        // Another copy (a patch or a mod), another path, or the Original mode: nothing is touched.
        var other = SixFields.Concat(" "u8.ToArray()).ToArray();
        Assert.AreSame(other, catalogue.Apply("dlg/00001a.dlg", other, DataFixProfile.Steamwoven).Bytes);
        Assert.AreEqual(0, catalogue.Apply("dlg/00001a.dlg", other, DataFixProfile.Steamwoven).Attempts.Count);
        Assert.AreSame(SixFields, catalogue.Apply("dlg/00002a.dlg", SixFields, DataFixProfile.Steamwoven).Bytes);
        Assert.AreSame(SixFields, catalogue.Apply("dlg/00001a.dlg", SixFields, DataFixProfile.Original).Bytes);
    }

    [TestMethod]
    public void A_response_holding_actions_moves_to_the_effects_and_keeps_every_record()
    {
        var sha = Sha(EffectsInResponse);
        var catalogue = new DlgDataFixCatalogue(
        [
            new("DF2", "dlg/00001a.dlg", sha, DlgFixOperation.MoveResponseToActions, 1),
            new("DF3", "dlg/00001a.dlg", sha, DlgFixOperation.MoveResponseToActions, 2),
            new("DF3", "dlg/00001a.dlg", sha, DlgFixOperation.MoveResponseToActions, 4),  // a plain number: no defect
            new("DF3", "dlg/00001a.dlg", sha, DlgFixOperation.MoveResponseToActions, 9),  // no such record
            new("DF3", "dlg/00001a.dlg", sha, DlgFixOperation.MoveResponseToActions, 5),  // leading digits: a real jump
        ]);
        var result = catalogue.Apply("dlg/00001a.dlg", EffectsInResponse, DataFixProfile.Steamwoven);
        CollectionAssert.AreEqual(new[] { DlgFixOutcome.Applied, DlgFixOutcome.Applied, DlgFixOutcome.Refused, DlgFixOutcome.Refused, DlgFixOutcome.Refused },
            result.Attempts.Select(a => a.Outcome).ToArray());
        var document = DlgReader.Read(result.Bytes, ScriptContent.OriginalDialogs);
        string Field(int id, DlgFieldKind kind) => Encoding.Latin1.GetString(document.Records.Single(r => r.Id == id).Fields[(int)kind].Bytes.ToArray());
        Assert.AreEqual(5, document.Records.Count);
        Assert.AreEqual(("12 fl 3", "re 1"), (Field(5, DlgFieldKind.Response), Field(5, DlgFieldKind.Action)));
        Assert.AreEqual(("", "gf 7 1"), (Field(1, DlgFieldKind.Response), Field(1, DlgFieldKind.Action)), "an empty effects field takes the list as it is");
        Assert.AreEqual(("", "re -10, fl 3"), (Field(2, DlgFieldKind.Response), Field(2, DlgFieldKind.Action)), "a non-empty one gets it after a comma");
        Assert.AreEqual(("0", ""), (Field(4, DlgFieldKind.Response), Field(4, DlgFieldKind.Action)));
        Assert.AreEqual("Last.", Field(3, DlgFieldKind.Text));

        // Only the switches the profile turns on.
        var mixed = catalogue.Apply("dlg/00001a.dlg", EffectsInResponse, DataFixProfile.Steamwoven with { Name = "mix", ReplyFinalLineInResponseLost = true });
        Assert.AreEqual("DF2", mixed.Applied.Single().LedgerId);
    }

    // ARC-SCRIPT-5426
    [TestMethod]
    public void A_response_one_past_its_npc_line_is_lowered_in_both_modes()
    {
        var bytes = Encoding.Latin1.GetBytes("{9}{Npc.}{}{}{}{}{}\r\n{10}{A.}{}{1}{}{9}{}\r\n{11}{B.}{}{-4}{tr 3 -1}{10}{et 3 9}\r\n{12}{C.}{}{1}{}{11}{}\r\n"
            + "{13}{D.}{}{1}{}{10 x}{}\r\n{14}{E.}{}{1}{}{99}{}\r\n{15}{F.}{}{1}{}{0}{}\r\n{16}{Npc.}{}{}{}{10}{}\r\n");
        DlgDataFix Fix(int record) => new("DF6", "dlg/00001a.dlg", Sha(bytes), DlgFixOperation.LowerResponseToNpcRecord, record);
        foreach (var profile in DataFixProfile.All)
        {
            var result = new DlgDataFixCatalogue([Fix(11)]).Apply("dlg/00001a.dlg", bytes, profile);
            Assert.AreEqual(DlgFixOutcome.Applied, result.Attempts.Single().Outcome, profile.Name);
            Assert.AreEqual(Encoding.Latin1.GetString(bytes).Replace("{10}{et", "{9}{et"), Encoding.Latin1.GetString(result.Bytes), "only the response changes");
        }
        // Right already, the number before is no NPC line, not a plain number, a missing record, an exit, an NPC line, no such record.
        foreach (var record in new[] { 10, 12, 13, 14, 15, 16, 77 })
        {
            var result = new DlgDataFixCatalogue([Fix(record)]).Apply("dlg/00001a.dlg", bytes, DataFixProfile.Steamwoven);
            Assert.AreEqual(DlgFixOutcome.Refused, result.Attempts.Single().Outcome, $"{record}");
            Assert.AreSame(bytes, result.Bytes, $"{record}");
        }
    }

    // ARC-SCRIPT-5437
    [TestMethod]
    public void A_join_without_its_node_gets_it_in_both_modes()
    {
        var bytes = Encoding.Latin1.GetBytes("{10}{Npc.}{}{}{}{}{}\r\n{11}{A.}{}{5}{}{610}{jo 30}\r\n{12}{B.}{}{1}{}{610}{jo 0 30}\r\n{13}{C.}{}{1}{}{610}{jo 99}\r\n"
            + "{14}{D.}{}{1}{}{610}{jo 11}\r\n{15}{E.}{}{1}{}{610}{fl 30}\r\n{16}{F.}{}{1}{}{610}{jo 30, lf 5 1}\r\n{17}{G.}{}{1}{}{610}{}\r\n{30}{Yes.}{}{}{}{}{jo 30}\r\n");
        DlgDataFix Fix(int record) => new("DF7", "dlg/00001a.dlg", Sha(bytes), DlgFixOperation.NameJoinNode, record);
        foreach (var profile in DataFixProfile.All)
        {
            var result = new DlgDataFixCatalogue([Fix(11)]).Apply("dlg/00001a.dlg", bytes, profile);
            Assert.AreEqual(DlgFixOutcome.Applied, result.Attempts.Single().Outcome, profile.Name);
            Assert.AreEqual(Encoding.Latin1.GetString(bytes).Replace("{5}{}{610}{jo 30}", "{5}{}{610}{jo 1 30}"), Encoding.Latin1.GetString(result.Bytes), "only the action changes");
        }
        // Both operands, no such node, a player's node, another operation, more than the join, no action, an NPC line, no such record.
        foreach (var record in new[] { 12, 13, 14, 15, 16, 17, 30, 77 })
        {
            var result = new DlgDataFixCatalogue([Fix(record)]).Apply("dlg/00001a.dlg", bytes, DataFixProfile.Steamwoven);
            Assert.AreEqual(DlgFixOutcome.Refused, result.Attempts.Single().Outcome, $"{record}");
            Assert.AreSame(bytes, result.Bytes, $"{record}");
        }
    }

    // The offers of Magnus and Raven (DF11, ARC-SCRIPT-6935).
    [TestMethod]
    public void A_reply_that_asks_the_raised_companion_back_sets_the_flag_its_script_asks_for_in_Steamwoven_only()
    {
        var bytes = Encoding.Latin1.GetBytes("{1}{Npc.}{}{}{}{}{lf1 1, jo 0 5}\r\n{2}{A.}{}{5}{}{11}{lf 1, jo 0 5}\r\n{3}{B.}{}{-4}{}{11}{lf1 1, jo 0 5}\r\n{4}{C.}{}{1}{}{0}{}\r\n"
            + "{5}{D.}{}{1}{}{11}{lf30 1, jo 0 5}\r\n{6}{E.}{}{1}{}{11}{jo 0 5, lf1 1,}\r\n{7}{F.}{}{1}{}{11}{lf1 0, jo 0 5}\r\n{8}{G.}{}{1}{}{11}{lf 1 1, jo 0 5}\r\n");
        DlgDataFix Fix(int record) => new("DF11", "dlg/00001a.dlg", Sha(bytes), DlgFixOperation.SetAskedFlag, record);
        var both = new DlgDataFixCatalogue([Fix(2), Fix(3)]);
        var result = both.Apply("dlg/00001a.dlg", bytes, DataFixProfile.Steamwoven);
        Assert.AreEqual(2, result.Applied.Count());
        Assert.AreEqual(Encoding.Latin1.GetString(bytes).Replace("{5}{}{11}{lf 1,", "{5}{}{11}{lf30 1,").Replace("{-4}{}{11}{lf1 1,", "{-4}{}{11}{lf30 1,"), Encoding.Latin1.GetString(result.Bytes), "only the flag changes");
        Assert.AreSame(bytes, both.Apply("dlg/00001a.dlg", bytes, DataFixProfile.Original).Bytes);
        // An NPC line, no action, the right flag, the flag after the join, its other value, another writing, no such record.
        foreach (var record in new[] { 1, 4, 5, 6, 7, 8, 77 })
        {
            var refused = new DlgDataFixCatalogue([Fix(record)]).Apply("dlg/00001a.dlg", bytes, DataFixProfile.Steamwoven);
            Assert.AreEqual(DlgFixOutcome.Refused, refused.Attempts.Single().Outcome, $"{record}");
            Assert.AreSame(bytes, refused.Bytes, $"{record}");
        }
    }

    // The masters in Tulla (DF12)
    [TestMethod]
    public void Every_reply_to_an_offer_asks_for_the_five_spells_of_the_masters_college_in_both_modes()
    {
        var bytes = Encoding.Latin1.GetBytes("{9}{Npc.}{}{}{}{}{}\r\n{10}{A.}{}{5}{gf2411 0, ma30}{20}{}\r\n{11}{B.}{}{-4}{}{20}{et 3 9}\r\n{12}{C.}{}{1}{sc1 5, lf7 1}{20}{}\r\n"
            + "{13}{D.}{}{1}{sc12 5}{20}{}\r\n{14}{E.}{}{1}{ma30}{9}{}\r\n{20}{Offer.}{}{}{}{}{}\r\n{21}{F.}{}{1}{}{0}{in 5}\r\n");
        DlgDataFix Fix(int record) => new("DF12", "dlg/00001a.dlg", Sha(bytes), DlgFixOperation.AskFiveSpells, record) { College = 12 };
        foreach (var profile in DataFixProfile.All)
        {
            var result = new DlgDataFixCatalogue([Fix(20)]).Apply("dlg/00001a.dlg", bytes, profile);
            Assert.AreEqual(DlgFixOutcome.Applied, result.Attempts.Single().Outcome, profile.Name);
            Assert.AreEqual(Encoding.Latin1.GetString(bytes).Replace("{gf2411 0, ma30}", "{gf2411 0, ma30, sc12 5}").Replace("{-4}{}", "{-4}{sc12 5}").Replace("{sc1 5, lf7 1}", "{sc12 5, lf7 1}"),
                Encoding.Latin1.GetString(result.Bytes), "only the conditions of the replies to the offer change");
            var twice = new DlgDataFixCatalogue([Fix(20) with { Sha256 = Sha(result.Bytes) }]).Apply("dlg/00001a.dlg", result.Bytes, profile);
            Assert.AreEqual(DlgFixOutcome.Refused, twice.Attempts.Single().Outcome, "nothing is left to fix");
        }
        // No reply leads there, a player's record, no such record.
        foreach (var record in new[] { 10, 21, 77 })
            Assert.AreEqual(DlgFixOutcome.Refused, new DlgDataFixCatalogue([Fix(record)]).Apply("dlg/00001a.dlg", bytes, DataFixProfile.Steamwoven).Attempts.Single().Outcome, $"{record}");
    }

    // A second master while a test is pending (DF13)
    [TestMethod]
    public void Every_reply_to_the_unanswered_offer_asks_that_no_test_is_pending_in_Steamwoven()
    {
        var bytes = Encoding.Latin1.GetBytes("{9}{Npc.}{}{}{}{}{}\r\n{10}{A.}{}{5}{gf2411 0, ma 30}{20}{}\r\n{11}{B.}{}{5}{lf5 1, lf7 0}{20}{}\r\n{12}{C.}{}{5}{}{20}{re 1}\r\n"
            + "{13}{D.}{}{5}{gf2411 1}{9}{}\r\n{14}{E.}{}{1}{}{0}{}\r\n{20}{Offer.}{}{}{}{}{}\r\n{21}{F.}{}{1}{}{0}{}\r\n");
        DlgFixResult Apply(int record, DataFixProfile profile) =>
            new DlgDataFixCatalogue([new("DF13", "dlg/00001a.dlg", Sha(bytes), DlgFixOperation.AskNoPendingTest, record)]).Apply("dlg/00001a.dlg", bytes, profile);
        var result = Apply(20, DataFixProfile.Steamwoven);
        Assert.AreEqual(DlgFixOutcome.Applied, result.Attempts.Single().Outcome);
        Assert.AreEqual(Encoding.Latin1.GetString(bytes).Replace("{lf5 1, lf7 0}", "{lf5 1, lf7 0, gf2411 0}").Replace("{C.}{}{5}{}", "{C.}{}{5}{gf2411 0}"), Encoding.Latin1.GetString(result.Bytes));
        Assert.AreSame(bytes, Apply(20, DataFixProfile.Original).Bytes);
        // No reply leads there, a player's record, no such record.
        foreach (var record in new[] { 21, 14, 77 }) Assert.AreEqual(DlgFixOutcome.Refused, Apply(record, DataFixProfile.Steamwoven).Attempts.Single().Outcome, $"{record}");
    }

    // The medallion of a pending test, given again (DF14)
    [TestMethod]
    public void The_answer_to_a_pending_test_hands_over_the_medallion_in_Steamwoven()
    {
        var bytes = Encoding.Latin1.GetBytes("{9}{Npc.}{}{}{}{}{}\r\n{10}{A.}{}{5}{lf7 1}{20}{}\r\n{20}{Answer.}{}{}{}{}{ }\r\n{21}{F.}{}{1}{}{30}{}\r\n{30}{Busy.}{}{}{}{}{re 1}\r\n{31}{G.}{}{1}{}{0}{}\r\n");
        DlgFixResult Apply(int record, DataFixProfile profile) =>
            new DlgDataFixCatalogue([new("DF14", "dlg/00001a.dlg", Sha(bytes), DlgFixOperation.GiveMedallionAgain, record) { College = 13 }]).Apply("dlg/00001a.dlg", bytes, profile);
        var result = Apply(20, DataFixProfile.Steamwoven);
        Assert.AreEqual(DlgFixOutcome.Applied, result.Attempts.Single().Outcome);
        Assert.AreEqual(Encoding.Latin1.GetString(bytes).Replace("{Answer.}{}{}{}{}{ }", "{Answer.}{}{}{}{}{in-2845}"), Encoding.Latin1.GetString(result.Bytes));
        Assert.AreSame(bytes, Apply(20, DataFixProfile.Original).Bytes);
        // No reply leads there, a line that already does something, a player's record, no such record.
        foreach (var record in new[] { 9, 30, 10, 77 }) Assert.AreEqual(DlgFixOutcome.Refused, Apply(record, DataFixProfile.Steamwoven).Attempts.Single().Outcome, $"{record}");
    }

    [TestMethod]
    public void Completing_a_record_refuses_a_file_without_that_defect()
    {
        foreach (var text in new[] { "{1}{Complete.}{}{}{}{}{}", "{1}{Five.}{}{}{}", "{1}{Open seventh.}{}{}{}{}{", "" })
        {
            var bytes = Encoding.Latin1.GetBytes(text);
            var catalogue = new DlgDataFixCatalogue([new("DF1", "dlg/00001a.dlg", Sha(bytes), DlgFixOperation.CompleteLastRecord)]);
            var result = catalogue.Apply("dlg/00001a.dlg", bytes, DataFixProfile.Steamwoven);
            Assert.AreEqual(DlgFixOutcome.Refused, result.Attempts.Single().Outcome, text);
            Assert.AreSame(bytes, result.Bytes, text);
        }
    }

    [TestMethod]
    public void The_catalogue_refuses_malformed_entries()
    {
        var sha = new string('a', 64);
        foreach (var bad in new DlgDataFix[]
        {
            new("DF1", "DLG/00001a.dlg", sha, DlgFixOperation.CompleteLastRecord),
            new("DF1", "dlg\\00001a.dlg", sha, DlgFixOperation.CompleteLastRecord),
            new("DF1", "dlg/00001a.dlg", sha.ToUpperInvariant(), DlgFixOperation.CompleteLastRecord),
            new("DF1", "dlg/00001a.dlg", sha[1..], DlgFixOperation.CompleteLastRecord),
            new("DF1", "dlg/00001a.dlg", sha, DlgFixOperation.CompleteLastRecord, 3),
            new("DF2", "dlg/00001a.dlg", sha, DlgFixOperation.MoveResponseToActions),
            new("DF6", "dlg/00001a.dlg", sha, DlgFixOperation.LowerResponseToNpcRecord),
            new("DF7", "dlg/00001a.dlg", sha, DlgFixOperation.NameJoinNode),
            new("DF11", "dlg/00001a.dlg", sha, DlgFixOperation.SetAskedFlag),
            new("DF2", "dlg/00001a.dlg", sha, (DlgFixOperation)9, 1),
            new("DF12", "dlg/00001a.dlg", sha, DlgFixOperation.AskFiveSpells),
            new("DF12", "dlg/00001a.dlg", sha, DlgFixOperation.AskFiveSpells, 1) { College = 16 },
            new("DF12", "dlg/00001a.dlg", sha, DlgFixOperation.AskFiveSpells, 1) { College = -1 },
            new("DF7", "dlg/00001a.dlg", sha, DlgFixOperation.NameJoinNode, 1) { College = 3 },
            new("DF13", "dlg/00001a.dlg", sha, DlgFixOperation.AskNoPendingTest),
            new("DF13", "dlg/00001a.dlg", sha, DlgFixOperation.AskNoPendingTest, 1) { College = 3 },
            new("DF14", "dlg/00001a.dlg", sha, DlgFixOperation.GiveMedallionAgain),
            new("DF14", "dlg/00001a.dlg", sha, DlgFixOperation.GiveMedallionAgain, 1) { College = 16 },
            new("", "dlg/00001a.dlg", sha, DlgFixOperation.CompleteLastRecord),
            new("DF4", "dlg/00001a.dlg", sha, DlgFixOperation.CompleteLastRecord), // the spell reader's fix, not a DLG entry
            new("DF9", "dlg/00001a.dlg", sha, DlgFixOperation.CompleteLastRecord),
            new("DF1", "dlg/00001a.dlg", null!, DlgFixOperation.CompleteLastRecord),
            new("DF1", null!, sha, DlgFixOperation.CompleteLastRecord),
        })
            Assert.ThrowsExactly<ArgumentException>(() => new DlgDataFixCatalogue([bad]), bad.ToString());
        var fix = new DlgDataFix("DF1", "dlg/00001a.dlg", sha, DlgFixOperation.CompleteLastRecord);
        Assert.ThrowsExactly<ArgumentException>(() => new DlgDataFixCatalogue([fix, fix]));
        Assert.AreEqual(64, DlgDataFixCatalogue.Installed.Fixes.Count);
    }

    [TestMethod]
    public void Script_content_applies_the_fixes_of_the_rules_it_is_given()
    {
        var root = Directory.CreateTempSubdirectory("arc-data-022-");
        try
        {
            File.WriteAllBytes(Path.Combine(root.FullName, "tig.dat"), AreaIdentityTests.Dat());
            Directory.CreateDirectory(Path.Combine(root.FullName, "modules", "Mod"));
            Directory.CreateDirectory(Path.Combine(root.FullName, "scr"));
            Directory.CreateDirectory(Path.Combine(root.FullName, "dlg"));
            File.WriteAllBytes(Path.Combine(root.FullName, "scr", "00001a.scr"), new byte[64]);
            File.WriteAllBytes(Path.Combine(root.FullName, "dlg", "00001a.dlg"), SixFields);
            var nul = Encoding.Latin1.GetBytes("{1}{nul\0}{}{}{}{}");
            File.WriteAllBytes(Path.Combine(root.FullName, "scr", "00002b.scr"), new byte[64]);
            File.WriteAllBytes(Path.Combine(root.FullName, "dlg", "00002b.dlg"), nul);
            var slip = Encoding.Latin1.GetBytes("{1}{Npc.}{}{}{}{}{}{2}{A.}{}{1}{}{2}{}");
            File.WriteAllBytes(Path.Combine(root.FullName, "scr", "00003c.scr"), new byte[64]);
            File.WriteAllBytes(Path.Combine(root.FullName, "dlg", "00003c.dlg"), slip);
            var catalogue = new DlgDataFixCatalogue([new("DF1", "dlg/00001a.dlg", Sha(SixFields), DlgFixOperation.CompleteLastRecord),
                new("DF1", "dlg/00002b.dlg", Sha(nul), DlgFixOperation.CompleteLastRecord),
                new("DF6", "dlg/00003c.dlg", Sha(slip), DlgFixOperation.LowerResponseToNpcRecord, 2)]);
            using var content = ScriptContent.Open(ContentMountPlan.Discover(root.FullName, "Mod").Plan!, fixes: catalogue).Content!;
            var raw = content.Dialog(1);
            Assert.AreEqual((ScriptContentStatus.Empty, 0), (raw.Status, raw.Fixes.Count), "no rules: the retail read");
            Assert.AreEqual(ScriptContentStatus.Empty, content.Dialog(1, DataFixProfile.Original).Status);
            var fixedRead = content.Dialog(1, DataFixProfile.Steamwoven);
            Assert.AreEqual(ScriptContentStatus.Read, fixedRead.Status, fixedRead.Detail);
            Assert.AreEqual("DF1", fixedRead.Fixes.Single().Fix.LedgerId);
            Assert.AreEqual((2, 0), (content.Dialog(3).Document!.Records[1].ResponseValue, content.Dialog(3).Fixes.Count), "no rules: no fix of both modes either");
            foreach (var profile in DataFixProfile.All) Assert.AreEqual(1, content.Dialog(3, profile).Document!.Records[1].ResponseValue, profile.Name);
            Assert.IsTrue(content.VerifySeen(), "change detection is on the stored file");
            // A read the reader refuses still reports the fixes that matched.
            var refused = content.Dialog(2, DataFixProfile.Steamwoven);
            Assert.AreEqual((ScriptContentStatus.Invalid, DlgFixOutcome.Refused), (refused.Status, refused.Fixes.Single().Outcome));
            Assert.IsFalse(content.Changed);
        }
        finally { root.Delete(true); }
    }
}
