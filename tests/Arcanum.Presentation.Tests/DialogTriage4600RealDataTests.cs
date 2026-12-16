using System.Text.Json.Nodes;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core.Scenario;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// Opt-in ARC-SCRIPT-4600 triage probe (<c>DAT_ROOT</c> = the game folder, <c>ARC_REPORT_ROOT</c> = the folder that holds the owner's Ctrl+B report folders, which stay local): it replays
/// the owner's Vollinger recruitment over a report's save in the viewer's own hosts without a window (<see cref="QuestWorld"/>) and the four refused final lines of #2981. No game text is read
/// into the repository or written. The asserts record the state of main at triage (2026-12-16) as characterisations: the fix of each confirmed cause flips its own assert
/// (docs/research/dialog-triage-4600.md). ARC-SCRIPT-4639 flipped the refused join: the refusal line and one reply that follows response 137.
/// </summary>
[TestClass]
public sealed class DialogTriage4600RealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private const string Report = "2026-12-13_12-17-35";
    private const int Vollinger = 1650, Virgil = 1324, Pete = 1110;
    // The replies to Vollinger's offer (node 109): 2 and 47 reach node 66, then 67, 81, 89 and 104 tell the hero's story.
    private static readonly int[] ToOffer = [2, 47, 67, 81, 89, 104];

    private static (string Root, string Reports)? Setup() =>
        Environment.GetEnvironmentVariable("DAT_ROOT") is { Length: > 0 } root && Environment.GetEnvironmentVariable("ARC_REPORT_ROOT") is { Length: > 0 } reports ? (root, reports) : null;

    /// <summary>Loads the report's save (3.5 minutes before the talk) over a window at the talk's cell; the report's copy is rewritten to the kit's invented world, module and clock ids, the owner's file is never touched.</summary>
    private static QuestWorld Load(string root, string reports, bool withoutVirgil)
    {
        var hero = new CellCoord(79107, 105624);
        var directory = Directory.CreateTempSubdirectory("triage-4600-").FullName;
        var first = QuestWorld.Open(root, Map, hero);
        var identity = first.Session.Capture().Identity;
        var text = File.ReadAllText(Path.Combine(reports, Report, "save", "slot0000.json"));
        var saved = JsonNode.Parse(text)!.AsObject();
        if (withoutVirgil)
        {
            saved["party"]!["followers"] = new JsonArray();
            text = saved.ToJsonString();
        }
        text = text.Replace(saved["world"]!.GetValue<string>(), identity.World.Value.ToString()).Replace(saved["module"]!.GetValue<string>(), identity.Module.Value.ToString());
        var profile = first.Session.Capture().Clock.Profile;
        foreach (var (name, value) in new[] { ("sourceRevision", profile.SourceRevision), ("sourceDataSha256", profile.SourceDataSha256), ("startupResourceSha256", profile.StartupResourceSha256) })
            text = text.Replace(saved["clock"]![name]!.GetValue<string>(), value);
        File.WriteAllText(Path.Combine(directory, GameSessionSaveSlot.QuickSaveFileName), text);
        var loaded = first.LoadInto(Map, hero, GameSessionSaveSlot.QuickSave(directory));
        loaded.StartAi();
        loaded.Frames(600); // Virgil walks to the hero, as he stood beside the hero in the owner's run
        return loaded;
    }

    private static void Choose(QuestWorld world, params int[] replies)
    {
        foreach (var reply in replies) Assert.IsTrue(world.Dialog.Choose(reply), $"reply {reply} at node {world.Dialog.Open?.CurrentNode.Value}");
    }

    private static int[] Offers(QuestWorld world) => world.Dialog.Open!.Options.Select(o => o.ResponseId.Value).ToArray();

    // ARC-SCRIPT-4639: the refused join says the NPC's low level line (2900..2999) and one reply follows the clicked reply's own response, node 137.
    private static void AssertRefusedJoin(QuestWorld world, int reply, int node)
    {
        var conversation = world.Dialog.Open!;
        var turn = conversation.Turn;
        var followers = world.Session.QueryParty().Followers.Count;
        Assert.IsTrue(world.Dialog.Choose(reply), "the refused join goes on");
        Assert.AreEqual(DialogConversationPhase.AwaitingSelection, conversation.Phase);
        Assert.AreEqual((node, turn), (conversation.CurrentNode.Value, conversation.Turn));
        Assert.AreNotEqual(string.Empty, conversation.NpcLine!.Text);
        var origin = conversation.NpcLine.Origin!;
        Assert.IsTrue(origin.Kind == DialogLineOriginKind.Override ? origin.Number == 12028 : origin.Number is >= 2900 and <= 2999,
            $"the refusal line of the level rule, got {origin.Kind} {origin.Number}");
        var only = conversation.Options.Single();
        Assert.AreEqual((DialogOptionTransition.Direct, 137), (only.Transition, only.Target!.Value.Value));
        Assert.AreEqual(followers, world.Session.QueryParty().Followers.Count, "nobody joined");
        Assert.IsTrue(world.Dialog.Choose(only.ResponseId.Value));
        Assert.AreEqual(137, conversation.CurrentNode.Value);
    }

    [TestMethod, TestCategory("RealData")]
    public void Vollinger_offer_Virgil_interrupts_and_the_refused_join_goes_on()
    {
        if (Setup() is not var (root, reports)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        var world = Load(root, reports, withoutVirgil: false);
        try
        {
            Assert.AreEqual(1, world.Session.QueryParty().Followers.Count);
            Assert.AreEqual(2, world.Session.QueryHeroPartySide()!.MaxFollowers, "the follower limit is not the reason");
            world.Dialog.Request(world.Speaker(Vollinger));
            Choose(world, ToOffer);
            Assert.AreEqual(109, world.Dialog.Open!.CurrentNode.Value);
            CollectionAssert.AreEqual(new[] { 110, 116 }, Offers(world), "with Virgil the join question is reply 110 (pa 6409), which returns to the script at line 11");
            // The interruption: script line 11 makes script 1651 Virgil's dialog point and calls it (DLG node 1).
            Choose(world, 110);
            Assert.AreEqual((Virgil, 1), (world.Dialog.Flow.Speaker!.ScriptId, world.Dialog.Open!.CurrentNode.Value));
            Choose(world, 3, 14);
            Assert.AreEqual((Vollinger, 121), (world.Dialog.Flow.Speaker!.ScriptId, world.Dialog.Open!.CurrentNode.Value));
            CollectionAssert.AreEqual(new[] { 122, 123 }, Offers(world));
            AssertRefusedJoin(world, 122, 121);
        }
        finally { world.Dispose(); }
    }

    /// <summary>The other reply of node 121, the leave, does not fit the owner's close line: it ends normally with two turns.</summary>
    [TestMethod, TestCategory("RealData")]
    public void The_leave_reply_of_node_121_ends_normally()
    {
        if (Setup() is not var (root, reports)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        var world = Load(root, reports, withoutVirgil: false);
        try
        {
            world.Dialog.Request(world.Speaker(Vollinger));
            Choose(world, ToOffer);
            Choose(world, 110, 3, 14);
            var conversation = world.Dialog.Open!;
            Choose(world, 123);
            Assert.AreEqual(DialogConversationPhase.Ended, conversation.Phase);
            Assert.AreEqual((2, 1), (conversation.Turn, conversation.Effects.Count));
        }
        finally { world.Dispose(); }
    }

    [TestMethod, TestCategory("RealData")]
    public void Without_Virgil_the_offer_refuses_the_same_way()
    {
        if (Setup() is not var (root, reports)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        var world = Load(root, reports, withoutVirgil: true);
        try
        {
            Assert.AreEqual(0, world.Session.QueryParty().Followers.Count);
            world.Dialog.Request(world.Speaker(Vollinger));
            Choose(world, ToOffer);
            CollectionAssert.AreEqual(new[] { 111, 116 }, Offers(world), "without Virgil the join question is reply 111 (pa -6409), the join itself");
            AssertRefusedJoin(world, 111, 109);
        }
        finally { world.Dispose(); }
    }

    /// <summary>#2981: replies 234 (IQ 5) and 237 (IQ -4) of Vollinger's node 230 and 195 of Stringy Pete's node 190 reach a Player record with a dialog transfer: offered, the record's line is shown and the talk ends.</summary>
    [TestMethod, TestCategory("RealData")]
    public void Final_lines_with_a_transfer_in_the_record_end_the_talk()
    {
        if (Setup() is not var (root, _)) { Assert.Inconclusive("DAT_ROOT and ARC_REPORT_ROOT are required for the opt-in triage probe."); return; }
        AssertFinalLine(root, Vollinger, Map, new(79107, 105624), node: 230, intelligence: 8, reply: 234, record: 246);
        AssertFinalLine(root, Vollinger, Map, new(79107, 105624), node: 230, intelligence: 4, reply: 237, record: 246);
        var (map, cell) = Placement(root, Pete);
        AssertFinalLine(root, Pete, map, cell, node: 190, intelligence: 4, reply: 195, record: 256);
    }

    private static void AssertFinalLine(string root, int script, string map, CellCoord cell, int node, int intelligence, int reply, int record)
    {
        var world = QuestWorld.Open(root, map, cell, intelligence);
        try
        {
            var speaker = world.Speaker(script);
            var run = world.Area.Snapshot.RuntimeMap;
            var pc = new ScrObjectRef(run, AreaScriptHost.PcCode);
            var npc = new ScrObjectRef(run, AreaConversationState.EntityId(speaker.Row));
            world.Dialog.RequestScripted(speaker, new ScrDialogStart(pc, npc, script, 0, node));
            var option = world.Dialog.Open!.Options.Single(o => o.ResponseId.Value == reply);
            Assert.IsNull(option.Block, $"reply {reply} of script {script}");
            var conversation = world.Dialog.Open;
            Assert.IsTrue(world.Dialog.Choose(reply), $"reply {reply} of script {script}");
            Assert.AreEqual(DialogConversationPhase.Ended, conversation.Phase);
            Assert.AreEqual(new DialogConversationEnd(DialogEndKind.NpcFinalLine, null), conversation.End);
            Assert.AreEqual(record, conversation.NpcLine!.Node.Value);
        }
        finally { world.Dispose(); }
    }

    /// <summary>The first installed map that places a critter whose dialog slot holds <paramref name="script"/>, and its cell.</summary>
    private static (string Map, CellCoord Cell) Placement(string root, int script)
    {
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        foreach (var map in catalog.Maps)
            foreach (var placed in map.SectorFiles.SelectMany(c => catalog.ReadSector(map, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects))
                if (placed.Fields.TryGetValue(31, out var scripts) && scripts.Elements.Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && e.Words[2] == script) && placed.Fields.TryGetValue(1, out var location))
                {
                    var at = location.Number!.Value;
                    return (map.Name, new CellCoord((int)(at & 0xFFFFFFFF), (int)(at >> 32)));
                }
        throw new InvalidOperationException("no placement of dialog script " + script);
    }
}
