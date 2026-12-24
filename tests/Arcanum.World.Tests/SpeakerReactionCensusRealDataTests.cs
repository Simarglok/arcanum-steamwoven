using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Content;
using Arcanum.Data;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Reaction;
using Arcanum.Simulation.Sound;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-5567 opt-in census (DAT_ROOT = an installed game folder with data/proto): the placed NPCs with a dialog script whose own reaction facts differ from the human of base 50 every talk used before,
/// and what comes out another way for a new hero (human, reaction modifier 0, no reputation) that they have not met. A gate counts when the start value passes it one way and not the other. Numbers only.
/// </summary>
[TestClass]
public sealed class SpeakerReactionCensusRealDataTests
{
    private const int NpcType = 16, DescriptionSlot = 22, ScriptsSlot = 31, CritterFlagsSlot = 36, StatSlot = 38, NpcFlagsSlot = 69, ReactionBaseSlot = 84, RaceStat = 27, DialogPoint = 9;
    private const uint Aloof = 0x20000;

    private sealed record Speaker(string Map, int Name, int Script, ReactionNpcFacts Facts);
    private sealed record Talk(int[] Gates, bool Barters, bool Accepts);

    [TestMethod, TestCategory("RealData")]
    public void The_speakers_whose_own_facts_change_a_talk_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var content = ScriptContent.Over(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldFieldValue? Field(WorldObject item, int slot)
        {
            if (item.Fields.TryGetValue(slot, out var own)) return own;
            if (item.PrototypeNumber is not { } number) return null;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return (prototype ?? throw new AssertFailedException($"prototype {number} is missing: DAT_ROOT needs data/proto")).Fields.GetValueOrDefault(slot);
        }
        int Value(WorldObject item, int slot) => unchecked((int)(Field(item, slot)?.Number ?? 0));
        var speakers = catalog.Maps.SelectMany(map => catalog.ReadMobiles(map).Objects.Where(item => item.Type == NpcType)
            .Select(npc => new Speaker(map.Name, Value(npc, DescriptionSlot), (int)(Field(npc, ScriptsSlot)?.Elements.FirstOrDefault(element => element.Key == DialogPoint)?.Words[2] ?? 0),
                new(Value(npc, ReactionBaseSlot), (CharacterRace)(int)(Field(npc, StatSlot)?.Elements.FirstOrDefault(element => element.Key == RaceStat)?.Words[0] ?? 0),
                    ((uint)Value(npc, NpcFlagsSlot) & Aloof) != 0, SoundCueRules.IsMonstrous((uint)Value(npc, CritterFlagsSlot)))))).Where(speaker => speaker.Script > 0).ToArray();

        static string Text(DlgField field) => Encoding.Latin1.GetString([.. field.Bytes]);
        var talks = speakers.Select(speaker => speaker.Script).Distinct().ToDictionary(script => script, script =>
        {
            var records = content.Dialog(script).Document?.Records ?? [];
            return new Talk([.. records.SelectMany(record => Regex.Matches(Text(record.Condition), @"(?:^|,)\s*re\s*([+-]?\d+)", RegexOptions.IgnoreCase)).Select(match => int.Parse(match.Groups[1].Value)).Distinct().Order()],
                records.Any(record => Regex.IsMatch(Text(record.Text), @"^\s*b:", RegexOptions.IgnoreCase)),
                records.Any(record => Regex.IsMatch(Text(record.Action), @"(?:^|,)\s*qu\s*\d+\s+2\b", RegexOptions.IgnoreCase)));
        });
        var human = new ReactionNpcFacts(50, CharacterRace.Human, false, false);
        var hero = new ReactionPcFacts(CharacterRace.Human, 0, 0, [], [], [], false);
        int Of(ReactionNpcFacts facts) => ReactionRules.Effective(facts.BaseReaction, facts, hero);
        static bool Passes(int gate, int reaction) => gate >= 0 ? reaction >= gate : reaction <= -gate;
        var before = Of(human);
        var differ = speakers.Where(speaker => speaker.Facts != human).ToArray();
        var moved = differ.Select(speaker => (Speaker: speaker, Now: Of(speaker.Facts), Talk: talks[speaker.Script])).ToArray();
        var gates = moved.Where(move => move.Talk.Gates.Any(gate => Passes(gate, before) != Passes(gate, move.Now))).ToArray();
        var greeting = moved.Where(move => ReactionRules.Category(before) != ReactionRules.Category(move.Now)).ToArray();
        var price = moved.Where(move => move.Talk.Barters && TradeRules.ReactionScale(before, 1000) != TradeRules.ReactionScale(move.Now, 1000)).ToArray();
        var quest = moved.Where(move => move.Talk.Accepts && (before < ReactionRules.AcceptedQuestReaction) != (move.Now < ReactionRules.AcceptedQuestReaction)).ToArray();
        foreach (var group in gates.GroupBy(move => (move.Speaker.Script, move.Now)).OrderBy(group => group.Key))
        {
            var one = group.First();
            Console.WriteLine($"ARC-AI-5567 gate script={one.Speaker.Script} names={string.Join(",", group.Select(move => move.Speaker.Name).Distinct())} maps={string.Join(";", group.Select(move => move.Speaker.Map).Distinct())} npcs={group.Count()} " +
                $"base={one.Speaker.Facts.BaseReaction} race={one.Speaker.Facts.Race} aloof={one.Speaker.Facts.Aloof} monstrous={one.Speaker.Facts.Monstrous} reaction={before}->{one.Now} " +
                $"opened={string.Join(",", one.Talk.Gates.Where(gate => !Passes(gate, before) && Passes(gate, one.Now)))} closed={string.Join(",", one.Talk.Gates.Where(gate => Passes(gate, before) && !Passes(gate, one.Now)))}");
        }
        foreach (var move in quest.DistinctBy(move => (move.Speaker.Script, move.Now)))
            Console.WriteLine($"ARC-AI-5567 quest script={move.Speaker.Script} name={move.Speaker.Name} map={move.Speaker.Map} reaction={before}->{move.Now}");
        foreach (var values in differ.GroupBy(speaker => (speaker.Facts.BaseReaction, speaker.Facts.Race, speaker.Facts.Aloof, speaker.Facts.Monstrous)).OrderByDescending(group => group.Count()).Take(12))
            Console.WriteLine($"ARC-AI-5567 facts {values.Key} npcs={values.Count()} reaction={Of(values.First().Facts)}");
        Console.WriteLine($"ARC-AI-5567 differ-by base={differ.Count(s => s.Facts.BaseReaction != 50)} race={differ.Count(s => s.Facts.Race != CharacterRace.Human)} aloof={differ.Count(s => s.Facts.Aloof)} monstrous={differ.Count(s => s.Facts.Monstrous)}");
        Assert.AreEqual("speakers=820 differ=380 moved=123 gates=21 greeting=74 price=27 quest=15", $"speakers={speakers.Length} differ={differ.Length} moved={moved.Count(move => move.Now != before)} gates={gates.Length} greeting={greeting.Length} price={price.Length} quest={quest.Length}");
    }
}
