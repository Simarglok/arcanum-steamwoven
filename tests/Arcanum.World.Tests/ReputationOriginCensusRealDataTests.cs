using System.Text;
using System.Text.RegularExpressions;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Reputations;
using Arcanum.Data.Scripts;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Reaction;
using Arcanum.Simulation.Reputation;
using Arcanum.Simulation.Sound;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-AI-5475 opt-in census (DAT_ROOT = an installed game folder with data/proto): the installed reputations with an effect tied to an origin, the placed NPCs each reaches and those whose hostility reaction (0x4C0CE0)
/// that one reputation moves over parameter 10 of their AI row, for a human hero of reaction modifier 0 that no NPC has met. Numbers only.
/// </summary>
[TestClass]
public sealed class ReputationOriginCensusRealDataTests
{
    private const int NpcType = 16, DescriptionSlot = 22, ScriptsSlot = 31, CritterFlagsSlot = 36, StatSlot = 38, NpcFlagsSlot = 69, AiDataSlot = 71, OriginSlot = 80, FactionSlot = 81, ReactionBaseSlot = 84;
    private const int RaceStat = 27, DialogPoint = 9;
    private const uint Aloof = 0x20000;

    private sealed record Placed(string Map, int Name, int Origin, int Faction, bool Talks, ReactionNpcFacts Facts, int Hostile);

    [TestMethod, TestCategory("RealData")]
    public void The_reputations_tied_to_an_origin_and_the_npcs_they_turn_are_counted()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var reputations = AreaReputations.Catalog(ReputationTable.Load(stack).Table!)!;
        var parameters = AiParameterTable.Open(stack).Table!;
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldFieldValue? Field(WorldObject item, int slot)
        {
            if (item.Fields.TryGetValue(slot, out var own)) return own;
            if (item.PrototypeNumber is not { } number) return null;
            if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
            return (prototype ?? throw new AssertFailedException($"prototype {number} is missing: DAT_ROOT needs data/proto")).Fields.GetValueOrDefault(slot);
        }
        int Value(WorldObject item, int slot) => unchecked((int)(Field(item, slot)?.Number ?? 0));
        int Race(WorldObject item) => (int)(Field(item, StatSlot)?.Elements.FirstOrDefault(element => element.Key == RaceStat)?.Words[0] ?? 0);

        var placed = catalog.Maps.SelectMany(map => catalog.ReadMobiles(map).Objects.Where(item => item.Type == NpcType).Select(npc => new Placed(map.Name, Value(npc, DescriptionSlot),
            Value(npc, OriginSlot), Value(npc, FactionSlot), Field(npc, ScriptsSlot)?.Elements.Any(element => element.Key == DialogPoint) == true,
            new((int)Value(npc, ReactionBaseSlot), (CharacterRace)Race(npc), ((uint)Value(npc, NpcFlagsSlot) & Aloof) != 0, SoundCueRules.IsMonstrous((uint)Value(npc, CritterFlagsSlot))),
            parameters.Lookup(Value(npc, AiDataSlot)).Row!.HostileReaction))).ToArray();
        int Reaction(Placed npc, int[] held, int origin) => ReactionRules.Effective(npc.Facts.BaseReaction, npc.Facts,
            new(CharacterRace.Human, 0, (int)ReputationRules.ReactionSum(held, reputations, origin, npc.Faction), [], [], [], false), ReactionQuery.Hostility);
        var dialogs = stack.Keys("dlg/").Select(key => (Key: key, Text: Encoding.Latin1.GetString(stack.Read(stack.Resolve(key).Candidates[0]).Bytes!.ToArray()))).ToArray();
        var content = ScriptContent.Over(stack);
        var scripts = stack.Keys("scr/").Select(key => Regex.Match(key, @"^scr/(\d{5})")).Where(match => match.Success).Select(match => int.Parse(match.Groups[1].Value)).Distinct()
            .Select(number => (Number: number, content.Script(number).Program)).Where(script => script.Program is not null).ToArray();

        int effects = 0, reached = 0, turned = 0, calmed = 0, talking = 0;
        for (var number = 1000; number < 2000; number++)
        {
            if (reputations.Find(number) is not { } record || record.Effects.All(effect => effect.Origin == 0)) continue;
            var talks = dialogs.Where(dialog => Regex.IsMatch(dialog.Text, $@"[{{,]\s*rp\s*{number}\s*[,}}]", RegexOptions.IgnoreCase)).Select(dialog => dialog.Key).ToArray();
            var runs = scripts.Where(script => script.Program!.Lines.SelectMany(line => new[] { line.OnTrue, line.OnFalse })
                .Any(end => end.Type == ScrCatalogue.Action.AddReputation && end.Values.Contains(number))).Select(script => script.Number).ToArray();
            foreach (var effect in record.Effects.Where(effect => effect.Origin != 0))
            {
                effects++;
                var npcs = placed.Where(npc => npc.Origin == effect.Origin && (effect.Faction == 0 || effect.Faction == npc.Faction)).ToArray();
                reached += npcs.Length;
                // Before the reputation, with it as the AI read it (origin 0), with it now.
                var moves = npcs.Select(npc => (Npc: npc, None: Reaction(npc, [], npc.Origin) <= npc.Hostile, Old: Reaction(npc, [number], 0) <= npc.Hostile, New: Reaction(npc, [number], npc.Origin) <= npc.Hostile)).ToArray();
                var hostile = moves.Where(move => !move.Old && move.New).ToArray();
                turned += hostile.Length; calmed += moves.Count(move => move.Old && !move.New); talking += hostile.Count(move => move.Npc.Talks);
                Console.WriteLine($"ARC-AI-5475 {number} adjustment={effect.Adjustment} origin={effect.Origin} faction={effect.Faction} dialogs={talks.Length} scripts={runs.Length} npcs={npcs.Length} hostile-without={moves.Count(move => move.None)} " +
                    $"turned={hostile.Length} calmed={moves.Count(move => move.Old && !move.New)} where={string.Join(";", hostile.GroupBy(move => move.Npc.Map).Select(group => $"{group.Key}:{group.Count()}"))}");
            }
        }
        foreach (var origin in placed.Where(npc => npc.Origin != 0).GroupBy(npc => npc.Origin).OrderBy(group => group.Key))
            Console.WriteLine($"ARC-AI-5475 origin={origin.Key} npcs={origin.Count()} maps={string.Join(";", origin.GroupBy(npc => npc.Map).Select(group => $"{group.Key}:{group.Count()}"))} " +
                $"reaction={origin.Min(npc => Reaction(npc, [], 0))}..{origin.Max(npc => Reaction(npc, [], 0))} line={string.Join(",", origin.Select(npc => npc.Hostile).Distinct().Order())}");
        Assert.AreEqual("effects=46 reached=3194 turned=1209 calmed=0 talking=851", $"effects={effects} reached={reached} turned={turned} calmed={calmed} talking={talking}");
    }
}
