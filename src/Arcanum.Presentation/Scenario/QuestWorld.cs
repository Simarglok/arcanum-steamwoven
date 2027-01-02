using System.Runtime.CompilerServices;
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
using Arcanum.Simulation.Reaction;
using Arcanum.World;
using Arcanum.Simulation.Magic;

namespace Arcanum.Presentation.Scenario;

/// <summary>
/// ARC-SCRIPT-4149: the Godot-free world a headless quest scenario runs in: one shown map of the installed game, loaded by the viewer's own load operation, with the hosts the viewer builds
/// over it (inventory, combat, script use, conversation, AI) and the frame driver that spends game time. It builds what the viewer builds, with the delegates a scenario needs wired as the
/// viewer wires them (the places where this wiring is thinner than the viewer's are listed in docs/workflow/quest-scenarios.md); nothing here decides a rule: every decision stays in the shared hosts.
/// Caller-serialized, like the session.
/// </summary>
public sealed partial class QuestWorld : IDisposable
{
    private readonly ContentStack _stack;
    /// <summary>The content the world was opened over (the installed game's files).</summary>
    public ContentStack Stack => _stack;
    private readonly ScriptContent _content;
    // ARC-DEV-4446: the standing host and its life across window moves are the viewer's own slot (AreaAiHostSlot); StreamWindow hands the slot on.
    private AreaAiHostSlot _aiSlot = new();
    private AreaAiHost? _ai => _aiSlot.Host;
    // The world the hosts' callbacks read: a streamed window's world takes over from the one left, so the host kept across the move reads the new one.
    private StrongBox<QuestWorld?> _current = null!;
    private AreaMapTransfers? _transfers;
    private AreaCompanionData? _companions;
    private EntityNear _near = null!;
    private string _module = "", _root = "";
    private MapEntryPass _heroEntries = new();
    private NpcTileScripts _npcTiles = new();
    private KitTileScripts? _tileScripts;
    private AreaCompanionBodies _bodies = null!; private AreaHomeDirectory _homes = null!; private IReadOnlyList<AreaCompanionTemplate> _ownTemplates = [];
    private AreaPortals _portals = null!;
    private Func<string, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)?>? _npcSheet;
    private AreaDoorHost _doors = null!;

    private sealed class EntityNear(CellCoord cell) { public CellCoord Cell = cell; }

    private QuestWorld(ContentStack stack, ScriptContent content, GameSessionOwner session, AreaLoadResult area, AreaStepSnapshot steps, AreaInventoryMap map, AreaInventoryHost inventory,
        AreaCombatHost combat, AreaConversationHost talk, AreaEventWorld events, DiagnosticGridActor hero, TerrainViewerArguments launch)
    {
        _stack = stack; _content = content; Session = session; Area = area; Steps = steps; Map = map; Inventory = inventory; inventory.PartyRows = () => _bodies?.ScriptRows() ?? []; Combat = combat; Talk = talk;
        Events = events; Hero = hero; Launch = launch;
        // ARC-SCRIPT-4300: a refused run names its reason in the step's events (the record the viewer's log and bug report read, ARC-SCRIPT-4217).
        _refused = NoteRefusals(new(this));
        ScrRefusalRecord.Shared.Clear(); // the record dedups by reason: an earlier world's entry would hide this one's
        ScrRefusalRecord.Shared.Added += _refused;
    }

    private readonly Action<ScrRefusalEntry> _refused;

    // ARC-DEV-5510: the shared record outlives every world, so it holds this one weakly: a world a scenario drops without Dispose is collected with its map and session.
    private static Action<ScrRefusalEntry> NoteRefusals(WeakReference<QuestWorld> world) =>
        entry => { if (world.TryGetTarget(out var open)) open.Note(new("refused", entry.Script.ToString(), entry.Format())); };

    /// <summary>The session the world runs on: the one it was opened over, then the loaded one after <see cref="SaveAndLoad"/> (ARC-SCRIPT-4351; the hosts read it at use time or are built over it again at the load).</summary>
    public GameSessionOwner Session { get; private set; }
    public AreaLoadResult Area { get; }
    public AreaStepSnapshot Steps { get; }
    public AreaInventoryMap Map { get; }
    public AreaInventoryHost Inventory { get; }
    public AreaCombatHost Combat { get; }
    public AreaConversationHost Talk { get; private set; }
    /// <summary>ARC-SCRIPT-4308: the can-speak test the viewer asks before it opens a talk (the shared <see cref="AreaCanSpeak"/>), over this world's session, hosts and companions.</summary>
    public AreaCanSpeak CanSpeak => _canSpeak ??= new(() => Session, () => Combat, () => _ai, speaker => Inventory.IsDeadNpc(Session, MapNumber, speaker.Row.Key), key => _bodies?.Group?.InterruptGoals(key));
    private AreaCanSpeak? _canSpeak;
    public AreaUseScriptHost Use { get; private set; } = null!;
    public AreaEventWorld Events { get; }
    public AreaFrameDriver Driver { get; private set; } = null!;
    public DiagnosticGridActor Hero { get; }
    /// <summary>The hero's request boundary and runs (the headless twin of the viewer's hero adapter).</summary>
    public QuestHeroLive Actions { get; private set; } = null!;
    public TerrainViewerArguments Launch { get; }
    public ScriptContent Content => _content;

    /// <summary>The AI host of the shown map (built by <see cref="StartAi"/>).</summary>
    public AreaAiHost Ai => _ai ?? throw new InvalidOperationException("QUEST_AI_NOT_STARTED");

    /// <summary>The events the scenario recorded.</summary>
    public QuestLog Log { get; } = new();

    /// <summary>The dialog flow (the headless twin of the viewer's).</summary>
    public QuestDialogLive Dialog { get; private set; } = null!;

    internal void Note(QuestEvent @event) => Log.Add(FrameCount, @event);

    public AreaChart Chart => Area.Plan.Chart;

    /// <summary>The hero's cell in world cells (the committed cell of the actor, as the viewer's AI scene reads it).</summary>
    public CellCoord HeroCell => Chart.ToWorld(((AreaGridSession)Hero.Session!).State.CommittedCell) is var cell ? new(checked((int)cell.X), checked((int)cell.Y)) : default;

    /// <summary>ARC-DEV-4421: the map list's start cell of <paramref name="mapName"/> in the installed game, where a scenario with no cell of its own opens it.</summary>
    public static CellCoord MapStart(string root, string mapName)
    {
        var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan ?? throw new InvalidOperationException("QUEST_NO_MOUNT")).Stack ?? throw new InvalidOperationException("QUEST_NO_STACK");
        var start = MapList.Read(stack).Find(mapName)?.Start ?? throw new InvalidOperationException("QUEST_NO_MAP_START");
        return new(checked((int)start.X), checked((int)start.Y));
    }

    /// <summary>Opens the shown map <paramref name="mapName"/> of the installed game in <paramref name="root"/> around the world cell <paramref name="arrival"/> and puts the hero there.</summary>
    /// <param name="premade">ARC-DEV-4762: the pre-made hero the game starts (its stats, experience rules and starting kit) in place of the invented one.</param>
    /// <param name="loaded">ARC-SCRIPT-4294: a session the real load restored (<see cref="SaveAndLoad"/>) that the world is built over, as the viewer builds its hosts over a loaded session; null starts the invented hero's.</param>
    public static QuestWorld Open(string root, string mapName, CellCoord arrival, int intelligence = 8, GameSessionOwner? loaded = null, AreaInventoryCarry? carry = null, AreaSectorCoordinate? sector = null, string? premade = null) =>
        Open(root, mapName, arrival, intelligence, loaded, carry, sector, new StrongBox<QuestWorld?>(), premade);

    private static QuestWorld Open(string root, string mapName, CellCoord arrival, int intelligence, GameSessionOwner? loaded, AreaInventoryCarry? carry, AreaSectorCoordinate? sector, StrongBox<QuestWorld?> current, string? premade = null)
    {
        var module = Path.Combine(root, "modules", "Arcanum.dat");
        var launch = TerrainViewerArguments.Parse(["--mode", "crash-site-area", "--module", module, "--resource", Path.Combine(root, "arcanum2.dat"), "--source-id", "map-test",
            "--actor-resource", Path.Combine(root, "arcanum1.dat"), "--game-root", root, "--area-map", mapName]);
        // ARC-DEV-4448: a debug teleport's landing opens the window around a sector with no arrival tile (the load stands the hero on the walkable tile nearest the sector's middle).
        var load = AreaLoadOperation.Execute(1, launch with { AreaMapArrival = sector is null ? new(arrival.X, arrival.Y) : null, AreaMapSector = sector, AreaMapPlaces = loaded is null ? null : AreaRecordedPlaces.For(launch, loaded).AreaMapPlaces }, default);
        var area = load.Area ?? throw new InvalidOperationException("QUEST_NO_AREA");
        if (sector is not null) { var spawn = area.Plan.Chart.ToWorld(area.Plan.Chart.Spawn); arrival = new(checked((int)spawn.X), checked((int)spawn.Y)); }
        var steps = load.AreaStepSnapshot ?? throw new InvalidOperationException("QUEST_NO_STEPS");
        var stack = ContentStack.OpenShared(ContentMountPlan.Discover(root).Plan ?? throw new InvalidOperationException("QUEST_NO_MOUNT")).Stack
            ?? throw new InvalidOperationException("QUEST_NO_STACK");
        var content = ScriptContent.Over(stack);
        // The rows are the shown window's own, as the viewer's BindAreaInventory builds them.
        var records = AreaInventoryMap.Build(area.Snapshot, steps).Map
            ?? throw new InvalidOperationException("QUEST_MAP_RECORDS");
        var premadeLoad = premade is null ? null : AreaStartingHero.Load(Path.Combine(root, "modules", "Arcanum.dat"), AreaStartingHero.Find(premade) ?? throw new InvalidOperationException("QUEST_NO_HERO"));
        var session = loaded ?? QuestSession.Create(area.Snapshot.RuntimeMap, new(arrival.X, arrival.Y), intelligence, premadeLoad, new AreaExtraArt(stack).CritterArtExists);
        var near = new EntityNear(arrival);
        // ARC-DEV-4456: the facts of an item the session made come from its prototype in the same content stack, as the viewer's host reads them (ARC-DEV-305, B36), and the session reads the prototypes' scripts and weights (ARC-DEV-099).
        var prototypes = new AreaPrototypeItems(stack);
        session.AttachItemScripts(prototype => prototypes.Item(prototype)?.Scripts);
        session.AttachItemWeights(prototype => prototypes.Item(prototype)?.Weight);
        // ARC-DEV-4456: what the host of the window the run left hands on (the record maps, the held items' rows, the unread list), as the viewer's BindAreaInventory takes it.
        // An item the hero holds or that lies placed on a map (ARC-WORLD-5752) has no stored cell of its own: the map's mobile aggregate gives it one (ARC-DEV-354), as the viewer's source falls back to it; any other entity is read around the arrival.
        // Read at use time (current.Value), so a load's replaced session is not held by the record source.
        GameSessionOwner? opening = session; // only until the world exists: the record source must not hold the session a later load replaces
        var plainRecords = new AreaMapRecords(launch, nearEntity: (map, entity) => (current.Value?.Session ?? opening)! is var asked && (asked.QueryPcInventory().Any(item => item.Entity == entity) || asked.QueryPlacedItems().Any(item => item.Entity == entity)) ? null : AreaCompanionPlacement.HomeCell((current.Value?.Session ?? opening)!, new(map), entity) ?? near.Cell); // ARC-DEV-4527: a companion's window is read around its own stored cell, as the viewer's (B52)
        var inventory = new AreaInventoryHost([records], scripts: content, records: carry is null ? plainRecords : new AreaRememberedRecords(carry.RecordMaps, plainRecords), prototypeFields: prototype => prototypes.Fields(prototype));
        carry?.Hand(inventory);
        if (WorldAssembly.AdoptLoaded(inventory, null, session).Refusal != WorldAssembly.LoadRefusal.None) throw new InvalidOperationException("QUEST_INVENTORY"); // the viewer's load adoption (ARC-SCRIPT-4323)
        inventory.ReadCarriedRows(session); // ARC-DEV-354: the carried items whose row nothing handed over gives are read by identity from their origin map
        // ARC-SCRIPT-4351: the combat host reads the world's session at each use, as the viewer's reads its area session.
        // ARC-DEV-4765: and, as the viewer's CombatPrototype, an item with no object row (one the session made or added to an NPC) reads its prototype's fields.
        var combat = WorldAssembly.Combat(inventory, () => current.Value!.Session, prototype => current.Value?.PrototypeFieldsOfCombat(prototype));
        // ARC-SCRIPT-4325: the hero's steps are admitted against the one overlay of Arcanum.World the viewer's hero meets (companions, AI movers, switched-on and removed objects).
        var hero = new DiagnosticGridActor { AreaOccupancy = () => current.Value?.PcOverlay.Pc(), AreaKnownTraps = () => current.Value?.PcOverlay.HeroKnownTraps(), AreaFires = () => current.Value?.PcOverlay.HeroFires(), AreaLight = () => current.Value?.PcOverlay.HeroWayLight(), AreaDead = key => current.Value?.PcOverlay.CritterDead(key) == true };
        // ARC-DEV-4551: and, as the viewer's (ARC-WORLD-073, ARC-WORLD-3897), its steps pass living critters outside combat mode.
        hero.AreaCrittersPass = () => current.Value?.Actions.InCombatMode != true;
        hero.AreaStepPassesCritters = (from, to) => current.Value?.Actions.FollowedRoute?.GivenStepPassesCritters(from, to) == true;
        hero.AreaStepPassesPieces = (from, to) => current.Value is { } shown && shown.Session.Rules.Navigation.PlannedStepPassesNewPieces && shown.Actions.FollowedRoute?.StepPlanned(from, to) == true;
        hero.AreaSlips = cell => current.Value?.HeroSlipsOn(cell) == true;
        hero.Configure(steps, SimulationTime.At(0), chart: area.Plan.Chart, start: area.Plan.Chart.ToChart(new(arrival.X, arrival.Y)));
        var data = AreaCompanionData.Open(module);
        var talk = new AreaConversationHost(area.Snapshot, content, session, inventory: inventory, party: true,
            companions: speaker => data.Data?.Facts(speaker, out _, current.Value?.Session ?? opening)); // ARC-WORLD-5119: with the session, as the viewer's: a written stat and a live effect count
        // The delegates the viewer wires from its live hosts: the hero's live cell, the cell the AI walked a critter to, the script walk of the AI host.
        var worldMap = AreaWorldMap.LoadData(module);
        var entry = MapList.Read(stack).ByRuntime(area.Snapshot.RuntimeMap);
        var mapArea = entry is null ? ((int, bool)?)null : (entry.Area, MapList.Read(stack).OfType(MapListType.Start)?.Runtime == entry.Runtime);
        var events = new AreaEventWorld(() => current.Value!.Combat, () => current.Value!.Talk, ai: () => current.Value?._ai, encounter: () => current.Value?._encounterHost,
            callDialog: asked => current.Value!.Dialog.Flow.AskTalk(asked)); // the talk of a deferred call, as the viewer's
        // The tile scripts an AI-host mover enters run with it as the triggerer, as the viewer's StartMapTransfers wires them (ARC-SCRIPT-046): Doc Roberts' own exit tiles send him to the bank.
        var transfers = load.MapTransitions is { } transitions && load.MapDestinations is { } destinations
            ? new AreaMapTransfers(new(area.Snapshot, steps, area.Plan.Chart), transitions, destinations, load.MapTemplateScripts) : null;
        var made = new QuestWorld(stack, content, session, area, steps, records, inventory, combat, talk, events, hero, launch) { _premade = premadeLoad };
        // The viewer's HealerHost (ARC-SCRIPT-1790): the healer replies of a talk read the AI host the kit has started.
        talk.HealerHost = () => current.Value?._ai;
        // ARC-AI-5477: and its hostile check, asked at a talk's start and at a picked reply (DR2, HR1); without a started AI host nobody is hostile.
        talk.NpcHostile = entity => current.Value?._ai?.HostileToHero(entity) == true;
        // The viewer's greeting question for the art the hero is shown with.
        talk.PcArtCode = () => current.Value is { } shown ? AreaHeroWearArt.ArmorPart(shown.Session, entity => shown.Inventory.Wearable(shown.Session, entity, shown._premade?.KitWear)) : null;
        // The can-speak test of a picked reply (0x413130), as the viewer's.
        talk.SpeakerCanSpeak = speaker => current.Value is not { } shown || shown.CanSpeak.DialogStart(speaker) == CanSpeakRules.Free;
        current.Value = made; made._current = current; opening = null; made._transfers = transfers; made._worldMap = worldMap; made._mapArea = mapArea; made._records = records; made.WindowCentre = load.AreaMapWindowCentre;
        made.Dialog = new QuestDialogLive(made);
        made.BindSession();
        // The viewer's NPC sheet (AreaFollowerSheet): an NPC's advancement from its fields and the module's effect rules, which the heal and the plain skills of the AI host need (the invented hero keeps its own definition).
        var effects = AreaStartingHero.Load(module, AreaStartingHero.Find("half-elf-male")!).Effects;
        made._effects = effects;
        AreaSpellCasterHost.AttachNpcEffectRules(session, effects);
        made._npcSheet = entity => effects is not null && combat.Fields(entity) is { } fields ? AreaAdvancement.Npc(made.Session, entity, fields, effects) : null;
        made._companions = data.Data; made._near = near; made._module = module; made._root = root;
        // The viewer's companion templates and home directory (MapCompanionTemplates, AreaHomeDirectory): the shown map's own speakers with follow facts, the other windows' bodies read from their home data.
        var facts = (AreaSpeaker speaker) => data.Data?.Facts(speaker, out _, made.Session);
        var own = data.Data is null ? [] : AreaCompanionTemplate.From(AreaConversationHost.FindSpeakers(area.Snapshot), area.Plan, area.Snapshot.Visuals, area.Plan.Chart, new(area.Snapshot.RuntimeMap), facts);
        made._homes = new AreaHomeDirectory(new AreaMapHomes(launch, facts)); made._ownTemplates = own; made._bodies = new AreaCompanionBodies(new CompanionLive(made));
        return made;
    }

    // ARC-DEV-4777: the pre-made hero's kit tables, as the viewer's host keeps them (null for the invented hero).
    private AreaHeroLoad? _premade;
    private AreaWorldMapDataLoad _worldMap = null!;
    private (int Area, bool Start)? _mapArea;
    private AreaInventoryMap _records = null!;
    private Arcanum.Data.Messages.LogbookTexts? _logbookTexts;
    private Func<int, Arcanum.Data.Characters.EffectRule?>? _effects;

    /// <summary>
    /// ARC-SCRIPT-4351: the hosts that take the session in their constructors, built over <see cref="Session"/>: the use-script host (with the script world's delegates the viewer wires from its live hosts), the frame driver, the
    /// door host and the hero's passages, the hero's live side. The world opens with it and a load builds them again over the loaded session, as the viewer builds its use-script host (the cached one dropped at a replace),
    /// its door host (the stamp's session) and its frame driver (the session held) afresh; everything they call back reads the world at use time. The session's own hooks (the dying and danger scripts) are set here too.
    /// </summary>
    private void BindSession()
    {
        var session = Session; var map = Area.Snapshot.RuntimeMap;
        // As the viewer's AttachAreaPrototypeScripts: a loaded session too reads the scripts and the weights of the items it made from their prototypes.
        var made = _scriptItems ??= new AreaPrototypeItems(_stack);
        session.AttachItemScripts(prototype => made.Item(prototype)?.Scripts);
        session.AttachItemWeights(prototype => made.Item(prototype)?.Weight);
        if (_effects is { } rules) AreaSpellCasterHost.AttachNpcEffectRules(session, rules); // a loaded session; the first one gets them when the tables are read
        var aiHooks = WorldAssembly.ScriptAi(() => _ai); // ARC-SCRIPT-4292: the viewer's own AI-forwarding hooks
        var world = AreaScriptEmptyWorld.World with { PcCell = () => HeroCell,
            // ARC-WORLD-114: a heartbeat script's kill, checked before the run applies anything (the viewer's KillByScript, CanKillByScript): a death with no killer through the session's life domain.
            Kill = obj => ScriptWrites.Kill(obj),
            CanKill = obj => ScriptWrites.CanKill(obj), HeroKilled = killed => ScriptWrites.HeroKilled(killed),
            // ARC-DEV-4751: a script's damage, heals, vitals and transform percentages are the shared AreaScriptCritterWrites, as the viewer's.
            ScriptDamage = (victim, amount, type, unresistable) => ScriptWrites.Damage(victim, amount, type, unresistable),
            ScriptHeal = (victim, amount) => ScriptWrites.HealHitPoints(victim, amount),
            ScriptDamageAsk = code => ScriptHooks.TakingDamageGoesOn(code, null),
            HealFatigue = (obj, amount) => ScriptWrites.HealFatigue(obj, amount),
            ScriptHealLife = (victim, fatigue, poison) => ScriptWrites.HealLife(victim, fatigue, poison),
            Vitals = npc => ScriptWrites.Vitals(npc),
            // A script's get stat of an NPC, as the viewer's ScriptNpcStats and ScriptSectorAptitude.
            NpcStats = npc => Combat.Critter(npc)?.Target is { } target && Combat.StoredStats(npc) is { } stats ? new(target, stats) : null, SectorAptitude = cell => AreaHeroGround.SectorAptitude(Area.Snapshot, cell),
            CarryVitals = (entity, hitPointPercent, fatiguePercent) => ScriptWrites.CarryTransformVitals(Session, entity, hitPointPercent, fatiguePercent),
            MapArea = () => _mapArea, StartMapAreaAt = cell => _worldMap.Data is null ? null : AreaStartMapAreas.AreaAt(_worldMap.Data, Area.Snapshot.Sectors, cell),
            Companions = () => _bodies?.ScriptRows() ?? [],
            CreatedRow = entity => _created?.Row(new SessionMapId(MapNumber), entity), // ARC-SCRIPT-4626: the viewer's CreatedCrittersRow
            // ARC-DEV-4758: a script's create and transform of a critter, as the viewer's: the prototype's row, the new critter's queued inventory and the transformed one handed to the AI host.
            Critter = number => ScriptCritterRow(number) is not null,
            Item = number => (_scriptItems ??= new AreaPrototypeItems(_stack)).ScriptItem(number), TakenBack = (creature, item) => Arcanum.Data.Objects.OwnPrototypes.TakenBack(ReadPrototypes(), creature, item), DropMap = DropMap, // the items a script makes, as the viewer gives them
            CritterMade = entity => QueuedInventories.Add(entity),
            TransformMade = _ => SyncCreatedCritters(),
            CritterCell = critter => CellOf(critter.Code), SectorEntries = SectorEntriesNow,
            ScriptWalk = (npc, cell, run) =>
            {
                var result = aiHooks.Walk(npc, cell, run);
                Note(new("script-walk", ScriptOf(npc), $"{cell.X},{cell.Y} {result}"));
                return result;
            },
            // The script actions that start a goal in the AI host, as the viewer wires them (UseScriptHost, TerrainViewerAreaMapTransfer.cs).
            ScriptAnimate = aiHooks.Animate,
            // ARC-DEV-4734: a script's cast, the PC's through the kit's hero cast (the viewer's plays the casting goal), else the AI host's.
            ScriptCast = WorldAssembly.ScriptCast(() => _ai, (target, spell, free, unresistable) =>
            {
                if (!_spellsAsked) return "no cast host";
                var cast = HeroCast(spell, target, SpellLocation.None, byScript: true, free: free, unresistable: unresistable);
                return cast.Started ? "cast" : $"not cast: {cast.Why}";
            }),
            ScriptAttack = (attacker, victim) =>
            {
                if (_ai is not { } ai) return "no AI host";
                SyncCreatedCritters(); // the viewer's: a critter this run created is synced first (the host holds the attacker only then)
                return $"{ai.ScriptAttack(attacker, victim)}";
            },
            ScriptReaction = aiHooks.Reaction,
            ScriptStopSpell = (obj, spell) => _ai?.ScriptStopSpell(obj, spell) ?? "no AI host",
            CanSee = aiHooks.CanSee, CanHear = aiHooks.CanHear, StandardReaction = aiHooks.StandardReaction,
            // A script's teleport of an NPC alone waits in the AI host for the next ping (PingNpcChange), as the viewer's does.
            NpcTeleportRefusal = teleport => _ai is { } ai ? ai.ScriptTeleportRefusal(teleport.Object.Code, teleport.RuntimeMap, new(teleport.X, teleport.Y)) : "no AI host",
            RequestNpcTeleport = teleport =>
            {
                var (flags, seconds) = AreaChangeOfPlace.Flags(teleport.Fade);
                _ai?.RequestScriptTeleport(teleport.Object.Code, teleport.RuntimeMap, new(teleport.X, teleport.Y), flags, seconds);
            },
            // The hero's teleport of a dying, bust or item script (TT20) is queued as the map transfer, as the viewer's use-script host does.
            HeroTeleportRefusal = teleport => AreaMapChange.HeroTeleportRefusal(_transfers, teleport),
            RequestHeroTeleport = teleport => AreaMapChange.RequestHeroTeleport(_transfers, teleport) };
        var use = Use = new AreaUseScriptHost(session, map, Area.Snapshot.Objects, [_records], _content, world)
        {
            Known = () => Known,
            // An item taken on another map runs its use script on the row of its home map, as the viewer's does.
            OtherMapRow = obj => Inventory.RowOn(obj.Map, obj.Code),
            // ARC-DEV-4734: a script's add blessing and add curse take their effect from the module's tables, as the viewer's does.
            BlessingEffects = (kind, number) => AreaLogbook.BlessingEffect(_logbookTexts ??= AreaLogbook.LoadTexts(Module).Texts, _effects, kind, number),
        };
        WorldAssembly.LinkTalkScripts(Talk, () => Use);
        // ARC-DEV-4418 (TT20): the hero's teleport a dialog script or a deferred call asks for is queued as the map transfer, as the viewer's conversation host does.
        Talk.Scripts.HeroTeleportRefusal = teleport => AreaMapChange.HeroTeleportRefusal(_transfers, teleport);
        Talk.Scripts.RequestHeroTeleport = teleport => AreaMapChange.RequestHeroTeleport(_transfers, teleport);
        WorldAssembly.LinkInventoryScripts(Inventory, () => Use);
        session.DyingScript = request => DyingGoesOn(request);
        WorldAssembly.LinkNpcLives(session, () => Combat); // ARC-WORLD-4665
        WorldAssembly.LinkRaisedPools(session, () => Use);
        session.DangerHookScript = hook => RunDangerHook(hook);
        BindScriptHooks(session);
        // The viewer's SpellCasterForEvents: a timed spell event runs through the cast host, built for it when the session holds runs (a scenario that asked for spells).
        Driver = AreaFrameDriver.Create(session, Events, () => _spellsAsked && (Session.QuerySpellRuns().Count > 0 || _spells is not null) ? SpellCaster : null);
        // ARC-SCRIPT-017: every tile and sector script the hero enters runs on the session the same way.
        if (_transfers is { } transfers)
        {
            transfers.ScriptRunner = (_, row, refusal) => Use.Run(row, Session.Rules.Scripts, refusal);
            transfers.PlacedRunner = (placed, refusal) => Use.RunPlaced(placed, Session.Rules.Scripts, refusal);
            transfers.CritterTileRunner = (placed, critter) => Use.RunPlaced(placed, Session.Rules.Scripts, _ => "a teleport from a tile an NPC entered is not modelled", critter);
        }
        // The viewer's BindAreaPortals: the shown map's doors and windows, the door host the hero's and the NPCs' opener goals run on, and the hero's passages.
        (_portals, _doors) = WorldAssembly.Doors(session, Area.Snapshot, Area.Plan, () => _ai, CritterTiles, (_, _) => { }, (portals, doors) =>
        {
            portals.UnlockScripts = (entity, opener) => UnlockRefused(entity, opener);
            doors.HeroUse = _ => RoundHost?.ChargeAction(TurnBasedRules.UseObjectCost, "use") ?? true; doors.HeroScript = portal => DoorUseStops(portal, Use.Pc); doors.HeroNotice = (portal, used) => Note(new("door", portal.Entity, used.ToString()));
            doors.OpenerScript = (opener, portal) => DoorUseStops(portal, new(CompanionHomeMap(opener) ?? MapNumber, opener));
        }, hero: () => Hero.Session as AreaGridSession);
        var heroPortals = _portals; var heroDoors = _doors;
        WorldAssembly.BindHeroPassages((AreaGridSession)Hero.Session!, heroPortals, session);
        Actions = new QuestHeroLive(session, Hero, entity => CellOf(entity), key => PcOverlay.CritterDead(key), itemAim: () => _itemAim, targetCells: TargetCells, lockpickAsked: (target, item) => LockpickAsked = (target, item),
            inventoryTarget: id => _lootTargets.GetValueOrDefault(id), advanced:
            // The viewer's NoteMapPortals after the hero's advance: the closed doors its steps cross open.
            advance =>
            {
                foreach (var (portal, started) in AreaPortalSteps.OpenCrossed(heroPortals, session, heroDoors, advance)) Note(new("door-open", portal.Entity, started ? "run" : "at once"));
                // The viewer's NoteMapEntries (the shared pass): every step the hero started into a tile, for the tile script check of the frame; the kit runs the tile scripts only.
                _heroEntries.Note(_transfers, advance, tileScriptOnly: true);
                NoteHeroSlip(advance);
            });
        Actions.Openings = () => _ai is { } ai ? (_doors, ai) : null;
        BindClickFacts();
        WireHeroBody(); // ARC-DEV-4743: a load keeps the hero's knockdown and fidgets, as the viewer's host does
    }

    // The viewer's ScriptNpcBuild: a companion of the group is read by identity through the record resolver, any other NPC as the shown map's.
    private Func<string, SessionCritterCombat?> ScriptKillBuild(AreaCombatHost combat, GameSessionOwner session) =>
        npc => WorldAssembly.ScriptNpcBuild(combat, session, Area.Snapshot.RuntimeMap, npc, _bodies?.Group?.Companions.Any(c => c.Entity == npc) == true).Combat;

    private bool _aiStale;

    /// <summary>The viewer's <c>BindAreaCompanions</c> at a dialog's end (FinishConversation: a speaker that joined or left becomes or stops being a companion): the group is bound again, and the AI host, which the viewer builds
    /// again on its next use, follows with the next frame. Until then a script the finished dialog resumes meets the old host, where a companion just disbanded is still a companion body (ledger DOC3).</summary>
    internal void CompanionsChanged()
    {
        // The viewer's RecordAreaCompanions("dialog") first: the group writes where each companion stands, so a companion a script just disbanded stays in the group by its placement (AreaCompanionPlacement.Included).
        _bodies.Group?.Record(Session);
        if (BindCompanions()) _aiStale = true;
    }

    /// <summary>Builds the shown map's AI host over the map's NPCs and registers it in the frame, as the viewer's AI host build does.</summary>
    public void StartAi()
    {
        BindCompanions();
        OpenResidencyOnce();
        BuildAi();
        RegisterAiFrame();
    }

    /// <summary>ARC-DEV-4762: false holds the NPCs' AI steps, as a windowed smoke stage without the AI host does; the hero's own goals go on. The heartbeats of the event queue and the goal runs they start go on too, so an NPC that is struck or sees a foe still fights, in part: a scenario that wants peace takes the foes away.</summary>
    public bool NpcsAct { get; set; } = true;

    private void RegisterAiFrame()
    {
        Driver.Frame.Register(new AreaAiFrameParticipant(() => NpcsAct ? _ai : null));
        Driver.Frame.GoalSteps = new AreaGoalStepRouter(() => _doors, new AreaAiGoalSteps(() => _ai), missiles: () => _spellsAsked ? SpellMissiles.StepHost() : _missiles?.StepHost(), projectiles: ProjectileHostNow, hero: () => Actions.Runs, knockbacks: () => _knockbacks);
    }

    internal AreaAiHost? AiOrNull => _ai;

    /// <summary>ARC-SCRIPT-4325: the hero's occupancy overlay (the viewer's too, <see cref="AreaPcOverlay"/>) over this world's hosts.</summary>
    internal AreaPcOverlay PcOverlay => _pcOverlay ??= new(new PcOccupancyLive(this));
    private AreaPcOverlay? _pcOverlay;
    private AreaObjectTargets? _objectTargets;

    // The kit's side of the overlay: this world's session, hero grid, object targets (the viewer's ObjectTargets over the shown map's portals and inventory map), AI host, companions and combat host.
    private sealed class PcOccupancyLive(QuestWorld world) : IPcOccupancyLive
    {
        public GameSessionOwner? Session => world.Session;
        public AreaGridSession? Grid => world.Hero.Session as AreaGridSession;
        public int Map => world.Area.Snapshot.RuntimeMap;
        public AreaObjectTargets? ObjectTargets() => world._portals is null ? null : world._objectTargets ??= AreaObjectTargets.From(world.Area.Snapshot, world._portals, world.Map);
        public AreaAiHost? Ai => world._ai;
        public AreaCompanionGroup? Companions => world._bodies?.Group;
        public AreaCombatHost? Combat => world.Combat;
        public Func<int, SessionSummonPrototype?>? CreatedPrototypes => world._summonPrototypeOf ??= world.SummonPrototype;
    }
    private Func<int, SessionSummonPrototype?>? _summonPrototypeOf;
    private AreaPrototypeItems? _scriptItems;
    internal AreaPortals Portals => _portals;
    internal AreaDoorHost Doors => _doors;

    // The viewer's DoorCritterCells: the tiles of the living player characters and NPCs (the hero's committed cell and the AI host's).
    private IEnumerable<Arcanum.Data.Traversal.AreaStepCell> CritterTiles()
    {
        yield return new(HeroCell.X, HeroCell.Y);
        if (_ai is { } ai) foreach (var tile in ai.LiveCritterTiles()) yield return new(tile.X, tile.Y);
    }

    /// <summary>The map the home of the companion <paramref name="opener"/> names (a carried one), else null.</summary>
    internal int? CompanionHomeMap(string opener) => _bodies?.Group?.Companions.FirstOrDefault(c => c.Entity == opener)?.Template.Home.RuntimeMap is { } home && home != MapNumber ? home : null; // as the viewer's: null for a companion of the shown map

    /// <summary>The group of the hero's companions of the moment.</summary>
    public AreaCompanionGroup? Group() => _bodies.Group;

    /// <summary>The viewer's AI host build (AreaAiHostNow/BuildAiScene): the map's NPCs the party does not lead and no companion of the group is, the group's companions as followers; a change of the companions keeps it (<see cref="RegroupAi"/>).</summary>
    private void BuildAi()
    {
        var scene = AiScene();
        _ai?.Retire();
        var map = Area.Snapshot.RuntimeMap;
        // The host is the world's before its first ticks are scheduled, as the old build had it.
        var host = AreaAiAssembly.Host(Session, scene, Events, _round is null ? new AreaCombatWorld(map, () => [], _ => null) : RoundWorld(), map);
        _aiSlot.Built(host, AiStamp(), Area);
        WireAi(host);
        host.ScheduleTicks();
        SyncCreatedCritters(); // a loaded save's created critters are hosted and listed before the first frame
    }

    // The viewer's AreaAiHostNow for a changed group (ARC-COMBAT-4135): the host goes on, and no run or untaken notice of another critter is lost.
    private void TakeChangedGroup()
    {
        if (_ai is { } host && _aiStale) { _aiStale = false; RegroupAi(host); }
    }

    private void RegroupAi(AreaAiHost host)
    {
        if (host.Regroup(AiScene()) > 0) host.ScheduleTicks();
        _pcOverlay = null; _lineOfFire = null;
        SyncCreatedCritters();
    }

    private AreaAiScene AiScene()
    {
        // As the viewer's: a companion that stands on another map is no NPC of this one.
        var held = _bodies.Group?.HeldRows(Session) ?? [];
        var npcs = WorldAssembly.AiRoster(Session, Map, held);
        // ARC-SCRIPT-4323: the shared part of the scene and the host's build are the viewer's own (AreaAiAssembly); the kit's side is KitAiSceneLive, which also gives the scene the removed and switched-on objects of the overlay. What the kit does not play stays as on an empty map.
        var scene = WithRound(WithHeroPush(WithSpells(WithKnockdown(WithProjectiles(WithScriptHooks(AreaAiEmptyScene.On(MapNumber, Chart, Steps, npcs, Combat, () => HeroCell) with { Shared = AreaAiAssembly.Shared(new KitAiSceneLive(this), Session, Chart) }))))));
        // ARC-DEV-4418 (ARC-DEV-116): the maps an NPC's change of place can name: the shown one and the destinations of its exits (the viewer's MapListedNow).
        return scene with { ShowsWindow = Area.Snapshot.Window is not null, LedOut = AreaAiAssembly.LedOut(Session, Map, (_bodies.Group?.Companions.Select(c => c.Entity) ?? []).ToHashSet(StringComparer.Ordinal), held), ConversationPartner = () => _current.Value?.ConversationPartner(), ConversationEnded = npc => _current.Value?.AskTalkEnd(npc), ConversationEnding = npc => _current.Value?._talkEnding == npc, HeroSwitchedOff = () => Travelling, MapListed = map => map == MapNumber || _transfers?.Destinations.ContainsKey(map) == true };
    }

    private AreaAiHostStamp AiStamp() => AreaAiHostStamp.Of(Session, MapNumber, Area);

    private void WireAi(AreaAiHost host)
    {
        host.DoorEnds = end => _doors.EndNodes(end);
        host.ProjectileEnds = end => ProjectileHostNow().EndNodes(end);
        host.HeroEnds = end => Actions.Runs.EndNodes(end);
        host.MissileEnds = end => _missiles?.EndNodes(end);
        host.KnockbackEnds = end => _knockbacks?.EndNodes(end);
        host.FollowerSpeaks = SayFollowerLine;
        host.AiBarks = (entity, lines, listener) => Bark(entity, new(lines, null, false), listener);
    }

    private sealed class KitAiSceneLive(QuestWorld world) : IAiSceneLive
    {
        public GameSessionOwner? Session => world.Session;
        public AreaDoorHost? Doors => world._doors;
        public AreaPortals? Portals => world._portals;
        public AreaCompanionGroup? Group => world._bodies.Group;
        public AreaConversationState? TalkState => world.Talk.State;
        public AreaPcOverlay Overlay => world.PcOverlay;
        public Arcanum.Data.Characters.AiParameterTable? Parameters => world._companions?.Table;
        public bool HumanTiming => true;
        public GaitTiming? BodyTiming(string entity, AreaObjectRecord row) => world.BodyTiming(entity, row);
        public Func<string, (SessionNpcAdvancement Loaded, Arcanum.Simulation.Character.AdvancementModifiers Modifiers)?> NpcSheet => world._npcSheet ?? (_ => null);
        public AreaScriptHooks Hooks => world.ScriptHooks;
        public bool Icy(CellCoord cell) => world.Icy(cell);
    }

    private long _hostMs = 31_000_000L;

    /// <summary>Spends <paramref name="count"/> host frames of 50 ms, as the viewer's frame loop does at 20 frames a second.</summary>
    public void Frames(int count)
    {
        for (var frame = 0; frame < count; frame++)
        {
            _fidgets?.Sync(Session); // the viewer's ProcessAreaAi arms the timed fidget's chain in every frame a game is played
            if (PauseHeld?.Invoke() == true) { Driver.Tick(_hostMs += 50, menuOpen: true); continue; }
            var report = Driver.Tick(_hostMs += 50, menuOpen: false);
            GoalStepsRun += report.GoalSteps.Count; GoalStepsRefused += report.GoalStepsRefused; GoalStepsUnhandled += report.GoalStepsUnhandled;
            if (_round is null) SectorEntriesNow();
            _round?.Frame(); // the viewer's ProcessTurnBasedRound, before the hero moves
            Actions.Frame(++FrameCount);
            DropEndedAttack();
            _itemAim?.ProcessPending(); // the viewer's frame safe point of the item use goals (ARC-DEV-4455)
            // The viewer's AreaAiHostNow (asked at each use): a changed set of companions is taken by the AI host lazily, on the next use after the group was bound again (CompanionsChanged).
            TakeChangedGroup();
            DriveCompanions();
            // The viewer's TouchAreaView: each frame the hero's view square touches its sectors (once the map has a cache).
            if (_residencyOpened) NoteFolds(AreaResidency.TouchView(Session, new(MapNumber), _viewAt ?? HeroCell));
            AfterFrameEncounters();
            Observe();
        }
    }

    // What a frame leaves for the viewer: the floated lines, and the talks the hero's goal reached (ProcessTalkAfterRoute).
    private void Observe()
    {
        EndAskedTalk();
        foreach (var asked in Actions.TalkAsked.ToArray())
            if (Talk.TalkerOf(asked, s => AreaConversationState.EntityId(s.Row), _ => true) is { } speaker) Dialog.Request(speaker);
        Actions.TalkAsked.Clear();
        OpenAskedContainers();
        OpenHeartbeatTalk();
        RunHeroTileScripts();
        RunNpcTileScripts();
        DrainNotices();
        TakeSpellLog();
        DrainFloats();
    }

    private ITileScriptLive TileScripts => _tileScripts ??= new KitTileScripts(this);

    // The hero's map entry pass and the NPC notices are the shared passes (MapEntryPass, NpcTileScripts: ARC-SCRIPT-4322); the kit's live side only notes what ran. Tile scripts only: no printed lines or scripted conversation.
    private void RunHeroTileScripts() => _heroEntries.Run(_transfers, TileScripts);

    private readonly HashSet<(string Attacker, string Target)> _hitPairs = [];

    /// <summary>ARC-DEV-4742: every fidget, fidget sound and skill attempt the AI host told of since the world opened.</summary>
    public List<AreaAiNotice> AiActs { get; } = [];

    // What the AI host tells the viewer, as events: the first hit of each attacker on each target (named as the events name them), which a fight scenario compares (every blow would be hundreds of events).
    private void DrainNotices()
    {
        // With spells asked the notices are taken during a conversation too (an NPC's missile must fly, as in the viewer).
        if (_ai is not { } ai || Dialog.ConversationOpen && !_spellsAsked) return;
        foreach (var notice in ai.DrainNotices())
        {
            RecordCast(notice);
            if (notice.Kind is AreaAiNoticeKind.Fidget or AreaAiNoticeKind.FidgetSound or AreaAiNoticeKind.Skill) AiActs.Add(notice);
            else if (notice.Kind == AreaAiNoticeKind.Missile) LaunchNpcMissile(notice);
            else if (notice.Kind == AreaAiNoticeKind.Hit && !Dialog.ConversationOpen && _hitPairs.Add((ScriptOf(notice.Npc), notice.Target is null ? "-" : ScriptOf(notice.Target)))) Note(new("first-hit", ScriptOf(notice.Npc), notice.Target is null ? "-" : ScriptOf(notice.Target)));
        }
    }

    /// <summary>ARC-DEV-4765: the AI host's cast, release, cast-end, missile and item-use notices since the world opened, as the viewer takes them (its cast counters are these).</summary>
    public List<AreaAiNotice> CastNotices { get; } = [];

    private void RecordCast(AreaAiNotice notice)
    {
        if (notice.Kind is AreaAiNoticeKind.Cast or AreaAiNoticeKind.Release or AreaAiNoticeKind.CastEnd or AreaAiNoticeKind.Missile or AreaAiNoticeKind.ItemUse or AreaAiNoticeKind.CastOverlay) CastNotices.Add(notice);
    }

    // The entered-cell notices of the AI host wait in the shared queue and run as the viewer's do (a carried companion named by its home map); they wait while a conversation is open.
    private void RunNpcTileScripts()
    {
        if (_ai is not { } ai || _transfers is null) return;
        foreach (var notice in ai.TakeEnteredNotices())
            if (notice.Cell is { } at) _npcTiles.Queue(notice.Npc, CompanionHomeMap(notice.Npc), new(at.X, at.Y), body: notice.Body);
        _npcTiles.Run(_transfers, TileScripts);
    }

    private sealed class KitTileScripts(QuestWorld world) : ITileScriptLive
    {
        public bool ConversationOpen => world.Dialog.ConversationOpen;
        public void BeforeHeroEntry(MapEntry step) { }
        public void HeroEntered(MapEntry step, AreaMapUseResult entered, bool transferQueued)
        {
            if (entered.Site is not null) world.Note(new("tile-script", "pc", $"{step.To.X},{step.To.Y} {entered.Outcome}"));
        }
        public void HeroScriptDone(AreaMapTransfers transfers) { }
        public void HeroSectorEntered(MapEntry step, AreaMapUseResult sector, bool transferQueued) { }
        public void RunFollowersNewSector() { }
        public void TransferQueued() { }
        public void CompanionRan(AreaCompanion companion, AreaStepCell cell, AreaScriptedUse ran)
        {
            if (ran.Outcome != AreaScriptedUseOutcome.NoTeleport || ran.Dialog is not null || ran.Lines.Count > 0)
                world.Note(new("tile-script", world.ScriptOf(companion.Entity), $"{cell.X},{cell.Y} {ran.Outcome}"));
            if (ran.Dialog is { } dialog) world.Dialog.Flow.BeginScriptedConversation(dialog); // as the viewer's: a companion's step may start its talk
        }
        public void NpcRan(string npc, int? homeMap, AreaStepCell at, AreaScriptedUse ran)
        {
            world.Note(new("tile-script", world.ScriptOf(npc), $"{at.X},{at.Y} {ran.Outcome}"));
            if (ran.Dialog is { } dialog) world.Dialog.Flow.BeginScriptedConversation(dialog);
        }
        public bool NpcGone(string npc, bool carried) => world._ai is not { } ai || (!carried && ai.Gone(npc));
        public bool NpcGoneOrDead(string npc, bool carried) => world._ai is not { } ai || (carried ? world.Session.QueryNpcDead(npc) : ai.Gone(npc) || ai.DeadCritter(npc));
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

    private readonly Dictionary<string, string> _scriptOf = [];

    /// <summary>The dialog script of the NPC <paramref name="entity"/> (a speaker of the shown map or a follower added to the party), else its entity id.</summary>
    public string ScriptOf(string entity) =>
        _scriptOf.TryGetValue(entity, out var script) ? script
        : Talk.Speakers.FirstOrDefault(s => s.ScriptId > 0 && AreaConversationState.EntityId(s.Row) == entity)?.ScriptId.ToString() ?? entity;

    /// <summary>Names the NPC <paramref name="entity"/> in the events by <paramref name="label"/> (a robber has no dialog script to name it by).</summary>
    public void Name(string entity, string label) => _scriptOf[entity] = label;

    /// <summary>The NPC of the shown map's rows that stands on the world cell <paramref name="cell"/> at the start (its map cell), else null.</summary>
    public string? EntityAt(CellCoord cell) =>
        Map.Seed.Holders.Where(h => h.Kind == SessionHolderKind.Npc && Map.TryGetRow(h.Entity, out var row) && row.WorldX == cell.X && row.WorldY == cell.Y).Select(h => h.Entity).FirstOrDefault();

    /// <summary>The frames spent so far.</summary>
    public int FrameCount { get; private set; }

    /// <summary>The world cell of the speaker or NPC <paramref name="entity"/>: where the AI host has it now, else its map cell.</summary>
    public CellCoord? CellOf(string entity)
    {
        // A companion of the group stands where its own walk put it (the viewer's SpeakerCell: the group's live cell first).
        if (_bodies?.Group?.Companions.FirstOrDefault(c => c.Entity == entity) is { } follower && Chart.ToWorld(follower.Grid.State.CommittedCell) is var live) return new(checked((int)live.X), checked((int)live.Y));
        if (_ai?.Tile(entity) is { } at) return at;
        // One of another map that lies here outside the group (Virgil in the cellar of Caladon).
        if (Known.Place(entity) is { } placed) return placed.Cell;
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
        // The viewer records a companion that stands here (RecordAreaCompanions): its placement beside the hero and the stored cell of its home window.
        if (Session.ApplyChanges(Session.Version, null, AreaCompanionPlacement.Edits(entity, new(map), home, new(map), HeroCell, NeighborDirection.XPlus)).Disposition != GameSessionDisposition.Changed)
            throw new InvalidOperationException("QUEST_COMPANION_HOME");
        Inventory.AttachCompanionHome(Session, entity, map);
        var damaged = Session.ApplyDamage(Session.Version, new AreaCombatHost(Inventory, session: () => Session).Critter(entity)!.Target, new LifeDamage { HitPoints = 1 });
        if (damaged.Disposition != GameSessionDisposition.Changed) throw new InvalidOperationException("QUEST_COMPANION_LIFE");
        _scriptOf[entity] = dialogScript.ToString();
        BindCompanions();
        SpendOpeningHeartbeat(entity);
        return entity;
    }

    /// <summary>Set-up (ARC-SCRIPT-4299): the session's rule mode from here on (the world is built with Steamwoven rules; the hosts read the session's rules at each call).</summary>
    public void UseRules(RuleMode mode)
    {
        if (Session.SelectRules(mode) == GameSessionDisposition.Rejected) throw new InvalidOperationException("QUEST_RULES " + mode);
        Note(new("rules", "session", mode.ToString()));
    }

    /// <summary>Set-up (ARC-SCRIPT-4299): the NPC of <paramref name="dialogScript"/> stands on <paramref name="cell"/> (the AI host's placement of a processed script teleport: its run ends and it stands there), as the owner's save had it when the talk ended; the answer is the <c>npc-placed</c> event.</summary>
    public void PlaceNpc(int dialogScript, CellCoord cell) =>
        Note(new("npc-placed", dialogScript.ToString(), $"{cell.X},{cell.Y} {(Ai.PlaceTeleported(this.EntityOf(dialogScript), cell) is var answer && answer.Contains("->") ? "placed" : answer)}"));

    /// <summary>The hero's arrival on the shown map: the new-sector script of each follower runs, as the viewer's map entry runs it. Returns the outcome of the first.</summary>
    public AreaScriptedUseOutcome? Arrive()
    {
        AreaScriptedUseOutcome? outcome = null;
        foreach (var companion in _bodies.ScriptRows())
        {
            var entered = Use.RunNewSector(new ScrObjectRef(companion.HomeMap, companion.Entity), Session.Rules.Scripts);
            Note(new("new-sector", ScriptOf(companion.Entity), $"script {entered.Run?.Script} {entered.Outcome}"));
            outcome = entered.Outcome;
        }
        return outcome;
    }

    public void Dispose() { ScrRefusalRecord.Shared.Added -= _refused; _extraArt?.Dispose(); _bodyArchives.Dispose(); _stack.Dispose(); }
}
