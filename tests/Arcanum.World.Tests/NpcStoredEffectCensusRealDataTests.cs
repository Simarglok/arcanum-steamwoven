using System.Globalization;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-WORLD-5360 opt-in (<c>DAT_ROOT</c>, the game folder): which NPC prototypes and placed NPCs store an effect list (slots 46 and 47), and what the named effects change. Numbers only.
/// </summary>
[TestClass]
public sealed class NpcStoredEffectCensusRealDataTests
{
    /// <summary>The pinned result of the installed 1.0.7.4 data (2026-12-23): NPC prototypes, those with a list, placed NPC rows of all 81 maps, those with a list of their own or their prototype's, and those of which at least one effect changes something.</summary>
    private const int Prototypes = 497, PrototypesWithList = 255, Placed = 3792, PlacedWithList = 1939, PlacedChanged = 1278;

    private const int NpcType = 16, EffectSlot = 46, CauseSlot = 47;

    [TestMethod, TestCategory("RealData")]
    public void The_stored_effects_of_the_installed_npcs_are_counted()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        MesFile? Table(string path, ContentLoadPhase phase) => ContentPhase.Candidate(stack.Resolve(path), phase) is { } winner ? MesFile.Parse(stack.Read(winner).Bytes!).File : null;
        var effects = Table("rules/effect.mes", ContentLoadPhase.GameStart)!;
        var module = Table("rules/gameeffect.mes", ContentLoadPhase.ModuleLoaded);

        static string List(WorldFieldValue? field) => field is { Presence: WorldFieldPresence.Array }
            ? string.Join(",", field.Elements.OrderBy(e => e.Key).Select(e => string.Join("/", e.Words))) : "";
        bool Changes(WorldFieldValue? numbers) => numbers!.Elements.Any(e => EffectRules.ReadLoaded(effects, module, (int)e.Words[0]) is { Changes.Count: > 0 });
        int prototypesChanged = 0, placedChanged = 0;
        var lists = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var named = new SortedSet<int>();
        void Note(string where, WorldFieldValue? numbers, WorldFieldValue? causes)
        {
            var key = $"{where} effects=[{List(numbers)}] causes=[{List(causes)}]";
            lists[key] = lists.GetValueOrDefault(key) + 1;
            foreach (var element in numbers!.Elements) named.Add((int)element.Words[0]);
        }
        static WorldFieldValue? Own(WorldObject? item, int slot) => item is not null && item.Fields.TryGetValue(slot, out var value) ? value : null;
        static bool Holds(WorldFieldValue? field) => field is { Presence: WorldFieldPresence.Array, Elements.Count: > 0 };

        int prototypes = 0, prototypesWith = 0;
        foreach (var number in ContentPrototypes.Open(stack).Numbers)
        {
            if (catalog.ReadPrototype(number).Prototype is not { Type: NpcType } prototype) continue;
            prototypes++;
            if (Holds(Own(prototype, EffectSlot))) { prototypesWith++; if (Changes(Own(prototype, EffectSlot))) prototypesChanged++; Note($"prototype {number}", Own(prototype, EffectSlot), Own(prototype, CauseSlot)); }
        }

        int placed = 0, own = 0, effective = 0, refused = 0, maps = 0;
        foreach (var map in catalog.Maps)
        {
            maps++;
            var objects = catalog.ReadMobiles(map).Objects.ToList();
            foreach (var coordinate in map.SectorFiles)
                if (catalog.ReadSector(map, coordinate).Sector is { ObjectIssue: null } sector) objects.AddRange(sector.Objects); else refused++;
            foreach (var npc in objects.Where(o => o.Type == NpcType))
            {
                placed++;
                var mine = Own(npc, EffectSlot);
                if (Holds(mine)) own++;
                var prototype = npc.PrototypeNumber is { } number ? catalog.ReadPrototype(number).Prototype : null;
                var numbers = mine ?? Own(prototype, EffectSlot);
                if (!Holds(numbers)) continue;
                effective++;
                if (Changes(numbers)) placedChanged++;
                Note($"placed map={map.Name} proto={npc.PrototypeNumber}", numbers, Own(npc, CauseSlot) ?? Own(prototype, CauseSlot));
            }
        }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"ARC-WORLD-5360 npc-prototypes={prototypes} with-effects={prototypesWith} maps={maps} refused-sectors={refused} placed={placed} own-list={own} effective-list={effective} changed-prototypes={prototypesChanged} changed-placed={placedChanged}"));
        foreach (var pair in lists) Console.WriteLine($"ARC-WORLD-5360 {pair.Key} x{pair.Value}");
        foreach (var number in named)
            Console.WriteLine($"ARC-WORLD-5360 effect {number}: {string.Join("; ", (EffectRules.ReadLoaded(effects, module, number)?.Changes ?? []).Select(c => $"{c.Kind} {c.Attribute} {c.Operator} {c.Value}"))}");
        Assert.AreEqual((Prototypes, PrototypesWithList, PrototypesWithList, Placed, PlacedWithList, PlacedChanged, 0), (prototypes, prototypesWith, prototypesChanged, placed, effective, placedChanged, refused), "the installed data's stored NPC effects changed");
    }
}
