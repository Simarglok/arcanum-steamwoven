using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Data.Scripts;
using Arcanum.Presentation.Scenario;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Arcanum.Presentation.Tests;

/// <summary>
/// Opt-in ARC-DEV-4734 scenario (<c>DAT_ROOT</c>; viewer rules slice S4): the retired windowed smoke stage <c>script-triggers</c> (ARC-DEV-2816, epic #2814), headless over the kit's world on the start map. It fails when an
/// installed script a host is meant to run is refused or does not run at a trigger Steamwoven hosts: every tile script of the window the placed set admits from line 0 (up to a dozen) runs for the hero and for an NPC of the
/// shown map (up to four), and every written item (object type 13) with an admitted use script runs it. The opening talk (TQ13/TQ27) is <see cref="QuestScenarioOpeningTalkRealDataTests"/>.
/// </summary>
[TestClass]
public sealed class QuestScenarioScriptTriggersRealDataTests
{
    private const string Map = "Arcanum1-024-fixed";
    private const int MaxScripts = 12, MaxNpcScripts = 4, WrittenItemType = 13;

    private static bool Failed(AreaScriptedUse? use) => use is null || use.Outcome is AreaScriptedUseOutcome.Refused or AreaScriptedUseOutcome.EffectsRejected or AreaScriptedUseOutcome.ContentUnavailable;

    [TestMethod, TestCategory("RealData")]
    public void Every_admitted_tile_and_written_item_script_of_the_start_window_runs()
    {
        if (Environment.GetEnvironmentVariable("DAT_ROOT") is not { Length: > 0 } root) { Assert.Inconclusive("DAT_ROOT is required for the opt-in scenario; this is not a synthetic pass."); return; }
        CellCoord start;
        using (var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan!).Stack!)
        {
            var at = MapList.Read(stack).OfType(MapListType.Start)!.Start!.Value;
            start = new(checked((int)at.X), checked((int)at.Y));
        }
        using var world = QuestWorld.Open(root, Map, start);
        world.StartAi();
        var transfers = world.Transfers!;
        var rules = world.Session.Rules.Scripts;
        bool Admitted(int script, ScrAdmissionSet set) => world.Content.Script(script) is { Status: ScriptContentStatus.Read, Program: { } program } && ScrAdmission.AdmitFrom(program, set, 0).IsAdmitted;

        // Tile scripts: the first tile of each distinct script the placed set admits.
        var tiles = transfers.ScriptTiles.Select(cell => (Cell: cell, Placed: transfers.TileScript(cell))).Where(t => t.Placed is { Script: > 0 } && Admitted(t.Placed.Script, AreaUseScriptHost.Admission))
            .OrderBy(t => t.Placed!.Script).ThenBy(t => t.Cell.Y).ThenBy(t => t.Cell.X).GroupBy(t => t.Placed!.Script).Select(g => g.First()).Take(MaxScripts).ToArray();
        Assert.IsTrue(tiles.Length > 0, $"the window has tile scripts the placed set admits ({transfers.ScriptTiles.Count} script tiles)");
        foreach (var (cell, placed) in tiles)
        {
            var use = transfers.PlacedRunner!(placed!, _ => null);
            Assert.IsFalse(Failed(use), $"the tile {cell.X},{cell.Y} script {placed!.Script} runs for the hero: {use?.Outcome} {use?.Detail}");
        }
        var npc = world.Area.Snapshot.Objects.Where(r => r.Type == 16).Select(AreaUseScriptHost.EntityId).FirstOrDefault();
        Assert.IsNotNull(npc, "the shown map has an NPC row");
        var npcRuns = 0;
        foreach (var (cell, placed) in tiles.Take(MaxNpcScripts))
        {
            if (transfers.EnterByCritter(cell, npc) is not { } use) continue;
            Assert.IsFalse(Failed(use), $"the tile {cell.X},{cell.Y} script {placed!.Script} runs for the NPC {npc}: {use.Outcome} {use.Detail}");
            npcRuns++;
        }
        // Written items: the use script of each distinct admitted script runs as the item use does.
        var items = world.Area.Snapshot.Objects.Where(r => r.Type == WrittenItemType && AreaUseScriptHost.LoadedSlot(r, ScrPoint.Use) is { Script: > 0 } slot && Admitted(slot.Script, AreaUseScriptHost.Admission))
            .GroupBy(r => AreaUseScriptHost.LoadedSlot(r, ScrPoint.Use)!.Value.Script).Select(g => g.First()).Take(MaxScripts).ToArray();
        foreach (var row in items)
        {
            var use = world.Use.RunItemUse(row.Key.RuntimeMap, AreaUseScriptHost.EntityId(row), rules);
            Assert.IsFalse(Failed(use), $"the written item {AreaUseScriptHost.EntityId(row)} use script {AreaUseScriptHost.LoadedSlot(row, ScrPoint.Use)!.Value.Script} runs: {use.Outcome} {use.Detail}");
        }
        // A half that played nothing is no guard: the scenario says so instead of passing.
        Assert.IsTrue(npcRuns > 0, $"an NPC of the shown map ran a tile script ({npc}, {tiles.Length} tile scripts)");
        Assert.IsTrue(items.Length > 0, "a written item of the window ran its use script");
        Console.WriteLine($"script-triggers tiles={tiles.Length} npcRuns={npcRuns} items={items.Length} scripts={string.Join(",", tiles.Select(t => t.Placed!.Script))}");
    }
}
