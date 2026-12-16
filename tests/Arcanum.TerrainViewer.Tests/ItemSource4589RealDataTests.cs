using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.TerrainViewer.Core.Scenario;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4589 opt-in probe (DAT_ROOT = the game folder; the replay also ARC_REPORT_ROOT): where the hero obtains the item named 2801 that the Gladys (1006) and Archibald (1007) quest needs.
/// The census walks every prototype, every map's sector files and mobiles, the terrain templates and every script; the replay runs Archibald's dialog over the owner's report save.
/// Numbers only; no game text is read or printed. <c>ARC_ITEM_SOURCE_OUT</c>, when set, names a text file the rows are written to.
/// </summary>
[TestClass]
public sealed class ItemSource4589RealDataTests
{
    private const int ItemName = 2801, NameField = 21, ScriptsField = 31, ParentField = 37, ContainerType = 2, NpcType = 16;
    private const int Archibald = 1007, PersuasionSkill = 11;

    private static void Write(List<string> rows)
    {
        foreach (var row in rows) Console.WriteLine(row);
        if (Environment.GetEnvironmentVariable("ARC_ITEM_SOURCE_OUT") is { Length: > 0 } path) File.AppendAllLines(path, rows);
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Every_installed_source_of_item_2801_is_the_item_Archibald_carries()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var rows = new List<string>();
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number)
        {
            if (!prototypes.TryGetValue(number, out var known)) prototypes[number] = known = catalog.ReadPrototype(number).Prototype;
            return known;
        }
        // The object's own field, else its prototype's, as the original reads it.
        WorldFieldValue? Field(WorldObject o, int field) =>
            o.Fields.GetValueOrDefault(field) ?? (o.PrototypeNumber is { } n ? Prototype(n)?.Fields.GetValueOrDefault(field) : null);
        int Name(WorldObject o) => (int)(Field(o, NameField)?.Number ?? 0);
        int DialogScript(WorldObject o) =>
            Field(o, ScriptsField)?.Elements.FirstOrDefault(e => e.Key == (int)ScrPoint.Dialog && e.Words.Count == 3 && e.Words[2] > 0) is { } slot ? (int)slot.Words[2] : 0;

        var named = catalog.PrototypeNumbers.Order().Where(n => Prototype(n)?.Fields.GetValueOrDefault(NameField)?.Number == ItemName).ToArray();
        rows.Add($"prototypes named {ItemName}: {string.Join(',', named)}");

        var placed = new List<(string Map, WorldObject Object)>();
        var holders = new Dictionary<string, (string Map, WorldObject Object)>(StringComparer.Ordinal);
        var unread = 0;
        void Note(string map, WorldObject o)
        {
            holders.TryAdd(o.OwnIdSha256, (map, o));
            if (o.Type is not (ContainerType or NpcType) && Name(o) == ItemName) placed.Add((map, o));
        }
        void Sector(string map, WorldSectorResult read)
        {
            if (read.Sector is not { } sector) { unread++; return; }
            if (sector.ObjectIssue is not null) unread++;
            foreach (var o in sector.Objects) Note(map, o);
        }
        foreach (var map in catalog.Maps)
        {
            foreach (var coordinate in map.SectorFiles) Sector(map.Name, catalog.ReadSector(map, coordinate));
            var mobiles = catalog.ReadMobiles(map);
            unread += mobiles.Issues.Count;
            foreach (var o in mobiles.Objects) Note(map.Name, o);
        }
        foreach (var path in stack.Keys("terrain/").Where(k => k.EndsWith(".sec", StringComparison.Ordinal)))
            Sector("template", catalog.ReadResolvedSector(catalog.Maps[0], new(new(0, 0), WorldSectorSourceKind.Template, path, null, null)));
        foreach (var (map, item) in placed)
        {
            var holder = item.Fields.GetValueOrDefault(ParentField)?.Fingerprint is { } parent && holders.TryGetValue(parent, out var found) ? found : default;
            rows.Add($"placed: map {map} type {item.Type} prototype {item.PrototypeNumber} holder {(holder.Object is { } h ? $"type {h.Type} prototype {h.PrototypeNumber} dialog script {DialogScript(h)}" : "none")}");
        }

        // No prototype has the name, so nothing made from a prototype (create item, create object, transform, an inventory source, a shop's restock, a loot line, a generator) is item 2801
        // unless a script renames it. The scripts are searched for that rename, and for the commands that name the item (transfer and destroy item named).
        var operandHits = new SortedSet<string>(StringComparer.Ordinal);
        var computedRenames = 0;
        var scripts = 0;
        foreach (var entry in content.Names.Names)
        {
            if (content.Script(entry.Number) is not { Status: ScriptContentStatus.Read, Program: { } program }) continue;
            scripts++;
            foreach (var line in program.Lines)
                foreach (var action in new[] { line.OnTrue, line.OnFalse })
                {
                    var operand = action.Type == ScrCatalogue.Action.Rename ? 1
                        : action.Type == ScrCatalogue.Action.TransferItem || action.Type == ScrCatalogue.Action.DestroyItemNamed ? 0 : -1;
                    if (operand < 0) continue;
                    if (action.Kind(operand) != (int)ScrValueKind.Number) { if (action.Type == ScrCatalogue.Action.Rename) computedRenames++; }
                    else if (action.Value(operand) == ItemName) operandHits.Add($"script {entry.Number} line {line.Number} action {action.Type}");
                }
        }
        rows.Add($"scripts read {scripts}; rename/transfer/destroy of the item: {(operandHits.Count == 0 ? "none" : string.Join("; ", operandHits))}; computed rename operands {computedRenames}");
        rows.Add($"unread {unread}");
        Write(rows);
        Assert.AreEqual(0, unread);
        Assert.AreEqual(0, named.Length);
        Assert.AreEqual(1, placed.Count, string.Join('\n', rows));
        Assert.AreEqual(0, operandHits.Count);
        Assert.AreEqual(0, computedRenames);
        var only = placed[0].Object.Fields.GetValueOrDefault(ParentField)?.Fingerprint;
        Assert.IsTrue(only is not null && holders.TryGetValue(only, out var keeper) && DialogScript(keeper.Object) == Archibald, "the one placed item is held by the NPC with dialog script 1007");
    }

    [TestMethod, TestCategory("RealData")]
    public void Archibald_gives_item_2801_once_persuasion_is_4_from_the_report_save()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root || Environment.GetEnvironmentVariable("ARC_REPORT_ROOT") is not { Length: > 0 } reports)
        {
            Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in replay; this is not a synthetic pass."); return;
        }
        var rows = new List<string>();
        var hero = new CellCoord(79110, 105567);
        foreach (var points in new[] { 0, 1 })
        {
            var world = DialogTriage4601RealDataTests.Load(root, reports, "2026-12-13_12-28-09", hero,
                save => save["hero"]!["advancement"]!["basicSkills"]![PersuasionSkill] = points);
            try
            {
                var level = world.Session.QueryHeroSkills()!.All[PersuasionSkill].Level;
                List<int> Offers() => world.Dialog.Open is { } open ? [.. open.Options.Select(o => o.ResponseId.Value)] : [];
                world.Dialog.Request(world.Speaker(Archibald));
                var path = new List<int>();
                var offered = new List<string> { string.Join(',', Offers()) };
                // Root 101, then 111, then the persuasion reply 121 (ps4), then 21 and 33 to node 40, whose reply 42 gives the item.
                foreach (var reply in new[] { 101, 111, 121, 21, 33, 42 })
                {
                    if (!Offers().Contains(reply) || !world.Dialog.Choose(reply)) break;
                    path.Add(reply);
                    offered.Add(string.Join(',', Offers()));
                }
                var holds = world.Session.QueryPcInventory().Any(item => world.Session.QueryItemName(item.Entity, item.Kind.Name) == ItemName)
                    || world.Session.QueryHeroKit().Any(item => world.Session.QueryItemName(item.Entity, item.Kind.Name) == ItemName);
                rows.Add($"persuasion points {points} level {level}: replies chosen [{string.Join('>', path)}], offers [{string.Join(" | ", offered)}], hero holds {ItemName}: {holds}");
                if (points == 0) { Assert.IsFalse(path.Contains(121), string.Join('\n', rows)); Assert.IsFalse(holds); }
                else { Assert.AreEqual(6, path.Count, string.Join('\n', rows)); Assert.IsTrue(holds, string.Join('\n', rows)); }
            }
            finally { world.Dispose(); Write(rows[^1..]); }
        }
    }
}
