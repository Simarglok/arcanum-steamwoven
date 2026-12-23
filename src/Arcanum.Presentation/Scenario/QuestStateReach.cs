using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data;
using Arcanum.Data.Scripts;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-SCRIPT-5362 (epic #4341, layer 2, slice 1): for every quest a script or a dialog file names, the states the data writes and the setters of each that a root can reach. The list is generated
/// from the data as in docs/research/quest-dialog-scene-inventory.md. A script setter counts when <see cref="ScriptReach"/> reaches its line; a dialog setter counts when its file has an entry: a
/// root a map holds reaches the script of its number, or a placed object's dialog-override point names it. Which record of the file a talk reaches is not asked here (the dialog walk, #5363).
/// </summary>
public static partial class QuestStateReach
{
    public const string UnreachableKind = "quest-state-unreachable";

    /// <summary>The dialog quest operations: <c>qu</c> in an action sets a state, every other use reads.</summary>
    [GeneratedRegex(@"\b(qu|qa|qb)\s*\(?\s*(-?\d{1,9})(?:(?:\s+|\s*,\s*)(-?\d{1,9}))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DialogOperation();

    /// <param name="followResumes">False leaves out the script lines only a dialog response of −N resumes at, as the inventory did.</param>
    public static CompletabilityReport Check(ModuleScripts module, bool followResumes = true)
    {
        ArgumentNullException.ThrowIfNull(module);
        var dialogs = followResumes ? module.Dialogs : null;
        var reach = ScriptReach.From(module.Scripts, module.Roots, dialogs);
        var quests = new SortedSet<int>();
        var states = new SortedDictionary<(int Quest, int State), Setters>();
        var computedStates = 0;
        void Write(int quest, int state, bool reached, bool dialog, int number)
        {
            if (!states.TryGetValue((quest, state), out var setters)) states[(quest, state)] = setters = new();
            (dialog ? reached ? setters.Dialogs : setters.UnreachedDialogs : reached ? setters.Scripts : setters.UnreachedScripts).Add(number);
        }

        foreach (var (number, program) in module.Scripts)
            for (var line = 0; line < program.Lines.Count; line++)
            {
                var row = program.Lines[line];
                if (Literal(row.Condition, row.Condition.Type switch { ScrCatalogue.Condition.PcQuestState => 1, ScrCatalogue.Condition.GlobalQuestState => 0, _ => -1 }) is { } read) quests.Add(read);
                foreach (var arm in (bool[])[true, false])
                {
                    var action = arm ? row.OnTrue : row.OnFalse;
                    var slot = action.Type switch { ScrCatalogue.Action.SetPcQuestState => 1, ScrCatalogue.Action.SetGlobalQuestState => 0, _ => -1 };
                    if (Literal(action, slot) is not { } quest) continue;
                    quests.Add(quest);
                    if (Literal(action, slot + 1) is { } state) Write(quest, state, reach.Reached(number, line, arm), dialog: false, number);
                    else computedStates++;
                }
            }

        var entries = Entries(module, followResumes);
        var stateless = new SortedSet<int>();
        foreach (var (number, dialog) in module.Dialogs)
            foreach (var record in dialog.Records)
            {
                foreach (Match m in Operations(record.Condition)) quests.Add(Number(m.Groups[2]));
                foreach (Match m in Operations(record.Action))
                {
                    var quest = Number(m.Groups[2]);
                    var sets = m.Groups[1].Value.Equals("qu", StringComparison.OrdinalIgnoreCase);
                    if (!sets) quests.Add(quest);
                    else if (m.Groups[3].Success && Number(m.Groups[3]) is var state and >= 0 and <= 6) { quests.Add(quest); Write(quest, state, entries.Contains(number), dialog: true, number); }
                    else stateless.Add(quest);
                }
            }

        var findings = states.Where(p => p.Value.Scripts.Count + p.Value.Dialogs.Count == 0)
            .Select(p => new CompletabilityFinding(UnreachableKind, $"{p.Key.Quest}:{p.Key.State}", Names(p.Value.UnreachedScripts, p.Value.UnreachedDialogs))).ToArray();
        CompletabilityCount[] counts =
        [
            new("scripts", module.Scripts.Count), new("dialog-files", module.Dialogs.Count), new("dialog-files-with-entry", entries.Count), new("unread", module.Unread.Count), new("roots", module.Roots.Count),
            new("quests", quests.Count), new("quests-never-written", quests.Count(q => !states.Keys.Any(k => k.Quest == q))), new("dialog-writes-without-state", stateless.Count), new("computed-states", computedStates),
            new("states-named-by-script", states.Values.Count(s => s.Scripts.Count + s.UnreachedScripts.Count > 0)), new("states-named-by-dialog", states.Values.Count(s => s.Dialogs.Count + s.UnreachedDialogs.Count > 0)),
            new("written-states", states.Count), new("reachable-states", states.Count - findings.Length),
            new("quests-set-by-script", states.Where(p => p.Value.Scripts.Count > 0).Select(p => p.Key.Quest).Distinct().Count()), new("script-writes", states.Values.Sum(s => s.Scripts.Count)),
            new("quests-set-by-dialog", states.Where(p => p.Value.Dialogs.Count > 0).Select(p => p.Key.Quest).Distinct().Count()), new("dialog-writes", states.Values.Sum(s => s.Dialogs.Count)),
        ];
        var rows = quests.Select(q => $"quest {q}: " + (states.Where(p => p.Key.Quest == q).Select(p =>
            $"{p.Key.State} <- {(p.Value.Scripts.Count + p.Value.Dialogs.Count == 0 ? "NONE, unreached " + Names(p.Value.UnreachedScripts, p.Value.UnreachedDialogs) : Names(p.Value.Scripts, p.Value.Dialogs))}")
            .ToArray() is { Length: > 0 } written ? string.Join("; ", written) : "only read")).ToArray();
        return new(counts, rows, findings);
    }

    /// <summary>The dialog files a talk can open: a root a map holds reaches the script of the file's number, or a placed object's dialog-override point names it.</summary>
    internal static IReadOnlySet<int> Entries(ModuleScripts module, bool followResumes = true)
    {
        var onMaps = ScriptReach.From(module.Scripts, module.PlacedRoots, followResumes ? module.Dialogs : null).Scripts.ToHashSet();
        return module.Dialogs.Keys.Where(n => onMaps.Contains(n) || module.DialogOverrides.Contains(n)).ToHashSet();
    }

    internal static int? Literal(ScrClause clause, int slot) => slot >= 0 && clause.Kind(slot) == (byte)ScrValueKind.Number ? clause.Value(slot) : null;
    internal static MatchCollection Operations(DlgField field) => DialogOperation().Matches(Encoding.Latin1.GetString([.. field.Bytes]));
    internal static int Number(Group group) => int.Parse(group.ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
    internal static string Names(IEnumerable<int> scripts, IEnumerable<int> dialogs) => string.Join(',', scripts.Select(n => $"scr {n}").Concat(dialogs.Select(n => $"dlg {n}")));

    private sealed class Setters
    {
        public SortedSet<int> Scripts { get; } = [];
        public SortedSet<int> Dialogs { get; } = [];
        public SortedSet<int> UnreachedScripts { get; } = [];
        public SortedSet<int> UnreachedDialogs { get; } = [];
    }
}
