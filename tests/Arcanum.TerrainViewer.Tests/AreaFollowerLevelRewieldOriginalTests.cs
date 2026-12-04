using Arcanum.Data.Content;
using Arcanum.Session;
using Arcanum.Simulation.Character;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

// ARC-SCRIPT-4021 (ledger IV101, IV102) opt-in (DAT_ROOT): the installed Virgil (auto-level scheme 91, which spends points on spells) wearing an item with wield scripts the hero made and gave: his level update rewields
// him after each magick or tech point write, each rewield running the item's wield-off and wield-on scripts.
[TestClass]
public sealed class AreaFollowerLevelRewieldOriginalTests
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
    [DataRow(6084, false)]
    [DataRow(8068, true)]
    public void The_installed_virgil_is_rewielded_by_each_point_his_level_buys(int number, bool missed)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in follower rewield check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        var result = AreaMadeItemMovesOriginalTests.LoadAt(root, 92959, 82594);
        var snapshot = result.Area!.Snapshot;
        var build = AreaInventoryMap.Build(snapshot, result.AreaStepSnapshot!);
        var virgil = AreaUseScriptHost.EntityId(snapshot.Objects.Single(o => o.WorldX == 92959 && o.WorldY == 82594 && AreaUseScriptHost.LoadedSlot(o, 9)?.Script == 1324));
        var item = prototypes.Item(number)!;
        var scripts = item.Scripts.Where(s => s.Script > 0).ToDictionary(s => s.Point, s => s.Script);
        Assert.IsTrue(scripts.ContainsKey(SessionScriptPoint.WieldOn) && scripts.ContainsKey(SessionScriptPoint.WieldOff));
        var hero = AreaStartingHero.Load(Path.Combine(root, "modules", "Arcanum.dat"), AreaStartingHero.Find("half-elf-male")!);
        Assert.IsNotNull(hero.AutoLevel, hero.Detail);
        using var session = AreaTransitionCoordinator.CreateSession(ConversationSessionFixture.Clock, Guid.NewGuid(), Guid.NewGuid(), AreaGridSession.Cell(AreaGridSession.Spawn), snapshot.RuntimeMap, hero).Owner!;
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

        var made = session.CreateItemForHero(session.Version, item.Kind, inventory.InsertCheck, inventory.ItemScripts(session));
        Assert.AreEqual(GameSessionFailure.None, made.Failure, "create");
        session.AttachItemScripts(prototype => prototypes.Item(prototype)?.Scripts);
        Assert.AreEqual(GameSessionFailure.None, session.GiveItemToNpc(session.Version, virgil, made.Item!, inventory.InsertCheck, scripts: inventory.ItemScripts(session)).Failure, "give");
        shown.ApplyItemScriptHandUps();
        var wield = session.RewieldNpc(session.Version, virgil, allSlots: true, world);
        Assert.AreEqual(GameSessionFailure.None, wield.Failure, "wield");
        shown.ApplyItemScriptHandUps();
        Assert.IsTrue(session.QueryNpcWorn(virgil)?.Worn.Any(worn => worn.Item == made.Item) == true, string.Join("; ", wield.Steps.Select(step => $"{step.Slot} {step.Wielded} {step.Unsupported} {step.Failure}")));

        (SessionNpcAdvancement Loaded, AdvancementModifiers Modifiers)? Sheet(string entity) => AreaAdvancement.Npc(entity, combat.Fields(entity)!, hero.Effects!);
        var sheet = Sheet(virgil)!.Value;
        Assert.AreEqual(91, sheet.Loaded.AutoLevelScheme);
        var step = new FollowerLevelStep(sheet.Loaded.Sheet.Level, sheet.Loaded.Sheet.Level + 12);
        SessionNpcWieldScripts? Wield(string entity) => world.NpcWieldScripts(new(snapshot.RuntimeMap), entity);
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, virgil).Disposition);
        if (missed)
        {
            Assert.AreEqual(GameSessionDisposition.Changed, session.WaitParty(session.Version, virgil).Disposition);
            Assert.AreEqual(GameSessionDisposition.Changed, session.DeferFollowerLevel(session.Version, virgil, step).Disposition);
        }
        var before = session.Version.Revision;
        var up = missed
            ? AreaAdvancement.ApplyMissed(session, Sheet, Wield).Single()
            : AreaAdvancement.LevelFollowers(session, new SessionExperienceAward(0, 12, 0, step), Sheet, _ => new(false, null), Wield).Raised.Single();
        var writes = up.Scheme!.PointWrites.Length;
        Console.WriteLine($"ARC-SCRIPT-4021 item={number} level={up.Record!.Sheet.Level} purchases={string.Join(",", up.Scheme.Purchases.Select(p => p.Track))} writes={writes}");
        Assert.AreEqual((GameSessionDisposition.Changed, GameSessionFailure.None), (up.Disposition, up.RewieldFailure));
        // IV101: a tech skill point and a spell, so two rewields.
        Assert.AreEqual(2, writes);
        // One revision for each write's sheet, one for each rewield's changes, one for the level.
        Assert.AreEqual(before + 2 * writes + 1, up.Version.Revision);
        shown.ApplyItemScriptHandUps();
    }
}
