using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

// ARC-SCRIPT-4002 (ledger IV76-IV78) opt-in (DAT_ROOT): the installed script-made items with item-event scripts (create item, action 66, scripts 1299, 1596, 1604, 2639, 2641, 2676, 30284) run them on the hero's
// moves: given to an NPC and taken back, dropped and picked up again, on the installed prototypes and Percival Toone's area; the two the session cannot run are refused whole.
[TestClass]
public sealed class AreaMadeItemMovesOriginalTests
{
    private const int VicinityItem = 15147;

    private static TerrainLoadResult LoadAt(string root, long x, long y) => AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area",
        "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
        "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "arcanum1-024-fixed", "--area-map-sector", $"{x >> 6},{y >> 6}"]), default);

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    [DataRow(14089)]
    [DataRow(15147)]
    [DataRow(15200)]
    [DataRow(15208)]
    [DataRow(15209)]
    [DataRow(15210)]
    [DataRow(15211)]
    [DataRow(15212)]
    [DataRow(15213)]
    [DataRow(15214)]
    [DataRow(15215)]
    [DataRow(15218)]
    public void An_installed_made_item_with_item_scripts_runs_them_when_taken_back_and_picked_up(int number)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in made-item move check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var result = LoadAt(root, 90336, 84124);
        var snapshot = result.Area!.Snapshot;
        var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
        var percival = AreaUseScriptHost.EntityId(snapshot.Objects.Single(o => o.WorldX == 90336 && o.WorldY == 84124 && AreaUseScriptHost.LoadedSlot(o, 9)?.Script == 2636));
        var item = prototypes.Item(number)!;
        var scripts = item.Scripts.Where(s => s.Script > 0).ToDictionary(s => s.Point, s => s.Script);
        var (inserts, removes) = (scripts.ContainsKey(SessionScriptPoint.InsertItem), scripts.ContainsKey(SessionScriptPoint.RemoveItem));
        Assert.IsTrue(inserts, "every one has an insert-item script");
        using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
        var inventory = new AreaInventoryHost([build.Map!], scripts: content) { EffectRules = AreaInsertDestroyOriginalTests.InstalledEffects(root) };
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var shown = new AreaUseScriptHost(session, build.Map!.RuntimeMap, snapshot.Objects, [build.Map], content,
            new AreaScriptWorld(() => new Arcanum.Simulation.Movement.CellCoord(10, 20), _ => false, _ => null, () => null));
        inventory.ShownScripts = () => shown;

        // Created before the prototype scripts are attached, so the creation runs none and the moves below are what is checked.
        var made = session.CreateItemForHero(session.Version, item.Kind, inventory.InsertCheck, inventory.ItemScripts(session));
        Assert.AreEqual(GameSessionFailure.None, made.Failure, "create");
        session.AttachItemScripts(prototype => prototypes.Item(prototype)?.Scripts);
        var entity = made.Item!;

        InventoryMutationResult Applied(string move, InventoryMutationResult moved, params int[] points)
        {
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure), move);
            CollectionAssert.AreEqual(points.Select(point => (point, (int?)scripts[point])).ToArray(),
                moved.Scripts.Where(run => run.Point != SessionScriptPoint.Transfer).Select(run => (run.Point, run.Run.Script)).ToArray(), move);
            shown.ApplyItemScriptHandUps();
            return moved;
        }

        var removed = removes ? new[] { SessionScriptPoint.RemoveItem } : [];
        Applied("drop", session.DropHeroItem(session.Version, entity, new(item.Kind, false, [.. scripts.Keys]), inventory.ItemScripts(session)), removed);
        if (number == VicinityItem)
        {
            // Its script 2947 loops the containers in the vicinity of the hero, which an item run has no centre for: the pickup is refused whole and the item stays.
            var refused = session.PickUpItem(session.Version, entity, inventory.InsertCheck, inventory.ItemScripts(session));
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported), (refused.Disposition, refused.Failure));
            Assert.AreEqual(SessionObjectPlace.Ground, session.QueryObject(entity)!.Place);
            return;
        }
        Applied("pickup", session.PickUpItem(session.Version, entity, inventory.InsertCheck, inventory.ItemScripts(session)), SessionScriptPoint.InsertItem);
        // Dropped with a second copy the two make a junk pile; the take out of it runs the talisman's remove-item script with the pile as the triggerer.
        var second = session.CreateItemForHero(session.Version, item.Kind, inventory.InsertCheck, inventory.ItemScripts(session));
        Assert.AreEqual(GameSessionFailure.None, second.Failure, "second");
        shown.ApplyItemScriptHandUps();
        foreach (var dropped in new[] { second.Item!, entity })
        {
            Assert.AreEqual(GameSessionFailure.None, session.DropHeroItem(session.Version, dropped, new(item.Kind, false, [.. scripts.Keys]), inventory.ItemScripts(session)).Failure, "pile drop");
            shown.ApplyItemScriptHandUps();
        }
        Applied("pile loot", session.LootItem(session.Version, session.QueryJunkPiles().Single().Entity, entity, inventory.InsertCheck, inventory.ItemScripts(session)),
            [.. removed, SessionScriptPoint.InsertItem]);
        if (removes)
        {
            // The talismans' script 30017 reads a stat of the recipient, which an item run answers for its wearer only: the give to an NPC is refused whole.
            var refused = session.GiveItemToNpc(session.Version, percival, entity, inventory.InsertCheck, scripts: inventory.ItemScripts(session));
            Assert.AreEqual((GameSessionDisposition.Rejected, GameSessionFailure.ItemScriptUnsupported), (refused.Disposition, refused.Failure));
            return;
        }
        Applied("give", session.GiveItemToNpc(session.Version, percival, entity, inventory.InsertCheck, scripts: inventory.ItemScripts(session)), SessionScriptPoint.InsertItem);
        // The deed's script destroys it in Percival Toone's list.
        if (session.IsItemDestroyed(entity)) return;
        Applied("take back", session.TakeItemFromNpc(session.Version, percival, entity, inventory.InsertCheck, inventory.ItemScripts(session)), SessionScriptPoint.InsertItem);
    }
}
