using Arcanum.Data.Combat;
using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.Simulation.Equipment;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

// ARC-SCRIPT-4012 (ledger IV89, IV90) opt-in (DAT_ROOT): a made weapon or armour with wield scripts, as the installed inventory sources make them (6084, 8068 and more), worn by Percival Toone: the best-items wield runs its
// wield-on script, the rewield 0x465530 runs wield off then wield on, and the take of the worn item back runs wield off, each on Percival. ARC-SCRIPT-4039 (IV110): a made weapon (6084, 6091) chosen again stays on. ARC-SCRIPT-4022 (ledger IV104, IV105): the armour whose wield-on effects touch skills no weapon is scored with (8072, 8091, 8094, 8195) or whose run reads the power ratio between its changes (8224) is worn too, with those effects on him. ARC-SCRIPT-4040 (IV114): after the rewield the effects are those of one wield (8224 keeps 216 left over in Original, none in Steamwoven: ARC-SCRIPT-4041, IV116).
[TestClass]
public sealed class AreaMadeItemNpcWieldOriginalTests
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
        // ARC-DEV-5235: since ARC-RENDER-5123 the wield refuses a body armour the wearer's art cannot hold (BA11, BA12), and Percival's art does not hold the armour part of the made items 8068, 8091, 8094 and 8097 (the wield left them unworn);
        // this test is about their wield scripts, so the art test answers yes here, as it did before; the refusal is pinned by AreaRestockArtCheckTests.
        public SessionNpcWielder? RestockWielder(SessionMapId map, string npc) => restock.Wielder(map, npc, combat.Critter(npc)) is { } wielder ? wielder with { ArtCheck = (_, _, _) => true } : null;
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
    [DataRow(6084, null, null)]
    [DataRow(6091, null, null)]
    [DataRow(8068, null, null)]
    [DataRow(8071, null, null)]
    [DataRow(8097, null, null)]
    [DataRow(8204, null, null)]
    [DataRow(8072, "137,137", "137,137")]
    [DataRow(8091, "130", "130")]
    [DataRow(8094, "143,143", "143,143")]
    [DataRow(8094, "143,143", "143,143", false)]
    [DataRow(8195, "137,137", "137,137")]
    [DataRow(8224, "141,216,216", "141,216,216", true, "")]
    [DataRow(8224, "141,216,216", "216,216,141,216,216", true, "216,216,216,216", RuleMode.Original)]
    public void An_installed_made_item_an_npc_wears_runs_its_wield_scripts(int number, string? added, string? rewielded, bool recorded = true, string? left = null, RuleMode mode = RuleMode.Steamwoven)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in made-item wield check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var result = AreaMadeItemMovesOriginalTests.LoadAt(root, 90336, 84124);
        var snapshot = result.Area!.Snapshot;
        var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
        var percival = AreaUseScriptHost.EntityId(snapshot.Objects.Single(o => o.WorldX == 90336 && o.WorldY == 84124 && AreaUseScriptHost.LoadedSlot(o, 9)?.Script == 2636));
        var item = prototypes.Item(number)!;
        var scripts = item.Scripts.Where(s => s.Script > 0).ToDictionary(s => s.Point, s => s.Script);
        Assert.IsTrue(scripts.ContainsKey(SessionScriptPoint.WieldOn) && scripts.ContainsKey(SessionScriptPoint.WieldOff));
        using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
        if (mode != RuleMode.Steamwoven) Assert.AreEqual(GameSessionDisposition.Changed, session.SelectRules(mode));
        var inventory = new AreaInventoryHost([build.Map!], scripts: content) { EffectRules = AreaInsertDestroyOriginalTests.InstalledEffects(root) };
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var combat = new AreaCombatHost(inventory, session: () => session);
        var shown = new AreaUseScriptHost(session, build.Map!.RuntimeMap, snapshot.Objects, [build.Map], content,
            new AreaScriptWorld(() => new Arcanum.Simulation.Movement.CellCoord(10, 20), _ => false, _ => null, () => null,
                NpcStats: npc => combat.Critter(npc)?.Target is { } target && combat.StoredStats(npc) is { } stats ? new(target, stats) : null));
        inventory.ShownScripts = () => shown;
        var data = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;
        var restock = new AreaRestockHost(session, inventory, data, new Screen());
        var world = new World(restock, combat, () => inventory.ItemScripts(session)!);

        // ARC-SCRIPT-4040 (IV114): the viewer attaches the weight facts with the session, so the made item's record holds its complexity; without them at creation the rewield reads the prototype's.
        if (recorded) session.AttachItemWeights(prototype => prototypes.Item(prototype)?.Weight);
        var made = session.CreateItemForHero(session.Version, item.Kind, inventory.InsertCheck, inventory.ItemScripts(session));
        Assert.AreEqual(GameSessionFailure.None, made.Failure, "create");
        session.AttachItemScripts(prototype => prototypes.Item(prototype)?.Scripts);
        var entity = made.Item!;
        session.AttachItemWeights(prototype => prototypes.Item(prototype)?.Weight);
        Assert.AreEqual(GameSessionFailure.None, session.GiveItemToNpc(session.Version, percival, entity, inventory.InsertCheck, scripts: inventory.ItemScripts(session)).Failure, "give");
        shown.ApplyItemScriptHandUps();
        var effectsBefore = session.QueryNpcEffects(combat.Critter(percival)!.Target!)!.Entries.Select(effect => effect.Number).ToList();
        var wield = session.RewieldNpc(session.Version, percival, allSlots: true, world);
        Assert.AreEqual(GameSessionFailure.None, wield.Failure, "wield");
        shown.ApplyItemScriptHandUps();
        Assert.IsTrue(session.QueryNpcWorn(percival)?.Worn.Any(worn => worn.Item == entity) == true, string.Join("; ", wield.Steps.Select(step => $"{step.Slot} {step.Wielded} {step.Unsupported} {step.Failure}")));

        var target = combat.Critter(percival)!.Target!;
        if (item.Kind.Type == SessionItemType.Weapon)
        {
            // ARC-SCRIPT-4039 (IV110): the worn weapon chosen again stays on and runs nothing.
            var held = session.QueryNpcEffects(target)!.Entries.ToArray();
            var again = session.RewieldNpc(session.Version, percival, allSlots: false, world);
            Assert.AreEqual((GameSessionDisposition.NoChange, 0), (again.Disposition, again.Steps.Count), "chosen again");
            CollectionAssert.AreEqual(held, session.QueryNpcEffects(target)!.Entries.ToArray());
        }

        if (added is not null)
        {
            var effects = session.QueryNpcEffects(target)!.Entries.Select(effect => effect.Number).ToList();
            foreach (var effect in effectsBefore) effects.Remove(effect);
            Assert.AreEqual(added, string.Join(",", effects), "the wield-on's effects");
        }
        var planned = session.RewieldNpcAtLine(new(snapshot.RuntimeMap), target, percival, combat.StoredStats(percival)!, inventory.ItemScripts(session)!);
        Assert.AreEqual(GameSessionFailure.None, planned.Failure, "rewield");
        CollectionAssert.AreEqual(new[] { (SessionScriptPoint.WieldOff, (int?)scripts[SessionScriptPoint.WieldOff]), (SessionScriptPoint.WieldOn, (int?)scripts[SessionScriptPoint.WieldOn]) },
            planned.Runs!.Runs.Where(run => run.Attachee == entity).Select(run => (run.Point, run.Run.Script)).ToArray());
        shown.ApplyItemScriptHandUps();
        if (rewielded is not null)
        {
            var effects = session.QueryNpcEffects(target)!.Entries.Select(effect => effect.Number).ToList();
            foreach (var effect in effectsBefore) effects.Remove(effect);
            Assert.AreEqual(rewielded, string.Join(",", effects), "the effects after the rewield");
        }

        var taken = session.TakeItemFromNpc(session.Version, percival, entity, inventory.InsertCheck, inventory.ItemScripts(session), unwield: true, npcWearer: world.NpcWieldScripts(new(snapshot.RuntimeMap), percival));
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (taken.Disposition, taken.Failure), "take back");
        CollectionAssert.Contains(taken.Scripts.Select(run => (run.Point, run.Run.Script)).ToArray(), (SessionScriptPoint.WieldOff, (int?)scripts[SessionScriptPoint.WieldOff]));
        if (left is not null)
        {
            var effects = session.QueryNpcEffects(target)!.Entries.Select(effect => effect.Number).ToList();
            foreach (var effect in effectsBefore) effects.Remove(effect);
            Assert.AreEqual(left, string.Join(",", effects), "the effects after the take back");
        }
    }

    // ARC-SCRIPT-4042 (IV104) opt-in (DAT_ROOT): the installed ring 8077 (wield on 28012, effect 118, dexterity + 1) on an installed NPC whose melee stands at its cap (Roseborough inn, prototype 17166,
    // dexterity 17: 19 of 20): the weapon choice that follows reads the level under the new cap, so the ring is no longer given up.
    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    public void An_installed_ring_that_raises_dexterity_over_a_capped_melee_level_is_worn()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in capped-skill ring check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var result = AreaLoadOperation.Execute(1, TerrainViewerArguments.Parse(["--mode", "crash-site-area",
            "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
            "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "roseborough inn2", "--area-map-sector", $"{238 >> 6},{101 >> 6}"]), default);
        var snapshot = result.Area!.Snapshot;
        var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
        var npc = AreaUseScriptHost.EntityId(snapshot.Objects.Single(o => o.WorldX == 238 && o.WorldY == 101 && CombatFieldReader.Read(o).Fields?.Critter is not null));
        var ring = prototypes.Item(8077)!;
        using var session = ConversationSessionFixture.CreateWithHero(snapshot.RuntimeMap);
        var inventory = new AreaInventoryHost([build.Map!], scripts: content) { EffectRules = AreaInsertDestroyOriginalTests.InstalledEffects(root) };
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        var combat = new AreaCombatHost(inventory, session: () => session);
        var shown = new AreaUseScriptHost(session, build.Map!.RuntimeMap, snapshot.Objects, [build.Map], content,
            new AreaScriptWorld(() => new Arcanum.Simulation.Movement.CellCoord(10, 20), _ => false, _ => null, () => null,
                NpcStats: other => combat.Critter(other)?.Target is { } target && combat.StoredStats(other) is { } stats ? new(target, stats) : null));
        inventory.ShownScripts = () => shown;
        var data = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;
        var restock = new AreaRestockHost(session, inventory, data, new Screen());
        var world = new World(restock, combat, () => inventory.ItemScripts(session)!);
        var critter = combat.Critter(npc)!;
        var chooser = critter.Chooser(critter.Loaded);
        Assert.AreEqual((19, 20), (chooser.MeleeLevel, chooser.Uncapped!.Value.Melee), "melee stands at the cap of its dexterity");

        session.AttachItemWeights(prototype => prototypes.Item(prototype)?.Weight);
        var made = session.CreateItemForHero(session.Version, ring.Kind, inventory.InsertCheck, inventory.ItemScripts(session));
        Assert.AreEqual(GameSessionFailure.None, made.Failure, "create");
        session.AttachItemScripts(prototype => prototypes.Item(prototype)?.Scripts);
        Assert.AreEqual(GameSessionFailure.None, session.GiveItemToNpc(session.Version, npc, made.Item!, inventory.InsertCheck, scripts: inventory.ItemScripts(session)).Failure, "give");
        shown.ApplyItemScriptHandUps();
        var wield = session.RewieldNpc(session.Version, npc, allSlots: true, world);
        Assert.AreEqual(GameSessionFailure.None, wield.Failure, "wield");
        shown.ApplyItemScriptHandUps();
        Assert.IsTrue(session.QueryNpcWorn(npc)?.Worn.Any(worn => worn.Item == made.Item) == true, string.Join("; ", wield.Steps.Select(step => $"{step.Slot} {step.Wielded} {step.Unsupported} {step.Failure}")));
        CollectionAssert.Contains(session.QueryNpcEffects(critter.Target)!.Entries.Select(effect => effect.Number).ToArray(), 118);
    }
}
