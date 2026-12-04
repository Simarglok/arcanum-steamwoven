using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

// ARC-SCRIPT-4011 (ledger IV86-IV88) opt-in (DAT_ROOT): installed items placed on the main map with an insert-item script (the statue 15085 also a remove-item script) run them on the way back: given to an NPC and
// taken back, dropped and picked up again. A first-pickup script that removes itself (6051) runs once and leaves nothing to run.
[TestClass]
public sealed class AreaMapItemWayBackOriginalTests
{
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    // The statue: 1494 inserted, 1495 removed. A weapon whose 1573 stays. The journal, whose 2084 changes itself to 2999. An armour whose 3056 removes itself.
    [DataRow(15085, 76068L, 48203L, "28:1495 21:1494", "28:1495 21:1494", "28:1495 21:1494", "28:1495", "21:1494")]
    [DataRow(8125, 62036L, 65695L, "21:1573", "21:1573", "21:1573", "", "21:1573")]
    [DataRow(14082, 59028L, 108641L, "21:2084", "21:2999", "21:2999", "", "21:2999")]
    [DataRow(6051, 90208L, 84148L, "21:3056", "", "", "", "")]
    public void An_installed_map_item_runs_its_row_scripts_on_the_way_back(int number, long x, long y, string taken, string given, string back, string dropped, string picked)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in map-item check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area",
            "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
            "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "arcanum1-024-fixed", "--area-map-sector", $"{x >> 6},{y >> 6}"]), default);
        var snapshot = result.Area!.Snapshot;
        var map = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!).Map!;
        using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
        var inventory = new AreaInventoryHost([map], scripts: content) { EffectRules = AreaInsertDestroyOriginalTests.InstalledEffects(root) };
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var combat = new AreaCombatHost(inventory, session: () => session);
        var shown = new AreaUseScriptHost(session, map.RuntimeMap, snapshot.Objects, [map], content,
            new AreaScriptWorld(() => new Arcanum.Simulation.Movement.CellCoord((int)x, (int)y + 1), _ => false, _ => null, () => null, ArtExists: _ => true,
                NpcStats: npc => combat.Critter(npc)?.Target is { } target && combat.StoredStats(npc) is { } stats ? new(target, stats) : null));
        inventory.ShownScripts = () => shown;
        SessionInsertCheck accept = _ => SessionInsertVerdict.Accepted;
        var item = map.Seed.Items.First(candidate => candidate.Facts.Kind.Prototype == number && candidate.Facts.HasScript(SessionScriptPoint.InsertItem));
        var holder = map.Seed.Holders.Single(candidate => candidate.Items.Contains(item.Entity));

        void Applied(string move, InventoryMutationResult moved, string expected)
        {
            Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (moved.Disposition, moved.Failure), move);
            Assert.AreEqual(expected, string.Join(" ", moved.Scripts.Where(run => run.Point != SessionScriptPoint.Transfer && run.Run.Script is not null && run.Point is not SessionScriptPoint.WieldOff)
                .Select(run => $"{run.Point}:{run.Run.Script}")), move);
            shown.ApplyItemScriptHandUps();
        }

        Applied("first take", holder.Kind == SessionHolderKind.Container
            ? session.LootItem(session.Version, holder.Entity, item.Entity, accept, inventory.ItemScripts(session))
            : session.TakeItemFromNpc(session.Version, holder.Entity, item.Entity, accept, inventory.ItemScripts(session), unwield: true), taken);
        string? recipient = null;
        foreach (var npc in map.Seed.Holders.Where(candidate => candidate.Kind == SessionHolderKind.Npc && !candidate.Dead && candidate.Entity != holder.Entity))
        {
            var gift = session.GiveItemToNpc(session.Version, npc.Entity, item.Entity, accept, scripts: inventory.ItemScripts(session));
            if (gift.Disposition != GameSessionDisposition.Changed) continue;
            Applied("give", gift, given);
            recipient = npc.Entity;
            break;
        }
        Assert.IsNotNull(recipient, "an NPC of the window takes the item");
        Applied("take back", session.TakeItemFromNpc(session.Version, recipient, item.Entity, accept, inventory.ItemScripts(session)), back);
        Applied("drop", session.DropHeroItem(session.Version, item.Entity, new(item.Facts.Kind, false, item.Facts.ScriptPoints), inventory.ItemScripts(session)), dropped);
        Applied("pick up", session.PickUpItem(session.Version, item.Entity, accept, inventory.ItemScripts(session)), picked);

        // ARC-SCRIPT-4017 (IV95): carried to another attached map, whose host reads only the row handed over: the same drop and pickup run the same scripts.
        var elsewhere = new Arcanum.Session.SessionMapId(map.RuntimeMap + 1);
        var other = new AreaInventoryMap(elsewhere.RuntimeMap, new SessionMapInventorySeed([], []), new Dictionary<string, Arcanum.Data.Area.AreaObjectRecord>());
        var carried = new AreaInventoryHost([other], scripts: content) { EffectRules = inventory.EffectRules };
        carried.Retain(inventory.HeldRows(session));
        Assert.AreEqual(GameSessionFailure.None, carried.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, session.PlaceActor(session.Version, session.QueryActor() with { Map = elsewhere }).Disposition);
        var there = new AreaUseScriptHost(session, elsewhere.RuntimeMap, [], [other], content,
            new AreaScriptWorld(() => new Arcanum.Simulation.Movement.CellCoord((int)x, (int)y + 1), _ => false, _ => null, () => null, ArtExists: _ => true));
        carried.ShownScripts = () => there;
        inventory = carried;
        shown = there;
        Applied("drop on another map", session.DropHeroItem(session.Version, item.Entity, new(item.Facts.Kind, false, item.Facts.ScriptPoints), carried.ItemScripts(session)), dropped);
        Applied("pick up on another map", session.PickUpItem(session.Version, item.Entity, accept, carried.ItemScripts(session)), picked);
    }
}
