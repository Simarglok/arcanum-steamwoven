using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-SCRIPT-6390 census (DAT_ROOT = the game folder): the placed NPCs of the installed maps that hold no dialog script and so became talk targets (<see cref="AreaGreeters"/>), by kind. Counts only; no game text.</summary>
[TestClass]
public sealed class GreeterCensusRealDataTests
{
    private const int ScriptsField = 31, CritterFlagsField = 36, StatsField = 38, NpcFlagsField = 69;
    private const uint GeneratorNpc = 0x80000;

    [TestMethod, TestCategory("RealData")]
    public void Placed_npcs_without_a_dialog_script_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldFieldValue? Field(WorldObject placed, int slot)
        {
            if (placed.Fields.TryGetValue(slot, out var own)) return own;
            if (placed.PrototypeNumber is not { } number) return null;
            if (!prototypes.TryGetValue(number, out var known)) known = prototypes[number] = catalog.ReadPrototype(number).Prototype;
            return known?.Fields.GetValueOrDefault(slot);
        }
        int npcs = 0, generators = 0, dialog = 0, greeters = 0;
        var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var map in catalog.Maps)
            foreach (var placed in map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects))
            {
                if (placed.Type != 16) continue;
                npcs++;
                if ((unchecked((uint)(Field(placed, NpcFlagsField)?.Number ?? 0)) & GeneratorNpc) != 0) { generators++; continue; }
                if ((Field(placed, ScriptsField)?.Elements ?? []).Any(e => e.Key == ScrPoint.Dialog && e.Words.Count == 3 && e.Words[2] is > 0 and <= ScrCatalogue.MaxScriptNumber)) { dialog++; continue; }
                greeters++;
                var flags = unchecked((uint)(Field(placed, CritterFlagsField)?.Number ?? 0));
                var kind = (flags & 0x8) != 0 ? "animal" : (flags & 0x8000) != 0 ? "monster" : (flags & 0x4) != 0 ? "undead" : (flags & 0x20000000) != 0 ? "mechanical" : "people";
                var dumb = (Field(placed, StatsField)?.Elements ?? []).FirstOrDefault(e => e.Key == 4)?.Words is [var intelligence, ..] && unchecked((int)intelligence) <= 4;
                var key = kind + (dumb ? " dumb" : "");
                kinds[key] = kinds.GetValueOrDefault(key) + 1;
            }
        Console.WriteLine($"ARC-SCRIPT-6390 npcs={npcs} generators={generators} dialog={dialog} greeters={greeters} " + string.Join(", ", kinds.Select(k => $"{k.Key}={k.Value}")));
        // The record of 2026-12-27: 3792 placed NPCs on the maps, 27 monster generators, 808 with a dialog script; the other 2957 are talk targets under Original, and all but the 940 animals under Steamwoven.
        Assert.AreEqual((3792, 27, 808, 2957), (npcs, generators, dialog, greeters));
        Assert.AreEqual("animal=385, animal dumb=555, mechanical=22, monster=566, monster dumb=944, people=449, undead=36", string.Join(", ", kinds.Select(k => $"{k.Key}={k.Value}")));
    }
}
