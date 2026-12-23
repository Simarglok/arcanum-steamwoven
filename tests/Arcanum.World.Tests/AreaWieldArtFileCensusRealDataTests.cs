using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Inventory;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Data.Objects;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-RENDER-5131 (ledger BA6, WA8): the installed NPCs, and the NPC prototypes a created critter is built from, against the weapons, shields and body armours they can wield: the pairs the art check refuses.</summary>
[TestClass]
public sealed class AreaWieldArtFileCensusRealDataTests
{
    private sealed record Gear(int Prototype, SessionWearableItem Facts, EquipmentSlot Slot, int Part);

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Installed_npc_arts_against_the_items_they_can_wield()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var files = ContentPrototypes.Open(stack);
        var fieldsOf = new SortedDictionary<int, CombatFields>();
        foreach (var key in stack.Keys("proto/"))
            if (key.Length > 12 && int.TryParse(key.AsSpan(6, 6), out var number) && CombatFieldReader.ReadPrototype(files.Read, number).Fields is { } read) fieldsOf[number] = read;
        var data = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;
        MesFile Names(string path) => MesFile.Parse(stack.Read(stack.Resolve(path).Candidates[0]).Bytes!).File!;
        var monsters = Names("art/monster/monster.mes"); var uniques = Names("art/unique_npc/unique_npc.mes");
        string? Name(AreaMappingRole role, int number) => (role == AreaMappingRole.MonsterNames ? monsters : uniques).Find(number) is { } m ? System.Text.Encoding.ASCII.GetString(m.Bytes.Span) : null;
        var artFiles = new AreaCritterArtFiles(Name, path => stack.Resolve(path).Winner is not null);
        Gear? Make(int prototype, CombatFields? fields)
        {
            if (fields?.Item is null || !Enum.IsDefined((SessionItemType)fields.Object.Type)) return null;
            var facts = SessionEquipmentFacts.Wearable(new((SessionItemType)fields.Object.Type, prototype, fields.Object.Name, fields.Object.Description), fields);
            if (facts is null || EquipmentRules.WearSlot(facts.Item) is not { } slot || !EquipmentRules.NeedsArtCheck(facts.Item, slot)) return null;
            return new(prototype, facts, slot, BodyArmorArtRules.ItemArmor(facts.UseArt));
        }
        var all = new List<Gear>();
        foreach (var (p, f) in fieldsOf) if (Make(p, f) is { } g) all.Add(g);
        Assert.AreEqual(328, all.Count, "the installed weapons, shields and body armours changed");
        // Pairs an NPC has (its map data's list, its inventory source's lines) by body and part; and every other installed item (a hero can give a follower any), by the critter bodies only.
        var own = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var any = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var npcs = 0;
        var bare = new Dictionary<EquipmentSlot, SessionWearableItem>();
        void Check(uint art, CombatFields fields, IReadOnlyList<(string From, Gear Gear)> held)
        {
            npcs++;
            var wearer = new EquipmentWearer { Race = (CharacterRace)fields.Critter!.BaseStats[27], Gender = (CharacterGender)fields.Critter.BaseStats[26] };
            var body = (art >> 28) switch
            {
                2 => $"critter {(art >> 24) & 7}{((art >> 27) & 1) switch { 0 => "F", _ => "M" }}",
                12 => $"monster {Name(AreaMappingRole.MonsterNames, (int)((art >> 23) & 31))}",
                13 => $"unique {Name(AreaMappingRole.UniqueNpcNames, (int)((art >> 20) & 255))}",
                var other => $"class {other}",
            };
            foreach (var (from, g) in held.Concat(art >> 28 == 2 ? all.Select(g => ("any", g)) : []))
            {
                if (EquipmentRules.CheckWear(g.Facts.Item, g.Slot, wearer, new Dictionary<EquipmentSlot, EquipmentItem>()) != EquipmentRefusal.None) continue;
                if (AreaRestockHost.ArtHolds(g.Slot, g.Facts, bare, art, art, artFiles.Exists)) continue;
                var counts = from == "any" ? any : own;
                var key = $"{(from == "any" ? "" : from + " ")}{body} {g.Slot} {g.Part}";
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }
        var changed = new List<string>();
        void Expect(string what, SortedDictionary<string, int> counts, params string[] expected)
        {
            var lines = counts.Select(pair => $"{pair.Key}: {pair.Value}").ToArray();
            Console.WriteLine($"ARC-RENDER-5131 {what} npcs={npcs}\n  " + string.Join("\n  ", lines));
            if (!expected.SequenceEqual(lines)) changed.Add(what);
        }
        List<(string, Gear)> Source(int source) => source == 0 ? [] : (Arcanum.Data.Characters.InventorySourceRules.Read(data.Sources, data.Buy, source, data.Existing.Contains).Set?.Items ?? [])
            .Select(i => fieldsOf.TryGetValue(i.BasicPrototype + 20, out var f) ? Make(i.BasicPrototype + 20, f) : null).OfType<Gear>().Select(g => ("source", g)).ToList();
        foreach (var map in WorldCatalog.Open(stack).Maps.Where(m => m.Name != "arcanum1-024-fixed"))
        {
            AreaSnapshot snapshot;
            try { snapshot = InteriorLoads.Load(root, map.Name)!.Snapshot; }
            catch (Exception error) when (error is InvalidOperationException or AreaException) { continue; }
            var inventory = AreaInventoryReader.Read(snapshot).Inventory!;
            var objects = snapshot.Objects.ToDictionary(row => row.Key);
            foreach (var row in snapshot.Objects.Where(row => row.Type == 16))
            {
                if (CombatFieldReader.Read(row).Fields is not { Critter: not null } fields) continue;
                var held = new List<(string, Gear)>();
                if (inventory.TryGetHolder(row.Key.SourceIndex, out var holder))
                    foreach (var index in holder.Items)
                        if (inventory.TryGetItem(index, out var item) && CombatFieldReader.Read(objects[item.Key]).Fields is { } f && Make(f.Object.Prototype, f) is { } g) held.Add(("map", g));
                held.AddRange(Source(fields.Critter.InventorySource));
                Check(fields.Object.CurrentArt, fields, held);
            }
        }
        // First observation 2026-12-23 (installed 1.0.7.4 data).
        Expect("map npcs own", own,
            "map class 4 Weapon 3: 1", "map monster ls1 Weapon 2: 10", "map monster ls1 Weapon 7: 2", "map monster pha Weapon 4: 2", "map monster pha Weapon 5: 1",
            "map unique effvg Weapon 13: 1", "map unique efmvg Armor 2: 2", "map unique efmvg Armor 3: 1", "map unique efmvg Shield 0: 1", "map unique efmvg Weapon 2: 1",
            "map unique efmvg Weapon 7: 1", "map unique hmmgb Armor 8: 1", "map unique hmmki Weapon 2: 1", "map unique krguw Weapon 2: 60", "map unique krguw Weapon 8: 1",
            "source monster ls1 Weapon 2: 30", "source unique krguw Weapon 2: 16", "source unique krguw Weapon 8: 1");
        Expect("map npcs any", any, "critter 3F Armor 1: 5", "critter 3F Armor 2: 10", "critter 3F Armor 8: 4", "critter 3F Weapon 6: 16", "critter 3M Weapon 6: 224");
        own.Clear(); any.Clear(); npcs = 0;
        foreach (var (p, f) in fieldsOf)
        {
            if (f.Critter is null || f.Object.Type != 16) continue;
            // A created critter (oid:critter:n) has a row built from its prototype, so the host reads the prototype's art as field 1.
            var made = CreatedObjectRows.Critter(files.Read, p, "oid:critter:1", 1, 1, 1);
            Assert.AreEqual(f.Object.CurrentArt, unchecked((uint)made.Row!.EffectiveFields.First(field => field.Slot == 0).Number!.Value), $"prototype {p}");
            Check(f.Object.CurrentArt, f, Source(f.Critter.InventorySource));
        }
        Expect("created critters own", own, "source monster ls1 Weapon 2: 2", "source unique krguw Weapon 2: 3", "source unique krguw Weapon 8: 1");
        Assert.AreEqual(0, changed.Count, "the census changed: update ledger BA6 and WA8: " + string.Join(", ", changed));
    }
}
