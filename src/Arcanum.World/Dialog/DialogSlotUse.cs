using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data;

namespace Arcanum.World;

/// <summary>
/// Whether a conversation that starts at a node of a DLG can come to an LF or LC operation, the ones that read and write the speaker's dialog slot (ledger TG10). A talk with an NPC whose slot holds no script is
/// refused when it can (the original reads false and 0 and stores nothing there, which the conversation state does not model). The answer may name more nodes than a talk reaches, never fewer: every number of 0 or more in a
/// reached record's generated text or response counts as a node, and a quest reply (<c>q:</c>), whose record the quest data names, reaches the whole file.
/// </summary>
internal static partial class DialogSlotUse
{
    // A negative number is a line of the dialog script, not a node.
    [GeneratedRegex("(?<![-0-9])[0-9]+")] private static partial Regex Number();

    // The action operations that name a node: final line, join, unwait, expert teacher.
    private static readonly string[] Transfers = ["fl", "jo", "uw", "et"];

    public static bool Reaches(DlgDocument document, int start)
    {
        ArgumentNullException.ThrowIfNull(document);
        var records = document.Records;
        var byId = records.Select((record, at) => (record.Id, at)).ToLookup(r => r.Id, r => r.at);
        var seen = new HashSet<int>();
        var open = new Stack<int>(byId[start]);
        while (open.TryPop(out var at))
        {
            if (!seen.Add(at)) continue;
            var record = records[at];
            if (Uses(record)) return true;
            var text = Text(record.Text);
            // Only a generated text (a letter and a colon at its very start) names nodes; a number in a spoken line is speech.
            var generated = text.Length > 1 && text[1] == ':' && char.IsAsciiLetter(text[0]);
            if (generated && text[0] is ('q' or 'Q')) return records.Any(Uses);
            // The replies of an NPC record are the player records that follow it.
            if (record.Role == DlgRecordRole.Npc)
                for (var reply = at + 1; reply < records.Count && records[reply].Role == DlgRecordRole.Player; reply++) open.Push(reply);
            var named = Operations(record.Action).Where(operation => Transfers.Any(code => operation.StartsWith(code, StringComparison.OrdinalIgnoreCase)));
            foreach (Match number in named.Append(generated ? text : string.Empty).Append(Text(record.Response)).SelectMany(part => Number().Matches(part)))
                if (int.TryParse(number.ValueSpan, out var id))
                    foreach (var next in byId[id]) open.Push(next);
        }
        return false;
    }

    private static bool Uses(DlgRecord record) => Operations(record.Condition).Concat(Operations(record.Action))
        .Any(operation => operation.StartsWith("lf", StringComparison.OrdinalIgnoreCase) || operation.StartsWith("lc", StringComparison.OrdinalIgnoreCase));

    // Operations are comma-separated, the opcode their first two letters, case-insensitive, as the conversation grammar reads them.
    private static IEnumerable<string> Operations(DlgField field) => Text(field).Split(',').Select(operation => operation.TrimStart(' ', '\t'));

    private static string Text(DlgField field) => Encoding.Latin1.GetString([.. field.Bytes]);
}
