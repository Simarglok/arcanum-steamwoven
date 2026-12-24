using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Reaction;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>ARC-AI-5477 opt-in census (DAT_ROOT = the game folder): the installed placed NPCs that own a script with a dialog action and are kill-on-sight toward a new hero of alignment 0, no reputation and no reaction modifier, of any
/// of the eight player races (the start's hostile answer, 0x412FD0 → 0x4AE120, ledger DR2), by the stored fields; the will-KOS script (point 22) is named, not run. Numbers only.</summary>
[TestClass]
public sealed class DialogStartHostileCensusRealDataTests
{
    private const int NpcType = 16, ScriptsSlot = 31, WillKosPoint = 22;
    private const uint KillOnSight = 0x100, KosOverride = 0x800, Aloof = 0x20000, Generator = 0x80000;

    [TestMethod, TestCategory("RealData")]
    public void The_speakers_hostile_at_the_start_of_a_talk_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        using var content = ScriptContent.Over(stack);
        var catalog = WorldCatalog.Open(stack);
        var parameters = AiParameterTable.Open(stack).Table!;
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldFieldValue? Field(WorldObject placed, int slot)
        {
            if (placed.Fields.TryGetValue(slot, out var own)) return own;
            if (placed.PrototypeNumber is not { } number) return null;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return prototype?.Fields.GetValueOrDefault(slot);
        }
        int Number(WorldObject placed, int slot) => unchecked((int)(Field(placed, slot)?.Number ?? 0));
        int Stat(WorldObject placed, int stat) => (Field(placed, 38)?.Elements ?? []).Where(e => e.Key == stat).Select(e => unchecked((int)e.Words[0])).FirstOrDefault();
        var talks = new Dictionary<int, bool>();
        bool Talks(int script) => talks.TryGetValue(script, out var known) ? known : talks[script] = content.Script(script).Program is { } program
            && program.Lines.SelectMany(line => new[] { line.OnTrue, line.OnFalse }).Any(end => end.Type == ScrCatalogue.Action.Dialog);

        var speakers = 0;
        var hostile = new List<string>();
        foreach (var map in catalog.Maps)
            foreach (var npc in catalog.ReadMobiles(map).Objects.Where(item => item.Type == NpcType))
            {
                var scripts = (Field(npc, ScriptsSlot)?.Elements ?? []).Where(e => e.Words.Count == 3 && e.Words[2] is > 0 and <= ScrCatalogue.MaxScriptNumber).ToDictionary(e => (int)e.Key, e => (int)e.Words[2]);
                if (scripts.Where(script => Talks(script.Value)).ToArray() is not { Length: > 0 } talking) continue;
                speakers++;
                var flags = unchecked((uint)Number(npc, 69));
                var row = parameters.Lookup(Number(npc, 71)).Row;
                var race = (CharacterRace)Stat(npc, 27);
                var plain = (flags & Aloof) != 0 || !CharacterStatRules.IsDefined(race);
                int Reaction(CharacterRace pc) => Number(npc, 84) + (plain ? 0 : ReactionRules.RaceReaction(race, pc));
                var reasons = new List<string>();
                if ((flags & (KillOnSight | KosOverride)) == KillOnSight) reasons.Add($"faction{Number(npc, 81)}");
                if (row is not null && Enumerable.Range(0, ReactionRules.PcRaceCount).Where(pc => Reaction((CharacterRace)pc) <= row.HostileReaction).ToArray() is { Length: > 0 } disliked) reasons.Add($"reaction of races {string.Join("/", disliked)}");
                if (row is not null && Math.Abs((long)Stat(npc, AreaCompanionData.AlignmentStat)) >= row.HostileAlignmentGap) reasons.Add($"alignment{Stat(npc, AreaCompanionData.AlignmentStat)}");
                if (reasons.Count == 0) continue;
                hostile.Add($"{map.Name} p{npc.PrototypeNumber} talk={string.Join(",", talking.OrderBy(script => script.Key).Select(script => $"{script.Key}:{script.Value}"))} " +
                    $"why={string.Join("+", reasons)} will-kos={(scripts.TryGetValue(WillKosPoint, out var veto) ? veto : 0)}{((flags & Generator) != 0 ? " generator" : "")}");
            }
        foreach (var group in hostile.GroupBy(row => row).OrderBy(group => group.Key, StringComparer.Ordinal)) Console.WriteLine($"ARC-AI-5477 {group.Count()}x {group.Key}");
        Console.WriteLine($"ARC-AI-5477 speakers={speakers} hostile={hostile.Count}");
        Assert.AreEqual((719, 19), (speakers, hostile.Count));
    }
}
