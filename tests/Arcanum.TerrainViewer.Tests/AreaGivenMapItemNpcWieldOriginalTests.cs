using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

// ARC-SCRIPT-4018 (ledger IV96) opt-in (DAT_ROOT): an installed map item whose row has wield scripts, taken by the hero and given to an NPC of its map, runs wield on at the NPC's best-items wield, wield off and
// wield on at the rewield 0x465530 and wield off at the take of the worn item back, each from its row.
[TestClass]
public sealed class AreaGivenMapItemNpcWieldOriginalTests
{
    private sealed class World(AreaRestockHost restock, AreaCombatHost combat, Func<ISessionItemScriptHost> scripts) : ISessionRestockWorld
    {
        public Arcanum.Simulation.Combat.LifeFacts? CritterFacts(SessionMapId map, string entity) => null;
        public Arcanum.Simulation.Items.RestockHolder? RestockFacts(SessionMapId map, string entity) => null;
        public string? RestockMerchant(SessionMapId map, string container) => null;
        public bool Persistent(SessionMapId map, string item) => false;
        public SessionRestockSet RestockSet(int source) => new(SessionRestockSetStatus.Unsupported, null);
        public SessionRestockItem? RestockItem(int basicPrototype) => null;
        public SessionItemKind RestockPileKind => restock.PileKind;
        public SessionInsertCheck RestockInsertCheck(SessionMapId map, string holder) => AreaInventoryHost.DiagnosticInsertCheck;
        public SessionNpcWielder? RestockWielder(SessionMapId map, string npc) => restock.Wielder(map, npc, combat.Critter(npc));
        public SessionNpcWieldScripts? NpcWieldScripts(SessionMapId map, string npc) =>
            combat.Critter(npc)?.Target is { } target && combat.StoredStats(npc) is { } stats ? new(scripts(), target, stats) : null;
    }

    private sealed class Screen : IAreaRestockScreen
    {
        public int? ShownMap => null;
        public AreaPixelRect? GameWindow => null;
        public (double Width, double Height) WindowSize => (800, 600);
        public AreaPixelRect? BodyRect(Arcanum.Data.Area.AreaObjectKey key) => null;
    }

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    [DataRow(8204, "wheel clan", 527L, 70L)]
    [DataRow(6054, "t'sen-ang", 2040L, 1966L)]
    [DataRow(6062, "cave of the bangellian scourge", 23L, 68L)]
    [DataRow(6049, "pschuylers lev 3-fixed", 100L, 76L)]
    // ARC-SCRIPT-4022 (ledger IV105): its wield-on (28014) adds an effect on pick pocket, which no weapon is scored with.
    [DataRow(8195, "roseborough inn2", 239L, 76L)]
    public void An_installed_map_item_given_to_an_npc_runs_its_wield_scripts_as_a_pair(int number, string name, long x, long y)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in given-map-item wield check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area",
            "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
            "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", name, "--area-map-sector", $"{x >> 6},{y >> 6}"]), default);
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
        var restock = new AreaRestockHost(session, inventory, AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!, new Screen());
        var world = new World(restock, combat, () => inventory.ItemScripts(session)!);
        SessionInsertCheck accept = _ => SessionInsertVerdict.Accepted;

        var item = map.Seed.Items.First(candidate => candidate.Facts.Kind.Prototype == number && candidate.Facts.HasScript(SessionScriptPoint.WieldOff));
        var row = snapshot.Objects.Single(o => AreaUseScriptHost.EntityId(o) == item.Entity);
        var on = AreaUseScriptHost.LoadedSlot(row, SessionScriptPoint.WieldOn)!.Value.Script;
        var off = AreaUseScriptHost.LoadedSlot(row, SessionScriptPoint.WieldOff)!.Value.Script;
        var holder = map.Seed.Holders.SingleOrDefault(candidate => candidate.Items.Contains(item.Entity));
        var taken = holder is null ? session.PickUpItem(session.Version, item.Entity, accept, inventory.ItemScripts(session))
            : holder.Kind == SessionHolderKind.Container ? session.LootItem(session.Version, holder.Entity, item.Entity, accept, inventory.ItemScripts(session))
            : session.TakeItemFromNpc(session.Version, holder.Entity, item.Entity, accept, inventory.ItemScripts(session), unwield: true, npcWearer: world.NpcWieldScripts(new(map.RuntimeMap), holder.Entity));
        Assert.AreEqual(GameSessionFailure.None, taken.Failure, $"first take {holder?.Kind} {string.Join(",", taken.Scripts.Select(r => $"{r.Point}:{r.Run.Script}:{r.Run.Outcome}:{r.Run.FirstFailure()}"))}");
        shown.ApplyItemScriptHandUps();

        string? wearer = null;
        var tried = new List<string>();
        foreach (var npc in map.Seed.Holders.Where(candidate => candidate.Kind == SessionHolderKind.Npc && !candidate.Dead && candidate.Entity != holder?.Entity))
        {
            if (session.GiveItemToNpc(session.Version, npc.Entity, item.Entity, accept, scripts: inventory.ItemScripts(session)) is var gift && gift.Disposition != GameSessionDisposition.Changed) { tried.Add($"give {gift.Failure}"); continue; }
            shown.ApplyItemScriptHandUps();
            var wield = session.RewieldNpc(session.Version, npc.Entity, allSlots: true, world);
            shown.ApplyItemScriptHandUps();
            if (session.QueryNpcWorn(npc.Entity)?.Worn.Any(worn => worn.Item == item.Entity) == true) { wearer = npc.Entity; break; }
            tried.Add($"wield {wield.Failure} " + string.Join(",", wield.Steps.Where(step => step.Unsupported == item.Entity).Select(step => $"{step.Failure}")));
            var back = session.TakeItemFromNpc(session.Version, npc.Entity, item.Entity, accept, inventory.ItemScripts(session), unwield: true, npcWearer: world.NpcWieldScripts(new(map.RuntimeMap), npc.Entity));
            Assert.AreEqual(GameSessionFailure.None, back.Failure, "take back unworn");
            shown.ApplyItemScriptHandUps();
        }
        Assert.IsNotNull(wearer, "no NPC of the window wears the item: " + string.Join("; ", tried));

        var planned = session.PlanNpcRewield(new(map.RuntimeMap), combat.Critter(wearer)!.Target!, wearer, combat.StoredStats(wearer)!, inventory.ItemScripts(session));
        Assert.AreEqual(GameSessionFailure.None, planned.Failure, "rewield");
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOff, (int?)off), (SessionScriptPoint.WieldOn, (int?)on) },
            planned.Runs!.Runs.Where(run => run.Attachee == item.Entity).Select(run => (run.Point, run.Run.Script)).ToArray());
        session.CommitRewield(planned.Runs);
        shown.ApplyItemScriptHandUps();

        var worn = session.TakeItemFromNpc(session.Version, wearer, item.Entity, accept, inventory.ItemScripts(session), unwield: true, npcWearer: world.NpcWieldScripts(new(map.RuntimeMap), wearer));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (worn.Disposition, worn.Failure), "take back worn");
        CollectionAssert.Contains(worn.Scripts.Select(run => (run.Point, run.Run.Script)).ToArray(), (SessionScriptPoint.WieldOff, (int?)off));
    }
}
