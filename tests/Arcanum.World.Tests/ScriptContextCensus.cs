using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.World.Tests;

/// <summary>One run context of the static census (ARC-SCRIPT-3524): a host kind (it fixes the admission set), a script and the line a run starts at.</summary>
internal readonly record struct ScriptContext(string Kind, int Script, int Line) : IComparable<ScriptContext>
{
    public int CompareTo(ScriptContext other) => string.CompareOrdinal(Kind, other.Kind) is var kind && kind != 0 ? kind
        : Script != other.Script ? Script.CompareTo(other.Script) : Line.CompareTo(other.Line);
}

/// <summary>
/// ARC-SCRIPT-3524 (epic #3523): the static census of every way an installed script is entered. A caller adds the roots it reads from the
/// data (object, prototype, tile and sector attachments, dialog return lines, slides); <see cref="Walk"/> then follows what every
/// reached line starts: call script (the caller's own set, as the interpreter admits a callee), call in and call at (the deferred-call set),
/// change script and change this script (the point the slot sits on), and the line after a dialog action (the dialog resume). Each context
/// is admitted from its line under the set of the host that runs it. Targets the data does not name literally (a computed script or line,
/// call-script-ex, whose script is the object's slot) are counted, not followed. Static only: what a run refuses at apply time is not seen.
/// </summary>
internal sealed class ScriptContextCensus(Func<int, ScriptContextCensus.Lookup> read)
{
    /// <summary>A script as the census reads it: its program, or none because the file is absent (<see cref="Absent"/>: the original runs nothing) or unreadable.</summary>
    internal readonly record struct Lookup(ScrProgram? Program, bool Absent);

    public const string DialogKind = "point 9", CallKind = "call", TileKind = "tile", SectorKind = "sector", SlideKind = "slide";
    private const string ItemUseKind = "item use", ThrownPrefix = "thrown ", NpcDropKind = "npc drop";

    private readonly SortedSet<ScriptContext> _contexts = [];
    private readonly Queue<ScriptContext> _work = new();
    private readonly Dictionary<int, Lookup> _read = [];

    // Each script is read once, so the refusals of a walked census need no content any more.
    private Lookup Script(int number)
    {
        if (!_read.TryGetValue(number, out var known)) _read[number] = known = read(number);
        return known;
    }

    /// <summary>The program of an installed script, or null when it is absent or unreadable.</summary>
    public ScrProgram? ProgramOf(int number) => Script(number).Program;

    /// <summary>Points that no host runs here (counted by <c>point</c>), absent scripts and trap scripts (the dispatcher ends the event before any admission).</summary>
    public SortedDictionary<int, int> UnhostedPoints { get; } = [];
    public SortedSet<int> Absent { get; } = [];
    public SortedSet<int> Traps { get; } = [];
    /// <summary>Clauses whose target is not followed: a computed script or line of a call or change, and every call-script-ex.</summary>
    public HashSet<(int Script, int Line, bool Branch)> Unfollowed { get; } = [];
    public HashSet<(int Script, int Line, bool Branch)> CallEx { get; } = [];

    private static readonly HashSet<string> ItemPointKinds = new(new[]
    {
        SessionScriptPoint.Get, SessionScriptPoint.Drop, SessionScriptPoint.Throw, SessionScriptPoint.InsertItem, SessionScriptPoint.WieldOn, SessionScriptPoint.WieldOff,
        SessionScriptPoint.RemoveItem, SessionScriptPoint.Transfer,
    }.Select(point => "point " + point), StringComparer.Ordinal);

    /// <summary>Whether a context of <paramref name="kind"/> is run by the session's item-event host.</summary>
    public static bool IsItemKind(string kind) => ItemPointKinds.Contains(kind);

    /// <summary>The set of the host that runs a context of <paramref name="kind"/>.</summary>
    public static ScrAdmissionSet Set(string kind)
    {
        if (kind == TileKind || kind == SectorKind || kind == ItemUseKind || kind == NpcDropKind) return AreaUseScriptHost.Admission;
        if (kind == SlideKind) return AreaSlideScripts.Admission;
        if (kind == CallKind) return AreaScriptHost.CallSet(AreaScriptHost.SkillTalkAdmission);
        if (kind.StartsWith(ThrownPrefix, StringComparison.Ordinal)) return AreaThrownItemScripts.Admission;
        var point = int.Parse(kind.AsSpan("point ".Length), System.Globalization.CultureInfo.InvariantCulture);
        return PointSet(point) ?? throw new InvalidOperationException("No host runs " + kind);
    }

    // The host that runs a point of an object's slot (tools/terrain-viewer and src/Arcanum.World dispatch sites); null when none does.
    private static ScrAdmissionSet? PointSet(int point) => point switch
    {
        ScrPoint.Dialog => AreaScriptHost.SkillTalkAdmission,
        ScrPoint.Examine or ScrPoint.Use or ScrPoint.Unlock or AreaUseScriptHost.CatchingThiefPoint or ScrPoint.FirstHeartbeat or ScrPoint.Heartbeat or ScrPoint.LeaderSleeping or ScrPoint.NewSector or ScrPoint.WillKos or ScrPoint.TakingDamage or ScrPoint.Hit or ScrPoint.Miss or ScrPoint.CritterHits
            or ScrPoint.CriticalHit or ScrPoint.CriticalMiss or ScrPoint.Dying or ScrPoint.EnterCombat or ScrPoint.ExitCombat or ScrPoint.StartCombat or ScrPoint.EndCombat or ScrPoint.Raise
            or ScrPoint.LeaderKilling or ScrPoint.CaughtThief or ScrPoint.Destroy or ScrPoint.Bust => AreaUseScriptHost.Admission,
        // The item events of the session (an item's own moves, its drop among them).
        SessionScriptPoint.Get or SessionScriptPoint.Drop or SessionScriptPoint.Throw or SessionScriptPoint.InsertItem or SessionScriptPoint.WieldOn or SessionScriptPoint.WieldOff
            or SessionScriptPoint.RemoveItem or SessionScriptPoint.Transfer => SessionItemScripts.Admission,
        _ => null,
    };

    /// <summary>An attachment of <paramref name="script"/> at <paramref name="point"/> of an object of <paramref name="objectType"/> (null when unknown) and prototype
    /// <paramref name="prototype"/>: line 0 under the host or hosts that run it.</summary>
    #pragma warning disable IDE0060 // kept (ARC-DEV-3397): the census API takes the prototype its callers read from the data; the line-0 rows do not key on it yet
    public void Attachment(int point, int? objectType, int? prototype, int script)
    #pragma warning restore IDE0060
    {
        if (script <= 0 || point == ScrPoint.DialogOverride) return;
        var item = objectType is >= 5 and <= 14;
        // ARC-SCRIPT-3697 (ledger TZ17): any item's hit or miss script runs under the thrown-item host when the hero throws the item, besides the combat point the weapon's own hit or miss runs.
        if (point is ScrPoint.Hit or ScrPoint.Miss && item) Add(new(ThrownPrefix + point, script, 0));
        if (point == ScrPoint.Use && item) { Add(new(ItemUseKind, script, 0)); return; }
        if (PointSet(point) is null) { UnhostedPoints[point] = UnhostedPoints.GetValueOrDefault(point) + 1; return; }
        Add(new("point " + point, script, 0));
        // An NPC's own drop of an item runs the point under the use host as well (RunItemDrop).
        if (point == ScrPoint.Drop) Add(new(NpcDropKind, script, 0));
    }

    public void Add(ScriptContext context)
    {
        var lookup = Script(context.Script);
        if (lookup.Absent) { Absent.Add(context.Script); return; }
        if (lookup.Program is { } program)
        {
            if (ScrDispatcher.IsTrapScript(context.Script, program)) { Traps.Add(context.Script); return; }
            // A line outside the script runs nothing.
            if (context.Line < 0 || context.Line >= program.Count) return;
        }
        if (_contexts.Add(context)) _work.Enqueue(context);
    }

    /// <summary>Follows every reached line of every context added so far and of those they start.</summary>
    public IReadOnlyCollection<ScriptContext> Walk()
    {
        while (_work.TryDequeue(out var context))
        {
            if (Script(context.Script).Program is not { } program) continue;
            foreach (var number in ScrAdmission.ReachableLines(program, context.Line))
            {
                var line = program.Lines[number];
                Follow(context, number, true, line.OnTrue);
                if (line.Condition.Type != ScrCatalogue.Condition.True) Follow(context, number, false, line.OnFalse);
            }
        }
        return _contexts;
    }

    private void Follow(ScriptContext source, int number, bool branch, ScrClause action)
    {
        bool Literal(int slot) => action.Kind(slot) == (byte)ScrValueKind.Number;
        void Skip() => Unfollowed.Add((source.Script, number, branch));
        switch (action.Type)
        {
            case ScrCatalogue.Action.CallScript:
            case ScrCatalogue.Action.CallScriptIn:
            case ScrCatalogue.Action.CallScriptAt:
                if (!Literal(0) || !Literal(1)) { Skip(); return; }
                Add(new(action.Type == ScrCatalogue.Action.CallScript ? source.Kind : CallKind, action.Value(0), action.Value(1)));
                return;
            case ScrCatalogue.Action.ChangeThisScript:
                if (!Literal(0)) { Skip(); return; }
                // A deferred call keeps no attachment, so its own change is stored nowhere.
                if (action.Value(0) > 0 && source.Kind != CallKind) Add(source with { Script = action.Value(0), Line = 0 });
                return;
            case ScrCatalogue.Action.ChangeScript:
                if (!Literal(1) || !Literal(2)) { Skip(); return; }
                // The changed object's type is not known statically: the use point is read as a non-item's.
                Attachment(action.Value(1), null, null, action.Value(2));
                return;
            case ScrCatalogue.Action.CallScriptEx:
                CallEx.Add((source.Script, number, branch));
                return;
            case ScrCatalogue.Action.Dialog:
                // The conversation starts only where the host admits the dialog action; elsewhere the dialog line fails and no resume starts. An item event's set admits it (ARC-SCRIPT-3893) but its move is refused, so none starts.
                if (!IsItemKind(source.Kind) && Set(source.Kind).Actions.Contains(ScrCatalogue.Action.Dialog)) Add(new(DialogKind, source.Script, number + 1));
                return;
        }
    }

    /// <summary>Whether a line a run of <paramref name="context"/> can reach holds one of <paramref name="actions"/>.</summary>
    public bool Reaches(ScriptContext context, params int[] actions) => Script(context.Script).Program is { } program
        && ScrAdmission.ReachableLines(program, context.Line).Any(number => program.Lines[number] is var line
            && (actions.Contains(line.OnTrue.Type) || line.Condition.Type != ScrCatalogue.Condition.True && actions.Contains(line.OnFalse.Type)));

    /// <summary>Whether a line a run of <paramref name="context"/> can reach tests one of <paramref name="conditions"/>.</summary>
    public bool Tests(ScriptContext context, params int[] conditions) => Script(context.Script).Program is { } program
        && ScrAdmission.ReachableLines(program, context.Line).Any(number => conditions.Contains(program.Lines[number].Condition.Type));

    /// <summary>Whether an object operand of a line a run of <paramref name="context"/> can reach names one of <paramref name="kinds"/>.</summary>
    public bool Focuses(ScriptContext context, params ScrFocusKind[] kinds) => Script(context.Script).Program is { } program
        && ScrAdmission.ReachableLines(program, context.Line).Any(number => program.Lines[number] is var line
            && (Names(ScrClauseSide.Condition, line.Condition, kinds) || Names(ScrClauseSide.OnTrue, line.OnTrue, kinds)
                || line.Condition.Type != ScrCatalogue.Condition.True && Names(ScrClauseSide.OnFalse, line.OnFalse, kinds)));

    private static bool Names(ScrClauseSide side, ScrClause clause, ScrFocusKind[] kinds) => ScrCatalogue.Signature(side, clause.Type) is { } roles
        && Enumerable.Range(0, roles.Count).Any(slot => roles[slot] == ScrOperandRole.Object && kinds.Contains((ScrFocusKind)clause.Kind(slot)));

    /// <summary>ARC-SCRIPT-4058: the actions that ask the host a question it may leave unanswered (the line then fails alone).</summary>
    private static readonly int[] AskingActions =
    [
        ScrCatalogue.Action.CallScriptAt, ScrCatalogue.Action.GetDaySinceStartup, ScrCatalogue.Action.GetCurrentHour, ScrCatalogue.Action.GetCurrentMinute, ScrCatalogue.Action.GetHoursSinceStartup,
        ScrCatalogue.Action.GetArea, ScrCatalogue.Action.GetSkill, ScrCatalogue.Action.GetStat, ScrCatalogue.Action.AdjustGold, ScrCatalogue.Action.AdjustStat, ScrCatalogue.Action.GetReaction,
        ScrCatalogue.Action.GetHitPoints, ScrCatalogue.Action.GetFatiguePoints, ScrCatalogue.Action.GetSocialClass, ScrCatalogue.Action.GetOrigin, ScrCatalogue.Action.GetFaction,
        ScrCatalogue.Action.GetArmor, ScrCatalogue.Action.GetWeaponType, ScrCatalogue.Action.GetArmorCoverage, ScrCatalogue.Action.GetScrollDistance,
    ];

    /// <summary>
    /// ARC-SCRIPT-4058: the host questions a line a run of <paramref name="context"/> can reach asks and a host may leave unanswered: "condition 1" (daytime), "action N", and
    /// "after transform" for a run that reaches a transform and also a call script ex or a vicinity focus (the questions about the made object).
    /// </summary>
    public IReadOnlyList<string> Questions(ScriptContext context)
    {
        var questions = new List<string>();
        if (Tests(context, ScrCatalogue.Condition.Daytime)) questions.Add("condition " + ScrCatalogue.Condition.Daytime);
        questions.AddRange(AskingActions.Where(action => Reaches(context, action)).Select(action => "action " + action));
        if (Reaches(context, ScrCatalogue.Action.TransformObject) && (Reaches(context, ScrCatalogue.Action.CallScriptEx) || Focuses(context, VicinityKinds))) questions.Add("after transform");
        return questions;
    }

    private static readonly ScrFocusKind[] VicinityKinds = Enum.GetValues<ScrFocusKind>().Where(kind => kind.ToString().EndsWith("InVicinity", StringComparison.Ordinal)).ToArray();

    /// <summary>The first line a context reaches that its host's set does not run (it fails alone at run time, ARC-SCRIPT-3527; no context is refused whole), or null when the
    /// set runs every reached line.</summary>
    public string? FailingLine(ScriptContext context)
    {
        if (Script(context.Script).Program is not { } program) return "unreadable";
        if (ScrAdmission.AdmitFrom(program, Set(context.Kind), context.Line).Refusal is not { } refusal) return null;
        return refusal.Code switch
        {
            ScrRefusalCode.ActionNotAdmitted => $"action {refusal.Type}",
            ScrRefusalCode.ConditionNotAdmitted => $"condition {refusal.Type}",
            ScrRefusalCode.FocusKindNotAdmitted => $"focus {refusal.Kind}",
            ScrRefusalCode.ValueKindNotAdmitted => $"value {refusal.Kind}",
            _ => refusal.Code.ToString(),
        };
    }
}
