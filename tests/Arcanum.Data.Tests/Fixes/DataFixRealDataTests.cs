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
        foreach (var path in DlgDataFixCatalogue.Installed.Fixes.Where(fix => fix.LedgerId is not (MasteryTestFix.PendingRow or MasteryTestFix.LostRow) && !DataFixProfile.BothModesRows.Contains(fix.LedgerId)).Select(fix => fix.Path).Distinct())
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

    // The masters in Tulla (DF12)
    [TestMethod, TestCategory("RealData")]
    public void No_master_gives_the_medallion_without_the_five_spells_of_the_college_in_both_modes()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in data fix check; this is not a synthetic pass.");
        using var content = ScriptContent.Open(ContentMountPlan.Discover(root).Plan!).Content!;
        static string Text(DlgField field) => System.Text.Encoding.Latin1.GetString(field.Bytes.ToArray());
        for (var college = 0; college < 16; college++)
        {
            var asked = $"sc{college} 5";
            // Whether a record that gives the medallion is reached from the start of the talk without a reply that asks for the five spells.
            bool Trap(DlgDocument document)
            {
                var gives = document.Records.Where(r => Text(r.Action).Split(',').Any(a => System.Text.RegularExpressions.Regex.IsMatch(a.Trim(), $@"^in\s*-?{2832 + college}$"))).Select(r => r.Id).ToHashSet();
                Assert.IsTrue(gives.Count > 0, $"college {college}: the medallion is given");
                var records = document.Records.ToArray();
                // A record no reply names is an opening line of the talk.
                var named = records.Where(r => r.ResponseValue is > 0).Select(r => r.ResponseValue!.Value).ToHashSet();
                var open = new Queue<int>(records.Where(r => r.Role == DlgRecordRole.Npc && !named.Contains(r.Id)).Select(r => r.Id));
                var seen = open.ToHashSet();
                while (open.TryDequeue(out var line))
                {
                    if (gives.Contains(line)) return true;
                    // The replies of a line are the player records that follow it.
                    foreach (var reply in records.SkipWhile(r => r.Id != line).Skip(1).TakeWhile(r => r.Role == DlgRecordRole.Player))
                    {
                        if (Text(reply.Condition).Contains(asked, StringComparison.Ordinal)) continue;
                        // Local flag 7: this master gave the medallion before (DF14 gives it again for a lost one).
                        if (System.Text.RegularExpressions.Regex.IsMatch(Text(reply.Condition), @"\blf7 1\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) continue;
                        if (gives.Contains(reply.Id)) return true;
                        if (reply.ResponseValue is > 0 and var next && seen.Add(next)) open.Enqueue(next);
                    }
                }
                return false;
            }
            var stored = content.Dialog(1970 + college).Document!;
            Assert.IsTrue(Trap(stored), $"college {college}: the installed dialog still holds the gap");
            foreach (var profile in DataFixProfile.All)
            {
                var read = content.Dialog(1970 + college, profile);
                Assert.IsTrue(read.Fixes.Count > 0 && read.Fixes.All(a => a is { Fix.LedgerId: "DF12" or "DF13" or "DF14", Outcome: DlgFixOutcome.Applied }), $"college {college} {profile.Name}");
                Assert.IsFalse(Trap(read.Document!), $"college {college} {profile.Name}");
                // The dumb replies (a negative intelligence) lead to no offer.
                Assert.IsTrue(read.Document!.Records.Where(r => r.Role == DlgRecordRole.Player && read.Fixes.Any(f => f.Fix.RecordId == r.ResponseValue)).All(r => Text(r.Iq) == "5"), $"college {college}");
                Assert.AreEqual(stored.Records.Count, read.Document!.Records.Count);
                foreach (var (before, after) in stored.Records.Zip(read.Document.Records))
                    for (var field = 0; field < before.Fields.Count; field++)
                        if (field != (int)DlgFieldKind.Condition && !(field == (int)DlgFieldKind.Action && read.Fixes.Any(f => f.Fix.LedgerId == "DF14" && f.Fix.RecordId == before.Id)))
                            CollectionAssert.AreEqual(before.Fields[field].Bytes.ToArray(), after.Fields[field].Bytes.ToArray(), $"{before.Id} field {field}");
            }
        }
    }

    // A second master while a test is pending (DF13)
    [TestMethod, TestCategory("RealData")]
    public void While_a_test_is_pending_no_master_offers_another_in_Steamwoven()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in data fix check; this is not a synthetic pass.");
        using var content = ScriptContent.Open(ContentMountPlan.Discover(root).Plan!).Content!;
        static string Text(DlgField field) => System.Text.Encoding.Latin1.GetString(field.Bytes.ToArray());
        static bool AsksNone(DlgRecord reply) => System.Text.RegularExpressions.Regex.IsMatch(Text(reply.Condition), @"\bgf\s*2411 0\b");
        for (var college = 0; college < 16; college++)
        {
            // The replies of each line are the player records that follow it.
            static Dictionary<int, List<DlgRecord>> Lines(DlgDocument document)
            {
                var lines = new Dictionary<int, List<DlgRecord>>(); List<DlgRecord>? replies = null;
                foreach (var record in document.Records)
                    if (record.Role == DlgRecordRole.Npc) lines[record.Id] = replies = []; else replies?.Add(record);
                return lines;
            }
            // With the flag set: whether a line that sets it, the one that gives the medallion, is reached from an opening line.
            bool Second(DlgDocument document)
            {
                var gives = document.Records.Where(r => System.Text.RegularExpressions.Regex.IsMatch(Text(r.Action), @"\bgf\s*2411 1\b")).Select(r => r.Id).ToHashSet();
                Assert.AreEqual(1, gives.Count, $"college {college}");
                var lines = Lines(document);
                var named = document.Records.Where(r => r.ResponseValue is > 0).Select(r => r.ResponseValue!.Value).ToHashSet();
                var open = new Queue<int>(lines.Keys.Where(line => !named.Contains(line)));
                var seen = open.ToHashSet();
                while (open.TryDequeue(out var line))
                {
                    if (gives.Contains(line)) return true;
                    foreach (var reply in lines[line].Where(r => !AsksNone(r)))
                        if (reply.ResponseValue is > 0 and var next && lines.ContainsKey(next) && seen.Add(next)) open.Enqueue(next);
                }
                return false;
            }
            var original = content.Dialog(1970 + college, DataFixProfile.Original).Document!;
            var steamwoven = content.Dialog(1970 + college, DataFixProfile.Steamwoven).Document!;
            Assert.AreEqual(college != 5, Second(original), $"college {college}: as installed, only the water master asks at each reply");
            Assert.IsFalse(Second(steamwoven), $"college {college}");
            var (before, after) = (Lines(original), Lines(steamwoven));
            var changed = 0;
            foreach (var (line, replies) in after)
                for (var i = 0; i < replies.Count; i++)
                {
                    if (Text(replies[i].Condition) == Text(before[line][i].Condition)) continue;
                    changed++;
                    Assert.AreEqual(Text(before[line][i].Condition) + ", gf2411 0", Text(replies[i].Condition), $"college {college} reply {replies[i].Id}");
                    Assert.IsTrue(replies.Any(r => r.Condition.Length == 0 && Text(r.Iq) == "1"), $"college {college} line {line} keeps a reply for everybody");
                }
            Assert.AreEqual(college == 5 ? 0 : 3, changed, $"college {college}");
        }
    }

    // The medallion of a pending test, given again (DF14)
    [TestMethod, TestCategory("RealData")]
    public void Only_the_answer_to_a_pending_test_gives_the_medallion_again_in_Steamwoven()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in data fix check; this is not a synthetic pass.");
        using var content = ScriptContent.Open(ContentMountPlan.Discover(root).Plan!).Content!;
        static string Text(DlgField field) => System.Text.Encoding.Latin1.GetString(field.Bytes.ToArray());
        for (var college = 0; college < 16; college++)
        {
            var original = content.Dialog(1970 + college, DataFixProfile.Original).Document!;
            var steamwoven = content.Dialog(1970 + college, DataFixProfile.Steamwoven).Document!;
            var changed = original.Records.Zip(steamwoven.Records).Where(pair => Text(pair.First.Action) != Text(pair.Second.Action)).ToArray();
            Assert.AreEqual(1, changed.Length, $"college {college}");
            var (before, after) = changed[0];
            Assert.AreEqual(("", $"in-{MasteryTestFix.FirstMedallion + college}", DlgRecordRole.Npc), (Text(before.Action).Trim(), Text(after.Action), after.Role), $"college {college}");
            // The one reply that leads there is for a hero this master gave the medallion to (local flag 7) and who has not passed the test.
            var reply = steamwoven.Records.Single(r => r.Role == DlgRecordRole.Player && r.ResponseValue == after.Id);
            var asked = Text(reply.Condition).Replace(" ", "").ToLowerInvariant().Split(',').Order().ToArray();
            CollectionAssert.AreEqual(new[] { $"gf{2412 + college}0", "lf71" }, asked, $"college {college}");
            // The medallion is the one the first gift names.
            var gift = original.Records.Single(r => System.Text.RegularExpressions.Regex.IsMatch(Text(r.Action), @"\bgf\s*2411 1\b"));
            Assert.IsTrue(Text(gift.Action).Contains(Text(after.Action), StringComparison.Ordinal), $"college {college}");
        }
    }
}
