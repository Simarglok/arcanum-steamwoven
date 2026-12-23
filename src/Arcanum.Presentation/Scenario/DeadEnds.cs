using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data;
using Arcanum.Data.Scripts;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-SCRIPT-5364 (epic #4341, layer 2, slice 3): the dead ends of the module, by identifiers and counts only. Three kinds: a quest that is tested and never written; a quest state a reachable test asks for and no
/// reachable setter gives; a dialog record a hero cannot leave, whatever the conditions of its replies answer. A record that can be left in the data and not with the replies the dialog walk found blocked is
/// a kind of its own: a defect of Steamwoven, not a fact of the data.
/// </summary>
public static partial class DeadEnds
{
    public const string QuestOnlyRead = "quest-only-read", QuestStateNeverWritten = "quest-state-never-written", DialogNoWayOut = "dialog-no-way-out", DialogNoWayOutSteamwoven = "dialog-no-way-out-steamwoven";

    private const int Unknown = 0, Accepted = 2, Completed = 4, OtherCompleted = 5, Botched = 6;
    private const int HighestIntelligence = 20, ShownReplies = 5;

    /// <summary>A number read as the C library's atoi reads it.</summary>
    [GeneratedRegex(@"^\s*([+-]?\d{1,9})", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingNumber();

    /// <summary>A dialog transfer that goes on at a node: join or stop waiting with the way (0 asks, 1 forces), or an expert teacher with the skill; then the node.</summary>
    [GeneratedRegex(@"^\s*(?:jo|uw|et)\s*-?\d+\s+(-?\d{1,9})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Transfer();

    /// <param name="files">The dialog files whose records are checked (<see cref="DialogWalk.Files"/>).</param>
    /// <param name="walk">The findings of <see cref="DialogWalk.Check"/> over the same files: the replies Steamwoven shows and does not let the player choose.</param>
    /// <param name="issue">The issue of such a finding, named beside each record it closes.</param>
    public static CompletabilityReport Check(ModuleScripts module, IReadOnlyList<DialogWalkFile> files, IReadOnlyList<CompletabilityFinding> walk, Func<CompletabilityFinding, string> issue)
    {
        ArgumentNullException.ThrowIfNull(module); ArgumentNullException.ThrowIfNull(files); ArgumentNullException.ThrowIfNull(walk); ArgumentNullException.ThrowIfNull(issue);
        var counts = new List<CompletabilityCount>(); var rows = new List<string>(); var findings = new List<CompletabilityFinding>();
        Quests(module, counts, rows, findings);
        var blocked = walk.Where(f => f.Kind is DialogWalk.ResponseBlocked or DialogWalk.ResponseTargetStops).ToDictionary(f => f.Subject);
        int records = 0, conditional = 0;
        foreach (var file in files)
        {
            if (file.Document is not { } document) continue;
            var talk = Talk(document);
            var npcs = document.Records.Where(r => r.Role == DlgRecordRole.Npc).Select(r => r.Id).ToHashSet();
            records += npcs.Count;
            CompletabilityFinding? Blocked(Reply reply) => blocked.GetValueOrDefault($"{file.Name}:{reply.Id}");
            var data = Trapped(talk, _ => true, sure: false);
            conditional += Trapped(talk, _ => true, sure: true).Keys.Count(npcs.Contains);
            foreach (var (id, heroes) in data.Where(d => npcs.Contains(d.Key)))
                findings.Add(new(DialogNoWayOut, $"{file.Name}:{id}", $"{heroes}; {string.Join(", ", talk[id].Select(r => $"{r.Id} to {r.Node}"))}"));
            foreach (var (id, heroes) in Trapped(talk, reply => Blocked(reply) is null, sure: false).Where(d => npcs.Contains(d.Key)))
                if (!data.TryGetValue(id, out var known) || known != heroes)
                    findings.Add(new(DialogNoWayOutSteamwoven, $"{file.Name}:{id}", $"{heroes}; " + string.Join(", ", Behind(talk, id, Blocked).GroupBy(b => issue(b.Finding)).OrderBy(g => g.Key, StringComparer.Ordinal)
                        .Select(g => $"{g.Key} blocks {string.Join('/', g.Select(b => b.Reply))}"))));
        }
        counts.Add(new("dialog-files", files.Count)); counts.Add(new("dialog-records", records)); counts.Add(new("dialog-records-exit-only-on-condition", conditional));
        string[] kinds = [QuestOnlyRead, QuestStateNeverWritten, DialogNoWayOut, DialogNoWayOutSteamwoven];
        counts.AddRange(kinds.Select(kind => new CompletabilityCount(kind, findings.Count(f => f.Kind == kind))));
        return new(counts, rows, [.. findings.OrderBy(f => Array.IndexOf(kinds, f.Kind))]);
    }

    /// <summary>A test of a quest's state: the hero's own state or the game-wide one, equal to the number or (dialog <c>qa</c>) at least it.</summary>
    private readonly record struct Test(int Quest, int State, bool Shared, bool AtLeast);

    private static void Quests(ModuleScripts module, List<CompletabilityCount> counts, List<string> rows, List<CompletabilityFinding> findings)
    {
        var reach = ScriptReach.From(module.Scripts, module.Roots, module.Dialogs);
        var entries = QuestStateReach.Entries(module);
        var tests = new SortedDictionary<(int Quest, int State, bool Shared, bool AtLeast), (SortedSet<int> Scripts, SortedSet<int> Dialogs)>();
        var read = new SortedDictionary<int, (SortedSet<int> Scripts, SortedSet<int> Dialogs)>();
        var written = new HashSet<int>();
        var own = new HashSet<(int Quest, int State)>(); var shared = new HashSet<(int Quest, int State)>();
        var unreached = 0;

        void Read(Test test, bool reached, bool dialog, int number)
        {
            if (!read.TryGetValue(test.Quest, out var readers)) read[test.Quest] = readers = ([], []);
            (dialog ? readers.Dialogs : readers.Scripts).Add(number);
            if (!reached) { unreached++; return; }
            var key = (test.Quest, test.State, test.Shared, test.AtLeast);
            if (!tests.TryGetValue(key, out var at)) tests[key] = at = ([], []);
            (dialog ? at.Dialogs : at.Scripts).Add(number);
        }

        foreach (var (number, program) in module.Scripts)
            for (var line = 0; line < program.Lines.Count; line++)
            {
                var row = program.Lines[line];
                var game = row.Condition.Type == ScrCatalogue.Condition.GlobalQuestState;
                if ((game || row.Condition.Type == ScrCatalogue.Condition.PcQuestState) && QuestStateReach.Literal(row.Condition, game ? 0 : 1) is { } tested
                    && QuestStateReach.Literal(row.Condition, game ? 1 : 2) is { } state)
                    Read(new(tested, state, game, AtLeast: false), reach.Reached(number, line, true), dialog: false, number);
                foreach (var arm in (bool[])[true, false])
                {
                    var action = arm ? row.OnTrue : row.OnFalse;
                    var wide = action.Type == ScrCatalogue.Action.SetGlobalQuestState;
                    if (!wide && action.Type != ScrCatalogue.Action.SetPcQuestState) continue;
                    if (QuestStateReach.Literal(action, wide ? 0 : 1) is not { } quest || QuestStateReach.Literal(action, wide ? 1 : 2) is not { } to) continue;
                    written.Add(quest);
                    if (reach.Reached(number, line, arm)) (wide ? shared : own).Add((quest, to));
                }
            }
        foreach (var (number, dialog) in module.Dialogs)
            foreach (var record in dialog.Records)
            {
                foreach (Match m in QuestStateReach.Operations(record.Condition))
                {
                    // A missing state is read as 0.
                    int quest = QuestStateReach.Number(m.Groups[2]), state = m.Groups[3].Success ? QuestStateReach.Number(m.Groups[3]) : 0;
                    var code = m.Groups[1].Value.ToLowerInvariant();
                    // "At most" holds for a quest the hero never heard of, unless the number is below 0: then nothing passes (ledger QL1).
                    Read(new(quest, code == "qb" ? Math.Min(Unknown, state) : state, Shared: false, AtLeast: code == "qa"), entries.Contains(number), dialog: true, number);
                }
                foreach (Match m in QuestStateReach.Operations(record.Action))
                    if (m.Groups[1].Value.Equals("qu", StringComparison.OrdinalIgnoreCase) && m.Groups[3].Success)
                    {
                        var quest = QuestStateReach.Number(m.Groups[2]);
                        written.Add(quest);
                        if (entries.Contains(number)) own.Add((quest, QuestStateReach.Number(m.Groups[3])));
                    }
            }

        // The states the game itself gives (ledger QL2, SQ2, SQ7, SQ16, SQ17): the hero's quest starts unknown and the game-wide one accepted; the game-wide state follows the hero's completion or botch,
        // and one a script completed or botched turns the hero's next change into "completed by another" or a botch.
        bool Holds(Test test)
        {
            var (quest, wanted) = (test.Quest, test.State);
            var held = new HashSet<int>();
            var mine = own.Where(s => s.Quest == quest).Select(s => s.State).ToHashSet();
            if (test.Shared)
            {
                held.Add(Accepted);
                foreach (var end in (int[])[Completed, Botched])
                    if (mine.Contains(end) || shared.Contains((quest, end))) held.Add(end);
            }
            else
            {
                held.Add(Unknown);
                held.UnionWith(mine);
                if (mine.Count > 0 && shared.Contains((quest, Completed))) held.Add(OtherCompleted);
                if (mine.Count > 0 && shared.Contains((quest, Botched))) held.Add(Botched);
            }
            return test.AtLeast ? held.Any(s => s >= wanted) : held.Contains(wanted);
        }

        foreach (var (quest, readers) in read)
        {
            var only = !written.Contains(quest);
            rows.Add($"quest {quest} read by {QuestStateReach.Names(readers.Scripts, readers.Dialogs)}{(only ? ", never written" : "")}");
            if (only) findings.Add(new(QuestOnlyRead, $"{quest}", QuestStateReach.Names(readers.Scripts, readers.Dialogs)));
        }
        foreach (var (key, readers) in tests)
            if (written.Contains(key.Quest) && !Holds(new(key.Quest, key.State, key.Shared, key.AtLeast)))
                findings.Add(new(QuestStateNeverWritten, $"{key.Quest}:{key.State}{(key.AtLeast ? "+" : "")}{(key.Shared ? " game-wide" : "")}", QuestStateReach.Names(readers.Scripts, readers.Dialogs)));
        counts.AddRange([new("quests-read", read.Count), new("quests-written", written.Count), new("quest-tests", tests.Count), new("quest-tests-in-unreached-places", unreached)]);
    }

    /// <summary>One reply of a record: where it leads (null: out of the talk; a number no record bears leads nowhere) and what offers it.</summary>
    /// <param name="Never">The game leaves the reply out and still counts it among the five.</param>
    private sealed record Reply(int Id, int? Node, int Gender, int Iq, bool Conditional, bool Never);

    // The blocked replies of the record and of every record it leads to.
    private static List<(int Reply, CompletabilityFinding Finding)> Behind(SortedDictionary<int, IReadOnlyList<Reply>> talk, int from, Func<Reply, CompletabilityFinding?> blocked)
    {
        var found = new SortedDictionary<int, CompletabilityFinding>();
        var seen = new HashSet<int> { from };
        var work = new Queue<int>(seen);
        while (work.TryDequeue(out var id))
            foreach (var reply in talk.GetValueOrDefault(id) ?? [])
            {
                if (blocked(reply) is { } finding) found[reply.Id] = finding;
                else if (reply.Node is { } node && seen.Add(node)) work.Enqueue(node);
            }
        return [.. found.Select(f => (f.Key, f.Value))];
    }

    // Every record a talk can stand at, with the replies after it up to the next NPC record. The original looks a node up by its number only (0x416AB0), so a reply may lead to a player's record: it is said as a line,
    // and the replies after it are offered (ledger FLM2, 0x414E60).
    private static SortedDictionary<int, IReadOnlyList<Reply>> Talk(DlgDocument document)
    {
        var talk = new SortedDictionary<int, IReadOnlyList<Reply>>();
        var replies = new List<Reply>();
        foreach (var record in document.Records.OrderByDescending(r => r.Id))
        {
            talk[record.Id] = [.. replies];
            if (record.Role == DlgRecordRole.Npc) { replies.Clear(); continue; }
            var text = Text(record.Text).TrimStart();
            var service = text.StartsWith("u:", StringComparison.OrdinalIgnoreCase) && Leading(text[2..]) is 12 or 14;
            replies.Insert(0, new(record.Id, Node(document, record, text), record.AlternateText.Length == 0 ? -1 : Leading(Text(record.AlternateText)) ?? 0, record.IqValue ?? 0, Text(record.Condition).Trim().Length > 0, service));
        }
        return talk;
    }

    // Where a chosen reply leads. An attack and a window of the game (barter, sheet, schematics, identify, repair) end the talk whatever the response number says; else the last transfer of the action counts: a final line ends the talk, a join,
    // an unwait and an expert teacher who agrees go on at their node (only the hero who is accepted is followed, not the talk after a refusal).
    private static int? Node(DlgDocument document, DlgRecord reply, string text)
    {
        int? node = null; var transferred = false;
        foreach (var operation in Text(reply.Action).Split(','))
        {
            var code = operation.TrimStart();
            switch (code.Length >= 2 ? code[..2].ToLowerInvariant() : "")
            {
                case "co" or "ce" or "su" or "ii" or "ri": return null;
                case "fl": (node, transferred) = (null, true); break;
                case "jo" or "uw" or "et" when Transfer().Match(operation) is { Success: true } transfer: (node, transferred) = (QuestStateReach.Number(transfer.Groups[1]), true); break;
                // Without a node of the file the talk ends behind the accepted join or unwait (ARC-SCRIPT-5410).
                case "jo" or "uw": (node, transferred) = (null, true); break;
            }
        }
        // A join or an unwait to a node the file lacks ends the talk (ARC-SCRIPT-5410); a lesson to one is blocked, a finding of the dialog walk.
        if (transferred) return node is { } next && document.TryGetRecord(next, out _) ? next : null;
        return text.StartsWith("b:", StringComparison.OrdinalIgnoreCase) || reply.ResponseValue is not > 0 ? null : reply.ResponseValue;
    }

    /// <summary>
    /// The records some hero (either gender, intelligence 1 to 20) cannot leave, with those heroes. A reply may lead out when it is among the first five the hero can be offered; a record where no reply has to be offered
    /// is left by the game's own farewell. With <paramref name="sure"/> the conditions may also answer against the hero: then every exit that depends on one counts as closed.
    /// </summary>
    private static SortedDictionary<int, string> Trapped(SortedDictionary<int, IReadOnlyList<Reply>> talk, Func<Reply, bool> usable, bool sure)
    {
        var trapped = new SortedDictionary<int, (List<int> Female, List<int> Male)>();
        for (var gender = 0; gender <= 1; gender++)
            for (var iq = 1; iq <= HighestIntelligence; iq++)
            {
                var offers = talk.ToDictionary(t => t.Key, t => Offers(t.Value, gender, iq));
                var left = new HashSet<int>();
                bool Leads(Reply reply) => usable(reply) && (reply.Node is not { } node || left.Contains(node));
                bool Out((List<Reply> Can, List<Reply> Must) at) => sure
                    ? at.Must.Any(Leads) || at.Can.All(Leads)
                    // The farewell needs every condition to fail and no reply without one.
                    : at.Can.All(r => r.Conditional) || at.Can.Any(Leads);
                for (var grew = true; grew;)
                {
                    grew = false;
                    foreach (var (id, at) in offers)
                        if (!left.Contains(id) && Out(at)) grew = left.Add(id);
                }
                foreach (var id in talk.Keys.Where(id => !left.Contains(id)))
                {
                    if (!trapped.TryGetValue(id, out var heroes)) trapped[id] = heroes = ([], []);
                    (gender == 0 ? heroes.Female : heroes.Male).Add(iq);
                }
            }
        return new(trapped.ToDictionary(t => t.Key, t => t.Value.Female.SequenceEqual(t.Value.Male) ? Range("", t.Value.Male)
            : string.Join(" ", new[] { Range("female ", t.Value.Female), Range("male ", t.Value.Male) }.Where(r => r.Length > 0))));

        static string Range(string who, List<int> iq) => iq.Count switch { 0 => "", HighestIntelligence => who + "all", _ => $"{who}IQ {iq[0]}-{iq[^1]}{(iq[^1] - iq[0] + 1 == iq.Count ? "" : $" ({iq.Count} of them)")}" };
    }

    // The replies this hero can be offered, and those that are offered whatever the conditions answer (none when an earlier reply can take the fifth place).
    private static (List<Reply> Can, List<Reply> Must) Offers(IReadOnlyList<Reply> replies, int gender, int iq)
    {
        var can = new List<Reply>(); var must = new List<Reply>();
        int certain = 0, possible = 0;
        foreach (var reply in replies)
        {
            if (reply.Gender >= 0 && reply.Gender != gender || (reply.Iq < 0 ? iq > -(long)reply.Iq : iq < reply.Iq)) continue;
            if (certain >= ShownReplies) break;
            if (!reply.Never)
            {
                can.Add(reply);
                if (!reply.Conditional && possible < ShownReplies) must.Add(reply);
            }
            possible++;
            if (!reply.Conditional) certain++;
        }
        return (can, must);
    }

    private static string Text(DlgField field) => Encoding.Latin1.GetString([.. field.Bytes]);
    private static int? Leading(string text) => LeadingNumber().Match(text) is { Success: true } m ? int.Parse(m.Groups[1].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : null;
}
