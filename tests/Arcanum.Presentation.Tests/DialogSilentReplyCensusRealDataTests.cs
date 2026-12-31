using System.Text.RegularExpressions;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Presentation.Scenario;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in (<c>DAT_ROOT</c> = the game folder): the installed dialogs whose own action silences the speaker while the talk goes on (<c>nk</c> kills it, <c>co</c> starts the hero's attack on it), so that the reply after it is refused by the
/// can-speak test of the reply step (0x413130). No other dialog action makes a speaker asleep, mute or unconscious. Record numbers only.
/// </summary>
[TestClass]
public sealed partial class DialogSilentReplyCensusRealDataTests
{
    [GeneratedRegex(@"(?<![a-z])(nk|co)(?![a-z])", RegexOptions.IgnoreCase)]
    private static partial Regex Silences();

    [TestMethod, TestCategory("RealData")]
    public void The_installed_talks_that_go_on_after_their_speaker_was_silenced()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var data = DialogStageData.Installed(root, stack);
        var ends = 0;
        var goesOn = new List<string>();
        foreach (var file in DialogWalk.Files(stack, data.Content!, DataFixProfile.Steamwoven))
        {
            var records = file.Document!.Records.OrderBy(record => record.Id).ToArray();
            foreach (var record in records)
            {
                var action = Text(record.Action);
                if (Silences().Match(action) is not { Success: true } found) continue;
                // A node's own action comes before its replies; a reply's before the replies of the node it leads to.
                var node = record.Role == DlgRecordRole.Npc ? record.Id : int.TryParse(Text(record.Response), out var to) && to > 0 ? to : 0;
                var replies = node == 0 ? [] : records.Where(r => r.Id > node).TakeWhile(r => r.Role != DlgRecordRole.Npc).ToArray();
                if (replies.Length == 0) { ends++; continue; }
                goesOn.Add($"{file.Name}:{record.Id} {found.Value.ToLowerInvariant()} -> {node}: {string.Join(", ", replies.Select(r => $"{r.Id}[{Text(r.Action)}]->{Text(r.Response)}"))}");
            }
        }
        foreach (var line in goesOn) Console.WriteLine(line);
        Console.WriteLine($"ends={ends} goes-on={goesOn.Count}");
        Assert.IsTrue(ends > 0);
        CollectionAssert.AreEqual(new[] { "1655:216 nk -> 216: 217[]->0, 218[]->0, 219[]->0, 220[]->0, 221[]->0, 222[]->0" }, goesOn, "every reply is a plain exit, which ends as the refusal does");
    }

    private static string Text(DlgField field) => System.Text.Encoding.Latin1.GetString([.. field.Bytes]).Trim();
}
