using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Fixes;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.Dialog;
using Arcanum.Session;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

/// <summary>
/// ARC-SCRIPT-4187 opt-in (<c>DAT_ROOT</c>, the game folder): the installed merchant of dialog script 1040 takes the quest items he was given into his shop container (resumed lines 8, 16 and 24 move an
/// item from the NPC to a container) and opens his follow-up node, which completes quest 1037. <c>ARC_DIALOG_1040_SAVE</c>, when set, names a session save in which he already holds one or both items
/// (the file is only read). Numbers only; no text is read or printed.
/// </summary>
[TestClass]
public sealed class AreaDialogShopStockRealDataTests
{
    private const int Dialog = 1040, Quest = 1037, ItemPrototype = 15085, Camera = 5607, CameraDescription = 31182, Boot = 5606, BootDescription = 30116, ContainerType = 2;
    private static readonly SessionInsertCheck Accept = _ => SessionInsertVerdict.Accepted;
    // A cell of the merchant's town block, the window a fresh session loads.
    private static readonly CellCoord Town = new(90227, 84154);

    [TestMethod, TestCategory("RealData")]
    [DataRow(8, 370, new[] { Camera })]
    [DataRow(16, 367, new[] { Boot })]
    [DataRow(24, 459, new[] { Boot, Camera })]
    public void The_merchant_moves_the_given_items_into_his_stock_and_opens_the_follow_up(int line, int node, int[] items)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        using var session = ConversationSessionFixture.CreateWithHero(1);
        using var shop = Shop.Open(root, session, Town);
        // The hero hands over both items' names it holds, as the reply's IN action does; the other one stays with the hero.
        foreach (var (name, description) in new[] { (Camera, CameraDescription), (Boot, BootDescription) })
            Assert.AreEqual(GameSessionDisposition.Changed, session.CreateItemForHero(session.Version, new(SessionItemType.Generic, ItemPrototype, name, description), Accept).Disposition);
        foreach (var name in items) Assert.AreEqual(GameSessionDisposition.Changed, session.TransferNamedItem(session.Version, null, shop.Npc, name, Accept).Disposition);

        shop.Resume(line, node, items);

        foreach (var name in new[] { Camera, Boot })
            Assert.AreEqual(!items.Contains(name), session.QueryNamedItem(null, name) is not null, $"the hero's item {name}");
        using var restored = ConversationSessionFixture.SaveAndLoad(session);
    }

    [TestMethod, TestCategory("RealData")]
    public void The_save_in_which_the_merchant_holds_a_quest_item_resumes_into_the_follow_up()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root || Environment.GetEnvironmentVariable("ARC_DIALOG_1040_SAVE") is not { Length: > 0 } path)
        { Assert.Inconclusive("DAT_ROOT and ARC_DIALOG_1040_SAVE are required for the opt-in check; this is not a synthetic pass."); return; }
        var decoded = GameSessionSnapshotCodec.TryDecode(File.ReadAllText(path));
        Assert.IsNotNull(decoded.Snapshot, $"{decoded.Failure} {decoded.Path}");
        var snapshot = decoded.Snapshot;
        var made = GameSessionOwner.Restore(snapshot, new(snapshot.Identity, snapshot.Clock.Profile, new OwnerEpoch(Guid.NewGuid())));
        Assert.IsNotNull(made.Owner, made.Failure.ToString());
        using var session = made.Owner;
        using var shop = Shop.Open(root, session, session.QueryActor().Cell);
        var held = new[] { (Name: Boot, Line: 16, Node: 367), (Name: Camera, Line: 8, Node: 370) }.Where(item => session.QueryNamedItem(shop.Npc, item.Name) is not null).ToArray();
        Assert.IsTrue(held.Length > 0, "the save's merchant holds a quest item");
        // The one he got last: the boot when he holds both.
        shop.Resume(held[0].Line, held[0].Node, [held[0].Name]);
        Console.WriteLine($"ARC-SCRIPT-4187 save line={held[0].Line} node={held[0].Node} held-before={held.Length} quest={session.QueryQuest(Quest)?.State}");
    }

    private sealed class Shop(ContentStack stack, ScriptContent content, AreaDataOwner plan, GameSessionOwner session, AreaConversationHost talks, AreaSpeaker speaker, string chest) : IDisposable
    {
        internal string Npc => AreaConversationState.EntityId(speaker.Row);

        internal static Shop Open(string root, GameSessionOwner session, CellCoord at)
        {
            var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
            var content = ScriptContent.Over(stack);
            var catalog = WorldCatalog.Open(stack);
            var main = catalog.Maps.Single(map => map.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
            var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
                "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
            var plan = AreaMapPlans.CreateWindow(stack, catalog, main.Name, WorldSectorCoordinate.Containing(new(at.X, at.Y)), data: DataFixProfile.Steamwoven).Plan!.Open();
            var area = plan.LoadStrict();
            var shown = new AreaMapRecords(launch, near: _ => at).Load(1, CancellationToken.None).Map!;
            var inventory = new AreaInventoryHost([shown], records: new AreaMapRecords(launch, nearEntity: (_, _) => at));
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            var talks = new AreaConversationHost(area, content, session, inventory: inventory, party: true);
            var uses = new AreaUseScriptHost(session, 1, area.Objects, inventory.Maps, content, new AreaScriptWorld(() => at, _ => false, _ => null, () => null));
            talks.Scripts.QueryHost = () => uses;
            var speaker = talks.Speakers.Single(candidate => candidate.ScriptId == Dialog);
            // His shop container: the one container beside him the session lists wares in.
            var chest = area.Objects.Where(row => row.Type == ContainerType && Math.Abs((row.WorldX ?? 0) - (speaker.Row.WorldX ?? 0)) <= 10 && Math.Abs((row.WorldY ?? 0) - (speaker.Row.WorldY ?? 0)) <= 10)
                .Select(AreaUseScriptHost.EntityId).Single(id => session.QueryHolderItems(id) is { Count: > 10 });
            return new(stack, content, plan, session, talks, speaker, chest);
        }

        // The resumed line moves exactly the named items from the merchant to his container and opens the node.
        internal void Resume(int line, int node, int[] moved)
        {
            int Count(string holder, int name) => session.QueryHolderItems(holder)!.Count(item => item.Facts.Kind.Name == name);
            var before = new[] { Camera, Boot }.ToDictionary(name => name, name => (Npc: Count(Npc, name), Chest: Count(chest, name)));
            var started = talks.Resume(speaker, new DialogScriptLine(line));
            Assert.AreEqual(AreaConversationStartStatus.Started, started.Status, $"{started.Detail} {talks.Scripts.LastRejection}");
            Assert.AreEqual(node, started.Conversation!.CurrentNode.Value);
            foreach (var (name, had) in before)
            {
                var gone = moved.Contains(name) ? 1 : 0;
                Assert.AreEqual((had.Npc - gone, had.Chest + gone), (Count(Npc, name), Count(chest, name)), $"item {name}");
            }
            Assert.AreEqual(SessionQuestState.Completed, session.QueryQuest(Quest)?.State);
        }

        public void Dispose() { plan.Dispose(); content.Dispose(); stack.Dispose(); }
    }
}
