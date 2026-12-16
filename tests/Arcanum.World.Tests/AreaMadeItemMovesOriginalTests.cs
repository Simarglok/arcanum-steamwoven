using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

// ARC-SCRIPT-4002 (ledger IV76-IV78) opt-in (DAT_ROOT): the installed script-made items with item-event scripts (create item, action 66, scripts 1299, 1596, 1604, 2639, 2641, 2676, 30284) run them on the hero's
// moves: given to an NPC and taken back, dropped and picked up again, on the installed prototypes and Percival Toone's area; the one the session cannot run (a talisman to an NPC) is refused whole. ARC-SCRIPT-4010 (IV80, IV81): the crystal ball 15147,
// whose 2947 changes the art of the case named 1218 around the hero.
[TestClass]
public sealed class AreaMadeItemMovesOriginalTests
{
    private const int CrystalBall = 15147, CaseName = 1218, InsertScript = 2947;

    internal static TerrainLoadResult LoadAt(string root, long x, long y) => AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area",
        "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
        "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "arcanum1-024-fixed", "--area-map-sector", $"{x >> 6},{y >> 6}"]), default);

    // ARC-SCRIPT-4010: the installed case (a container named 1218) and the crystal ball lying in it. 2947 makes the hero its attachee, loops the containers around the hero and changes the art of that case.
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_hero_takes_the_installed_crystal_ball_and_its_script_changes_the_case_beside_them()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in crystal ball check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var result = LoadAt(root, 62125, 65705);
        var snapshot = result.Area!.Snapshot;
        var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
        var box = snapshot.Objects.Single(o => o.WorldX == 62125 && o.WorldY == 65705 && AreaUseScriptHost.NameOf(o) == CaseName);
        var holder = AreaUseScriptHost.EntityId(box);
        using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
        var inventory = new AreaInventoryHost([build.Map!], scripts: content) { EffectRules = AreaInsertDestroyOriginalTests.InstalledEffects(root) };
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var shown = new AreaUseScriptHost(session, build.Map!.RuntimeMap, snapshot.Objects, [build.Map], content,
            new AreaScriptWorld(() => new Arcanum.Simulation.Movement.CellCoord(62125, 65706), _ => false, _ => null, () => null, ArtExists: _ => true,
                // The case as the viewer offers it to a change art number (its lock identity and baseline).
                Openable: _ => new AreaScriptOpenable(new(new(snapshot.RuntimeMap), holder), AreaObjectTargets.ContainerBaseline(box, Arcanum.Data.Combat.CombatFieldReader.ReadBreakable(box).Fields!), null, 2)));
        inventory.ShownScripts = () => shown;
        var ball = session.QueryHolderItems(holder)!.Single(item => item.Facts.Kind.Prototype == CrystalBall).Entity;
        Assert.IsNull(session.QueryObjectArt(new(snapshot.RuntimeMap), holder), "the case has its map art");

        var looted = session.LootItem(session.Version, holder, ball, inventory.InsertCheck, inventory.ItemScripts(session));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (looted.Disposition, looted.Failure), "loot of the placed crystal ball");
        CollectionAssert.Contains(looted.Scripts.Select(run => (run.Point, run.Run.Script)).ToArray(), (SessionScriptPoint.InsertItem, (int?)InsertScript));
        var art = session.QueryObjectArt(new(snapshot.RuntimeMap), holder);
        Assert.IsNotNull(art, "the case's art is written");
        shown.ApplyItemScriptHandUps();

        // A crystal ball the hero is given (scripts 1299 and 1596 make it with create item) runs the same script: the case keeps the art 2947 gave it.
        session.AttachItemScripts(prototype => prototypes.Item(prototype)?.Scripts);
        var made = session.CreateItemForHero(session.Version, prototypes.Item(CrystalBall)!.Kind, inventory.InsertCheck, inventory.ItemScripts(session));
        Assert.AreEqual(GameSessionFailure.None, made.Failure, "create");
        CollectionAssert.Contains(made.Scripts.Select(run => (run.Point, run.Run.Script)).ToArray(), (SessionScriptPoint.InsertItem, (int?)InsertScript));
        Assert.AreEqual(art, session.QueryObjectArt(new(snapshot.RuntimeMap), holder));
    }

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
        var combat = new AreaCombatHost(inventory, session: () => session);
        var shown = new AreaUseScriptHost(session, build.Map!.RuntimeMap, snapshot.Objects, [build.Map], content,
            new AreaScriptWorld(() => new Arcanum.Simulation.Movement.CellCoord(10, 20), _ => false, _ => null, () => null,
                NpcStats: npc => combat.Critter(npc)?.Target is { } target && combat.StoredStats(npc) is { } stats ? new(target, stats) : null));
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
            // ARC-SCRIPT-4009: the talismans' script 30017 reads the recipient's intelligence and adds that many effects; 30018 takes them back. A container is no critter, so it reads 0.
            var recipient = combat.Critter(percival)!.Target!;
            var intelligence = session.QueryNpcScriptStat(percival, recipient, combat.StoredStats(percival)!, 4, 0)!.Value;
            Assert.IsTrue(intelligence > 0);
            var (held, own) = (session.QueryNpcEffects(recipient)!.Entries.Count, session.QueryHeroEffects()!.Effects.Count);
            Applied("give", session.GiveItemToNpc(session.Version, percival, entity, inventory.InsertCheck, scripts: inventory.ItemScripts(session)), SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem);
            Assert.AreEqual(held + intelligence, session.QueryNpcEffects(recipient)!.Entries.Count, "one effect a point of the recipient's intelligence");
            Applied("take back", session.TakeItemFromNpc(session.Version, percival, entity, inventory.InsertCheck, inventory.ItemScripts(session)), SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem);
            Assert.AreEqual((held, own), (session.QueryNpcEffects(recipient)!.Entries.Count, session.QueryHeroEffects()!.Effects.Count));
            var chest = build.Map!.Seed.Holders.First(holder => holder.Kind == SessionHolderKind.Container).Entity;
            Applied("put", session.GiveItemToContainer(session.Version, chest, entity, inventory.InsertCheck, scripts: inventory.ItemScripts(session)), SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem);
            var without = session.QueryHeroEffects()!.Effects.Count;
            Assert.IsTrue(without < own, "the hero's effects left with the talisman");
            Applied("take out", session.LootItem(session.Version, chest, entity, inventory.InsertCheck, inventory.ItemScripts(session)), SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem);
            Assert.AreEqual(own, session.QueryHeroEffects()!.Effects.Count);
            Applied("npc pickup drop", session.DropHeroItem(session.Version, entity, new(item.Kind, false, [.. scripts.Keys]), inventory.ItemScripts(session)), removed);
            // The drop put it back into the junk pile of the second copy, so the NPC's take runs the removal with the pile as the triggerer first.
            Applied("npc pickup", session.PickUpItemByNpc(session.Version, percival, entity, inventory.InsertCheck, scripts: inventory.ItemScripts(session)), SessionScriptPoint.RemoveItem, SessionScriptPoint.InsertItem);
            Assert.AreEqual(held + intelligence, session.QueryNpcEffects(recipient)!.Entries.Count);
            return;
        }
        Applied("give", session.GiveItemToNpc(session.Version, percival, entity, inventory.InsertCheck, scripts: inventory.ItemScripts(session)), SessionScriptPoint.InsertItem);
        // The deed's script destroys it in Percival Toone's list.
        if (session.IsItemDestroyed(entity)) return;
        Applied("take back", session.TakeItemFromNpc(session.Version, percival, entity, inventory.InsertCheck, inventory.ItemScripts(session)), SessionScriptPoint.InsertItem);
    }
}
