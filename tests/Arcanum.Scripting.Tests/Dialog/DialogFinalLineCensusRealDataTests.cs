using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Scripting.Dialog;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Scripting.Tests.Dialog;

/// <summary>
/// Opt-in census of ARC-SCRIPT-2790 (<c>DAT_ROOT</c>, the game folder): the Player replies whose action string holds a final line <c>fl N</c> to a node that is not an NPC record of the same DLG.
/// A node absent from the DLG is no error in the original (the line stays blank, the string goes on, the dialog ends; ledger FLM1) and the reply is offered; a node that is a Player record is used the same way (ARC-SCRIPT-2804, ledger FLM2: its text is the NPC's line, its action runs, a transfer in it too: ARC-SCRIPT-2981). Only counts and ids are printed, never original text.
/// </summary>
[TestClass]
public sealed class DialogFinalLineCensusRealDataTests
{
    // The final line code with its node operand: fl N.
    private static readonly Regex Transfer = new(@"(?<![a-z])(?<code>fl)\s*(?<first>-?\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [TestMethod, TestCategory("RealData"), TestCategory("DlgRealData")]
    public void Final_line_replies_with_a_bad_target_are_counted_in_the_installed_dialogs()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in transfer-target census; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var rows = new List<string>();
        var shapes = new List<string>();
        var nestedReplies = new List<string>();
        var blocked = new List<string>();
        int admitted = 0;
        int transfers = 0;
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".dlg", StringComparison.Ordinal)))
        {
            var document = DlgReader.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!, new DlgReaderOptions { Mode = DlgReadMode.Original });
            foreach (var reply in document.Records.Where(r => r.Role == DlgRecordRole.Player))
            {
                var action = Encoding.Latin1.GetString(reply.Action.Bytes.ToArray());
                foreach (Match match in Transfer.Matches(action))
                {
                    var code = match.Groups["code"].Value.ToLowerInvariant();
                    if (!int.TryParse(match.Groups["first"].Value, out var target)) continue;
                    transfers++;
                    var missing = !document.TryGetRecord(target, out var next) || next is null;
                    var notNpc = !missing && next!.Role != DlgRecordRole.Npc;
                    if (missing || notNpc) rows.Add($"{Path.GetFileName(key)}|reply {reply.Id}|{code} {target}|{(missing ? "missing" : "not an NPC record")}|has co {action.Contains("co", StringComparison.OrdinalIgnoreCase)}");
                    if (!notNpc) continue;
                    var shape = Shape(next!);
                    shapes.Add($"{Path.GetFileName(key)}|reply {reply.Id}|{code} {target}|{shape}");
                    if (Regex.IsMatch(shape.Split("|codes [")[1], @"(^|[ \[])(fl|jo|uw|et)([ \]])")) nestedReplies.Add($"{Path.GetFileName(key)}|reply {reply.Id}|{code} {target}");
                    if (PlanRefusal(document, next!) is { } refusal) blocked.Add($"{Path.GetFileName(key)}|reply {reply.Id}|{refusal}");
                    else admitted++;
                }
            }
        }

        Console.WriteLine($"FL-CENSUS|final lines {transfers}|bad targets {rows.Count}");
        foreach (var row in rows) Console.WriteLine($"FL-CENSUS-ROW|{row}");
        foreach (var shape in shapes) Console.WriteLine($"FL-CENSUS-PLAYER-SHAPE|{shape}");
        var missingRows = rows.Where(row => row.Contains("|missing|", StringComparison.Ordinal)).ToList();
        Assert.AreEqual(24, missingRows.Count, "replies whose final line node is absent from the DLG (offered now, blank line)");
        Assert.AreEqual(14, rows.Count - missingRows.Count, "replies whose final line node is a Player record (planned as the final line since ARC-SCRIPT-2804 a record's own fl or jo runs since ARC-SCRIPT-2981)");
        // Stringy Pete's record 256 holds an fl, Vollinger's record 246 a jo (ARC-SCRIPT-2981).
        CollectionAssert.AreEqual(new[]
        {
            "01110stringy_pete.dlg|reply 195|fl 256", "01110stringy_pete.dlg|reply 196|fl 256",
            "01650vollinger.dlg|reply 234|fl 246", "01650vollinger.dlg|reply 237|fl 246",
        }, nestedReplies.Order(StringComparer.Ordinal).ToArray(), "the replies whose final line record holds a dialog transfer; the other 10 hold none");
        Assert.AreEqual(14, shapes.Count);
        foreach (var row in blocked) Console.WriteLine($"FL-CENSUS-BLOCKED|{row}");
        Assert.AreEqual((14, 0), (admitted, blocked.Count), "final lines to a Player record that the conversation plans, and refuses");
        Assert.IsTrue(rows.Contains("02792fahrkus.dlg|reply 42|fl 179|missing|has co True"), "the owner's report 2026-11-19_08-20-50: Fahrkus' kill reply");
    }

    [TestMethod, TestCategory("RealData"), TestCategory("DlgRealData")]
    public void Transfer_replies_with_a_bad_response_target_are_counted_in_the_installed_dialogs()
    {
        // ARC-SCRIPT-2807 (ledger FLM3): the reply's own response number is skipped after a dialog transfer in its action (0x413130), so a missing or non-NPC response record is no failure for such a reply.
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in response-target census; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var rows = new List<string>();
        int withTransfer = 0;
        int badResponseAll = 0;
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".dlg", StringComparison.Ordinal)))
        {
            var document = DlgReader.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!, new DlgReaderOptions { Mode = DlgReadMode.Original });
            foreach (var reply in document.Records.Where(r => r.Role == DlgRecordRole.Player))
            {
                var value = reply.ResponseValue ?? 0;
                var badResponse = value > 0 && (!document.TryGetRecord(value, out var response) || response is null || response.Role != DlgRecordRole.Npc);
                if (badResponse) badResponseAll++;
                var action = Encoding.Latin1.GetString(reply.Action.Bytes.ToArray());
                var matches = Regex.Matches(action, @"(?<![a-z])(?<code>fl|jo|uw|et)\s*(?<first>-?\d+)", RegexOptions.IgnoreCase);
                if (matches.Count > 0) withTransfer++;
                if (matches.Count == 0 || !badResponse) continue;
                var codes = string.Join('+', matches.Select(m => m.Groups["code"].Value.ToLowerInvariant()));
                var missing = !document.TryGetRecord(value, out _);
                rows.Add($"{Path.GetFileName(key)}|reply {reply.Id}|response {value} {(missing ? "missing" : "not an NPC record")}|{codes}");
            }
        }

        Console.WriteLine($"RESPONSE-CENSUS|replies with a transfer {withTransfer}|bad response targets of all replies {badResponseAll}|transfer replies with a bad response target {rows.Count}");
        foreach (var row in rows) Console.WriteLine($"RESPONSE-CENSUS-ROW|{row}");
        Assert.AreEqual(3076, withTransfer, "replies whose action holds fl, jo, uw or et with a number");
        Assert.AreEqual(2, badResponseAll, "replies of all kinds whose response number names no NPC record");
        CollectionAssert.AreEqual(new[] { "01718theo_brightstart.dlg|reply 66|response 73 not an NPC record|et" }, rows, "the only installed transfer reply with a bad response record (an expert teacher reply, read as 72 in the game by data fix DF6; no fl reply has one)");
    }

    [TestMethod, TestCategory("RealData"), TestCategory("DlgRealData")]
    public void Every_installed_insult_reply_with_a_transfer_is_offered_as_its_final_line()
    {
        // ARC-SCRIPT-4647 (ledger DR5): the transfer ends the pick before the insult, so the reply is planned unblocked.
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in insult-transfer check; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        using var stack = ContentStack.Open(discovery.Plan!).Stack!;
        var rows = new List<string>();
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".dlg", StringComparison.Ordinal)))
        {
            var document = DlgReader.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!, new DlgReaderOptions { Mode = DlgReadMode.Original });
            foreach (var reply in document.Records.Where(r => r.Role == DlgRecordRole.Player))
            {
                var text = Encoding.Latin1.GetString(reply.Text.Bytes.ToArray());
                if (!text.Equals("i:", StringComparison.OrdinalIgnoreCase)) continue;
                var action = Encoding.Latin1.GetString(reply.Action.Bytes.ToArray());
                if (!Regex.IsMatch(action, @"(?<![a-z])(fl|jo|uw|et)\s*-?\d", RegexOptions.IgnoreCase)) continue;
                var node = document.Records.Where(r => r.Role == DlgRecordRole.Npc && r.Id < reply.Id).MaxBy(r => r.Id)!;
                var (plan, refusal) = Plan(document, node, finalLine: false);
                Assert.IsNotNull(plan, $"{key} {node.Id}: {refusal}");
                var replies = (System.Collections.IEnumerable)plan.GetType().GetProperty("Replies")!.GetValue(plan)!;
                var planned = replies.Cast<object>().SingleOrDefault(r => ((DlgRecord)Value(r, "Record")!).Id == reply.Id);
                Assert.IsNotNull(planned, $"{key} {reply.Id}: node {node.Id} plans {string.Join(',', replies.Cast<object>().Select(r => ((DlgRecord)Value(r, "Record")!).Id))}");
                rows.Add($"{Path.GetFileNameWithoutExtension(key)} {reply.Id} {Value(planned, "Transition")} {Value(planned, "Block") is null}");
            }
        }

        foreach (var row in rows) Console.WriteLine($"INSULT-FL|{row}");
        CollectionAssert.AreEqual(new[]
        {
            "01066thorvalddialogue 561", "01086tarantlibrariandialogue 51", "01727garret_almstead 17", "01821factoryworker 108", "01821factoryworker 112",
            "01821factoryworker 177", "01821factoryworker 195", "01821factoryworker 213", "01922ln_renford 7",
        }.Select(row => row + " FinalLine True").ToArray(), rows.Order(StringComparer.Ordinal).ToArray());

        static object? Value(object target, string property) => target.GetType().GetProperty(property)!.GetValue(target);
    }

    // What the conversation's own final-line planning says of the record, with every port present (planning calls none): null when it is admitted.
    private static string? PlanRefusal(DlgDocument document, DlgRecord record)
    {
        var (plan, refusal) = Plan(document, record, finalLine: true);
        return plan is null ? refusal : null;
    }

    private static (object? Plan, string Refusal) Plan(DlgDocument document, DlgRecord record, bool finalLine)
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var constructor = typeof(DialogConversationPorts).GetConstructors().Single(c => c.GetParameters().Length > 1);
        var create = typeof(DispatchProxy).GetMethods().Single(m => m.Name == nameof(DispatchProxy.Create) && m.GetGenericArguments().Length == 2);
        var ports = (DialogConversationPorts)constructor.Invoke(constructor.GetParameters()
            .Select(p => create.MakeGenericMethod(p.ParameterType, typeof(UncalledPort)).Invoke(null, null)).ToArray());
        var conversation = DialogConversation.Start(document, new DialogConversationRequest(new DialogNodeId(int.MaxValue),
            new DialogParticipants(new DialogId(700), new DialogParticipantId(800), new DialogParticipantId(900)), new DialogScriptLine(0),
            new DialogPcFacts(DialogPcGender.Male, 8, false, 0), new DialogSpeakerNames("Ada", "Bram")), ports);
        var plan = typeof(DialogConversation).GetMethod("PlanStep", Hidden)!;
        var arguments = new object?[] { record, null, null, !finalLine, false, finalLine };
        var step = plan.Invoke(conversation, arguments);
        return (step, $"{arguments[1]} {arguments[2]}");
    }

    public class UncalledPort : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new InvalidOperationException("planning calls no port");
    }

    // Only the structure of a Player record used as a final line: the text marker letter, whether the text, gender and action fields are empty, and the action's code words (never the original text).
    private static string Shape(DlgRecord record)
    {
        var text = record.Text.Bytes;
        var marker = text.Count >= 2 && text[0] < 0x80 && text[1] == (byte)':' ? ((char)text[0]).ToString() : "-";
        var action = Encoding.Latin1.GetString(record.Action.Bytes.ToArray());
        var codes = string.Join(' ', Regex.Matches(action, @"(?<![a-z])[a-z]{2}(?![a-z])", RegexOptions.IgnoreCase).Select(m => m.Value.ToLowerInvariant()));
        return $"role {record.Role}|marker {marker}|text empty {text.Count == 0}|gender field empty {record.AlternateText.Bytes.Count == 0}|action empty {record.Action.Bytes.Count == 0}|codes [{codes}]";
    }
}
