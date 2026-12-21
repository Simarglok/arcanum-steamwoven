using System.Text.Json;
using Arcanum.Data.Content;

namespace Arcanum.CrashSiteProbe;

// ARC-SCRIPT-2837 research only (script-trigger audit TQ2): which installed examine (point 0)
// scripts change state when they run, per object type. It decodes, it never executes. A script
// is classified by the actions of the lines a run of it can reach from line 0, calls followed
// (CsLiveSet). Only numbers leave the probe.
internal static partial class Program
{
    internal const int ExamineEffectNone = 0, ExamineEffectOutput = 1, ExamineEffectState = 2;
    private const int ExaminePoint = 0;

    // Actions that steer or only read: returns, goto, loops, call script, and the object-role store of assign object (15), which
    // changes a role or an object variable of the run only.
    private static readonly HashSet<int> ExamineNoneActions = [0, 1, 2, 3, 7, 15, 18, 19, 20];
    // Actions that only show something (a line, a window, a sound, an animation): no object, flag or counter changes.
    private static readonly HashSet<int> ExamineOutputActions = [4, 23, 24, 62, 64, 65, 82, 83, 87, 114, 120, 129];
    // Actions that only write a number store: the operand slots they write (ScrInterpreter). The destination decides: a counter (kind 0),
    // a global variable (1) or a global flag (4) is state; a local variable (2) lives for the run only.
    private static readonly Dictionary<int, int[]> ExamineStores = new()
    {
        [10] = [0], [11] = [0], [12] = [0], [13] = [0], [14] = [0], [42] = [0], [37] = [2], [34] = [1], [84] = [1], [47] = [2], [33] = [2], [29] = [2],
        [80] = [4], [71] = [2], [95] = [1, 2], [107] = [1, 2], [108] = [1, 2], [91] = [3], [38] = [1], [39] = [1], [89] = [1], [32] = [1], [70] = [1], [111] = [1], [90] = [0],
        [96] = [0], [97] = [0], [98] = [0], [105] = [0],
    };

    internal static int ExamineActionEffect(WorldClause clause)
    {
        if (clause.Type == 0 || ExamineNoneActions.Contains(clause.Type)) return ExamineEffectNone;
        if (ExamineOutputActions.Contains(clause.Type)) return ExamineEffectOutput;
        if (ExamineStores.TryGetValue(clause.Type, out var slots)) return slots.Any(slot => clause.Kinds[slot] is 0 or 1 or 4) ? ExamineEffectState : ExamineEffectNone;
        return ExamineEffectState;
    }

    /// <summary>The action number, with the kind of the written variable for the actions that only write a number store (counter, global variable, global flag).</summary>
    internal static string ExamineStateKey(WorldClause clause)
    {
        if (!ExamineStores.TryGetValue(clause.Type, out var slots)) return clause.Type.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var kind = clause.Kinds[slots.First(slot => clause.Kinds[slot] is 0 or 1 or 4)];
        return $"{clause.Type}:{(kind switch { 0 => "counter", 1 => "global_var", _ => "global_flag" })}";
    }

    /// <summary>The strongest effect of a run from line 0 of <paramref name="root"/>, calls followed, and the action types that cause a state effect.</summary>
    internal static (int Effect, SortedSet<string> StateActions, bool Deferred) ExamineScriptEffect(IReadOnlyDictionary<int, WorldScript> scripts, int root)
    {
        var live = CsLiveSet(scripts, [root]); var effect = ExamineEffectNone; var state = new SortedSet<string>(StringComparer.Ordinal); var deferred = false;
        foreach (var (number, (reachTrue, reachFalse)) in live.Reach)
            for (var line = 0; line < scripts[number].Lines.Count; line++)
                foreach (var (reached, clause) in new[] { (reachTrue[line], scripts[number].Lines[line].True), (reachFalse[line], scripts[number].Lines[line].False) })
                {
                    if (!reached) continue;
                    var e = ExamineActionEffect(clause);
                    effect = Math.Max(effect, e);
                    if (e == ExamineEffectState) state.Add(ExamineStateKey(clause));
                    // Call in/at and call-ex run a script later or on a computed object: the callee is not followed.
                    if (clause.Type is 54 or 55 or 81) deferred = true;
                }
        return (effect, state, deferred);
    }

    private static int ProbeExamineCensus(string[] args)
    {
        if (args.Length is not (2 or 4) || args[0] != "--game-root" || (args.Length == 4 && args[2] != "--module"))
            throw new ArgumentException("EXAMINE_CENSUS_USAGE --examine-census --game-root PATH [--module NAME]");
        var discovery = ContentMountPlan.Discover(args[1], args.Length == 4 ? args[3] : ContentMountPlan.DefaultModule);
        if (discovery.Status != ContentMountStatus.Ready) throw new InvalidDataException("EXAMINE_CENSUS_MOUNT_" + discovery.Status);
        var opened = ContentStack.Open(discovery.Plan!);
        if (opened.Status != ContentStackStatus.Ready) throw new InvalidDataException("EXAMINE_CENSUS_STACK_" + opened.Status);
        using var stack = opened.Stack!;
        var keys = CensusKeys(stack);
        var refusals = new CensusTally();
        byte[]? Read(ContentCandidate candidate, string role)
        {
            var result = stack.Read(candidate);
            if (result.Status == ContentReadStatus.Read) return result.Bytes!;
            refusals.Add($"{role}|EXAMINE_CENSUS_READ_{result.Status}");
            return null;
        }
        var scripts = new SortedDictionary<int, WorldScript>(); var undecodable = 0;
        foreach (var group in keys.Keys.Where(k => k.StartsWith("scr/", StringComparison.Ordinal) && k.Count(c => c == '/') == 1 && k.EndsWith(".scr", StringComparison.Ordinal))
            .Select(k => (Key: k, Number: ScriptNumberFromFile(k[4..]))).Where(p => p.Number is > 0).GroupBy(p => p.Number!.Value))
        {
            if (Read(keys[group.Select(p => p.Key).Order(StringComparer.Ordinal).Last()], "scr") is not { } bytes) { undecodable++; continue; }
            try { scripts[group.Key] = DecodeWorldScript(bytes); } catch (InvalidDataException) { undecodable++; }
        }
        var walk = SaWalk(keys, Read, s => s != 0, refusals);
        var examine = walk.Hits.Where(h => h.Sap == ExaminePoint).ToArray();
        var effects = examine.Select(h => h.Script).Distinct().ToDictionary(n => n, n => scripts.ContainsKey(n) ? ExamineScriptEffect(scripts, n) : (Effect: -1, StateActions: new SortedSet<string>(), Deferred: false));
        object Tally(IEnumerable<SaHit> rows)
        {
            var list = rows.ToArray(); var numbers = list.Select(h => h.Script).Distinct().ToArray();
            int Slots(int e) => list.Count(h => effects[h.Script].Effect == e);
            int Scripts(int e) => numbers.Count(n => effects[n].Effect == e);
            return new
            {
                slots = list.Length, scripts = numbers.Length,
                slots_state = Slots(ExamineEffectState), scripts_state = Scripts(ExamineEffectState),
                slots_output_only = Slots(ExamineEffectOutput), scripts_output_only = Scripts(ExamineEffectOutput),
                slots_none = Slots(ExamineEffectNone), scripts_none = Scripts(ExamineEffectNone),
                slots_missing_script = Slots(-1), scripts_deferred_call = numbers.Count(n => effects[n].Deferred),
                state_action_types = numbers.SelectMany(n => effects[n].StateActions.Select(t => (Script: n, Type: t))).GroupBy(x => x.Type).OrderBy(g => g.Key, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.Count()),
            };
        }
        // Rows are object slots (sector objects and editor mobiles); the aggregate repeats the mobiles and prototypes are defaults the objects inherit.
        var rows = examine.Where(h => h.Kind is not "aggregate" and not "prototype").ToArray();
        var report = new
        {
            examine_point = ExaminePoint, scripts_decoded = scripts.Count, scripts_undecodable = undecodable,
            all_rows = Tally(rows), prototype_defaults = Tally(examine.Where(h => h.Kind == "prototype")),
            by_object_type = rows.GroupBy(h => h.Type ?? -1).OrderBy(g => g.Key).ToDictionary(g => g.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), g => Tally(g)),
            by_source = rows.GroupBy(h => h.Kind).OrderBy(g => g.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => Tally(g)),
            refusals = refusals.Snapshot(),
        };
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }

    private static void ExamineCensusSelfTest()
    {
        static void Check(bool condition, string label) { if (!condition) throw new InvalidOperationException("examine-census self-test failed: " + label); }
        static WorldClause Clause(int type, byte kind, params int[] values) => new(type, [kind, kind, kind, kind, kind, kind, kind, kind], [.. values, .. new int[8 - values.Length]]);
        Check(ExamineActionEffect(Clause(0, 3)) == ExamineEffectNone && ExamineActionEffect(Clause(1, 3)) == ExamineEffectNone && ExamineActionEffect(Clause(2, 3)) == ExamineEffectNone, "returns write nothing");
        Check(ExamineActionEffect(Clause(24, 3)) == ExamineEffectOutput && ExamineActionEffect(Clause(23, 3)) == ExamineEffectOutput, "print and float line are output only");
        Check(ExamineActionEffect(Clause(8, 3)) == ExamineEffectState && ExamineActionEffect(Clause(100, 3)) == ExamineEffectState && ExamineActionEffect(Clause(66, 3)) == ExamineEffectState, "flags and items are state");
        Check(ExamineActionEffect(Clause(10, 2)) == ExamineEffectNone && ExamineActionEffect(Clause(10, 0)) == ExamineEffectState && ExamineActionEffect(Clause(11, 1)) == ExamineEffectState, "arithmetic into a local variable is not state");
        Check(ExamineActionEffect(Clause(37, 4)) == ExamineEffectState && ExamineActionEffect(Clause(34, 1)) == ExamineEffectState && ExamineActionEffect(Clause(34, 2)) == ExamineEffectNone, "getters are judged by the store they write");
        var readCounter = new WorldClause(37, [0, 0, 2, 0, 0, 0, 0, 0], [0, 0, 0, 0, 0, 0, 0, 0]);
        Check(ExamineActionEffect(readCounter) == ExamineEffectNone, "a counter read as a bound is not a write");
        var hpLocals = new WorldClause(107, [0, 2, 2, 0, 0, 0, 0, 0], new int[8]); var hpMixed = new WorldClause(107, [0, 2, 4, 0, 0, 0, 0, 0], new int[8]);
        Check(ExamineActionEffect(hpLocals) == ExamineEffectNone && ExamineActionEffect(hpMixed) == ExamineEffectState && ExamineActionEffect(new WorldClause(91, [0, 0, 0, 2, 0, 0, 0, 0], new int[8])) == ExamineEffectNone &&
            ExamineActionEffect(new WorldClause(91, [0, 0, 0, 1, 0, 0, 0, 0], new int[8])) == ExamineEffectState, "get hit points and magick-tech adjustment write local stores only when their slots are locals");
        Check(ExamineActionEffect(Clause(15, 0)) == ExamineEffectNone, "assign object changes a role of the run only");
        Check(ExamineStateKey(Clause(10, 0)) == "10:counter" && ExamineStateKey(Clause(10, 1)) == "10:global_var" && ExamineStateKey(Clause(8, 3)) == "8", "state keys name the written variable kind");
        Check(ExamineActionEffect(Clause(142, 3)) == ExamineEffectState, "an unknown action is counted as state, the safe side");
        Console.WriteLine("examine-census self-test: PASS (action classes, local variable writes, unknown actions)");
    }
}
