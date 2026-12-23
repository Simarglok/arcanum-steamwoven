using System.Globalization;
using System.Text;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;

namespace Arcanum.Presentation.Scenario;

/// <summary>One dialog file of the walk: its number, a name that is unique in the module (the number, with a mark for a file no script name leads to) and its records, null when it holds none the game reads.</summary>
public sealed record DialogWalkFile(string Name, int Number, DlgDocument? Document);

/// <summary>
/// ARC-SCRIPT-5363 (epic #4341, layer 2, slice 2): the generated walk of dialog files. Every NPC record is opened once as the file has it (its action and line run, the conditions and actions of its replies are planned), and every player's
/// response is chosen once on a fresh <see cref="DialogStage"/>, whether or not its gender, intelligence and condition would offer it to this hero: the record coverage of a file, not every combination of choices.
/// It reports what the dialog host refuses, by identifiers and counts only.
/// </summary>
public static class DialogWalk
{
    /// <summary>The steps (an opened record or a chosen response) one file may take; a file that needs more is the finding <c>step-limit</c>.</summary>
    public const int MaxSteps = 4096;

    /// <summary>Every <c>dlg/&lt;number&gt;*.dlg</c> file of the module in number order, with the data fixes of <paramref name="rules"/> where the game itself would open it.</summary>
    public static IReadOnlyList<DialogWalkFile> Files(ContentStack stack, ScriptContent content, DataFixProfile rules)
    {
        ArgumentNullException.ThrowIfNull(stack); ArgumentNullException.ThrowIfNull(content);
        var files = new List<DialogWalkFile>();
        foreach (var key in stack.Keys("dlg/"))
        {
            var file = key["dlg/".Length..];
            if (file.Contains('/') || !file.EndsWith(".dlg", StringComparison.Ordinal) || ScriptNameIndex.Number(file) is not { } number) continue;
            if (content.Names.Find(number)?.DialogPath == key) { files.Add(new(Text(number), number, content.Dialog(number, rules).Document)); continue; }
            var read = stack.Resolve(key).Winner is { } winner ? stack.Read(winner).Bytes : null;
            files.Add(new(Text(number) + "-unnamed", number, read is null ? null : DlgReader.Read(read, ScriptContent.OriginalDialogs)));
        }
        return [.. files.OrderBy(f => f.Number).ThenBy(f => f.Name, StringComparer.Ordinal)];
    }

    public static CompletabilityReport Check(IReadOnlyList<DialogWalkFile> files, DialogStageData data, int maxSteps = MaxSteps, ContentStack? stack = null)
    {
        ArgumentNullException.ThrowIfNull(files); ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSteps, 1);
        // Each file has its own stages and totals, so the files are walked side by side and added up in their order.
        var walked = new Totals[files.Count];
        Parallel.For(0, files.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 4) }, i => new FileWalk(files[i], stack is null ? data : data.WithOwnContent(stack), maxSteps, walked[i] = new Totals()).Run());
        var totals = new Totals();
        foreach (var part in walked) totals.Add(part);
        var findings = totals.Findings.Select(f => new CompletabilityFinding(f.Key.Kind, f.Key.Subject, f.Value)).ToArray();
        int Kind(string kind) => findings.Count(f => f.Kind == kind);
        return new(
        [
            new("files", files.Count), new("files-without-records", files.Count(f => f.Document is null)), new("records", totals.Records), new("responses", totals.Responses),
            new("records-opened", totals.Opened), new("responses-chosen", totals.Chosen), new("effects-run", totals.Effects), new("script-resumes", totals.Resumes),
            .. totals.Ends.Select(end => new CompletabilityCount($"chosen-to-{end.Key}", end.Value)),
            .. Kinds.Select(kind => new CompletabilityCount(kind, Kind(kind))),
        ], totals.Rows, findings);
    }

    internal const string ResponseBlocked = "response-blocked", ResponseTargetStops = "response-target-stops";
    private const string RecordStops = "record-stops", ResponseNotShown = "response-not-shown", ResponseStops = "response-stops", ResponseAlone = "response-without-record",
        EffectRefused = "effect-refused", ScriptRefused = "script-refused", Watchdog = "watchdog", StepLimit = "step-limit";
    private static readonly string[] Kinds = [RecordStops, ResponseBlocked, ResponseTargetStops, ResponseNotShown, ResponseStops, ResponseAlone, EffectRefused, ScriptRefused, Watchdog, StepLimit];

    private static readonly WatchdogRules Rules = WatchdogRules.Embedded();

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private sealed class Totals
    {
        public int Records, Responses, Opened, Chosen, Effects, Resumes;
        public readonly SortedDictionary<string, int> Ends = new(StringComparer.Ordinal);
        public readonly List<string> Rows = [];
        public readonly SortedDictionary<(string Kind, string Subject), string> Findings = new(Comparer<(string Kind, string Subject)>.Create((a, b) =>
            Array.IndexOf(Kinds, a.Kind).CompareTo(Array.IndexOf(Kinds, b.Kind)) is not 0 and var kind ? kind : string.CompareOrdinal(a.Subject, b.Subject)));

        public void Add(Totals part)
        {
            Records += part.Records; Responses += part.Responses; Opened += part.Opened; Chosen += part.Chosen; Effects += part.Effects; Resumes += part.Resumes;
            foreach (var (end, count) in part.Ends) Ends[end] = Ends.GetValueOrDefault(end) + count;
            Rows.AddRange(part.Rows);
            foreach (var (key, detail) in part.Findings) Findings.TryAdd(key, detail);
        }
    }

    private sealed class FileWalk(DialogWalkFile file, DialogStageData data, int maxSteps, Totals totals)
    {
        private readonly ScrProgram? _script = data.Content?.Script(file.Number).Program;
        private readonly HashSet<int> _stopped = [];
        private Dictionary<int, int> _callers = [];
        private int? _firstDialogLine;
        private int _steps, _opened, _chosen;

        public void Run()
        {
            if (file.Document is not { } document) { totals.Rows.Add($"dialog {file.Name} no records"); return; }
            var npcs = document.Records.Where(r => r.Role == DlgRecordRole.Npc).ToArray();
            totals.Records += npcs.Length; totals.Responses += document.Records.Count - npcs.Length;
            var sorted = document.Records.OrderBy(r => r.Id).ToArray();
            _callers = CallerLines(document, sorted);
            DlgRecord? owner = null;
            var chosen = new List<(DlgRecord Owner, DlgRecord Response)>();
            foreach (var record in sorted)
            {
                if (_steps >= maxSteps) { Limit(); break; }
                if (record.Role == DlgRecordRole.Npc) { owner = record; OpenRecord(document, record); }
                else if (owner is null) Find(ResponseAlone, Subject(record), "no NPC record before it");
                else chosen.Add((owner, record));
            }
            // The responses come after every record was opened, so one that leads to a record that stops is told apart from one that is refused itself.
            foreach (var (from, response) in chosen)
            {
                if (_steps >= maxSteps) { Limit(); break; }
                Choose(document, from, response);
            }
            totals.Opened += _opened; totals.Chosen += _chosen;
            totals.Rows.Add($"dialog {file.Name} records {_opened}/{npcs.Length} responses {_chosen}/{document.Records.Count - npcs.Length} steps {_steps}");
        }

        private void Limit() => Find(StepLimit, file.Name, $"{_opened} records opened, {_chosen} responses chosen in {maxSteps} steps");

        private void OpenRecord(DlgDocument document, DlgRecord record)
        {
            _steps++; _opened++;
            Talk(stage =>
            {
                var conversation = stage.Begin(document, record.Id, CallerLine(record.Id));
                if (Stopped(document, conversation) is { } why) { _stopped.Add(record.Id); Find(RecordStops, Subject(record), why); }
                Effects(conversation);
            });
        }

        private void Choose(DlgDocument document, DlgRecord owner, DlgRecord response)
        {
            _steps++;
            var alone = Alone(document, owner, response);
            Talk(stage =>
            {
                if (Operations(response.Action).Any(o => Code(o) == "uw")) stage.HolderWaits();
                var conversation = stage.Begin(alone, owner.Id, CallerLine(owner.Id));
                if (Stopped(alone, conversation) is { } unopened) { Find(ResponseBlocked, Subject(response), unopened); return; }
                if (conversation.Options.FirstOrDefault(o => o.TextKind != DialogOptionTextKind.Fallback) is not { } option)
                {
                    Find(ResponseNotShown, Subject(response), Marker(response));
                    return;
                }
                if (option.Block is { } block)
                {
                    if (option.Target is { } target && _stopped.Contains(target.Value)) Find(ResponseTargetStops, Subject(response), $"to {target.Value}");
                    else Find(ResponseBlocked, Subject(response), $"{block.Kind}{At(alone, block.Source)}");
                    return;
                }
                _chosen++;
                stage.Choose(option);
                if (Stopped(alone, conversation) is { } why) Find(ResponseStops, Subject(response), why);
                Effects(conversation);
                var end = conversation.End is { } ended ? ended.Kind.ToString() : conversation.Phase.ToString();
                totals.Ends[end] = totals.Ends.GetValueOrDefault(end) + 1;
                if (stage.Resumed is { } resumed) Resume(stage, response, resumed);
            });

            void Resume(DialogStage stage, DlgRecord from, string resumed)
            {
                totals.Resumes++;
                foreach (var failure in stage.Host.LastRun?.LineFailures ?? []) Find(ScriptRefused, $"{failure.Script}:{failure.Line}", $"{failure.Command} {failure.Refusal.Code}");
                var status = resumed.Split(' ')[^1];
                if (status is "Started" or "ScriptEnded" or "GenericGreeting" or "ScriptRemoved") return;
                if (stage.Host.Scripts.LastRefusal is { } refusal && refusal.Origin is { } origin)
                    Find(ScriptRefused, $"{origin.Script}:{origin.Line}", $"{origin.Command} {status}");
                else Find(ScriptRefused, Subject(from), $"{status} resumed at {resumed.Split(' ')[1]}");
            }
        }

        // One talk on a stage of its own, with a log watchdog of its own: the stage is one session, as the watchdog's counters are.
        private void Talk(Action<DialogStage> act)
        {
            var watchdog = new SessionWatchdog(Rules);
            using var stage = new DialogStage(file.Number, data, line => watchdog.Feed(line, DateTime.UnixEpoch));
            act(stage);
            foreach (var hit in watchdog.Snapshot().Entries) Find(Watchdog, $"{file.Name}:{stage.Node}:{hit.Rule}", $"{hit.Severity} x{hit.Count}");
        }

        // The script line whose dialog action the talk came from: the first one whose node leads to the record through the responses of the file, else the script's first dialog action, else line 0.
        private Dictionary<int, int> CallerLines(DlgDocument document, IReadOnlyList<DlgRecord> sorted)
        {
            var lines = new Dictionary<int, int>();
            for (var line = 0; line < (_script?.Lines.Count ?? 0); line++)
                foreach (var action in new[] { _script!.Lines[line].OnTrue, _script.Lines[line].OnFalse })
                {
                    if (action.Type != ScrCatalogue.Action.Dialog) continue;
                    _firstDialogLine ??= line;
                    if (action.Kind(0) != (byte)ScrValueKind.Number) continue;
                    var work = new Queue<int>([action.Value(0)]);
                    while (work.TryDequeue(out var node))
                    {
                        if (!document.TryGetRecord(node, out var npc) || npc!.Role != DlgRecordRole.Npc || !lines.TryAdd(node, line)) continue;
                        foreach (var reply in sorted.SkipWhile(r => r != npc).Skip(1).TakeWhile(r => r.Role == DlgRecordRole.Player))
                            if (reply.ResponseValue is > 0 and var next) work.Enqueue(next);
                    }
                }
            return lines;
        }

        private int CallerLine(int node) => _callers.TryGetValue(node, out var line) ? line : _firstDialogLine ?? 0;

        private void Effects(DialogConversation conversation)
        {
            foreach (var effect in conversation.Effects)
            {
                totals.Effects++;
                if (effect.Outcome is DialogCommandAttemptOutcome.Applied) continue;
                Find(EffectRefused, $"{file.Name}:{effect.Source.RecordId.Value}:{effect.Source.OperationOrdinal}", $"{effect.Command.GetType().Name} {effect.Outcome}");
            }
        }

        private void Find(string kind, string subject, string detail) => totals.Findings.TryAdd((kind, subject), detail);

        private string Subject(DlgRecord record) => $"{file.Name}:{record.Id}";
    }

    // The generated-text marker of a reply and the number after it (u:12), never its words.
    private static string Marker(DlgRecord response) => response.Text.Bytes is [var letter, (byte)':', ..]
        ? $"{char.ToLowerInvariant((char)letter)}:{string.Concat(response.Text.Bytes.Skip(2).SkipWhile(b => b == ' ').TakeWhile(b => char.IsAsciiDigit((char)b)).Select(b => (char)b))}" : "text";

    private static string[] Operations(DlgField field) => Encoding.Latin1.GetString([.. field.Bytes]).Split(',');

    private static string Code(string operation) => operation.TrimStart() is { Length: > 1 } text && char.IsAsciiLetterOrDigit(text[0]) | text[0] == '$' ? text[..2].Trim().ToLowerInvariant() : "";

    // Where an operation stands and its two-letter code (the operations of a field are separated by commas).
    private static string At(DlgDocument document, DialogOperationSource? source)
    {
        if (source is not { } at) return "";
        var code = document.TryGetRecord(at.RecordId.Value, out var record) && at.FieldKind is DlgFieldKind.Condition or DlgFieldKind.Action
            ? Code(Operations(record!.Fields[(int)at.FieldKind]).ElementAtOrDefault(at.OperationOrdinal) ?? "") : "";
        return $" at {at.RecordId.Value} {at.FieldKind} {at.OperationOrdinal}{(code.Length > 0 ? " " + code : "")}";
    }

    private static string? Stopped(DlgDocument document, DialogConversation conversation) => conversation.Phase switch
    {
        DialogConversationPhase.AtFrontier => $"{conversation.Frontier!.Kind}{At(document, conversation.Frontier.Source)}{(conversation.Frontier.Response is { } r ? $" response {r.Value}" : "")}",
        DialogConversationPhase.Failed => $"{conversation.Failure!.Kind}{At(document, conversation.Failure.Source)}{(conversation.Failure.Response is { } r ? $" response {r.Value}" : "")}",
        _ => null,
    };

    /// <summary>The file with <paramref name="owner"/> as a plain line whose one reply is <paramref name="response"/>, open to every hero (no gender, intelligence or condition); every other record stays as it is.</summary>
    internal static DlgDocument Alone(DlgDocument document, DlgRecord owner, DlgRecord response)
    {
        var dropped = new HashSet<DlgRecord>();
        var sorted = document.Records.OrderBy(r => r.Id).ToArray();
        for (var i = Array.IndexOf(sorted, owner) + 1; i < sorted.Length && sorted[i].Role == DlgRecordRole.Player; i++)
            if (sorted[i] != response) dropped.Add(sorted[i]);
        var bytes = new List<byte>(document.PayloadLength);
        foreach (var record in document.Records)
        {
            if (dropped.Contains(record)) continue;
            for (var field = DlgFieldKind.Id; field <= DlgFieldKind.Action; field++)
            {
                bytes.Add((byte)'{');
                if (record == owner && field is DlgFieldKind.Text or DlgFieldKind.AlternateText) bytes.Add((byte)'-');
                else if (record == response && field == DlgFieldKind.Iq) bytes.Add((byte)'1');
                else if (record == owner && field == DlgFieldKind.Action || record == response && field is DlgFieldKind.AlternateText or DlgFieldKind.Condition) { }
                else bytes.AddRange(record.Fields[(int)field].Bytes);
                bytes.Add((byte)'}');
            }
        }
        return DlgReader.Read(bytes.ToArray(), ScriptContent.OriginalDialogs);
    }
}
