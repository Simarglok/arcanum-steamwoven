using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    internal const string DoorTalkCode = "ARC-SCRIPT-3934";

    // The installed door scripts that call an NPC's dialog point (docs/research/ledger/scripts.md, TZ45, TZ47): 1459 (two doors) on the start map's window, 1523 and 1527 further out.
    private static readonly int[] DoorTalkScripts = [1459, 1523, 1527];

    /// <summary>
    /// ARC-SCRIPT-3934 (FR-SCRIPT-001, ledger TZ47) native observation (stage "door-talk", only when named, with --hero, on the start map's window of the doors of script 1459): a real left click on an installed door whose
    /// use script calls an NPC's dialog point walks the hero within the use range (goal 38), runs the script on the use node and opens the conversation the script asked for (the viewer queue of
    /// <c>QueueScriptTalk</c>, which opens it at the next safe point).
    /// </summary>
    private async Task RunAreaDoorTalkSmokeAsync()
    {
        for (long until = 0; _areaSession?.QueryHero() is not null && (!TalkMapActive || ExtraArt() is null) && SmokeWaiting(ref until);)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (_areaSession is not { } session || session.QueryHero() is null || _areaPortals is not { } portals || _readyArea is not { } area || _worldActor.Session is not AreaGridSession grid || !TalkMapActive
            || UseScriptHost(area.Snapshot) is not { } host)
        { GD.Print($"{DoorTalkCode} native-smoke door-talk SKIP (needs --hero, a map-mode session with dialog content)"); return; }
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print($"{DoorTalkCode} door-talk smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_DOOR_TALK_SMOKE_FAILED");
        }
        var doors = portals.All
            .Select(p => (Portal: p, Script: area.Snapshot.Objects.FirstOrDefault(o => o.Key == p.Key) is { } row ? host.UseScriptOf(row) : 0))
            .Where(d => Array.IndexOf(DoorTalkScripts, d.Script) >= 0).OrderBy(d => d.Script).ThenBy(d => d.Portal.Entity, StringComparer.Ordinal).ToArray();
        GD.Print($"{DoorTalkCode} door census map={_readyMapName} doors={doors.Length} scripts={string.Join(",", doors.Select(d => d.Script).Distinct().Order())}");
        if (doors.Length == 0) { GD.Print($"{DoorTalkCode} native-smoke door-talk SKIP map={_readyMapName} (no door of script {string.Join(", ", DoorTalkScripts)} in the window)"); return; }
        var target = doors[0];
        var door = target.Portal;
        var key = door.Key;
        var row = area.Snapshot.Objects.First(o => o.Key == key);
        long x = row.WorldX!.Value, y = row.WorldY!.Value;
        // A cell out of the use range, so the click has to walk the hero there first.
        long Distance(CellCoord cell) { var at = grid.Chart.ToWorld(cell); return Math.Max(Math.Abs(at.X - x), Math.Abs(at.Y - y)); }
        var from = ApproachCell(grid, x, y, 6, cell => Distance(cell) > AreaUseRule.UseRange + 1);
        Require(from is not null, $"a cell {AreaUseRule.UseRange + 2} to 6 cells from the door of script {target.Script}");
        var focused = _worldFocused; var simulatedFocus = _worldFocusSimulationForSelfTest; var takes = _smokeTakesScriptedConversations;
        _worldFocusSimulationForSelfTest = true; _worldFocused = true; _smokeTakesScriptedConversations = true;
        // The door script asks the shown map's AI host for the critters near the door (its loop over everyone in the vicinity): the host is off in a smoke run, so on for this stage.
        _aiForSmoke = true;
        try
        {
            AreaSmokePlace(new AreaMapRuntime(area.Snapshot, grid.Snapshot, grid.Chart), from!.Value);
            Require(!ConversationOpen, "no conversation before the click");
            var decided = portals.Decide(session, door);
            var command = area.Plan.Commands.Single(c => c.Identity == key);
            PortalSmokeClockStart();
            AreaSmokeClick(await PortalPointAsync(command));
            Require(ShownHeroRunsHost?.UseRun is not null && !ConversationOpen, $"the click starts the hero's use goal, not the script at once: {_portalNotice}");
            // The hero's use goal walks it to the door and runs the script there (door script 1459 loops over the critters near it and calls one's dialog point): the frame clock is driven as the portal smoke's far press does.
            for (var i = 0; i < 600 && !ConversationOpen; i++)
            { _areaSmokeTime++; TickAreaClock(_portalSmokeHostMs += 100); WorldFrameForSelfTest(new(-1, default), new[] { StickLevel(default) }, .1, true, SimulationTime.At(_areaSmokeTime)); }
            var opened = ConversationOpen;
            Require(opened, $"the door script's conversation opened (door {door.Entity} decide={decided}): {_portalNotice}; {_conversationNotice}");
            Require(_worldActor.Session is AreaGridSession now && Distance(now.State.CommittedCell) <= AreaUseRule.UseRange, "the hero walked within the use range");
            var status = _portalNotice;
            EndConversation();
            GD.Print($"ARC-SCRIPT-3934 native-smoke door-talk PASS {System.Text.Json.JsonSerializer.Serialize(new { Map = _readyMapName, Doors = doors.Length, target.Script, Cell = new[] { x, y }, Status = status })}");
        }
        finally
        {
            if (ConversationOpen) EndConversation();
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
            _worldFocusSimulationForSelfTest = simulatedFocus; _worldFocused = focused; _smokeTakesScriptedConversations = takes;
        }
    }
}
