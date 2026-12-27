using System.Globalization;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (<c>DAT_ROOT</c>, ledger R6293-4, ARC-RENDER-6293): the placed sceneries of every installed map that respawn after a break (scenery flag 0x20), carry a light and can be damaged.
/// <c>ARC_RESPAWN_LIGHT_REPORT</c>, when set, names a text file the rows are written to.
/// </summary>
[TestClass]
public sealed class RespawningSceneryLightCensusRealDataTests
{
    private const int LocationSlot = 1, FirstLightArtSlot = 13, ObjectFlagsSlot = 18, NameSlot = 21, PointsSlot = 26, AdjustmentSlot = 27, TypeFlagsSlot = 36, RespawnSlot = 38, Scenery = 3;

    [TestMethod, TestCategory("RealData")]
    public void The_installed_lit_sceneries_with_a_respawn_are_known()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldFieldValue? Field(WorldObject placed, int slot)
        {
            if (placed.Fields.TryGetValue(slot, out var own)) return own;
            if (placed.PrototypeNumber is not { } number) return null;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return prototype?.Fields.GetValueOrDefault(slot);
        }
        uint Word(WorldObject placed, int slot) => unchecked((uint)(Field(placed, slot)?.Number ?? 0));
        var rows = new List<string>();
        var (night, nightByDay) = (0, 0);
        var delays = new SortedDictionary<int, int>();
        var containers = new List<string>();
        var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var map in catalog.Maps)
            foreach (var o in map.SectorFiles.SelectMany(s => catalog.ReadSector(map, s).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects))
            {
                if (o.Type is not (1 or 2 or Scenery or 17) || !o.Fields.ContainsKey(LocationSlot)) continue;
                var (art, flags, own) = (Word(o, FirstLightArtSlot), Word(o, ObjectFlagsSlot), Word(o, TypeFlagsSlot));
                if (art is 0 or uint.MaxValue) continue;
                var (respawns, open) = (o.Type == Scenery && (own & 0x20) != 0, (flags & 0x400000) == 0);
                var key = $"type {o.Type} respawns {respawns} damageable {open} night {o.Type == Scenery && (own & 0x4) != 0} off {(flags & 2) != 0} light stored off {(Word(o, 12) & 1) != 0}";
                kinds[key] = kinds.GetValueOrDefault(key) + 1;
                if (o.Type != Scenery && open) containers.Add($"type {o.Type} {map.Name} {Field(o, LocationSlot)!.Number!.Value & 0xFFFFFFFF},{Field(o, LocationSlot)!.Number!.Value >> 32} proto {o.PrototypeNumber}");
                if (!respawns || !open) continue;
                var delay = (int)Word(o, RespawnSlot);
                delays[delay] = delays.GetValueOrDefault(delay) + 1;
                // The field below 0 counts game minutes, 0 is one day: a whole number of days brings a lamp broken at night back at night.
                if ((own & 0x4) != 0) { night++; if (delay > 0 || delay % 1440 != 0) nightByDay++; }
                var at = Field(o, LocationSlot)!.Number!.Value;
                rows.Add(string.Create(CultureInfo.InvariantCulture, $"{map.Name}\t{at & 0xFFFFFFFF},{at >> 32}\tproto {o.PrototypeNumber}\tname {Word(o, NameSlot)}\tlight {art:X8}\tflags {flags:X}\tscenery {own:X}\tpoints {(int)Word(o, PointsSlot)}+{(int)Word(o, AdjustmentSlot)}\trespawn {(int)Word(o, RespawnSlot)}"));
            }
        rows.Sort(StringComparer.Ordinal);
        if (Environment.GetEnvironmentVariable("ARC_RESPAWN_LIGHT_REPORT") is { Length: > 0 } output) File.WriteAllLines(output, kinds.Select(k => $"{k.Key}: {k.Value}").Concat(containers).Concat(rows));
        Assert.AreEqual((2295, 482, 0, 1), (rows.Count, night, nightByDay, containers.Count), "lit sceneries that respawn and can be damaged; night scenery among them; of these with a respawn time of no whole days; lit doors, containers and traps that can be damaged");
        CollectionAssert.AreEqual(new[] { (-5760, 531), (-2880, 797), (0, 886), (10, 81) }, delays.Select(d => (d.Key, d.Value)).ToArray(), "respawn fields: minutes below 0, seconds above, one day at 0");
    }
}
