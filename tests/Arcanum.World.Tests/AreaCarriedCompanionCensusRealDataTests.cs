using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Content;
using Arcanum.Data;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>Opt-in ARC-SCRIPT-3530 census (DAT_ROOT = the game folder, ledger XM2): the NPCs a dialog can join (a DLG with a "jo" operation, attached at point 9 to a prototype or a placed object), what their dialog and
/// deferred-call runs reach outside the set a carried companion ran before this task, and which of their scripts destroy or transform.</summary>
[TestClass]
public sealed class AreaCarriedCompanionCensusRealDataTests
{
    private const int ScriptsField = 31;

    [TestMethod, TestCategory("RealData")]
    public void The_joinable_npcs_and_what_the_narrow_set_left_out_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var join = new Regex(@"[{,]\s*jo\s*\d", RegexOptions.IgnoreCase);
        var joining = new SortedSet<int>();
        foreach (var key in stack.Keys("dlg/"))
            if (join.IsMatch(Encoding.Latin1.GetString(stack.Read(stack.Resolve(key).Candidates[0]).Bytes!.ToArray())) && int.TryParse(key.AsSpan(4, 5), out var number)) joining.Add(number);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number) => prototypes.TryGetValue(number, out var known) ? known : prototypes[number] = catalog.ReadPrototype(number).Prototype;
        var npcs = new SortedDictionary<int, HashSet<(int Point, int Script)>>();
        void Consider(WorldFieldValue? field)
        {
            var scripts = (field?.Elements ?? []).Where(e => e.Words.Count == 3 && e.Words[2] is > 0 and <= ScrCatalogue.MaxScriptNumber && e.Key is >= 0 and < ScrPoint.Count)
                .Select(e => (Point: (int)e.Key, Script: (int)e.Words[2])).ToArray();
            foreach (var dialog in scripts.Where(a => a.Point == ScrPoint.Dialog && joining.Contains(a.Script)))
            {
                if (!npcs.TryGetValue(dialog.Script, out var set)) npcs[dialog.Script] = set = [];
                set.UnionWith(scripts);
            }
        }
        foreach (var number in catalog.PrototypeNumbers.Order()) Consider(Prototype(number)?.Fields.GetValueOrDefault(ScriptsField));
        foreach (var map in catalog.Maps)
        {
            var objects = map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects);
            foreach (var placed in objects)
                Consider(placed.Fields.TryGetValue(ScriptsField, out var own) ? own : placed.PrototypeNumber is { } number ? Prototype(number)?.Fields.GetValueOrDefault(ScriptsField) : null);
        }
        ScriptContextCensus.Lookup Read(int number) => content.Script(number) switch
        {
            { Status: ScriptContentStatus.Read, Program: { } program } => new(program, false),
            { Status: ScriptContentStatus.NoName or ScriptContentStatus.NotFound } => new(null, true),
            _ => new(null, false),
        };
        var narrow = new List<int>(); var heartbeats = new List<int>(); var removing = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (dialog, scripts) in npcs)
        {
            var census = new ScriptContextCensus(Read);
            census.Add(new(ScriptContextCensus.DialogKind, dialog, 0));
            if (content.Dialog(dialog).Document is { } document)
                foreach (var line in document.Records.Where(r => r.Role == DlgRecordRole.Player && r.ResponseValue is < 0).Select(r => -r.ResponseValue!.Value).Distinct())
                    census.Add(new(ScriptContextCensus.DialogKind, dialog, line));
            var talk = census.Walk().Where(c => c.Kind is ScriptContextCensus.DialogKind or ScriptContextCensus.CallKind).ToArray();
            if (talk.Any(c => Read(c.Script).Program is { } program && !ScrAdmission.AdmitFrom(program, c.Kind == ScriptContextCensus.CallKind ? AreaScriptHost.CallSet(AreaScriptHost.SkillAdmission) : AreaScriptHost.SkillAdmission, c.Line).IsAdmitted))
                narrow.Add(dialog);
            if (scripts.Any(a => a.Point == ScrPoint.Heartbeat)) heartbeats.Add(dialog);
            foreach (var (point, number) in scripts.Where(a => a.Point != ScrPoint.Dialog))
                census.Attachment(point, 16, null, number);
            foreach (var context in census.Walk())
                foreach (var action in new[] { ScrCatalogue.Action.Destroy, ScrCatalogue.Action.TransformObject })
                    if (census.Reaches(context, action)) removing.Add($"{dialog}:{context.Kind}:{context.Script}:a{action}");
        }
        Console.WriteLine($"ARC-SCRIPT-3530 joining-dialogs={joining.Count} attached={npcs.Count} narrow={narrow.Count} heartbeat={string.Join(",", heartbeats)}");
        Console.WriteLine($"ARC-SCRIPT-3530 removing={string.Join(" ", removing)}");
        Assert.AreEqual((62, 30, 28, 15), (joining.Count, npcs.Count, narrow.Count, heartbeats.Count));
    }
}
