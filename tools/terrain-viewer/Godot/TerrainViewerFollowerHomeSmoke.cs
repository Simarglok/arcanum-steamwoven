using Arcanum.Data.Traversal;
using Arcanum.Session;
using Arcanum.Simulation.Party;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

public partial class ViewerToolsApp
{
    // ARC-DEV-4418: the stage "follower-home" is the visitor's barter window alone (the homecoming of the follower and, ARC-DEV-4527, of the led NPC runs headless).
    // ARC-DEV-116 (MIG11 S5, B09, smoke plan SM29) native observation (only when named, inside the transfer stage's carry, with --hero): the companion the follow smoke carried to the destination is a visitor there.
    private void SendAreaMapFormerFollowerHome()
    {
        static void Require(bool value, string why)
        {
            if (value) return;
            GD.Print("ARC-DEV-116 follower-home smoke FAIL: " + why);
            throw new InvalidOperationException("AREA_MAP_FOLLOWER_HOME_FAILED");
        }
        if (_smokeCompanion is not { } entity || _areaSession is not { } session || session.QueryHero() is null
            || _areaCompanions?.Companions.SingleOrDefault(c => c.Entity == entity) is not { } companion || companion.Template.Home.RuntimeMap == CurrentAreaMap)
        { GD.Print($"ARC-DEV-116 native-smoke follower-home NONE (no visitor here: map {_readyMapName}, hero {_areaSession?.QueryHero() is not null})"); return; }
        // ARC-DEV-4418: the homecoming and the return trip of the follower (the marks, the notices, the forced pass, the ping, the place on its home map) are the headless QuestScenarioMapChangeRealDataTests
        // (A_released_follower_carried_to_another_map_goes_home_by_the_frames_ping, which also takes the hero back and checks the notice); the windowed stage keeps the visitor's barter window.
        CheckVisitorBarterSmoke(entity, session, Require);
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
