using System.Globalization;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.World.Tests;

/// <summary>
/// ARC-MAGIC-5646 opt-in census (<c>DAT_ROOT</c>, ledger VL10): where the installed maps hold the scripts whose vicinity loop is left at a critter it does not look for, so that the order inside a sector decides whom they meet, and
/// which map NPC of the name the loop looks for stands near. Numbers only: scripts, points, maps by index, cells, names by number.
/// </summary>
[TestClass]
public sealed class SectorEntryOrderCensus5646RealDataTests
{
    private const int LocationSlot = 1, NameSlot = 21, ScriptSlot = 31, Npc = 16;

    // The heartbeat and dying pairs with the name each looks for, and the tile script that looks for the PC.
    private static readonly Dictionary<int, int> Leaders = new() { [30117] = 6675, [30118] = 6675, [30119] = 6677, [30120] = 6677, [30124] = 6678, [30125] = 6678, [30126] = 6679, [30127] = 6679 };

    [TestMethod, TestCategory("RealData")]
    public void The_installed_places_of_the_loops_an_unlooked_for_critter_ends_are_known()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in census; this is not a synthetic pass."); return; }
        using var stack = ContentStack.Open(ContentMountPlan.Discover(root).Plan!).Stack!;
        var catalog = WorldCatalog.Open(stack);
        var prototypes = new Dictionary<int, WorldObject?>();
        WorldObject? Prototype(int number) => prototypes.TryGetValue(number, out var known) ? known : prototypes[number] = catalog.ReadPrototype(number).Prototype;
        WorldFieldValue? Field(WorldObject placed, int slot) => placed.Fields.TryGetValue(slot, out var own) ? own : placed.PrototypeNumber is { } number ? Prototype(number)?.Fields.GetValueOrDefault(slot) : null;
        var rows = new List<string>();
        foreach (var map in catalog.Maps)
        {
            var sectors = map.SectorFiles.Select(c => (Coordinate: c, catalog.ReadSector(map, c).Sector)).ToArray();
            foreach (var (coordinate, sector) in sectors)
                foreach (var tile in (sector?.TileScripts ?? []).Where(t => t.Count >= 5 && t[4] == 1387))
                    rows.Add(string.Create(CultureInfo.InvariantCulture, $"1387 tile {map.Name} {coordinate.X * 64 + tile[1] % 64},{coordinate.Y * 64 + tile[1] / 64}"));
            var placed = sectors.SelectMany(s => s.Sector?.Objects ?? []).Concat(catalog.ReadMobiles(map).Objects).Where(o => o.Type == Npc && o.Fields.ContainsKey(LocationSlot)).ToArray();
            foreach (var npc in placed)
                foreach (var attachment in Field(npc, ScriptSlot)?.Elements ?? [])
                {
                    if (attachment.Words.Count != 3 || !Leaders.TryGetValue((int)attachment.Words[2], out var leader)) continue;
                    var (x, y) = At(npc);
                    var near = placed.Where(o => Field(o, NameSlot)?.Number == leader && Math.Abs(At(o).X - x) <= ScrWorld.VicinityReach && Math.Abs(At(o).Y - y) <= ScrWorld.VicinityReach).Select(o => $"{At(o).X},{At(o).Y}");
                    rows.Add(string.Create(CultureInfo.InvariantCulture, $"{attachment.Words[2]} point {attachment.Key} {map.Name} {x},{y} leader {string.Join(" ", near)}"));
                }
        }
        foreach (var number in catalog.PrototypeNumbers)
            foreach (var attachment in Prototype(number)?.Fields.GetValueOrDefault(ScriptSlot)?.Elements ?? [])
                if (attachment.Words.Count == 3 && Leaders.ContainsKey((int)attachment.Words[2])) rows.Add(string.Create(CultureInfo.InvariantCulture, $"{attachment.Words[2]} point {attachment.Key} prototype {number}"));
        foreach (var row in rows.Order(StringComparer.Ordinal)) Console.WriteLine("ARC-MAGIC-5646 " + row);
        // The tile script lies on 117 tiles inside one sector of the main map.
        var tiles = rows.Where(r => r.StartsWith("1387 ", StringComparison.Ordinal)).Select(r => r.Split(' ')[^1].Split(',')).Select(c => (X: int.Parse(c[0], CultureInfo.InvariantCulture) >> 6, Y: int.Parse(c[1], CultureInfo.InvariantCulture) >> 6)).ToArray();
        Assert.AreEqual((117, 1), (tiles.Length, tiles.Distinct().Count()));
        // The five followers of the leader 6677 in a cave, on both sides of a sector border one tile from it; the pair for 6679 stands where no critter of the name is near; the other two pairs have a prototype and no placed holder.
        string Holders(int script) => string.Join(" ", rows.Where(r => r.StartsWith($"{script} ", StringComparison.Ordinal) && !r.Contains("prototype", StringComparison.Ordinal))
            .Select(r => r[(r.LastIndexOf(" leader", StringComparison.Ordinal) is var at ? r.LastIndexOf(' ', at - 1) + 1 : 0)..].Replace(" leader ", ">", StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        foreach (var script in new[] { 30119, 30120 }) Assert.AreEqual("25,60>26,63 26,66>26,63 28,60>26,63 30,63>26,63 30,66>26,63", Holders(script));
        foreach (var script in new[] { 30126, 30127 }) Assert.AreEqual("420,287> 424,288> 425,284> 429,285> 433,290>", Holders(script));
        foreach (var script in new[] { 30117, 30118, 30124, 30125 }) Assert.AreEqual("", Holders(script));
    }

    /// <summary>
    /// The installed tile script 1387 (VL11) on its own tile, run for the critter 6580 that enters it, with the hero and a follower near who came into the sector after the hero: quest 1079 is completed in Steamwoven, and not in Original, where the
    /// loop meets the follower first and leaves. Without a follower both complete it.
    /// </summary>
    [TestMethod, TestCategory("RealData")]
    [DataRow(true, true, true)]
    [DataRow(false, true, false)]
    [DataRow(true, false, true)]
    [DataRow(false, false, true)]
    public void The_installed_tile_script_completes_its_quest_for_a_hero_with_a_follower_in_Steamwoven_only(bool steamwoven, bool follower, bool completed)
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in check; this is not a synthetic pass."); return; }
        const int map = 1, quest = 1079;
        using var content = ConversationSessionFixture.Scripts(root);
        using var session = ConversationSessionFixture.CreateWithHero();
        Assert.AreEqual(GameSessionDisposition.Changed, session.SetQuestState(session.Version, quest, SessionQuestState.Accepted).Disposition);
        CellCoord tile = new(75470, 20050), hero = new(75474, 20052), behind = new(75475, 20052);
        AreaObjectRecord Critter(int index, CellCoord cell, int name) => AreaHeartbeatScriptTests.Row(index, Npc, 0) is var row
            ? row with { WorldX = cell.X, WorldY = cell.Y, EffectiveFields = [.. row.EffectiveFields, new(NameSlot, AreaPresence.Value, AreaValueOrigin.Instance, name, [], null)] } : null!;
        AreaObjectRecord walker = Critter(2, tile, 6580), companion = Critter(3, behind, 6400);
        var entries = new AreaSectorEntries();
        (string, CellCoord)[] party = follower ? [(AreaUseScriptHost.EntityId(companion), behind)] : [];
        entries.ObserveLoaded(AreaUseScriptHost.EntityId(walker), tile, tile);
        entries.Admit(null, new(75450, 20052));
        foreach (var (entity, _) in party) entries.Admit(entity, new(75450, 20053));
        // The hero crosses into the sector, then the follower behind it.
        entries.Observe(null, hero);
        foreach (var (entity, cell) in party) entries.Observe(entity, cell);
        var host = new AreaUseScriptHost(session, map, [walker], [], content, new AreaScriptWorld(() => hero, _ => false, _ => null, () => null, CritterCell: critter => critter.Code == AreaUseScriptHost.EntityId(companion) ? behind : null,
            Companions: () => follower ? [new(AreaUseScriptHost.EntityId(companion), companion, map)] : [], SectorEntries: () => entries));
        var placed = new MapPlacedScript(MapTransitionTrigger.TileEntry, new(1179, 313), (tile.Y & 63) * 64 + (tile.X & 63), new(tile.X, tile.Y), 0, 0, 1387);
        var ran = host.RunPlaced(placed, steamwoven ? ScrRuleProfile.Steamwoven : ScrRuleProfile.Original, triggerer: new(map, AreaUseScriptHost.EntityId(walker)));
        Assert.AreEqual(AreaScriptedUseOutcome.NoTeleport, ran.Outcome, ran.Detail);
        Assert.AreEqual(completed ? SessionQuestState.Completed : SessionQuestState.Accepted, session.QueryQuest(quest)!.Value.State);
    }

    private static (long X, long Y) At(WorldObject placed) => (placed.Fields[LocationSlot].Number ?? 0) is var at ? (at & 0xFFFFFFFF, at >> 32) : default;
}
