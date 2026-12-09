using Arcanum.Data;
using Arcanum.Data.Area;
using Arcanum.Data.Content;
using Arcanum.Data.Maps;
using Arcanum.Scripting.Dialog;
using Arcanum.Data.Scripts;
using Arcanum.Data.Traversal;
using Arcanum.Scripting.Scr;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Movement;
using Arcanum.World;

namespace Arcanum.TerrainViewer.Core.Scenario;

/// <summary>
/// ARC-SCRIPT-4149: the Godot-free world a headless quest scenario runs in: one shown map of the installed game, loaded by the viewer's own load operation, with the hosts the viewer builds
/// over it (inventory, combat, script use, conversation, AI) and the frame driver that spends game time. It builds what the viewer builds, with the delegates a scenario needs wired as the
/// viewer wires them (the places where this wiring is thinner than the viewer's are listed in docs/workflow/quest-scenarios.md); nothing here decides a rule: every decision stays in the shared hosts.
/// Caller-serialized, like the session.
/// </summary>
public sealed class QuestWorld : IDisposable
{
    private readonly ContentStack _stack;
    private readonly ScriptContent _content;
    private AreaAiHost? _ai;
    private AreaMapTransfers? _transfers;
    private AreaCompanionData? _companions;
    private EntityNear _near = null!;
    private string _module = "", _root = "";
    private IReadOnlyList<AreaScriptCompanion> _companionRows = [];

    private sealed class EntityNear(CellCoord cell) { public CellCoord Cell = cell; }

    private QuestWorld(ContentStack stack, ScriptContent content, GameSessionOwner session, AreaLoadResult area, AreaStepSnapshot steps, AreaInventoryMap map, AreaInventoryHost inventory,
        AreaCombatHost combat, AreaConversationHost talk, AreaUseScriptHost use, AreaEventWorld events, AreaFrameDriver driver, DiagnosticGridActor hero, TerrainViewerArguments launch)
    {
        _stack = stack; _content = content; Session = session; Area = area; Steps = steps; Map = map; Inventory = inventory; Combat = combat; Talk = talk; Use = use;
        Events = events; Driver = driver; Hero = hero; Launch = launch;
    }

    public GameSessionOwner Session { get; }
    public AreaLoadResult Area { get; }
    public AreaStepSnapshot Steps { get; }
    public AreaInventoryMap Map { get; }
    public AreaInventoryHost Inventory { get; }
    public AreaCombatHost Combat { get; }
    public AreaConversationHost Talk { get; }
    public AreaUseScriptHost Use { get; }
    public AreaEventWorld Events { get; }
    public AreaFrameDriver Driver { get; }
    public DiagnosticGridActor Hero { get; }
    /// <summary>The hero's request boundary and runs (the headless twin of the viewer's hero adapter).</summary>
    public QuestHero Actions { get; private set; } = null!;
    public TerrainViewerArguments Launch { get; }
    public ScriptContent Content => _content;

    /// <summary>The AI host of the shown map (built by <see cref="StartAi"/>).</summary>
    public AreaAiHost Ai => _ai ?? throw new InvalidOperationException("QUEST_AI_NOT_STARTED");

    /// <summary>The events the scenario recorded.</summary>
    public QuestLog Log { get; } = new();

    /// <summary>The dialog flow (the headless twin of the viewer's).</summary>
    public QuestTalk Dialog { get; private set; } = null!;

    internal void Note(QuestEvent @event) => Log.Add(FrameCount, @event);

    public AreaChart Chart => Area.Plan.Chart;

    /// <summary>The hero's cell in world cells (the committed cell of the actor, as the viewer's AI scene reads it).</summary>
    public CellCoord HeroCell => Chart.ToWorld(((AreaGridSession)Hero.Session!).State.CommittedCell) is var cell ? new(checked((int)cell.X), checked((int)cell.Y)) : default;

    /// <summary>Opens the shown map <paramref name="mapName"/> of the installed game in <paramref name="root"/> around the world cell <paramref name="arrival"/> and puts the hero there.</summary>
    public static QuestWorld Open(string root, string mapName, CellCoord arrival)
    {
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", module, "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
            "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", mapName]);
        var load = AreaLoadOperation.Execute(1, launch with { AreaMapArrival = new(arrival.X, arrival.Y) }, default);
        var area = load.Area ?? throw new InvalidOperationException("QUEST_NO_AREA");
        var steps = load.AreaStepSnapshot ?? throw new InvalidOperationException("QUEST_NO_STEPS");
        var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan ?? throw new InvalidOperationException("QUEST_NO_MOUNT")).Stack
            ?? throw new InvalidOperationException("QUEST_NO_STACK");
        var content = ScriptContent.Over(stack);
        var records = new AreaMapRecords(launch, near: _ => arrival).Load(area.Snapshot.RuntimeMap, CancellationToken.None).Map
            ?? throw new InvalidOperationException("QUEST_MAP_RECORDS");
        var session = QuestSession.Create(area.Snapshot.RuntimeMap, new(arrival.X, arrival.Y));
        var near = new EntityNear(arrival);
        var inventory = new AreaInventoryHost([records], records: new AreaMapRecords(launch, nearEntity: (_, _) => near.Cell));
        if (inventory.Attach(session) != GameSessionFailure.None) throw new InvalidOperationException("QUEST_INVENTORY");
        var combat = new AreaCombatHost(inventory, session: () => session);
        var hero = new DiagnosticGridActor();
        hero.Configure(steps, SimulationTime.At(0), chart: area.Plan.Chart, start: area.Plan.Chart.ToChart(new(arrival.X, arrival.Y)));
        var data = AreaCompanionData.Open(module);
        var talk = new AreaConversationHost(area.Snapshot, content, session, inventory: inventory, party: true, companions: speaker => data.Data?.Facts(speaker, out _));
        QuestWorld? self = null;
        // The delegates the viewer wires from its live hosts: the hero's live cell, the cell the AI walked a critter to, the script walk of the AI host.
        var worldMap = AreaWorldMap.LoadData(module);
        var entry = MapList.Read(stack).ByRuntime(area.Snapshot.RuntimeMap);
        var mapArea = entry is null ? ((int, bool)?)null : (entry.Area, MapList.Read(stack).OfType(MapListType.Start)?.Runtime == entry.Runtime);
        var world = new AreaScriptWorld(() => self?.HeroCell ?? arrival, _ => false, _ => null, () => null,
            MapArea: () => mapArea, StartMapAreaAt: cell => worldMap.Data is null ? null : AreaStartMapAreas.AreaAt(worldMap.Data, area.Snapshot.Sectors, cell),
            Companions: () => self?._companionRows ?? [],
            CritterCell: critter => self?.CellOf(critter.Code),
            ScriptWalk: (npc, cell, run) => self?._ai?.ScriptWalk(npc, cell, run) ?? "no AI host");
        var use = new AreaUseScriptHost(session, area.Snapshot.RuntimeMap, area.Snapshot.Objects, [records], content, world);
        talk.Scripts.QueryHost = () => use;
        var events = new AreaEventWorld(() => combat, () => talk, ai: () => self?._ai);
        var driver = AreaFrameDriver.Create(session, events);
        // The tile scripts an AI-host mover enters run with it as the triggerer, as the viewer's StartMapTransfers wires them (ARC-SCRIPT-046): Doc Roberts' own exit tiles send him to the bank.
        var transfers = load.MapTransitions is { } transitions && load.MapDestinations is { } destinations
            ? new AreaMapTransfers(new(area.Snapshot, steps, area.Plan.Chart), transitions, destinations, load.MapTemplateScripts) : null;
        if (transfers is not null) transfers.CritterTileRunner = (placed, critter) => use.RunPlaced(placed, session.Rules.Scripts, _ => "a teleport from a tile an NPC entered is not modelled", critter);
        var made = new QuestWorld(stack, content, session, area, steps, records, inventory, combat, talk, use, events, driver, hero, launch);
        self = made; made._transfers = transfers;
        made.Dialog = new QuestTalk(made);
        made.Actions = new QuestHero(session, hero, entity => made.CellOf(entity), () => made._ai);
        made._companions = data.Data; made._near = near; made._module = module; made._root = root;
        return made;
    }

    /// <summary>Builds the shown map's AI host over the map's NPCs and registers it in the frame, as the viewer's AI host build does.</summary>
    public void StartAi()
    {
        var npcs = new List<AreaAiNpc>();
        foreach (var holder in Map.Seed.Holders)
        {
            if (holder.Kind != SessionHolderKind.Npc || !Map.TryGetRow(holder.Entity, out var row) || Session.QueryCompanion(holder.Entity).LedByPc || row.WorldX is not { } x || row.WorldY is not { } y) continue;
            npcs.Add(new(holder.Entity, row, new(checked((int)x), checked((int)y))));
        }
        var scene = new AreaAiScene
        {
            RuntimeMap = Area.Snapshot.RuntimeMap, Chart = Chart, Steps = Steps, Npcs = npcs, LedOut = [], Combat = Combat,
            HeroCell = () => HeroCell, Timing = GaitTiming.HumanFixed, Parameters = _companions?.Table,
        };
        _ai = new AreaAiHost(Session, scene, Events, new AreaCombatWorld(Area.Snapshot.RuntimeMap, () => [], _ => null));
        Driver.Frame.Register(new AreaAiFrameParticipant(() => _ai));
        Driver.Frame.GoalSteps = new AreaGoalStepRouter(() => null, new AreaAiGoalSteps(() => _ai), hero: () => Actions.Runs);
        _ai.ScheduleTicks();
    }

    private long _hostMs = 31_000_000L;

    /// <summary>Spends <paramref name="count"/> host frames of 50 ms, as the viewer's frame loop does at 20 frames a second.</summary>
    public void Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            var report = Driver.Tick(_hostMs += 50, menuOpen: false);
            GoalStepsRun += report.GoalSteps.Count; GoalStepsRefused += report.GoalStepsRefused; GoalStepsUnhandled += report.GoalStepsUnhandled;
            Actions.Frame(++FrameCount);
            Observe();
        }
    }

    // What a frame leaves for the viewer: the floated lines, and the talks the hero's goal reached (ProcessTalkAfterRoute).
    private void Observe()
    {
        foreach (var asked in Actions.TalkAsked.ToArray())
            if (Talk.Speakers.FirstOrDefault(s => AreaConversationState.EntityId(s.Row) == asked) is { } speaker) Dialog.Request(speaker);
        Actions.TalkAsked.Clear();
        RunNpcTileScripts();
        DrainFloats();
    }

    // The viewer's RunNpcTilePending (TerrainViewerAi.cs): the tile script of the cell an AI-host mover was placed on, run for it; a refused or dead NPC runs nothing. Notices wait while a conversation is open.
    private void RunNpcTileScripts()
    {
        if (_ai is not { } ai || _transfers is null || Dialog.Open is not null) return;
        foreach (var notice in ai.TakeEnteredNotices())
        {
            if (notice.Cell is not { } at || ai.Gone(notice.Npc) || ai.DeadCritter(notice.Npc)) continue;
            if (_transfers.EnterByCritter(new(at.X, at.Y), notice.Npc) is not { } ran) continue;
            Note(new("tile-script", ScriptOf(notice.Npc), $"{at.X},{at.Y} {ran.Outcome}"));
        }
    }

    /// <summary>Records the lines the runs applied since the last call as <c>said</c> events (speaker's dialog script, then script and line of the DLG line).</summary>
    internal void DrainFloats()
    {
        foreach (var said in Talk.Scripts.TakeFloats()) NoteFloat(said);
        foreach (var said in Use.TakeFloats()) NoteFloat(said);
    }

    private void NoteFloat(AreaScriptFloat said)
    {
        var who = ScriptOf(said.Speaker.Code);
        Note(new("said", who, $"{said.Script}:{said.Line}"));
    }

    public int GoalStepsRun, GoalStepsRefused, GoalStepsUnhandled;

    private readonly Dictionary<string, int> _scriptOf = [];

    /// <summary>The dialog script of the NPC <paramref name="entity"/> (a speaker of the shown map or a follower added to the party), else its entity id.</summary>
    public string ScriptOf(string entity) =>
        _scriptOf.TryGetValue(entity, out var script) ? script.ToString()
        : Talk.Speakers.FirstOrDefault(s => AreaConversationState.EntityId(s.Row) == entity)?.ScriptId.ToString() ?? entity;

    /// <summary>The frames spent so far.</summary>
    public int FrameCount { get; private set; }

    /// <summary>The world cell of the speaker or NPC <paramref name="entity"/>: where the AI host has it now, else its map cell.</summary>
    public CellCoord? CellOf(string entity)
    {
        if (_ai?.Tile(entity) is { } at) return at;
        return Talk.Speakers.FirstOrDefault(s => AreaConversationState.EntityId(s.Row) == entity) is { } speaker ? new(checked((int)speaker.WorldX), checked((int)speaker.WorldY)) : null;
    }

    /// <summary>
    /// ARC-SCRIPT-4149: the hero's follower <paramref name="dialogScript"/> (Virgil, 1324) of another window of the main map, as the viewer holds a companion that came with the hero: it joins the party, its
    /// home is its own window's cell, and it has a life record (a companion that took any damage has one, which the event pass asks for before it runs a call that names it). Returns its entity.
    /// </summary>
    public string AddCompanion(int dialogScript)
    {
        var catalog = WorldCatalog.Open(_stack);
        var main = catalog.Maps.Single(map => map.Name.Equals(Launch.AreaMapName, StringComparison.OrdinalIgnoreCase));
        var found = main.SectorFiles.SelectMany(c => catalog.ReadSector(main, c).Sector?.Objects ?? []).Concat(catalog.ReadMobiles(main).Objects)
            .First(placed => placed.Fields.TryGetValue(31, out var scripts) && scripts.Elements.Any(e => e.Words.Count == 3 && e.Key == ScrPoint.Dialog && e.Words[2] == dialogScript));
        var location = found.Fields[1].Number!.Value;
        var home = new CellCoord((int)(location & 0xFFFFFFFF), (int)(location >> 32));
        var map = Area.Snapshot.RuntimeMap;
        var homes = new AreaMapHomes(Launch, speaker => _companions?.Facts(speaker, out _)).Read(map, home, new HashSet<string>(), CancellationToken.None);
        var template = homes.Read?.Templates.Single(t => t.Speaker.ScriptId == dialogScript) ?? throw new InvalidOperationException("QUEST_NO_COMPANION_TEMPLATE " + homes.Detail);
        var entity = AreaConversationState.EntityId(template.Speaker.Row);
        var row = new AreaMapRecords(Launch, near: _ => home).Load(map, CancellationToken.None).Map!.Row(entity);
        _near.Cell = home;
        if (Session.ForceJoinParty(Session.Version, entity).Disposition != GameSessionDisposition.Changed) throw new InvalidOperationException("QUEST_COMPANION_JOIN");
        if (Session.SetMapChange(Session.Version, new(map), AreaCompanionPlacement.HomeKey(entity), AreaCompanionPlacement.Encode(home, NeighborDirection.XPlus)).Disposition != GameSessionDisposition.Changed)
            throw new InvalidOperationException("QUEST_COMPANION_HOME");
        Inventory.AttachCompanionHome(Session, entity, map);
        var damaged = Session.ApplyDamage(Session.Version, new AreaCombatHost(Inventory, session: () => Session).Critter(entity)!.Target, new LifeDamage { HitPoints = 1 });
        if (damaged.Disposition != GameSessionDisposition.Changed) throw new InvalidOperationException("QUEST_COMPANION_LIFE");
        _companionRows = [.. _companionRows, new(entity, row, map)];
        _scriptOf[entity] = dialogScript;
        return entity;
    }

    /// <summary>The hero's arrival on the shown map: the new-sector script of each follower runs, as the viewer's map entry runs it. Returns the outcome of the first.</summary>
    public AreaScriptedUseOutcome? Arrive()
    {
        AreaScriptedUseOutcome? outcome = null;
        foreach (var companion in _companionRows)
        {
            var entered = Use.RunNewSector(new ScrObjectRef(companion.HomeMap, companion.Entity), Session.Rules.Scripts);
            Note(new("new-sector", ScriptOf(companion.Entity), $"script {entered.Run?.Script} {entered.Outcome}"));
            outcome = entered.Outcome;
        }
        return outcome;
    }

    public void Dispose() => _stack.Dispose();
}
