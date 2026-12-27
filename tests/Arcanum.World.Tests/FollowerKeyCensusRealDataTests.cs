using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Locks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in census (DAT_ROOT = the game folder, ledger R5755-1, R5755-2): which keys the NPCs a dialog can join hold and which installed locks they open, and every way a key ring (item type 12) could enter the game.
/// Numbers only; <c>ARC_FOLLOWER_KEY_REPORT</c>, when set, names a text file the rows are written to.</summary>
[TestClass]
public sealed class FollowerKeyCensusRealDataTests
{
    private const int PortalType = 1, ContainerType = 2, KeyType = 11, RingType = 12, NpcType = 16;
    private const int ScriptsField = 31, ItemParent = 37, OpenableFlags = 36, LockKeyField = 38, ContainerSource = 41, CritterSource = 57, KeyIdField = 59, RingKeysField = 60;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_keys_of_joinable_npcs_and_the_installed_key_rings_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var join = new Regex(@"[{,]\s*jo\s*\d", RegexOptions.IgnoreCase);
        var joining = new HashSet<int>();
        foreach (var key in stack.Keys("dlg/"))
            if (join.IsMatch(Encoding.Latin1.GetString(stack.Read(stack.Resolve(key).Candidates[0]).Bytes!.ToArray())) && int.TryParse(key.AsSpan(4, 5), out var number)) joining.Add(number);
        var prototypes = catalog.PrototypeNumbers.ToDictionary(n => n, n => catalog.ReadPrototype(n).Prototype);
        WorldFieldValue? Field(WorldObject o, int field) =>
            o.Fields.GetValueOrDefault(field) ?? (o.PrototypeNumber is { } n ? prototypes.GetValueOrDefault((int)n)?.Fields.GetValueOrDefault(field) : null);

        var report = new List<string>();
        var joinableKeys = new List<(string Map, int Prototype, int Key)>();
        var npcKeys = 0; var rings = new List<string>();
        var locks = new List<(string Map, int Type, int Key, uint Flags, WorldLocation? At)>();
        var sourceUsers = new Dictionary<int, int>();
        foreach (var map in catalog.Maps)
        {
            var objects = map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects).ToArray();
            var types = objects.GroupBy(o => o.OwnIdSha256).ToDictionary(g => g.Key, g => g.First());
            foreach (var o in objects)
            {
                if (o.Type is PortalType or ContainerType && Field(o, LockKeyField)?.Number is { } lockKey and not 0) locks.Add((map.Name, o.Type, (int)lockKey, (uint)(Field(o, OpenableFlags)?.Number ?? 0), o.Location));
                if (o.Type is ContainerType or NpcType && Field(o, o.Type == NpcType ? CritterSource : ContainerSource)?.Number is { } set and > 0) sourceUsers[(int)set] = sourceUsers.GetValueOrDefault((int)set) + 1;
                var parent = o.Fields.GetValueOrDefault(ItemParent)?.Fingerprint is { } p ? types.GetValueOrDefault(p) : null;
                if (o.Type == RingType) rings.Add($"map={map.Name} parent={parent?.Type} keys={Field(o, RingKeysField)?.Elements.Count}");
                if (o.Type != KeyType || parent is not { Type: NpcType }) continue;
                npcKeys++;
                if ((Field(parent, ScriptsField)?.Elements ?? []).Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && joining.Contains((int)e.Words[2])))
                    joinableKeys.Add((map.Name, (int)(parent.PrototypeNumber ?? 0), (int)(Field(o, KeyIdField)?.Number ?? 0)));
            }
        }
        var ringPrototypes = prototypes.Where(p => p.Value?.Type == RingType).Select(p => p.Key).Order().ToArray();
        var ringPrototypeKeys = ringPrototypes.Sum(n => prototypes[n]!.Fields.GetValueOrDefault(RingKeysField)?.Elements.Count ?? 0);
        var keyPrototypes = prototypes.Where(p => p.Value?.Type == KeyType).Select(p => p.Key).ToHashSet();
        MesFile Mes(string path) => MesFile.Parse(stack.Read(ContentPhase.Candidate(stack, path, ContentLoadPhase.GameStart)!).Bytes!, new()).File!;
        // Every number written in a set, whether its reader admits the set or not.
        var sets = Mes("rules/InvenSource.mes"); var ringSets = new List<int>(); var keySets = new List<int>();
        for (var set = 0; set < 2000; set++)
            if (sets.Find(set) is { } line)
            {
                var numbers = Regex.Matches(Encoding.Latin1.GetString(line.Bytes.Span), @"\d+").Select(m => int.Parse(m.Value)).ToArray();
                if (numbers.Any(n => ringPrototypes.Contains(n) || ringPrototypes.Contains(n + AreaPrototypeItems.PrototypeOffset))) ringSets.Add(set);
                if (numbers.Any(n => keyPrototypes.Contains(n) || keyPrototypes.Contains(n + AreaPrototypeItems.PrototypeOffset))) keySets.Add(set);
            }
        var creates = new SortedSet<string>();
        foreach (var entry in content.Names.Names)
            if (content.Script(entry.Number) is { Status: ScriptContentStatus.Read, Program: { } program })
                foreach (var action in program.Lines.SelectMany(l => new[] { l.OnTrue, l.OnFalse }).Where(a => a.Type == ScrCatalogue.Action.CreateItem))
                    for (var at = 0; at < 2; at++)
                    {
                        if (action.Kind(at) != (int)ScrValueKind.Number) continue;
                        var made = action.Value(at);
                        if (ringPrototypes.Contains(made)) creates.Add($"ring:{entry.Number}");
                        if (keyPrototypes.Contains(made)) creates.Add($"key:{entry.Number}");
                    }
        report.Add($"npcKeys={npcKeys} locks={locks.Count} portals={locks.Count(l => l.Type == PortalType)} containers={locks.Count(l => l.Type == ContainerType)}");
        foreach (var (map, npc, key) in joinableKeys)
            report.Add($"joinable map={map} npc={npc} key={key} opens: {string.Join(' ', locks.Where(l => LockRules.KeyFits(l.Key, key)).Select(l => $"{l.Map}/{l.Type} flags=0x{l.Flags:X} at={l.At?.X},{l.At?.Y}"))}");
        report.Add($"ringPrototypes={string.Join(',', ringPrototypes)} withKeys={ringPrototypeKeys} rings={rings.Count}: {string.Join(" ; ", rings)}");
        report.Add($"keyPrototypes={string.Join(',', keyPrototypes.Order())} ringSets={string.Join(',', ringSets)} users={ringSets.Sum(s => sourceUsers.GetValueOrDefault(s))} keySets={string.Join(',', keySets)} users={keySets.Sum(s => sourceUsers.GetValueOrDefault(s))}");
        report.Add($"creates={string.Join(' ', creates)}");
        if (Environment.GetEnvironmentVariable("ARC_FOLLOWER_KEY_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, report);

        // R5755-1: one joinable NPC holds two keys; one fits four always locked doors, the other a locked container, all of its own map.
        Assert.AreEqual((67, 113, 34), (npcKeys, locks.Count(l => l.Type == PortalType), locks.Count(l => l.Type == ContainerType)));
        CollectionAssert.AreEqual(new[] { (29, PortalType, 4, true), (39, ContainerType, 1, false) }, joinableKeys.OrderBy(k => k.Key).Select(k =>
        {
            var opened = locks.Where(l => LockRules.KeyFits(l.Key, k.Key)).ToArray();
            Assert.IsTrue(opened.All(l => l.Map == k.Map));
            return (k.Key, opened.Select(l => l.Type).Distinct().Single(), opened.Length, opened.All(l => (l.Flags & LockRules.AlwaysLockedBit) != 0));
        }).ToArray());
        // R5755-2: a ring enters the game empty: two in containers and three inventory sources; no ring of the data holds a key and no script makes a ring or a key.
        CollectionAssert.AreEqual(new[] { 13081 }, ringPrototypes);
        Assert.AreEqual(0, ringPrototypeKeys);
        Assert.AreEqual(2, rings.Count);
        Assert.IsTrue(rings.All(r => r.EndsWith("parent=2 keys=0", StringComparison.Ordinal)));
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, ringSets);
        Assert.AreEqual(0, keySets.Count + creates.Count);
    }
}
