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

        var snapshot = GameSessionSnapshotCodec.TryDecode(File.ReadAllText(savePath)).Snapshot!;
        var restored = GameSessionOwner.Restore(snapshot, new(snapshot.Identity, snapshot.Clock.Profile, new OwnerEpoch(Guid.NewGuid())));
        Assert.AreEqual(GameSessionFailure.None, restored.Failure);
        using var session = restored.Owner!;
        var virgil = session.QueryParty().Followers.Single().Entity;
        var viewerStyle = new AreaMapRecords(launch, near: map => AreaVisitors.HomeWindow(session, map), nearEntity: (map, entity) => AreaCompanionPlacement.HomeCell(session, new(map), entity));
        Console.WriteLine($"ARC-WORLD-4186 homeCell={AreaCompanionPlacement.HomeCell(session, new(1), virgil)} homeWindow={AreaVisitors.HomeWindow(session, 1)} data-cell={at}");
        var inventory = new AreaInventoryHost([], records: viewerStyle);
        Console.WriteLine($"ARC-WORLD-4186 actor-map={session.QueryActor().Map.RuntimeMap} attach={inventory.Attach(session)}");
        Console.WriteLine($"ARC-WORLD-4186 before holder={(session.QueryNpcHolder(virgil) is { } b ? b.Holder.Items.Count.ToString() : "none")}");
        inventory.AttachCompanionHome(session, virgil, 1);
        var holder = session.QueryNpcHolder(virgil);
        Console.WriteLine($"ARC-WORLD-4186 after map={holder?.Map.RuntimeMap} items={holder?.Holder.Items.Count} worn={holder?.Holder.Items.Count(i => i.Facts.Worn)}");
        foreach (var item in holder?.Holder.Items ?? []) Console.WriteLine($"ARC-WORLD-4186 item={item.Entity[..Math.Min(14, item.Entity.Length)]} worn={item.Facts.Worn} kind={item.Facts.Kind.Type}");
        // What the save says Virgil holds and wears is what his home map's holder lists now, wherever the hero stands.
        using var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllText(savePath));
        var inventory4186 = saved.RootElement.GetProperty("inventory");
        var held = inventory4186.GetProperty("npcs").EnumerateArray().Where(n => n.GetProperty("npc").GetString() == virgil)
            .SelectMany(n => n.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("entity").GetString()!)).ToArray();
        var wornSaved = inventory4186.GetProperty("npcWorn").EnumerateArray().Where(n => n.GetProperty("npc").GetString() == virgil)
            .SelectMany(n => n.GetProperty("worn").EnumerateArray().Select(w => w.GetProperty("item").GetString()!)).ToArray();
        Assert.IsTrue(held.Length > 0, "the save holds items for Virgil");
        var listed = holder!.Value.Holder.Items.ToDictionary(item => item.Entity, item => item.Facts.Worn);
        foreach (var entity in held) Assert.IsTrue(listed.ContainsKey(entity), $"{entity} is on Virgil");
        foreach (var entity in wornSaved) Assert.IsTrue(listed.GetValueOrDefault(entity), $"{entity} is worn by Virgil");
        Console.WriteLine($"ARC-WORLD-4186 saved-items={held.Length} saved-worn={wornSaved.Length} listed={listed.Count} actor-map={session.QueryActor().Map.RuntimeMap}");
    }
}
