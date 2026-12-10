using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4206 opt-in census (DAT_ROOT = the game folder): every installed BUST point (30), over every prototype and every map's own sector files and mobiles, the main map included
/// (read as <see cref="InstalledScriptRoots"/> reads them: an object without its own script field takes its prototype's), with the holder of each item that carries one and whether the BUST set admits its script; and, since ARC-SCRIPT-4265, which BUST scripts name the triggerer. <c>ARC_ITEM_BUST_REPORT</c>, when set, names a text file the rows are written to.
/// </summary>
[TestClass]
public sealed class ItemBustCensusRealDataTests
{
    private const int ScriptsField = 31, ParentField = 37, FirstItemType = 5, LastItemType = 14, NpcType = 16;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Installed_bust_points_by_object_type()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var report = new List<string>();
        var counts = new SortedDictionary<(string Where, int Type, int Script), int>();
        var prototypes = new Dictionary<int, WorldObject?>();
        var holders = new List<(int Type, int Prototype, int Holder)>();
        WorldObject? Prototype(int number)
        {
            if (!prototypes.TryGetValue(number, out var known)) prototypes[number] = known = catalog.ReadPrototype(number).Prototype;
            return known;
        }
        void Note(string where, WorldObject instance, WorldFieldValue? field)
        {
            foreach (var element in field?.Elements ?? [])
            {
                if (element.Words.Count != 3 || element.Key != (int)ScrPoint.Bust || element.Words[2] <= 0) continue;
                var key = (where, instance.Type, (int)element.Words[2]);
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }
        void Object(string where, WorldObject instance)
        {
            if (!instance.Fields.TryGetValue(ScriptsField, out var field)) field = instance.PrototypeNumber is { } number ? Prototype(number)?.Fields.GetValueOrDefault(ScriptsField) : null;
            Note(where, instance, field);
        }
        foreach (var number in catalog.PrototypeNumbers.Order())
            if (Prototype(number) is { } proto) Note($"prototype {number}", proto, proto.Fields.GetValueOrDefault(ScriptsField));
        foreach (var map in catalog.Maps)
        {
            foreach (var coordinate in map.SectorFiles)
                if (catalog.ReadSector(map, coordinate).Sector is { } sector)
                    foreach (var item in sector.Objects) Object("sector " + map.Name, item);
            var mobiles = catalog.ReadMobiles(map).Objects;
            foreach (var item in mobiles) Object("mobile " + map.Name, item);
            foreach (var held in mobiles.Where(o => o.Type is >= FirstItemType and <= LastItemType && o.Fields.GetValueOrDefault(ScriptsField)?.Elements.Any(e => e.Key == (int)ScrPoint.Bust) == true))
                foreach (var holder in mobiles.Where(o => o.OwnIdSha256 == held.Fields.GetValueOrDefault(ParentField)?.Fingerprint))
                    holders.Add((held.Type, (int)(held.PrototypeNumber ?? 0), holder.Type));
        }
        foreach (var ((where, type, script), count) in counts) report.Add($"count: {where} type {type} script {script}: {count}");
        var admitted = new SortedDictionary<int, bool>();
        using (var content = ScriptContent.Over(stack))
            foreach (var script in counts.Keys.Where(k => k.Type is >= FirstItemType and <= LastItemType).Select(k => k.Script).Distinct())
                admitted[script] = content.Script(script) is { Status: ScriptContentStatus.Read, Program: { } program } && ScrAdmission.Admit(program, AreaUseScriptHost.Admission).IsAdmitted;
        var triggererReaders = new List<int>();
        var teleports = new SortedSet<(int Script, ScrFocusKind Focus, int Map)>();
        using (var all = ScriptContent.Over(stack))
            foreach (var script in counts.Keys.Select(k => k.Script).Distinct().Order())
            {
                if (all.Script(script) is not { Status: ScriptContentStatus.Read, Program: { } program }) { report.Add($"script {script}: not read"); continue; }
                foreach (var action in program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }))
                    if (action.Type is ScrCatalogue.Action.Teleport or ScrCatalogue.Action.FadeAndTeleport)
                    {
                        var at = action.Type == ScrCatalogue.Action.Teleport ? 0 : 3;
                        teleports.Add((script, (ScrFocusKind)action.Kind(at), action.Value(at + 1)));
                    }
                var uses = new List<string>();
                foreach (var line in program.Lines)
                    foreach (var (side, clause) in new[] { (ScrClauseSide.Condition, line.Condition), (ScrClauseSide.OnTrue, line.OnTrue), (ScrClauseSide.OnFalse, line.OnFalse) })
                    {
                        var roles = ScrCatalogue.Signature(side, clause.Type);
                        var focus = Enumerable.Range(0, ScrClause.Operands).Where(i => roles?[i] == ScrOperandRole.Object).Select(i => ((ScrFocusKind)clause.Kind(i)).ToString());
                        uses.Add($"{line.Number}:{(side == ScrClauseSide.Condition ? "C" : "A")}{clause.Type}({string.Join(",", focus)})");
                    }
                if (uses.Any(u => u.Contains(nameof(ScrFocusKind.Triggerer), StringComparison.Ordinal))) triggererReaders.Add(script);
                report.Add($"script {script}: admitted {ScrAdmission.Admit(program, AreaUseScriptHost.Admission).IsAdmitted}: {string.Join(" ", uses)}");
            }
        report.Add($"prototypes {catalog.PrototypeNumbers.Count()} maps {catalog.Maps.Count()}");
        foreach (var (type, prototype, holder) in holders) report.Add($"held by: item type {type} prototype {prototype} holder type {holder}");
        if (Environment.GetEnvironmentVariable("ARC_ITEM_BUST_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, report);
        foreach (var line in report) Console.WriteLine("ITEM-BUST-CENSUS|" + line);
        // Ledger IBS1: no item prototype carries the point; the installed maps hold it on two armour objects (script 1256) and one generic item (script 1808), each in an NPC's pack, and the BUST set admits both scripts.
        CollectionAssert.AreEqual(new[] { ("mobile arcanum1-024-fixed", 14, 1808, 1), ("mobile void - arronax's interior", 7, 1256, 2) },
            counts.Where(c => c.Key.Type is >= FirstItemType and <= LastItemType).Select(c => (c.Key.Where, c.Key.Type, c.Key.Script, c.Value)).ToArray());
        CollectionAssert.AreEqual(new[] { (7, 8181, NpcType), (7, 8181, NpcType), (14, 15085, NpcType) }, holders.Order().ToArray());
        CollectionAssert.AreEqual(new[] { (1256, true), (1808, true) }, admitted.Select(a => (a.Key, a.Value)).ToArray());
        // Ledger SBK1 (ARC-SCRIPT-4265): the installed BUST scripts that name the triggerer, all on scenery and portals of K'na Tha.
        CollectionAssert.AreEqual(new[] { 2560, 2562, 2563, 2564, 2565, 2566, 2567, 2569, 2570, 2571, 2588, 2589, 2590, 2591, 3046 }, triggererReaders.ToArray());
        Assert.IsTrue(counts.Keys.Where(k => triggererReaders.Contains(k.Script)).All(k => k.Where == "sector k'na tha" && k.Type is 1 or 3));
        // Ledger BTP1 (ARC-SCRIPT-4275): every installed BUST teleport. K'na Tha's name the triggerer (2588 leads to the main map, the others stay); the Ruins of Szabo's four name the player.
        CollectionAssert.AreEqual(new[] { 2533, 2534, 2562, 2563, 2564, 2565, 2566, 2567, 2569, 2570, 2571, 2588, 2589, 2590, 2591, 2732, 2733, 3046 }, teleports.Select(t => t.Script).ToArray());
        CollectionAssert.AreEqual(new[] { 2533, 2534, 2732, 2733 }, teleports.Where(t => t.Focus == ScrFocusKind.Player).Select(t => t.Script).ToArray());
        Assert.IsTrue(teleports.All(t => t.Focus is ScrFocusKind.Player or ScrFocusKind.Triggerer));
        CollectionAssert.AreEqual(new[] { (2533, 5063), (2534, 5000), (2588, 5000), (2732, 5063), (2733, 5063) }, teleports.Where(t => t.Map != 5067).Select(t => (t.Script, t.Map)).ToArray());
    }
}
