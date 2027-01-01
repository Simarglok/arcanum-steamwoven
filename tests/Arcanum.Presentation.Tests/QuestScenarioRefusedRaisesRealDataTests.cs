using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in scenario (<c>DAT_ROOT</c>, the game folder): whom the installed data lets nobody raise, by a flag of the NPC or by its raise script, and what the called spirit of each says. Script and line numbers only, never original text.
/// </summary>
[TestClass]
public sealed class QuestScenarioRefusedRaisesRealDataTests
{
    private const string Main = "Arcanum1-024-fixed";
    private const int ScriptsField = 31, CritterFlagsField = 36, NpcType = 16;
    private const long RefusesResurrect = 0x1000000, RefusesReanimate = 0x800000;

    /// <param name="spirit">The line of the spirit, 0: the general line of a script without the death speech flag.</param>
    [TestMethod, TestCategory("RealData")]
    [DataRow("qintarra", 1961, 1997, 1405, 80, QuestHeardKind.Window)]
    [DataRow(Main, 28388, 31169, 1921, 52, QuestHeardKind.Line)]
    [DataRow("pschuylers lev 3-fixed", 95, 74, 1054, 55, QuestHeardKind.Line)]
    [DataRow(Main, 32287, 62420, 2294, 0, QuestHeardKind.Greeting)]
    [DataRow(Main, 111985, 96783, 1172, 0, QuestHeardKind.Greeting)]
    [DataRow(Main, 102570, 116852, 2419, 1, QuestHeardKind.Window)]
    [DataRow(Main, 102641, 116868, 2419, 1, QuestHeardKind.Window)]
    public void The_raise_is_refused_and_the_body_stays_dead(string map, int x, int y, int talk, int spirit, QuestHeardKind heard)
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, map, new CellCoord(x + 2, y), premade: "human-male");
        world.MakeCaster();
        // The stages in which Kan Hua, the women of Caladon and Kendrick Wales are in play.
        foreach (var flag in new[] { 2088, 2027, 2537 }) world.SetFlag(flag, true);
        world.Session.LearnRumor(world.Session.Version, 2193);
        world.StartRound(); world.StartAi();
        var npc = AreaConversationState.EntityId(world.Talk.Speakers.Single(speaker => speaker.ScriptId == talk && speaker.WorldX == x && speaker.WorldY == y).Row);
        if (world.IsOff(npc)) world.WakeUp(npc);
        Assert.IsTrue(world.WaitUntil(() => !world.IsOff(npc), 200), "in play");
        world.NpcsAct = false;
        if (!world.Session.QueryNpcDead(npc)) Assert.IsTrue(world.Slay(npc, null));
        for (var raise = 1; raise <= 2; raise++)
        {
            StringAssert.Contains(world.Raise(npc), "Message:605", "refused");
            Assert.IsTrue(world.Session.QueryNpcDead(npc));
        }
        Assert.IsNull(world.CallSpirit(npc));
        for (var ask = 1; ask <= 2; ask++) Assert.AreEqual(heard == QuestHeardKind.Greeting ? new(heard) : new QuestHeard(heard, talk, spirit), world.Ask(npc), $"talk {ask}");
    }

    /// <summary>Who refuses, over the whole install: the flags of the NPCs of all maps, and the raise scripts that answer "skip the default".</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_installed_maps_hold_46_npcs_whose_flags_refuse_resurrect()
    {
        if (Root() is not { } root) return;
        string[] names;
        using (var first = Stack(root)) names = [.. WorldCatalog.Open(first).Maps.Select(map => map.Name)];
        // Four readers, each with its own stack.
        var found = Enumerable.Range(0, 4).AsParallel().WithDegreeOfParallelism(4).SelectMany(part =>
        {
            using var stack = Stack(root);
            var catalog = WorldCatalog.Open(stack);
            var patch = AreaMapPlans.ReadMapPatch(stack, null, out _)!;
            var prototypes = new Dictionary<int, WorldObject?>();
            WorldFieldValue? Field(WorldObject npc, int field)
            {
                if (npc.Fields.GetValueOrDefault(field) is { } own) return own;
                if (npc.PrototypeNumber is not { } number) return null;
                if (!prototypes.TryGetValue(number, out var prototype)) prototypes[number] = prototype = catalog.ReadPrototype(number).Prototype;
                return prototype?.Fields.GetValueOrDefault(field);
            }
            return names.Where((_, index) => index % 4 == part).SelectMany(name =>
            {
                var map = catalog.Maps.Single(candidate => candidate.Name == name);
                return patch.ReadMobiles(catalog, map).Objects.Where(npc => npc.Type == NpcType)
                    .Select(npc => (Flags: Field(npc, CritterFlagsField)?.Number ?? 0, Talk: Script(Field(npc, ScriptsField), ScrPoint.Dialog), Raise: Script(Field(npc, ScriptsField), ScrPoint.Raise)));
            }).ToArray();
        }).ToArray();
        var refusing = found.Where(npc => (npc.Flags & RefusesResurrect) != 0).ToArray();
        Assert.AreEqual((46, 35), (refusing.Length, refusing.Count(npc => (npc.Flags & RefusesReanimate) != 0)), "Resurrect, and Reanimate too");
        CollectionAssert.AreEqual(new[] { 1054, 1059, 1172, 1405, 1921, 2294, 2419 }, refusing.Select(npc => npc.Talk).Where(talk => talk != 0).Order().ToArray(), "those with a dialog");
        Assert.AreEqual(3, found.Count(npc => npc.Raise == 2421), "three women of Caladon by their raise script");
        Assert.AreEqual(1, refusing.Count(npc => npc.Raise == 2421), "of whom one has the flag");
        Assert.AreEqual(1, found.Count(npc => npc.Raise == 2273), "and Vollinger");

        static int Script(WorldFieldValue? scripts, int point) => scripts?.Elements.FirstOrDefault(slot => slot.Key == point && slot.Words.Count == 3) is { } held ? (int)held.Words[2] : 0;
    }

    /// <summary>A sample of townspeople without the death speech flag: the called spirit says the general line, twice. Three, because each called spirit is a kept spell and the hero (intelligence 12) keeps no more.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_spirits_of_townspeople_say_the_general_line()
    {
        if (Root() is not { } root) return;
        using var world = QuestWorld.Open(root, Main, new CellCoord(90226, 84176), premade: "human-male");
        world.MakeCaster(); world.StartRound(); world.StartAi(); world.Frames(2);
        world.NpcsAct = false;
        var people = world.Talk.Speakers.Where(speaker => world.Talk.DeathSpeech(speaker) == false).Select(speaker => AreaConversationState.EntityId(speaker.Row))
            .Where(npc => !world.IsOff(npc) && !world.Session.QueryNpcDead(npc)).Order(StringComparer.Ordinal).Take(3).ToArray();
        Assert.AreEqual(3, people.Length);
        foreach (var npc in people)
        {
            Assert.IsTrue(world.Slay(npc, null));
            Assert.IsNull(world.CallSpirit(npc), world.ScriptOf(npc));
            for (var talk = 1; talk <= 2; talk++) Assert.AreEqual(QuestHeardKind.Greeting, world.Ask(npc).Kind, $"{world.ScriptOf(npc)}, talk {talk}");
        }
    }

    private static ContentStack Stack(string root) => ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack!;

    private static string? Root()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root) return root;
        Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass.");
        return null;
    }
}
