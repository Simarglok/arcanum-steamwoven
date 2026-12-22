using Arcanum.Data;
using Arcanum.Data.Scripts;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-SCRIPT-5362: the script lines a run can reach from a set of root scripts, found without running anything: a root starts at line 0; literal calls (call, call in, call at) are followed to
/// their line, and the change-script actions to line 0 of the replacement; a dialog action resumes at the next line (a response of 0) and, when the dialog files are given, at line N for a player's reply with
/// response −N in the script's own dialog file. Both arms of a condition count as reached (no condition is evaluated), so the set is an upper bound. Call-ex runs an object's own attachment, which is a
/// root itself, and is not followed. A computed goto or call target ends the walk there and is counted.
/// </summary>
public sealed class ScriptReach
{
    private readonly Dictionary<int, (bool[] True, bool[] False)> _lines = [];
    private readonly HashSet<(int Script, int Line, bool Arm)> _computed = [];

    private ScriptReach() { }

    /// <summary>The scripts with at least one reached line.</summary>
    public IReadOnlyCollection<int> Scripts => _lines.Keys;

    /// <summary>Reached arms whose goto or call target is not a literal number: the walk does not go on there.</summary>
    public int ComputedTargets => _computed.Count;

    public bool Reached(int script, int line, bool arm) => _lines.TryGetValue(script, out var reached) && (arm ? reached.True : reached.False)[line];

    /// <param name="dialogs">The dialog files by script number, whose −N responses resume the script; null leaves those entries out.</param>
    public static ScriptReach From(IReadOnlyDictionary<int, ScrProgram> scripts, IEnumerable<int> roots, IReadOnlyDictionary<int, DlgDocument>? dialogs = null)
    {
        ArgumentNullException.ThrowIfNull(scripts); ArgumentNullException.ThrowIfNull(roots);
        var reach = new ScriptReach();
        var seen = new HashSet<(int, int)>();
        var work = new Queue<(int Script, int Line)>();
        void Add(int script, int line)
        {
            if (scripts.TryGetValue(script, out var program) && line >= 0 && line < program.Lines.Count && seen.Add((script, line))) work.Enqueue((script, line));
        }
        foreach (var root in roots) Add(root, 0);
        while (work.TryDequeue(out var at))
        {
            var program = scripts[at.Script];
            var line = program.Lines[at.Line];
            if (!reach._lines.TryGetValue(at.Script, out var reached)) reach._lines[at.Script] = reached = (new bool[program.Lines.Count], new bool[program.Lines.Count]);
            reached.True[at.Line] = true;
            Follow(line.OnTrue, true);
            if (line.Condition.Type == ScrCatalogue.Condition.True) continue;
            reached.False[at.Line] = true;
            Follow(line.OnFalse, false);

            void Follow(ScrClause action, bool arm)
            {
                int? Literal(int slot)
                {
                    if (action.Kind(slot) == (byte)ScrValueKind.Number) return action.Value(slot);
                    reach._computed.Add((at.Script, at.Line, arm));
                    return null;
                }
                switch (action.Type)
                {
                    case ScrCatalogue.Action.ReturnSkipDefault or ScrCatalogue.Action.ReturnRunDefault: return;
                    case ScrCatalogue.Action.Goto:
                        if (Literal(0) is { } target) Add(at.Script, target);
                        return;
                    case ScrCatalogue.Action.LoopBreak:
                        AfterLoop();
                        return;
                    case ScrCatalogue.Action.LoopFor:
                        AfterLoop();
                        break;
                    case ScrCatalogue.Action.Dialog:
                        if (dialogs is not null && dialogs.TryGetValue(at.Script, out var dialog))
                            foreach (var record in dialog.Records)
                                if (record is { ResponseKind: DlgResponseKind.Special, ResponseValue: { } response and > int.MinValue }) Add(at.Script, -response);
                        break;
                    case ScrCatalogue.Action.CallScript or ScrCatalogue.Action.CallScriptIn or ScrCatalogue.Action.CallScriptAt:
                        // A computed line is taken as line 0, as in the inventory.
                        if (Literal(0) is { } called) Add(called, Literal(1) ?? 0);
                        break;
                    case ScrCatalogue.Action.ChangeThisScript:
                        if (Literal(0) is { } next) Add(next, 0);
                        break;
                    case ScrCatalogue.Action.ChangeScript:
                        if (Literal(2) is { } attached) Add(attached, 0);
                        break;
                }
                Add(at.Script, at.Line + 1);
            }

            // A loop ends at the first later line whose condition is always true and whose true action ends the loop; the walk goes on after it.
            void AfterLoop()
            {
                for (var l = at.Line + 1; l < program.Lines.Count; l++)
                    if (program.Lines[l].Condition.Type == ScrCatalogue.Condition.True && program.Lines[l].OnTrue.Type == ScrCatalogue.Action.LoopEnd) { Add(at.Script, l + 1); return; }
            }
        }
        return reach;
    }
}
