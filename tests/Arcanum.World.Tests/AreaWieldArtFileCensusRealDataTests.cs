using Arcanum.Data.Area;
using Arcanum.Data.Characters;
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

    /// <summary>The installed prototypes, art files and inventory sources, and the counts of refused pairs.</summary>
    private sealed class Census : IDisposable
    {
        internal readonly ContentStack Stack;
        internal readonly ContentPrototypes Files;
        internal readonly SortedDictionary<int, CombatFields> Prototypes = [];
        internal readonly SortedDictionary<string, int> Own = new(StringComparer.Ordinal), Any = new(StringComparer.Ordinal);
        internal readonly List<string> Changed = [];
        private readonly AreaBarterData _data;
        private readonly MesFile _monsters, _uniques;
        internal readonly AreaCritterArtFiles Art;
        internal readonly List<Gear> All = [];
        private int _npcs;

        internal Census(string root)
        {
            Stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
            Files = ContentPrototypes.Open(Stack);
            foreach (var key in Stack.Keys("proto/"))
                if (key.Length > 12 && int.TryParse(key.AsSpan(6, 6), out var number) && CombatFieldReader.ReadPrototype(Files.Read, number).Fields is { } read) Prototypes[number] = read;
            _data = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;
            MesFile Names(string path) => MesFile.Parse(Stack.Read(Stack.Resolve(path).Candidates[0]).Bytes!).File!;
            _monsters = Names("art/monster/monster.mes"); _uniques = Names("art/unique_npc/unique_npc.mes");
            Art = new(Name, path => Stack.Resolve(path).Winner is not null);
            foreach (var (number, fields) in Prototypes) if (Make(number, fields) is { } gear) All.Add(gear);
            Assert.AreEqual(328, All.Count, "the installed weapons, shields and body armours changed");
        }

        public void Dispose() => Stack.Dispose();

        private string? Name(AreaMappingRole role, int number) =>
            (role == AreaMappingRole.MonsterNames ? _monsters : _uniques).Find(number) is { } m ? System.Text.Encoding.ASCII.GetString(m.Bytes.Span) : null;

        internal static Gear? Make(int prototype, CombatFields? fields)
        {
            if (fields?.Item is null || !Enum.IsDefined((SessionItemType)fields.Object.Type)) return null;
            var facts = SessionEquipmentFacts.Wearable(new((SessionItemType)fields.Object.Type, prototype, fields.Object.Name, fields.Object.Description), fields);
            if (facts is null || EquipmentRules.WearSlot(facts.Item) is not { } slot || !EquipmentRules.NeedsArtCheck(facts.Item, slot)) return null;
            return new(prototype, facts, slot, BodyArmorArtRules.ItemArmor(facts.UseArt));
        }

        internal List<(string From, Gear Gear)> Source(int source) => source == 0 ? [] :
            (Arcanum.Data.Characters.InventorySourceRules.Read(_data.Sources, _data.Buy, source, _data.Existing.Contains).Set?.Items ?? [])
            .Select(i => Prototypes.TryGetValue(i.BasicPrototype + 20, out var f) ? Make(i.BasicPrototype + 20, f) : null).OfType<Gear>().Select(g => ("source", g)).ToList();

        /// <summary>Counts the pairs the art check refuses: what the NPC has (its map data's list, its inventory source's lines) alone, and its weapons with its shields when each passes alone; for a critter body also every installed item (a
        /// hero can give a follower any).</summary>
        internal void Check(uint art, CharacterRace race, CharacterGender gender, IReadOnlyList<(string From, Gear Gear)> held)
        {
            _npcs++;
            var wearer = new EquipmentWearer { Race = race, Gender = gender };
            var body = (art >> 28) switch
            {
                2 => $"critter {(art >> 24) & 7}{(((art >> 27) & 1) == 0 ? "F" : "M")}",
                12 => $"monster {Name(AreaMappingRole.MonsterNames, (int)((art >> 23) & 31))}",
                13 => $"unique {Name(AreaMappingRole.UniqueNpcNames, (int)((art >> 20) & 255))}",
                var other => $"class {other}",
            };
            bool Wears(Gear g, Gear? with)
            {
                var worn = with is null ? new Dictionary<EquipmentSlot, EquipmentItem>() : new() { [with.Slot] = with.Facts.Item };
                return EquipmentRules.CheckWear(g.Facts.Item, g.Slot, wearer, worn) == EquipmentRefusal.None;
            }
            bool Holds(Gear g, Gear? with) =>
                AreaRestockHost.ArtHolds(g.Slot, g.Facts, with is null ? new Dictionary<EquipmentSlot, SessionWearableItem>() : new() { [with.Slot] = with.Facts }, art, art, Art.Exists);
            void Count(SortedDictionary<string, int> counts, string key) => counts[key] = counts.GetValueOrDefault(key) + 1;
            foreach (var (from, g) in held)
                if (Wears(g, null) && !Holds(g, null)) Count(Own, $"{from} {body} {g.Slot} {g.Part}");
            if (art >> 28 == 2)
                foreach (var g in All)
                    if (Wears(g, null) && !Holds(g, null)) Count(Any, $"{body} {g.Slot} {g.Part}");
            foreach (var weapon in held.Select(h => h.Gear).Where(g => g.Slot == EquipmentSlot.Weapon && Wears(g, null) && Holds(g, null)).DistinctBy(g => g.Prototype))
                foreach (var shield in held.Select(h => h.Gear).Where(g => g.Slot == EquipmentSlot.Shield && Wears(g, weapon)).DistinctBy(g => g.Prototype))
                    if (!Holds(shield, weapon)) Count(Own, $"with weapon {body} {shield.Slot} beside {weapon.Part}");
        }

        internal void Expect(string what, SortedDictionary<string, int> counts, int npcs, params string[] expected)
        {
            var lines = counts.Select(pair => $"{pair.Key}: {pair.Value}").ToArray();
            Console.WriteLine($"ARC-RENDER-5131 {what} npcs={_npcs}\n  " + string.Join("\n  ", lines));
            if (npcs != _npcs || !expected.SequenceEqual(lines)) Changed.Add(what);
        }

        internal void Verify() => Assert.AreEqual(0, Changed.Count, "the census changed: update ledger BA6 and WA8: " + string.Join(", ", Changed));

        internal void Reset() { Own.Clear(); Any.Clear(); _npcs = 0; }
    }

    private static string Root()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        return root!;
    }

    /// <summary>Opt-in (DAT_ROOT = the game folder): the main map's own NPC mobiles and the NPC prototypes.</summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Main_map_npcs_and_created_critters_against_the_items_they_can_wield()
    {
        const int artField = 0, parentField = 37, statField = 38, useArtField = 44, sourceField = 57;
        using var census = new Census(Root());
        var catalog = WorldCatalog.Open(census.Stack);
        var mobiles = catalog.ReadMobiles(catalog.Find("arcanum1-024-fixed")!).Objects;
        var held = mobiles.Where(o => o.Fields.GetValueOrDefault(parentField)?.Fingerprint is not null).ToLookup(o => o.Fields[parentField].Fingerprint!);
        foreach (var npc in mobiles.Where(o => o.Type == 16))
        {
            if (npc.PrototypeNumber is not { } number || !census.Prototypes.TryGetValue(number, out var f) || f.Critter is not { } critter) continue;
            int Stat(int index) => npc.Fields.GetValueOrDefault(statField)?.Elements.FirstOrDefault(e => e.Key == index) is { } own ? (int)own.Words[0] : critter.BaseStats[index];
            var items = held[npc.OwnIdSha256].Select(item =>
            {
                if (item.PrototypeNumber is not { } p || !census.Prototypes.TryGetValue(p, out var fields) || Census.Make(p, fields) is not { } gear) return null;
                var use = item.Fields.GetValueOrDefault(useArtField)?.Number is { } own ? unchecked((uint)own) : gear.Facts.UseArt;
                return gear with { Facts = gear.Facts with { UseArt = use }, Part = BodyArmorArtRules.ItemArmor(use) };
            }).OfType<Gear>().Select(g => ("map", g)).ToList();
            items.AddRange(census.Source((int)(npc.Fields.GetValueOrDefault(sourceField)?.Number ?? critter.InventorySource)));
            census.Check(npc.Fields.GetValueOrDefault(artField)?.Number is { } art ? unchecked((uint)art) : f.Object.CurrentArt, (CharacterRace)Stat(27), (CharacterGender)Stat(26), items);
        }
        census.Expect("main map own", census.Own, 1556,
            "map unique efmvg Shield 0: 1", "map unique ghfcd Weapon 13: 1", "map unique hmfc2 Weapon 13: 1", "map unique hmmbs Shield 0: 2", "map unique hmmbs Weapon 3: 2",
            "map unique hmmbs Weapon 4: 1", "map unique hmmgb Weapon 2: 2", "map unique hmmtn Weapon 4: 2", "map unique hmmtn Weapon 7: 3", "map unique hmmvg Armor 8: 1",
            "map unique hmmvg Weapon 6: 2", "map unique krguw Weapon 2: 1", "source monster ls1 Armor 2: 6", "source monster ls1 Armor 3: 6", "source monster ls1 Armor 5: 12",
            "source monster ls1 Armor 6: 6", "source monster ls1 Weapon 13: 6", "source monster ls1 Weapon 2: 9", "source monster ls1 Weapon 5: 6", "source monster ls1 Weapon 7: 6",
            "source unique hmmtn Weapon 4: 2", "source unique hmmtn Weapon 5: 2", "source unique krguw Weapon 2: 1");
        census.Expect("main map any", census.Any, 1556,
            "critter 3M Armor 3: 12", "critter 3M Armor 4: 5", "critter 3M Armor 5: 13", "critter 3M Armor 7: 4", "critter 3M Weapon 6: 800");
        census.Reset();
        foreach (var (p, f) in census.Prototypes)
        {
            if (f.Critter is null || f.Object.Type != 16) continue;
            // A created critter (oid:critter:n) has a row built from its prototype, so the host reads the prototype's art as field 1.
            var made = CreatedObjectRows.Critter(census.Files.Read, p, "oid:critter:1", 1, 1, 1);
            Assert.AreEqual(f.Object.CurrentArt, unchecked((uint)made.Row!.EffectiveFields.First(field => field.Slot == 0).Number!.Value), $"prototype {p}");
            census.Check(f.Object.CurrentArt, (CharacterRace)f.Critter.BaseStats[27], (CharacterGender)f.Critter.BaseStats[26], census.Source(f.Critter.InventorySource));
        }
        census.Expect("created critters own", census.Own, 497, "source monster ls1 Weapon 2: 2", "source unique krguw Weapon 2: 3", "source unique krguw Weapon 8: 1");
        census.Verify();
    }

    /// <summary>ARC-RENDER-5417, opt-in (DAT_ROOT = the game folder): the bodies the hero can have (the new-character screen's races and genders) against every installed weapon, shield and body armour the wear rules let them
    /// wear, in each body armour they can dress in; then what a new character's clothes and the pre-made heroes' starts become.</summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_hero_s_bodies_against_the_installed_items()
    {
        var root = Root();
        using var census = new Census(root);
        var refused = new SortedDictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        var clothes = new List<string>();
        foreach (var race in Enum.GetValues<CharacterRace>())
            foreach (var gender in new[] { CharacterGender.Male, CharacterGender.Female })
            {
                if (!CharacterCreationRules.Allows(race, gender)) continue;
                using var hero = Hero(race, gender);
                var check = AreaHeroWearArt.Wield(hero, census.Art.Exists);
                var wearer = new EquipmentWearer { Race = race, Gender = gender };
                bool Wears(Gear g, Gear? with = null) => EquipmentRules.CheckWear(g.Facts.Item, g.Slot, wearer, with is null ? new Dictionary<EquipmentSlot, EquipmentItem>() : new() { [with.Slot] = with.Facts.Item }) == EquipmentRefusal.None;
                bool Holds(Gear g, params Gear?[] worn) => check(g.Slot, g.Facts, worn.OfType<Gear>().ToDictionary(w => w.Slot, w => w.Facts));
                void Refuse(string what, Gear g)
                {
                    var key = $"{race} {gender} {what}";
                    if (!refused.TryGetValue(key, out var set)) refused[key] = set = [];
                    set.Add(g.Prototype);
                }
                var armours = census.All.Where(g => g.Slot == EquipmentSlot.Armor && Wears(g)).ToArray();
                foreach (var g in armours) if (!Holds(g)) Refuse($"Armor {g.Part}", g);
                // One armour of each part that can be worn, and none.
                var dressed = armours.Where(g => Holds(g)).DistinctBy(g => g.Part).OrderBy(g => g.Part).Cast<Gear?>().Prepend(null).ToArray();
                var shield = census.All.First(g => g.Slot == EquipmentSlot.Shield);
                foreach (var armour in dressed)
                    foreach (var g in census.All.Where(g => g.Slot != EquipmentSlot.Armor && Wears(g)))
                    {
                        var part = armour is null ? "bare" : armour.Part.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        if (!Holds(g, armour)) Refuse($"{g.Slot} {g.Part} in {part}", g);
                        else if (g.Slot == EquipmentSlot.Weapon && Wears(g, shield) && !Holds(g, armour, shield)) Refuse($"{g.Slot} {g.Part} with a shield in {part}", g);
                    }
                var suit = OpeningKitRules.Clothes(gender, EquipmentRules.ArmorSize(race))!.Value;
                var made = census.All.Single(g => g.Prototype == suit + 20);
                if (!Wears(made) || !Holds(made)) clothes.Add($"{race} {gender} {suit}");
            }
        // First observation 2026-12-24 (installed 1.0.7.4 data): one weapon part for one body, whatever it wears; every other body holds all of its items, a shield beside each weapon included.
        int[] weapons = [6053, 6064, 6069, 6100, 6101, 6102, 6103, 6104, 6105, 6106, 6107, 6108, 6135, 6136, 6138, 6193];
        foreach (var (key, items) in refused) Console.WriteLine($"ARC-RENDER-5417 {key}: {string.Join(",", items)}");
        CollectionAssert.AreEqual(new[] { "1", "2", "6", "8", "bare" }.Select(part => "HalfOgre Male Weapon 6 in " + part).ToArray(), refused.Keys.ToArray());
        Assert.IsTrue(refused.Values.All(items => items.SequenceEqual(weapons)));
        Assert.AreEqual(0, clothes.Count, "every race keeps its clothes: " + string.Join("; ", clothes));

        var module = Path.Combine(root, "modules", "Arcanum.dat");
        foreach (var premade in AreaStartingHero.Premade)
        {
            var load = AreaStartingHero.Load(module, premade);
            string Start(Func<uint, bool>? exists)
            {
                using var owner = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1, load, artExists: exists).Owner!;
                return string.Join(",", owner.QueryEquipment().Worn.Select(worn => $"{worn.Slot} {owner.QueryHeroKit().First(item => item.Entity == worn.Entity).Kind.Prototype}"));
            }
            var start = Start(census.Art.Exists);
            Assert.AreEqual(Start(null), start, premade.Name + ": the start is the one without the test");
            if (premade.Name == "half-ogre-male") Assert.AreEqual("Weapon 6049,Armor 8089,Boots 8188", start);
        }
        // The one background whose items hold a refused weapon, and whether the new-character screen offers it to a half-ogre man.
        var table = AreaStartingHero.Load(module, AreaStartingHero.NewCharacter).Backgrounds!;
        var given = Enumerable.Range(0, table.Count).Where(number => table.Block(number).Block is { } block && block.Items.Any(item => weapons.Contains(item + 20))).ToArray();
        CollectionAssert.AreEqual(new[] { 71 }, given);
        Assert.IsFalse(table.Allows(71, (int)CharacterRace.HalfOgre, BackgroundTable.MaleGender), "the new-character screen offers it to a half-ogre man");
    }

    private static GameSessionOwner Hero(CharacterRace race, CharacterGender gender)
    {
        var definition = new SessionHeroDefinition(16089, race, gender, [8, 8, 8, 8, 8, 8, 8, 8, 0, 0], 1, 0, 0, null, null, 385, []);
        return AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), 1,
            new AreaHeroLoad(AreaHeroStatus.Ready, AreaStartingHero.Find("half-elf-male")!, definition, 2352, 0, null, "synthetic")).Owner!;
    }

    /// <summary>Opt-in (DAT_ROOT = the game folder): the NPCs of every whole map.</summary>
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void Interior_npcs_against_the_items_they_can_wield()
    {
        var root = Root();
        using var census = new Census(root);
        foreach (var map in WorldCatalog.Open(census.Stack).Maps.Where(m => m.Name != "arcanum1-024-fixed"))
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
                        if (inventory.TryGetItem(index, out var item) && CombatFieldReader.Read(objects[item.Key]).Fields is { } f && Census.Make(f.Object.Prototype, f) is { } g) held.Add(("map", g));
                held.AddRange(census.Source(fields.Critter.InventorySource));
                census.Check(fields.Object.CurrentArt, (CharacterRace)fields.Critter.BaseStats[27], (CharacterGender)fields.Critter.BaseStats[26], held);
            }
        }
        // First observation 2026-12-23 (installed 1.0.7.4 data).
        census.Expect("map npcs own", census.Own, 2236,
            "map class 4 Weapon 3: 1", "map monster ls1 Weapon 2: 10", "map monster ls1 Weapon 7: 2", "map monster pha Weapon 4: 2", "map monster pha Weapon 5: 1",
            "map unique effvg Weapon 13: 1", "map unique efmvg Armor 2: 2", "map unique efmvg Armor 3: 1", "map unique efmvg Shield 0: 1", "map unique efmvg Weapon 2: 1",
            "map unique efmvg Weapon 7: 1", "map unique hmmgb Armor 8: 1", "map unique hmmki Weapon 2: 1", "map unique krguw Weapon 2: 60", "map unique krguw Weapon 8: 1",
            "source monster ls1 Weapon 2: 30", "source unique krguw Weapon 2: 16", "source unique krguw Weapon 8: 1");
        census.Expect("map npcs any", census.Any, 2236, "critter 3F Armor 1: 5", "critter 3F Armor 2: 10", "critter 3F Armor 8: 4", "critter 3F Weapon 6: 16", "critter 3M Weapon 6: 224");
        census.Verify();
    }
}
