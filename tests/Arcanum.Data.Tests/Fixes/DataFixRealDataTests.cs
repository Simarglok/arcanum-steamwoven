using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Data.Scripts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Data.Tests.Fixes;

/// <summary>Opt-in check of the installed fix catalogue (DAT_ROOT = the game folder, module Arcanum): every fix matches
/// its file and applies in Steamwoven, and in Original only a fix of both modes does. Asserts structure only, no game text.</summary>
[TestClass]
public sealed class DataFixRealDataTests
{
    [TestMethod, TestCategory("RealData")]
    public void Every_installed_fix_matches_its_file_and_applies_only_in_Steamwoven()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in data fix check; this is not a synthetic pass.");
        var plan = ContentMountPlan.Discover(root).Plan!;
        using var content = ScriptContent.Open(plan).Content!;
        using var stack = ContentStack.Open(plan).Stack!;
        foreach (var path in DlgDataFixCatalogue.Installed.Fixes.Where(fix => !DataFixProfile.BothModesRows.Contains(fix.LedgerId)).Select(fix => fix.Path).Distinct())
        {
            var number = content.Names.Names.Single(name => name.DialogPath == path).Number;
            var original = content.Dialog(number, DataFixProfile.Original);
            var steamwoven = content.Dialog(number, DataFixProfile.Steamwoven);
            var expected = DlgDataFixCatalogue.Installed.Fixes.Where(fix => fix.Path == path).ToArray();
            Assert.AreEqual(0, original.Fixes.Count, path);
            CollectionAssert.AreEqual(expected, steamwoven.Fixes.Where(a => a.Outcome == DlgFixOutcome.Applied).Select(a => a.Fix).ToArray(), path);
            Assert.AreEqual(1, stack.Resolve(path).Candidates.Count, $"{path}: one copy");
            Assert.AreEqual(ScriptContentStatus.Read, steamwoven.Status, steamwoven.Detail);
            if (expected[0].Operation == DlgFixOperation.CompleteLastRecord)
            {
                // DF1: the retail game opens nothing; the fix gives the one record its print line shows.
                Assert.AreEqual(ScriptContentStatus.Empty, original.Status, path);
                Assert.AreEqual(1, steamwoven.Document!.Records.Count, path);
                Assert.IsTrue(steamwoven.Document.Records[0].Text.Length > 0, path);
                continue;
            }
            Assert.AreEqual(ScriptContentStatus.Read, original.Status, path);
            Assert.AreEqual(original.Document!.Records.Count, steamwoven.Document!.Records.Count, path);
            foreach (var fix in expected)
            {
                DlgRecord Record(DlgDocument document) => document.Records.Single(r => r.Id == fix.RecordId);
                var before = Record(original.Document); var after = Record(steamwoven.Document);
                if (fix.Operation == DlgFixOperation.SetAskedFlag)
                {
                    // DF11: the flag of the offer, and the join as it was.
                    static string Action(DlgRecord record) => System.Text.Encoding.Latin1.GetString(record.Action.Bytes.ToArray());
                    Assert.AreEqual(path.Contains("01874") && fix.RecordId == 2 ? "lf 1, jo 0 5" : "lf1 1, jo 0 5", Action(before), $"{path} {fix.RecordId}");
                    Assert.AreEqual("lf30 1, jo 0 5", Action(after), $"{path} {fix.RecordId}");
                    Assert.AreEqual(before.ResponseValue, after.ResponseValue, $"{path} {fix.RecordId}");
                    continue;
                }
                Assert.AreEqual(0, after.Response.Length, $"{path} {fix.RecordId}");
                var separator = before.Action.Length > 0 ? 2 : 0;
                Assert.AreEqual(before.Action.Length + separator + before.Response.Length, after.Action.Length, $"{path} {fix.RecordId}");
                CollectionAssert.AreEqual(before.Response.Bytes.ToArray(), after.Action.Bytes.Skip(before.Action.Length + separator).ToArray());
                // DF2 edits an NPC line, DF3 a player reply.
                Assert.AreEqual(fix.LedgerId == "DF2" ? DlgRecordRole.Npc : DlgRecordRole.Player, after.Role, $"{path} {fix.RecordId}");
            }
        }
    }

    // ARC-SCRIPT-5426 (DF6)
    [TestMethod, TestCategory("RealData")]
    public void Reply_66_of_dialog_1718_follows_the_npc_line_of_its_twin_in_both_modes()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in data fix check; this is not a synthetic pass.");
        using var content = ScriptContent.Open(ContentMountPlan.Discover(root).Plan!).Content!;
        var stored = content.Dialog(1718).Document!;
        int? Response(DlgDocument document, int id) => document.Records.Single(r => r.Id == id).ResponseValue;
        Assert.AreEqual((73, 72), (Response(stored, 66), Response(stored, 65)), "the installed file still holds the slip");
        foreach (var profile in DataFixProfile.All)
        {
            var read = content.Dialog(1718, profile);
            Assert.AreEqual(("DF6", DlgFixOutcome.Applied), (read.Fixes.Single().Fix.LedgerId, read.Fixes.Single().Outcome), profile.Name);
            Assert.AreEqual(72, Response(read.Document!, 66), profile.Name);
            Assert.AreEqual(DlgRecordRole.Npc, read.Document!.Records.Single(r => r.Id == 72).Role);
            Assert.AreEqual(stored.Records.Count, read.Document.Records.Count);
            foreach (var (before, after) in stored.Records.Zip(read.Document.Records))
                for (var field = 0; field < before.Fields.Count; field++)
                    if ((before.Id, field) != (66, (int)DlgFieldKind.Response))
                        CollectionAssert.AreEqual(before.Fields[field].Bytes.ToArray(), after.Fields[field].Bytes.ToArray(), $"{before.Id} field {field}");
        }
    }

    // ARC-SCRIPT-5437 (DF7)
    [TestMethod, TestCategory("RealData")]
    public void Reply_294_of_dialog_1605_names_the_acceptance_line_in_both_modes()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in data fix check; this is not a synthetic pass.");
        using var content = ScriptContent.Open(ContentMountPlan.Discover(root).Plan!).Content!;
        var stored = content.Dialog(1605).Document!;
        string Action(DlgDocument document) => System.Text.Encoding.Latin1.GetString(document.Records.Single(r => r.Id == 294).Action.Bytes.ToArray());
        Assert.AreEqual("jo 300", Action(stored), "the installed file still holds the slip");
        foreach (var profile in DataFixProfile.All)
        {
            var read = content.Dialog(1605, profile);
            Assert.AreEqual(("DF7", DlgFixOutcome.Applied), (read.Fixes.Single().Fix.LedgerId, read.Fixes.Single().Outcome), profile.Name);
            Assert.AreEqual("jo 1 300", Action(read.Document!), profile.Name);
            Assert.AreEqual(stored.Records.Count, read.Document!.Records.Count);
            foreach (var (before, after) in stored.Records.Zip(read.Document.Records))
                for (var field = 0; field < before.Fields.Count; field++)
                    if ((before.Id, field) != (294, (int)DlgFieldKind.Action))
                        CollectionAssert.AreEqual(before.Fields[field].Bytes.ToArray(), after.Fields[field].Bytes.ToArray(), $"{before.Id} field {field}");
        }
    }
}
