using System.Globalization;
using System.Reflection;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// (Ledger R6335; opt-in: <c>DAT_ROOT</c>.) Every installed script of the points that can run with nobody behind the event (dying, taking damage and bust: poison, a script's damage or kill, a
/// knockback's collision, a PC's overexertion) runs through the real dispatcher with no triggerer, as do the scripts these runs call at once or later with none, and none stops for a missing object: a stop skips the default, which
/// cancels the damage or the death. The world's answers are drawn at random from the numbers the scripts compare with, many draws per script, so both sides of its conditions are taken. It sees a stop only: the reads that answer nobody otherwise than the original without a stop are in the ledger.
/// </summary>
[TestClass]
public sealed class ScriptNullAttackerRealDataTests
{
    private const int Draws = 400;
    // The two installed runs that call script ex with the missing attacker, and the dialog-point script of the object each names (ledger TZ74): the callee's slot is the map's, which this host does not read.
    private static readonly Dictionary<int, int> CallExCallees = new() { [1088] = 1087, [2713] = 1680 };
    private static readonly int[] Points = [ScrPoint.Dying, ScrPoint.TakingDamage, ScrPoint.Bust];

    [TestMethod, TestCategory("RealData")]
    public void No_installed_dying_damage_or_bust_script_stops_for_a_missing_attacker()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in run; this is not a synthetic pass."); return; }
        var census = InstalledScriptRoots.Read(root).Census;
        var stops = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var asked = new SortedSet<string>(StringComparer.Ordinal);
        var scripts = new SortedDictionary<int, int>();
        var called = new SortedSet<int>();
        foreach (var point in Points)
        {
            var kind = "point " + point.ToString(CultureInfo.InvariantCulture);
            var own = census.Walk().Where(c => c.Kind == kind && c.Line == 0).Select(c => c.Script).Distinct().ToArray();
            scripts[point] = own.Length;
            foreach (var script in own)
                for (var draw = 0; draw < Draws; draw++)
                {
                    var answers = DispatchProxy.Create<IAnyHost, RandomAnswers>();
                    var drawn = (RandomAnswers)(object)answers;
                    drawn.Begin(census, script, point, draw);
                    var options = new ScrRunOptions { Admission = AreaUseScriptHost.Admission, Record = new(), Rules = draw % 2 == 0 ? ScrRuleProfile.Steamwoven : ScrRuleProfile.Original };
                    var run = ScrDispatcher.RunObject(new(point, RandomAnswers.Victim, null, null), answers, options);
                    Note(kind, script, run);
                    var calls = new Queue<(int Script, int Line, ScrObjectRef? Attachee)>(Called(script, run));
                    for (var ran = 0; ran < 16 && calls.TryDequeue(out var call); ran++)
                    {
                        if (call.Line < 0) continue;
                        var later = ScrDispatcher.RunCall(new(call.Script, call.Line, null, call.Attachee), answers, options with { Admission = AreaScriptHost.CallSet(AreaScriptHost.SkillTalkAdmission) });
                        called.Add(call.Script);
                        Note($"call of {kind} script {script}", call.Script, later);
                        foreach (var next in Called(call.Script, later)) calls.Enqueue(next);
                    }
                }
        }
        foreach (var row in stops) Console.WriteLine($"NULL-ATTACKER|{row.Key}|{row.Value}");
        foreach (var row in asked) Console.WriteLine($"NULL-READ|{row}");
        Console.WriteLine("NULL-ATTACKER|scripts " + string.Join(", ", scripts.Select(p => $"{p.Key}: {p.Value}")));
        Assert.AreEqual(0, stops.Count, string.Join("; ", stops.Keys));
        Assert.AreEqual("12: 203, 23: 10, 30: 33", string.Join(", ", scripts.Select(p => $"{p.Key}: {p.Value}")), "the installed scripts of the points");
        CollectionAssert.IsSubsetOf(CallExCallees.Values.Append(1199).ToArray(), called.ToArray(), "the scripts they call run too: " + string.Join(", ", called));

        // What the run handed on with nobody behind it: its deferred calls, and the scripts a taken line calls at once (a callee's own stop ends only the callee, so the caller's result does not show it).
        IEnumerable<(int Script, int Line, ScrObjectRef? Attachee)> Called(int script, ScrRunResult run)
        {
            foreach (var call in run.Effects.Calls.Where(c => c.Kind == ScrCallKind.Schedule && c.Triggerer is null)) yield return (call.Script, call.Line, call.Attachee);
            if (census.ProgramOf(script) is not { } program) yield break;
            foreach (var step in run.Trace)
            {
                var action = step.Held ? program.Lines[step.Line].OnTrue : program.Lines[step.Line].OnFalse;
                if (action.Type == ScrCatalogue.Action.CallScript && (ScrFocusKind)action.Kind(2) == ScrFocusKind.Triggerer && action.Kind(0) == (byte)ScrValueKind.Number && action.Kind(1) == (byte)ScrValueKind.Number)
                    yield return (action.Value(0), action.Value(1), RandomAnswers.Victim);
                if (action.Type == ScrCatalogue.Action.CallScriptEx && (ScrFocusKind)action.Kind(3) == ScrFocusKind.Triggerer)
                    yield return (CallExCallees[script], action.Value(2), RandomAnswers.Victim);
            }
        }

        void Note(string how, int script, ScrRunResult run)
        {
            // The clauses with a null triggerer among the lines this run took (the outer script's; a called script's own lines are the stop's).
            if (census.ProgramOf(script) is { } program)
                foreach (var step in run.Trace)
                {
                    var line = program.Lines[step.Line];
                    Ask(ScrClauseSide.Condition, line.Condition);
                    Ask(step.Held ? ScrClauseSide.OnTrue : ScrClauseSide.OnFalse, step.Held ? line.OnTrue : line.OnFalse);
                    void Ask(ScrClauseSide side, ScrClause clause)
                    {
                        if (ScrCatalogue.Signature(side, clause.Type) is not { } roles) return;
                        for (var slot = 0; slot < roles.Count; slot++)
                            if (roles[slot] == ScrOperandRole.Object && (ScrFocusKind)clause.Kind(slot) is var focus && focus is ScrFocusKind.Triggerer or ScrFocusKind.ExtraObject or ScrFocusKind.EveryoneInGroup or ScrFocusKind.AnyoneInGroup or ScrFocusKind.EveryFollower or ScrFocusKind.AnyFollower or ScrFocusKind.LocalObject)
                                asked.Add(FormattableString.Invariant($"{how}|script {script}|line {step.Line}|{(side == ScrClauseSide.Condition ? "condition" : "action")} {clause.Type}|operand {slot} {focus}"));
                    }
                }
            if (run.Stop != ScrStop.MissingObject) return;
            var key = FormattableString.Invariant($"{how}|script {script}|line {run.StopLine}");
            stops[key] = stops.GetValueOrDefault(key) + 1;
        }
    }

    internal interface IAnyHost : IScrHost, IScrWorldService;

    /// <summary>A host that answers every question by its return type: a boolean by a coin, a number out of those the scripts name, an object or a list out of the hero and two critters.</summary>
    internal class RandomAnswers : DispatchProxy
    {
        internal static readonly ScrObjectRef Victim = new(1, "victim"), Hero = new(1, "hero"), Other = new(1, "other");
        private static readonly int[] Common = [0, 1, 2, 3, 4, 5, 10, 15, 16, 50, 100, -1];
        private ScriptContextCensus _census = null!;
        private Random _random = null!;
        private int[] _numbers = [];
        private ScrSlot _slot;
        private int _point;

        internal void Begin(ScriptContextCensus census, int script, int point, int draw)
        {
            _census = census; _point = point; _random = new(unchecked(script * 7919 + point * 104729 + draw));
            _numbers = [.. Common, .. census.ProgramOf(script)?.Lines.SelectMany(l => new[] { l.Condition, l.OnTrue, l.OnFalse })
                .SelectMany(c => Enumerable.Range(0, 8).Where(slot => c.Kind(slot) == (byte)ScrValueKind.Number).Select(c.Value)).Distinct() ?? []];
            // The script's own flags and counters as an earlier run may have left them; half of the draws start fresh. A counter one below a number the script compares with reaches it by a step.
            uint Counter() => (uint)(Number() - _random.Next(2)) & 0xFF;
            _slot = Coin() ? new(script, 0, 0) : new(script, (uint)_random.NextInt64(1L << 32), Counter() | Counter() << 8 | Counter() << 16 | Counter() << 24);
        }

        private int Number() => _numbers[_random.Next(_numbers.Length)];
        private bool Coin() => _random.Next(2) == 0;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case nameof(IScrHost.Slot): return (ScrObjectRef)args![0]! == Victim && (int)args[1]! == _point ? _slot : (ScrSlot?)null;
                case nameof(IScrHost.Script): return _census.ProgramOf((int)args![0]!) is { } program ? ScrScriptLookup.Of(program) : ScrScriptLookup.Missing;
                case nameof(IScrHost.Player): return (ScrObjectRef?)Hero;
                case nameof(IScrHost.IsPc): return (ScrObjectRef)args![0]! == Hero;
                case nameof(IScrHost.IsMonsterGenerator) or nameof(IScrHost.IsTrapObject): return false;
                case nameof(IScrHost.SameObject): return args![0]!.Equals(args[1]);
                case nameof(IScrObjectQueries.ObjectType): return (int?)((ScrObjectRef)args![0]! == Hero ? 15 : 16);
                case nameof(IScrWorldQueries.Random): return _random.Next((int)args![0]!, (int)args[1]! + 1);
                case nameof(IScrWorldQueries.Location): return ((long, long)?)(_random.Next(100), _random.Next(100));
            }
            var type = method.ReturnType;
            if (type == typeof(bool)) return method.IsSpecialName ? false : Coin();
            if (type == typeof(bool?)) return Coin();
            if (type == typeof(int) || type == typeof(int?)) return Number();
            if (type == typeof((int, int)?)) return ((int, int)?)(Number(), Number());
            if (type == typeof(ScrObjectRef?)) return _random.Next(3) switch { 0 => null, 1 => (ScrObjectRef?)Hero, _ => Other };
            if (type == typeof(IReadOnlyList<ScrObjectRef>)) return new[] { Victim, Hero, Other }.Where(_ => Coin()).ToArray();
            if (type.IsValueType) return Nullable.GetUnderlyingType(type) is { } inner ? Activator.CreateInstance(inner) : Activator.CreateInstance(type);
            throw new NotSupportedException(method.Name);
        }
    }
}
