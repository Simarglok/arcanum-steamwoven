using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Movement;
using Arcanum.Session;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.TerrainViewer.Tests;

// ARC-WORLD-4166 opt-in (DAT_ROOT): the installed Virgil stripped of what he wears, then given an armour and a weapon by the hero, wears them at his next best-items wield.
[TestClass]
public sealed class AreaFollowerGivenWieldOriginalTests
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

    private const int ScriptsField = 31, LocationField = 1, VirgilDialog = 1324, DocDialog = 1280;

    [TestMethod, TestCategory("RealData"), TestCategory("WholeInstall")]
    [DataRow(8062, 6071, false)]
    [DataRow(8062, 6071, true)]
    public void The_installed_virgil_wears_what_the_hero_gives_him(int armour, int weapon, bool awayWindow)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in follower given-wield check; this is not a synthetic pass."); return; }
        using var content = ConversationSessionFixture.Scripts(root);
        using var prototypes = new AreaPrototypeItems(ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!);
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var main = catalog.Maps.Single(map => map.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
        var objects = main.SectorFiles.SelectMany(c => catalog.ReadSector(main, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(main).Objects).ToArray();
        CellCoord Cell(int dialog)
        {
            var found = objects.First(placed => placed.Fields.TryGetValue(ScriptsField, out var scripts) && scripts.Elements.Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && e.Words[2] == dialog));
            var location = found.Fields[LocationField].Number!.Value;
            return new((int)(location & 0xFFFFFFFF), (int)(location >> 32));
        }
        var at = Cell(VirgilDialog);
        var away = Cell(DocDialog);
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);
        var own = new AreaMapRecords(launch, near: _ => at).Load(1, CancellationToken.None).Map!;
        // The window the hero stands in (around Doc Roberts) does not list Virgil; with awayWindow false the shown map is Virgil's own window.
        var shown = awayWindow ? new AreaMapRecords(launch, near: _ => away).Load(1, CancellationToken.None).Map! : own;
        var virgil = own.Seed.Holders.Single(holder => own.Row(holder.Entity) is { Type: 16 } row && row.WorldX == at.X && row.WorldY == at.Y).Entity;
        Assert.AreEqual(!awayWindow, shown.TryGetRow(virgil, out _));

        using var session = ConversationSessionFixture.CreateWithHero(1);
        var inventory = new AreaInventoryHost([shown], scripts: content, records: new AreaMapRecords(launch, nearEntity: (_, _) => at)) { EffectRules = AreaInsertDestroyOriginalTests.InstalledEffects(root) };
        Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
        Assert.AreEqual(GameSessionDisposition.Changed, session.ForceJoinParty(session.Version, virgil).Disposition);
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetMapChange(session.Version, new(1), AreaCompanionPlacement.HomeKey(virgil),
            AreaCompanionPlacement.Encode(at, NeighborDirection.XPlus)).Disposition);
        inventory.AttachCompanionHome(session, virgil, 1);
        var barter = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;
        // The viewer's combat host reads an item the session made from its prototype's stored fields (CombatPrototype).
        var combat = new AreaCombatHost(inventory, barter.Prototype, () => session);
        var restock = new AreaRestockHost(session, inventory, barter, new Screen());
        var world = new World(restock, combat, () => inventory.ItemScripts(session)!);
        session.AttachItemScripts(prototype => prototypes.Item(prototype)?.Scripts);
        session.AttachItemWeights(prototype => prototypes.Item(prototype)?.Weight);
        Assert.IsNotNull(combat.Critter(virgil), "the combat host reads him by identity");

        // What he holds is taken away as the barter window's buy does.
        foreach (var held in session.QueryNpcHolder(virgil)!.Value.Holder.Items.ToArray())
        {
            var off = session.TakeItemFromNpc(session.Version, virgil, held.Entity, inventory.InsertCheck, inventory.ItemScripts(session), unwield: true, npcWearer: world.NpcWieldScripts(new(1), virgil));
            Console.WriteLine($"ARC-WORLD-4166 strip {off.Disposition} {off.Failure}");
        }
        var given = new List<string>();
        foreach (var number in new[] { armour, weapon })
        {
            var made = session.CreateItemForHero(session.Version, prototypes.Item(number)!.Kind, inventory.InsertCheck, inventory.ItemScripts(session));
            Assert.AreEqual(GameSessionFailure.None, made.Failure, "create");
            Assert.AreEqual(GameSessionFailure.None, session.GiveItemToNpc(session.Version, virgil, made.Item!, inventory.InsertCheck, scripts: inventory.ItemScripts(session)).Failure, "give");
            given.Add(made.Item!);
        }
        // The receipt only marks the NPC (flag 0x40, ledger FG2); its next AI gate does the wield.
        Assert.IsTrue(session.QueryDanger(virgil).Flags.HasFlag(Arcanum.Simulation.Ai.DangerFlags.CheckWield), "the gift marked the follower for a re-wield");
        var wield = session.RewieldNpc(session.Version, virgil, allSlots: true, world);
        Console.WriteLine($"ARC-WORLD-4166 wield {wield.Disposition} {wield.Failure} " + string.Join("; ", wield.Steps.Select(step => $"{step.Slot} on={step.Wielded}")));
        Assert.AreEqual(GameSessionFailure.None, wield.Failure, "wield");
        var wearing = session.QueryNpcWorn(virgil)?.Worn.Select(worn => worn.Item).ToArray() ?? [];
        CollectionAssert.IsSubsetOf(given, wearing, "both given items are worn");

        // ARC-RENDER-4174 (BA1, BA7): his body shows the art of the armour he wears now, in his own window and in another one (the row is his home map's, the session answers by identity).
        var row = own.Row(virgil)!;
        var art = AreaNpcWornArt.Changed(row, virgil, session, item => combat.HeldItemFields(session, virgil, item)?.Item?.UseArtFragment);
        Assert.IsNotNull(art, "his body art follows the armour he was given");
        Console.WriteLine($"ARC-RENDER-4174 virgil worn art 0x{art:X8} (away window {awayWindow})");
    }
}
