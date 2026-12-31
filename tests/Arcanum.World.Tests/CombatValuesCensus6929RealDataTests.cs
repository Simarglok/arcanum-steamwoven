using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Equipment;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// Opt-in census (DAT_ROOT = the game folder; ARC-AI-6929): the NPCs of every installed map, the world map included, whose combat values do not build from their data and the items they wear in it, with the reason, and those that store negative hit point or
/// fatigue points. Prints maps, cells, prototypes and numbers, no original text.
/// </summary>
[TestClass]
public sealed class CombatValuesCensus6929RealDataTests
{
    private const int LocationSlot = 1;

    [TestMethod, TestCategory("RealData")]
    public void The_npcs_without_combat_values_are_listed_with_the_reason()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int? number)
        {
            if (number is not { } known) return null;
            if (!prototypes.TryGetValue(known, out var prototype)) prototypes[known] = prototype = catalog.ReadPrototype(known).Prototype;
            return prototype;
        }

        CombatFields? Fields(WorldObject item, int index) => Prototype(item.PrototypeNumber) is { } prototype ? CombatFieldReader.Read(InstalledCompanions.Effective(item, prototype, index)).Fields : null;

        int maps = 0, npcs = 0;
        List<string> none = [], negative = [];
        foreach (var map in catalog.Maps)
        {
            var mobiles = catalog.ReadMobiles(map).Objects;
            maps++;
            // What an NPC holds is its own list; an item that only names it as its parent is not in it.
            var facts = WholeMapMobileRows.Read(catalog, map);
            Assert.IsTrue(facts.Ready, map.Name + ": " + facts.Detail);
            var held = facts.Facts.ToDictionary(fact => fact.Entity, fact => fact.Held);
            var items = mobiles.Select((item, index) => (Item: item, Index: index)).Where(o => o.Item.Type is >= 5 and <= 14 && o.Item.OwnIdSha256 is not null).ToDictionary(o => "oid:" + o.Item.OwnIdSha256);
            for (var index = 0; index < mobiles.Count; index++)
            {
                var npc = mobiles[index];
                if (npc.Type != CombatFieldReader.NpcType) continue;
                npcs++;
                var at = npc.Fields.GetValueOrDefault(LocationSlot)?.Number ?? 0;
                var who = $"{map.Name} prototype={npc.PrototypeNumber} at={at & uint.MaxValue},{at >> 32}";
                if (Fields(npc, index) is not { } fields) { none.Add($"{who} reason=no-fields"); continue; }
                var entity = "oid:" + npc.OwnIdSha256;
                var carried = held[entity].Where(items.ContainsKey).Select(item => Fields(items[item].Item, items[item].Index)).OfType<CombatFields>().ToArray();
                var build = SessionCritterCombat.From(entity, fields, carried);
                if (build.Combat is not { } values)
                {
                    // The wear slots its items name, with their types and prototypes: two in one slot, or one that no such slot takes.
                    var worn = carried.Where(item => Enum.IsDefined((EquipmentSlot)item.Item!.InventoryLocation))
                        .OrderBy(item => item.Item!.InventoryLocation).Select(item => $"{(EquipmentSlot)item.Item!.InventoryLocation}:{(SessionItemType)item.Object.Type}:{item.Object.Prototype}");
                    none.Add($"{who} reason={build.Failure} worn={string.Join(',', worn)}");
                    continue;
                }
                var (hitPoints, fatigue) = (fields.Object.HitPoints, fields.Critter!.FatiguePoints);
                if (hitPoints >= 0 && fatigue >= 0) continue;
                negative.Add($"{who} points={hitPoints}/{fatigue} adjustment={fields.Object.HitPointAdjustment}/{fields.Critter.FatigueAdjustment} damage={fields.Object.HitPointDamage}/{fields.Critter.FatigueDamage} " +
                    $"maximum={LifeRules.MaxHitPoints(values.Facts, 0)}/{LifeRules.MaxFatigue(values.Facts)} off={(fields.Object.Flags & 0x2) != 0}");
            }
        }
        foreach (var line in negative) Console.WriteLine("ARC-AI-6929 negative " + line);
        foreach (var line in none) Console.WriteLine("ARC-AI-6929 none " + line);
        Console.WriteLine($"ARC-AI-6929 maps={maps} npcs={npcs} negative={negative.Count} none={none.Count}");
        Assert.AreEqual((81, 3792, 1), (maps, npcs, negative.Count));
        Assert.IsTrue(negative[0].Contains("prototype=17240 ", StringComparison.Ordinal), negative[0]);
        Assert.AreEqual(0, none.Count, string.Join('\n', none));
    }
}
