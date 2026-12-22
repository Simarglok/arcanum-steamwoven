using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Scripting.Tests.Scr;

/// <summary>
/// ARC-RES-4342 (epic #4341, layer 1): opt-in census of the installed module (<c>DAT_ROOT</c> = the game folder) that pins the counts of
/// <c>docs/research/quest-dialog-scene-inventory.md</c>, so new or missing content is noticed. It counts on every line of every script and dialog
/// file (the document's tables count the lines a root reaches and say so; the two differ by the scripts no root reaches). Ids and counts only.
/// </summary>
[TestClass]
public sealed class QuestInventoryRealDataTests
{
    /// <summary>The action types of the eight scene kinds of the inventory (timed, fight, follow, teleport, walk, spawn, media, spell).</summary>
    private static readonly HashSet<int> SceneActions =
    [
        ScrCatalogue.Action.CallScriptIn, ScrCatalogue.Action.CallScriptAt, ScrCatalogue.Action.RemoveScriptCall, ScrCatalogue.Action.Attack, ScrCatalogue.Action.StopAttacking, ScrCatalogue.Action.Kill, ScrCatalogue.Action.SetFaction,
        ScrCatalogue.Action.MakeFollow, ScrCatalogue.Action.CritterDisband, ScrCatalogue.Action.Teleport, ScrCatalogue.Action.FadeAndTeleport, ScrCatalogue.Action.WalkTo, ScrCatalogue.Action.RunTo,
        ScrCatalogue.Action.SetDayStandpoint, ScrCatalogue.Action.SetNightStandpoint, ScrCatalogue.Action.SetDayStandpointEx, ScrCatalogue.Action.SetNightStandpointEx,
        ScrCatalogue.Action.CreateObject, ScrCatalogue.Action.ToggleMonsterGenerator, ScrCatalogue.Action.TransformObject, ScrCatalogue.Action.QueueSlide, ScrCatalogue.Action.EndGame, ScrCatalogue.Action.QueueNewspaper, ScrCatalogue.Action.Fade,
        ScrCatalogue.Action.CastSpell, ScrCatalogue.Action.CastSpellOn, ScrCatalogue.Action.CastFreeSpell, ScrCatalogue.Action.CastUnresistableSpellBy, ScrCatalogue.Action.CastFreeUnresistableSpell, ScrCatalogue.Action.CastUnresistableSpellOn,
    ];

    private static readonly Regex DlgOperation = new(@"(?i)\b(qu|qa|qb|ss)\s*\(?\s*(-?\d+)(?:(?:\s+|\s*,\s*)(-?\d+))?", RegexOptions.Compiled);

    private static ContentStack Open()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Fail("DAT_ROOT is required for the opt-in quest inventory pin; this is not a synthetic pass.");
        var discovery = ContentMountPlan.Discover(root);
        Assert.AreEqual(ContentMountStatus.Ready, discovery.Status, discovery.Detail);
        var opened = ContentStack.Open(discovery.Plan!);
        Assert.AreEqual(ContentStackStatus.Ready, opened.Status, opened.Detail);
        return opened.Stack!;
    }

    private static int? NumberOf(string file, string prefix, string suffix)
    {
        var name = file[prefix.Length..];
        if (!name.EndsWith(suffix, StringComparison.Ordinal)) return null;
        var digits = new string(name.TakeWhile(char.IsAsciiDigit).ToArray());
        return digits.Length is > 0 and <= 6 ? int.Parse(digits, CultureInfo.InvariantCulture) : null;
    }

    [TestMethod, TestCategory("RealData")]
    public void Installed_scripts_name_the_pinned_quests_and_story_values()
    {
        using var stack = Open();
        var winners = stack.Keys("scr/").Where(k => k.Count(c => c == '/') == 1 && NumberOf(k, "scr/", ".scr") is > 0)
            .GroupBy(k => NumberOf(k, "scr/", ".scr")!.Value).ToDictionary(g => g.Key, g => g.Order(StringComparer.Ordinal).Last());
        var setPairs = new SortedSet<(int Quest, int State)>(); var sceneScripts = 0; var setQuests = new SortedSet<int>(); var readQuests = new SortedSet<int>(); var storyValues = new SortedSet<int>(); var endGame = new SortedSet<int>(); var failures = 0;
        foreach (var (number, key) in winners)
        {
            var read = stack.Read(stack.Resolve(key).Winner!);
            var program = read.Status == ContentReadStatus.Read ? ScrProgram.Read(read.Bytes!).Program : null;
            if (program is null) { failures++; continue; }
            var anyScene = false;
            foreach (var line in program.Lines)
            {
                if (line.Condition.Type == ScrCatalogue.Condition.PcQuestState && line.Condition.Kind(1) == (byte)ScrValueKind.Number) readQuests.Add(line.Condition.Value(1));
                if (line.Condition.Type == ScrCatalogue.Condition.GlobalQuestState && line.Condition.Kind(0) == (byte)ScrValueKind.Number) readQuests.Add(line.Condition.Value(0));
                foreach (var clause in new[] { line.OnTrue, line.OnFalse })
                {
                    if (clause.Type == ScrCatalogue.Action.SetPcQuestState && clause.Kind(1) == (byte)ScrValueKind.Number) { setQuests.Add(clause.Value(1)); if (clause.Kind(2) == (byte)ScrValueKind.Number) setPairs.Add((clause.Value(1), clause.Value(2))); }
                    if (clause.Type == ScrCatalogue.Action.SetGlobalQuestState && clause.Kind(0) == (byte)ScrValueKind.Number) { setQuests.Add(clause.Value(0)); if (clause.Kind(1) == (byte)ScrValueKind.Number) setPairs.Add((clause.Value(0), clause.Value(1))); }
                    if (SceneActions.Contains(clause.Type)) anyScene = true;
                    if (clause.Type == ScrCatalogue.Action.SetStoryState && clause.Kind(0) == (byte)ScrValueKind.Number) storyValues.Add(clause.Value(0));
                    if (clause.Type == ScrCatalogue.Action.EndGame) endGame.Add(number);
                }
            }
            if (anyScene) sceneScripts++;
        }
        var maps = WorldCatalog.Open(stack).Maps.Count;
        Console.WriteLine($"ARC-RES-4342 scripts={winners.Count} failures={failures} setQuests={setQuests.Count} readQuests={readQuests.Count} story={string.Join(',', storyValues)} endGame={string.Join(',', endGame)} maps={maps}");
        Console.WriteLine($"ARC-RES-4342 scriptPairs={setPairs.Count} byState={string.Join(',', setPairs.GroupBy(p => p.State).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"))} sceneScripts={sceneScripts} union={setQuests.Union(readQuests).Count()}");
        Assert.AreEqual(0, failures);
        Assert.AreEqual(150, setPairs.Count, "(quest, state) pairs a script sets");
        Assert.AreEqual("1:3,2:10,3:15,4:21,6:101", string.Join(',', setPairs.GroupBy(p => p.State).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}")), "pairs by state (scripts)");
        Assert.AreEqual(811, sceneScripts, "scripts with a scene action on any line (the document's live count is lower)");
        Assert.AreEqual(131, setQuests.Union(readQuests).Count(), "quests a script names (any line)");
        Assert.AreEqual(2399, winners.Count, "scripts");
        Assert.AreEqual(SetQuests, setQuests.Count, "quests set by a script (all lines)");
        Assert.AreEqual(ReadQuests, readQuests.Count, "quests read by a script (all lines)");
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 17, 19, 20 }, storyValues.ToArray(), "story values set by scripts (6 only by a script no root reaches)");
        CollectionAssert.AreEqual(new[] { 1105, 2862, 2863, 3061 }, endGame.ToArray(), "end-game scripts (1105 is reached by no root)");
        Assert.AreEqual(81, maps, "maps");
    }

    [TestMethod, TestCategory("RealData")]
    public void Installed_dialogs_name_the_pinned_quests_and_story_values()
    {
        using var stack = Open();
        var files = stack.Keys("dlg/").Where(k => k.Count(c => c == '/') == 1 && NumberOf(k, "dlg/", ".dlg") is > 0).ToArray();
        var setQuests = new SortedSet<int>(); var readQuests = new SortedSet<int>(); var storySet = new SortedSet<int>(); var noStateQuests = new SortedSet<int>(); var setPairs = new SortedSet<(int Quest, int State)>(); var strictRefused = 0;
        foreach (var key in files)
        {
            var bytes = stack.Read(stack.Resolve(key).Winner!).Bytes!;
            DlgDocument doc;
            try { doc = DlgReader.Read(bytes); } catch (Exception e) when (e is DlgException or InvalidDataException) { strictRefused++; doc = DlgReader.Read(bytes, new DlgReaderOptions { Mode = DlgReadMode.Original }); }
            foreach (var record in doc.Records)
                foreach (var field in new[] { record.Condition, record.Action })
                    foreach (Match m in DlgOperation.Matches(Encoding.Latin1.GetString(field.Bytes.ToArray())))
                    {
                        var op = m.Groups[1].Value.ToLowerInvariant(); var first = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                        var isAction = ReferenceEquals(field, record.Action);
                        if (op == "ss") { if (isAction) storySet.Add(first); }
                        else if (op == "qu" && isAction) { if (m.Groups[3].Success && int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture) is { } state and >= 0 and <= 6) { setQuests.Add(first); setPairs.Add((first, state)); } else noStateQuests.Add(first); }
                        else readQuests.Add(first);
                    }
        }
        Console.WriteLine($"ARC-RES-4342 dialogs={files.Length} strictRefused={strictRefused} setQuests={setQuests.Count} readQuests={readQuests.Count} noState={string.Join(',', noStateQuests)} union={setQuests.Union(readQuests).Count()} storySet={storySet.Count} min={storySet.Min} max={storySet.Max}");
        Console.WriteLine($"ARC-RES-4342 dialogPairs={setPairs.Count} byState={string.Join(',', setPairs.GroupBy(p => p.State).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"))}");
        Assert.AreEqual(457, setPairs.Count, "(quest, state) pairs a dialog file sets");
        Assert.AreEqual("1:128,2:148,3:12,4:146,5:3,6:20", string.Join(',', setPairs.GroupBy(p => p.State).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}")), "pairs by state (dialogs)");
        Assert.AreEqual(709, files.Length, "dialog files");
        Assert.AreEqual(38, strictRefused, "dialog files the strict reader refuses");
        Assert.AreEqual(156, setQuests.Union(readQuests).Count(), "quests a dialog file names");
        Assert.AreEqual(DlgSetQuests, setQuests.Count, "quests set by a dialog file");
        Assert.AreEqual(DlgReadQuests, readQuests.Count, "quests read by a dialog file");
        CollectionAssert.AreEqual(new[] { 10361, 10961 }, noStateQuests.ToArray(), "quest operations with no state operand (data typos, not setters)");
        CollectionAssert.AreEqual(Enumerable.Range(1, 22).Except([3, 12, 14]).ToArray(), storySet.ToArray(), "story values set by dialog files");
    }

    private const int SetQuests = 124, ReadQuests = 109, DlgSetQuests = 155, DlgReadQuests = 146;
}
