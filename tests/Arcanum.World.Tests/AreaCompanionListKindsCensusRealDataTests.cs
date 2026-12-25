using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-WORLD-5752 census (DAT_ROOT = the game folder, ledger CC6): the kinds of the items the map data puts into the lists of the placed NPCs, those a dialog can join apart, which the decay of a body away from its
/// home map lays on the ground. Counts only.</summary>
[TestClass]
public sealed class AreaCompanionListKindsCensusRealDataTests
{
    private const int NpcType = 16, FirstItem = 5, LastItem = 14, ScriptsField = 31, ItemParent = 37, LightArtField = 13;

    [TestMethod, TestCategory("RealData")]
    public void The_kinds_of_the_items_npcs_hold_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var join = new Regex(@"[{,]\s*jo\s*\d", RegexOptions.IgnoreCase);
        var joining = new HashSet<int>();
        foreach (var key in stack.Keys("dlg/"))
            if (join.IsMatch(Encoding.Latin1.GetString(stack.Read(stack.Resolve(key).Candidates[0]).Bytes!.ToArray())) && int.TryParse(key.AsSpan(4, 5), out var number)) joining.Add(number);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number) => prototypes.TryGetValue(number, out var known) ? known : prototypes[number] = catalog.ReadPrototype(number).Prototype;
        var all = new SortedDictionary<int, int>(); var joinable = new SortedDictionary<int, int>(); int npcs = 0, joined = 0, lit = 0, joinableLit = 0;
        foreach (var map in catalog.Maps)
        {
            var objects = map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects).ToArray();
            var holders = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var npc in objects.Where(o => o.Type == NpcType))
            {
                var field = npc.Fields.TryGetValue(ScriptsField, out var own) ? own : npc.PrototypeNumber is { } number ? Prototype(number)?.Fields.GetValueOrDefault(ScriptsField) : null;
                var joins = (field?.Elements ?? []).Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && joining.Contains((int)e.Words[2]));
                holders[npc.OwnIdSha256] = joins;
                npcs++; if (joins) joined++;
                // ARC-RENDER-5795: a saved primary light (art not -1), the NPC's own or its prototype's.
                var art = (npc.Fields.TryGetValue(LightArtField, out var ownArt) ? ownArt : npc.PrototypeNumber is { } proto ? Prototype(proto)?.Fields.GetValueOrDefault(LightArtField) : null)?.Number;
                if (art is { } saved && (uint)saved != uint.MaxValue) { lit++; if (joins) joinableLit++; }
            }
            foreach (var item in objects.Where(o => o.Type is >= FirstItem and <= LastItem))
                if (item.Fields.GetValueOrDefault(ItemParent)?.Fingerprint is { } parent && holders.TryGetValue(parent, out var joins))
                {
                    all[item.Type] = all.GetValueOrDefault(item.Type) + 1;
                    if (joins) joinable[item.Type] = joinable.GetValueOrDefault(item.Type) + 1;
                }
        }
        static string Line(SortedDictionary<int, int> kinds) => string.Join(" ", kinds.Select(pair => $"{pair.Key}:{pair.Value}"));
        Console.WriteLine($"ARC-WORLD-5752 npcs={npcs} [{Line(all)}] joinable={joined} [{Line(joinable)}] lit={lit} joinableLit={joinableLit}");
        // Two keys among the lists of the 31 joinable ones (weapon 5, ammunition 6, armour 7, key 11, written 13, generic 14), no gold (8) and nowhere a key ring (12).
        Assert.AreEqual((3792, 31, "5:15 6:6 7:33 11:2 13:4 14:7"), (npcs, joined, Line(joinable)));
        Assert.IsFalse(all.ContainsKey(12));
        // ARC-RENDER-5795: no NPC a dialog can join has a saved light; those that have one follow the hero only under a spell (Dominate Will).
        Assert.AreEqual((57, 0), (lit, joinableLit));
    }
}
