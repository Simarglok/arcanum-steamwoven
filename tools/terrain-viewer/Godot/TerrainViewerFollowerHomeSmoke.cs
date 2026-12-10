using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Party;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class TerrainViewerApp
{
    // ARC-DEV-351: the objects the opens of maps notified through their teleported marks (entity, map, cell), for the follower-home smoke.
    private readonly List<(string Entity, int Map, AreaStepCell Cell)> _teleportedNoticesForSmoke = [];

    // ARC-DEV-4418: the stage "follower-home" is now the visitor's barter window alone (the homecoming below runs headless for the follower; here only for the led NPC of ARC-AI-1695).
    // ARC-DEV-116 (MIG11 S5, B09, smoke plan SM29) native observation (only when named, inside the transfer stage's carry, with --hero): the companion the
    // follow smoke carried to the destination is a visitor there; the hero releases it, the destination's forced waypoint or standpoint pass (the fold's
    // first tick, driven here by the host's own steps) finds a leaderless NPC whose teleport map (the map the hero carried it from, FM6) is another map and
    // asks for its change of place there, and the frame's ping carries it out: it stands on its home map again, no longer on the destination, which
    // the hero never left.
    // ARC-AI-1695: with <paramref name="led"/> the same homecoming is checked for the NPC without a dialog the follow smoke force-joined next to the dialog companion (its own PASS line; no return trip follows).
    private void SendAreaMapFormerFollowerHome(string? led = null)
    {
        var tag = led is null ? "ARC-DEV-116 follower-home" : "ARC-AI-1695 led-home";
        void Require(bool value, string why)
        {
            if (value) return;
            GD.Print(tag + " smoke FAIL: " + why);
            throw new InvalidOperationException(led is null ? "AREA_MAP_FOLLOWER_HOME_FAILED" : "AREA_MAP_LED_HOME_FAILED");
        }
        if ((led ?? _smokeCompanion) is not { } entity || _areaSession is not { } session || session.QueryHero() is null
            || _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == entity) is not { } companion || companion.Template.Home.RuntimeMap == CurrentAreaMap)
        { GD.Print($"{tag.Replace(" ", " native-smoke ")} NONE (no visitor here: map {_readyMapName}, hero {_areaSession?.QueryHero() is not null})"); return; }
        var home = companion.Template.Home;
        // ARC-DEV-4418: the homecoming and the return trip of the follower (the marks, the notices, the forced pass, the ping, the place on its home map) are the headless QuestScenarioMapChangeRealDataTests
        // (A_released_follower_carried_to_another_map_goes_home_by_the_frames_ping, which also takes the hero back and checks the notice); the windowed stage keeps the visitor's barter window (ARC-WORLD-3118).
        if (led is null) { CheckVisitorBarterSmoke(entity, session, Require); return; }
        // ARC-DEV-351 (TG9, RL27): the carry gave it the original's teleported mark on this map; the open of this map took it off and notified it on the arrival cell.
        Require(session.QueryTeleportedMarks(new(CurrentAreaMap)).All(mark => mark.Entity != entity), "the open of the destination took the carried follower's mark off");
        Require(_teleportedNoticesForSmoke.Any(n => n.Entity == entity && n.Map == CurrentAreaMap), "the open notified the carried follower: " + string.Join(";", _teleportedNoticesForSmoke));
        Require(session.QueryTeleportMap(entity) == home.RuntimeMap,
            $"the carry gave it the map it left as its teleport map: {session.QueryTeleportMap(entity)?.ToString() ?? "none"} not {home.RuntimeMap}");
        var shown = CurrentAreaMap;
        _aiForSmoke = true;
        try
        {
            Require(session.LeaveParty(session.Version, entity, new PartyLeave(Force: true)).Disposition != GameSessionDisposition.Rejected, "the hero released the companion");
            BindAreaCompanions();
            Require(_areaCompanions?.Companions.Any(c => c.Entity == entity) == true, "the released companion still stands here: " + _areaCompanions?.Status());
            var host = AreaAiHostNow();
            Require(host is not null && host.RunCompanions.Contains(entity), "the AI host runs the free companion");
            // The tick's forced pass: the standpoint step only when the waypoint step did nothing (RL17).
            if (!host!.RunWaypoints(entity)) host.RunStandpoints(entity);
            var route = host.TraceOf(entity)?.Route;
            Require(route is not null && route.Contains("RequestTeleport", StringComparison.Ordinal) && route.Contains($"to map {home.RuntimeMap}", StringComparison.Ordinal),
                $"the forced pass asked for the change of place to its teleport map: {route} (hidden {host.Hidden(entity)}, stored object flags 0x{_combatHost?.Fields(entity)?.Object.Flags:X} written 0x{session.QueryObjectFlags(entity).Object(0):X} / all-set 0x{session.QueryObjectFlags(entity).Object(-1):X}, gone {host.Gone(entity)}, leader {host.Leader(entity) ?? "none"}, sleeping {host.Sleeping(entity)}, teleport map {session.QueryTeleportMap(entity)?.ToString() ?? "none"})");
            // The frame: the request waiting in the host is made and pinged.
            ProcessNpcChangeOfPlace(host);
            var where = AreaCompanionPlacement.Where(session, home, entity);
            Require(where.Error is null && where.Map == home, $"the companion's place is its home map again: map {where.Map.RuntimeMap} {where.Error} (route {host.TraceOf(entity)?.Route})");
            Require(_areaCompanions?.Companions.Any(c => c.Entity == entity) != true, "the destination's group no longer holds it");
            Require(session.QueryActor().Map.RuntimeMap == shown && CurrentAreaMap == shown, "the hero stays on the destination");
            Require(session.QueryChangeOfPlace() is null && !session.ChangeOfPlaceInProgress, "the slot is empty again");
            Require(session.QueryTeleportMap(entity) == home.RuntimeMap, "the tie to its map stays");
            // ARC-DEV-351 (TG9): sent home alone while its map is closed, it left the original's teleported mark there, on the cell it was written on; the open of that map notifies it.
            var mark = session.QueryTeleportedMarks(home).SingleOrDefault(m => m.Entity == entity);
            Require(mark.Entity == entity && (where.Placement is not { } placement || placement.World == mark.Cell), $"the homecoming left its teleported mark on the home map: {string.Join(";", session.QueryTeleportedMarks(home))}");
            GD.Print((led is null ? "ARC-DEV-116 native-smoke follower-home PASS " : "ARC-AI-1695 native-smoke led-home PASS ") + System.Text.Json.JsonSerializer.Serialize(new {
                Visitor = companion.Speaker.ScriptId, From = shown, Home = home.RuntimeMap, At = where.Placement is { } placed ? $"{placed.World.X},{placed.World.Y}" : "its stored cell",
                Route = route }));
        }
        finally
        {
            _aiForSmoke = false; RetireAiHost(); _aiHostStamp = null;
        }
    }

    // ARC-WORLD-3118 native observation (inside the follower-home stage, while the companion the carry brought is still the hero's follower): the visitor's
    // barter model (the dialog's trade and the portrait's Inventory open the same one) opens its window although the shown map's seed does not list it; the
    // session finds it on its home map's seed (QueryNpcHolder), where a lookup by the shown map alone ended in UnknownHolder.
    private void CheckVisitorBarterSmoke(string entity, GameSessionOwner session, Action<bool, string> require)
    {
        if (_conversationHost is not { } host) { GD.Print("ARC-WORLD-3118 native-smoke visitor-barter NONE (no talk host)"); return; }
        AdoptBarterData();
        if (_barterData is not { Data: not null }) { GD.Print($"ARC-WORLD-3118 native-smoke visitor-barter NONE (no barter data: {_barterData?.Status})"); return; }
        AdmitCompanionSpeakers();
        var index = host.Speakers.ToList().FindIndex(speaker => AreaConversationState.EntityId(speaker.Row) == entity);
        if (index < 0) { GD.Print("ARC-WORLD-3118 native-smoke visitor-barter NONE (the visitor is not a speaker of the shown host)"); return; }
        var holder = session.QueryNpcHolder(entity);
        require(holder is { } listed && listed.Map.RuntimeMap != CurrentAreaMap, $"the session lists the visitor on its home map, not on map {CurrentAreaMap}: {holder?.Map.RuntimeMap.ToString() ?? "no holder"}");
        var (barter, refusal) = BarterModel(host, entity, index, substitute: true, "ARC-WORLD-3118 visitor barter");
        require(barter is not null, "the visitor's barter model: " + refusal);
        OpenBarterWindow(barter!);
        require(BarterOpen, "the barter window opened for the visitor: " + _barterStatus);
        var view = barter!.View();
        var kept = holder!.Value.Holder.Items.Count(item => !item.Facts.Worn && item.Facts.Kind.Type != SessionItemType.Gold);
        require(view.Wares.Count <= kept && (kept == 0 || view.Wares.Count > 0), $"the window shows the visitor's own list: {view.Wares.Count} wares of {kept}");
        GD.Print("ARC-WORLD-3118 native-smoke visitor-barter PASS " + System.Text.Json.JsonSerializer.Serialize(new { Visitor = entity, Shown = CurrentAreaMap, Home = holder.Value.Map.RuntimeMap, Wares = view.Wares.Count, Listed = kept }));
        CloseBarterByPlayer();
    }
}
