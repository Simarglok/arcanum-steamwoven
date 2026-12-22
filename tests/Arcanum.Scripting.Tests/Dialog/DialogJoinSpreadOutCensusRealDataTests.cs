using System.Text;
using Arcanum.Data;
using Arcanum.Data.Content;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Scripting.Tests.Dialog;

/// <summary>
/// Opt-in census of ARC-SCRIPT-1423 (<c>DAT_ROOT</c>, the game folder): whether an installed talk can run the <c>jo</c> action and then the <c>so</c> action (join, then spread out) in one conversation, which
/// is the case of an NPC that joined after the AI host was built. From every record whose action holds <c>JO</c> the walk follows an NPC line to the Player replies after it and a reply to the NPC line its
/// response names (an over-approximation: conditions are not evaluated), and counts the JO records from which a record holding <c>SO</c> is reached. Only counts are compared, never original text.
/// </summary>
[TestClass]
public sealed class DialogJoinSpreadOutCensusRealDataTests
{
    [TestMethod, TestCategory("RealData"), TestCategory("DlgRealData")]
    public void Installed_dialogs_reach_a_spread_out_action_after_a_join_in_one_talk()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in DLG check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        int joins = 0, reaching = 0;
        var files = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".dlg", StringComparison.Ordinal)))
        {
            var records = DlgReader.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!, new DlgReaderOptions { Mode = DlgReadMode.Original }).Records.ToList();
            string Action(int i) => Encoding.Latin1.GetString(records[i].Action.Bytes.ToArray()).ToUpperInvariant();
            var npcLine = new Dictionary<int, int>();
            for (var i = 0; i < records.Count; i++) if (records[i].Role == DlgRecordRole.Npc) npcLine[records[i].Id] = i;
            IEnumerable<int> Next(int i)
            {
                if (records[i].Role == DlgRecordRole.Npc) { for (var j = i + 1; j < records.Count && records[j].Role == DlgRecordRole.Player; j++) yield return j; }
                else if (records[i].ResponseValue is int response && npcLine.TryGetValue(response, out var line)) yield return line;
            }

            for (var i = 0; i < records.Count; i++)
            {
                if (!Action(i).Contains("JO", StringComparison.Ordinal)) continue;
                joins++;
                var seen = new HashSet<int> { i };
                var work = new Queue<int>([i]);
                var hit = false;
                while (work.Count > 0)
                    foreach (var next in Next(work.Dequeue()))
                        if (seen.Add(next)) { hit |= Action(next).Contains("SO", StringComparison.Ordinal); work.Enqueue(next); }
                if (hit) { reaching++; files.Add(key); }
            }
        }

        Assert.AreEqual((8, 2), (reaching, files.Count), $"JO records {joins}: reaching a spread-out action in the same talk, and their files");
    }
}
