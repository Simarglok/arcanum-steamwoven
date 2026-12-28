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

    // An action operation that names a node (final line, join, unwait, expert teacher) with its operands: the grammar needs no comma before the next operation, which begins at the next letter.
    [GeneratedRegex("(?:fl|jo|uw|et)[^a-z]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)] private static partial Regex Transfer();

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
            // The replies of a node are the player records that follow it; a transfer or a response may name a player record as a node too.
            for (var reply = at + 1; reply < records.Count && records[reply].Role == DlgRecordRole.Player; reply++) open.Push(reply);
            var named = Transfer().Matches(Text(record.Action)).Select(operation => operation.Value);
            foreach (Match number in named.Append(generated ? text : string.Empty).Append(Text(record.Response)).SelectMany(part => Number().Matches(part)))
                if (int.TryParse(number.ValueSpan, out var id))
                    foreach (var next in byId[id]) open.Push(next);
        }
        return false;
    }

    // The two letters anywhere in the field: the grammar skips what lies between operations, so no separator can be asked for.
    private static bool Uses(DlgRecord record) => new[] { Text(record.Condition), Text(record.Action) }
        .Any(field => field.Contains("lf", StringComparison.OrdinalIgnoreCase) || field.Contains("lc", StringComparison.OrdinalIgnoreCase));

    private static string Text(DlgField field) => Encoding.Latin1.GetString([.. field.Bytes]);
}
