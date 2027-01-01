using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.Simulation.ChangeOfPlace;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Arcanum.Presentation;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-092 (NPC AI slice I10, first fight): the shown map's AI host in the AREA view. With a hero, every NPC of the shown map
// that is not a companion gets its AI tick (0x4AD6E0) when the map's host is built; the event pump fires the ticks through the host
// (the scheduler's pass: gate, danger update, perform), and each frame the host steps the goal runs on the world clock. An NPC the
// hero hits reacts (the attack event); a fighting NPC walks up tile by tile, swings and bites through the session's NPC hit step. NPC
// bodies are their T0 frames moved with the walker (no walk or attack ART yet). Automated runs (self-test, native smokes) keep the AI
// off unless their stage turns it on, so the other stages stay as they were. In a turn-based round (ARC-WORLD-095) the round host
// runs the NPCs' subturn hooks with this host and their runs pay action points. ARC-WORLD-102: an NPC that knows a spell may choose it
// at its danger update and cast it through the map's cast host (the hero's); its casting goal is timed by its cast eye candy,
// which it shows, and its release's effects reach the spell log, the bodies and the status line. ARC-WORLD-108: an NPC heals
// and fights with the items it holds (potions, scrolls, wands) through the same cast host; the inventory follows a spent item.
// ARC-WORLD-115: the hero's companions here are run too and fight beside it, stepping through their own walk. ARC-WORLD-119: so are
// the free ones (released or cursed), as any leaderless NPC; a leave does not rebuild the host. NOT READY: pickups,
// the attack order's target, NPC ranged attacks, saved NPC positions.
public partial class TerrainViewerApp
{
    // ARC-DEV-4446: the standing host and the rule of its life across window moves (built once, rebound per move) are AreaAiHostSlot (Arcanum.World), the quest kit's too.
    private readonly AreaAiHostSlot _aiSlot = new();
    private protected AreaAiHost? _aiHost => _aiSlot.Host;
    private protected AreaAiHostStamp? _aiHostStamp { get => _aiSlot.Stamp; set => _aiSlot.Stamp = value; }
    // ARC-COMBAT-4127: the hero's followers outside the group the host was last told of.
    private string _aiHostLedOut = "";
    private string _aiHostGroup = "";
    private protected AreaLoadResult? _aiHostArea => _aiSlot.Area;
    // True while a window move publishes the next window of the same session: the unbinding it runs keeps the host (its casting runs end).
    private bool _aiKeepAcrossWindowMove;
    // ARC-DEV-119: how many hosts were built and how often a window move rebound the standing one (the soak smoke reads them).
    private protected int _aiHostBuilds { get => _aiSlot.Builds; set => _aiSlot.Builds = value; }
    private protected int _aiHostRebinds { get => _aiSlot.Rebinds; set => _aiSlot.Rebinds = value; }
    // The AI smoke stage turns the AI on in an automated run.
    private protected bool _aiForSmoke;
    // ARC-DEV-272: the hero's fidgets the AI host reported.
    private protected int _heroFidgets;
    // ARC-DEV-3845: the AI host's goal steps the frames took (the soak-moves stage reads that the host runs across the window moves).
    private protected long _aiStepsSeen;
    private string? _aiNotice;
    // The line of fire the AI reads, rebuilt once per frame.
    private protected readonly KeptWith<GameSessionOwner, Tuple<ulong, AreaLineOfFire?>> _aiLineOfFire = new();
    // ARC-DEV-118 (MIG9 S5b): the main map's host chart over the loaded sectors, built with the map's sector cache (a window move keeps it).
    private protected AreaSectorChart? _sectorChart;
    private (ObjectMark Session, int Map)? _sectorChartKey;

    // ARC-DEV-116: the waiting requests of NPCs outlive a rebuilt host; they belong to one session and one shown map.
    private (ObjectMark Session, int Map, List<(string Npc, int Map, CellCoord Cell)> Queue)? _homecomingQueue;

    private List<(string Npc, int Map, CellCoord Cell)> HomecomingQueue(GameSessionOwner session, int map)
    {
        if (_homecomingQueue is { } held && ReferenceEquals(held.Session, ObjectMark.Of(session)) && held.Map == map) return held.Queue;
        _homecomingQueue = (ObjectMark.Of(session), map, []);
        return _homecomingQueue.Value.Queue;
    }

    // ARC-WORLD-1837: likewise the script teleports waiting for the slot.
    private (ObjectMark Session, int Map, List<(string Npc, int Map, CellCoord Cell, ChangeOfPlaceFlags Flags, int Seconds)> Queue)? _scriptTeleportQueue;
    private List<(string Npc, int Map, CellCoord Cell, ChangeOfPlaceFlags Flags, int Seconds)> ScriptTeleportQueue(GameSessionOwner session, int map)
    {
        if (_scriptTeleportQueue is { } held && ReferenceEquals(held.Session, ObjectMark.Of(session)) && held.Map == map) return held.Queue;
        _scriptTeleportQueue = (ObjectMark.Of(session), map, []);
        return _scriptTeleportQueue.Value.Queue;
    }

    private protected bool AiEnabled => !AutomatedVisualRun || _aiForSmoke;

    /// <summary>The shown map's AI host, built again when the session, the map or the party changes (its runs and movers are not saved, so a load or a
    /// map change stands every NPC on its map data's cell); null without a hero, combat values or a grid. ARC-DEV-119 (MIG9 S5c): a window move of the
    /// main map does not build it again: the host is the map's, and the scene the new window gave it replaces the old (<see cref="AreaAiHost.Rebind"/>);
    /// a map without a window (a whole map, the cave) is built again when its area is.</summary>
    private protected AreaAiHost? AreaAiHostNow()
    {
        if (!AiEnabled || _areaSession is not { } session || session.QueryHero() is null || _combatHost is not { } combat || _readyArea is not { } area
            || _worldActor.Session is not AreaGridSession grid || _inventoryHost?.Maps.FirstOrDefault(m => m.RuntimeMap == CurrentAreaMap) is not { } map)
        {
            if (_aiHost is not null) { RetireAiHost(); _aiHostStamp = null; _pcOverlay = null; }
            return null;
        }
        // ARC-WORLD-115: the companions standing here change who the host runs (a rebuilt group with the same ones keeps the host: their
        // walks are read from the group of the moment). ARC-WORLD-119: the host runs the group's companions whether they follow or not,
        // and a group companion's leave ends its own run in the host (AreaAiHost.ObserveLeaves). ARC-COMBAT-4127: the hero's followers
        // outside the group join and leave the host's NPCs while it goes on (AreaAiHost.Reroster).
        var companions = _areaCompanions?.HeldRows(session) ?? [];
        var ledOut = AiLedOut(session, map, companions);
        var ledOutNow = string.Join(",", ledOut);
        var windowed = area.Snapshot.Window is not null;
        var stamp = AreaAiHostStamp.Of(session, CurrentAreaMap, area);
        var groupNow = string.Join(",", _areaCompanions?.Companions.Select(c => c.Entity) ?? []);
        var step = _aiSlot.Decide(stamp, area);
        if (step != AreaAiHostStep.Build)
        {
            var kept = _aiHost!;
            if (step == AreaAiHostStep.Keep)
            {
                if (ledOutNow != _aiHostLedOut || groupNow != _aiHostGroup)
                {
                    var regrouped = groupNow != _aiHostGroup;
                    _aiHostLedOut = ledOutNow; _aiHostGroup = groupNow;
                    var now = BuildAiScene(session, area, grid, map, combat, companions, ledOut);
                    // ARC-COMBAT-4135: a follower entering or leaving the companion group changes who the host runs, and ends no run of another critter.
                    var back = regrouped ? kept.Regroup(now) : kept.Reroster(now.Npcs, now.LedOut);
                    _pcOverlay = null; _aiLineOfFire.Clear();
                    var asked = back > 0 ? kept.ScheduleTicks() : 0;
                    GD.Print($"{(regrouped ? "ARC-COMBAT-4135 ai-host regroup" : "ARC-COMBAT-4127 ai-host reroster")} map={CurrentAreaMap} npcs={kept.Scene.Npcs.Count} led-out={now.LedOut.Count} ticks-wanted={back} ticks-refused={asked}");
                }
                SyncCreatedCritters(session, kept); return kept;
            }
            // ARC-DEV-119: the map's window moved; the host goes on over the scene the new window gives.
            var rebound = BuildAiScene(session, area, grid, map, combat, companions, ledOut);
            if (groupNow != _aiHostGroup) kept.Regroup(rebound); // ARC-COMBAT-4135: the joiner's mover and rows go before the window's scene
            _aiSlot.Rebound(rebound, area);
            _aiHostLedOut = ledOutNow; _aiHostGroup = groupNow; _pcOverlay = null; _aiLineOfFire.Clear();
            if (windowed) StartSectorChart(session, CurrentAreaMap, area, grid);
            var late = kept.ScheduleTicks();
            GD.Print($"ARC-DEV-119 ai-host rebound map={CurrentAreaMap} npcs={kept.Scene.Npcs.Count} window-npcs={rebound.Npcs.Count} companions={kept.RunCompanions.Count} ticks-refused={late}");
            SyncCreatedCritters(session, kept);
            return kept;
        }
        RetireAiHost();
        var scene = BuildAiScene(session, area, grid, map, combat, companions, ledOut);
        var mapNumber = CurrentAreaMap;
        // ARC-SCRIPT-4323: the host and its death notice are the shared build (Arcanum.World); the viewer's ends and its residency follow, then the first ticks.
        var host = AreaAiAssembly.Host(session, scene, AreaEvents, AreaCombatWorldNow(), mapNumber);
        _aiSlot.Built(host, stamp, area); _aiHostLedOut = ledOutNow; _aiHostGroup = groupNow; _pcOverlay = null;
        host.ViolenceFilter = _gameSettings.ViolenceFilter; // ARC-UI-1737: the dying goal's art node reads it
        host.DoorEnds = DoorRunEnded;
        host.MissileEnds = MissileRunEnded;
        host.ProjectileEnds = ProjectileRunEnded;
        host.KnockbackEnds = KnockbackRunEnded;
        host.HeroEnds = HeroRunEnded;
        host.FollowerSpeaks = SayFollowerLine;
        host.AiBarks = AiBarkSpeaks;
        // ARC-DEV-104 (MIG9 S4): a whole map opens its residency and sector cache once per map open; the arrival pre-cache folds the 3 × 3
        // sectors around the hero, whose NPCs get their first tick there. The delayed ticks below go only to NPCs without one.
        if (AreaResidency.Open(session, area, map, scene.HeroCell()) is { } opened)
            GD.Print($"ARC-DEV-104 residency map={mapNumber} status={opened.Residency.Status} rows={opened.Residency.Rows} sectors={opened.Sectors?.ToString() ?? "-"}"
                + $" extent={opened.Extent.SectorsX}x{opened.Extent.SectorsY} folds={opened.Arrival?.Folds.Count ?? 0}"
                + $" ticks={opened.Arrival?.Folds.Sum(f => f.Npcs.Count - f.Refused.Count) ?? 0} failure={opened.Arrival?.Failure.ToString() ?? "-"}"
                + (opened.Residency.Detail.Length > 0 ? $" detail={opened.Residency.Detail}" : ""));
        if (windowed) StartSectorChart(session, mapNumber, area, grid); else DropSectorChart();
        var refused = host.ScheduleTicks();
        GD.Print($"ARC-WORLD-092 ai-host map={mapNumber} npcs={scene.Npcs.Count} companions={host.RunCompanions.Count} ticks-refused={refused} table={scene.Shared.Parameters is not null}");
        SyncCreatedCritters(session, host);
        return host;
    }

    // A method, not a lambda: the barks go to the host and a lambda here would share AreaAiHostNow's closure and keep the map's area alive.
    private void AiBarkSpeaks(string entity, Arcanum.Simulation.Party.LoyaltyLines lines, string? listener) => SayLine(entity, lines, listener, refusesFightOrFlee: false);

    // ARC-WORLD-1162: the beds of the shown map with the world cell each stands on (map mode only: the cave's transitions hold none).
    private protected IReadOnlyList<(AreaObjectKey Key, CellCoord Cell)> PlacedBeds() =>
        _mapTransfers is not { } transfers ? []
            : [.. transfers.Beds.Select(key => (Key: key, Row: transfers.Object(key))).Where(bed => bed.Row.WorldX is not null && bed.Row.WorldY is not null)
                .Select(bed => (bed.Key, new CellCoord(checked((int)bed.Row.WorldX!.Value), checked((int)bed.Row.WorldY!.Value))))];

    // ARC-AI-1655: the lines an NPC's pickup made the item's scripts print, as the message window posts any script's printed line.
    private void PostNpcPickupLines(AreaAiNotice notice) => PostScriptLines(notice.Messages);

    // ARC-AI-1655, ARC-MAGIC-1745: printed lines of item scripts an NPC's move ran (pickup, wield, rewield, regeneration's best-items wield), posted as any script's printed line.
    private void PostScriptLines(IEnumerable<SessionScriptMessage> lines)
    {
        foreach (var entry in AreaScriptMessages.MessageEntries([.. lines])) PostMessage(entry, "script line");
    }

    // ARC-SCRIPT-4495: the printed lines and eye candy of the item scripts a best-wield of the hero ran, as a follower's rewield shows them.
    private void ShowEquipBest(EquipBestResult result)
    {
        var show = AreaEquipBestShow.Of(result);
        foreach (var entry in show.Lines) PostMessage(entry, "script line");
        _queuedScriptEyeCandies.AddRange(show.EyeCandies);
    }

    // ARC-COMBAT-4127: the hero's followers, following or waiting, that are no group companion here (nor a companion row of the shown map).
    private string[] AiLedOut(GameSessionOwner session, AreaInventoryMap map, IReadOnlySet<AreaObjectKey> companions)
    {
        // A visitor from another home map has no row here: the group's entities count too.
        var group = (_areaCompanions?.Companions.Select(c => c.Entity) ?? []).ToHashSet(StringComparer.Ordinal);
        return AreaAiAssembly.LedOut(session, map, group, companions);
    }

    /// <summary>The scene the shown window gives the AI host: its chart and evidence, the rows its map data holds (the companions and the NPCs the party leads
    /// left out) and the viewer's live providers.</summary>
    private AreaAiScene BuildAiScene(GameSessionOwner session, AreaLoadResult area, AreaGridSession grid, AreaInventoryMap map, AreaCombatHost combat,
        IReadOnlySet<AreaObjectKey> companions, IReadOnlyCollection<string> ledOut)
    {
        var npcs = WorldAssembly.AiRoster(session, map, companions);
        var mapNumber = CurrentAreaMap;
        var live = new ViewerAiSceneLive(this);
        return new AreaAiScene
        {
            RuntimeMap = mapNumber, Chart = grid.Chart, Steps = grid.Snapshot, Npcs = npcs, LedOut = ledOut, Combat = combat, HeroCell = live.HeroCell, Shared = AreaAiAssembly.Shared(live, session, grid.Chart),
            // ARC-DEV-137 (MIG13 S6): the critter-state goals time the fall, the get-up and the dying animation by the NPC's ART.
            AnimationClip = NpcAnimationClip,
            // ARC-DEV-118 (MIG9 S5b): a window of the main map reads the sectors its session's cache has loaded, not the window.
            ShowsWindow = area.Snapshot.Window is not null, LoadedSteps = area.Snapshot.Window is not null ? () => _sectorChart?.Steps : null,
            SectorsTouched = area.Snapshot.Window is not null ? RequestSectorChart : null,
            // ARC-AI-1605 (AW18, VBG9): the hero's and a companion's sight and sound lines start at the rest of the step they are walking (their anchor's offset inside the committed cell).
            ObserverStep = id => id == Arcanum.Simulation.Ai.AiSchedulerRules.Pc
                ? _worldActor.Session is AreaGridSession walker ? HeroSightOffset(walker) : null
                : _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == id) is { } follower
                    ? AreaCompanionGroup.OffsetOf(follower) : null,
            // ARC-SCRIPT-1773 (CS5): obj can see obj with the hero as the observer reads the hero's drawn facing (the octant of the object rotation, as the knockback host reads it).
            HeroRotation = () => _worldActor.Session is AreaGridSession ? _worldActor.State.Facing : null,
            LineOfFire = () => AiLineOfFire(),
            DropMap = AreaDropMapNow,
            // ARC-WORLD-1157 (SZ6): a generator's off-screen option reads the game window and the generator's drawn rectangle.
            Screen = () => new RestockScreen(this),
            HeroWorn = () => _combatHost?.HeroWornNow(session, _areaKitDurability),
            // ARC-AI-2673 (ledger DSV5): an NPC's repair of an item the PC holds; a kit item's baseline lives in the hero load, not in the session.
            HeroItemCondition = entity => _inventoryHost?.RepairBaseline(session, entity, _areaKitDurability),
            HeroCombatMode = CombatModeContext,
            HeroTurnBased = () => _turnBasedSetting,
            FightMayBegin = () => !SleepOpen && !WorldMapOpen && !AreaTransferPending && !_worldResetPending && !_worldReloadPending && _worldLifecycleSession is null,
            HeroAutoAttack = () => _gameSettings.AutoAttack,
            // ARC-COMBAT-5628: the fast walk of an NPC or a follower in its own turn of a round.
            FastTurnBased = () => _gameSettings.FastTurnBased,
            NextTurnDecides = () => HeroCombat.StepNextTurn(),
            TileScriptOn = cell => _mapTransfers?.TileScript(new(cell.X, cell.Y)) is not null,
            // ARC-DEV-287 (MIG13 tail T6): the hero is pushed by the knockback through its grid actor.
            HeroPush = new AreaHeroPush(new ViewerHeroPush(this)),
            // ARC-DEV-126 (MIG12 S7): a dialog is no pause, so the NPC the hero talks with is the AI gate's conversation partner and stands still (TL: the gate's Conversation stop).
            ConversationPartner = ConversationPartnerEntity, HeroSwitchedOff = () => WorldMapTravelling,
            ConversationEnded = npc => { _conversationEndPending = npc; DialogFlow.EndAccepted(npc); }, ConversationEnding = npc => _conversationEndPending == npc,
            HeroIdle = HeroIdleForRound, HeroFallCut = () => _heroKnockdown.FallCut,
            // ARC-WORLD-102: the spell answers and the casts go through the map's cast host; its eye candy times an NPC's casting goal.
            Spells = SpellCasterNow,
            CastEyeCandy = NpcCastEyeCandy,
            MissileArt = spell => SpellMissileArt(spell) is not null,
            // ARC-MAGIC-1189 (TT10, SP2): an NPC's or a companion's step checks the next tile for a trap it spots with its own roll.
            Traps = AreaTrapsNow,
            // ARC-SCRIPT-1590: an NPC's item use runs the item's use script (the food script 30282 heals the eater and destroys the food).
            ItemUseScript = AiItemUseScript,
            CatchingThief = AiCatchingThief,
            CaughtThief = AiCaughtThief,
            // ARC-AI-2821 (TQ14, 0x4AE120): the will-KOS script (point 22) of an NPC that decides on a candidate; its skip default vetoes the kill-on-sight.
            WillKos = AiWillKos,
            GuardCatchingThief = AiGuardCatchingThief,
            // ARC-DEV-258 (MIG13 S14n): an NPC's thrown grenade flies as a projectile.
            LaunchThrown = AiLaunchThrown,
            // ARC-DEV-282: an NPC's arrow or bullet flies as a projectile and strikes through the AI host.
            LaunchShot = AiLaunchShot,
            // ARC-COMBAT-1140 (RA4): a door, container, scenery, trap or wall that stops the line of fire takes the shot: its target, its flight and the follow-up of an object hit.
            ObjectTarget = row => _areaSession is { } objectOwner && !IsAreaCompanion(row.Key) ? ObjectTargets()?.Target(objectOwner, row.Key, AreaTrapped) : null,
            LaunchShotAtObject = AiLaunchShotAtObject,
            ObjectStruck = NpcObjectHit,
            // ARC-TECHNOLOGY-1619 (VB2-2 gap d): a trap's shooter object (an object that is no critter) as the attack event reads it.
            ObjectFacts = AiObjects.Facts,
            // ARC-COMBAT-1776 (0x42A4E0): the door, window or container a pick-locks goal's target string names, as the session picks it, at the light of its cell.
            PickLockTarget = AiPickLockTarget,
            // ARC-AI-2625 (0x4C7160 case 7, target test 0x4BBDD0): the trap class of the object a spot-trap attempt names.
            TargetTrapClass = target => _spellCastMap?.Row(target) is { } trapRow && AreaTrapsNow() is { } areaTraps ? areaTraps.TargetClass(trapRow) : Arcanum.Simulation.Traps.TrapClass.None,
            // ARC-AI-1636: an NPC's attack on the object it holds as its focus is the session's object attack on the map row the cast id names.
            ObjectAttackTarget = AiObjects.AttackTarget,
            // ARC-DEV-261 (GT198): the victims' taking-damage scripts (point 0x17) of the NPCs' attacks, throws and knockback bumps.
            TakingDamage = TakingDamageGoesOn,
            // ARC-SCRIPT-1483: the combat-point scripts (hit, critter hits, critical hit) of the NPCs' hits.
            HitScripts = RunHitScripts,
            // ARC-SCRIPT-2828: the critical-hit scripts of the worn armour of a critical damage step.
            ArmourScripts = RunArmourScripts,
            // ARC-RENDER-038: an NPC's attack plays its body's attack ART for its animation and the weapon it shows.
            AttackArt = NpcAttackArt, HeroHasCrouchArt = _bodies.HeroHasCrouchArt,
            AlertedSound = AiAlertedSound,
            // ARC-DEV-116 (MIG11 S5): the maps an NPC's change of place can name.
            MapListed = MapListedNow,
            Homecomings = HomecomingQueue(session, mapNumber),
            ScriptTeleports = ScriptTeleportQueue(session, mapNumber),
            // ARC-WORLD-1162 (SWB17–SWB21): the shown map's beds and who lies in them, the hero's rest's occupancy too.
            Beds = new AreaAiBeds(_bedOccupancy, PlacedBeds),
            // ARC-AI-1313: the dark wander compares the light of a candidate tile with the NPC's own (the light-aware checks' sampler).
            CellLight = cell => AreaCellLightLevel(cell.X, cell.Y),
            // ARC-AI-1486: a loot window on a container lowers the item system's pickup switch (0x5E8800), so no NPC starts a pickup meanwhile.
            LootWindowOpen = () => LootWindowOnContainer,
            // ARC-AI-1655: an NPC's pickup runs the item's get and insert-item scripts through the shown map's item script host.
            ItemScripts = () => _inventoryHost?.ItemScripts(session),
        };
    }

    /// <summary>ARC-DEV-126: the entity of the NPC the hero is talking with, or null. ARC-WORLD-4184: a barter or item service window holds nobody, as in the original.</summary>
    private protected string? ConversationPartnerEntity()
    {
        // ARC-WORLD-4184 (FG6, FG9, FG13, GT139): only a dialog holds its speaker; the barter and item service windows hold nobody (the dialog ended before they opened).
        return AreaAiPartnerRules.Partner(ConversationOpen && _conversationSpeaker is { } talking ? AreaConversationState.EntityId(talking.Row) : DialogFlow.AcceptedPartner);
    }

    // ARC-DEV-4746: the thief, will-KOS, item, damage, armour, hit, raise, use and leader-killing script hooks are the shared AreaScriptHooks (Arcanum.World).
    private bool AiCatchingThief(string victim, string thief) => ScriptHooks.CatchingThief(victim, thief);
    private bool AiGuardCatchingThief(string witness, string actor, string guarded) => ScriptHooks.GuardCatchingThief(witness, actor, guarded);
    private void AiCaughtThief(string thief, string victim) => ScriptHooks.CaughtThief(thief, victim);
    private bool AiWillKos(string npc, string candidate) => ScriptHooks.WillKos(npc, candidate);

    // ARC-WORLD-114: the heartbeats whose refusal was logged (one line per NPC, point and reason, as the tick repeats every few seconds).
    private readonly HashSet<string> _heartbeatRefusalsLogged = new(StringComparer.Ordinal);
    // ARC-WORLD-114: the NPCs a heartbeat script killed or switched off (the pre-made smoke counts them).
    private protected int _heartbeatKills, _heartbeatOffs;

    // ARC-DEV-4733: the shared AreaAiObjects (Arcanum.World), the kit's too.
    private AreaAiObjects? _aiObjects;
    private protected AreaAiObjects AiObjects => _aiObjects ??= new(() => _areaSession, () => _spellCastMap, ObjectTargets, AreaTrapped, IsAreaCompanion);

    /// <summary>ARC-WORLD-114: an NPC's first-heartbeat or heartbeat script through the shown map's use-script host (the shared <see cref="AreaScriptHooks.Heartbeat"/>, ARC-SCRIPT-4323), whose toggle state and
    /// kill reach the session; true lets the tick go on. A run that is refused or not applied goes on as without a script.</summary>
    private bool AiHeartbeat(AiScriptPoint point, string npc) => ScriptHooks.Heartbeat(point, npc);

    /// <summary>ARC-SCRIPT-2820 (TQ12, 0x4A8570, 0x4B7630): an NPC's start-combat (15) or end-combat (16) script through the shown map's use-script host (<see cref="AreaUseScriptHost.RunCombatPassPoint"/>), with the NPC's danger source ("pc" for the hero, none without one) as the
    /// triggerer; the callers ignore the answer. It runs on every AI pass of an NPC in combat mode, so a miss on the slot returns before anything else; a refused run is logged once per NPC, point and outcome, like the heartbeat's.</summary>
    private void AiCombatScript(AiScriptPoint point, string npc, string? triggerer) => ScriptHooks.CombatScript(point, npc, triggerer);

    private bool AiItemUseScript(string npc, string item, string? target) => ScriptHooks.NpcItemUse(npc, item, target);

    // ARC-SCRIPT-047: the conversation a heartbeat asked for is held by the dialog flow (Arcanum.World, ARC-SCRIPT-4327) and opens after the event pump that ran the tick.
    private void OpenHeartbeatConversation() => DialogFlow.OpenHeartbeatConversation();

    /// <summary>ARC-SCRIPT-047: an NPC's live cell for a script's vicinity: where the AI walked it, a companion's committed cell; null for
    /// an NPC that stands where its map data puts it.</summary>
    // ARC-DEV-328: a companion carried here is named by its home map and stands where the group holds it (the original keeps one object wherever it stands).
    private CellCoord? ScriptCritterCell(Arcanum.Scripting.Scr.ScrObjectRef obj)
    {
        if (obj.Map != CurrentAreaMap && _areaCompanions?.Companions.Any(c => c.Entity == obj.Code && c.Template.Home.RuntimeMap == obj.Map) != true) return null;
        if (obj.Map == CurrentAreaMap && _aiHost is { } ai && ReferenceEquals(ai.Session, _areaSession) && ai.Movers.IsMoved(obj.Code) && ai.Movers.Of(obj.Code) is { } mover)
            return new(checked((int)mover.Cell.X), checked((int)mover.Cell.Y));
        if (_areaCompanions?.Companions.FirstOrDefault(c => c.Entity == obj.Code && c.Template.Home.RuntimeMap == obj.Map) is { } companion && _worldActor.Session is AreaGridSession grid)
        {
            var cell = grid.Chart.ToWorld(companion.Grid.State.CommittedCell);
            return new(checked((int)cell.X), checked((int)cell.Y));
        }
        return null;
    }

    // ARC-SCRIPT-4250 (FM1): a companion body held here that a script names by its home map.
    private bool ScriptCarriedHere(Arcanum.Scripting.Scr.ScrObjectRef obj) => _areaCompanions?.Companions.Any(c => c.Entity == obj.Code && c.Template.Home.RuntimeMap == obj.Map) == true;

    // ARC-DEV-4751: a script's kill, damage, heals, vitals and transform percentages are the shared AreaScriptCritterWrites (Arcanum.World); the viewer's side is TerrainViewerScriptWritesLive.cs.
    private bool CanKillByScript(Arcanum.Scripting.Scr.ScrObjectRef obj) => ScriptWrites.CanKill(obj);
    private protected bool KillByScript(Arcanum.Scripting.Scr.ScrObjectRef obj) => ScriptWrites.Kill(obj);
    private bool HealFatigueByScript(Arcanum.Scripting.Scr.ScrObjectRef obj, int amount) => ScriptWrites.HealFatigue(obj, amount);
    private protected string DamageByScript(string victim, int amount, int type, bool unresistable) => ScriptWrites.Damage(victim, amount, type, unresistable);

    // ARC-DEV-261: the id a script's object handle holds for a cast's object id: an NPC's is the same entity, a door, container, scenery or trap is known to the cast by its row and to the script by its session entity.
    private string ScriptCodeOfCast(string castId) =>
        castId == SessionSpellCaster.Hero || _spellCastMap?.Row(castId) is not { } row ? castId : ObjectTargets()?.EntityOfKey(row.Key) ?? castId;

    private bool TakingDamageGoesOn(string victim, string? attacker) => ScriptHooks.TakingDamageGoesOn(victim, attacker);
    private SessionDropScriptAnswer RunItemDropScript(SessionDropScriptRequest request) => ScriptHooks.ItemDrop(request);
    private Action<SessionArmourCriticalEvent> HeroArmourScripts(string victim) => armour => RunArmourScripts(SessionSpellCaster.Hero, victim, armour);
    private void RunArmourScripts(string attacker, string victim, SessionArmourCriticalEvent armour) => ScriptHooks.ArmourScripts(attacker, victim, armour);
    private bool RaiseGoesOn(string target, string? healer) => ScriptHooks.RaiseGoesOn(target, healer);
    private Action<SessionHitScriptEvent> HeroHitScripts(string victim) => hit => RunHitScripts(SessionSpellCaster.Hero, hit.SelfHit ? SessionSpellCaster.Hero : victim, hit);
    private void RunHitScripts(string attacker, string victim, SessionHitScriptEvent hit) => ScriptHooks.HitScripts(attacker, victim, hit);
    private bool UseScriptOfCast(string target) => ScriptHooks.UseScriptOfCast(target);

    /// <summary>ARC-MAGIC-031: hands the shown session the ground under the hero (<see cref="GameSessionOwner.HeroGround"/>: the sector's aptitude adjustment and the tile facts the mage backgrounds read) from the shown
    /// area's snapshot, the hero's committed cell and the module's tile-name table; called wherever the viewer takes a session, with <see cref="AttachAreaDyingScript"/>.</summary>
    private (GameSessionOwner?, int, int, Arcanum.Data.Lighting.CarriedLightSize, long) _heroLightKey;
    private int _heroLightLevel;

    private void AttachAreaHeroGround()
    {
        if (_areaSession is not { } session) return;
        // The hero's cell is chart-relative and the snapshot's are world cells, so the chart goes with it. The shown area counts only while it is the session's map (the session is attached a moment before
        // the area is shown on a map change).
        var ground = new AreaHeroGround(() => _readyArea is { } area && area.Snapshot.RuntimeMap == session.QueryActor().Map.RuntimeMap ? area.Snapshot : null,
            () => _worldActor.Session is AreaGridSession grid ? (grid.Chart, grid.State.CommittedCell) : null, () => CueContent().Tiles);
        session.HeroGround = ground.Read;
        // ARC-WORLD-3975 (AQ3, AQ5): an NPC's aptitude adds the adjustment of the sector it stands in (where the AI host holds it now, a carried companion where the party holds it); 0 for an NPC of no known place.
        session.NpcSectorAptitude = NpcSectorAptitude;
        // ARC-SKILLS-4006: the light at the hero's cell, asked only for a hero with background 68, when its stats are read. The edge scroll reads the stats at every step, so the answer is kept
        // per hero cell, carried-light size and half second of game time (the ambient follows the hour, the lights are posed by time) and recomputed only when one of them changes.
        session.HeroLight = () =>
        {
            if (_worldActor.Session is not AreaGridSession grid || AreaHeroGround.WorldCell(grid.Chart, grid.State.CommittedCell) is not { } at) return Arcanum.Simulation.Combat.AttackRules.MaxLightLevel;
            var key = (session, at.X, at.Y, HeroCarriedSize(), session.QueryClockSnapshot().GameTimestampMs / 500);
            if (_heroLightKey != key) { _heroLightKey = key; _heroLightLevel = AreaCellLightLevel(at.X, at.Y); }
            return _heroLightLevel;
        };
    }

    /// <summary>ARC-DEV-312: hands the shown session the dying-script question (<see cref="GameSessionOwner.DyingScript"/>); called wherever the viewer takes a session (created, carried over a map change, loaded).</summary>
    private void AttachAreaDyingScript()
    {
        if (_areaSession is not { } session) return;
        session.DyingScript = DyingGoesOn;
        session.KillStarted = DropQueuedFloaters;
        // ARC-WORLD-4665: the dead test of the death mark's readers (0x45D8D0) builds an NPC's life with the shown map's combat host.
        WorldAssembly.LinkNpcLives(session, () => _combatHost);
        WorldAssembly.LinkRaisedPools(session, () => _readyArea is { } area && area.Snapshot.RuntimeMap == session.QueryActor().Map.RuntimeMap ? UseScriptHost(area.Snapshot) : null);
        // ARC-SCRIPT-2859: the kill step's leader-killing scripts (point 20) of the hero's followers.
        session.LeaderKillingScript = RunLeaderKillingScript;
        // ARC-COMBAT-1141 (GT210): the script kill and the poison tick ask the NPC's taking-damage script too (no attacker); a victim that is not on the shown map has none here.
        session.TakingDamageScript = request => request.Map != CurrentAreaMap || TakingDamageGoesOn(request.Victim, request.Attacker);
        // ARC-SCRIPT-2853: the drop script (point 5) of an item a critical, an arm hit or a spell's weapon block drops.
        session.DropScript = RunItemDropScript;
        // ARC-SCRIPT-2856: the wield-off and remove-item scripts (25, 28) of the worn item an NPC's drop takes off it, over the NPC's script context; their printed lines and eye candy are shown here.
        session.NpcWearerScripts = npc => AreaEvents.NpcWieldScripts(session.QueryActor().Map, npc);
        // ARC-SCRIPT-2886: the same scripts of the worn item the hero's critical drop takes off it, over the hero's item script host.
        session.HeroWearerScripts = () => _inventoryHost?.ItemScripts(session);
        // ARC-SCRIPT-4264: and the item spell executors, for the wield-off spells of a worn item that breaks.
        session.StandingItemTriggers = () => ReferenceEquals(_areaSession, session) ? ItemTriggersNow() : null;
        session.ItemRunOutput = (lines, candies) => { PostScriptLines(lines); QueueScriptEyeCandies(candies); };
        // ARC-SCRIPT-4036: a rewield after a point write of the hero (auto-level, sheet click) that cannot run is logged; the write stands.
        session.HeroRewieldRefused = failure => GD.Print($"ARC-SCRIPT-4036 hero-rewield refused={failure}");
        // ARC-SCRIPT-2900: the item script host of the item events a session call runs without a host of its own (the remove-item script of the ammunition a shot or a payment empties, the coins paid out).
        session.StandingItemScripts = () => _inventoryHost?.ItemScripts(session);
        // ARC-AI-1530: the danger setter's enter-combat and exit-combat scripts (slots 13 and 14) of an NPC of the shown map.
        session.DangerHookScript = RunDangerHook;
        // ARC-WORLD-1301 (VPG6): a container with flag 0x200 that breaks before it was opened generates its goods through the same restock host as the loot window's first open (not ready until the barter data has loaded: it then spills the stored items).
        session.GenerateOnceWorld = () => AreaEvents;
    }

    private void RunLeaderKillingScript(SessionLeaderKillingRequest request) => ScriptHooks.LeaderKilling(request);

    /// <summary>
    /// ARC-DEV-312 (DY1–DY3, MIG13 slice 4): the dying script (point 12) of an NPC whose life step has just killed it, asked by the session before the death processing, with the killer as the triggerer, through the shown map's
    /// use-script host: true when the death goes on (no script, a script that ran default, or one the viewer cannot apply), false when the script skipped the default and stopped the whole processing. A death on another map
    /// than the shown one has no script here. The PC has no script (the session asks for NPCs only).
    /// </summary>
    private bool DyingGoesOn(SessionDyingRequest request) => ScriptHooks.DyingGoesOn(request);

    /// <summary>
    /// ARC-AI-1530 (ledger VB2-6): the enter-combat (13) or exit-combat (14) script of an NPC of the shown map the danger setter just moved into or out of FIGHT, through the shown map's use-script host
    /// (<see cref="AreaUseScriptHost.RunDangerPoint"/>) with the setter's target as the triggerer (none for an exit with no target); the setter ignores the answer, so a run that is refused or not applied is said and nothing else follows.
    /// </summary>
    private void RunDangerHook(SessionDangerHook hook) => ScriptHooks.DangerHook(hook);

    private protected string HealHitPointsByScript(string victim, int amount) => ScriptWrites.HealHitPoints(victim, amount);
    private AreaScriptVitals? ScriptVitals(string npc) => ScriptWrites.Vitals(npc);
    private bool CarryTransformVitals(GameSessionOwner session, string entity, int hitPointPercent, int fatiguePercent) => ScriptWrites.CarryTransformVitals(session, entity, hitPointPercent, fatiguePercent);

    /// <summary>ARC-SCRIPT-2519 (TI5c): the facing an NPC of the shown map stands in now: its mover's (the AI walked or turned it), a follower's own (ARC-RENDER-5886: the companion group moves it, at home and away), else the rotation of its map art (its T0 body's nominal facing); null when the host does not hold it or its body is unknown.</summary>
    private protected Arcanum.Simulation.Movement.NeighborDirection? ScriptNpcFacing(string entity)
    {
        if (_areaCompanions?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion) return companion.Facing;
        if (AreaAiHostNow() is not { } host) return null;
        if (host.Movers.Of(entity) is { } mover) return mover.Facing;
        return host.Scene.Npcs.FirstOrDefault(npc => npc.Entity == entity) is { } held && NpcT0Body(held.Row.Key) is { } command && TryBodyVisual(command.Visual, out var visual) && visual.NominalFacing is >= 0 and <= 7
            ? (Arcanum.Simulation.Movement.NeighborDirection)visual.NominalFacing : null;
    }

    // ARC-SCRIPT-3530: the record of a companion the party holds here (its home map's, which the shown map's rows need not hold).
    private Arcanum.Data.Area.AreaObjectRecord? CompanionRow(string npc) => _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == npc)?.Template.Speaker.Row;

    // ARC-SCRIPT-3530: a script's combat read of an NPC: a companion's by identity through the record resolver, any other NPC's as the shown map's.
    private SessionCritterCombatBuild ScriptNpcBuild(AreaCombatHost combat, GameSessionOwner session, string npc) =>
        WorldAssembly.ScriptNpcBuild(combat, session, CurrentAreaMap, npc, CompanionRow(npc) is not null);

    // ARC-SCRIPT-3717: the life target of an NPC of the shown map, whose effect list a script's add effect and remove effect change.
    private SessionLifeTarget? ScriptEffectTarget(string npc) => _areaSession is { } session ? (_combatHost is null ? null : ScriptNpcBuild(_combatHost, session, npc).Combat)?.Target : null;

    /// <summary>ARC-SCRIPT-1562 (WE2, CP7, CP8): the effective magick-tech aptitude (stat 16) of an NPC of the shown map for a combat-point script's magick-tech adjustments (91, 80): its combat values (a levelled follower's saved sheet, ARC-COMBAT-5590) under its effect list and its poison and crippled legs
    /// (<see cref="SessionCritterCombat.EffectiveStat"/>), the stat getter's range clamp left to the callers; null without combat values.</summary>
    private int? ScriptAptitude(string npc)
    {
        if (_areaSession is not { } session || (_combatHost is null ? null : ScriptNpcBuild(_combatHost, session, npc).Combat) is not { } combat) return null;
        return session.QueryLife(combat.Target).View is { } life ? session.Levelled(combat).EffectiveStat(Arcanum.Simulation.Character.CharacterStat.MagickTechAptitude, life.Record.State) : null;
    }

    /// <summary>ARC-SCRIPT-3894: what get stat reads of an NPC, by identity (a follower the party brought too): its life target and stored stats from the combat host; null without combat values.</summary>
    private AreaScriptNpcStats? ScriptNpcStats(string npc) =>
        _combatHost?.Critter(npc)?.Target is { } target && _combatHost.StoredStats(npc) is { } stats ? new(target, stats) : null;

    /// <summary>ARC-WORLD-3975 (AQ3, AQ5): the aptitude adjustment of the sector an NPC stands in now: where the AI host holds it, else where the party holds a carried companion; 0 for an NPC of no known place.</summary>
    private int NpcSectorAptitude(string npc)
    {
        var cell = _aiHost is { } ai && ReferenceEquals(ai.Session, _areaSession) ? ai.NpcCell(npc) : null;
        cell ??= ScriptCritterCell(new(CurrentAreaMap, npc));
        return cell is { } place ? ScriptSectorAptitude(place) : 0;
    }

    /// <summary>ARC-SCRIPT-3894 (AQ3): the aptitude adjustment of the sector of a world cell on the shown area (0 while no area of the session's map is shown, as for a sector the snapshot does not hold).</summary>
    private int ScriptSectorAptitude(CellCoord cell) =>
        _readyArea is { } area && _areaSession is { } session && area.Snapshot.RuntimeMap == session.QueryActor().Map.RuntimeMap ? AreaHeroGround.SectorAptitude(area.Snapshot, cell) : 0;

    private string HealLifeByScript(string victim, int fatigue, int poison) => ScriptWrites.HealLife(victim, fatigue, poison);

    // Another game took over: its first frame builds a new host. The old game is gone, so nothing of its host's runs is ended here.
    private void DropReplacedAiHost() { DialogFlow.ForgetAsked(); _aiSlot.Drop(); _aiHostStamp = null; _pcOverlay = null; }
    /// <summary>ARC-WORLD-102: drops the AI host; one of the current session first ends its runs (<see cref="AreaAiHost.Retire"/>), so a
    /// casting goal's magic run does not outlive it.</summary>
    private protected void RetireAiHost()
    {
        if (_aiHost is { } host && ReferenceEquals(host.Session, _areaSession)) { host.Retire(); _areaSession!.KillNotice = null; _areaSession.RaisedFollowers.Bind(null, null); }
        _aiSlot.Drop();
        // ARC-DEV-1426: the caches built over the retired map (its line of fire holds the map's rows and steps) go with the host.
        _aiLineOfFire.Clear(); _pcOverlay = null;
        DialogFlow.ForgetAsked();
        _npcTilePending.Clear();
    }

    // ARC-DEV-118 (MIG9 S5b, K1 §3.5): the chart over the loaded sectors the host of the main map's window reads; created with the map's sector cache and kept
    // across window moves, dropped with the cache. The window's own evidence is the free source of its sectors; any other sector is read on a task.
    private void StartSectorChart(GameSessionOwner session, int mapNumber, AreaLoadResult area, AreaGridSession grid)
    {
        if (session.QuerySectors(new SessionMapId(mapNumber)) is null) { DropSectorChart(); return; }
        if (_sectorChart is null || _sectorChartKey != (ObjectMark.Of(session), mapNumber))
        {
            DropSectorChart();
            var root = _arguments?.GameRoot; var name = _readyMapName; var data = session.Rules.Data;
            _sectorChart = new AreaSectorChart(() => root is null || name is null ? null : ContentSectorTerrain.Open(root, name, out _, data));
            _sectorChartKey = (ObjectMark.Of(session), mapNumber);
        }
        _sectorChart.UseWindow(area.Snapshot, grid.Snapshot);
        RequestSectorChart();
    }

    private protected void RequestSectorChart()
    {
        if (_sectorChart is { } chart && _sectorChartKey == (ObjectMark.Of(_areaSession)!, CurrentAreaMap) && _areaSession?.QuerySectors(new SessionMapId(CurrentAreaMap)) is { } state) chart.Request(state.Slots);
    }

    private void DropSectorChart() { _sectorChart?.Dispose(); _sectorChart = null; _sectorChartKey = null; }

    // ARC-DEV-104 (MIG9 S4, RL11): each frame the hero's view square touches its sectors in the session's cache (an age bump, or a load and a
    // fold); a map without a cache touches nothing. ARC-DEV-118: the main map has one since S5b, and its chart follows the cache.
    private void TouchAreaView()
    {
        if (_areaSession is not { } session || _worldActor.Session is not AreaGridSession hero) return;
        var map = new SessionMapId(CurrentAreaMap);
        if (session.QuerySectors(map) is null) { DropSectorChart(); return; }
        var cell = hero.Chart.ToWorld(hero.State.CommittedCell);
        var touch = AreaResidency.TouchView(session, map, new(checked((int)cell.X), checked((int)cell.Y)))!;
        foreach (var fold in touch.Folds)
            GD.Print($"ARC-DEV-104 fold map={CurrentAreaMap} sector={fold.Sector.X},{fold.Sector.Y} marked={fold.Marked} npcs={fold.Npcs.Count}"
                + $" refused={fold.Refused.Count} evicted={(fold.Evicted is { } e ? $"{e.X},{e.Y}" : "-")}");
        RequestSectorChart();
        if (_sectorChart is { } chart) while (chart.Log.TryDequeue(out var line)) GD.Print(line);
    }

    // The shown map's line of fire with the moved NPCs on their cells, rebuilt once per frame. ARC-DEV-319: and per session: a quick load inside one process frame (a smoke's) must not hand the loaded session's AI the
    // map whose open-door test reads the replaced (disposed) session.
    private AreaLineOfFire? AiLineOfFire()
    {
        var frame = Engine.GetProcessFrames();
        if (_aiLineOfFire.Of(_areaSession) is { } cached && cached.Item1 == frame) return cached.Item2;
        var map = AreaLineOfFireNow();
        if (_areaSession is { } session) _aiLineOfFire.Set(session, new(frame, map));
        return map;
    }

    // ARC-DEV-124 (MIG12 S5): the AI host steps its goal runs inside the frame step, as one of its participants (AreaAiFrameParticipant, registered with every
    // ambient driver, StartAreaAmbient): on the frame's world milliseconds, not while paused; the shown map's sectors are touched first.
    private AreaAiFrameParticipant? _aiFrame;

    // The host the ping (before the frame opens) built or kept; no pump while a transfer is in flight (its frames are the transfer's: ProcessAreaAi does not
    // run in them, so a notice a pump made would wait for the next one, which a retired host never gives).
    private AreaAiHost? AiFrameHost() =>
        AreaTransferPending || _aiHost is not { } host || !ReferenceEquals(host.Session, _areaSession) ? null : host;

    private AreaAiFrameParticipant AiFrameParticipant => _aiFrame ??= new(AiFrameHost);

    // ARC-DEV-134 (MIG13 S4): the frame step's goal-step host, over the same host as the participant.
    private AreaAiGoalSteps? _aiGoalSteps;
    private AreaAiGoalSteps AiGoalSteps => _aiGoalSteps ??= new(AiFrameHost);

    /// <summary>Per frame, after the hero's attack: what the goal runs did in this frame's step (the frame step pumped them, <see cref="AreaAiFrameParticipant"/>)
    /// reaches the status line, the bodies and the drawing.</summary>
    private protected void ProcessAreaAi()
    {
        if (AreaAiHostNow() is not { } host) return;
        // The view's sectors are touched in every frame the world runs, whether or not the frame step did (a smoke's frames call it only when they say so).
        TouchAreaView();
        SyncTimedFidget();
        // ARC-DEV-371: the critters a heartbeat or another run created since the last frame are notified (a run that went through Awarded was noted at once).
        if (_useScriptHost is { } scripted) NoteScriptCreations(scripted.Host.TakeCreations());
        // ARC-SCRIPT-2749, ARC-SCRIPT-4203: the destroy points a wear path or a body decay asked (an item worn out under an attack, the critical "destroy weapon") show their lines and awards from the frame, as no caller of those takes them.
        if (_useScriptHost is { } pointed) ShowDestroyPointRuns(pointed.Host, "wear");
        // ARC-DEV-371: the encounter creatures a tick destroyed are destroyed in the session here, from the frame, never from inside a tick.
        if (_areaSession is { } scriptedSession) { DrainEncounterDestroys(scriptedSession, host); TakeCreatedInventories(scriptedSession); }
        var steps = AiFrameParticipant.TakeSteps();
        _aiStepsSeen += steps;
        // ARC-WORLD-095: in a round the runs' charges and subturn ends reach the round log and the status line's action points.
        var roundEvents = host.DrainRoundEvents();
        LogRound(roundEvents);
        if (roundEvents.Count > 0 || (steps > 0 && InTurnBasedRound)) RefreshAreaStatus();
        var redraw = steps > 0;
        // ARC-DEV-328, ARC-DEV-351: the objects the open of this map notified (the followers that arrived with the actor and a former follower sent home while the map was closed) run the
        // script of the tile they were written on, in entity order; one that is gone or dead by the time it is read runs nothing (RunNpcTilePending).
        if (_arrivalTilePending.Count > 0 && _mapTransfers is not null)
        {
            foreach (var (entity, homeMap, cell) in _arrivalTilePending) _npcTilePending.Queue(entity, homeMap, cell);
            _arrivalTilePending.Clear();
        }
        // ARC-DEV-206: tile scripts that waited for an open conversation.
        if (_npcTilePending.Count > 0 && RunNpcTilePending()) redraw = true;
        if (NoteWalkerTraps(host)) redraw = true;
        foreach (var notice in host.DrainNotices())
        {
            switch (notice.Kind)
            {
                case AreaAiNoticeKind.Swing:
                    PlayNpcAttackStartSounds(notice.Npc, notice.AttackBark);
                    GD.Print($"ARC-WORLD-092 ai-swing npc={notice.Npc} target={notice.Target} action={notice.Swing.ActionFrameMs} rest={notice.Swing.RestMs}"
                        + $" animation={notice.Play?.Wanted.Animation} weapon={notice.Play?.Wanted.Weapon} shield={notice.Play?.Wanted.Shield}"
                        + $" art={(notice.Play?.Art is { } art ? $"{art.Animation}/{art.Weapon}/{art.Shield} frames={art.Frames} actionFrame={art.ActionFrame}" : "fixed")}");
                    break;
                case AreaAiNoticeKind.AmmunitionRefused:
                    // ARC-COMBAT-2710: an ordinary attack (critter, object or wall) the ammunition check refused.
                    _sound.PlayNpcAmmunitionRefusalSound(notice.Npc, AttackRefusal.OutOfAmmunition);
                    break;
                case AreaAiNoticeKind.Hit:
                    AiHit(notice, notice.StrikeWeapon, notice.Result!.Shots.Count > 0);
                    redraw = true;
                    break;
                case AreaAiNoticeKind.HeroAttacksBack:
                    HeroAttacksBack(notice.Npc);
                    redraw = true;
                    break;
                case AreaAiNoticeKind.Cast:
                    // ARC-MAGIC-5457: the cast eye candy's sound on the NPC.
                    if (notice.CastSounds) EyeCandyHostNow()?.CastSound(notice.Npc, notice.Spell);
                    _aiNotice = $"{AiName(notice.Npc)} casts spell {notice.Spell}";
                    GD.Print($"ARC-WORLD-102 ai-cast npc={notice.Npc} spell={notice.Spell} run={notice.Run} target={notice.Target} plays={notice.CastSwing.Plays}"
                        + $" action={notice.CastSwing.ActionFrameMs} rest={notice.CastSwing.RestMs}");
                    break;
                case AreaAiNoticeKind.CastOverlay:
                    // The run sounds at its begin.
                    EyeCandyHostNow()?.Play(notice.Npc, SpellEyeCandyRules.EntryIndex(notice.Spell, SpellEyeCandyRules.Cast), 0, -1);
                    break;
                case AreaAiNoticeKind.Release:
                    AiCastReleased(notice);
                    redraw = true;
                    break;
                case AreaAiNoticeKind.Missile:
                    // ARC-WORLD-105: the NPC's launched missile flies as the hero's (TerrainViewerSpellMissiles.cs).
                    _aiNotice = $"{AiName(notice.Npc)} casts spell {notice.Spell}: a missile";
                    LaunchNpcSpellMissile(notice, WorldMilliseconds()); // the missile and its eye candy run on the world clock (ARC-DEV-125), not the AI host's
                    break;
                case AreaAiNoticeKind.CastEnd:
                    GD.Print($"ARC-WORLD-102 ai-cast-end npc={notice.Npc} run={notice.Run} freed={notice.SpellRun?.Disposition.ToString() ?? "nothing"}");
                    break;
                case AreaAiNoticeKind.ItemUse:
                    // ARC-WORLD-108: an NPC used an item (goal 39 or the chooser's use at once): its spells ran through the cast host.
                    _aiNotice = $"{AiName(notice.Npc)} uses an item";
                    GD.Print($"ARC-WORLD-108 ai-item-use npc={notice.Npc} item={notice.Item} target={notice.Target} outcome={notice.ItemUse?.Outcome}"
                        + $" cast={notice.ItemUse?.Cast} fired={notice.ItemUse?.ItemUsed?.Spells.Count ?? 0} spent={notice.ItemUse?.Spent}");
                    SyncAreaInventory();
                    redraw = true;
                    break;
                case AreaAiNoticeKind.PickUp:
                    // ARC-AI-1309: an NPC picked up an item (goal 16's end): the ground and the pile lose it, so the objects are drawn again.
                    _aiNotice = $"{AiName(notice.Npc)} picks up an item";
                    GD.Print($"ARC-AI-1309 ai-pickup npc={notice.Npc} item={notice.Item} lines={notice.Messages.Count}");
                    // ARC-AI-1655 (0x466640 end): a line the item's insert-item script printed goes to the message window whoever picked the item up.
                    PostNpcPickupLines(notice);
                    SyncAreaInventory();
                    redraw = true;
                    break;
                case AreaAiNoticeKind.PickUpDeclined:
                    // ARC-AI-1655 (0x461810): the item's get script answered skip default; the item stays, the run's lines and flag writes still happened.
                    GD.Print($"ARC-AI-1655 ai-pickup-declined npc={notice.Npc} item={notice.Item} lines={notice.Messages.Count}");
                    PostNpcPickupLines(notice);
                    SyncAreaInventory();
                    break;
                case AreaAiNoticeKind.Rewield:
                    // ARC-RENDER-1485: the gate's re-wield (or a pickup's CHECK_WIELD) changed what the NPC wears: its body shows the new weapon and shield (0x465020), so it is drawn again.
                    GD.Print($"ARC-RENDER-1485 ai-rewield npc={notice.Npc} shown={host.ShownWeapon(notice.Npc)}");
                    NoteRewielded(host, notice.Npc);
                    // ARC-MAGIC-1684: a line a moved item's wield or insert script printed goes to the message window.
                    PostNpcPickupLines(notice);
                    // ARC-MAGIC-1830: and the eye candy they made.
                    QueueScriptEyeCandies(notice.EyeCandies);
                    redraw = true;
                    break;
                case AreaAiNoticeKind.Skill:
                    // ARC-WORLD-109: a skill attempt at its action frame; a heal changes a body's life and the healer's item.
                    _aiNotice = $"{AiName(notice.Npc)} uses skill {notice.Skill}" + (notice.Heal is { } heal
                        ? $": {(heal.Check?.Success == true ? $"heals {heal.Heal?.HitPoints}" : heal.Disposition == GameSessionDisposition.Changed ? "fails" : $"refused ({heal.Failure})")}" : "");
                    GD.Print($"ARC-WORLD-109 ai-skill npc={notice.Npc} skill={notice.Skill} target={notice.Target} disposition={notice.Heal?.Disposition.ToString() ?? "none"}"
                        + $" failure={notice.Heal?.Failure} success={notice.Heal?.Check?.Success} hp={notice.Heal?.Heal?.HitPoints} uses={notice.Heal?.UsesLeft}");
                    if (notice.Heal is { Disposition: GameSessionDisposition.Changed }) AiSpellTook();
                    // ARC-COMBAT-1776: an NPC's pick of a lock (the session's answer); the hand-over line is not built (the witnesses are ARC-AI-2084).
                    if (notice.PickLock is { } pick)
                    {
                        _aiNotice = $"{AiName(notice.Npc)} picks a lock: {(pick.Disposition == GameSessionDisposition.Rejected ? $"refused ({pick.Failure})" : pick.Outcome!.Value.Result.ToString())}";
                        GD.Print($"ARC-COMBAT-1776 ai-pick-lock npc={notice.Npc} target={notice.Target} disposition={pick.Disposition} failure={pick.Failure} success={pick.Check?.Success} result={pick.Outcome?.Result} locked={pick.State?.Locked}");
                        // ARC-AI-2084 (PL6, 0x4C7160): the guards near the lock see or hear a follower's pick; silent, mode 0 for the opened lock, mode 1 for a failed attempt.
                        if (notice.Target is { } pickTarget) WitnessesOfNpcLockPick(notice.Npc, pickTarget, pick);
                        if (_areaSession?.QueryCompanion(notice.Npc).LedByPc == true) TellSkill(AreaSkillLines.PickLock(pick, hero: false), notice.Npc);
                    }
                    break;
                case AreaAiNoticeKind.Throw:
                    AiThrow(notice);
                    redraw = true;
                    break;
                case AreaAiNoticeKind.Entered:
                    redraw |= AiEntered(notice);
                    break;
                case AreaAiNoticeKind.Fidget:
                    // ARC-COMBAT-4061: a fidget run started (0x435BD0); its frames and its sound come from the run's own steps.
                    // ARC-DEV-272: the hero's fidget (after every done run of its in combat mode) is counted apart and not logged, a held stick ends a walk about four times a second.
                    if (notice.Npc == Arcanum.Simulation.Ai.AiSchedulerRules.Pc) { _heroFidgets++; break; }
                    GD.Print($"ARC-WORLD-099 ai-fidget npc={notice.Npc}");
                    break;
                case AreaAiNoticeKind.FidgetSound:
                    // ARC-COMBAT-3979 (0x42CF40): the fidget's frame step leaving frame 1, of the hero (ARC-COMBAT-4060) as of an NPC.
                    if (notice.Npc == Arcanum.Simulation.Ai.AiSchedulerRules.Pc) { _sound.PlayHeroFidgetSound(); break; }
                    PlayNpcFidgetBark(notice.Npc);
                    break;
                case AreaAiNoticeKind.Sound:
                    // ARC-RENDER-1126: the combat approach goal's alerted bark (0x4296D0), the id the setter stored (AreaAiScene.AlertedSound).
                    PlayNpcSoundId(notice.Npc, notice.Sound, "alerted bark");
                    break;
            }
        }
        // ARC-WORLD-111: a stepping NPC's cycle advances every frame, and its stand pose is drawn once its step ends.
        if (AiMoversAnimating(host, host.NowMs) | redraw) _canvas?.SetAreaMovingBodies(AreaMovingCommands());
    }

    // ARC-DEV-206 (B25, GR12): the shown map's tile script of the cell an AI-host mover was placed on runs with the NPC as the triggerer (the original runs a tile's scripts for every PC or NPC
    // that moved, ledger TR3, RL5, RL6), as a following companion's does (RunCompanionTileScripts). Only for an NPC of the shown window's rows (a refused run, as for a row the window no longer holds,
    // is not logged). A run that asked for a conversation opens it with the dialog's NPC; while one is open the notices wait (in order) and run when it closes. An NPC gone or dead by the time its
    // notice is read runs nothing. True when a run changed the world (a line printed, a dialog, an outcome other than "no teleport" that was not refused), so the bodies are drawn again.
    // The notices wait in the shared queue (ARC-SCRIPT-4322: NpcTileScripts); the oldest is dropped past 256. Held (ARC-SCRIPT-3613): the notice of a creation or a save's placement, which a save waits for.
    private protected readonly NpcTileScripts _npcTilePending = new();

    private void QueueNpcTileNotice(string npc, int? homeMap, Arcanum.Data.Traversal.AreaStepCell cell, bool held = false, bool body = false) => _npcTilePending.Queue(npc, homeMap, cell, held, body);

    // The tile scripts AI-host movers ran, for the npc-tile smoke (npc, cell, outcome, detail).
    private protected readonly List<(string Npc, Arcanum.Data.Traversal.AreaStepCell Cell, AreaScriptedUseOutcome Outcome, string? Detail)> _npcTileRuns = [];
    private static readonly bool NpcTileLogAll = System.Environment.GetEnvironmentVariable("ARC_DEV_206_LOG_ALL") == "1";

    /// <summary>ARC-DEV-328: the home map of a companion carried here (null for an NPC of the shown map, or one the group does not hold).</summary>
    private int? CompanionHomeMap(string entity) =>
        _areaCompanions?.Companions.FirstOrDefault(c => c.Entity == entity) is { } companion && companion.Template.Home.RuntimeMap != CurrentAreaMap ? companion.Template.Home.RuntimeMap : null;

    private bool AiEntered(AreaAiNotice notice)
    {
        if (notice.Cell is { } cell && _mapTransfers is not null)
        {
            QueueNpcTileNotice(notice.Npc, CompanionHomeMap(notice.Npc), new(cell.X, cell.Y), body: notice.Body);
        }
        return RunNpcTilePending();
    }

    private bool RunNpcTilePending() => _npcTilePending.Run(_mapTransfers, TileScripts);

    // An NPC's hit: the status line, a stun's end, a killed NPC's fall, the bodies and the inventory.
    private void AiHit(AreaAiNotice notice, AreaStrikeWeapon? weapon, bool flies)
    {
        var owner = _areaSession!;
        var result = notice.Result!;
        var hero = notice.Target == AiSchedulerRules.Pc;
        var life = hero ? owner.QueryHeroLife() : _combatHost?.Build(owner, notice.Target!).Combat is { } combat ? owner.QueryLife(combat.Target).View : null;
        _aiNotice = $"{AiName(notice.Npc)} attacks {(hero ? "the hero" : AiName(notice.Target!))}: "
            + AreaCombatHost.Describe(result, life?.Status.HitPoints, life?.Status.MaxHitPoints);
        // ARC-COMBAT-1738 (0x4B4390 → 0x4B83E0): a hero whose weapon the strike took (dropped, destroyed or broken by a critical) wields the best weapon it still holds, before anything reads its equipment.
        if (hero) HeroWeaponLostToStrike(result, EntityRow(notice.Npc), false);
        PlayStrikeSounds(notice.Npc, weapon, hero ? null : EntityRow(notice.Target!), notice.Target!, result.Resolution, flies);
        FloatCritterAttack(result, notice.Npc, hero ? HeroFloater : notice.Target!);
        // ARC-AI-1527 (0x4AEAB0): a follower of the PC an NPC's hit brought below a fifth of its hit points says its near-death line.
        FollowerAttackComments(result, notice.Npc, hero ? HeroFloater : notice.Target!);
        GD.Print($"ARC-WORLD-092 ai-hit npc={notice.Npc} target={notice.Target} disposition={result.Disposition} failure={result.Failure}"
            + $" outcome={result.Resolution?.Outcome} recipient={result.Recipient} damage={result.Life?.HitPointDamage} events={result.Life?.Events}"
            + $" hp={life?.Status.HitPoints}/{life?.Status.MaxHitPoints} step={result.StepFailure}");
        // ARC-DEV-137: a stunned NPC's stun is its goal 57, which the AI host steps; only the hero's stun still ends at once (S13).
        if (result.Life is { } took && took.Events.HasFlag(LifeEvents.Stunned)
            && (result.Recipient == DamageRecipient.Target ? notice.Target! : notice.Npc) == AiSchedulerRules.Pc)
            HeroStunned(owner);
        // A hero knocked down or out stops its walk and attack (its fall is not drawn yet).
        if (hero && owner.QueryHeroLife() is { Status.IsActive: false }) { if (!HeroOnlyHeld(owner)) StopWorldRoute("HERO_DOWN"); CancelAreaAttack("the hero is down"); }
        if (!hero && result.Recipient == DamageRecipient.Target && result.Life is { } dealt && dealt.Events.HasFlag(LifeEvents.Died))
            NoteDeath(notice.Target!, dealt.Death);
        SyncAreaCombatBodies();
        SyncAreaInventory();
        RefreshAreaStatus();
    }

    // ARC-WORLD-113: an NPC's throw at its action frame: a struck critter's attack reaches the status line and the bodies as a hit's;
    // the item lies where it landed (the inventory and the ground).
    private void AiThrow(AreaAiNotice notice)
    {
        var thrown = notice.Throw!;
        GD.Print($"ARC-WORLD-113 ai-throw npc={notice.Npc} item={notice.Item} struck={notice.Target ?? "none"} disposition={thrown.Disposition}"
            + $" failure={thrown.Failure} outcome={thrown.Attack?.Resolution?.Outcome} landed={(thrown.Landed is { } at ? $"{at.X},{at.Y}" : "none")}"
            + (thrown.Shots.Count > 0 ? $" flies-to={(thrown.Destination is { } to ? $"{to.X},{to.Y}" : "none")}" : "") + (thrown.ScriptDeclined ? " script-declined" : "") + (thrown.AmmunitionShort ? " out-of-ammunition" : "") + (thrown.Messages.Count > 0 ? $" lines={thrown.Messages.Count}" : ""));
        // ARC-COMBAT-1761: a line the item's removal or throw script printed goes to the message window, and the eye candy they made plays.
        PostNpcPickupLines(notice);
        QueueScriptEyeCandies(notice.EyeCandies);
        // ARC-COMBAT-2415 (TW8, 0x4B65D0): the ammunition check refused the thrown weapon: it lies on the thrower's tile switched off, nothing was struck.
        if (thrown.AmmunitionShort)
        {
            _aiNotice = $"{AiName(notice.Npc)} cannot throw: no ammunition for the weapon (it lies switched off on its tile)";
            // ARC-COMBAT-2698 (0x4B3170): the refusal's out-of-ammunition sound on the thrower (the thrown weapon's sound base + 7); an NPC gets no auto switch (0x4ADFF0 marks it, ARC-COMBAT-2415).
            if (KnownObjects()?.Critter(notice.Npc) is { WorldX: not null } thrower && notice.Item is { } refusedItem)
            {
                var (sx, sy) = LiveWorldCell(thrower);
                // ARC-COMBAT-5012: a session-made item (no row) left the NPC's list with the refusal, so its sound fields come from the prototype the host read before the throw.
                PlayAmmunitionRefusalSound(EntitySounds(refusedItem, notice.Npc) ?? (notice.ThrownPrototype is { } prototype ? _sound.PrototypeSounds(prototype) : null), sx, sy);
            }
            SyncAreaCombatBodies();
            SyncAreaInventory();
            RefreshAreaStatus();
            return;
        }
        if (notice.Target is not null && notice.Result is not null)
        {
            // ARC-UI-5858 (SN41): the thrown item is the strike's weapon; one that flies sounds when it strikes.
            AiHit(notice, notice.Item is { } item ? new(item, notice.ThrownPrototype) : null, thrown.Shots.Count > 0);
            return;
        }
        _aiNotice = $"{AiName(notice.Npc)} throws: {(thrown.ScriptDeclined ? "the item's throw script refuses" : thrown.Shots.Count > 0 ? "it flies" : thrown.Landed is null ? $"refused ({thrown.Failure})" : "it lands")}";
        SyncAreaCombatBodies();
        SyncAreaInventory();
        RefreshAreaStatus();
    }

    // ARC-WORLD-102: an NPC's cast released (its BEGIN ran, or the re-check refused it): the cast host's log reaches the status line and
    // the message window (its eye-candy components play on their targets), and its damage the bodies, the inventory and the status line.
    private void AiCastReleased(AreaAiNotice notice)
    {
        GD.Print($"ARC-WORLD-102 ai-cast-release npc={notice.Npc} spell={notice.Spell} run={notice.Run} released={notice.Released}"
            + $" disposition={notice.SpellRun?.Disposition} failure={notice.SpellRun?.Failure} hero-hp={_areaSession?.QueryHeroLife()?.Status.HitPoints}");
        FlushSpellLog(notice.Released ? null : $"{AiName(notice.Npc)}'s spell found no target");
        AiSpellTook();
    }

    // An NPC's spell began (at its release, ARC-WORLD-105 also at its missile's arrival): a downed hero stops, and the damage reaches
    // the bodies, the inventory and the status line.
    private void AiSpellTook()
    {
        // ARC-DEV-302: a hero only held (paralysed, stoned) keeps its walk run (it waits at the step start and goes on when the hold ends, GT148); its attack ends.
        if (_areaSession?.QueryHeroLife() is { Status.IsActive: false }) { if (!HeroOnlyHeld(_areaSession)) StopWorldRoute("HERO_DOWN"); CancelAreaAttack("the hero is down"); }
        SyncAreaCombatBodies();
        SyncAreaInventory();
        RefreshAreaStatus();
    }

    private string AiName(string entity) =>
        KnownObjects()?.Critter(entity) is { } row ? $"NPC {row.PrototypeNumber}" : entity;

    /// <summary>ARC-WORLD-5877: the lookup of a critter or an item by identity for the shown map; null without a session or its inventory.</summary>
    private protected IAreaKnownObjects? KnownObjects() => _areaSession is { } session ? _inventoryHost?.Known(session, CurrentAreaMap) : null;

    /// <summary>The moved NPCs' bodies: a fallen body where it stands, else its T0 body with the frame of its step and facing
    /// (ARC-WORLD-111).</summary>
    private protected IReadOnlyList<AreaDrawCommand> AiMoverCommands()
    {
        if (_aiHost is not { } host || _areaOverlay is null) return [];
        // The movers' steps and attack plays run on the host's clock (the frame step's world milliseconds).
        var now = host.NowMs;
        var walked = host.Movers.All.Count == 0 ? [] : AnimateAiMovers(host, host.Movers.Commands(key => _fallenBodies.TryGetValue(key, out var fallen) ? fallen : NpcT0Body(key), now), now);
        // ARC-RENDER-1544: the re-wielded NPCs the AI never moved stand with the weapon they show.
        return UnmovedArmedBodies(host, now) is { Count: > 0 } standing ? [.. walked, .. standing] : walked;
    }

    /// <summary>The overlay of the AI: each NPC with a run or a danger state, its target and the run's last reason.</summary>
    private string AiStatus()
    {
        if (_aiHost is not { } host || _areaSession is not { } session) return "";
        var shown = new List<string>();
        foreach (var npc in host.Scene.Npcs)
        {
            var danger = session.QueryDanger(npc.Entity);
            var run = host.RunOf(npc.Entity);
            if (danger.State == DangerState.None && run is null) continue;
            var target = danger.Source is { } source ? source.IsHero ? "hero" : AiName(source.Entity!) : "-";
            shown.Add($"{AiName(npc.Entity)} {danger.State}→{target} {run?.Top.Goal.ToString() ?? "idle"} {host.TraceOf(npc.Entity)?.Reason}");
            if (shown.Count == 3) break;
        }
        return shown.Count == 0 && _aiNotice is null ? "" : $" | AI: {(shown.Count == 0 ? "calm" : string.Join("; ", shown))}{(_aiNotice is null ? "" : $" ({_aiNotice})")}";
    }
}
