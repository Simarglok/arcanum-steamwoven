using Arcanum.Data;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>Opt-in ARC-WORLD-4186 check (<c>DAT_ROOT</c>, the game folder, and <c>ARC_SAVE_4186</c>, a save of the owner's 2026-12-06 bug reports: local only, never committed): Virgil carried from his
/// main-map window to another map still holds what the hero gave him, worn and carried, as his home map's holder lists it. Only numbers and outcomes are printed.</summary>
[TestClass]
public sealed class AreaFollowerItemsAcrossMapsRealDataTests
{
    private const int ScriptsField = 31, LocationField = 1, VirgilDialog = 1324;

    [TestMethod, TestCategory("RealData")]
    public void Virgil_keeps_the_items_the_hero_gave_him_on_another_map()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root || Environment.GetEnvironmentVariable("ARC_SAVE_4186") is not { Length: > 0 } savePath)
        { Assert.Inconclusive("DAT_ROOT and ARC_SAVE_4186 are required for the opt-in check; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var main = catalog.Maps.Single(map => map.Name.Equals("arcanum1-024-fixed", StringComparison.OrdinalIgnoreCase));
        var found = main.SectorFiles.SelectMany(c => catalog.ReadSector(main, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(main).Objects)
            .First(placed => placed.Fields.TryGetValue(ScriptsField, out var scripts) && scripts.Elements.Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && e.Words[2] == VirgilDialog));
        var location = found.Fields[LocationField].Number!.Value;
        var at = new CellCoord((int)(location & 0xFFFFFFFF), (int)(location >> 32));
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", Path.Combine(root, "modules", "Arcanum.dat"), "--resource", Path.Combine(root, "arcanum2.dat"),
            "--source-id", "map-test", "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", "Arcanum1-024-fixed"]);

        // What the save says each follower holds and wears.
        using var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllText(savePath));
        var savedInventory = saved.RootElement.GetProperty("inventory");
        string[] Held(string npc) => [.. savedInventory.GetProperty("npcs").EnumerateArray().Where(n => n.GetProperty("npc").GetString() == npc)
            .SelectMany(n => n.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("entity").GetString()!))];
        string[] WornOf(string npc) => [.. savedInventory.GetProperty("npcWorn").EnumerateArray().Where(n => n.GetProperty("npc").GetString() == npc)
            .SelectMany(n => n.GetProperty("worn").EnumerateArray().Select(w => w.GetProperty("item").GetString()!))];
        var snapshot0 = GameSessionSnapshotCodec.TryDecode(File.ReadAllText(savePath)).Snapshot!;
        var followers = snapshot0.Party.Followers.Select(f => f.Entity).Where(entity => Held(entity).Length > 0).ToArray();
        Assert.IsTrue(followers.Length > 0, "the save holds a follower with items");
        var data = AreaBarterData.Load(Path.Combine(root, "modules", "Arcanum.dat")).Data!;

        // The hero stands on the map the save is on, on the other map of the reports and on the first again: each stand is a map change, so a new host reads the follower's home map again.
        foreach (var virgil in followers)
        foreach (var stand in new int?[] { null, 18, 1, 18 })
        {
            var snapshot = GameSessionSnapshotCodec.TryDecode(File.ReadAllText(savePath)).Snapshot!;
            var restored = GameSessionOwner.Restore(snapshot, new(snapshot.Identity, snapshot.Clock.Profile, new OwnerEpoch(Guid.NewGuid())));
            Assert.AreEqual(GameSessionFailure.None, restored.Failure);
            using var session = restored.Owner!;
            if (stand is { } map && map != session.QueryActor().Map.RuntimeMap)
                Assert.AreEqual(GameSessionDisposition.Changed, session.PlaceActor(session.Version, session.QueryActor() with { Map = new SessionMapId(map) }).Disposition);
            var records = new AreaMapRecords(launch, near: m => AreaVisitors.HomeWindow(session, m), nearEntity: (m, entity) => AreaCompanionPlacement.HomeCell(session, new(m), entity));
            var inventory = new AreaInventoryHost([], records: records);
            Assert.AreEqual(GameSessionFailure.None, inventory.Attach(session));
            inventory.AttachCompanionHome(session, virgil, 1);
            var holder = session.QueryNpcHolder(virgil);
            Assert.IsNotNull(holder, "his home map's holder is attached");
            var held = Held(virgil);
            var worn = WornOf(virgil);
            var listed = holder.Value.Holder.Items.ToDictionary(item => item.Entity, item => item.Facts.Worn);
            CollectionAssert.AreEquivalent(held, listed.Keys.ToArray(), $"his list, hero on map {session.QueryActor().Map.RuntimeMap}");
            CollectionAssert.AreEquivalent(worn, listed.Where(pair => pair.Value).Select(pair => pair.Key).ToArray(), "what he wears");

            // What the exchange window shows for him: his carried items on the grid, his worn items on the doll, none lost.
            var merchant = new AreaBarterMerchant(virgil, "Virgil", 100, false, false, data.BuyList(1), true);
            var view = new AreaBarter(session, inventory, data, merchant, () => 50, _ => true, (entity, _) => entity).View();
            CollectionAssert.AreEquivalent(held.Except(worn).ToArray(), view.Wares.Select(line => line.Entity).ToArray(), "the grid");
            CollectionAssert.AreEquivalent(worn, view.WornWares.Select(line => line.Entity).ToArray(), "the doll");
            Console.WriteLine($"ARC-WORLD-4186 hero-map={session.QueryActor().Map.RuntimeMap} items={held.Length} worn={worn.Length} grid={view.Wares.Count} doll={view.WornWares.Count}");
        }
    }
}
