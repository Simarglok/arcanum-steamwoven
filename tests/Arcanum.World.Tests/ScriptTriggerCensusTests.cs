using System.Text.Json;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-SCRIPT-047 opt-in census (DAT_ROOT = the game folder) for the script trigger audit (docs/research/script-trigger-audit.md): every
/// object script attachment of the 79 maps map mode opens, by attachment point, and how many of them the host that runs that point here
/// admits from line 0 (the use host for use and catching thief, the dialog host with a hero and its query host (ARC-SCRIPT-050) for dialog, the heartbeat set for the first
/// heartbeat and the heartbeat, the session's item set for the item points; any other point has no host). A run can still stop on an effect
/// its host cannot apply; admission is the static half. <c>ARC_SCRIPT_TRIGGER_CENSUS</c>, when set, names a JSON file the numbers are
/// written to (numbers only).
/// </summary>
[TestClass]
public sealed class ScriptTriggerCensusTests
{
    // The set the heartbeat host ran before ARC-SCRIPT-047 (ARC-WORLD-114), for the comparison column.
    private static readonly ScrAdmissionSet World114Heartbeat = new("S2-area-heartbeat-state-kill", ScrAdmissionSet.S2.Conditions,
        ScrAdmissionSet.S2.Actions.Concat([ScrCatalogue.Action.ToggleState, ScrCatalogue.Action.Kill]), ScrAdmissionSet.S2.ValueKinds, ScrAdmissionSet.S3.FocusKinds);

    private static ScrAdmissionSet? HostSet(int point) => point switch
    {
        ScrPoint.Use or AreaUseScriptHost.CatchingThiefPoint => AreaUseScriptHost.Admission,
        ScrPoint.Dialog => AreaScriptHost.SkillTalkAdmission,
        ScrPoint.FirstHeartbeat or ScrPoint.Heartbeat => AreaUseScriptHost.Admission,
        // ARC-SCRIPT-2859 (TQ25): the leader-killing point (20) runs under the dying set (RunLeaderKilling).
        ScrPoint.LeaderKilling => AreaUseScriptHost.Admission,
        // ARC-AI-2821 (TQ14): the will-KOS point (22) runs under the will-KOS set.
        ScrPoint.WillKos => AreaUseScriptHost.Admission,
        // ARC-SCRIPT-1483: the hit step's points (hit, critter hits, critical hit) run under the placed set.
        ScrPoint.Hit or ScrPoint.CritterHits or ScrPoint.CriticalHit => AreaUseScriptHost.Admission,
        SessionScriptPoint.Get or SessionScriptPoint.Drop or SessionScriptPoint.InsertItem or SessionScriptPoint.WieldOn or SessionScriptPoint.WieldOff
            or SessionScriptPoint.RemoveItem or SessionScriptPoint.Transfer => SessionItemScripts.Admission,
        _ => null,
    };

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Every_object_attachment_is_counted_by_point_with_what_its_host_admits()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var first = InteriorLoads.Load(root, "crematorium-lev 1")!;
        // Per point: attachment rows, distinct scripts, rows whose script is missing, rows admitted by the host's set, by the old heartbeat set.
        var rows = new int[ScrPoint.Count]; var missing = new int[ScrPoint.Count]; var admitted = new int[ScrPoint.Count]; var old = new int[ScrPoint.Count];
        var scripts = Enumerable.Range(0, ScrPoint.Count).Select(_ => new HashSet<int>()).ToArray();
        var refusals = new Dictionary<(int Point, string Refusal), int>();
        var maps = 0; var opening = new List<string>(); var openingAdmitted = new List<string>();
        foreach (var destination in first.Destinations!.Values)
        {
            if (InteriorLoads.Load(root, destination.Name) is not { } load) continue;
            maps++;
            foreach (var row in load.Snapshot.Objects.GroupBy(AreaUseScriptHost.EntityId).Select(g => g.First()))
            for (var point = 0; point < ScrPoint.Count; point++)
            {
                if (point == ScrPoint.DialogOverride || AreaUseScriptHost.LoadedSlot(row, point) is not { Script: > 0 } slot) continue;
                rows[point]++; scripts[point].Add(slot.Script);
                if (content.Script(slot.Script) is not { Status: ScriptContentStatus.Read, Program: { } program }) { missing[point]++; continue; }
                if (HostSet(point) is { } set)
                {
                    var admission = ScrAdmission.AdmitFrom(program, set, 0);
                    if (admission.IsAdmitted) admitted[point]++;
                    else if (admission.Refusal is { } refusal)
                    {
                        // The first refusal of the reachable lines: an action or condition type, or a focus or value kind.
                        var key = refusal.Code switch
                        {
                            ScrRefusalCode.ActionNotAdmitted => $"action {refusal.Type}",
                            ScrRefusalCode.ConditionNotAdmitted => $"condition {refusal.Type}",
                            ScrRefusalCode.FocusKindNotAdmitted => $"focus {refusal.Kind}",
                            ScrRefusalCode.ValueKindNotAdmitted => $"value {refusal.Kind}",
                            _ => refusal.Code.ToString(),
                        };
                        refusals[(point, key)] = refusals.GetValueOrDefault((point, key)) + 1;
                    }
                }
                if (point is ScrPoint.FirstHeartbeat or ScrPoint.Heartbeat && ScrAdmission.AdmitFrom(program, World114Heartbeat, 0).IsAdmitted) old[point]++;
                // The heartbeats that call an NPC's own dialog point (1100's opening talk).
                if (point == ScrPoint.Heartbeat && program.Lines.Any(l => l.OnTrue.Type == ScrCatalogue.Action.CallScriptEx && l.OnTrue.Value(1) == ScrPoint.Dialog))
                {
                    opening.Add($"{destination.Name}:{slot.Script}");
                    if (ScrAdmission.AdmitFrom(program, AreaUseScriptHost.Admission, 0).IsAdmitted) openingAdmitted.Add(slot.Script.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
        }
        if (Environment.GetEnvironmentVariable("ARC_SCRIPT_TRIGGER_CENSUS") is { Length: > 0 } output)
            File.WriteAllText(output, JsonSerializer.Serialize(new
            {
                maps,
                points = Enumerable.Range(0, ScrPoint.Count).Where(p => rows[p] > 0).Select(p => new
                {
                    point = p, rows = rows[p], scripts = scripts[p].Count, missing = missing[p], host = HostSet(p)?.Id, admitted = HostSet(p) is null ? (int?)null : admitted[p],
                    world114 = p is ScrPoint.FirstHeartbeat or ScrPoint.Heartbeat ? old[p] : (int?)null,
                    top_refusals = refusals.Where(r => r.Key.Point == p).OrderByDescending(r => r.Value).ThenBy(r => r.Key.Refusal, StringComparer.Ordinal).Take(10)
                        .Select(r => new { refusal = r.Key.Refusal, rows = r.Value }),
                }),
                opening_heartbeats = opening.GroupBy(o => o).Select(g => new { at = g.Key, rows = g.Count() }),
            }, new JsonSerializerOptions { WriteIndented = true }));
        Assert.AreEqual(79, maps);
        // Nine heartbeats call an NPC's own dialog point; Virgil's at the Crash Site is one the heartbeat set admits now. The data and the
        // ARC-WORLD-114 set are fixed; the host's set may widen (audit slices), so its counts are pinned from below: 33 of 141 after ARC-SCRIPT-047,
        // 81 of 141 and 23 of 23 after ARC-SCRIPT-049 (slice 1).
        Assert.AreEqual(9, opening.Count, string.Join(", ", opening));
        CollectionAssert.Contains(opening, "arcanum1-024-fixed:1100");
        // ARC-SCRIPT-049: five of them run (1717, 2602, 1490 and 1015 stop on commands of later slices).
        CollectionAssert.IsSubsetOf(new[] { "1100", "2700", "1130", "3081", "2106" }, openingAdmitted, string.Join(", ", openingAdmitted));
        Assert.AreEqual((141, 32, 23, 21), (rows[ScrPoint.Heartbeat], old[ScrPoint.Heartbeat], rows[ScrPoint.FirstHeartbeat], old[ScrPoint.FirstHeartbeat]));
        Assert.IsTrue(admitted[ScrPoint.Heartbeat] >= 98 && admitted[ScrPoint.FirstHeartbeat] >= 23, $"{admitted[ScrPoint.Heartbeat]}, {admitted[ScrPoint.FirstHeartbeat]}");
        // ARC-SCRIPT-050: the talk set admits 115 of the 180 dialog rows (52 before float line, get area, random, the guard conditions and obj is dead).
        Assert.AreEqual(180, rows[ScrPoint.Dialog]);
        Assert.IsTrue(admitted[ScrPoint.Dialog] >= 115, admitted[ScrPoint.Dialog].ToString());
        // ARC-SCRIPT-1562: the combat-point set admitted 24 of the 26 hit rows (2 before: the rest stopped at 91, 80 and condition 37), all 18 critter-hits rows and 3 of the 4 critical-hit rows. ARC-SCRIPT-1661: with obj is in combat (31) and adjust stat (137) it admits all 26, 18 and 4.
        // ARC-SCRIPT-2335 (ledger IV7): the item set (S14-item) admits 6 of the 28 insert-item rows on the shown maps' windows (3 before: the loop for, the container vicinity kinds, the name test and change art number free the three temple
        // display-case scripts 2992 to 2994); the other 22 stop on toggle state (56) in 16 rows, get story state (42), is dead (22), condition 46, quest state (6), the scenery and critter vicinity kinds (15, 8), one each.
        // ARC-SCRIPT-2346 (ledger IV9-IV11): toggle state (56) of the attachee item frees the 16 rows that stopped on it: the item set admits 22 of the 28; the other 6 stop on get story state (42), is dead (22), condition 46, quest state (6),
        // the scenery and critter vicinity kinds (15, 8), one each.
        Assert.AreEqual(28, rows[SessionScriptPoint.InsertItem]);
        // ARC-SCRIPT-2347 (ledger IV16): with the quest state condition, assign object, get object type, obj is dead and monster generator disabled the item set admits 23 of the 28 (22 before: the row that stopped on condition 22 or 46 joins); the 5 left stop on toggle
        // monster generator (110), set PC quest state (16), get story state (42) and the scenery and critter vicinity kinds (15, 8), one each.
        // ARC-SCRIPT-2374 (ledger IV21): set PC quest state (16) and give quest experience (63) free the row that stopped on action 16: 24 of the 28; the 4 left stop on toggle monster generator (110), get story state (42) and the scenery and critter vicinity kinds (15, 8), one row each.
        // ARC-SCRIPT-2376 (ledger IV25): with the scenery and critter vicinity kinds (15, 8) the item set admits 26 of the 28 (24 before: the two rows that stopped on those kinds join); the 2 left stop on toggle monster generator (110) and get story state (42), one row each.
        // The set only admits: the toggle state of script 1239 on the looped scenery is handed to the world host and applied at its line (ARC-SCRIPT-3597, 4396, 4671; see the closing comment of #2420).
        // ARC-SCRIPT-2375 (ledger IV31): and get and set story state (42, 43) free the row that stopped on get story state (1094): 27 of the 28; the one left stops on toggle monster generator (110). The set rumor and rename scripts (1103, 1566, 1573)
        // have no placed row on these maps (they are prototype scripts); the next test reads them whole.
        // ARC-SCRIPT-2378 (ledger IV34): toggle monster generator (110) is admitted too, but the count stayed 27: the one row left (script 2103: everyone in the vicinity, condition 46, 110, call script in) stops on distance between (71) now.
        // ARC-SCRIPT-2426 (ledger IV36-IV39): distance between (71) of the looped critter and the hero is admitted too, and the count stays 27: the same row (script 2103) now stops on change script (99, line 10: the looped critter's dialog
        // point), the only command of the script outside the set (ARC-SCRIPT-2432 admits it: 28 of 28 expected).
        // ARC-SCRIPT-2432 (ledger IV40-IV43): change script (99) is admitted too: the last row (script 2103) is admitted whole, 28 of the 28.
        Assert.AreEqual(28, admitted[SessionScriptPoint.InsertItem]);
        // ARC-AI-2821 (ledger TQ14): the will-KOS point (22) holds 60 attachments of 7 scripts on these maps; the will-KOS set (the heartbeat set plus is wielding item, get stat and call script) admits all 60 (47 of them with the heartbeat set alone).
        Assert.AreEqual((60, 7, 0, 60), (rows[ScrPoint.WillKos], scripts[ScrPoint.WillKos].Count, missing[ScrPoint.WillKos], admitted[ScrPoint.WillKos]));
        Assert.IsTrue(admitted[ScrPoint.Hit] >= 26 && admitted[ScrPoint.CritterHits] == 18 && admitted[ScrPoint.CriticalHit] >= 4, $"{admitted[ScrPoint.Hit]}, {admitted[ScrPoint.CritterHits]}, {admitted[ScrPoint.CriticalHit]}");
    }

    /// <summary>
    /// ARC-SCRIPT-4156 (ledger SU21; AC1): the installed dialog-point scripts of the placed objects by how a talk from line 0 can end: a skip default without a dialog action, run default (a return, or the run goes past the last line from the last line; a goto past the end is not counted), a dialog action.
    /// Static reachability (<see cref="ScrAdmission.ReachableLines"/>), so an upper bound. Numbers only. Opt-in: <c>DAT_ROOT</c>.
    /// </summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Every_dialog_point_script_is_counted_by_how_a_talk_can_end()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var first = InteriorLoads.Load(root, "crematorium-lev 1")!;
        var attached = new Dictionary<int, int>();
        foreach (var destination in first.Destinations!.Values)
        {
            if (InteriorLoads.Load(root, destination.Name) is not { } load) continue;
            foreach (var row in load.Snapshot.Objects.GroupBy(AreaUseScriptHost.EntityId).Select(g => g.First()))
                if (AreaUseScriptHost.LoadedSlot(row, ScrPoint.Dialog) is { Script: > 0 } slot) attached[slot.Script] = attached.GetValueOrDefault(slot.Script) + 1;
        }
        var skip = new List<int>(); var run = new List<int>(); var dialog = new List<int>();
        foreach (var script in attached.Keys.Order())
        {
            if (content.Script(script) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            var reached = ScrAdmission.ReachableLines(program, 0);
            var actions = reached.SelectMany(at => program.Lines[at].Condition.Type == ScrCatalogue.Condition.True ? new[] { program.Lines[at].OnTrue } : [program.Lines[at].OnTrue, program.Lines[at].OnFalse]).ToArray();
            if (actions.Any(a => a.Type == ScrCatalogue.Action.ReturnSkipDefault)) skip.Add(script);
            // A run past the last line is run default too: a last line that is reached and does not return, go elsewhere or open a dialog.
            var falls = reached.Contains(program.Count - 1) && (program.Lines[program.Count - 1].Condition.Type == ScrCatalogue.Condition.True
                    ? new[] { program.Lines[program.Count - 1].OnTrue } : [program.Lines[program.Count - 1].OnTrue, program.Lines[program.Count - 1].OnFalse])
                .Any(a => a.Type is not (ScrCatalogue.Action.ReturnSkipDefault or ScrCatalogue.Action.ReturnRunDefault or ScrCatalogue.Action.Dialog or ScrCatalogue.Action.Goto));
            if (falls || actions.Any(a => a.Type == ScrCatalogue.Action.ReturnRunDefault)) run.Add(script);
            if (actions.Any(a => a.Type == ScrCatalogue.Action.Dialog)) dialog.Add(script);
        }
        int Rows(List<int> scripts) => scripts.Sum(s => attached[s]);
        var counted = $"all {attached.Count}/{attached.Values.Sum()}, skip {skip.Count}/{Rows(skip)}, run {run.Count}/{Rows(run)}, dialog {dialog.Count}/{Rows(dialog)}";
        Assert.AreEqual("all 122/180, skip 65/107, run 2/2, dialog 114/140", counted);
    }

    /// <summary>The number of run contexts in <c>ScriptTriggerRefusalBaseline.txt</c>: those that reach a line their host's set does not run (ARC-SCRIPT-3527: the line fails alone; no
    /// context is refused whole). The slices of epic #3523 only lower it; raising it needs a named reason in the PR.</summary>
    private const int MaxFailingLineContexts = 26;

    /// <summary>
    /// ARC-DEV-2816 and ARC-SCRIPT-3524 (epic #3523, docs/research/script-trigger-conditions.md): the guard on what the installed scripts reach that no set runs. Over all installed data (every prototype, every map's own sectors and mobiles,
    /// the terrain templates, every dialog file and the three slide scripts) every way a script is entered is a run context (<see cref="ScriptContextCensus"/>): line 0 of each attachment, each dialog return line, the line after each
    /// dialog action, and the targets of call script, call in, call at and change script. Each context is read from its line against the set of the host that runs it; those that reach a line outside it are pinned in
    /// <c>ScriptTriggerRefusalBaseline.txt</c> (kind, script, line, first such command) and counted. Such a context that the baseline lacks fails the test, and so does a baseline row whose set runs it whole now, so the count only falls.
    /// A computed goto is no gap: its target is evaluated at run time and every line is reached (ARC-SCRIPT-3527).
    /// Opt-in: <c>DAT_ROOT</c>; <c>ARC_SCRIPT_REFUSAL_BASELINE_WRITE</c>, when set, names the file the current rows are written to (to refresh the baseline); <c>ARC_SCRIPT_CONTEXT_CENSUS</c>, when set, names a JSON file the numbers are written to (numbers only).
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void Installed_script_contexts_with_a_line_outside_the_set_match_the_pinned_baseline()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var data = InstalledScriptRoots.Read(root);
        var census = data.Census;
        var contexts = census.Walk();
        var failing = contexts.Select(c => (Context: c, Command: census.FailingLine(c))).Where(r => r.Command is not null).ToArray();
        // ARC-SCRIPT-3526 (ledger TZ37): the talk set admits print line and queue slide, which the dialog host cannot apply; no installed dialog or deferred-call run reaches either.
        var unapplied = contexts.Where(c => c.Kind is ScriptContextCensus.DialogKind or ScriptContextCensus.CallKind && census.Reaches(c, ScrCatalogue.Action.PrintLine, ScrCatalogue.Action.QueueSlide)).ToArray();
        Assert.AreEqual(0, unapplied.Length, "a dialog or deferred-call run reaches print line or queue slide: " + string.Join("; ", unapplied.Take(10)));
        // ARC-SCRIPT-3893 (ledger TZ67, TZ69): the item-event set is the whole interpreter set; no installed item-event run reaches an effect a move cannot apply or a question the item host does not answer.
        var items = contexts.Where(c => ScriptContextCensus.IsItemKind(c.Kind)).ToArray();
        var unanswered = items.Where(c => census.Reaches(c, ScrCatalogue.Action.FloatLine, ScrCatalogue.Action.TransformObject, ScrCatalogue.Action.UnfogTownMap, ScrCatalogue.Action.QueueNewspaper,
                ScrCatalogue.Action.FloatNewspaperHeadline, ScrCatalogue.Action.QueueSlide, ScrCatalogue.Action.StopScriptEyeCandy, ScrCatalogue.Action.Dialog, ScrCatalogue.Action.GetWeaponType, ScrCatalogue.Action.AdjustGold)
            || census.Tests(c, ScrCatalogue.Condition.HasItemNamed, ScrCatalogue.Condition.IsWieldingItem, ScrCatalogue.Condition.HasGold) || census.Focuses(c, ScrFocusKind.EveryPortalInVicinity, ScrFocusKind.AnyPortalInVicinity)).ToArray();
        Assert.AreEqual(0, unanswered.Length, "an item-event run reaches what its host does not do: " + string.Join("; ", unanswered.Take(10)));
        var rows = failing.Select(r => FormattableString.Invariant($"{r.Context.Kind}\t{r.Context.Script}\t{r.Context.Line}\t{r.Command}")).ToArray();
        if (Environment.GetEnvironmentVariable("ARC_SCRIPT_REFUSAL_BASELINE_WRITE") is { Length: > 0 } output) File.WriteAllLines(output, rows);
        if (Environment.GetEnvironmentVariable("ARC_SCRIPT_CONTEXT_CENSUS") is { Length: > 0 } json)
            File.WriteAllText(json, JsonSerializer.Serialize(new
            {
                contexts = contexts.Count, failing_line_contexts = failing.Length, failing_line_scripts = failing.Select(r => r.Context.Script).Distinct().Count(),
                distinct_script_line = contexts.Select(c => (c.Script, c.Line)).Distinct().Count(),
                failing_line_script_line = failing.Select(r => (r.Context.Script, r.Context.Line)).Distinct().Count(),
                data.Attachments, data.PrototypeAttachments, data.DialogReturnLines, data.UnreadRecords,
                absent = census.Absent, traps = census.Traps, unfollowed_clauses = census.Unfollowed.Count, call_ex_clauses = census.CallEx.Count, unhosted_points = census.UnhostedPoints,
                by_kind = contexts.GroupBy(c => c.Kind).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => new { kind = g.Key, contexts = g.Count(), failing = failing.Count(r => r.Context.Kind == g.Key) }),
                top_commands = failing.GroupBy(r => r.Command).OrderByDescending(g => g.Select(r => r.Context.Script).Distinct().Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
                    .Select(g => new { command = g.Key, contexts = g.Count(), scripts = g.Select(r => r.Context.Script).Distinct().Count() }),
            }, new JsonSerializerOptions { WriteIndented = true }));
        var baseline = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "ScriptTriggerRefusalBaseline.txt")).Where(l => l.Length > 0 && l[0] != '#')
            .Select(l => l.Split('\t')).Select(c => new ScriptContext(c[0], int.Parse(c[1], System.Globalization.CultureInfo.InvariantCulture), int.Parse(c[2], System.Globalization.CultureInfo.InvariantCulture))).ToHashSet();
        var added = failing.Where(r => !baseline.Contains(r.Context)).Select(r => $"script {r.Context.Script} line {r.Context.Line} at {r.Context.Kind} reaches a line its set does not run ({r.Command})").ToArray();
        var gone = baseline.Except(failing.Select(r => r.Context)).Select(c => $"script {c.Script} line {c.Line} at {c.Kind} runs whole now").ToArray();
        Assert.AreEqual(0, added.Length, "new failing lines (fix the host or, when the gap is filed, add the row to the baseline): " + string.Join("; ", added.Take(40)));
        Assert.AreEqual(0, gone.Length, "the baseline is stale (remove the rows and lower MaxFailingLineContexts): " + string.Join("; ", gone.Take(40)));
        Assert.AreEqual(MaxFailingLineContexts, failing.Length, "lower MaxFailingLineContexts to the new count");
    }

    /// <summary>
    /// ARC-SCRIPT-4058 (ledger UQ3; AC1): the installed run contexts that can reach a question a host may leave unanswered (<see cref="ScriptContextCensus.Questions"/>), counted per question as contexts/scripts. Static: whether a host's answer
    /// is missing depends on the objects of the run. Opt-in: <c>DAT_ROOT</c>; <c>ARC_SCRIPT_QUESTION_CENSUS</c>, when set, names the file the rows (question, kind, script, line; numbers only) are written to.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_run_contexts_that_ask_a_question_a_host_may_leave_unanswered_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var census = InstalledScriptRoots.Read(root).Census;
        var rows = census.Walk().SelectMany(context => census.Questions(context).Select(question => (Question: question, Context: context))).ToArray();
        if (Environment.GetEnvironmentVariable("ARC_SCRIPT_QUESTION_CENSUS") is { Length: > 0 } output)
            File.WriteAllLines(output, rows.OrderBy(r => r.Question, StringComparer.Ordinal).ThenBy(r => r.Context).Select(r => FormattableString.Invariant($"{r.Question}\t{r.Context.Kind}\t{r.Context.Script}\t{r.Context.Line}")));
        var counted = string.Join(", ", rows.GroupBy(r => r.Question).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}: {g.Count()}/{g.Select(r => r.Context.Script).Distinct().Count()}"));
        var total = $"{rows.Select(r => r.Context).Distinct().Count()}/{rows.Select(r => r.Context.Script).Distinct().Count()}";
        Assert.AreEqual("234/175 | action 105: 20/9, action 107: 4/4, action 108: 26/16, action 111: 1/1, action 137: 3/2, action 29: 55/39, action 32: 9/6, action 33: 84/69, action 35: 1/1, action 38: 1/1, action 39: 2/2, action 47: 20/14, action 55: 1/1, action 70: 2/2, action 84: 18/18, action 89: 2/2, action 90: 6/6, action 96: 2/1, action 97: 22/11, after transform: 4/1, condition 1: 22/19",
            total + " | " + counted);
    }

    /// <summary>
    /// ARC-SCRIPT-3528 (ledger MSC7; AC): the nine installed contexts that use a combat reading (70, 90, 111) run no line outside their host's set: the heartbeats 1338, 2938, 2954, 2998, 3066 and 3072 (scroll distance),
    /// the critter hits 3080 and the talk 1279 from line 7 (weapon type) and the altar transfer 2146 (armour coverage). Opt-in: <c>DAT_ROOT</c>.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_scripts_that_read_the_scroll_distance_weapon_type_or_armour_coverage_run_every_line_their_set_reaches()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var census = InstalledScriptRoots.Read(root).Census;
        var contexts = census.Walk();
        (string Kind, int Script, int Line, int Action)[] users =
        [
            .. new[] { 1338, 2938, 2954, 2998, 3066, 3072 }.Select(script => ("point " + ScrPoint.Heartbeat, script, 0, ScrCatalogue.Action.GetScrollDistance)),
            ("point " + ScrPoint.CritterHits, 3080, 0, ScrCatalogue.Action.GetWeaponType), (ScriptContextCensus.DialogKind, 1279, 7, ScrCatalogue.Action.GetWeaponType),
            ("point " + SessionScriptPoint.Transfer, 2146, 0, ScrCatalogue.Action.GetArmorCoverage),
        ];
        foreach (var (kind, script, line, action) in users)
        {
            var context = new ScriptContext(kind, script, line);
            Assert.IsTrue(contexts.Contains(context), $"{kind} script {script} line {line} is an installed context");
            Assert.IsTrue(census.Reaches(context, action), $"script {script} reaches action {action}");
            Assert.IsNull(census.FailingLine(context), $"script {script}");
        }
    }

    /// <summary>
    /// ARC-SCRIPT-4067 (ledger MSC13; AC2): the five installed dialog contexts that use a gold or follower command run no line outside their host's set: script 1000 line 75 (has gold, adjust gold), 1047, 1116 and 1605 (has max followers)
    /// and 1243 (waiting for leader). Opt-in: <c>DAT_ROOT</c>.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_scripts_that_use_gold_or_follower_commands_run_every_line_their_set_reaches()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var census = InstalledScriptRoots.Read(root).Census;
        var contexts = census.Walk();
        foreach (var (script, line) in new[] { (1000, 75), (1047, 48), (1116, 22), (1605, 14), (1243, 23) })
        {
            var context = new ScriptContext(ScriptContextCensus.DialogKind, script, line);
            Assert.IsTrue(contexts.Contains(context), $"script {script} line {line} is an installed context");
            Assert.IsTrue(census.Reaches(context, ScrCatalogue.Action.AdjustGold) || census.Tests(context, ScrAdmissionSet.GoldFollowerConditions.ToArray()), $"script {script} uses a command");
            Assert.IsNull(census.FailingLine(context), $"script {script}");
        }
    }

    /// <summary>
    /// ARC-SCRIPT-5100 (ledger SQ17 step 1, IV21): the installed item-event scripts that set a PC quest state by a literal quest and state are the point 21 scripts 1027, 1029, 2084, 2109, 2631, 2722 and 2734
    /// (1191 gives quest experience); three of them complete a quest (state 4: 2084 quest 1143, 2722 and 2734 quest 1103), so the item-script move's completion is reached, and the quest 1143's alignment
    /// change is not zero and none of the three reads a stat (a get stat of the alignment after the completion refuses the move). Opt-in: <c>DAT_ROOT</c>.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_item_scripts_that_complete_a_quest_reach_a_quest_with_an_alignment_change()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var census = InstalledScriptRoots.Read(root).Census;
        using var content = ConversationSessionFixture.Scripts(root);
        var completions = new SortedSet<(int Script, int Quest)>();
        foreach (var context in census.Walk().Where(c => ScriptContextCensus.IsItemKind(c.Kind) && c.Line == 0))
        {
            if (content.Script(context.Script).Program is not { } program) continue;
            foreach (var line in program.Lines)
                foreach (var clause in new[] { line.OnTrue, line.OnFalse })
                    if (clause.Type == ScrCatalogue.Action.SetPcQuestState && clause.Kind(1) == (byte)ScrValueKind.Number && clause.Kind(2) == (byte)ScrValueKind.Number && clause.Value(2) == 4)
                        completions.Add((context.Script, clause.Value(1)));
        }
        CollectionAssert.AreEqual(new[] { (2084, 1143), (2722, 1103), (2734, 1103) }, completions.ToArray(), "the installed item scripts that complete a quest by a literal");
        // The move refuses a get stat of the hero's alignment after a planned completion (not laid over the read); none of the three reads a stat at all.
        foreach (var script in completions.Select(c => c.Script).Distinct())
            Assert.IsFalse(content.Script(script).Program!.Lines.Any(line => new[] { line.OnTrue, line.OnFalse }.Any(clause => clause.Type == ScrCatalogue.Action.GetStat)), $"script {script} reads no stat");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        using var stack = opened.Stack!;
        var resolution = stack.Resolve("rules/gamequest.mes");
        var read = stack.Read(resolution.Candidates[0]);
        var parsed = Arcanum.Data.Messages.MesFile.Parse(read.Bytes);
        var alignments = Arcanum.Data.Characters.ExperienceTables.ReadQuestAlignments(parsed.File!);
        Assert.AreEqual(Arcanum.Data.Characters.ExperienceTableStatus.Read, alignments.Status);
        Assert.AreNotEqual(0, alignments.Values![1143], "script 2084's quest has an alignment change");
    }

    /// <summary>
    /// ARC-SCRIPT-2375 (ledger IV31; AC2, AC3): the four installed point 21 scripts that set the story state (1094), a rumor (1103, 1566) or an item's name number (1573) are admitted whole by the item set, which is the static half of the claim that
    /// the item event runs them; the opt-in census above counts only the rows placed on the shown maps' windows (1094 is one of them). Opt-in: <c>DAT_ROOT</c>.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_story_state_rumor_and_rename_item_scripts_are_admitted_whole_by_the_item_set()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        foreach (var script in new[] { 1094, 1103, 1566, 1573 })
        {
            Assert.IsTrue(content.Script(script) is { Status: ScriptContentStatus.Read, Program: { } program }, $"script {script} is read");
            var admission = ScrAdmission.AdmitFrom(content.Script(script).Program!, SessionItemScripts.Admission, 0);
            Assert.IsTrue(admission.IsAdmitted, $"script {script}: {admission.Refusal}");
        }
    }

    /// <summary>
    /// ARC-SCRIPT-1483 (AC3, AC4; poison survey S9, ledger CP5): the installed scripts of the hit step's points (hit 7, critter hits 26, critical hit 34) and of the dialog point (9) that deal poison, as <c>--poison-census</c> names them (its
    /// <c>scripts_by_point</c>): 30032 at the hit point deals poison (action 60, damage type 1) and 30076 casts the college poison spell 11 there, 1345 at critter hits and 30199 at the critical hit deal poison, and 1059, the one
    /// poison site at the dialog point. The combat-point set (<see cref="AreaUseScriptHost.Admission"/>) admits 1345 whole and, since ARC-SCRIPT-1562, the three magick-tech weapon scripts (30032, 30076, 30199: they scale their damage by the
    /// weapon's power ratio, action 91, and the chance the victim's aptitude cancels it, action 80, and play eye candy, 120) and the hunting weapon 28007 (obj is animal, condition 37). The dialog site is read against
    /// the talk set (ARC-SCRIPT-1563: admitted whole, pinned). Every answer is reported (the file named by <c>ARC_COMBAT_POINT_POISON</c>, when set, receives it); only 1345 and 1059 are pinned. Opt-in: <c>DAT_ROOT</c>.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_poison_scripts_of_the_combat_points_and_the_dialog_point_are_read_against_their_sets()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var report = new List<string>();
        ScrAdmissionResult Read(int point, int number, ScrAdmissionSet set)
        {
            Assert.AreEqual(ScriptContentStatus.Read, content.Script(number).Status, $"script {number}");
            var admission = ScrAdmission.AdmitFrom(content.Script(number).Program!, set, 0);
            report.Add($"point {point} script {number} set {set.Id} admitted={admission.IsAdmitted} refusal={admission.Refusal?.Code}:{admission.Refusal?.Type}");
            return admission;
        }
        Assert.IsTrue(Read(ScrPoint.CritterHits, 1345, AreaUseScriptHost.Admission).IsAdmitted, "1345, the critter-hits poison script, runs");
        // ARC-SCRIPT-1562: the poison weapons' hit (30032, 30076) and critical-hit (30199) scripts run since the combat-point set holds the magick-tech adjustments (91, 80) and play script eye candy (120); the hunting weapon 28007 and the NPC script 2188 need obj is animal (37).
        foreach (var (point, number) in new[] { (ScrPoint.Hit, 30032), (ScrPoint.Hit, 30076), (ScrPoint.CriticalHit, 30199), (ScrPoint.Hit, 28007) })
            Assert.IsTrue(Read(point, number, AreaUseScriptHost.Admission).IsAdmitted, $"{number}, the installed combat-point script, runs");
        // ARC-SCRIPT-1661: the area weapons 30064 and 30074 (obj is in combat, 31) and the alignment weapon 30252 (adjust stat, 137) run too; the hit and critical-hit scripts the poison census counts are all admitted.
        foreach (var number in new[] { 30064, 30074, 30252 })
            Assert.IsTrue(Read(ScrPoint.Hit, number, AreaUseScriptHost.Admission).IsAdmitted, $"{number}, the installed combat-point script, runs");
        // ARC-SCRIPT-1563: the dialog host applies a talk's damage, so the talk set admits 1059 whole (the plain dialog set, without the shown map's use host, still refuses it).
        Assert.IsTrue(Read(ScrPoint.Dialog, 1059, AreaScriptHost.SkillTalkAdmission).IsAdmitted, "1059, the dialog-point poison script, runs");
        Assert.IsFalse(Read(ScrPoint.Dialog, 1059, AreaScriptHost.Admission).IsAdmitted, "without the use host's queries the plain set refuses 1059");
        if (Environment.GetEnvironmentVariable("ARC_COMBAT_POINT_POISON") is { Length: > 0 } output) File.WriteAllLines(output, report);
    }

    /// <summary>
    /// ARC-SCRIPT-2319 (ledger GF8): the installed scripts that name the group focus kinds (13, 14), read against the sets of the hosts that run their points: the combat-point set (hit 7, miss 8, critical hit 34), the placed set (taking damage 23)
    /// and the talk set (dialog 9). The census of ARC-RES-2262 found 12 roots naming kind 13 (11 free alone, on 61 sites) and 4 naming kind 14 (2232, 2234, 2239, 1750); 2232, 2234 and 2239 also need the group in is undead and get armor (ARC-SCRIPT-2326). Every answer is reported (the file named by
    /// <c>ARC_GROUP_FOCUS_REPORT</c>, when set, receives it). Opt-in: <c>DAT_ROOT</c>.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_group_focus_scripts_are_read_against_the_sets_of_their_hosts()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var report = new List<string>();
        ScrAdmissionResult Read(int number, ScrAdmissionSet set)
        {
            Assert.AreEqual(ScriptContentStatus.Read, content.Script(number).Status, $"script {number}");
            var admission = ScrAdmission.AdmitFrom(content.Script(number).Program!, set, 0);
            report.Add($"script {number} set {set.Id} admitted={admission.IsAdmitted} refusal={admission.Refusal?.Code}:{admission.Refusal?.Type}");
            return admission;
        }
        // Kind 13: the combat-point set (hit 7, miss 8, critical hit 34) and the placed set (taking damage 23) run 1160, 2350, 2506, 2507 and 1749 whole; the dialog script 1160 (point 9) runs under the talk set; the use set holds 2350, 2506 and 2507.
        foreach (var number in new[] { 1160, 2350, 2506, 2507, 1749 })
        {
            var combat = Read(number, AreaUseScriptHost.Admission);
            Assert.IsTrue(combat.IsAdmitted, $"{number} under the combat-point set: {combat.Refusal?.Code} type {combat.Refusal?.Type} line {combat.Refusal?.Line}");
            Assert.IsTrue(Read(number, AreaUseScriptHost.Admission).IsAdmitted, $"{number} under the placed set");
        }
        Assert.IsTrue(Read(1160, AreaScriptHost.SkillTalkAdmission).IsAdmitted, "1160, the dialog-point script, under the talk set");
        // Without the use host's queries the plain dialog set keeps the group kinds out (the host answers the followers).
        Assert.IsFalse(Read(1160, AreaScriptHost.SkillAdmission).IsAdmitted, "the plain dialog set refuses 1160");
        // Kind 14 (ARC-SCRIPT-2326, ledger AR6): 2232, 2234 and 2239 ask the group in the is undead condition (38) and the armour look (action 32, S62); the dialog point 9 runs them whole under the talk set, the plain dialog set still refuses them.
        foreach (var number in new[] { 2232, 2234, 2239 })
        {
            var talk = Read(number, AreaScriptHost.SkillTalkAdmission);
            Assert.IsTrue(talk.IsAdmitted, $"{number} under the talk set: {talk.Refusal?.Code} type {talk.Refusal?.Type} line {talk.Refusal?.Line}");
            Assert.IsFalse(Read(number, AreaScriptHost.SkillAdmission).IsAdmitted, $"{number} under the plain dialog set");
        }
        if (Environment.GetEnvironmentVariable("ARC_GROUP_FOCUS_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, report);
    }

    /// <summary>
    /// ARC-SCRIPT-2828 (ledger TQ23; AC1): the installed attachments of the critical-hit (34) and critical-miss (35) points by object type, over the placed rows of every map the data opens whole and over every item prototype, so the armour pieces
    /// the damage apply's loop runs (object type 7, <see cref="AreaUseScriptHost.RunArmourCritical"/>) are counted apart from the weapons whose points the hit step runs. Every script of an armour piece is read against the combat-point set
    /// (<see cref="AreaUseScriptHost.Admission"/>). Numbers and script numbers only; <c>ARC_ARMOUR_CRITICAL_CENSUS</c>, when set, receives the report. Opt-in: <c>DAT_ROOT</c>.
    /// </summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_installed_critical_points_are_counted_by_object_type_and_the_armour_scripts_are_read_against_the_combat_point_set()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var report = new List<string>();
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        // Placed rows: the entity rows of the maps (one per entity), by point and object type.
        var placed = new SortedDictionary<(int Point, int Type), (int Rows, SortedSet<int> Scripts)>();
        var maps = 0;
        foreach (var map in WorldCatalog.Open(stack).Maps)
        {
            // A map the installed data does not open whole is skipped, as the other whole-map censuses do.
            Arcanum.Data.Area.AreaSnapshot? snapshot;
            try { snapshot = InteriorLoads.Load(root, map.Name)?.Snapshot; }
            catch (Exception error) when (error is InvalidOperationException or Arcanum.Data.Area.AreaException) { report.Add($"skipped {map.Name}: {error.Message}"); continue; }
            if (snapshot is null) continue;
            maps++;
            foreach (var row in snapshot.Objects.GroupBy(AreaUseScriptHost.EntityId).Select(g => g.First()))
                foreach (var point in new[] { ScrPoint.CriticalHit, ScrPoint.CriticalMiss })
                    if (AreaUseScriptHost.LoadedSlot(row, point) is { Script: > 0 } slot)
                    {
                        var (rows, scripts) = placed.GetValueOrDefault((point, row.Type), (0, new SortedSet<int>()));
                        scripts.Add(slot.Script);
                        placed[(point, row.Type)] = (rows + 1, scripts);
                    }
        }
        report.Add($"maps read {maps}");
        foreach (var ((point, type), (rows, scripts)) in placed) report.Add($"placed point {point} type {type}: rows {rows} scripts {string.Join(",", scripts)}");
        // Prototypes: every installed item prototype, by point and object type.
        var prototypes = ContentPrototypes.Open(stack);
        var byPrototype = new SortedDictionary<(int Point, int Type), (int Prototypes, SortedSet<int> Scripts)>();
        foreach (var number in prototypes.Numbers)
            if (Arcanum.Data.Combat.CombatFieldReader.ReadPrototype(prototypes.Read, number).Fields is { Item: not null } fields)
                foreach (var attachment in fields.Object.ScriptAttachments.Where(a => a.Script > 0 && a.Point is ScrPoint.CriticalHit or ScrPoint.CriticalMiss))
                {
                    var (count, scripts) = byPrototype.GetValueOrDefault((attachment.Point, fields.Object.Type), (0, new SortedSet<int>()));
                    scripts.Add(attachment.Script);
                    byPrototype[(attachment.Point, fields.Object.Type)] = (count + 1, scripts);
                }
        foreach (var ((point, type), (count, scripts)) in byPrototype) report.Add($"prototype point {point} type {type}: prototypes {count} scripts {string.Join(",", scripts)}");
        // Every script an armour piece (type 7) holds at the points, read against the combat-point set.
        var armourScripts = placed.Where(p => p.Key.Type == 7).SelectMany(p => p.Value.Scripts).Concat(byPrototype.Where(p => p.Key.Type == 7).SelectMany(p => p.Value.Scripts)).Distinct().Order().ToArray();
        foreach (var number in armourScripts)
        {
            var status = content.Script(number).Status;
            var admission = status == ScriptContentStatus.Read ? ScrAdmission.AdmitFrom(content.Script(number).Program!, AreaUseScriptHost.Admission, 0) : null;
            report.Add($"armour script {number}: {status} admitted={admission?.IsAdmitted} refusal={admission?.Refusal?.Code}:{admission?.Refusal?.Type}");
        }
        if (Environment.GetEnvironmentVariable("ARC_ARMOUR_CRITICAL_CENSUS") is { Length: > 0 } output) File.WriteAllLines(output, report);
        // The installed data (ARC-SCRIPT-2828, 81 maps read whole): critical hit (34) sits on 2 weapon rows (30047, 30064) and 2 armour rows (30219, 30237); critical miss (35) on 2 weapon rows (30046, 30050) and no armour; no item
        // prototype carries either point; both armour scripts are admitted whole by the combat-point set.
        Assert.AreEqual(81, maps);
        CollectionAssert.AreEqual(new[] { (ScrPoint.CriticalHit, 5), (ScrPoint.CriticalHit, 7), (ScrPoint.CriticalMiss, 5) }, placed.Keys.ToArray());
        Assert.AreEqual((2, 2, 2), (placed[(ScrPoint.CriticalHit, 5)].Rows, placed[(ScrPoint.CriticalHit, 7)].Rows, placed[(ScrPoint.CriticalMiss, 5)].Rows));
        CollectionAssert.AreEqual(new[] { 30219, 30237 }, placed[(ScrPoint.CriticalHit, 7)].Scripts.ToArray());
        Assert.AreEqual(0, byPrototype.Count, "no item prototype carries the critical points");
        Assert.IsTrue(armourScripts.All(number => content.Script(number).Status == ScriptContentStatus.Read && ScrAdmission.AdmitFrom(content.Script(number).Program!, AreaUseScriptHost.Admission, 0).IsAdmitted), "the armour scripts run whole");
    }

    /// <summary>
    /// ARC-SCRIPT-2841 (ledger TQ31; AC2): the installed weapons (object type 5) whose attachments the self-hit of a critical miss reaches: the hit (7) and critical-hit (34) points, over the placed rows of every map the data opens whole and over every item
    /// prototype, with the script numbers; the attacker's critter-hits point (26) is counted over the critters. Numbers and script numbers only; <c>ARC_SELF_HIT_CENSUS</c>, when set, receives the report. Opt-in: <c>DAT_ROOT</c>.
    /// </summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_installed_weapons_with_hit_and_critical_hit_scripts_that_a_critical_miss_self_hit_reaches_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        var report = new List<string>();
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var points = new[] { ScrPoint.Hit, ScrPoint.CriticalHit, ScrPoint.CritterHits };
        var placed = new SortedDictionary<(int Point, int Type), (int Rows, SortedSet<int> Scripts)>();
        var maps = 0;
        foreach (var map in WorldCatalog.Open(stack).Maps)
        {
            Arcanum.Data.Area.AreaSnapshot? snapshot;
            try { snapshot = InteriorLoads.Load(root, map.Name)?.Snapshot; }
            catch (Exception error) when (error is InvalidOperationException or Arcanum.Data.Area.AreaException) { report.Add($"skipped {map.Name}: {error.Message}"); continue; }
            if (snapshot is null) continue;
            maps++;
            foreach (var row in snapshot.Objects.GroupBy(AreaUseScriptHost.EntityId).Select(g => g.First()))
                foreach (var point in points)
                    if (AreaUseScriptHost.LoadedSlot(row, point) is { Script: > 0 } slot)
                    {
                        var (rows, scripts) = placed.GetValueOrDefault((point, row.Type), (0, new SortedSet<int>()));
                        scripts.Add(slot.Script);
                        placed[(point, row.Type)] = (rows + 1, scripts);
                    }
        }
        report.Add($"maps read {maps}");
        foreach (var ((point, type), (rows, scripts)) in placed) report.Add($"placed point {point} type {type}: rows {rows} scripts {string.Join(",", scripts)}");
        var prototypes = ContentPrototypes.Open(stack);
        var byPrototype = new SortedDictionary<(int Point, int Type), (int Prototypes, SortedSet<int> Scripts)>();
        foreach (var number in prototypes.Numbers)
            if (Arcanum.Data.Combat.CombatFieldReader.ReadPrototype(prototypes.Read, number).Fields is { } fields)
                foreach (var attachment in fields.Object.ScriptAttachments.Where(a => a.Script > 0 && points.Contains(a.Point)))
                {
                    var (count, scripts) = byPrototype.GetValueOrDefault((attachment.Point, fields.Object.Type), (0, new SortedSet<int>()));
                    scripts.Add(attachment.Script);
                    byPrototype[(attachment.Point, fields.Object.Type)] = (count + 1, scripts);
                }
        foreach (var ((point, type), (count, scripts)) in byPrototype) report.Add($"prototype point {point} type {type}: prototypes {count} scripts {string.Join(",", scripts)}");
        if (Environment.GetEnvironmentVariable("ARC_SELF_HIT_CENSUS") is { Length: > 0 } output) File.WriteAllLines(output, report);
        Assert.AreEqual(81, maps);
        // The installed data (ARC-SCRIPT-2841, 81 maps read whole): the hit point (7) sits on 26 placed weapon rows (11 scripts) and 4 weapon prototypes (28003, 28006, 28007, 29006; 6 more on type 14 prototypes); the critical-hit point (34) on 2 placed weapon rows
        // (30047, 30064) and no weapon prototype; the critter-hits point (26) on 18 placed critter rows (1345, 30122) and 9 critter prototypes. A self-hit of a critical miss reaches the points of the weapon the attacker holds and its own point 26.
        CollectionAssert.AreEqual(new[] { (ScrPoint.Hit, 5), (ScrPoint.CritterHits, 16), (ScrPoint.CriticalHit, 5), (ScrPoint.CriticalHit, 7) }.OrderBy(k => k).ToArray(), placed.Keys.OrderBy(k => k).ToArray());
        Assert.AreEqual((26, 18, 2), (placed[(ScrPoint.Hit, 5)].Rows, placed[(ScrPoint.CritterHits, 16)].Rows, placed[(ScrPoint.CriticalHit, 5)].Rows));
        CollectionAssert.AreEqual(new[] { 30047, 30064 }, placed[(ScrPoint.CriticalHit, 5)].Scripts.ToArray());
        Assert.AreEqual((4, 9), (byPrototype[(ScrPoint.Hit, 5)].Prototypes, byPrototype[(ScrPoint.CritterHits, 16)].Prototypes));
        Assert.IsFalse(byPrototype.ContainsKey((ScrPoint.CriticalHit, 5)), "no weapon prototype carries the critical-hit point");
    }
}
