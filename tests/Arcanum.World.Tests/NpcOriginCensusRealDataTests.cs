using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-AI-5474 opt-in census (DAT_ROOT = the game folder): the installed NPCs with an origin, the guards among them and the maps where a guard has a neighbour of its own origin but not of its faction. Numbers only.</summary>
[TestClass]
public sealed class NpcOriginCensusRealDataTests
{
    private const int NpcType = 16, LocationSlot = 1, OriginSlot = 80, FactionSlot = 81, SocialClassSlot = 85, GuardClass = 5;
    private const string MainMap = "arcanum1-024-fixed";

    [TestMethod, TestCategory("RealData")]
    public void The_npcs_with_an_origin_and_their_guards_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        int Value(WorldObject item, int slot)
        {
            if (item.Fields.TryGetValue(slot, out var own)) return (int)(own.Number ?? 0);
            if (item.PrototypeNumber is not { } number) return 0;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return (int)(prototype?.Fields.GetValueOrDefault(slot)?.Number ?? 0);
        }

        // The nearest world area of a main-map NPC (its location packs x in the low half, y in the high half); another map has its own name.
        var areas = WorldAreaTable.Open(stack).Table!.Areas;
        string Place(string map, WorldObject npc)
        {
            if (map != MainMap || npc.Fields.GetValueOrDefault(LocationSlot)?.Number is not { } at) return map;
            long x = at & uint.MaxValue, y = at >> 32;
            return areas.Where(area => area.Name.Length > 0 && area.Index != 0).MinBy(area => Math.Max(Math.Abs(area.Location.X - x), Math.Abs(area.Location.Y - y)))!.Name;
        }

        var placed = catalog.Maps.SelectMany(map => catalog.ReadMobiles(map).Objects.Where(item => item.Type == NpcType)
            .Select(npc => (Map: Place(map.Name, npc), Origin: Value(npc, OriginSlot), Faction: Value(npc, FactionSlot), Guard: Value(npc, SocialClassSlot) == GuardClass))).ToArray();
        var reached = 0;
        foreach (var group in placed.Where(npc => npc.Origin != 0).GroupBy(npc => (npc.Map, npc.Origin)).OrderBy(group => group.Key.Map, StringComparer.Ordinal).ThenBy(group => group.Key.Origin))
        {
            var npcs = group.ToArray();
            // A guard whose origin adds something: a neighbour of the origin that its faction does not already make it protect.
            var guards = npcs.Count(guard => guard.Guard && npcs.Any(npc => npc.Faction == 0 || npc.Faction != guard.Faction) && npcs.Length > 1);
            reached += guards;
            Console.WriteLine($"ARC-AI-5474 map={group.Key.Map} origin={group.Key.Origin} npcs={npcs.Length} guards={npcs.Count(npc => npc.Guard)} reached={guards}");
        }
        var writes = stack.Keys("dlg/").Select(key => (Key: key, Count: Regex.Matches(Encoding.Latin1.GetString(stack.Read(stack.Resolve(key).Candidates[0]).Bytes!.ToArray()), @"[{,]\s*or\s*\d+\s*[,}]", RegexOptions.IgnoreCase).Count))
            .Where(dialog => dialog.Count > 0).ToArray();
        Console.WriteLine($"ARC-AI-5474 dialogs={string.Join(";", writes.Select(dialog => $"{dialog.Key}:{dialog.Count}"))}");
        var totals = $"npcs={placed.Length} with-origin={placed.Count(npc => npc.Origin != 0)} origins={placed.Select(npc => npc.Origin).Where(origin => origin != 0).Distinct().Count()} " +
            $"guards={placed.Count(npc => npc.Guard)} guards-with-origin={placed.Count(npc => npc.Guard && npc.Origin != 0)} reached={reached} dialog-writes={writes.Sum(dialog => dialog.Count)}";
        Console.WriteLine($"ARC-AI-5474 {totals}");
        Assert.AreEqual("npcs=3792 with-origin=796 origins=20 guards=349 guards-with-origin=302 reached=277 dialog-writes=4", totals);
    }
}
