using Arcanum.Data.Area;
using Arcanum.Data.Characters;
using Arcanum.Data.Content;
using Arcanum.Data.Scripts;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-SCRIPT-2593 (ledger IV47, IV73–IV75) opt-in (DAT_ROOT): the installed insert-item scripts 1494 (the statue given to Brigitte) and 2631 (the deed given to Percival Toone) destroy the item the NPC got, on the installed rows.
[TestClass]
public sealed class AreaInsertDestroyOriginalTests
{
    private const int StatueScript = 1494, StatueRemove = 1495, DeedScript = 2631, DeedPrototype = 15200, HeroEffect = 127, HandedFlag = 2478, DeedQuest = 1163;

    private static TerrainLoadResult LoadAt(string root, long x, long y) => AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area",
        "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
        "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "arcanum1-024-fixed", "--area-map-sector", $"{x >> 6},{y >> 6}"]), default);

    // ARC-DEV-4901: the window of the main map around a sector.
    internal static TerrainLoadResult LoadAtSector(string root, int sectorX, int sectorY) => LoadAt(root, sectorX * 64L, sectorY * 64L);

    internal static Func<int, EffectRule?> InstalledEffects(string root)
    {
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root, "Arcanum").Plan!).Stack!;
        var game = AreaStartingHero.Table(stack, AreaStartingHero.EffectsPath, ContentLoadPhase.GameStart, true, out var detail) ?? throw new InvalidOperationException(detail);
        var module = AreaStartingHero.Table(stack, AreaStartingHero.ModuleEffectsPath, ContentLoadPhase.ModuleLoaded, false, out detail);
        return number => EffectRules.ReadLoaded(game, module, number);
    }

    private static AreaObjectRecord Npc(AreaSnapshot snapshot, long x, long y, int dialog) =>
        snapshot.Objects.Single(o => o.WorldX == x && o.WorldY == y && AreaUseScriptHost.LoadedSlot(o, 9)?.Script == dialog);

    private static (AreaInventoryHost Inventory, AreaUseScriptHost Shown) Hosts(GameSessionOwner session, AreaInventoryMap map, AreaSnapshot snapshot, ScriptContent content, string root)
    {
        var inventory = new AreaInventoryHost([map], scripts: content) { EffectRules = InstalledEffects(root) };
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var shown = new AreaUseScriptHost(session, map.RuntimeMap, snapshot.Objects, [map], content, new AreaScriptWorld(() => new Arcanum.Simulation.Movement.CellCoord(10, 20), _ => false, _ => null, () => null));
        inventory.ShownScripts = () => shown;
        return (inventory, shown);
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_installed_statue_given_to_Brigitte_is_destroyed_by_its_insert_item_script()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in insert-destroy check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var result = LoadAt(root, 76095, 48160);
        var snapshot = result.Area!.Snapshot;
        var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
        var brigitte = Npc(snapshot, 76115, 48119, 1483);
        var statue = snapshot.Objects.Single(o => AreaUseScriptHost.LoadedSlot(o, SessionScriptPoint.InsertItem)?.Script == StatueScript);
        var entity = AreaUseScriptHost.EntityId(statue);
        var holder = build.Map!.Seed.Holders.Single(h => h.Items.Contains(entity)).Entity;
        using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
        var (inventory, _) = Hosts(session, build.Map, snapshot, content, root);
        var taken = session.LootItem(session.Version, holder, entity, inventory.InsertCheck, inventory.ItemScripts(session));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure), "loot");
        Assert.AreEqual(1, session.QueryHeroEffects()!.Effects.Count(e => e.Number == HeroEffect), "the statue's insert script gives the PC its effect");
        var flags = session.Flags;
        Assert.AreEqual(GlobalFlagWriteDisposition.Applied, flags.Write(new GlobalFlagWriteRequest(new GlobalFlagRequestId(Guid.NewGuid()), flags.Version, new FlagId(HandedFlag), true)).Disposition);
        var given = session.GiveItemToNpc(session.Version, AreaUseScriptHost.EntityId(brigitte), entity, inventory.InsertCheck, scripts: inventory.ItemScripts(session));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure), "give");
        // ARC-SCRIPT-4396 (IAT22): the give's own runs; the nested removal of the destroyed statue is the NPC's removal at the destroy's line (the hero's effect left with the first remove-item run, below).
        CollectionAssert.AreEqual(new int?[] { StatueRemove, StatueScript }, given.Scripts.Select(run => run.Run.Script).ToArray());
        Assert.IsTrue(session.IsItemDestroyed(entity));
        Assert.AreEqual(0, session.QueryHeroEffects()!.Effects.Count(e => e.Number == HeroEffect), "the removal from the hero took the effect off");
        Assert.IsFalse(session.QueryHolderItems(AreaUseScriptHost.EntityId(brigitte))!.Any(item => item.Entity == entity));
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void The_installed_deed_given_to_Percival_Toone_sets_the_quest_and_is_destroyed()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in insert-destroy check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var result = LoadAt(root, 90336, 84124);
        var snapshot = result.Area!.Snapshot;
        var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
        var percival = AreaUseScriptHost.EntityId(Npc(snapshot, 90336, 84124, 2636));
        var item = prototypes.Item(DeedPrototype)!;
        Assert.AreEqual(DeedScript, item.Scripts.Single(s => s.Point == SessionScriptPoint.InsertItem).Script);
        using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
        var (inventory, shown) = Hosts(session, build.Map!, snapshot, content, root);
        session.AttachItemScripts(number => prototypes.Item(number)?.Scripts);
        var made = session.CreateItemForHero(session.Version, item.Kind, inventory.InsertCheck, inventory.ItemScripts(session));
        Assert.AreEqual(GameSessionFailure.None, made.Failure, "create");
        var given = session.GiveItemToNpc(session.Version, percival, made.Item!, inventory.InsertCheck, scripts: inventory.ItemScripts(session));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (given.Disposition, given.Failure), "give ");
        shown.ApplyItemScriptHandUps();
        Assert.AreEqual(DeedScript, given.InsertScript!.Script);
        Assert.IsTrue(session.IsItemDestroyed(made.Item!));
        Assert.IsNotNull(session.QueryQuest(DeedQuest), "the script set the quest state before it destroyed the deed");
    }
}
