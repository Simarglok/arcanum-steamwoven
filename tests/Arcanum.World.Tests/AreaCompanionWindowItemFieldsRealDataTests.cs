using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Arcanum.Data;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-SCRIPT-4151 census (<c>DAT_ROOT</c>; ledger CW8): for every NPC of the main map a dialog can join, the combat fields of each item its own window lists
/// (its object row's) against the fields of its prototype, which the combat host read before the window was searched. Only counts are printed.</summary>
[TestClass]
public sealed class AreaCompanionWindowItemFieldsRealDataTests
{
    private const int ScriptsField = 31, LocationField = 1, FirstWorn = 1000, WornSlots = 9;

    [TestMethod, TestCategory("RealData")]
    public void The_items_of_the_joinable_main_map_npcs_read_from_their_rows_and_from_their_prototypes_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var join = new Regex(@"[{,]\s*jo\s*\d", RegexOptions.IgnoreCase);
        var joining = new HashSet<int>();
        foreach (var key in stack.Keys("dlg/"))
            if (join.IsMatch(Encoding.Latin1.GetString(stack.Read(stack.Resolve(key).Candidates[0]).Bytes!.ToArray())) && int.TryParse(key.AsSpan(4, 5), out var number)) joining.Add(number);
        var main = catalog.Maps.Single(map => map.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
        var placed = main.SectorFiles.SelectMany(c => catalog.ReadSector(main, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(main).Objects).ToArray();
        var cells = new SortedDictionary<int, CellCoord>();
        foreach (var obj in placed)
            if (obj.Fields.TryGetValue(ScriptsField, out var scripts) && obj.Fields.TryGetValue(LocationField, out var location) && location.Number is { } packed
                && scripts.Elements.FirstOrDefault(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && joining.Contains((int)e.Words[2])) is { } dialog)
                cells[(int)dialog.Words[2]] = new((int)(packed & 0xFFFFFFFF), (int)(packed >> 32));
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var barter = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;
        static string Of(CombatFields? fields) => fields is null ? "none" : JsonSerializer.Serialize(fields with { Origin = default! });
        int npcs = 0, items = 0, worn = 0, differ = 0, wornDiffer = 0, noPrototype = 0, refused = 0;
        var parts = new SortedSet<string>(StringComparer.Ordinal);
        static string Part(CombatFields? f, string name) => JsonSerializer.Serialize(f is null ? "null" : typeof(CombatFields).GetProperty(name)!.GetValue(f));
        foreach (var (dialog, cell) in cells)
        {
            var load = new AreaMapRecords(launch, near: _ => cell).Load(1, CancellationToken.None);
            if (load.Map is not { } window) { refused++; continue; }
            var holder = window.Seed.Holders.FirstOrDefault(h => window.Row(h.Entity) is { Type: 16 } row && row.WorldX == cell.X && row.WorldY == cell.Y);
            if (holder is null) continue;
            npcs++;
            foreach (var entity in holder.Items)
            {
                var item = window.Seed.Items.Single(listed => listed.Entity == entity);
                var own = CombatFieldReader.Read(window.Row(entity)!).Fields;
                var prototype = barter.Prototype(item.Facts.Kind.Prototype);
                var isWorn = item.Facts.InventoryLocation is >= FirstWorn and < FirstWorn + WornSlots;
                items++; if (isWorn) worn++;
                if (prototype is null) { noPrototype++; continue; }
                if (Of(own) == Of(prototype)) continue;
                differ++; if (isWorn) wornDiffer++;
                foreach (var part in new[] { "Object", "Item", "Weapon", "Ammo", "Armor", "Generic", "Critter", "Npc", "Written" })
                    if (Part(own, part) != Part(prototype, part)) parts.Add(part);
            }
        }
        Console.WriteLine($"ARC-SCRIPT-4151 joinable={npcs} items={items} worn={worn} differ={differ} wornDiffer={wornDiffer} noPrototype={noPrototype} refused={refused} differing-parts={string.Join(",", parts)}");
        Assert.AreEqual(17, npcs);
        Assert.AreEqual(0, refused, "every joinable NPC's window reads a view (ARC-DATA-3761; before it four were refused)");
        Assert.AreEqual((42, 21, 0), (items, worn, noPrototype));
        Assert.AreEqual((42, 21), (differ, wornDiffer), "every listed item's own row differs from its prototype's fields");
    }
}
