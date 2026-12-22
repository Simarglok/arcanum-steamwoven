using System.Text.Json;
using System.Text.RegularExpressions;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;

namespace Arcanum.CrashSiteProbe;

// ARC-RES-4342 research only (epic #4341, completability): an inventory of the installed module's quests, quest states, dialog files and scene-driving
// scripts by id. It decodes and follows scripts exactly as the script refusal census does (the same live set, CsLiveSet; the same placed sites, SaWalk), it
// never executes. Quest numbers come from the literal operands of "pc quest state" (condition 6, action 16), "global quest state" (condition 7, action 17)
// and the DLG quest operations qu/qa/qb; the story chain from action 43 and the DLG ss operation. Only numbers and map names leave the probe (no script
// text, no dialog text, no object names).
internal static partial class Program
{
    /// <summary>Action types that drive a scene, by category: timed events, fights, followers, teleports, walking, spawning, story media.</summary>
    private static readonly (string Category, int[] Actions)[] QiCategories =
    [
        ("timed", [ScrCatalogue.Action.CallScriptIn, ScrCatalogue.Action.CallScriptAt, ScrCatalogue.Action.RemoveScriptCall]),
        ("fight", [ScrCatalogue.Action.Attack, ScrCatalogue.Action.StopAttacking, ScrCatalogue.Action.Kill, ScrCatalogue.Action.SetFaction]),
        ("follow", [ScrCatalogue.Action.MakeFollow, ScrCatalogue.Action.CritterDisband]),
        ("teleport", [ScrCatalogue.Action.Teleport, ScrCatalogue.Action.FadeAndTeleport]),
        ("walk", [ScrCatalogue.Action.WalkTo, ScrCatalogue.Action.RunTo, ScrCatalogue.Action.SetDayStandpoint, ScrCatalogue.Action.SetNightStandpoint, ScrCatalogue.Action.SetDayStandpointEx, ScrCatalogue.Action.SetNightStandpointEx]),
        ("spawn", [ScrCatalogue.Action.CreateObject, ScrCatalogue.Action.ToggleMonsterGenerator, ScrCatalogue.Action.TransformObject]),
        ("media", [ScrCatalogue.Action.QueueSlide, ScrCatalogue.Action.EndGame, ScrCatalogue.Action.QueueNewspaper, ScrCatalogue.Action.Fade, ScrCatalogue.Action.FadeAndTeleport]),
        ("spell", [ScrCatalogue.Action.CastSpell, ScrCatalogue.Action.CastSpellOn, ScrCatalogue.Action.CastFreeSpell, ScrCatalogue.Action.CastUnresistableSpellBy, ScrCatalogue.Action.CastFreeUnresistableSpell, ScrCatalogue.Action.CastUnresistableSpellOn]),
        ("item", [ScrCatalogue.Action.TransferItem, ScrCatalogue.Action.CreateItem, ScrCatalogue.Action.DestroyItemNamed]),
        ("clock", [ScrCatalogue.Action.GetDaySinceStartup, ScrCatalogue.Action.GetCurrentHour, ScrCatalogue.Action.GetCurrentMinute, ScrCatalogue.Action.GetHoursSinceStartup]),
        ("map-mark", [ScrCatalogue.Action.MarkMapLocation, ScrCatalogue.Action.UnfogTownMap]),
        ("dialog", [ScrCatalogue.Action.Dialog]),
    ];

    private static readonly Regex QiDlgOperation = new(@"(?i)\b(qu|qa|qb|ss)\s*\(?\s*(-?\d+)(?:(?:\s+|\s*,\s*)(-?\d+))?", RegexOptions.Compiled);

    private static int ProbeQuestInventory(string[] args)
    {
        if (args.Length != 4 || args[0] != "--game-root" || args[2] != "--out") throw new ArgumentException("QUEST_INVENTORY_USAGE --quest-inventory --game-root PATH --out FILE");
        var discovery = ContentMountPlan.Discover(args[1], ContentMountPlan.DefaultModule);
        if (discovery.Status != ContentMountStatus.Ready) throw new InvalidDataException("QUEST_INVENTORY_MOUNT_" + discovery.Status);
        var opened = ContentStack.Open(discovery.Plan!);
        if (opened.Status != ContentStackStatus.Ready) throw new InvalidDataException("QUEST_INVENTORY_STACK_" + opened.Status);
        using var stack = opened.Stack!;
        var keys = CensusKeys(stack);
        var refusals = new CensusTally();
        byte[]? Read(ContentCandidate candidate, string role)
        {
            var result = stack.Read(candidate);
            if (result.Status == ContentReadStatus.Read) return result.Bytes!;
            refusals.Add($"{role}|QUEST_INVENTORY_READ_{result.Status}");
            return null;
        }

        var byNumber = keys.Keys.Where(k => k.StartsWith("scr/", StringComparison.Ordinal) && k.Count(c => c == '/') == 1 && k.EndsWith(".scr", StringComparison.Ordinal))
            .Select(k => (Key: k, Number: ScriptNumberFromFile(k[4..]))).Where(p => p.Number is > 0)
            .GroupBy(p => p.Number!.Value).ToDictionary(g => g.Key, g => g.Select(p => p.Key).Order(StringComparer.Ordinal).Last());
        var scripts = new SortedDictionary<int, WorldScript>(); var programs = new Dictionary<int, ScrProgram>(); var decodeFailures = new CensusTally();
        foreach (var (number, key) in byNumber)
        {
            if (Read(keys[key], "scr") is not { } bytes) { decodeFailures.Add("read"); continue; }
            try { scripts[number] = DecodeWorldScript(bytes); } catch (InvalidDataException e) { decodeFailures.Add(e.Message); continue; }
            var read = ScrProgram.Read(bytes);
            if (read.Program is { } program) programs[number] = program;
        }
        var trapScripts = scripts.Where(p => (p.Value.Flags & ScriptTrapFlags) != 0).Select(p => p.Key).ToHashSet();

        var walk = SaWalk(keys, Read, s => s != 0, refusals);
        var interpreted = walk.Hits.Where(h => h.Sap < CsAttachmentPoints && !trapScripts.Contains(h.Script)).ToArray();
        var placed = interpreted.Where(h => h.Kind is not "aggregate" and not "prototype").ToArray();
        var rootNumbers = interpreted.Where(h => h.Sap != CsDialogOverridePoint).Select(h => h.Script).Distinct().Order().Where(scripts.ContainsKey).ToArray();
        var widest = RcNamedSet("S65")!;

        // Per root: the live set and the maps of its placed sites.
        var mapsOfRoot = placed.Where(h => h.Sap != CsDialogOverridePoint).GroupBy(h => h.Script).ToDictionary(g => g.Key, g => g.Select(h => h.Map).Where(m => m.Length > 0).Distinct().Order(StringComparer.Ordinal).ToArray());
        var sitesOfRoot = placed.Where(h => h.Sap != CsDialogOverridePoint).GroupBy(h => h.Script).ToDictionary(g => g.Key, g => g.Count());
        var rootsOfScript = new Dictionary<int, HashSet<int>>();
        var lives = new Dictionary<int, CsLive>();
        foreach (var root in rootNumbers)
        {
            var live = CsLiveSet(scripts, [root]); lives[root] = live;
            foreach (var number in live.Reach.Keys) { if (!rootsOfScript.TryGetValue(number, out var set)) rootsOfScript[number] = set = []; set.Add(root); }
        }
        var unionReach = new Dictionary<int, (bool[] True, bool[] False)>();
        foreach (var live in lives.Values)
            foreach (var (number, reach) in live.Reach)
            {
                if (!unionReach.TryGetValue(number, out var u)) unionReach[number] = u = (new bool[reach.True.Length], new bool[reach.False.Length]);
                for (var i = 0; i < reach.True.Length; i++) { u.True[i] |= reach.True[i]; u.False[i] |= reach.False[i]; }
            }
        string[] MapsOf(int script) => rootsOfScript.TryGetValue(script, out var roots) ? roots.SelectMany(r => mapsOfRoot.GetValueOrDefault(r, [])).Distinct().Order(StringComparer.Ordinal).ToArray() : [];
        int SitesOf(int script) => rootsOfScript.TryGetValue(script, out var roots) ? roots.Sum(r => sitesOfRoot.GetValueOrDefault(r)) : 0;

        // Scripts: quest operands, story operands, scene categories, dialog openers, on the lines a root reaches (a script no root reaches is counted apart).
        var questSets = new SortedDictionary<int, SortedSet<string>>(); var questGets = new SortedDictionary<int, SortedSet<int>>(); var questSetScripts = new SortedDictionary<int, SortedSet<int>>();
        var storySets = new SortedDictionary<int, SortedSet<int>>(); var storyGets = new SortedDictionary<int, SortedSet<int>>();
        var sceneScripts = new SortedDictionary<int, SortedDictionary<string, int>>(); var dialogActionScripts = new SortedSet<int>();
        var endGameScripts = new SortedSet<int>(); var questAnyScripts = new SortedSet<int>(); var unreachedQuestScripts = new SortedSet<int>();
        var unreachedQuestNumbers = new SortedSet<int>(); var unreachedStorySets = new SortedSet<int>(); var unreachedEndGame = new SortedSet<int>();
        foreach (var (number, script) in scripts)
        {
            var reached = rootsOfScript.ContainsKey(number);
            for (var line = 0; line < script.Lines.Count; line++)
            {
                var row = script.Lines[line];
                var (lineTrue, lineFalse) = reached ? (unionReach[number].True[line], unionReach[number].False[line]) : (false, false);
                // A line is live when a root reaches it; a script no root reaches is read only to name what stays unreachable.
                void Clause(WorldClause clause, bool condition, bool live)
                {
                    var type = clause.Type;
                    if (condition)
                    {
                        var quest = type == ScrCatalogue.Condition.PcQuestState && clause.Literal(1) ? clause.Values[1] : type == ScrCatalogue.Condition.GlobalQuestState && clause.Literal(0) ? clause.Values[0] : 0;
                        if (quest == 0) return;
                        if (live) { Add(questGets, quest, number); questAnyScripts.Add(number); } else if (!reached) { unreachedQuestNumbers.Add(quest); unreachedQuestScripts.Add(number); }
                        return;
                    }
                    var set = type == ScrCatalogue.Action.SetPcQuestState && clause.Literal(1) ? (Quest: clause.Values[1], State: clause.Literal(2) ? clause.Values[2].ToString() : "var")
                        : type == ScrCatalogue.Action.SetGlobalQuestState && clause.Literal(0) ? (Quest: clause.Values[0], State: clause.Literal(1) ? clause.Values[1].ToString() : "var") : (Quest: 0, State: "");
                    if (set.Quest != 0)
                    {
                        if (live) { AddState(questSets, set.Quest, set.State, number); Add(questSetScripts, set.Quest, number); questAnyScripts.Add(number); }
                        else if (!reached) { unreachedQuestNumbers.Add(set.Quest); unreachedQuestScripts.Add(number); }
                        return;
                    }
                    if (type == ScrCatalogue.Action.SetStoryState) { if (live) Add(storySets, clause.Literal(0) ? clause.Values[0] : -1, number); else if (!reached && clause.Literal(0)) unreachedStorySets.Add(clause.Values[0]); return; }
                    if (type == ScrCatalogue.Action.GetStoryState && live) { Add(storyGets, 0, number); return; }
                    if (type == ScrCatalogue.Action.EndGame) { if (live) endGameScripts.Add(number); else if (!reached) unreachedEndGame.Add(number); }
                    if (!live) return;
                    if (type == ScrCatalogue.Action.Dialog) dialogActionScripts.Add(number);
                    foreach (var (category, actions) in QiCategories)
                        if (actions.Contains(type))
                        {
                            if (!sceneScripts.TryGetValue(number, out var d)) sceneScripts[number] = d = new(StringComparer.Ordinal);
                            d[category] = d.GetValueOrDefault(category) + 1;
                        }
                }
                Clause(row.Condition, true, lineTrue || lineFalse); Clause(row.True, false, lineTrue); Clause(row.False, false, lineFalse);
            }
        }

        // Dialog files: quest and story operations, strict reader acceptance, entry sites (a root script that reaches the opening action, or the dialog-override slot).
        var dialogFiles = new SortedDictionary<int, (bool Strict, SortedSet<string> Ops)>(); var dlgQuestSets = new SortedDictionary<int, SortedSet<string>>(); var dlgQuestGets = new SortedDictionary<int, SortedSet<int>>();
        var dlgStorySets = new SortedDictionary<int, SortedSet<int>>(); var dlgStoryGets = new SortedDictionary<int, SortedSet<int>>(); var dlgNames = 0; var dlgQuestInvalid = new SortedDictionary<int, SortedSet<string>>();
        foreach (var (key, winner) in keys.Where(k => k.Key.StartsWith("dlg/", StringComparison.Ordinal) && k.Key.EndsWith(".dlg", StringComparison.Ordinal) && k.Key.Count(c => c == '/') == 1))
        {
            var digits = new string(key[4..].TakeWhile(char.IsAsciiDigit).ToArray());
            if (!int.TryParse(digits, out var number)) { dlgNames++; continue; }
            if (Read(winner, "dlg") is not { } bytes) continue;
            var strict = true; DlgDocument doc;
            try { doc = DlgReader.Read(bytes); } catch (Exception e) when (e is DlgException or InvalidDataException) { strict = false; doc = DlgReader.Read(bytes, new DlgReaderOptions { Mode = DlgReadMode.Original }); }
            dialogFiles[number] = (strict, []);
            foreach (var record in doc.Records)
            {
                foreach (var field in new[] { record.Condition, record.Action })
                    foreach (Match m in QiDlgOperation.Matches(System.Text.Encoding.Latin1.GetString(field.Bytes.ToArray())))
                    {
                        var op = m.Groups[1].Value.ToLowerInvariant(); var first = int.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
                        var second = op != "ss" && m.Groups[3].Success ? m.Groups[3].Value : "";
                        var isAction = ReferenceEquals(field, record.Action);
                        if (op == "ss") { Add(isAction ? dlgStorySets : dlgStoryGets, first, number); continue; }
                        if (op == "qu" && isAction) { if (int.TryParse(second, out var state) && state is >= 0 and <= 6) AddState(dlgQuestSets, first, second, number); else AddState(dlgQuestInvalid, first, second.Length == 0 ? "none" : second, number); }
                        else Add(dlgQuestGets, first, number);
                    }
            }
        }
        var entries = new SortedDictionary<int, SortedSet<string>>();
        foreach (var hit in placed.Where(h => h.Sap == CsDialogOverridePoint && dialogFiles.ContainsKey(h.Script)))
            { if (!entries.TryGetValue(hit.Script, out var s)) entries[hit.Script] = s = []; s.Add(hit.Map + "|override"); }
        // A DLG file is named by its script's number: the script attached to a holder opens it with its own dialog action (reached through calls too).
        foreach (var dlg in dialogFiles.Keys)
            foreach (var map in MapsOf(dlg))
                { if (!entries.TryGetValue(dlg, out var s)) entries[dlg] = s = []; s.Add(map + "|script"); }

        // Risk inputs: roots refused by the widest admitted set.
        var refusedRoots = rootNumbers.Where(r => RcRefusedTypes(scripts, lives[r], widest).Any()).ToHashSet();
        var blockedScripts = scripts.Keys.Where(n => rootsOfScript.TryGetValue(n, out var rs) && rs.Any(refusedRoots.Contains)).ToArray();

        object QuestRow(int quest) => new
        {
            quest,
            set_states = questSets.TryGetValue(quest, out var s) ? s.ToArray() : [],
            set_scripts = questSetScripts.TryGetValue(quest, out var ss) ? ss.ToArray() : [],
            read_scripts = questGets.TryGetValue(quest, out var g) ? g.ToArray() : [],
            set_maps = questSetScripts.TryGetValue(quest, out var sm) ? sm.SelectMany(MapsOf).Distinct().Order(StringComparer.Ordinal).ToArray() : [],
            set_sites = questSetScripts.TryGetValue(quest, out var sx) ? sx.Sum(SitesOf) : 0,
            blocked_setters = questSetScripts.TryGetValue(quest, out var sb) ? sb.Count(blockedScripts.Contains) : 0,
            dlg_set_states = dlgQuestSets.TryGetValue(quest, out var ds) ? ds.ToArray() : [],
            dlg_read_files = dlgQuestGets.TryGetValue(quest, out var dg) ? dg.ToArray() : [],
            scene_categories = (questSetScripts.TryGetValue(quest, out var sc) ? sc : []).SelectMany(n => sceneScripts.TryGetValue(n, out var d) ? (IEnumerable<string>)d.Keys : Array.Empty<string>()).Distinct().Order(StringComparer.Ordinal).ToArray(),
        };
        var questIds = questSets.Keys.Concat(questGets.Keys).Concat(dlgQuestSets.Keys).Concat(dlgQuestGets.Keys).Where(q => q > 0).Distinct().Order().ToArray();

        var report = new
        {
            counts = new
            {
                scripts = scripts.Count, script_decode_failures = decodeFailures.Snapshot(), roots = rootNumbers.Length, placed_sites = placed.Count(h => h.Sap != CsDialogOverridePoint),
                maps_walked = walk.Maps, maps_with_sites = placed.Select(h => h.Map).Where(m => m.Length > 0).Distinct().Count(),
                quests = questIds.Length, quests_set_by_script = questSets.Keys.Count(q => q > 0), quests_set_by_dlg = dlgQuestSets.Keys.Count(q => q > 0), dlg_invalid_quest_action_quests = dlgQuestInvalid.Count,
                quest_state_writes = questSets.Sum(p => p.Value.Count), quest_scripts = questAnyScripts.Count, quest_scripts_unreached = unreachedQuestScripts.Count,
                dialog_files = dialogFiles.Count, dialog_files_strict_refused = dialogFiles.Count(p => !p.Value.Strict), dialog_files_other_names = dlgNames,
                dialog_files_with_entry = entries.Count, scene_scripts = sceneScripts.Count(p => QiCategories.Take(8).Any(c => p.Value.ContainsKey(c.Category))), scripts_with_any_kind = sceneScripts.Count, blocked_scripts_widest = blockedScripts.Length, blocked_roots_widest = refusedRoots.Count,
                story_setter_scripts = storySets.Values.SelectMany(x => x).Distinct().Count(), story_values_set = storySets.Keys.Count(k => k >= 0),
            },
            unreached_quest_scripts = unreachedQuestScripts.ToArray(),
            end_game = endGameScripts.Select(n => new { script = n, sites = SitesOf(n), maps = MapsOf(n) }).ToArray(),
            category_scripts = QiCategories.Select(c => new { c.Category, scripts = sceneScripts.Count(p => p.Value.ContainsKey(c.Category)) }).ToArray(),
            quests = questIds.Select(QuestRow).ToArray(),
            story = new
            {
                set = storySets.Select(p => new { value = p.Key, scripts = p.Value.ToArray(), maps = p.Value.SelectMany(MapsOf).Distinct().Order(StringComparer.Ordinal).ToArray(), sites = p.Value.Sum(SitesOf) }).ToArray(),
                read_scripts = storyGets.SelectMany(p => p.Value).Distinct().Count(),
                dlg_set = dlgStorySets.Select(p => new { value = p.Key, files = p.Value.ToArray() }).ToArray(),
                dlg_read = dlgStoryGets.Select(p => new { value = p.Key, files = p.Value.ToArray() }).ToArray(),
            },
            scenes = sceneScripts.Select(p => new
            {
                script = p.Key, categories = p.Value, sites = SitesOf(p.Key), maps = MapsOf(p.Key), blocked = blockedScripts.Contains(p.Key),
                quests = questSets.Where(q => questSetScripts.TryGetValue(q.Key, out var set) && set.Contains(p.Key)).Select(q => q.Key).ToArray(),
            }).ToArray(),
            dialogs = dialogFiles.Select(p => new { dlg = p.Key, strict = p.Value.Strict, opens = dialogActionScripts.Contains(p.Key), sites = SitesOf(p.Key), entries = entries.TryGetValue(p.Key, out var e) ? e.ToArray() : [] }).ToArray(),
            dlg_invalid_quest_actions = dlgQuestInvalid.Select(p => new { quest = p.Key, forms = p.Value.ToArray() }).ToArray(),
            unreached = new { quest_numbers = unreachedQuestNumbers.ToArray(), story_values = unreachedStorySets.ToArray(), end_game = unreachedEndGame.ToArray() },
            refusals = refusals.Snapshot(),
        };
        File.WriteAllText(args[3], JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = false }));
        Console.WriteLine(JsonSerializer.Serialize(report.counts, new JsonSerializerOptions { WriteIndented = true }));
        return 0;

        static void Add(SortedDictionary<int, SortedSet<int>> map, int key, int value) { if (!map.TryGetValue(key, out var set)) map[key] = set = []; set.Add(value); }
        static void AddState(SortedDictionary<int, SortedSet<string>> map, int key, string state, int script) { if (!map.TryGetValue(key, out var set)) map[key] = set = new(StringComparer.Ordinal); set.Add($"{state}@{script}"); }
    }
}
