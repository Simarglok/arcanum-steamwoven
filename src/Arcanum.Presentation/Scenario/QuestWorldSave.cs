using Arcanum.Data.Area;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-SCRIPT-4294: what a scenario needs to follow one NPC's heartbeat and to save and load the game: the heartbeats it watches (an event for each run of a watched script, by script id), the probes of
/// an NPC found by its heartbeat script (destroyed, its AI tick pending), and <see cref="SaveAndLoad"/>, which goes through the real quick save and quick load of the session (<see cref="AreaQuickSave"/>:
/// the snapshot codec and <c>GameSessionOwner.Restore</c>) and keeps the world, moving its hosts to the loaded session as the viewer's load does (ARC-SCRIPT-4351). Listed in docs/workflow/quest-scenarios.md.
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
    /// quick-save slot in a temporary folder and read back by <see cref="AreaQuickSave.Load"/>, and the world moves to the restored session as the viewer's load moves its hosts (ARC-SCRIPT-4351: the inventory
    /// attach and the dialog host's rebind are the shared <see cref="WorldAssembly.ReplaceSession"/>, the hosts that take the session in their constructors are built over it again, the AI host is built on
    /// <see cref="StartAi"/> as the viewer builds the loaded session's on its next frame). The world keeps its log, its frames and its watched heartbeats; the replaced session is disposed.
    /// </summary>
    public void SaveAndLoad()
    {
        var directory = Directory.CreateTempSubdirectory("quest-save-").FullName;
        try { Load(QuickSave(directory)); }
        finally { Directory.Delete(directory, true); }
    }

    /// <summary>ARC-DEV-4423: the quick load alone (F8) of a slot <see cref="QuickSave"/> wrote: the world is kept and moves to the restored session as in <see cref="SaveAndLoad"/>, so a scenario can play on between the two.</summary>
    public void Load(GameSessionSaveSlot slot)
    {
        var loaded = AreaQuickSave.Load(slot, Session, _ => null);
        var owner = loaded.Owner ?? throw new InvalidOperationException("QUEST_LOAD " + loaded.Status);
        AdoptLoaded(owner, new CellCoord(owner.QueryActor().Cell.X, owner.QueryActor().Cell.Y));
        Note(new("loaded", "session", $"map {owner.QueryActor().Map.RuntimeMap}"));
    }

    /// <summary>
    /// ARC-DEV-4456: the quick save alone (F7): the companions' places are recorded and the held work of the frame settles as in <see cref="SaveAndLoad"/>, and the session is written to a quick-save slot in
    /// <paramref name="directory"/>. <see cref="LoadInto"/> reads it back into any window, as a fresh run's load does.
    /// </summary>
    public GameSessionSaveSlot QuickSave(string directory)
    {
        _bodies.Group?.Record(Session);
        var waiting = AreaQuickSave.SettleHeldWork(Session, () => Frames(1), () => AreaQuickSave.HostWaiting(createdInventory: false, npcTeleport: _ai is { NpcChangeOfPlaceWaits: true }, tileScript: _ai is { HasEnteredNotices: true }));
        if (waiting is not null) throw new InvalidOperationException("QUEST_SAVE_WAITING " + waiting);
        var cell = HeroCell;
        var placement = new ActorPlacement(new(MapNumber), new(cell.X, cell.Y), Hero.StandingDirection);
        AreaHeroOffset.Record(Session, Hero, ShownKnockbacks);
        var slot = GameSessionSaveSlot.QuickSave(directory);
        var saved = AreaQuickSave.Save(Session, placement, slot);
        if (!saved.Saved) throw new InvalidOperationException("QUEST_SAVE " + saved.Status);
        return slot;
    }

    /// <summary>
    /// ARC-DEV-4456: a load into another window, as a fresh run loads a save: the slot is read over this world's session and the window <paramref name="mapName"/> at <paramref name="arrival"/> is opened with a new inventory
    /// host that is handed no rows (a quick load keeps none). This world is spent and its session released with the load's replacement; the loaded world is returned.
    /// </summary>
    public QuestWorld LoadInto(string mapName, CellCoord arrival, GameSessionSaveSlot slot)
    {
        var loaded = AreaQuickSave.Load(slot, Session, _ => null);
        var owner = loaded.Owner ?? throw new InvalidOperationException("QUEST_LOAD " + loaded.Status);
        var next = Open(_root, mapName, arrival, loaded: owner);
        foreach (var (frame, @event) in Log.Events) next.Log.Add(frame, @event);
        next.FrameCount = FrameCount;
        if (next.HeroCell == arrival && owner.QueryActor().Cell == arrival) AreaHeroOffset.Restore(owner, next.Hero);
        next.Note(new("loaded", "session", $"window {mapName} {arrival.X},{arrival.Y}"));
        return next;
    }

    /// <summary>ARC-DEV-4456: the same session over another window of a map (the debug travel's Teleport: the window rebuilds over the session carried), a new world with a new inventory host. This world is spent.</summary>
    public QuestWorld MoveWindow(string mapName, CellCoord arrival) => MoveWindow(mapName, arrival, null);

    /// <summary>ARC-DEV-4448: the same, around a sector with no arrival tile (the debug teleport's landing): the load stands the hero on the walkable tile nearest the sector's middle.</summary>
    public QuestWorld MoveWindowToSector(string mapName, AreaSectorCoordinate sector) => MoveWindow(mapName, default, sector);

    /// <summary>The centre sector of the window the world shows; null for a map shown whole (the viewer's <c>_mapWindowCentre</c>).</summary>
    public AreaSectorCoordinate? WindowCentre { get; private set; }

    /// <summary>The standing AI host's builds and window rebinds (the counts of <see cref="AreaAiHostSlot"/>).</summary>
    public (int Builds, int Rebinds) AiHostCounts => (_aiSlot.Builds, _aiSlot.Rebinds);

    /// <summary>
    /// ARC-DEV-4446: the stream window move of the main map as the viewer publishes it (<c>StreamMapWindowAsync</c>), around <paramref name="sector"/>: the companions' places are recorded, the session is carried, the map's AI host
    /// survives the unbinding (its casting runs end) and is rebound to the new window's scene, and the new world's frames drive it. The hero stands on the walkable tile nearest the sector's middle (the viewer's hero stands where
    /// it walked to; <see cref="QuestWindowWalk"/> is the walk). This world is spent.
    /// </summary>
    public QuestWorld StreamWindow(string mapName, AreaSectorCoordinate sector)
    {
        _bodies.Group?.Record(Session);
        var slot = _aiSlot;
        if (slot.SurvivesUnbind(windowMove: true, Session)) _ai!.ReleaseCasts();
        var next = Open(_root, mapName, default, 8, Session, AreaInventoryCarry.Of(Inventory, Session), sector, _current);
        foreach (var (frame, @event) in Log.Events) next.Log.Add(frame, @event);
        next.FrameCount = FrameCount;
        var cell = next.HeroCell;
        var placement = new ActorPlacement(new(next.MapNumber), cell, next.Hero.StandingDirection);
        if (next.Session.QueryActor() != placement) next.Session.PlaceActor(next.Session.Version, placement);
        next.Note(new("window-moved", mapName, $"{cell.X},{cell.Y}"));
        if (slot.Host is null) return next;
        next._aiSlot = slot;
        next.BindCompanions();
        var step = slot.Decide(next.AiStamp(), next.Area);
        if (step != AreaAiHostStep.Rebind) throw new InvalidOperationException("QUEST_AI_NOT_KEPT " + step);
        // The kept host goes on with the requests that still wait, as the viewer's does.
        var rebound = next.AiScene() with { Homecomings = slot.Host.Scene.Homecomings, ScriptTeleports = slot.Host.Scene.ScriptTeleports };
        slot.Host.Regroup(rebound); // ARC-COMBAT-4135: a joiner or leaver of the companion group is taken before the window's scene
        slot.Rebound(rebound, next.Area);
        next.WireAi(slot.Host);
        next.RegisterAiFrame();
        slot.Host.ScheduleTicks();
        next.SyncCreatedCritters();
        return next;
    }

    private QuestWorld MoveWindow(string mapName, CellCoord arrival, AreaSectorCoordinate? sector)
    {
        var next = Open(_root, mapName, arrival, loaded: Session, carry: AreaInventoryCarry.Of(Inventory, Session), sector: sector);
        foreach (var (frame, @event) in Log.Events) next.Log.Add(frame, @event);
        next.FrameCount = FrameCount; next._keptRoute = _keptRoute; next._townDiscovery = _townDiscovery;
        next.Note(new("window-moved", mapName, sector is null ? $"{arrival.X},{arrival.Y}" : $"{next.HeroCell.X},{next.HeroCell.Y}"));
        return next;
    }

    // The viewer's AdoptLoadedSession / ReplaceAreaSession for the kit's hosts: the shared replace (refusals first, then this world's rebind, then the replaced session released), with the hero placed at its saved cell.
    private void AdoptLoaded(GameSessionOwner loaded, CellCoord cell)
    {
        var adopted = WorldAssembly.ReplaceSession(Session, loaded, Inventory, Talk, hosts =>
        {
            Talk = hosts.Talk!;
            Session = loaded;
            ForgetSessionState();
            Hero.Configure(Steps, SimulationTime.At(FrameCount, 20), chart: Chart, start: Chart.ToChart(new(cell.X, cell.Y)), facing: loaded.QueryActor().Facing);
            AreaHeroOffset.Restore(loaded, Hero);
            BindSession();
        });
        if (adopted.Refusal != WorldAssembly.LoadRefusal.None) { loaded.Dispose(); throw new InvalidOperationException("QUEST_LOAD_ADOPT " + adopted.Refusal); }
    }

    // What the replaced session's world state was: the AI host (built again on StartAi), the residency, the overlay and caches over the replaced hosts, the pending tile-script passes, the group of followers (bound again at StartAi),
    // the heartbeat talks asked and the hits seen. The names, the watched heartbeats, the log and the frames are the world's and stay.
    private void ForgetSessionState()
    {
        _aiSlot.Drop(); _aiStale = false; _projectileHost = null; _lineOfFire = null; _flights = null;
        _residencyWanted = _residencyOpened = false; _viewAt = null;
        _pcOverlay = null; _objectTargets = null; _scriptHooks = null; _tileScripts = null; _canSpeak = null;
        _heroEntries = new(); _npcTiles = new();
        _created = null; _createdSession = null; _createdHost = null; _createdRevision = -1; // ARC-SCRIPT-4642: the created critters' reader holds its session
        _hitPairs.Clear(); _heartbeatTalks.Clear(); Dialog.Flow.ForgetAsked();
        _transfers?.Clear(); // the viewer's load drops the queued transfer (ARC-WORLD-038)
        ScrRefusalRecord.Shared.Clear(); // the record dedups by reason: an entry from before the load would hide the same refusal after it, as a new world's open cleared it
        _bodies = new AreaCompanionBodies(new CompanionLive(this)); _bodiesStamp = ""; _createdPartyLooked = "";
        _ledBodies.Forget(); // ARC-DEV-4738: the led NPCs' set holds the session it was built over
        _scriptOf.Clear();
        foreach (var script in _watchedHeartbeats.Keys) Name(HeartbeatNpc(script), script.ToString());
    }
}
