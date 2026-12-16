using System.Text;
using Arcanum.Data;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Reaction;
using Arcanum.World;
using Arcanum.TerrainViewer.Core.Scenario;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-SCRIPT-4601 triage probe (<c>DAT_ROOT</c> = the game folder, <c>ARC_REPORT_ROOT</c> = the folder that holds the owner's Ctrl+B report folders, which stay local): it loads
/// the save of a report into the viewer's own hosts without a window (<see cref="QuestWorld"/>) and writes ids only (script numbers, cells, response ids, block kinds, flags) to the file
/// named by <c>ARC_TRIAGE_OUT</c>; no game text is read or written. The asserts record the state of main at triage (2026-12-16) as characterisations: the fix of each confirmed cause flips its own assert. The cases are the three source issues #4578, #4581 and #4589 (docs/research/dialog-triage-4601.md).
/// </summary>
[TestClass]
public sealed class DialogTriage4601RealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private const string BankReport = "2026-12-13_11-32-40", HerbalistReport = "2026-12-13_11-49-25", GladysReport = "2026-12-13_12-28-09";

    private static (string Root, string Reports, StringBuilder Out)? Setup()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root || Environment.GetEnvironmentVariable("ARC_REPORT_ROOT") is not { Length: > 0 } reports)
            return null;
        return (root, reports, new StringBuilder());
    }

    private static void Flush(StringBuilder text, string label)
    {
        if (Environment.GetEnvironmentVariable("ARC_TRIAGE_OUT") is { Length: > 0 } path) File.AppendAllText(path, $"### {label}\n{text}\n");
    }

    /// <summary>Opens a world at the report's hero cell and loads the report's save into it, as the Load Game list does; the saved file is copied first, the owner's report is never touched.</summary>
    internal static QuestWorld Load(string root, string reports, string report, CellCoord hero, Action<System.Text.Json.Nodes.JsonObject>? edit = null)
    {
        var directory = Directory.CreateTempSubdirectory("triage-4601-").FullName;
        var first = QuestWorld.Open(root, Map, hero);
        // The headless session carries invented world and module ids; the report's copy is rewritten to them (the ids are the only change), the owner's file is never touched.
        var identity = first.Session.Capture().Identity;
        var text = File.ReadAllText(Path.Combine(reports, report, "save", "slot0000.json"));
        var saved = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
        text = text.Replace(saved["world"]!.GetValue<string>(), identity.World.Value.ToString()).Replace(saved["module"]!.GetValue<string>(), identity.Module.Value.ToString());
        var profile = first.Session.Capture().Clock.Profile;
        foreach (var (name, value) in new[] { ("sourceRevision", profile.SourceRevision), ("sourceDataSha256", profile.SourceDataSha256), ("startupResourceSha256", profile.StartupResourceSha256) })
            text = text.Replace(saved["clock"]![name]!.GetValue<string>(), value);
        if (edit is not null) { var changed = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject(); edit(changed); text = changed.ToJsonString(); }
        File.WriteAllText(Path.Combine(directory, GameSessionSaveSlot.QuickSaveFileName), text);
        var loaded = first.LoadInto(Map, hero, GameSessionSaveSlot.QuickSave(directory));
        loaded.StartAi();
        return loaded;
    }

    private static string Options(QuestWorld world) =>
        world.Dialog.Open is not { } open ? "no conversation" : string.Join("; ", open.Options.Select(o =>
            $"#{o.Number} resp={o.ResponseId.Value} target={o.Target?.Value} block={o.Block?.Kind}{(o.Block?.Source is { } s ? " src=" + s : "")}"));

    [TestMethod, TestCategory("RealData")]
    public void Bank_guard_1934_reply_1_before_the_robbery()
    {
        if (Setup() is not var (root, reports, text)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        var world = Load(root, reports, BankReport, new(90250, 84170));
        try
        {
            var speaker = world.Speaker(1934);
            world.Dialog.Request(speaker);
            text.AppendLine($"direct request at script 1934; hero cell {world.HeroCell}; canspeak={world.CanSpeak.DialogStart(speaker)}");
            text.AppendLine(Options(world));
            var first = world.Dialog.Open!.Options.First();
            // #4578 (fixed): reply 1 (response 2, node 11) looks ahead into record 15 (`ru -4180`, outside 1000..2999), which the original
            // reads as never known, so the reply is offered.
            Assert.AreEqual(2, first.ResponseId.Value);
            Assert.IsNull(first.Block, "reply 1 is offered, not blocked");
            // Node 11 (records 12..21, the `ru -4180` conditions among them) is offered in full: every option is unblocked.
            Assert.IsTrue(world.Dialog.Choose(first.ResponseId.Value), "reply 1 runs");
            var node11 = world.Dialog.Open!.Options;
            text.AppendLine("node 11 after reply 1: " + Options(world));
            Assert.IsTrue(node11.Count > 0, "node 11 offers replies");
            Assert.IsTrue(node11.All(o => o.Block is null), "no reply of node 11 is blocked");
        }
        finally { world.Dispose(); Flush(text, "bank guard 1934"); }
    }

    [TestMethod, TestCategory("RealData")]
    public void Herbalist_house_speakers_and_talk_dispatch()
    {
        if (Setup() is not var (root, reports, text)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        var hero = new CellCoord(90216, 84107);
        var world = Load(root, reports, HerbalistReport, hero);
        try
        {
            foreach (var speaker in world.Talk.Speakers.Where(s => Math.Abs(s.WorldX - hero.X) <= 40 && Math.Abs(s.WorldY - hero.Y) <= 40).OrderBy(s => Math.Abs(s.WorldX - hero.X) + Math.Abs(s.WorldY - hero.Y)))
                text.AppendLine($"speaker script={speaker.ScriptId} world=({speaker.WorldX},{speaker.WorldY}) key={speaker.Row.Key} canspeak={world.CanSpeak.DialogStart(speaker)} facts={world.CanSpeak.Facts(world.Session, speaker, AreaConversationState.EntityId(speaker.Row))}");
            // #4581: the dialog-2816 row beside the hero is the map generator's template (destroyed, can-speak answer 5); the herbalist is the critter the generator made from it (oid:critter:2),
            // listed as a speaker since ARC-SCRIPT-4626, so a click on her is a talk. Another map NPC (1823) answers 0 in the same state.
            var template = world.Speaker(2816);
            Assert.AreEqual(CanSpeakRules.Unable, world.CanSpeak.DialogStart(template));
            Assert.IsTrue(world.CanSpeak.Facts(world.Session, template, AreaConversationState.EntityId(template.Row)).Destroyed);
            Assert.AreEqual(CanSpeakRules.Free, world.CanSpeak.DialogStart(world.Speaker(1823)));
            var herbalist = world.Talk.Speakers.Single(s => AreaConversationState.EntityId(s.Row) == "oid:critter:2");
            Assert.AreEqual(2816, herbalist.ScriptId);
            Assert.AreEqual(CanSpeakRules.Free, world.CanSpeak.DialogStart(herbalist));
            world.Dialog.Request(herbalist);
            Assert.IsNotNull(world.Dialog.Open, "the herbalist starts dialog 2816");
        }
        finally { world.Dispose(); Flush(text, "herbalist house"); }
    }

    [TestMethod, TestCategory("RealData")]
    public void Gladys_and_Archibald_1006_1007()
    {
        if (Setup() is not var (root, reports, text)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        var hero = new CellCoord(79110, 105567);
        var world = Load(root, reports, GladysReport, hero);
        try
        {
            var offers = new List<string>();
            foreach (var id in new[] { 1006, 1007, 1006 })
            {
                var speaker = world.Speaker(id);
                text.AppendLine($"script {id} world=({speaker.WorldX},{speaker.WorldY}) canspeak={world.CanSpeak.DialogStart(speaker)}");
                world.Dialog.Request(speaker);
                text.AppendLine("  " + Options(world));
                // The refusal-then-retry control of #4589: both starts answer 0 here (no run to interrupt), and a start, a close and a second start leave the same offer.
                if (id == 1006) offers.Add(Options(world));
                if (world.Dialog.Open is not null) world.Dialog.Flow.EndConversation(world.Dialog.Open, resume: true);
            }
            Assert.AreEqual(offers[0], offers[1], "a close and a retry leave Gladys's offer unchanged");
        }
        finally { world.Dispose(); Flush(text, "gladys archibald"); }
    }

    /// <summary>The reply tree of one NPC at a report's state (#4589): each path is replayed over a fresh load so an earlier reply's flag writes never change a sibling's options; depth and node count are bounded.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Reply_tree_of_1006_and_1007_at_the_report_state()
    {
        if (Setup() is not var (root, reports, text)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        var hero = new CellCoord(79110, 105567);
        var offered = new Dictionary<string, string>();
        foreach (var script in new[] { 1006, 1007 })
        {
            var visited = 0;
            void Walk(List<int> path)
            {
                if (visited++ > 60 || path.Count > 7) return;
                var world = Load(root, reports, GladysReport, hero);
                if (Environment.GetEnvironmentVariable("PROBE_ITEM") == "1") world.GiveItem(2801, 2802); // control: the hero holds item 2801
                List<(int Resp, int? Target, bool Blocked)> options;
                try
                {
                    world.Dialog.Request(world.Speaker(script));
                    foreach (var id in path) { if (!world.Dialog.Choose(id)) { text.AppendLine($"  path {string.Join(">", path)} choose {id} refused"); return; } }
                    options = world.Dialog.Open is { } open ? open.Options.Select(o => (o.ResponseId.Value, o.Target?.Value, o.Block is not null)).ToList() : [];
                    offered[$"{script}:{string.Join(">", path)}"] = string.Join(",", options.Select(o => o.Resp));
                    text.AppendLine($"item={Environment.GetEnvironmentVariable("PROBE_ITEM") == "1" } script {script} path [{string.Join(">", path)}] open={world.Dialog.Open is not null} options: {string.Join("; ", options.Select(o => $"{o.Resp}->{o.Target}{(o.Blocked ? " BLOCKED" : "")}"))}");
                }
                finally { world.Dispose(); }
                foreach (var option in options.Where(o => !o.Blocked && o.Target is not null)) Walk([.. path, option.Resp]);
            }
            Walk([]);
        }
        // #4589 at the report state (quest 1003 accepted, global flags 2618, 2619 and 2620 set, 1001 clear): without item 2801 Gladys offers the reply to node 70 and the exit, then only an exit; with it (control)
        // the item replies of node 160 appear and the quest line runs to its end. Archibald's offer is the same either way and every path ends.
        if (Environment.GetEnvironmentVariable("PROBE_ITEM") == "1")
        {
            Assert.AreEqual("165,169", offered["1006:"]);
            Assert.AreEqual("260,261", offered["1006:165>101"]);
        }
        else
        {
            Assert.AreEqual("163,169", offered["1006:"]);
            Assert.AreEqual("79", offered["1006:163"], "node 70 offers only its exit once Gladys's local flag 0 is set");
        }
        Assert.AreEqual("101,109", offered["1007:"]);
        Assert.AreEqual("122,123", offered["1007:101>111"]);
        Flush(text, "reply trees 1006 1007");
    }

    /// <summary>Census over every installed DLG (#4578, #4589): the fields that mention item 2801 (the Gladys and Archibald quest item) and every action that records a rumor outside 1000..2999; ids only.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Census_item_2801_and_out_of_range_rumor_actions()
    {
        if (Setup() is not var (root, _, text)) { Assert.Inconclusive("DAT_ROOT is required for the opt-in triage probe."); return; }
        var discovery = Arcanum.Data.Content.ContentMountPlan.Discover(root);
        using var stack = Arcanum.Data.Content.ContentStack.Open(discovery.Plan!).Stack!;
        var rumorAction = new System.Text.RegularExpressions.Regex(@"\bru\s*(-?\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        foreach (var key in stack.Keys().Where(k => k.EndsWith(".dlg")))
        {
            var document = DlgReader.Read(stack.Read(stack.Resolve(key).Winner!).Bytes!, new DlgReaderOptions { Mode = DlgReadMode.Original });
            foreach (var r in document.Records)
            {
                var action = Encoding.Latin1.GetString(r.Action.Bytes.ToArray());
                var condition = Encoding.Latin1.GetString(r.Condition.Bytes.ToArray());
                if (action.Contains("2801") || condition.Contains("2801")) text.AppendLine($"item2801 {Path.GetFileName(key)} R{r.Id} {r.Role} cond=[{condition.Trim()}] act=[{action.Trim()}]");
                foreach (System.Text.RegularExpressions.Match m in rumorAction.Matches(action))
                    if (int.Parse(m.Groups[1].Value) is var n && Math.Abs(n) is < 1000 or > 2999) text.AppendLine($"rumor-action-out-of-range {Path.GetFileName(key)} R{r.Id} act=[{action.Trim()}]");
            }
        }
        Flush(text, "census");
    }

    [TestMethod, TestCategory("RealData")]
    public void Dump_script_and_dialog_logic()
    {
        if (Setup() is not var (root, _, text) || Environment.GetEnvironmentVariable("PROBE_IDS") is not { Length: > 0 } ids) { Assert.Inconclusive("opt-in"); return; }
        var discovery = Arcanum.Data.Content.ContentMountPlan.Discover(root);
        using var stack = Arcanum.Data.Content.ContentStack.Open(discovery.Plan!).Stack!;
        var keys = stack.Keys().ToList();
        foreach (var id in ids.Split(','))
            foreach (var key in keys.Where(k => (k.EndsWith(".dlg") || k.EndsWith(".scr")) && Path.GetFileName(k).StartsWith(id.PadLeft(5, '0'), StringComparison.OrdinalIgnoreCase)))
            {
                text.AppendLine("## " + key);
                var bytes = stack.Read(stack.Resolve(key).Winner!).Bytes!;
                if (key.EndsWith(".dlg"))
                    foreach (var r in DlgReader.Read(bytes, new DlgReaderOptions { Mode = DlgReadMode.Original }).Records)
                    {
                        string F(DlgField f) => Encoding.Latin1.GetString(f.Bytes.ToArray()).Replace("\n", " ");
                        text.AppendLine($"R{r.Id} {r.Role} iq={r.IqValue} resp={r.ResponseKind}:{r.ResponseValue} cond=[{F(r.Condition)}] act=[{F(r.Action)}]");
                    }
                else
                {
                    var p = Arcanum.Data.Scripts.ScrProgram.Read(bytes).Program!;
                    for (var i = 0; i < p.Count; i++)
                    {
                        var l = p.Lines[i];
                        string C(Arcanum.Data.Scripts.ScrClause c) => $"t{c.Type}(" + string.Join(",", Enumerable.Range(0, 4).Select(k => $"{c.Kind(k)}:{c.Value(k)}")) + ")";
                        text.AppendLine($"L{i} if {C(l.Condition)} then {C(l.OnTrue)} else {C(l.OnFalse)}");
                    }
                }
            }
        Flush(text, "dump " + ids);
    }
}
