using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    internal const string SceneryUseCode = "ARC-SCRIPT-3930";

    // The installed use scripts of seven placed sceneries of the start map that call an NPC's talk script (1575-1581): docs/research/ledger/scripts.md, ARC-SCRIPT-3930.
    private const int FirstSceneryTalkScript = 1583, LastSceneryTalkScript = 1589;

    /// <summary>
    /// ARC-SCRIPT-3930 (FR-SCRIPT-001) native observation (stage "scenery-use", only when named, with --hero, on the start map's window of those sceneries): a scenery whose use script leads to no transition is a use
    /// target (hover and click); a real left click on it from a few cells away walks the hero within the use range (goal 38), runs the script on the use node and opens the conversation the script asked for.
    /// </summary>
    private async Task RunAreaSceneryUseSmokeAsync()
    {
        for (long until = 0; _areaSession?.QueryHero() is not null && (!TalkMapActive || ExtraArt() is null) && SmokeWaiting(ref until);)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _mapTransfers is not { } transfers || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid || !TalkMapActive
            || UseScriptHost(area.Snapshot) is not { } host)
        { GD.Print($"{SceneryUseCode} native-smoke scenery-use SKIP (needs --hero, a map-mode session with dialog content)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"{SceneryUseCode} scenery-use smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_SCENERY_USE_SMOKE_FAILED");
        }
        var used = area.Snapshot.Objects.Select(row => (Row: row, Script: transfers.ScriptScenery(row.Key))).Where(s => s.Script != 0).ToArray();
        GD.Print($"{SceneryUseCode} scenery census map={_readyMapName} sceneries={used.Length} scripts={string.Join(",", used.Select(s => s.Script).Distinct().Order())}");
        var talking = used.Where(s => s.Script is >= FirstSceneryTalkScript and <= LastSceneryTalkScript).OrderByDescending(s => s.Script).ToArray();
        if (talking.Length == 0) { GD.Print($"{SceneryUseCode} native-smoke scenery-use SKIP map={_readyMapName} (no scenery with a talking use script in the window)"); return; }
        var target = talking[0];
        var key = target.Row.Key;
        long x = target.Row.WorldX!.Value, y = target.Row.WorldY!.Value;
        Require(IsAreaTrigger(key), $"the scenery of script {target.Script} is a use target");
        // A cell out of the use range, so the click has to walk the hero there first.
        long Distance(CellCoord cell) { var at = grid.Chart.ToWorld(cell); return Math.Max(Math.Abs(at.X - x), Math.Abs(at.Y - y)); }
        var from = ApproachCell(grid, x, y, 6, cell => Distance(cell) > AreaUseRule.UseRange + 1);
        Require(from is not null, $"a cell {AreaUseRule.UseRange + 2} to 6 cells from the scenery of script {target.Script}");
        var focused = _worldFocused; var simulatedFocus = _worldFocusSimulationForSelfTest; var takes = _smokeTakesScriptedConversations;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; _smokeTakesScriptedConversations = true;
        try
        {
            AreaSmokePlace(new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart), from!.Value);
            Require(!ConversationOpen, "no conversation before the click");
            var command = area.Plan.Commands.Single(c => c.Identity == key);
            AreaSmokeClick(await AreaSmokeTriggerPointAsync(command));
            Require(!ConversationOpen && HeroRunsHost()?.UseRun is not null, $"the click starts the use goal, not the script at once: {_areaUseStatus}");
            AreaSmokeFramesUntilConversation(200);
            Require(_worldActor.Session is AreaGridSession now && Distance(now.State.CommittedCell) <= AreaUseRule.UseRange, "the hero walked within the use range");
            Require(ConversationOpen, $"the script's conversation opened: {_areaUseStatus}; {_conversationNotice}");
            var status = _areaUseStatus;
            EndConversation();
            GD.Print($"ARC-SCRIPT-3930 native-smoke scenery-use PASS {System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Sceneries = used.Length, target.Script, Cell = new[] { x, y }, Status = status })}");
        }
        finally
        {
            if (ConversationOpen) EndConversation();
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; _smokeTakesScriptedConversations = takes;
        }
    }
}
