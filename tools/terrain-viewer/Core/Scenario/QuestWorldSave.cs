using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Core.Scenario;

/// <summary>
/// ARC-SCRIPT-4294: what a scenario needs to follow one NPC's heartbeat and to save and load the game: the heartbeats it watches (an event for each run of a watched script, by script id), the probes of
/// an NPC found by its heartbeat script (destroyed, its AI tick pending), and <see cref="SaveAndLoad"/>, which goes through the real quick save and quick load of the session (<see cref="AreaQuickSave"/>:
/// the snapshot codec and <c>GameSessionOwner.Restore</c>) and builds a new world over the loaded session, as the viewer builds its hosts over it. Listed in docs/workflow/quest-scenarios.md.
/// </summary>
public sealed partial class QuestWorld
{
    // The watched heartbeat scripts, each with the script its NPC starts with in the map data (ARC-SCRIPT-4312: an NPC whose heartbeat is changed to another script by its own first one is found by the first).
    private readonly Dictionary<int, int> _watchedHeartbeats = [];

    /// <summary>The runs of the heartbeat script <paramref name="script"/> are logged from now on as <c>heartbeat-run</c> events, and the NPC that has it is named by the script in the events (a heartbeat that runs on every tick is thousands of events, so only the watched scripts are).</summary>
    public void WatchHeartbeat(int script, int? startsAs = null)
    {
        _watchedHeartbeats[script] = startsAs ?? script;
        Name(HeartbeatNpc(script), script.ToString());
    }

    /// <summary>The entity of the shown map's NPC whose heartbeat script (the map data's) is <paramref name="script"/>.</summary>
    public string HeartbeatNpc(int script) => Map.Seed.Holders
        .Where(h => h.Kind == SessionHolderKind.Npc && Map.TryGetRow(h.Entity, out var row) && AreaUseScriptHost.LoadedSlot(row, ScrPoint.Heartbeat)?.Script == (_watchedHeartbeats.TryGetValue(script, out var start) ? start : script))
        .Select(h => h.Entity).FirstOrDefault() ?? throw new InvalidOperationException("QUEST_NO_HEARTBEAT_NPC " + script);

    /// <summary>Whether the session holds the NPC with the heartbeat <paramref name="script"/> as destroyed.</summary>
    public bool IsDestroyed(int script) => AreaUseScriptHost.Destroyed(Session, MapNumber, HeartbeatNpc(script));

    /// <summary>Records whether the session holds the NPC with the heartbeat <paramref name="script"/> as destroyed (a <c>destroyed</c> event: yes or no).</summary>
    public void ProbeDestroyed(int script) =>
        Note(new("destroyed", script.ToString(), IsDestroyed(script) ? "yes" : "no"));

    /// <summary>Records whether the session holds an AI tick (the heartbeat's timer) of the NPC with the heartbeat <paramref name="script"/> (an <c>ai-tick</c> event: pending or none).</summary>
    public void ProbeAiTick(int script) =>
        Note(new("ai-tick", script.ToString(), Session.QueryAiTick(HeartbeatNpc(script)) is null ? "none" : "pending"));

    /// <summary>
    /// A save and a load of the game: the held work of the frame settles (the viewer's <c>SettleScriptWorkForSave</c>, for the AI host's queues), the companions' places are recorded, the session is written to a
    /// quick-save slot in a temporary folder and read back by <see cref="AreaQuickSave.Load"/>, and a new world is opened over the restored session at the hero's saved cell with the same watched heartbeats. The
    /// session of this world is not used again. The new world has no AI host until <see cref="StartAi"/> (the viewer builds the loaded session's on its next frame).
    /// </summary>
    public QuestWorld SaveAndLoad()
    {
        var directory = Directory.CreateTempSubdirectory("quest-save-").FullName;
        try
        {
            _bodies.Group?.Record(Session);
            var waiting = AreaQuickSave.SettleHeldWork(Session, () => Frames(1), () => _ai is { NpcChangeOfPlaceWaits: true } ? AreaQuickSave.NpcTeleportWaiting : _ai is { HasEnteredNotices: true } ? AreaQuickSave.TileScriptWaiting : null);
            if (waiting is not null) throw new InvalidOperationException("QUEST_SAVE_WAITING " + waiting);
            var cell = HeroCell;
            var placement = new ActorPlacement(new(MapNumber), new(cell.X, cell.Y), ((AreaGridSession)Hero.Session!).State.Facing);
            var slot = GameSessionSaveSlot.QuickSave(directory);
            var saved = AreaQuickSave.Save(Session, placement, slot);
            if (!saved.Saved) throw new InvalidOperationException("QUEST_SAVE " + saved.Status);
            var loaded = AreaQuickSave.Load(slot, Session, _ => null);
            var owner = loaded.Owner ?? throw new InvalidOperationException("QUEST_LOAD " + loaded.Status);
            var world = Open(_root, Launch.AreaMapName!, cell, loaded: owner);
            foreach (var (script, start) in _watchedHeartbeats) world.WatchHeartbeat(script, start);
            world.Note(new("loaded", "session", $"map {owner.QueryActor().Map.RuntimeMap}"));
            return world;
        }
        finally { Directory.Delete(directory, true); }
    }
}
