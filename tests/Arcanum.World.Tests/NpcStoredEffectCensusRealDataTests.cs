using System.Globalization;
using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Messages;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Tests.Shared;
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

    /// <summary>ARC-COMBAT-5408: the placed NPCs of the same data (2026-12-23) with at least one combat skill level their stored list changes, unharmed.</summary>
    private const int SkillChanged = 457;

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

    /// <summary>ARC-COMBAT-5408: the placed NPCs whose six combat skill levels their stored list changes, and the changes by skill (level before and after). Numbers only.</summary>
    [TestMethod, TestCategory("RealData")] // one placed NPC gives no combat values (refused)
    public void The_combat_skills_the_stored_effects_change_are_counted()
    {
        var root = Environment.GetEnvironmentVariable("DAT_ROOT");
        if (string.IsNullOrWhiteSpace(root)) Assert.Inconclusive("DAT_ROOT is required.");
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        MesFile? Table(string path, ContentLoadPhase phase) => ContentPhase.Candidate(stack.Resolve(path), phase) is { } winner ? MesFile.Parse(stack.Read(winner).Bytes!).File : null;
        var effects = Table("rules/effect.mes", ContentLoadPhase.GameStart)!;
        var module = Table("rules/gameeffect.mes", ContentLoadPhase.ModuleLoaded);
        var rules = new Dictionary<int, EffectRule?>();
        using var session = ConversationSessionFixture.Create(1);
        AreaSpellCasterHost.AttachNpcEffectRules(session, number => rules.TryGetValue(number, out var known) ? known : rules[number] = EffectRules.ReadLoaded(effects, module, number));
        int npcs = 0, refused = 0, changed = 0;
        var otherwise = new List<string>();
        var bySkill = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var byPrototype = new SortedDictionary<int, int>();
        var byMap = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var map in catalog.Maps)
        {
            var objects = catalog.ReadMobiles(map).Objects.ToList();
            foreach (var coordinate in map.SectorFiles)
                if (catalog.ReadSector(map, coordinate).Sector is { ObjectIssue: null } sector) objects.AddRange(sector.Objects); else refused++;
            foreach (var npc in objects.Where(o => o.Type == NpcType))
            {
                npcs++;
                if (CombatFieldReader.Read(Effective(npc, npc.PrototypeNumber is { } number ? catalog.ReadPrototype(number).Prototype : null)).Fields is not { } fields) { refused++; continue; }
                if (SessionCritterCombat.FromWorn("oid:census", fields, []).Combat is not { } build) { refused++; continue; }
                var (before, after) = (Levels(build), Levels(session.WithNpcEffects(build)));
                // ARC-COMBAT-5703: the skills of the NPC's sheet and of the AI's checks are the fight's.
                if (AreaAdvancement.Npc(session, "oid:census", fields, number => rules.TryGetValue(number, out var known) ? known : rules[number] = EffectRules.ReadLoaded(effects, module, number)) is { } sheet)
                {
                    var (skills, state) = (session.QueryNpcSkills(sheet.Loaded, sheet.Modifiers), session.QueryLife(build.Target).View!.Record.State);
                    foreach (var skill in Enum.GetValues<CombatSkill>())
                        if (session.Levelled(build).SkillValues(skill, state) is var fight && fight != (skills[Arcanum.Simulation.Skills.SkillRules.Of(skill)].Level, skills[Arcanum.Simulation.Skills.SkillRules.Of(skill)].Training))
                            otherwise.Add($"{fields.Object.Prototype} {skill} fight {fight} sheet {skills[Arcanum.Simulation.Skills.SkillRules.Of(skill)]}");
                }
                if (before.SequenceEqual(after)) continue;
                changed++;
                byPrototype[fields.Object.Prototype] = byPrototype.GetValueOrDefault(fields.Object.Prototype) + 1;
                byMap[map.Name] = byMap.GetValueOrDefault(map.Name) + 1;
                for (var i = 0; i < before.Length; i++)
                    if (before[i] != after[i]) { var key = $"{Skills[i]} {before[i]}->{after[i]}"; bySkill[key] = bySkill.GetValueOrDefault(key) + 1; }
            }
        }
        Console.WriteLine($"ARC-COMBAT-5408 npcs={npcs} refused={refused} changed={changed} prototypes={byPrototype.Count}");
        foreach (var pair in bySkill) Console.WriteLine($"ARC-COMBAT-5408 {pair.Key} x{pair.Value}");
        Console.WriteLine("ARC-COMBAT-5408 prototypes " + string.Join(' ', byPrototype.Select(p => $"{p.Key}x{p.Value}")));
        Console.WriteLine("ARC-COMBAT-5408 maps " + string.Join(' ', byMap.Select(p => $"{p.Key}x{p.Value}")));
        Assert.AreEqual((Placed, 1, SkillChanged), (npcs, refused, changed), "the installed data's NPCs whose combat skills their stored effects change");
        Assert.AreEqual(0, otherwise.Count, "ARC-COMBAT-5703: another skill on the sheet than in the fight: " + string.Join("; ", otherwise.Distinct().Take(20)));
    }

    private static readonly string[] Skills = ["bow", "melee", "throwing", "firearms", "dodge", "backstab"];

    // The object with its own fields over its prototype's, as the field reader takes an Area object.
    private static AreaObjectRecord Effective(WorldObject npc, WorldObject? prototype)
    {
        var fields = new Dictionary<int, WorldFieldValue>(prototype?.Fields ?? new Dictionary<int, WorldFieldValue>());
        foreach (var (slot, value) in npc.Fields) fields[slot] = value;
        return new AreaObjectRecord(default, 0, npc.Type, npc.PrototypeNumber ?? 0, "", "", "", "", AreaScope.Core, null, null, null, Arcanum.Data.Area.AreaDisposition.BodyEligibleConditionally, [], [.. fields.Select(f => new AreaFieldValue(f.Key, (AreaPresence)((int)f.Value.Presence + 1),
            AreaValueOrigin.Instance, f.Value.Number, [.. f.Value.Elements.Select(e => new AreaSparseElement(e.Key, e.Words))], null))], true, true, true);
    }

    private static int[] Levels(SessionCritterCombat npc)
    {
        var state = LifeState.Unharmed;
        int Of(CombatSkill skill) => npc.SkillValues(skill, state).Level;
        var body = npc.Combatant(LifeRules.Evaluate(state, npc.Facts), state, CombatAnomalyProfile.Steamwoven);
        return [Of(CombatSkill.Bow), Of(CombatSkill.Melee), Of(CombatSkill.Throwing), Of(CombatSkill.Firearms), body.DodgeLevel, body.BackstabLevel];
    }
}
