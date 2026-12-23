using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Reputations;
using Arcanum.Data.Scripts;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-AI-5461 opt-in census (DAT_ROOT = the game folder): the installed reputations that grant a faction, the NPCs of those factions and the dialogs and scripts that give or take the reputation. Numbers only.</summary>
[TestClass]
public sealed class ReputationFactionCensusRealDataTests
{
    private const int NpcType = 16, NpcFlagsSlot = 69, FactionSlot = 81, SetFaction = ScrCatalogue.Action.SetFaction;
    private const uint KillOnSight = 0x100;

    [TestMethod, TestCategory("RealData")]
    public void The_reputations_that_grant_a_faction_and_its_npcs_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var granting = ReputationTable.Load(stack).Table!.Records.Where(record => record.Factions.Any(faction => faction != 0)).ToArray();

        var prototypes = new Dictionary<int, WorldObject?>();
        long Value(WorldObject item, int slot)
        {
            if (item.Fields.TryGetValue(slot, out var own)) return own.Number ?? 0;
            if (item.PrototypeNumber is not { } number) return 0;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return prototype?.Fields.GetValueOrDefault(slot)?.Number ?? 0;
        }

        var placed = new List<(string Map, int Faction, bool Kos)>();
        var maps = 0;
        foreach (var map in catalog.Maps)
        {
            maps++;
            foreach (var npc in catalog.ReadMobiles(map).Objects.Where(item => item.Type == NpcType))
                placed.Add((map.Name, (int)Value(npc, FactionSlot), ((uint)Value(npc, NpcFlagsSlot) & KillOnSight) != 0));
        }

        var dialogs = stack.Keys("dlg/").Select(key => (Key: key, Text: Encoding.Latin1.GetString(stack.Read(stack.Resolve(key).Candidates[0]).Bytes!.ToArray()))).ToArray();
        var content = ScriptContent.Over(stack);
        var scripts = stack.Keys("scr/").Select(key => Regex.Match(key, @"^scr/(\d{5})")).Where(match => match.Success).Select(match => int.Parse(match.Groups[1].Value)).Distinct()
            .Select(number => (Number: number, content.Script(number).Program)).Where(script => script.Program is not null).ToArray();
        int Scripts(int action, int reputation) => scripts.Count(script => script.Program!.Lines.SelectMany(line => new[] { line.OnTrue, line.OnFalse })
            .Any(end => end.Type == action && end.Values.Contains(reputation)));

        var kinds = catalog.PrototypeNumbers.Select(number => catalog.ReadPrototype(number).Prototype).Where(item => item?.Type == NpcType).Select(item => (int)(item!.Fields.GetValueOrDefault(FactionSlot)?.Number ?? 0)).ToArray();
        var rows = new List<string>();
        foreach (var record in granting)
        {
            var factions = record.Factions.Where(faction => faction != 0).ToArray();
            var npcs = placed.Where(npc => factions.Contains(npc.Faction)).ToArray();
            int Dialogs(string sign) => dialogs.Count(dialog => Regex.IsMatch(dialog.Text, $@"[{{,]\s*rp\s*{sign}{record.Number}\s*[,}}]", RegexOptions.IgnoreCase));
            rows.Add($"{record.Number}: factions={string.Join("+", factions)} npcs={npcs.Length} kos={npcs.Count(npc => npc.Kos)} maps={npcs.Select(npc => npc.Map).Distinct().Count()} prototypes={kinds.Count(factions.Contains)} " +
                $"dialogs={Dialogs("")}/{Dialogs("-")} scripts={Scripts(ScrCatalogue.Action.AddReputation, record.Number)}/{Scripts(ScrCatalogue.Action.RemoveReputation, record.Number)} set-faction={factions.Sum(faction => Scripts(SetFaction, faction))}");
            Console.WriteLine($"ARC-AI-5461 {rows[^1]} where={string.Join(";", npcs.GroupBy(npc => npc.Map).Select(group => $"{group.Key}:{group.Count()}({group.Count(npc => npc.Kos)})"))}");
        }
        Console.WriteLine($"ARC-AI-5461 maps={maps} npcs={placed.Count} with-faction={placed.Count(npc => npc.Faction != 0)}");
        CollectionAssert.AreEqual(new[]
        {
            "1024: factions=7 npcs=2 kos=2 maps=1 prototypes=0 dialogs=1/0 scripts=0/0 set-faction=1",
            "1068: factions=51 npcs=1 kos=0 maps=1 prototypes=3 dialogs=2/0 scripts=0/3 set-faction=0",
            "1070: factions=53 npcs=3 kos=3 maps=1 prototypes=0 dialogs=0/0 scripts=1/0 set-faction=0",
            "1071: factions=54 npcs=0 kos=0 maps=0 prototypes=1 dialogs=1/0 scripts=0/0 set-faction=0",
            "1073: factions=51 npcs=1 kos=0 maps=1 prototypes=3 dialogs=1/0 scripts=0/0 set-faction=0",
        }, rows, string.Join(" | ", rows));
        Assert.AreEqual(81, maps);
    }
}
