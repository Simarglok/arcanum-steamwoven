using System.Collections.Immutable;
using Arcanum.Scripting.Dialog;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Scripting.Scr;
using Arcanum.Simulation;
using Arcanum.Simulation.Character;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Travel;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Randomness;
using Arcanum.Simulation.Reputation;

namespace Arcanum.Session;

/// <summary>
/// Single owner of one game session: the clock, global flags, actor placement, map-local changes and the
/// story domain (PC quests, shared quest states, known rumors), the PC's party (followers, waiting NPCs), the player
/// character (stats, level, alignment) with its gold and starting kit, and the items the PC took from the world (pickup,
/// loot, negative dialog IN) over host-attached T0 map inventories, the hero's worn items (ARC-WORLD-028), the seeded gameplay randomness (labelled rolls) and the
/// life of the hero and the NPCs (hit points, fatigue, poison, injuries, knockout, death) with the game event queue of
/// their timers (ARC-WORLD-024), the NPCs' reaction memory toward the PC (ARC-WORLD-026), the hero's experience and the NPCs'
/// experience worth and pool (ARC-WORLD-030), and the active rule mode (Steamwoven or Original, ARC-WORLD-023) and game
/// difficulty, which are settings and not saved.
/// Caller-serialized like its components; no locks, events, files or Godot. Every call after
/// <see cref="Dispose"/> throws <see cref="ObjectDisposedException"/>.
/// </summary>
public sealed partial class GameSessionOwner : IDisposable
{
    private readonly GameClockOwner _clock;
    private readonly GlobalFlagOwner _flags;
    private readonly SessionFlags _flagView;
    private readonly GameSessionLimits _limits;
    private readonly SessionMapChanges _maps;
    private readonly Story _story;
    private readonly PartyDomain _party;
    private readonly InventoryDomain _inventory;
    private readonly EquipmentDomain _equipment;
    private readonly EffectDomain _effects;
    private readonly ExperienceDomain _experience;
    private readonly AdvancementDomain _advancement;
    private readonly HeroDomain? _hero;
    private readonly LifeDomain _life;
    private readonly ReactionDomain _reactions;
    private readonly CombatDomain _combat;
    private DangerDomain _danger = new();
    private readonly GameEventQueue _events;
    // Set only while a pass runs: the host's answers for the timers it fires and the life steps they made.
    private ISessionEventWorld? _passWorld;
    // ARC-WORLD-096: the pass world as T, or the host world a spell host's pass world wraps as T.
    private T? PassWorldAs<T>() where T : class => _passWorld as T ?? (_passWorld as ISessionWrappingEventWorld)?.Wrapped as T;
    private List<SessionLifeFiring>? _passFirings;
    private List<SessionScriptCallFiring>? _passCalls;
    private List<SessionLockFiring>? _passLocks;
    private List<SessionWaitFiring>? _passWaits;
    private List<SessionRespawnFiring>? _passRespawns;
    private List<SessionDecayFiring>? _passDecays;
    private List<SessionNpcEncumbranceEnd>? _passNpcEncumbranceEnds;
    private List<SessionBodyDecayFiring>? _passBodyDecays;
    private List<SessionAiTickFiring>? _passAiTicks;
    private List<SessionRestockFiring>? _passRestocks;
    private List<SessionTrapDeviceFiring>? _passTrapDevices;
    // Replaced, not mutated, when a life step that drew on a trial copy commits.
    private SeededRandom _random;
    private readonly SessionCombatRolls _combatRolls;
    private readonly GameSessionOwnerIdentity _identity = new();
    private ActorPlacement _actor;
    private SessionLightingState? _lighting;
    private GameRules _rules = GameRules.Steamwoven;
    private GameDifficulty _difficulty = GameDifficulty.Normal;
    private long _revision;
    private bool _disposed;

    private GameSessionOwner(GameClockOwner clock, GlobalFlagOwner flags, GameSessionLimits limits,
        ActorPlacement actor, long revision, SessionMapChanges maps, Story story,
        PartyDomain party, HeroDomain? hero, InventoryDomain inventory, EquipmentDomain equipment, EffectDomain effects,
        ExperienceDomain experience, AdvancementDomain advancement, SeededRandom random, LifeDomain life,
        ReactionDomain reactions, CombatDomain combat, SessionLightingState? lighting, SessionEventSink sink, GameEventQueue events,
        FrameClockKeeper frame)
    {
        _frame = frame;
        _clock = clock; _flags = flags; _flagView = new(flags); _limits = limits; _actor = actor; _revision = revision; _maps = maps;
        _story = story; _party = party; _hero = hero; _inventory = inventory; _equipment = equipment; _effects = effects;
        _experience = experience; _advancement = advancement; _random = random; _life = life; _reactions = reactions;
        _combat = combat;
        _lighting = lighting;
        _events = events;
        sink.Owner = this;
        _combatRolls = new(this);
        _danger.Here = () => _actor.Map;
        WatchNpcLists();
    }

    /// <summary>
    /// Starts a new session from explicit inputs. Rejection leaves no component alive. A hero (ARC-WORLD-015) is checked
    /// before any component is built (<see cref="GameSessionFailure.InvalidHero"/>); its gold and kit items enter the PC's
    /// inventory at revision 0, the kit as <c>kit:1</c>, <c>kit:2</c>, … in order, and it starts unharmed (ARC-COMBAT-002).
    /// The generator starts at draw 0 of the descriptor's seed (ARC-WORLD-019).
    /// </summary>
    public static GameSessionCreationResult Create(GameSessionDescriptor? descriptor)
    {
        if (descriptor?.Flags is null || !Enum.IsDefined(descriptor.Rules) || !Enum.IsDefined(descriptor.Difficulty))
            return Rejected(GameSessionFailure.InvalidDescriptor);
        if (!SessionValidation.Actor(descriptor.Actor)) return Rejected(GameSessionFailure.InvalidActor);
        var limits = descriptor.Limits ?? new GameSessionLimits();
        HeroDomain? hero = null;
        var inventory = new InventoryDomain();
        if (descriptor.Hero is { } definition)
        {
            hero = HeroDomain.Build(definition.Prototype, definition.Race, definition.Gender, definition.Stats, definition.Level,
                definition.UnspentPoints, definition.Alignment, definition.RaceEffect, definition.GenderEffect, definition.Experience,
                definition.Advancement, definition.InnateSkills, background: definition.Background,
                backgroundDescription: definition.BackgroundDescription, playerName: definition.PlayerName, portrait: definition.Portrait, age: definition.Age);
            var kit = definition.Kit?.ToArray();
            if (hero is null || definition.Gold < 0 || kit is null || kit.Length > limits.MaxPcItems)
                return Rejected(GameSessionFailure.InvalidHero);
            // A new PC's level set runs its scheme over the starting points (ARC-WORLD-036).
            if (CreationScheme(hero, descriptor.AutoLevel) is { } outcome)
                hero.Apply(AdvancementDomain.WithSheet(hero.State, outcome.Sheet, hero.State.Experience));
            for (var index = 0; index < kit.Length; index++)
            {
                if (kit[index] is not { } item || !Enum.IsDefined(item.Kind.Type) || !InventoryDomain.KitAdmitted(item.Kind.Type))
                    return Rejected(GameSessionFailure.InvalidHero);
                if (!item.Weight.IsValid) return Rejected(GameSessionFailure.InvalidHero);
                inventory.Add(new SessionKitItem(HeroDomain.KitEntity(index), item.Kind));
                inventory.SetWeight(HeroDomain.KitEntity(index), item.Weight);
            }
            inventory.Gold = definition.Gold;
        }
        var clock = GameClockOwner.Bootstrap(descriptor.Clock);
        if (clock.Owner is null) return Rejected(GameSessionFailure.ClockRejected, clock.Failure);
        // MIG12 S3 (TL15): real starts at 1 ms, animation at the game clock's start time.
        var frame = FrameClockKeeper.Start(clock.Snapshot!.Value.GameTimestampMs).Keeper!;
        var flags = GlobalFlagOwner.Create(descriptor.Flags);
        if (flags.Owner is null)
        {
            clock.Owner.Dispose();
            return Rejected(GameSessionFailure.FlagsRejected, flagReason: flags.Reason);
        }
        var life = new LifeDomain { Hero = hero is null ? null : new SessionLifeRecord(LifeState.Unharmed, null) };
        var sink = new SessionEventSink();
        var owner = new GameSessionOwner(clock.Owner, flags.Owner, limits, descriptor.Actor, 0, new(), new(), new(), hero, inventory,
            new(), new(), new(descriptor.Experience), new(descriptor.AutoLevel), new(descriptor.RandomSeed), life, new(), new(), null, sink,
            new GameEventQueue(SessionEventKinds.Build(sink), SessionEventKinds.Limits), frame)
        { _rules = GameRules.For(descriptor.Rules), _difficulty = descriptor.Difficulty, _reputationCatalog = descriptor.Reputations ?? ReputationCatalog.Empty };
        // ARC-UI-019: the kit takes its grid slots in kit order.
        owner.SettleHeroGrid();
        owner.MarkEncumbranceOfNewHero();
        GameSessionTrace.Recorder?.Opened(owner, restored: false);
        return new(owner, GameSessionFailure.None, ClockFailure.None, GlobalFlagReason.None);
    }

    /// <summary>
    /// Builds a new owner from a snapshot after checking world, module, clock profile and budgets.
    /// Never touches an existing owner, so a refused restore keeps the previous session usable.
    /// The new owner has a fresh identity: versions and clock tokens of any earlier owner are stale.
    /// </summary>
    public static GameSessionCreationResult Restore(GameSessionSnapshot? snapshot, GameSessionRestoreOptions? options)
    {
        if (options is null || !Enum.IsDefined(options.Rules) || !Enum.IsDefined(options.Difficulty) || options.LoadRandom is { Draws: < 0 })
            return Rejected(GameSessionFailure.InvalidDescriptor);
        if (snapshot is null) return Rejected(GameSessionFailure.InvalidSnapshot);
        if (snapshot.SchemaVersion != GameSessionSnapshot.CurrentSchemaVersion) return Rejected(GameSessionFailure.UnsupportedSchema);
        if (snapshot.Identity.World != options.ExpectedIdentity.World) return Rejected(GameSessionFailure.WrongWorld);
        if (snapshot.Identity.Module != options.ExpectedIdentity.Module) return Rejected(GameSessionFailure.WrongModule);
        if (snapshot.Clock.Profile != options.ExpectedClockProfile) return Rejected(GameSessionFailure.IncompatibleClockProfile);
        if (snapshot.Revision < 0 || snapshot.Random.Draws < 0) return Rejected(GameSessionFailure.InvalidSnapshot);
        if (!SessionValidation.Actor(snapshot.Actor)) return Rejected(GameSessionFailure.InvalidActor);
        if (snapshot.Lighting is { } lighting && !SessionValidation.Lighting(lighting)) return Rejected(GameSessionFailure.InvalidLighting);
        if (snapshot.BarLights is { } barLights && !SessionValidation.BarLights(barLights)) return Rejected(GameSessionFailure.InvalidBarLights);
        if (snapshot.GamblingRoll is { } gamblingRoll && !SessionValidation.GamblingRoll(gamblingRoll)) return Rejected(GameSessionFailure.InvalidGamblingRoll);
        if (snapshot.SpellCollege is { } spellCollege && !SessionValidation.SpellCollege(spellCollege)) return Rejected(GameSessionFailure.InvalidSpellCollege);
        if (snapshot.HeroOffset is { } heroOffset && !SessionHeroOffset.Valid(heroOffset)) return Rejected(GameSessionFailure.InvalidHeroOffset);
        var limits = options.Limits ?? new GameSessionLimits();
        var failure = ImportMaps(snapshot.Maps, snapshot.Objects.State, limits, out var maps);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportStory(snapshot.Story, snapshot.Clock.GameTimestampMs, out var story);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportParty(snapshot.Party, limits, out var party);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportHero(snapshot.Hero, out var hero);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // ARC-UI-081: the PC's key numbers need a PC (a session without a hero has no key ring).
        if (hero is null && snapshot.Story.HeroKeys.Count > 0) return Rejected(GameSessionFailure.InvalidSnapshot);
        // ARC-UI-082: the PC's kill log needs a PC too.
        if (hero is null && !snapshot.Story.KillLog.IsEmpty) return Rejected(GameSessionFailure.InvalidSnapshot);
        failure = ImportScripts(snapshot.Scripts, hero, out var scripts);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportGoals(snapshot.Goals, snapshot.Clock.AnimationMs, hero is not null, out var goalTable);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // ARC-DEV-288: the projectiles in flight and their shots, each projectile with its one flight run.
        failure = ImportFlights(snapshot.Flights, snapshot.Actor.Map, hero is not null);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = CheckFlightRuns(snapshot.Flights, goalTable);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // ARC-DEV-289: the spell missiles in flight, each with its one flight run.
        failure = ImportMissiles(snapshot.Flights, snapshot.Actor.Map, hero is not null);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = CheckMissileRuns(snapshot.Flights, goalTable);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportSpells(snapshot.Spells, out var spellTable, out var maintainBar);
        var objectFlags = ImmutableSortedDictionary.Create<string, SessionObjectFlags>(StringComparer.Ordinal);
        if (failure == GameSessionFailure.None) failure = ImportObjectFlags(snapshot.Spells.ObjectFlags, out objectFlags);
        var traitArt = ImmutableSortedDictionary.Create<string, SessionTraitArt>(StringComparer.Ordinal);
        if (failure == GameSessionFailure.None) failure = ImportTraitArt(snapshot.Spells.TraitArt, out traitArt);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportNewspaper(snapshot.Newspaper);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportGenerators(snapshot.Generators, snapshot.Objects, out var generators);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportEncounters(snapshot.Encounters, out var encounterUses);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportResidency(snapshot.Residency, snapshot.Actor.Map, snapshot.Clock.GameTimestampMs, out var pendingHistory);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportDurability(snapshot.Durability, limits, out var durability);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportInventory(snapshot.Inventory, hero is not null, limits, durability.Destroyed, out var inventory);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = RestoreJunkPiles(inventory, snapshot.Objects.JunkPiles, durability.Destroyed);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportEquipment(snapshot.Equipment, inventory, hero is not null, out var equipment);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportWornConditions(equipment, durability);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportHotkeys(snapshot.Hotkeys, hero is not null, inventory, equipment, out var hotkeys, out var recentActions);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportHeroGrid(snapshot.Inventory.Grid, inventory, equipment, hotkeys);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportSchematics(snapshot.Schematics, hero is not null, limits, out var found);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportLife(snapshot.Life, hero is not null, snapshot.Clock.GameTimestampMs, limits, out var life,
            HoldsHeroStun(goalTable));
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportBloodPools(snapshot.Objects.BloodPools, hero is not null, snapshot.Clock.GameTimestampMs, inventory);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportObjectMarks(snapshot.Objects, inventory);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportCreatedObjects(snapshot.Objects, snapshot.Clock.GameTimestampMs, inventory);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // ARC-DEV-352 (SUM7): a created object whose run the save did not keep is on no run's list (a later run in that slot must not find it).
        foreach (var run in inventory.Objects.Created.Select(made => made.Run).OfType<int>().Distinct().ToArray())
            if (spellTable[run] is null) inventory.Objects.ReleaseRun(run);
        failure = ImportEffects(snapshot.Effects, hero, life, snapshot.Clock.GameTimestampMs, out var effects);
        if (failure == GameSessionFailure.None) failure = ImportCritterEffects(snapshot.Effects.Critters, effects);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportExperience(snapshot.Experience, options.Experience, limits, out var experience);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportAdvancement(snapshot.Advancement, options.AutoLevel, limits, out var advancement);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportReactions(snapshot.Reactions, limits, out var reactions);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportCombat(snapshot.Combat, hero is not null, out var combat);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportCombatMode(snapshot.CombatMode, hero is not null, combat);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportConcealment(snapshot.Concealment, hero is not null, combat);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportDanger(snapshot.Danger, snapshot.Objects.Links, limits, out var danger);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportSound(snapshot.Sound, GameRules.For(options.Rules).Sound, options.SoundMapDefault, out var sound);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // MIG12 S3 (schema 70): the saved real and animation stamps; the world milliseconds and the admission reference start fresh.
        if (FrameClockKeeper.Restore(snapshot.Clock.RealMs, snapshot.Clock.AnimationMs).Keeper is not { } frame)
            return Rejected(GameSessionFailure.ClockRejected, ClockFailure.InvalidState);
        var sink = new SessionEventSink();
        failure = ImportEvents(snapshot.Events, hero?.State, life, party, maps, snapshot.Clock, snapshot.Actor.Map.RuntimeMap, sink,
            GameRules.For(options.Rules).Events, spellTable.Runs.Select(run => run.Id).ToHashSet(), out var events);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // ARC-DEV-289: a spell run before its BEGIN comes with what waits to begin it (a casting goal, a missile, its BEGIN event).
        failure = CheckCastRuns(spellTable, goalTable, snapshot.Flights, snapshot.Events);
        if (failure != GameSessionFailure.None) return Rejected(failure);

        var savedClock = snapshot.Clock;
        var clock = GameClockOwner.FromDescriptor(new(savedClock.Profile, savedClock.GameTimestampMs,
            savedClock.Pause, 1, savedClock.Revision));
        if (clock.Owner is null) return Rejected(GameSessionFailure.ClockRejected, clock.Failure);
        // Applied lighting belongs to the saved hour; a mismatch would first show a stale scheme (FR-LIGHT-012).
        if (snapshot.Lighting is { } applied && applied.Hour != clock.Snapshot!.Value.Hour)
        {
            clock.Owner.Dispose();
            return Rejected(GameSessionFailure.InvalidLighting);
        }
        var entries = snapshot.Flags.Entries;
        var flags = GlobalFlagOwner.Create(new(snapshot.Identity, options.FlagEpoch, snapshot.Flags.Revision,
            entries.Select(entry => entry.Flag).ToArray(),
            entries.Where(entry => entry.Value.HasValue).Select(entry => new GlobalFlagBootstrapValue(entry.Flag, entry.Value!.Value)).ToArray()));
        if (flags.Owner is null)
        {
            clock.Owner.Dispose();
            return Rejected(GameSessionFailure.FlagsRejected, flagReason: flags.Reason);
        }
        // GI6 (ARC-DEV-077): the Original setting goes on with the host's running generator, Steamwoven with the saved one.
        var random = GameRules.For(options.Rules).Lifecycle.LoadKeepsRunningRandom ? options.LoadRandom ?? new(0, 0) : snapshot.Random;
        var owner = new GameSessionOwner(clock.Owner, flags.Owner, limits, snapshot.Actor, snapshot.Revision, maps, story, party,
            hero, inventory, equipment, effects, experience, advancement, new(random.Seed, random.Draws), life, reactions, combat,
            snapshot.Lighting, sink, events!, frame)
        { _rules = GameRules.For(options.Rules), _difficulty = options.Difficulty, _sound = sound, _danger = danger, _durability = durability, _foundSchematics = found,
          _reputationCatalog = options.Reputations ?? ReputationCatalog.Empty, _hotkeys = hotkeys, _recentActions = recentActions, _scripts = scripts, _pendingHistory = pendingHistory,
          _spellRuns = spellTable, _maintainBar = maintainBar, _spellLastCost = snapshot.Spells.LastCost, _objectFlags = objectFlags, _traitArt = traitArt, _newspaper = snapshot.Newspaper, _generators = generators, _barLights = snapshot.BarLights, _gamblingRoll = snapshot.GamblingRoll, _spellCollege = snapshot.SpellCollege, _heroOffset = snapshot.HeroOffset };
        foreach (var use in encounterUses) owner._encounterUses[use.Key] = use.Value;
        owner._danger.Here = () => owner._actor.Map;
        // ARC-DEV-208 (MIG14 S2): the saved runs and their steps (a run's step is re-created at its due time).
        owner.RestoreFlights(snapshot.Flights);
        owner.RestoreGoalSteps(goalTable);
        owner.MarkEncumbranceOfRestore();
        // GQ7 B (GR36): the saved map opens; the Original setting forgets the links to objects that are not there (ARC-DEV-095).
        owner.ApplyOpenMapLinkRule(snapshot.Actor.Map, owner._party.Order);
        owner.MarkHotkeyPlaces();
        GameSessionTrace.Recorder?.Opened(owner, restored: true);
        return new(owner, GameSessionFailure.None, ClockFailure.None, GlobalFlagReason.None);
    }

    public GameSessionOwnerIdentity Identity { get { ThrowIfDisposed(); return _identity; } }
    public GameSessionVersion Version { get { ThrowIfDisposed(); return new(_identity, _revision); } }
    public GameSessionLimits Limits { get { ThrowIfDisposed(); return _limits; } }

    /// <summary>The session's flag owner for reads, writes and adapters. Its lifetime belongs to the session.</summary>
    public IVersionedGlobalFlagOwner Flags { get { ThrowIfDisposed(); return _flagView; } }

    /// <summary>Current GF version, the expected value for the next flag read or write.</summary>
    public GlobalFlagVersion FlagVersion { get { ThrowIfDisposed(); return _flags.Version; } }

    public ClockSnapshot QueryClockSnapshot() { ThrowIfDisposed(); return _clock.QueryClockSnapshot(); }

    /// <summary>Forwarded to the clock; internal since MIG12 S4 (ARC-DEV-123): ordinary game time moves only inside a frame
    /// (<see cref="BeginFrame"/>) and a jump has its own call (<see cref="JumpClocks"/>), so no caller outside the session can move
    /// the game stamp by itself. An advance that leaves the hour of the recorded lighting clears it, so a capture never pairs a time
    /// with another hour's scheme; the host records the new hour's lighting. While a turn-based round is active (ARC-COMBAT-003)
    /// an ordinary advance is NoChange after the clock's own checks: game time then moves only by the round's one second, as in
    /// the source; an explicit wait still advances (and, as a time jump, moves the animation clock by the same amount, MIG12 S3).
    /// The frame's own steps (<see cref="SessionFrame.Step"/>) go through <see cref="AdvanceClock"/> after reading the same flags.
    /// The tests of the session use this call as the shorthand of a step of game time.</summary>
    internal ClockMutationResult AdvanceGameTime(ClockToken token, long durationGameMs, ClockAdvanceReason reason)
    {
        ThrowIfDisposed();
        if (_combat.Round is not null && reason == ClockAdvanceReason.OrdinaryAdvance && durationGameMs > 0)
            return _clock.AdvanceGameTime(token, 0, reason);
        return AdvanceClock(token, durationGameMs, reason);
    }

    private ClockMutationResult AdvanceClock(ClockToken token, long durationGameMs, ClockAdvanceReason reason)
    {
        // MIG12 S3 (TL26): a jump checks the animation half first, so a refusal leaves both clocks as they were (the token and the
        // other refusals of the game clock still come first).
        var jump = reason == ClockAdvanceReason.ExplicitWait && durationGameMs > 0;
        if (jump && !CanJumpAnimation(durationGameMs))
        {
            var probe = _clock.AdvanceGameTime(token, 0, reason);
            return probe.Disposition == ClockMutationDisposition.Rejected ? probe
                : new(ClockMutationDisposition.Rejected, ClockFailure.TimeOverflow, probe.Snapshot);
        }
        var result = _clock.AdvanceGameTime(token, durationGameMs, reason);
        if (jump && result.Disposition == ClockMutationDisposition.Changed) _frame.Jump(durationGameMs);
        if (result.Disposition == ClockMutationDisposition.Changed && _lighting is { } lighting && lighting.Hour != result.Snapshot.Hour)
            _lighting = null;
        // ARC-DEV-106 (RL19): the hourly ambient lighting update reaches the loaded sectors only.
        if (result.Disposition == ClockMutationDisposition.Changed) RefreshSectorLights(result.Snapshot.Hour);
        return result;
    }

    public ClockMutationResult SetPaused(ClockToken token, PauseDisposition disposition)
    {
        ThrowIfDisposed();
        return _clock.SetPaused(token, disposition);
    }

    public ActorPlacement QueryActor() { ThrowIfDisposed(); return _actor; }

    /// <summary>The last recorded applied lighting, or null when none was recorded.</summary>
    public SessionLightingState? QueryLighting() { ThrowIfDisposed(); return _lighting; }

    /// <summary>
    /// Records the lighting the host has just applied. The hour must be the clock's current hour; an advance
    /// out of that hour clears the record until the host records again. Like clock and flag changes, this does
    /// not move the session revision.
    /// </summary>
    public GameSessionMutationResult RecordLighting(SessionLightingState lighting)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Lighting(lighting) || lighting.Hour != _clock.QueryClockSnapshot().Hour)
            return Reject(GameSessionFailure.InvalidLighting);
        if (_lighting == lighting) return NoChange();
        _lighting = lighting;
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, new(_identity, _revision));
    }

    /// <summary>
    /// Places the actor, on the same map or across a transition. Map changes stay with their map; the pending timers of the
    /// PC's followers move with the PC to the new map (ARC-WORLD-024), and a timer that would collide with one already
    /// pending there refuses the whole step (<see cref="GameSessionFailure.EventConflict"/>).
    /// </summary>
    public GameSessionMutationResult PlaceActor(GameSessionVersion expected, ActorPlacement placement)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Actor(placement)) return Reject(GameSessionFailure.InvalidActor);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (placement == _actor) return NoChange();
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        if (MoveFollowerEvents(placement.Map) is var moved && moved != GameSessionFailure.None) return Reject(moved);
        var mapOpens = placement.Map != _actor.Map;
        _actor = placement;
        // ARC-DEV-103 (K1 §3.1): the map the hero left closes, and its residency with it.
        if (mapOpens) { _residency = null; _sectors = null; _pendingHistory = null; CloseGoalMap(_party.Order); }
        // GQ7 B (GR36): a placement on another map opens it too (ARC-DEV-095); the party arrives with the hero.
        if (mapOpens) ApplyOpenMapLinkRule(placement.Map, _party.Order.ToArray());
        return Changed();
    }

    /// <summary>Current value of one map-local change, or null when the map is at its loaded baseline.</summary>
    public long? QueryMapChange(SessionMapId map, MapChangeKey key)
    {
        ThrowIfDisposed();
        return _maps.Get(map, key);
    }

    /// <summary>
    /// ARC-DEV-096 (MIG8, TM9, GR7): the recorded value of one field of the object an entity names, found by the object's identity: a mobile object
    /// (<c>oid:</c>) has one record whatever map it names, so this answers it from wherever the record sits (the script attachment of a companion
    /// carried to another map is found without knowing its home map); a static object's field (<c>sector:S:I</c>) and every key that is not an object
    /// field are those of the map named, as <see cref="QueryMapChange"/> answers them. Null while the field is at its loaded baseline.
    /// </summary>
    public long? QueryObjectChange(SessionMapId map, MapChangeKey key)
    {
        ThrowIfDisposed();
        return ObjectStateVocabulary.Mobile(key) && _maps.RecordMap(key) is { } held ? _maps.Get(held, key) : _maps.Get(map, key);
    }

    /// <summary>ARC-DEV-096 (MIG8): the map the record of a mobile object's field names (where <see cref="ClearMapChange"/> finds it), or null when the key is
    /// not a mobile object field or has no record.</summary>
    public SessionMapId? QueryObjectRecordMap(MapChangeKey key)
    {
        ThrowIfDisposed();
        return _maps.RecordMap(key);
    }

    /// <summary>Detached copy of one map's changes in canonical key order; empty for an untouched map.</summary>
    public IReadOnlyList<MapChange> QueryMapChanges(SessionMapId map)
    {
        ThrowIfDisposed();
        return Array.AsReadOnly(_maps.ForMap(map));
    }

    /// <summary>
    /// ARC-DEV-072 (MIG1): every map that holds a change of the entity's property (the entity-scoped key), with its value, in map
    /// order; empty when no map does. A read only: it answers "on which map was this entity's record changed" by identity, for
    /// example the home map that names where a travelling NPC stands now.
    /// </summary>
    public IReadOnlyList<(SessionMapId Map, long Value)> QueryEntityChanges(string entity, string property)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(property);
        var key = MapChangeKey.ForEntity(entity, property);
        if (ObjectStateVocabulary.Mobile(key)) return _maps.RecordsOf(entity, property);
        return Array.AsReadOnly(_maps.Maps().Select(map => (Map: map, Value: _maps.Get(map, key))).Where(pair => pair.Value is not null)
            .Select(pair => (pair.Map, pair.Value!.Value)).ToArray());
    }

    /// <summary>
    /// ARC-DEV-092 (MIG7a, TM2, GR5): the recorded fields of one mobile map-data object, by property, wherever the object stands: the state of
    /// its directory entry (the property names of <see cref="ObjectStateVocabulary"/>; the map of a field is the map its record names). A read only;
    /// empty for an object with no recorded change and for an entity that is neither a mobile nor a static map object. A static entity
    /// (<c>sector:S:I</c>) is not one object across maps: this answers the records of every map that holds one, each naming its map; the object
    /// of one map is <see cref="QueryObjectState(SessionMapId, string)"/>.
    /// </summary>
    internal IReadOnlyList<SessionObjectField> QueryObjectState(string entity)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        return Array.AsReadOnly(_maps.FieldsOf(entity));
    }

    /// <summary>
    /// ARC-DEV-093 (MIG7b, TM2, GR5): the recorded fields of the object an entity names on a map, by property: the map-qualified identity. A static
    /// object (<c>sector:S:I</c>, whose sector and ordinal exist on other maps too) answers the fields recorded on this map only; a mobile object
    /// has one identity on every map, so it answers as <see cref="QueryObjectState(string)"/> does. A read only; empty for an object with no
    /// recorded change.
    /// </summary>
    internal IReadOnlyList<SessionObjectField> QueryObjectState(SessionMapId map, string entity)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        return Array.AsReadOnly(_maps.FieldsOf(map, entity));
    }

    public GameSessionMutationResult SetMapChange(GameSessionVersion expected, SessionMapId map, MapChangeKey key, long value)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Map(map)) return Reject(GameSessionFailure.InvalidMap);
        if (!SessionValidation.Key(key)) return Reject(GameSessionFailure.InvalidChangeKey);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        map = CreatedCritterEditMap(map, key, removal: false); // ARC-SCRIPT-4634: the one placed batch (PlaceCreatedCritterEdits) of one edit
        var current = _maps.Get(map, key);
        if (current == value) return NoChange();
        if (current is null)
        {
            // A new key needs room in the map and in the session; a routed record that moves here from another map needs room in this map only.
            // (A record that is the only change of the map it leaves frees that map, so it does not take a new map's place.)
            var freesItsMap = _maps.RecordMap(key) is { } from && _maps.CountOf(from) == 1;
            if ((_maps.CountOf(map) == 0 && _maps.MapCount >= _limits.MaxMaps && !freesItsMap) || _maps.CountOf(map) >= _limits.MaxChangesPerMap ||
                (_maps.RecordMap(key) is null && _maps.Total >= _limits.MaxTotalChanges))
                return Reject(GameSessionFailure.BudgetExceeded);
        }
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);

        // All refusals precede the commit; only the stores update.
        _maps.Set(map, key, value);
        return Changed();
    }

    /// <summary>Returns one key to its loaded baseline. A map left without changes is dropped.</summary>
    public GameSessionMutationResult ClearMapChange(GameSessionVersion expected, SessionMapId map, MapChangeKey key)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Map(map)) return Reject(GameSessionFailure.InvalidMap);
        if (!SessionValidation.Key(key)) return Reject(GameSessionFailure.InvalidChangeKey);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        map = CreatedCritterEditMap(map, key, removal: true); // ARC-SCRIPT-4634: the one placed batch (PlaceCreatedCritterEdits) of one edit
        if (_maps.Get(map, key) is null) return NoChange();
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        _maps.Remove(map, key);
        return Changed();
    }

    // The changes that differ from the recorded values. A mobile object's field (MIG7a) has one record, so its edits are judged in order against the record
    // the earlier edits of the step leave (a write to another map moves it, a removal on a map it is not on is nothing), the way the apply loop and
    // ChangesFit walk them; any other key is judged against the state before the step (each is listed once).
    // Writes planned map changes, without a revision.
    private void SetChanges(IReadOnlyList<MapChangeEdit> changes)
    {
        foreach (var change in changes)
        {
            if (change.Value is { } value) _maps.Set(change.Map, change.Key, value);
            else _maps.Remove(change.Map, change.Key);
        }
    }

    // ARC-SCRIPT-4634: every budget check and commit reads one placed batch (PlaceCreatedCritterEdits: a created critter's keys where it stands, the last edit of each).
    private MapChangeEdit[] EffectiveChanges(IReadOnlyList<MapChangeEdit> changes) => EffectiveChangesAsPlaced(PlaceCreatedCritterEdits(changes));

    // The edits that change a record, of edits already placed (the change of place's carry names the destination before the critter stands there).
    private MapChangeEdit[] EffectiveChangesAsPlaced(IReadOnlyList<MapChangeEdit> changes)
    {
        var records = new Dictionary<MapChangeKey, (SessionMapId? Map, long? Value)>();
        var effective = new List<MapChangeEdit>();
        foreach (var change in changes)
        {
            if (!ObjectStateVocabulary.Mobile(change.Key))
            {
                if (_maps.Get(change.Map, change.Key) != change.Value) effective.Add(change);
                continue;
            }
            if (!records.TryGetValue(change.Key, out var record))
            {
                var held = _maps.RecordMap(change.Key);
                record = (held, held is { } map ? _maps.Get(map, change.Key) : null);
            }
            if (change.Value is null)
            {
                if (record.Map != change.Map) continue;
                record = (null, null);
            }
            else
            {
                if (record.Map == change.Map && record.Value == change.Value) continue;
                record = (change.Map, change.Value);
            }
            records[change.Key] = record;
            effective.Add(change);
        }
        return effective.ToArray();
    }

    // Whether the map-change budgets hold on the state after the whole step.
    private bool ChangesFit(IReadOnlyList<MapChangeEdit> effective)
    {
        var counts = _maps.Counts();
        var total = _maps.Total;
        // A mobile object's field has one record on one map (MIG7a): a write to another map moves it, a removal on a map it is not on is nothing. The
        // edits are walked in order against that record.
        var records = new Dictionary<MapChangeKey, SessionMapId?>();
        foreach (var change in effective)
        {
            var routed = ObjectStateVocabulary.Mobile(change.Key);
            SessionMapId? held = routed ? (records.TryGetValue(change.Key, out var seen) ? seen : _maps.RecordMap(change.Key)) : _maps.Get(change.Map, change.Key) is null ? null : change.Map;
            if (change.Value is null)
            {
                if (held != change.Map) continue;
                counts[change.Map] = counts.GetValueOrDefault(change.Map) - 1; total--;
                if (routed) records[change.Key] = null;
            }
            else
            {
                if (held is null) { counts[change.Map] = counts.GetValueOrDefault(change.Map) + 1; total++; }
                else if (held != change.Map)
                {
                    counts[held.Value] = counts.GetValueOrDefault(held.Value) - 1;
                    counts[change.Map] = counts.GetValueOrDefault(change.Map) + 1;
                }
                if (routed) records[change.Key] = change.Map;
            }
        }
        return counts.Count(pair => pair.Value > 0) <= _limits.MaxMaps && counts.Values.All(count => count <= _limits.MaxChangesPerMap) && total <= _limits.MaxTotalChanges;
    }

    /// <summary>
    /// ARC-WORLD-017: one guarded atomic step over the actor and several map changes, such as a map transfer that
    /// carries the PC's followers. Every input is validated (the actor when given, each map and key, no key listed
    /// twice), then the version, then the whole result: NoChange when nothing would differ, the budget against the state
    /// after every edit (an update of an existing key never needs room), revision capacity. A refusal applies nothing;
    /// otherwise every edit applies and the revision moves by exactly one.
    /// <para>
    /// ARC-DEV-073 (MIG10): with <paramref name="moveList"/> (from <see cref="QueryTransferMoveList"/>) the step is the party side of
    /// the PC's change of place, in the same revision: the followers it lists to wait are ordered to wait on the map they leave
    /// (their wait timers park there), FM6's transient links (focus, who hit me last, enemy list, fleeing-from) are cleared for every
    /// follower that travels, and on another map the travellers' pending events, AI ticks included, move with the PC instead of
    /// the ticks being dropped (research FM1, FM2, FM6, RL22, RL23, RL28). A list that does not match the party is
    /// <see cref="GameSessionFailure.InvalidCompanion"/>, a wait timer that does not fit
    /// <see cref="GameSessionFailure.EventBudgetExceeded"/>; either applies nothing.
    /// </para>
    /// </summary>
    public GameSessionMutationResult ApplyChanges(GameSessionVersion expected, ActorPlacement? actor, IReadOnlyList<MapChangeEdit> changes,
        SessionMoveList? moveList = null) => ApplyChangesCore(expected, actor, changes, moveList, null);

    // ApplyChanges, and with a departure (ARC-DEV-114) the same one step for a non-player mover's change of place: the mover's danger links are
    // cleared (FM6, both cases) and, on another map, it leaves combat mode, loses its AI tick and its own timers follow it or die (NpcDeparture).
    private GameSessionMutationResult ApplyChangesCore(GameSessionVersion expected, ActorPlacement? actor, IReadOnlyList<MapChangeEdit> changes,
        SessionMoveList? moveList, IReadOnlyList<NpcDeparture>? departures)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(changes);
        if (actor is { } placement && !SessionValidation.Actor(placement)) return Reject(GameSessionFailure.InvalidActor);
        var seen = new HashSet<(SessionMapId, MapChangeKey)>();
        foreach (var change in changes)
        {
            if (!SessionValidation.Map(change.Map)) return Reject(GameSessionFailure.InvalidMap);
            if (!SessionValidation.Key(change.Key) || !seen.Add((change.Map, change.Key))) return Reject(GameSessionFailure.InvalidChangeKey);
        }
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        var actorChanged = actor is { } next && next != _actor;
        TransferPlan? transfer = null;
        if (moveList is not null && PlanTransfer(moveList, out transfer) is var planned && planned != GameSessionFailure.None) return Reject(planned);
        // ARC-DEV-116 (FM6, FM10): the NPCs the step moves get their teleport map, in the same revision.
        // ARC-SCRIPT-4634: a created critter's writes land where it stands, and one the step carries to another map takes its records along (whole objects, FM1);
        // both read the step's edits as given, before the ones that repeat a stored value are dropped.
        var placed = PlaceCreatedCritterEdits(WithTeleportMaps(changes, transfer?.Travelling, departures?.Select(d => d.Entity)));
        if (actorChanged && actor!.Value.Map != _actor.Map && transfer is not null) placed = CarryCreatedCritterRecords(placed, transfer.Travelling, actor.Value.Map);
        var effective = EffectiveChangesAsPlaced(placed);
        var departing = departures is null ? null : departures.Select(PlanDeparture).ToArray();
        if (!actorChanged && effective.Length == 0 && transfer?.Changes != true && departing?.Any(d => d.Changes) != true) return NoChange();
        if (!ChangesFit(effective)) return Reject(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        // The last refusal: an atomic move that changes nothing when it fails.
        if (actorChanged && MoveFollowerEvents(actor!.Value.Map, transfer?.Travelling) is var moved && moved != GameSessionFailure.None) return Reject(moved);
        // ARC-SCRIPT-4281: one plan per traveller, their events moved together (atomic: a conflict of any leaves all as they were).
        if (departing is not null && DepartEvents(departing) is var departed && departed != GameSessionFailure.None) return Reject(departed);

        // All refusals precede the commit.
        if (departing is not null) foreach (var plan in departing) CommitDeparture(plan);
        if (transfer is not null)
        {
            CommitTransfer(transfer);
            // FM6 may leave a traveller's record holding only check bits: the map change's reset covers it too.
            if (actorChanged && actor!.Value.Map != _actor.Map) DropCheckOnlyDanger();
        }
        var mapOpens = actorChanged && actor!.Value.Map != _actor.Map;
        if (actorChanged) _actor = actor!.Value;
        // ARC-MAGIC-050 (FM1, FM3): the followers that travel are whole objects of the destination now, a created critter among them.
        if (mapOpens && transfer is not null) RehomeCreatedCritters(transfer.Travelling, _actor.Map, _actor.Cell);
        if (mapOpens) { _residency = null; _sectors = null; _pendingHistory = null; CloseGoalMap(transfer?.Travelling ?? _party.Order); }
        foreach (var change in effective)
        {
            if (change.Value is { } value) _maps.Set(change.Map, change.Key, value);
            else _maps.Remove(change.Map, change.Key);
        }
        // GQ7 B (GR36): the map the hero arrives on opens; the Original setting forgets the links to objects that are not there, the group that
        // travels with the hero (it arrives together) excepted. After the edits, which may record who stands away now (ARC-DEV-095).
        if (actorChanged && mapOpens) ApplyOpenMapLinkRule(_actor.Map, transfer?.Travelling ?? _party.Order.ToArray());
        return Changed();
    }

    /// <summary>The PC's record of a quest, or null while it was never changed (state Unknown).</summary>
    public SessionQuest? QueryQuest(int quest)
    {
        ThrowIfDisposed();
        if (!SessionStoryLimits.IsQuest(quest)) throw new ArgumentOutOfRangeException(nameof(quest));
        return _story.Quests.TryGetValue(quest, out var value) ? value : null;
    }

    /// <summary>A quest's shared state: Accepted (the source default) until a PC completes or botches it.</summary>
    public SessionQuestState QueryGlobalQuest(int quest)
    {
        ThrowIfDisposed();
        if (!SessionStoryLimits.IsQuest(quest)) throw new ArgumentOutOfRangeException(nameof(quest));
        return _story.GlobalQuests.GetValueOrDefault(quest, SessionQuestState.Accepted);
    }

    /// <summary>The game time a rumor was learned, or null while the PC does not know it.</summary>
    public long? QueryRumor(int rumor)
    {
        ThrowIfDisposed();
        if (!SessionStoryLimits.IsRumor(rumor)) throw new ArgumentOutOfRangeException(nameof(rumor));
        return _story.Rumors.TryGetValue(rumor, out var value) ? value : null;
    }

    /// <summary>Whether a rumor is quelled (proven false; ARC-UI-008). The set is game-wide, not the PC's.</summary>
    public bool QueryRumorQuelled(int rumor)
    {
        ThrowIfDisposed();
        if (!SessionStoryLimits.IsRumor(rumor)) throw new ArgumentOutOfRangeException(nameof(rumor));
        return _story.QuelledRumors.Contains(rumor);
    }

    /// <summary>Detached copy of the story domain in ascending order.</summary>
    public SessionStoryState QueryStory() { ThrowIfDisposed(); return _story.Capture(); }

    /// <summary>
    /// ARC-UI-008: the quests of the PC's logbook, as the original lists them (checked in the executable, ledger LB6): every
    /// record whose stored state is not Unknown (a quest botched while still Unknown is left out), reported Botched when its
    /// botched mark is set and with its stored state otherwise, ordered by the game time of its last change. Records with
    /// the same time are ordered by quest number; the original sorts with its run-time library's unstable sort, whose order
    /// for equal times is not modelled.
    /// </summary>
    [OriginalFunction(0x4C52E0, OriginalFunctionScope.Partial)]
    public IReadOnlyList<SessionQuestLogEntry> QueryQuestLog()
    {
        ThrowIfDisposed();
        return Array.AsReadOnly(_story.Quests.Values.Where(quest => quest.State != SessionQuestState.Unknown)
            .OrderBy(quest => quest.TimestampMs).ThenBy(quest => quest.Quest)
            .Select(quest => new SessionQuestLogEntry(quest.Quest, quest.Effective, quest.TimestampMs)).ToArray());
    }

    /// <summary>
    /// ARC-UI-008: the rumors of the PC's logbook, as the original lists them (ledger LB9): every rumor the PC knows, with the
    /// game time it was learned and whether it is quelled, ordered by that time. Rumors with the same time are ordered by
    /// number; the original's order for equal times is its run-time library sort's and is not modelled.
    /// </summary>
    [OriginalFunction(0x4C5A40, OriginalFunctionScope.Partial)]
    public IReadOnlyList<SessionRumorLogEntry> QueryRumorLog()
    {
        ThrowIfDisposed();
        return Array.AsReadOnly(_story.Rumors.OrderBy(pair => pair.Value).ThenBy(pair => pair.Key)
            .Select(pair => new SessionRumorLogEntry(pair.Key, pair.Value, _story.QuelledRumors.Contains(pair.Key))).ToArray());
    }

    /// <summary>
    /// Requests a PC quest state with the source rules: a Completed, OtherCompleted or Botched quest and a request
    /// not above the current state change nothing. Otherwise a quest whose shared state is still Accepted takes
    /// the request (Completed/OtherCompleted complete it for everyone, Botched botches it); once the shared state
    /// left Accepted, the request becomes OtherCompleted (shared Completed) or Botched. Botched keeps the stored
    /// state and marks it. The change is stamped with the current session game time. A Completed request that passes these
    /// checks first gives the hero the quest's experience (ARC-WORLD-030, as 0x4C4D20 does; see
    /// <see cref="AwardQuestExperience"/>) when the session has experience data and a hero, in the same revision. ARC-SCRIPT-2956 (the internal setter): a
    /// request that completes the quest for the PC (not OtherCompleted, not Botched) also adds the quest's alignment change
    /// (<see cref="SessionExperienceRules.QuestAlignment"/>) to the hero's alignment, clamped and arming the followers as every alignment change does, in the
    /// same revision. The giver's reaction change belongs to the host that knows the giver.
    /// </summary>
    public GameSessionMutationResult SetQuestState(GameSessionVersion expected, int quest, SessionQuestState requested) =>
        SetQuestState(expected, quest, requested, out _);

    /// <summary><see cref="SetQuestState(GameSessionVersion, int, SessionQuestState)"/>, also returning the experience the
    /// completion gave (null when it gave none or the request changed nothing).</summary>
    [OriginalFunction(0x4C4D20, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x4C4E60, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult SetQuestState(GameSessionVersion expected, int quest, SessionQuestState requested,
        out SessionExperienceAward? experience)
    {
        ThrowIfDisposed();
        experience = null;
        if (!SessionStoryLimits.IsQuest(quest)) return Reject(GameSessionFailure.InvalidQuest);
        if (!Enum.IsDefined(requested)) return Reject(GameSessionFailure.InvalidQuestState);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        var current = _story.Quests.TryGetValue(quest, out var record) ? record : new SessionQuest(quest, SessionQuestState.Unknown, false, 0);
        var timestamp = _clock.QueryClockSnapshot().GameTimestampMs;
        if (QuestStep(current, _story.GlobalQuests.GetValueOrDefault(quest, SessionQuestState.Accepted), requested, timestamp) is not { } step) return NoChange();
        var (next, shared) = step;
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        // The source gives the experience for the request, before the shared state can turn it into OtherCompleted.
        var award = requested == SessionQuestState.Completed && _hero is not null && _experience.Rules is { } rules
            ? Give(rules.QuestExperience(rules.QuestLevel(quest))) : null;

        // All refusals precede the commit.
        _story.Quests[quest] = next;
        if (shared != SessionQuestState.Accepted) _story.GlobalQuests[quest] = shared;
        if (award is not null)
        {
            _hero!.Apply(award.Hero);
            experience = award.Award;
            RewieldHeroPointWrites(award.PointWrites);
        }
        // 0x4C4E60: the alignment change of a completion the PC itself made (the stored state Completed, not the shared OtherCompleted), the stat setter's clamp.
        if (next.State == SessionQuestState.Completed && !next.Botched && _hero is not null && _experience.Rules is { } alignmentRules
            && alignmentRules.QuestAlignment(quest) is var change and not 0)
            SetHeroAlignment((int)Math.Clamp((long)_hero.State.Alignment + change, SessionHeroLimits.MinAlignment, SessionHeroLimits.MaxAlignment));
        return Changed();
    }

    /// <summary>
    /// The state step of <see cref="SetQuestState(GameSessionVersion, int, SessionQuestState, out SessionExperienceAward?)"/> over one PC record and the quest's shared state, without a write: null when the request changes
    /// nothing (an ended quest, a request not above the current state), else the PC's next record and the quest's shared state after it. ARC-SCRIPT-2374: the item set's runs plan their quest writes with it (the move commits them).
    /// </summary>
    internal static (SessionQuest Next, SessionQuestState Shared)? QuestStep(SessionQuest current, SessionQuestState shared, SessionQuestState requested, long timestamp)
    {
        if (current.Effective is SessionQuestState.Completed or SessionQuestState.OtherCompleted or SessionQuestState.Botched || current.Effective >= requested) return null;
        var state = requested;
        if (shared == SessionQuestState.Accepted)
        {
            if (state is SessionQuestState.Completed or SessionQuestState.OtherCompleted) shared = SessionQuestState.Completed;
            else if (state == SessionQuestState.Botched) shared = SessionQuestState.Botched;
        }
        else state = shared == SessionQuestState.Completed ? SessionQuestState.OtherCompleted : SessionQuestState.Botched;
        var next = state == SessionQuestState.Botched
            ? current with { Botched = true, TimestampMs = timestamp }
            : new SessionQuest(current.Quest, state, false, timestamp);
        return (next, shared);
    }

    /// <summary>
    /// ARC-SCRIPT-1165 (E5-c, ledger SQ7): the script action set quest global state (17, 0x4C51C0): the quest's game-wide state is final once Completed or Botched, and otherwise only those two values are stored (any other
    /// request changes nothing, as the original returns Accepted). A quest number outside the quest range is refused (the original writes it unchecked). The PC's own record is not touched; a later
    /// <see cref="SetQuestState(GameSessionVersion, int, SessionQuestState)"/> reads the new shared state (a PC then completes it as OtherCompleted, or botches it).
    /// </summary>
    [OriginalFunction(0x4C51C0, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult SetGlobalQuestState(GameSessionVersion expected, int quest, SessionQuestState state)
    {
        ThrowIfDisposed();
        if (!SessionStoryLimits.IsQuest(quest)) return Reject(GameSessionFailure.InvalidQuest);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        var current = _story.GlobalQuests.GetValueOrDefault(quest, SessionQuestState.Accepted);
        if (current is SessionQuestState.Completed or SessionQuestState.Botched || state is not (SessionQuestState.Completed or SessionQuestState.Botched)) return NoChange();
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        _story.GlobalQuests[quest] = state;
        return Changed();
    }

    /// <summary>
    /// ARC-SCRIPT-1165 (E5-c, ledger SQ12): the script action set PC quest unbotched (119, 0x4C5070) for the PC: only a quest whose game-wide state is Botched changes (NoChange otherwise): the shared state goes back to
    /// Accepted, and the PC's record loses its botched mark and is stamped with the current game time (a record that held nothing but the mark, state Unknown, is dropped, as an untouched quest is not listed). The
    /// original also plays a sound and marks the logbook for the local PC; the host does that. A quest number outside the quest range is refused.
    /// </summary>
    [OriginalFunction(0x4C5070, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult UnbotchQuest(GameSessionVersion expected, int quest)
    {
        ThrowIfDisposed();
        if (!SessionStoryLimits.IsQuest(quest)) return Reject(GameSessionFailure.InvalidQuest);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (_story.GlobalQuests.GetValueOrDefault(quest, SessionQuestState.Accepted) != SessionQuestState.Botched) return NoChange();
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        _story.GlobalQuests.Remove(quest);
        if (_story.Quests.TryGetValue(quest, out var record))
        {
            if (record.State == SessionQuestState.Unknown) _story.Quests.Remove(quest);
            else _story.Quests[quest] = record with { Botched = false, TimestampMs = _clock.QueryClockSnapshot().GameTimestampMs };
        }
        return Changed();
    }

    /// <summary>ARC-SCRIPT-019: the game's story-state number (get story state, 0x445090; ledger SS1), 0 at a new game.</summary>
    [OriginalFunction(0x445090, OriginalFunctionScope.Full)]
    public int QueryStoryState() { ThrowIfDisposed(); return _story.StoryState; }

    /// <summary>
    /// ARC-SCRIPT-019: set story state (0x4450A0; ledger SS1): the number only ever rises, so a value at or below the current one
    /// is NoChange; single player (the network message is not sent).
    /// </summary>
    [OriginalFunction(0x4450A0, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult RaiseStoryState(GameSessionVersion expected, int value)
    {
        ThrowIfDisposed();
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (value <= _story.StoryState) return NoChange();
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        _story.StoryState = value;
        return Changed();
    }

    /// <summary>Marks a rumor known at the current session game time; an already known rumor keeps its time.</summary>
    public GameSessionMutationResult LearnRumor(GameSessionVersion expected, int rumor)
    {
        ThrowIfDisposed();
        if (!SessionStoryLimits.IsRumor(rumor)) return Reject(GameSessionFailure.InvalidRumor);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (_story.Rumors.ContainsKey(rumor)) return NoChange();
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        _story.Rumors.Add(rumor, _clock.QueryClockSnapshot().GameTimestampMs);
        return Changed();
    }

    /// <summary>
    /// ARC-UI-008: marks a rumor quelled (proven false), as the dialog action <c>RQ</c> does (ledger LB11–LB12): a game-wide
    /// mark that never clears and does not need the PC to know the rumor. Quelling a quelled rumor is NoChange. A number
    /// outside the rumor range is refused (the original writes it unchecked).
    /// </summary>
    [OriginalFunction(0x4C5690, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult QuellRumor(GameSessionVersion expected, int rumor)
    {
        ThrowIfDisposed();
        if (!SessionStoryLimits.IsRumor(rumor)) return Reject(GameSessionFailure.InvalidRumor);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        if (_story.QuelledRumors.Contains(rumor)) return NoChange();
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        _story.QuelledRumors.Add(rumor);
        return Changed();
    }

    /// <summary>The player character's saved fields, or null for a session started without one.</summary>
    public SessionHeroState? QueryHero() { ThrowIfDisposed(); return _hero?.State; }

    /// <summary>
    /// The hero's stats under <paramref name="context"/> (base and effective values, derived stats, applied innate effects),
    /// or null without a hero. An out-of-range context is the character owner's typed failure.
    /// </summary>
    public CharacterStatsQueryResult? QueryHeroStats(CharacterStatContext context)
    {
        ThrowIfDisposed();
        return _hero?.Stats.Query(context);
    }

    /// <summary>
    /// The hero's DLG reply-eligibility facts, or null without a hero: gender, effective intelligence and the source race
    /// index. <see cref="DialogPcFacts.IsDumb"/> is false: the source sets it only for backgrounds 55, 74 and 75 (the dumb test
    /// 0x45FC00), which the session does not apply yet; the hero's background id is held (ARC-WORLD-069), and a pre-made hero's is
    /// 39..50.
    /// </summary>
    public DialogPcFacts? QueryHeroDialogFacts() { ThrowIfDisposed(); return _hero?.DialogFacts(); }

    /// <summary>The PC's gold: the hero's starting coins, 0 without a hero. Gold pickup and spending are not modelled.</summary>
    public int QueryGold() { ThrowIfDisposed(); return _inventory.Gold; }

    /// <summary>Detached copy of the hero's starting kit (<c>kit:1</c>, <c>kit:2</c>, … in kit order); empty without a hero.
    /// In the PC's inventory these items precede <see cref="QueryPcInventory"/>.</summary>
    public IReadOnlyList<SessionKitItem> QueryHeroKit() { ThrowIfDisposed(); return Array.AsReadOnly(_inventory.Kit.ToArray()); }

    /// <summary>The NPC's party record; an NPC never recorded is free with no flags. An invalid entity id throws.</summary>
    public SessionCompanion QueryCompanion(string entity)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) throw new ArgumentException("Invalid entity id.", nameof(entity));
        return _party.Get(entity);
    }

    /// <summary>Detached copy of the party: the follower array in order, then waiting and flagged free NPCs.</summary>
    public SessionPartyState QueryParty() { ThrowIfDisposed(); return _party.Capture(); }

    /// <summary>
    /// Dialog <c>JO force node</c> (ARC-RES-024 C1, C5): runs the follow check with the charisma limit ignored when
    /// <paramref name="force"/>, then joins: the NPC leaves any current standing and is appended at the end of the
    /// follower array (never duplicated), forced when <paramref name="force"/>, jilted cleared, spread out kept. As read
    /// in the source, an NPC already in the array counts toward the limit itself. A refusal is
    /// <see cref="GameSessionFailure.ConsentRefused"/> with the reason in <see cref="PartyMutationResult.Consent"/>.
    /// Facts naming another leader for an NPC the PC already leads (following or waiting) contradict the session and
    /// are <see cref="GameSessionFailure.InvalidConsentFacts"/>; so are facts naming none for an NPC another NPC leads
    /// (ARC-WORLD-2119: the check compares that leader's charisma, and tests the NPC link's forced bit).
    /// </summary>
    [OriginalFunction(0x45DE90, OriginalFunctionScope.Partial)]
    public PartyMutationResult JoinParty(GameSessionVersion expected, string entity, PartyConsentFacts facts, bool force)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(facts);
        if (!SessionValidation.Entity(entity)) return RejectParty(GameSessionFailure.InvalidCompanion);
        if (!ValidFacts(facts)) return RejectParty(GameSessionFailure.InvalidConsentFacts);
        if (!IsCurrent(expected)) return RejectParty(GameSessionFailure.StaleVersion);
        var current = _party.Get(entity);
        if (current.LedByPc && facts.OtherLeaderCharisma is not null) return RejectParty(GameSessionFailure.InvalidConsentFacts);
        // ARC-WORLD-2119 (0x4AD950): a critter an NPC leads has that other leader, whose charisma the check reads (the direct leader 0x45DE00, compared like the hero's), so the facts must name it (the session
        // holds no NPC's stats); and the forced bit it tests is the follower's own (field 0x118 bit 0x400), which for an NPC-led follower is the NPC link's, not the free hero record's.
        var npcLed = _party.NpcLed.TryGetValue(entity, out var link);
        // The check reads that charisma only past its mind-control and Persuasion Master exits, so facts that name none are valid for those two.
        var persuasion = HeroPartySide() is { } side ? side.Persuasion : facts.PcPersuasion;
        if (npcLed && facts.OtherLeaderCharisma is null && !facts.MindControlledByPc && persuasion != PersuasionTraining.Master) return RejectParty(GameSessionFailure.InvalidConsentFacts);
        var consent = Consent(facts, npcLed ? link.Forced : current.Forced, force);
        if (consent != FollowConsent.Accepted) return RejectParty(GameSessionFailure.ConsentRefused, consent);
        return Append(current, force, consent);
    }

    /// <summary>
    /// A join without a check, always forced: script follow, mind control and the follow spell component (C17). It also
    /// brings a waiting NPC back.
    /// </summary>
    public PartyMutationResult ForceJoinParty(GameSessionVersion expected, string entity)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return RejectParty(GameSessionFailure.InvalidCompanion);
        if (!IsCurrent(expected)) return RejectParty(GameSessionFailure.StaleVersion);
        return Append(_party.Get(entity), true, null);
    }

    /// <summary>
    /// Dialog <c>UW force node</c> (C11): only an NPC with the WAIT bit (<see cref="SessionCompanion.WaitBit"/>); runs the follow check (charisma limit ignored when
    /// <paramref name="force"/>; waiting NPCs are never forced and are outside the array). A refusal keeps it waiting.
    /// Success re-appends it at the end of the array, forced when <paramref name="force"/>, the bit cleared. A follower that carries the flag (a join kept it, CF9) is unwaited the same way;
    /// a free NPC with the flag has no leader: NoChange (ARC-SCRIPT-1136).
    /// </summary>
    public PartyMutationResult UnwaitParty(GameSessionVersion expected, string entity, PartyConsentFacts facts, bool force)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(facts);
        if (!SessionValidation.Entity(entity)) return RejectParty(GameSessionFailure.InvalidCompanion);
        if (!ValidFacts(facts)) return RejectParty(GameSessionFailure.InvalidConsentFacts);
        if (!IsCurrent(expected)) return RejectParty(GameSessionFailure.StaleVersion);
        var current = _party.Get(entity);
        // ARC-WORLD-2116: a follower waiting under an NPC leader is unwaited by its leader's side: forced it joins that leader again. The unforced unwait is the follow check against that leader
        // (ARC-WORLD-2127, UnwaitNpcLed, with the leader's own facts); these hero-side facts say nothing of it, so here it changes nothing.
        if (WaitsUnderNpcLeader(entity)) return force ? UnwaitUnderNpcLeader(entity) : new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, new(_identity, _revision));
        // ARC-SCRIPT-1136 (CF9): the unwait (0x4AA8C0) returns at once for an NPC with no leader, whatever its flag: nothing changes, and the flag stays.
        if (current.Standing == CompanionStanding.Free && current.WaitFlag) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, new(_identity, _revision));
        if (!current.WaitBit) return RejectParty(GameSessionFailure.NotWaiting);
        // The PC leads a waiting NPC, so facts naming another leader contradict the session.
        if (facts.OtherLeaderCharisma is not null) return RejectParty(GameSessionFailure.InvalidConsentFacts);
        var consent = Consent(facts, current.Forced, force);
        if (consent != FollowConsent.Accepted) return RejectParty(GameSessionFailure.ConsentRefused, consent);
        return Append(current, force, consent, clearWait: true);
    }

    /// <summary>
    /// Wait (C11; the source's dialog WA action (ARC-DEV-195, run through the dialog companion port), the wait order and the
    /// script wait): a follower leaves the array (forced cleared) and keeps the PC as leader, with the leave's level-5 interrupt and concealment end (ARC-COMBAT-4116). Already waiting is NoChange; a free NPC gets the flag below.
    /// With <paramref name="timer"/> (ARC-WORLD-045, OL23) the original's wait timer is scheduled on the actor's map when the
    /// leader's charisma is not extraordinary, the NPC is not mind controlled and its wait index (one step higher with any
    /// leader Persuasion training) is below 6; when it comes due the NPC stops waiting, jilted (<see cref="SessionEventKinds.PartyWait"/>).
    /// No room for the timer is <see cref="GameSessionFailure.EventBudgetExceeded"/> and changes nothing; an undefined training
    /// is <see cref="GameSessionFailure.InvalidConsentFacts"/>. Without <paramref name="timer"/> no timer is scheduled.
    /// An NPC whose WAIT bit is already set (a waiting standing, or the flag, <see cref="SessionCompanion.WaitBit"/>) is NoChange, as the source returns before anything else.
    /// A free NPC (ARC-SCRIPT-1136, ledger CF8): the source never tests the leader, so the wait still runs: the flag is set, the NPC stays free and outside the array, and the timer is the one of its
    /// wait index with no leader to read (no Persuasion step, no charisma test; the mind-control test still applies); the follower it leaves is not touched, so the Tempus Fugit flag stays.
    /// </summary>
    public GameSessionMutationResult WaitParty(GameSessionVersion expected, string entity, PartyWaitFacts? timer = null)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return Reject(GameSessionFailure.InvalidCompanion);
        if (timer is not null && !Enum.IsDefined(timer.LeaderPersuasion)) return Reject(GameSessionFailure.InvalidConsentFacts);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        var current = _party.Get(entity);
        if (current.WaitBit) return NoChange();
        // ARC-WORLD-2116 (0x4AA7A0): a follower of an NPC leader waits too, and the wait keeps that leader (the forced leave 0x45DFC0, then the handle restored): it leaves the leader's array and keeps the flag.
        var npcLed = current.Standing == CompanionStanding.Free && _party.NpcLed.ContainsKey(entity);
        var leaderless = current.Standing == CompanionStanding.Free && !npcLed;
        var charisma = npcLed ? timer?.LeaderCharisma ?? 0 : 0;
        var delay = leaderless ? LeaderlessWaitDelay(timer) : npcLed ? NpcLeaderWaitDelay(timer) : WaitDelay(timer, out charisma);
        if (delay is { } d && !WaitTimerFits(d, entity)) return Reject(GameSessionFailure.EventBudgetExceeded);
        // A free NPC without a record needs room for the new one.
        if ((leaderless || npcLed) && !_party.Records.ContainsKey(entity) && _party.Records.Count >= _limits.MaxCompanions) return Reject(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        if (leaderless)
        {
            _party.Put(current with { WaitFlag = true }, false);
            if (delay is { } leaderlessWait) ScheduleWaitTimer(entity, leaderlessWait, 0);
            return Changed();
        }
        if (npcLed)
        {
            _party.Put(current with { WaitFlag = true }, false);
            LeaveInsideWait(entity);
            if (delay is { } npcWait) ScheduleWaitTimer(entity, npcWait, charisma);
            return Changed();
        }
        _party.Put(current with { Standing = CompanionStanding.Waiting, Forced = false }, false);
        LeaveInsideWait(entity);
        if (delay is { } wait) ScheduleWaitTimer(entity, wait, charisma);
        return Changed();
    }

    // ARC-COMBAT-4116 (ledger ATB37, FO20): the wait (0x4AA7A0) leaves any leader, the hero or an NPC, through 0x45DFC0 and 0x45E040 and takes the handle back after, which gives nothing back: the
    // waiter loses the Tempus Fugit flag (ARC-MAGIC-1190, TF3), its runs are interrupted at level 5 and a concealed one stops being so, its follower tree with it (0x45EE30). An unconcealed waiter's
    // followers keep their own state.
    private void LeaveInsideWait(string entity)
    {
        ClearTempusFugitOnLeave(entity);
        NoteConcealment(entity, null);
        if (_combat.Concealed.Contains(entity)) SetConcealment(entity, false);
    }

    /// <summary>
    /// Leave (C6): a follower or waiting NPC becomes free, forced and waiting cleared, spread out kept; jilted when
    /// <see cref="PartyLeave.Jilt"/>. ARC-WORLD-1840: a follower of an NPC leader leaves that leader's array (<see cref="ForceJoinLeader"/>; the unforced refusals read
    /// <see cref="PartyLeave.LeaderCharisma"/> and <see cref="PartyLeave.MindControlled"/>, a jilt is written as the record a free NPC keeps, ARC-WORLD-2130). An unforced leave is <see cref="GameSessionFailure.LeaveRefused"/> under an
    /// extraordinary-charisma leader or mind control. A free NPC is NoChange (with a wait flag too: no leader to leave, CF3, CF9). A waiting NPC's wait timer is removed (OL25); a follower that carries the flag loses it with the leave, unless the unforced leave's unwait follow check refuses (<see cref="PartyLeave.UnwaitRefused"/>, ARC-SCRIPT-1492, CF10): then the bit and the timer stay on the free NPC.
    /// </summary>
    [OriginalFunction(0x45E040, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x45DFC0, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult LeaveParty(GameSessionVersion expected, string entity, PartyLeave leave)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(leave);
        if (!SessionValidation.Entity(entity)) return Reject(GameSessionFailure.InvalidCompanion);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        var current = _party.Get(entity);
        // ARC-WORLD-1840: a critter the hero does not lead may follow an NPC; NoChange with no leader at all.
        if (current.Standing == CompanionStanding.Free) return LeaveNpcLeader(entity, leave);
        // ARC-WORLD-067: with a hero the leader's charisma is the hero's effective charisma.
        if (!leave.Force && !FollowConsentRules.MayLeaveUnforced(HeroPartySide()?.Charisma ?? leave.LeaderCharisma, leave.MindControlled))
            return Reject(GameSessionFailure.LeaveRefused);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        // The NPC already has a record, so a flagged free record needs no new budget.
        // ARC-SCRIPT-1492 (CF10): the unforced leave (0x45DFC0 with 0) runs the unwait 0x4AA8C0 with force 0 for a carrier of the WAIT bit; when its follow check refuses (UnwaitRefused),
        // nothing of the unwait runs (the bit and the pending timer stay) and the NPC still leaves (0x45E040 clears only the forced mark): free, with the bit set.
        var keepBit = current.WaitBit && !leave.Force && leave.UnwaitRefused;
        _party.Put(current with { Standing = CompanionStanding.Free, Forced = false, Jilted = leave.Jilt, WaitFlag = keepBit }, false);
        // ARC-SKILLS-008 (ST2): a follower that leaves is no longer concealed.
        LeaveConcealment(entity);
        ClearNoAttackOnLeave(entity);
        ClearTempusFugitOnLeave(entity);
        if (current.WaitBit && !keepBit) CancelWaitTimers(entity);
        return Changed();
    }

    // ARC-SCRIPT-4119 (0x45E180: the forced unwait 0x4AA8C0 with 1, then the removal 0x45E040, no follow check, reaction or script): the leave of a destroyed follower of the hero. A waiting one is joined again and removed, so it loses the jilted flag too (the forced
    // join clears it); the wait timer goes with it. The caller's revision covers the writes; false when the hero neither leads it nor waits for it.
    [OriginalFunction(0x45E180, OriginalFunctionScope.Partial)]
    private bool DisbandHeroFollower(string entity)
    {
        var current = _party.Get(entity);
        if (current.Standing == CompanionStanding.Free) return false;
        _party.Put(current with { Standing = CompanionStanding.Free, Forced = false, WaitFlag = false, Jilted = current.Standing != CompanionStanding.Waiting && current.Jilted }, false);
        LeaveConcealment(entity);
        ClearNoAttackOnLeave(entity);
        ClearTempusFugitOnLeave(entity);
        if (current.WaitBit) CancelWaitTimers(entity);
        return true;
    }

    /// <summary>Dialog SO / SC (C1): sets or clears the NPC's spread-out flag in any standing.</summary>
    [OriginalFunction(0x45F600, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x45F5C0, OriginalFunctionScope.Full)]
    public GameSessionMutationResult SetSpreadOut(GameSessionVersion expected, string entity, bool spreadOut)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) return Reject(GameSessionFailure.InvalidCompanion);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        var current = _party.Get(entity);
        if (current.SpreadOut == spreadOut) return NoChange();
        var next = current with { SpreadOut = spreadOut };
        if (!next.IsBaseline && !_party.Records.ContainsKey(entity) && _party.Records.Count >= _limits.MaxCompanions)
            return Reject(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        _party.Put(next, false);
        return Changed();
    }

    /// <summary>
    /// Attaches (or replaces) the T0 inventory of one map, the baseline the inventory rules read. The seed is checked and
    /// copied (<see cref="GameSessionFailure.InvalidInventorySeed"/>). A holder's saved arranged slot outside the grid of its kind (container 0..959, NPC 0..119) is <see cref="GameSessionFailure.InventoryMismatch"/> too (ARC-RES-1466). Every item the PC took from this map must be in it
    /// with its saved kind, and no item the PC took from another map or another attached seed lists may be in it, else
    /// <see cref="GameSessionFailure.InventoryMismatch"/> (a save of other data, or one object on two maps). A seed is not session state: like recorded
    /// lighting it moves no revision, it is never saved and the host attaches it again after a restore.
    /// ARC-COMBAT-024: a window seed (<see cref="SessionMapInventorySeed.Window"/>) lists only its window's objects, so an item the PC took
    /// from the map (or a junk pile item of the map) it does not list is no mismatch: the row of the map's previous seed is kept for it (the
    /// facts a taken item's rules read, as complexity, decay and scripts), or, with none (a restored game whose window holds none), the item
    /// has no row here. An item it lists is checked as in any seed.
    /// </summary>
    public GameSessionMutationResult AttachMapInventory(SessionMapId map, SessionMapInventorySeed seed)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Map(map)) return Reject(GameSessionFailure.InvalidMap);
        if (InventoryDomain.Validate(seed) is not { } admitted) return Reject(GameSessionFailure.InvalidInventorySeed);
        // ARC-WORLD-071: a taken item the hero gave an NPC keeps its origin map, with the kind its NPC entry holds.
        foreach (var item in _inventory.Pc.Select(pc => (pc.Entity, pc.Origin, pc.Kind))
                     .Concat(_inventory.Placed.Where(p => p.Origin is not null).Select(p => (p.Entity, Origin: p.Origin!.Value, p.Kind)))
                     .Concat(_inventory.Hero.GivenAll.Where(g => g.Origin is not null)
                         .Select(g => (g.Entity, Origin: g.Origin!.Value, _inventory.AddedTo(_inventory.NpcOf(g.Entity)!).First(e => e.Entity == g.Entity).Kind))))
        {
            var listed = admitted.Items.TryGetValue(item.Entity, out var row);
            if (item.Origin == map ? (listed ? row!.Facts.Kind != item.Kind : !admitted.Source.Window) : listed) return Reject(GameSessionFailure.InventoryMismatch);
        }
        // Kit and made items came from no map, so no seed may list them; the made: prefix is the session's own.
        if (_inventory.Kit.Any(item => admitted.Items.ContainsKey(item.Entity)) ||
            _inventory.Placed.Any(item => item.Origin is null && admitted.Items.ContainsKey(item.Entity)) ||
            _inventory.Hero.GivenAll.Any(item => item.Origin is null && admitted.Items.ContainsKey(item.Entity)) ||
            // ARC-WORLD-071: a tracked pile the seed lists is a gold pile.
            _inventory.Piles.Keys.Any(entity => admitted.Items.TryGetValue(entity, out var listed) && listed.Facts.Kind.Type != SessionItemType.Gold) ||
            admitted.Items.Keys.Any(entity => entity.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal)))
            return Reject(GameSessionFailure.InventoryMismatch);
        // ARC-WORLD-055: a holder that holds added items is an NPC, or (ARC-WORLD-090) a container a barter window filled, of the same
        // kind as the seed's holder, and its seed items and added items fit one list.
        if (admitted.Holders.Values.Any(holder => _inventory.Lists.HasList(holder.Entity) &&
                (holder.Kind == SessionHolderKind.Container) != _inventory.Lists.IsContainer(holder.Entity)))
            return Reject(GameSessionFailure.InventoryMismatch);
        if (admitted.Holders.Values.Any(holder => _inventory.AddedTo(holder.Entity).Count +
                holder.Items.Count(entity => !_inventory.Taken.Contains(entity)) > SessionMapInventorySeed.MaxListLength))
            return Reject(GameSessionFailure.BudgetExceeded);
        // An object lies on one map: an item another attached map lists would be hidden there too once taken.
        foreach (var (other, attached) in _inventory.Seeds)
            if (other != map && admitted.Items.Keys.Any(attached.Items.ContainsKey)) return Reject(GameSessionFailure.InventoryMismatch);
        // ARC-WORLD-063: an item in a junk pile on this map that is no placed item is an item of this seed; no seed of another map lists
        // it. (Where it lies is the seed's and the map changes' answer: an item no longer on the pile's cell is not shown in the pile.)
        foreach (var pile in _inventory.Objects.Piles)
            foreach (var entry in pile.Items.Where(entry => _inventory.PlacedItem(entry.Entity) is null))
                if (pile.Map == map ? !admitted.Items.ContainsKey(entry.Entity) && !admitted.Source.Window : admitted.Items.ContainsKey(entry.Entity))
                    return Reject(GameSessionFailure.InventoryMismatch);
        if (!_inventory.Seeds.ContainsKey(map) && _inventory.Seeds.Count >= _limits.MaxMaps) return Reject(GameSessionFailure.BudgetExceeded);
        // ARC-COMBAT-024: a window keeps the previous seed's rows of the map's items the session tracks that it does not list (lookups only:
        // they join neither its ground nor a holder's list).
        if (admitted.Source.Window && _inventory.Seeds.TryGetValue(map, out var previous))
        {
            var piled = _inventory.Objects.Piles.Where(pile => pile.Map == map).SelectMany(pile => pile.Items).Select(entry => entry.Entity).ToHashSet(StringComparer.Ordinal);
            foreach (var (entity, kept) in previous.Items)
                if ((_inventory.Taken.Contains(entity) || piled.Contains(entity)) && !admitted.Items.ContainsKey(entity)) admitted.Items.Add(entity, kept);
        }
        // ARC-DEV-386 (E1-c4): the critters the session created on this map are holders of its seed whatever the host's data lists (a created critter is in no map file).
        foreach (var made in _inventory.Objects.Created.Where(made => made.Kind == SessionCreatedKind.Critter && made.Map == map)) admitted.AddCreatedHolder(made.Entity);
        // ARC-RES-1466: the slots a save kept for a holder (ARC-RES-1441) lie in the grid of the holder's kind (a container's 96 rows, a critter's 12), checked once the seed tells the kind, created critters (kind Npc) included.
        if (admitted.Holders.Values.Any(holder => _inventory.HolderSlots.TryGetValue(holder.Entity, out var slots) &&
                slots.Values.Any(slot => slot >= InventoryGridRules.Columns * (holder.Kind == SessionHolderKind.Container ? InventoryGridRules.ContainerRows : InventoryGridRules.CritterRows))))
            return Reject(GameSessionFailure.InventoryMismatch);
        _inventory.Seeds[map] = admitted;
        _inventory.SeedGeneration++;
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, new(_identity, _revision));
    }

    /// <summary>
    /// ARC-SCRIPT-4121: adds one NPC of another window of a window map (the main world map: one runtime map, many windows) to the map's attached seed, with the items
    /// <paramref name="window"/> lists in its list, so a companion standing on the shown window keeps its own list (the original's follower is the same object wherever its window
    /// is, ledger XM1). The grown seed passes <see cref="AttachMapInventory"/> whole. Not session state, as any seed: the host adds it again after the next attach of the map.
    /// No attached seed is <see cref="GameSessionFailure.InventoryUnavailable"/>, a seed that is no window or a window that lists no such NPC is
    /// <see cref="GameSessionFailure.InvalidInventorySeed"/>; an NPC the attached seed already lists is unchanged.
    /// </summary>
    public GameSessionMutationResult AttachWindowHolder(SessionMapId map, SessionMapInventorySeed window, string holder)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(holder);
        if (!_inventory.Seeds.TryGetValue(map, out var attached)) return Reject(GameSessionFailure.InventoryUnavailable);
        if (attached.Holders.ContainsKey(holder)) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, new(_identity, _revision));
        if (!attached.Source.Window || !window.Window || window.Holders.FirstOrDefault(listed => listed?.Entity == holder) is not { Kind: SessionHolderKind.Npc, Items: { } list } added)
            return Reject(GameSessionFailure.InvalidInventorySeed);
        var own = list.ToHashSet(StringComparer.Ordinal);
        return AttachMapInventory(map, attached.Source with
        {
            Holders = Array.AsReadOnly([.. attached.Source.Holders, added]),
            Items = Array.AsReadOnly([.. attached.Source.Items, .. window.Items.Where(item => item is not null && own.Contains(item.Entity))]),
        });
    }

    /// <summary>The current inventory of an attached map (its seed without the items the PC took), or null when no seed
    /// is attached.</summary>
    public SessionMapInventory? QueryMapInventory(SessionMapId map)
    {
        ThrowIfDisposed();
        return _inventory.Seeds.TryGetValue(map, out var seed)
            ? _inventory.View(map, seed, KilledNpc, holder => SpillCell(map, seed, holder), item => DroppedCell(map, seed, item), item => MovedCell(map, item)) : null;
    }

    /// <summary>ARC-RENDER-3126: whether the map's inventory is attached, without making the view <see cref="QueryMapInventory"/> makes.</summary>
    public bool HasMapInventory(SessionMapId map) { ThrowIfDisposed(); return _inventory.Seeds.ContainsKey(map); }

    /// <summary>ARC-RENDER-3126: the one holder <paramref name="holder"/> as <see cref="QueryMapInventory"/> lists it now, or null when the map's inventory is not attached or lists no such holder.
    /// For a reader of one NPC, which would otherwise build every list and ground item of the map after each change of the session.</summary>
    public SessionHolderInventory? QueryMapHolder(SessionMapId map, string holder)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(holder);
        return _inventory.Seeds.TryGetValue(map, out var seed) && seed.Holders.TryGetValue(holder, out var listed)
            ? _inventory.HolderView(seed, listed, KilledNpc, entity => SpillCell(map, seed, entity), item => DroppedCell(map, seed, item))
            : null;
    }

    /// <summary>ARC-SCRIPT-2020: how often the attached map seeds changed (an attach, a window move, a created holder); a seed change moves no revision, so a reader that caches a <see cref="QueryMapInventory"/> view keys it by this too.</summary>
    public long QueryInventorySeedGeneration() { ThrowIfDisposed(); return _inventory.SeedGeneration; }

    /// <summary>Detached copy of the items the PC took from the world, in the order they entered its list. The hero's
    /// starting kit, which precedes them, is <see cref="QueryHeroKit"/>.</summary>
    public IReadOnlyList<SessionPcItem> QueryPcInventory() { ThrowIfDisposed(); return Array.AsReadOnly(_inventory.Pc.ToArray()); }

    /// <summary>Detached copy of the PC's made items (ARC-TECHNOLOGY-004): made from schematics or taken from an NPC that held them
    /// (ARC-WORLD-055), in the order they entered the list.</summary>
    public IReadOnlyList<SessionMadeItem> QueryMadeItems() { ThrowIfDisposed(); return Array.AsReadOnly(_inventory.Made.ToArray()); }

    /// <summary>
    /// Ground pickup (the pickup goal, then the item transfer 0x4617F0): an item lying on the actor's map goes to the end of
    /// the PC's list. Since ARC-WORLD-059 one of the hero's placed items on the actor's map goes back to the list it came from (a kit
    /// item at its kit number's place, a made item to the made items) after the insert check; a world item
    /// whose attached seed shows a get or insert-item script is refused (<see cref="GameSessionFailure.ItemScriptUnsupported"/>), the get and insert-item
    /// scripts a kit or made item kept or inherits run through <paramref name="scripts"/> (ARC-SCRIPT-4002), and a
    /// thrown item still in flight (ARC-COMBAT-017, hidden until it lands) is <see cref="GameSessionFailure.ItemNotAvailable"/>. Reach, the walk to the item and the combat action-point cost belong to the host. Refused before any
    /// effect: an item with an item <c>SAP_GET</c> script and no host (ARC-SCRIPT-041: with one it runs before the insert check and
    /// can decline, <see cref="InventoryMutationResult.DeclinedBy"/>), gold or a key ring (not modelled; a key folds into the hero's key list, ARC-WORLD-123, a key for a session without a hero is refused),
    /// and a refusal of <paramref name="insertCheck"/>, which runs after every other check. Since ARC-WORLD-066 an ammunition item
    /// merges into the hero's stack of its prototype (or starts one; a sum past 32 bits is <see cref="GameSessionFailure.BudgetExceeded"/>). An item
    /// <c>SAP_INSERT_ITEM</c> script runs through <paramref name="scripts"/> (ARC-SCRIPT-013, see <see cref="ISessionItemScriptHost"/>);
    /// without a host such an item is refused.
    /// ARC-MAGIC-022: with <paramref name="triggers"/> the pickup executor (0x4CBAA0) runs after the move (<see cref="InventoryMutationResult.ItemSpells"/>).
    /// </summary>
    [OriginalFunction(0x4617F0, OriginalFunctionScope.Partial)]
    public InventoryMutationResult PickUpItem(GameSessionVersion expected, string item, SessionInsertCheck insertCheck, ISessionItemScriptHost? scripts = null,
        ISessionItemTriggers? triggers = null) => PickedUp(PickUp(expected, item, insertCheck, scripts), triggers);

    private InventoryMutationResult PickUp(GameSessionVersion expected, string item, SessionInsertCheck insertCheck, ISessionItemScriptHost? scripts)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(insertCheck);
        if (!SessionValidation.Entity(item)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        // ARC-COMBAT-017: a thrown item in flight is hidden (object flag 0x2) until it lands.
        if (ItemInFlight(item)) return RejectItem(GameSessionFailure.ItemNotAvailable);
        // ARC-WORLD-063: an item in a junk pile is taken from the pile (LootItem), not from the ground.
        if (_inventory.Objects.PileOf(item) is not null) return RejectItem(GameSessionFailure.ItemNotAvailable);
        // ARC-WORLD-059: one of the hero's items the session placed on this map goes back to its list.
        if (_inventory.PlacedItem(item) is { } placed && placed.Map == _actor.Map) return Picked(item, TakePlaced(placed, insertCheck, scripts));
        if (!_inventory.Seeds.TryGetValue(_actor.Map, out var seed)) return RejectItem(GameSessionFailure.InventoryUnavailable);
        // ARC-COMBAT-008: an item of a container an attack broke lies on the ground at the container's cell; ARC-COMBAT-009: an NPC's
        // item a critical dropped lies at the cell it was dropped on.
        if (!seed.Items.TryGetValue(item, out var row) || _inventory.Taken.Contains(item) || LooseCell(_actor.Map, seed, item) is null)
            return RejectItem(GameSessionFailure.ItemNotAvailable);
        return Picked(item, Take(seed, new(item, _inventory.WithAmmo(item, row.Facts)), null, insertCheck, scripts));
    }

    /// <summary>
    /// Loot (a click on a dead critter opens it as a container; the moved item runs 0x4617F0 to the PC): an item
    /// still in the list of a dead NPC on the actor's map goes to the end of the PC's list. Only an NPC the seed marks dead, or one
    /// that died in this session (ARC-COMBAT-005, <see cref="QueryNpcKilled"/>), is lootable here; since ARC-WORLD-101 a container of the
    /// seed that did not spill is too (its seed items, the items a barter or a regeneration put into it), whose open the host admits
    /// (lock, use script: the window's admission 0x572370, so a container's use script is no refusal here) and generates first
    /// (<see cref="GenerateContainerOnce"/>). Refused before any effect, beyond the item rules of
    /// <see cref="PickUpItem"/>: a body with a <c>SAP_USE</c> script, an item in a worn slot (unequip effects), and an item
    /// <c>SAP_REMOVE_ITEM</c> script without a host. The PC's own <c>SAP_TRANSFER</c> attachment is not modelled without a host (the
    /// session has no PC object); since ARC-SCRIPT-041 that slot runs through <paramref name="scripts"/>, with the item's remove-item script.
    /// ARC-MAGIC-022: with <paramref name="triggers"/> the pickup executor (0x4CBAA0) runs after the move (<see cref="InventoryMutationResult.ItemSpells"/>).
    /// </summary>
    [OriginalFunction(0x461CA0, OriginalFunctionScope.Partial)]
    public InventoryMutationResult LootItem(GameSessionVersion expected, string holder, string item, SessionInsertCheck insertCheck,
        ISessionItemScriptHost? scripts = null, ISessionItemTriggers? triggers = null, SessionNpcWieldScripts? npcWearer = null) =>
        PickedUp(Loot(expected, holder, item, insertCheck, scripts, npcWearer), triggers);

    private InventoryMutationResult Loot(GameSessionVersion expected, string holder, string item, SessionInsertCheck insertCheck, ISessionItemScriptHost? scripts,
        SessionNpcWieldScripts? npcWearer = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(insertCheck);
        if (!SessionValidation.Entity(holder) || !SessionValidation.Entity(item)) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        // ARC-WORLD-063: a junk pile the session made on the actor's map is looted as the container it is.
        if (_inventory.Objects.Pile(holder) is { } pile && pile.Map == _actor.Map) return LootJunkPile(pile, item, insertCheck, scripts);
        if (!_inventory.Seeds.TryGetValue(_actor.Map, out var seed)) return RejectItem(GameSessionFailure.InventoryUnavailable);
        // ARC-WORLD-5729: the body of a companion that died here away from its home map lists on that map's seed (NpcHolderSeed), and its items keep that map as their origin.
        var map = _actor.Map;
        if (!seed.Holders.TryGetValue(holder, out var row) && !(NpcHolderSeed(holder, out map, out seed, out row) && QueryMapChange(map, MapChangeKey.ForEntity(holder, EntityAwayProperty)) == _actor.Map.RuntimeMap))
            return RejectItem(GameSessionFailure.UnknownHolder);
        // ARC-WORLD-101: a container that did not spill is looted as its window shows it (0x572370 admits it in loot mode 2).
        var container = row.Kind == SessionHolderKind.Container;
        if (container ? SpillCell(_actor.Map, seed, holder) is not null : row.Kind != SessionHolderKind.Npc || !row.Dead && !KilledNpc(holder))
            return RejectItem(GameSessionFailure.HolderNotLootable);
        // A container's use script ran at its window's admission (the host's, 0x572370); a body's is not run (not modelled).
        if (container) return TakeFromContainer(holder, item, false, 0, default, insertCheck, scripts);
        if (row.ScriptPoints.Contains(SessionScriptPoint.Use)) return RejectItem(GameSessionFailure.HolderScriptUnsupported);
        // ARC-WORLD-055: a made item the session added to this NPC is in its list too.
        if (_inventory.AddedTo(holder).FirstOrDefault(added => added.Entity == item) is { Entity: not null } made)
            return Take(seed, new(item, _inventory.Worn(holder, item, _inventory.AddedFacts(made))), holder, insertCheck, scripts, map, unwield: true, npcWearer: npcWearer);
        if (!seed.HolderOf.TryGetValue(item, out var of) || of != holder || _inventory.Taken.Contains(item) || DroppedCell(map, seed, item) is not null)
            return RejectItem(GameSessionFailure.ItemNotAvailable);
        // ARC-DEV-202 (B03, ARC-WORLD-103): worn as the session's lists show it (a dressed body's record over its map data).
        return Take(seed, new(item, _inventory.Worn(holder, item, _inventory.WithAmmo(item, seed.Items[item].Facts))), holder, insertCheck, scripts, map, unwield: true, npcWearer: npcWearer);
    }

    /// <summary>
    /// Negative dialog <c>IN -name</c> (the dialog <c>IN</c> action, ARC-RES-021): the first item in the NPC's current list
    /// whose name class is <paramref name="name"/> goes to the end of the PC's list, under the item rules of
    /// <see cref="LootItem"/>. No such item and no substitute inventory changes nothing, as in the source; an NPC with a
    /// substitute inventory then is <see cref="GameSessionFailure.SubstituteInventoryUnsupported"/>. ARC-WORLD-1131: the source drops an item
    /// the PC cannot take at the PC's location (0x415BA0: 0x466E00 then 0x466E50, into a junk pile when items lie there, then the decay timer), and so does
    /// the session: a refusal of <paramref name="insertCheck"/>, or of the hero's room test (<see cref="SessionInsertVerdict.NoRoom"/>) or Technophobia, is
    /// <see cref="GameSessionDisposition.Changed"/> with the refusing verdict in <see cref="InventoryMutationResult.Verdict"/>; the item leaves the NPC's list, joins the
    /// placed items on the actor's tile (one revision, no insert-item script, no pickup trigger), and a tile the ground cannot hold is <see cref="GameSessionFailure.DropTileUnfit"/>
    /// with no effect.
    /// ARC-DEV-087 (MIG6e): the NPC may stand on another attached map's seed (a companion carried here); the item then keeps that map as its origin
    /// (<see cref="NpcHolderSeed"/>), and an item or holder of that map with a script to run is refused (the script host answers for the shown map).
    /// ARC-SCRIPT-1987: a worn item of the NPC is taken off its slot by the move (as <see cref="LootItem"/>'s: the insert check sees it unwielded, wield-off 25 and remove-item 28 run with the NPC as the triggerer when
    /// <paramref name="npcWearer"/> gives its context, the NPC's wear record drops it and the NPC is marked to re-wield, flag 0x40) and goes to the hero's list or, when the move is refused, to the hero's tile.
    /// ARC-MAGIC-022: with <paramref name="triggers"/> the pickup executor (0x4CBAA0) runs after the move.
    /// </summary>
    public InventoryMutationResult GiveItemToPc(GameSessionVersion expected, string npc, int name, SessionInsertCheck insertCheck,
        ISessionItemScriptHost? scripts = null, ISessionItemTriggers? triggers = null, SessionNpcWieldScripts? npcWearer = null) =>
        PickedUp(NoteHeroTransferRefusal(GiveToPc(expected, npc, name, insertCheck, scripts, npcWearer)), triggers);

    private InventoryMutationResult GiveToPc(GameSessionVersion expected, string npc, int name, SessionInsertCheck insertCheck, ISessionItemScriptHost? scripts,
        SessionNpcWieldScripts? npcWearer = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(insertCheck);
        if (!SessionValidation.Entity(npc) || name < 1) return RejectItem(GameSessionFailure.InvalidItem);
        if (!IsCurrent(expected)) return RejectItem(GameSessionFailure.StaleVersion);
        // ARC-DEV-087 (MIG6e): the holder is the NPC's wherever it stands: a companion carried here lists on its home map's seed.
        if (!NpcHolderSeed(npc, out var map, out var seed, out var row)) return RejectItem(UnseededHolder());
        if (_inventory.Current(seed, row, entry => DroppedCell(map, seed, entry)).FirstOrDefault(entry => QueryItemName(entry.Entity, entry.Facts.Kind.Name) == name) is not { } found)
            return row.HasSubstituteInventory ? RejectItem(GameSessionFailure.SubstituteInventoryUnsupported)
                : new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, null, new(_identity, _revision));
        // ARC-WORLD-1131: the dialog's IN runs the room test like every take; an item the insert check refuses (room, weight, Technophobia) is laid on the PC's tile (0x415BA0).
        // ARC-SCRIPT-1987 (WL3): the transfer tests no worn state of its source (0x461CA0), and the removal it runs (0x466E00 → 0x467860) takes a worn item off its slot (wield-off 25, then remove-item 28), so a
        // worn item of the NPC goes as the loot of a body does (`unwield`), over the NPC's own wield context when the host gives it.
        return Take(seed, found, npc, insertCheck, scripts, map, unwield: true, toFeet: true, npcWearer: npcWearer);
    }

    /// <summary>
    /// ARC-DEV-194: the current list of an NPC or container holder (the list its inventory window shows: the seed items still in it, then the made or sold-in items), found on the
    /// actor's map first, else on the other attached maps in runtime-map order (a companion carried here lists on its home map). Null when no attached seed lists the holder.
    /// Throws for an invalid entity id.
    /// </summary>
    public IReadOnlyList<SessionInventoryItem>? QueryHolderItems(string holder)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(holder)) throw new ArgumentException("Invalid entity id.", nameof(holder));
        foreach (var (map, seed) in _inventory.Seeds.OrderBy(pair => pair.Key == _actor.Map ? 0 : 1).ThenBy(pair => pair.Key.RuntimeMap))
            if (seed.Holders.TryGetValue(holder, out var row))
                return Array.AsReadOnly(_inventory.Current(seed, row, entry => DroppedCell(map, seed, entry)).ToArray());
        return null;
    }

    /// <summary>
    /// ARC-DEV-087 (MIG6e): the attached seed that lists <paramref name="npc"/> as an NPC holder: the actor's map first, else the other
    /// attached maps in runtime-map order (the home map of a companion carried here, whose seed the host attached). An object lies on one
    /// map, so at most one other seed lists it. The item's origin on a move to the hero is this map, not the actor's.
    /// </summary>
    private bool NpcHolderSeed(string npc, out SessionMapId map, out InventoryDomain.Seed seed, out SessionSeedHolder row)
    {
        map = _actor.Map;
        if (_inventory.Seeds.TryGetValue(map, out seed!) && seed.Holders.TryGetValue(npc, out row!) && row.Kind == SessionHolderKind.Npc) return true;
        foreach (var (other, attached) in _inventory.Seeds.OrderBy(pair => pair.Key.RuntimeMap))
        {
            if (other == _actor.Map || !attached.Holders.TryGetValue(npc, out row!) || row.Kind != SessionHolderKind.Npc) continue;
            (map, seed) = (other, attached);
            return true;
        }
        (seed, row) = (null!, null!);
        return false;
    }

    /// <summary>ARC-WORLD-3118: the NPC holder as the session's lists show it now (<see cref="SessionHolderInventory"/>, as <see cref="QueryMapInventory"/> lists it) and the attached map whose
    /// seed lists it: the actor's map first, else another attached one (a companion carried here lists on its home map). Null when no attached seed lists it as an NPC. Throws for an invalid entity id.</summary>
    public SessionNpcHolder? QueryNpcHolder(string npc)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(npc)) throw new ArgumentException("Invalid entity id.", nameof(npc));
        if (!NpcHolderSeed(npc, out var map, out var seed, out var row)) return null;
        return new(map, new(row.Entity, row.Kind, row.Dead || KilledNpc(row.Entity), Array.AsReadOnly(_inventory.Current(seed, row, entry => DroppedCell(map, seed, entry)).ToArray())));
    }

    // The refusal of NpcHolderSeed: no seed on the actor's map and no other that lists the holder is an unavailable inventory.
    private GameSessionFailure UnseededHolder() => _inventory.Seeds.ContainsKey(_actor.Map) ? GameSessionFailure.UnknownHolder : GameSessionFailure.InventoryUnavailable;

    /// <summary>The generator's seed and position (draws made so far).</summary>
    public SessionRandomState QueryRandom() { ThrowIfDisposed(); return new(_random.Seed, _random.Draws); }

    /// <summary>ARC-DEV-408: puts the generator back at a position it was read at (<see cref="QueryRandom"/>), for a host that replays work
    /// from a known state: the smoke harness returns the session to the position a stage would start at alone, so one stage's rolls do not
    /// decide the next one's. No revision is taken; a negative position is refused.</summary>
    public bool RestoreRandom(SessionRandomState state)
    {
        ThrowIfDisposed();
        if (state.Draws < 0) return false;
        _random = new SeededRandom(state.Seed, state.Draws);
        return true;
    }

    /// <summary>
    /// One labelled gameplay roll (ARC-WORLD-019): a uniform integer in <paramref name="min"/>..<paramref name="max"/>
    /// inclusive from the session's seeded sequence. The label (1..64 ASCII letters, digits and <c>. _ : -</c>, such as
    /// <c>combat.AttackCheck</c>) names what the roll decides; it does not change the value, which depends only on the seed
    /// and the position, so the same calls after the same restore return the same rolls. Equal bounds draw nothing.
    /// A bad label or range is <see cref="GameSessionFailure.InvalidRoll"/>, a generator at its last draw
    /// <see cref="GameSessionFailure.RandomExhausted"/>; a refusal draws nothing. Like clock and flag changes, a roll
    /// takes no expected version and does not move the session revision; the position is saved with the snapshot.
    /// </summary>
    public SessionRollResult Roll(string label, int min, int max)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Code(label, SessionValidation.MaxRollLabelCharacters) || min > max)
            return new(null, GameSessionFailure.InvalidRoll);
        if (!_random.TryNext(min, max, out var value)) return new(null, GameSessionFailure.RandomExhausted);
        return new(new(label, min, max, value, _random.Draws), GameSessionFailure.None);
    }

    /// <summary>The session generator as the attack resolver's roll source; rolls are labelled <c>combat.</c> and the
    /// purpose name (for example <c>combat.DodgeCheck</c>). Its lifetime belongs to the session.</summary>
    public ICombatRollSource CombatRolls { get { ThrowIfDisposed(); return _combatRolls; } }

    /// <summary>The hero's life (record and current values), or null for a session without a hero.</summary>
    public SessionLifeView? QueryHeroLife()
    {
        ThrowIfDisposed();
        if (_hero is null) return null;
        var record = _life.Hero!.Value;
        return new(record, LifeRules.Evaluate(record.State, HeroLifeFacts(record.State)), true);
    }

    /// <summary>
    /// The life of a target: the hero, or an NPC under the host's facts (its record, or its loaded state while it has none).
    /// A hero target without a hero is <see cref="GameSessionFailure.InvalidLifeTarget"/>; facts or a loaded state out of
    /// range are <see cref="GameSessionFailure.InvalidLifeFacts"/> and <see cref="GameSessionFailure.InvalidLifeState"/>.
    /// </summary>
    public SessionLifeQueryResult QueryLife(SessionLifeTarget target)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(target);
        var failure = Resolve(target, out var record, out var facts, out var recorded);
        if (failure != GameSessionFailure.None) return new(failure, null);
        return new(GameSessionFailure.None, new(record, LifeRules.Evaluate(record.State, facts!), recorded));
    }

    /// <summary>ARC-WORLD-5877: the critters the session recorded a death time for, on whatever map they lie, in no set order (the hero is not one of them).</summary>
    public IReadOnlyList<(string Entity, long DeathTimeMs)> QueryCritterDeaths()
    {
        ThrowIfDisposed();
        return [.. _life.Critters.Where(pair => pair.Value.DeathTimeMs is not null).Select(pair => (pair.Key, pair.Value.DeathTimeMs!.Value))];
    }

    /// <summary>The saved life record of an NPC, or null while the session never changed it. An invalid entity id throws.</summary>
    public SessionLifeRecord? QueryLifeRecord(string entity)
    {
        ThrowIfDisposed();
        if (!SessionValidation.Entity(entity)) throw new ArgumentException("Invalid entity id.", nameof(entity));
        return _life.Critters.TryGetValue(entity, out var record) ? record : null;
    }

    /// <summary>
    /// Applies one damage packet (<see cref="LifeRules.ApplyDamage"/>; build it from an attack with
    /// <see cref="LifeDamage.FromAttack"/>). The knockout and second-arm rolls come from the session generator
    /// (<c>combat.KnockoutFatigue</c>, <c>combat.CrippleBothArms</c>). A death stamps the record with the current game time.
    /// ARC-DEV-312: <paramref name="killer"/> is who the kill credits when the damage kills an NPC (<see cref="DyingScript"/>; the hero is <see cref="SessionSpellCaster.Hero"/>, none for a damage with no source); a spell's <paramref name="parties"/> name it by their killer.
    /// ARC-MAGIC-024: with <paramref name="parties"/> (a spell's damage step, DH1) the result's item events are the step's wrapper
    /// calls (<see cref="ItemSpellTriggerRules.SpellDamageStep"/>); without them only the fatigue setter's going unconscious, whose
    /// call needs no context (IC4).
    /// </summary>
    public SessionLifeResult ApplyDamage(GameSessionVersion expected, SessionLifeTarget target, LifeDamage damage, SessionDamageParties? parties = null, string? killer = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(damage);
        var valid = LifeRules.IsValid(damage) && (parties is null || parties.Valid);
        return Life(expected, target, valid, (state, facts, rolls) => LifeRules.ApplyDamage(state, facts, damage, rolls),
            damageStep: parties is null ? null : (damage, parties), killer: killer);
    }

    /// <summary>A kill (<see cref="LifeRules.Kill"/>), such as a script's; a death stamps the current game time.</summary>
    public SessionLifeResult Kill(GameSessionVersion expected, SessionLifeTarget target, string? killer = null)
    {
        ThrowIfDisposed();
        // ARC-COMBAT-1141 (GT210): the kill's damage step asks the victim's taking-damage script first, with no attacker; skip default leaves only the pin at 32000, no death.
        var goes = TakingDamageGoesOn(target, ref expected);
        return Life(expected, target, true, (state, facts, _) => goes ? LifeRules.Kill(state, facts) : LifeRules.KillVetoed(state, facts), killer: killer);
    }

    /// <summary>
    /// ARC-COMBAT-1141 (GT198, GT210): asks the host's taking-damage script (<see cref="TakingDamageScript"/>) of an NPC target with no attacker, before the life step is computed: true when the damage goes on (no host, the hero, an
    /// entity-less target, run default, or a host that threw). A script that moved the session leaves a caller's current version current (<paramref name="expected"/> follows it), as the host's own writes are no stale call.
    /// </summary>
    private bool TakingDamageGoesOn(SessionLifeTarget target, ref GameSessionVersion expected, int map = 0)
    {
        if (TakingDamageScript is not { } ask || target.IsHero || target.Entity is not { } entity) return true;
        // A call the life step will refuse (a stale version, a target it cannot resolve) runs no script: nothing is applied, so nothing is asked.
        if (!IsCurrent(expected) || Resolve(target, out _, out _, out _) != GameSessionFailure.None) return true;
        bool goes;
        try { goes = ask(new(entity, map > 0 ? map : _actor.Map.RuntimeMap, null)); }
        catch (Exception error) when (SessionHostErrors.Caught(error, nameof(TakingDamageScript))) { goes = true; }
        expected = Version;
        return goes;
    }

    /// <summary>One healing (<see cref="LifeRules.Heal"/>), resurrection included; amounts are 0..1,000,000. A raise asks
    /// <paramref name="raiseScript"/> (the target's raise script, ARC-MAGIC-012's veto port; none allows it). The port is asked while
    /// the step is computed, before the call's later refusals, so it must answer without side effects and without calling the
    /// session.</summary>
    public SessionLifeResult Heal(GameSessionVersion expected, SessionLifeTarget target, LifeHeal heal, Func<bool>? raiseScript = null)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(heal);
        var valid = heal.HitPoints is >= 0 and <= LifeLimits.MaxAmount && heal.Fatigue is >= 0 and <= LifeLimits.MaxAmount &&
            heal.Poison is >= 0 and <= LifeLimits.MaxAmount;
        return Life(expected, target, valid, (state, facts, _) => LifeRules.Heal(state, facts, heal, raiseScript));
    }

    /// <summary>
    /// A fatigue recovery event scheduled at <paramref name="scheduledAtGameMs"/> fires now (<see cref="LifeRules.RecoverFatigue"/>
    /// with <see cref="LifeRules.FatigueRecoverySteps"/> up to the session clock). A time after the clock is
    /// <see cref="GameSessionFailure.InvalidLifeAmount"/>. Scheduling the event belongs to the game event queue.
    /// </summary>
    public SessionLifeResult RecoverFatigue(GameSessionVersion expected, SessionLifeTarget target, long scheduledAtGameMs)
    {
        ThrowIfDisposed();
        var now = _clock.QueryClockSnapshot().GameTimestampMs;
        var valid = scheduledAtGameMs >= 0 && scheduledAtGameMs <= now;
        return Life(expected, target, valid,
            (state, facts, _) => LifeRules.RecoverFatigue(state, facts, LifeRules.FatigueRecoverySteps(scheduledAtGameMs, now)));
    }

    /// <summary>A resting heal of <paramref name="hours"/> (0..87,600; <see cref="LifeRules.RestHeal"/>), for sleep or an NPC's hourly event.</summary>
    public SessionLifeResult RestHeal(GameSessionVersion expected, SessionLifeTarget target, int hours)
    {
        ThrowIfDisposed();
        return Life(expected, target, hours is >= 0 and <= LifeLimits.MaxRestHours,
            (state, facts, _) => LifeRules.RestHeal(state, facts, hours));
    }

    /// <summary>The 15-second poison damage tick (<see cref="LifeRules.PoisonDamage"/>); a death stamps the current game time.
    /// Test seam: no caller in <c>src</c> or <c>tools</c> (ARC-DEV-3588).</summary>
    internal SessionLifeResult PoisonDamageTick(GameSessionVersion expected, SessionLifeTarget target)
    {
        ThrowIfDisposed();
        var goes = TakingDamageGoesOn(target, ref expected);
        return Life(expected, target, true, (state, facts, _) => goes ? LifeRules.PoisonDamage(state, facts) : LifeRules.PoisonDamageVetoed(state, facts));
    }

    /// <summary>The 120-second poison recovery tick (<see cref="LifeRules.PoisonRecoveryTick"/>).</summary>
    public SessionLifeResult PoisonRecoveryTick(GameSessionVersion expected, SessionLifeTarget target)
    {
        ThrowIfDisposed();
        return Life(expected, target, true, (state, facts, _) => LifeRules.PoisonRecoveryTick(state, facts));
    }

    /// <summary>
    /// ARC-MAGIC-1508 (the stat setter's poison case, ledger RM3b): the poison level of the target is <paramref name="level"/> (<see cref="LifeRules.SetPoison"/>: clamped to 0..1000, 0 for an effective
    /// constitution of 20 or more). The poison level is the stored stat 24 of the original, and the session keeps it in the life state alone (the stored array's entry is only what the map data loads the NPC with): this
    /// write is the setter. A level that becomes positive sets the poison damage and recovery timers as every life write does (the original's poison event schedule; the session sets them on a change, see the event queue document).
    /// </summary>
    public SessionLifeResult SetPoisonLevel(GameSessionVersion expected, SessionLifeTarget target, long level)
    {
        ThrowIfDisposed();
        return Life(expected, target, true, (state, facts, _) => LifeRules.SetPoison(state, facts, level));
    }

    /// <summary>
    /// ARC-SCRIPT-1593 (VT3, heal poison with a negative amount): the original's setter takes the level minus the amount, so a negative amount raises the level by its size. The level read now
    /// plus <paramref name="amount"/> goes through <see cref="SetPoisonLevel"/>'s write (clamped to 0..1000, 0 for a constitution of 20 or more, the timers of every positive write).
    /// </summary>
    public SessionLifeResult RaisePoisonLevel(GameSessionVersion expected, SessionLifeTarget target, long amount)
    {
        ThrowIfDisposed();
        return Life(expected, target, true, (state, facts, _) => LifeRules.SetPoison(state, facts, state.PoisonLevel + amount));
    }

    /// <summary>The stun animation ended or could not start (<see cref="LifeRules.ClearStun"/>).</summary>
    public SessionLifeResult ClearStun(GameSessionVersion expected, SessionLifeTarget target)
    {
        ThrowIfDisposed();
        return Life(expected, target, true, (state, facts, _) => LifeRules.ClearStun(state, facts));
    }

    /// <summary>
    /// The active rules (owner decision D8, contract docs/world/rule-modes.md): the profile each domain reads at the moment
    /// it decides. Starts from the descriptor's or restore options' mode.
    /// </summary>
    public GameRules Rules { get { ThrowIfDisposed(); return _rules; } }

    /// <summary>
    /// Switches the rule mode at once, between any two calls, without a restart: the next decision of every domain
    /// follows the new mode. Domain state never depends on the mode, so nothing is converted, the revision does not move
    /// and the snapshot does not record it (D4). The same mode is <see cref="GameSessionDisposition.NoChange"/>; an
    /// undefined value is <see cref="GameSessionDisposition.Rejected"/> and keeps the active mode.
    /// </summary>
    public GameSessionDisposition SelectRules(RuleMode mode)
    {
        ThrowIfDisposed();
        if (!Enum.IsDefined(mode)) return GameSessionDisposition.Rejected;
        if (mode == _rules.Mode) return GameSessionDisposition.NoChange;
        _rules = GameRules.For(mode);
        return GameSessionDisposition.Changed;
    }

    /// <summary>The pending events (ARC-WORLD-024) in queue order: domain, deadline, sequence. Detached.</summary>
    public IReadOnlyList<GameEvent> QueryEvents() { ThrowIfDisposed(); return _events.QueryPending(); }

    /// <summary>
    /// One event pass at the session's game time (ARC-WORLD-024, slice E2): the due timers of the active map (the actor's),
    /// the hero's and the deferred SCR calls (ARC-SCRIPT-010, through an <see cref="ISessionScriptWorld"/> host) run in
    /// (deadline, sequence) order, at most <paramref name="budget"/> (1..500) of them, each through
    /// its life step. An NPC timer whose NPC the host no longer reports (<see cref="ISessionEventWorld.CritterFacts"/> null)
    /// or the session holds no life record for is dropped without running. Timers set during the pass wait for the next
    /// one. The pass takes no expected version, like a clock advance; each life step that changes a record adds one
    /// revision. Paused or turn-based time does not stop a pass: it fires what is already due. Hosts call it after each
    /// admitted clock advance and after each step of a long wait.
    /// </summary>
    public SessionEventPassResult ProcessEvents(ISessionEventWorld world, int budget = 500)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(world);
        // A pass inside the spell-run rules (a host port) is refused: it would consume their events without running them.
        if (_passWorld is not null || _spellRunsBusy || budget < 1 || budget > _events.Limits.MaxPerPass)
            return new(GameSessionFailure.InvalidEventPass, null, Array.Empty<SessionLifeFiring>(), new(_identity, _revision));
        var now = _clock.QueryClockSnapshot().GameTimestampMs;
        ReturnWaitingTimers(now);
        var firings = new List<SessionLifeFiring>();
        var calls = new List<SessionScriptCallFiring>();
        var locks = new List<SessionLockFiring>();
        var waits = new List<SessionWaitFiring>();
        var respawns = new List<SessionRespawnFiring>();
        var spellRuns = new List<SessionSpellRunFiring>();
        var decays = new List<SessionDecayFiring>();
        var bodyDecays = new List<SessionBodyDecayFiring>();
        var aiTicks = new List<SessionAiTickFiring>();
        var restocks = new List<SessionRestockFiring>();
        var trapDevices = new List<SessionTrapDeviceFiring>();
        var realSteps = new List<SessionRealStepFiring>();
        var goalSteps = new List<SessionGoalStepFiring>();
        _passRealSteps = realSteps;
        _passGoalSteps = goalSteps;
        // ARC-DEV-132: a run whose step went missing (a host that threw, a step carried off the active map) is killed before the pass, so no run is left without one.
        var goalsReconciled = ReconcileGoalSteps();
        _passDecays = decays;
        var npcEncumbranceEnds = new List<SessionNpcEncumbranceEnd>();
        _passNpcEncumbranceEnds = npcEncumbranceEnds;
        _passBodyDecays = bodyDecays;
        _passAiTicks = aiTicks;
        _passRestocks = restocks;
        _passTrapDevices = trapDevices;
        // ARC-WORLD-062: the items the pending decay events name are the session's to answer for (the hero's kit and made items are
        // no map object of the host's, and a seed item's map may not be attached yet: its handler postpones).
        var decaying = _events.Any(SessionEventKinds.ItemDecay)
            ? _events.QueryPending(SessionEventKinds.ItemDecay).Select(e => e.Payload.Entities[0].Code).ToHashSet(StringComparer.Ordinal)
            : null;
        // ARC-WORLD-094: so are the objects the pending restock events name (by map and entity), other than an NPC with a life record
        // (the host's facts answer for it as for its timers), for a host that has no object check: the handler asks the restock host,
        // and a missing object does nothing there (RK3). A host with an object check answers for them as for any object.
        var restocking = _events.Any(SessionEventKinds.Restock) && world is not ISessionScriptWorld
            ? _events.QueryPending(SessionEventKinds.Restock).Select(e => e.Payload.Entities[0]).ToHashSet()
            : null;
        _passRespawns = respawns;
        _passSpellRuns = spellRuns;
        _passWorld = world;
        // ARC-WORLD-1159: a host with the encounter tables starts the Random Encounters chain with its first pass.
        ArmRandomEncounter();
        // ARC-UI-1739: so does a host with the newspaper texts start the Newspapers chain.
        ArmNewspaper();
        // ARC-DEV-104: a pass that threw leaves no fold ticks behind for this one.
        _passFoldTicks = null;
        _passFirings = firings;
        _passCalls = calls;
        _passLocks = locks;
        _passWaits = waits;
        GameEventPassResult pass;
        var droppedDestroyed = false;
        try
        {
            // A destroyed object ends every event that names it (ARC-SCRIPT-4154, 0x45B620). Else a life timer's NPC must be present with its life record, and an object a deferred call names must exist (an
            // absent role always does).
            pass = _events.ProcessDue(new(EventClocks(now), _actor.Map.RuntimeMap, budget, entity =>
                entity.Code == SessionEventKinds.AbsentRole
                || !(ObjectDestroyed(new(entity.Map), entity.Code) && (droppedDestroyed = true)) && (
                decaying?.Contains(entity.Code) == true
                || restocking?.Contains(entity) == true && !_life.Critters.ContainsKey(entity.Code)
                || (_life.Critters.ContainsKey(entity.Code)
                    ? world.CritterFacts(new(entity.Map), entity.Code) is not null
                    // A host that knows objects answers for every kind; otherwise a Lock event's object exists while the
                    // session records its lock state (ARC-WORLD-050), and a waiting NPC while the session records it waiting
                    // (ARC-WORLD-045).
                    // ARC-MAGIC-041: an item the hero holds is an object a deferred call may name (the powered shield's attachee): the host's map
                    // rows do not list the hero's kit and made items.
                    : world is ISessionScriptWorld scripts ? scripts.ObjectExists(new(entity.Map), entity.Code) || HeroHeld().Any(item => item.Entity == entity.Code)
                    : LockObjectExists(entity) || RespawnObjectExists(entity) || _party.Get(entity.Code).HoldsWaitTimer))));
        }
        finally
        {
            _passWorld = null;
            _passFirings = null;
            _passCalls = null;
            _passLocks = null;
            _passWaits = null;
            _passRespawns = null;
            _passSpellRuns = null;
            _passDecays = null;
            _passNpcEncumbranceEnds = null;
            _passBodyDecays = null;
            _passAiTicks = null;
            _passRestocks = null;
            _passTrapDevices = null;
            _passRealSteps = null;
            _passGoalSteps = null;
        }
        // ARC-SCRIPT-4154: an event dropped for a destroyed object left the queue with no handler to revise for it.
        if (droppedDestroyed && _revision < long.MaxValue) Revise();
        // ARC-DEV-104 (K1 §3.4): the first ticks of the folds a touch inside the pass made.
        var (foldTicks, foldTicksRefused) = FlushFoldTicks();
        return new(pass.Failure == GameEventFailure.None ? GameSessionFailure.None : GameSessionFailure.InvalidEventPass, pass,
            firings.AsReadOnly(), new(_identity, _revision)) { ScriptCalls = calls.AsReadOnly(),
            Locks = locks.AsReadOnly(), Waits = waits.AsReadOnly(), Respawns = respawns.AsReadOnly(), SpellRuns = spellRuns.AsReadOnly(),
            Decays = decays.AsReadOnly(), BodyDecays = bodyDecays.AsReadOnly(), AiTicks = aiTicks.AsReadOnly(), Restocks = restocks.AsReadOnly(), TrapDevices = trapDevices.AsReadOnly(), RealSteps = realSteps.AsReadOnly(), GoalSteps = goalSteps.AsReadOnly(), GoalsReconciled = goalsReconciled, NpcEncumbranceEnds = npcEncumbranceEnds.AsReadOnly(),
            DeferredFoldTicks = foldTicks, DeferredFoldTicksRefused = foldTicksRefused };
    }

    /// <summary>
    /// ARC-SCRIPT-010: schedules a deferred SCR call after <paramref name="delayMs"/> (1 ms up to
    /// <see cref="SessionEventKinds.MaxScriptCallDelayMs"/>) of game time, as a call script in action does. One revision.
    /// </summary>
    public GameSessionMutationResult ScheduleScriptCall(GameSessionVersion expected, SessionScriptCall call, long delayMs)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(call);
        if (!ValidRole(call.Triggerer) || !ValidRole(call.Attachee)) return Reject(GameSessionFailure.InvalidEvents);
        if (delayMs is < 1 or > SessionEventKinds.MaxScriptCallDelayMs) return Reject(GameSessionFailure.InvalidEvents);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        var now = _clock.QueryClockSnapshot().GameTimestampMs;
        if (_events.QueryPending().Count(e => e.Kind == SessionEventKinds.ScriptCall) >= SessionEventKinds.MaxScriptCalls ||
            _events.Count >= _events.Limits.MaxPending || now > long.MaxValue - delayMs) return Reject(GameSessionFailure.EventBudgetExceeded);
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        var scheduled = _events.ScheduleAfter(SessionEventKinds.ScriptCall, SessionEventKinds.Payload(call, now, delayMs, _actor.Map.RuntimeMap),
            delayMs, EventClocks(now));
        return scheduled.Disposition == GameEventScheduleDisposition.Added ? Changed() : Reject(GameSessionFailure.EventConflict);
    }

    /// <summary>
    /// ARC-SCRIPT-010: removes the first pending deferred call (in queue order) of <paramref name="script"/> whose
    /// attachee is the object <paramref name="attachee"/> names, by entity id whatever map either stores (the original
    /// compares the object handle; an absent attachee matches a call stored without one), among the calls of the actor's map, as remove script call does;
    /// <see cref="GameSessionDisposition.NoChange"/> when there is none.
    /// </summary>
    [OriginalFunction(0x44AFF0, OriginalFunctionScope.Partial)]
    public GameSessionMutationResult RemoveScriptCall(GameSessionVersion expected, int script, SessionScriptRole? attachee)
    {
        ThrowIfDisposed();
        if (!ValidRole(attachee)) return Reject(GameSessionFailure.InvalidEvents);
        if (!IsCurrent(expected)) return Reject(GameSessionFailure.StaleVersion);
        bool Match(GameEvent e) => RemovableCall(e, script, attachee?.Entity);
        if (!_events.QueryPending().Any(e => e.Kind == SessionEventKinds.ScriptCall && Match(e))) return NoChange();
        if (_revision == long.MaxValue) return Reject(GameSessionFailure.RevisionExhausted);
        _events.RemoveFirst(SessionEventKinds.ScriptCall, Match);
        return Changed();
    }

    // ARC-SCRIPT-4120 (ledger PC3): remove script call finds only the calls in memory (0x45BE40), so one parked with another map stays.
    private bool RemovableCall(GameEvent e, int script, string? attachee) =>
        e.ScopeMap == _actor.Map.RuntimeMap && SessionEventKinds.Call(e.Payload) is var call && call.Script == script && call.Attachee?.Entity == attachee;

    /// <summary>The pending deferred SCR calls in queue order, the ones parked with another map too.</summary>
    public IReadOnlyList<SessionPendingScriptCall> QueryScriptCalls()
    {
        ThrowIfDisposed();
        return Array.AsReadOnly(_events.QueryPending().Where(e => e.Kind == SessionEventKinds.ScriptCall)
            .Select(e => new SessionPendingScriptCall(e.Sequence, e.DeadlineMs, SessionEventKinds.Call(e.Payload))).ToArray());
    }

    private static bool ValidRole(SessionScriptRole? role) => role is not { } r ||
        SessionValidation.Map(r.Map) && SessionValidation.Entity(r.Entity) && r.Entity != SessionEventKinds.AbsentRole;

    // Runs one deferred call through the pass's host; a host that cannot run scripts consumes it unrun.
    internal GameEventHandlerOutcome FireScriptCall(GameEventFiring firing)
    {
        var call = SessionEventKinds.Call(firing.Event.Payload);
        var ran = _passWorld is ISessionScriptWorld scripts && scripts.RunScriptCall(call);
        _passCalls?.Add(new(firing.Event, call, ran));
        return ran ? GameEventHandlerOutcome.Completed : GameEventHandlerOutcome.Refused;
    }

    // Runs one life timer (the queue already checked that an NPC's entity exists). Each branch follows the source handler:
    // fatigue recovery and the poison ticks act only while there is fatigue damage or poison, resting only on a living NPC
    // without a PC leader; what they write schedules the next timer as any life step does.
    internal GameEventHandlerOutcome FireLifeTimer(LifeTimer timer, GameEventFiring firing)
    {
        var e = firing.Event;
        var hero = e.Payload.Entities.IsEmpty;
        SessionLifeTarget target;
        var map = 0;
        if (hero)
        {
            if (_hero is null) return GameEventHandlerOutcome.Refused;
            target = SessionLifeTarget.Hero;
        }
        else
        {
            var entity = e.Payload.Entities[0];
            map = entity.Map;
            if (_passWorld?.CritterFacts(new(entity.Map), entity.Code) is not { } facts ||
                !_life.Critters.TryGetValue(entity.Code, out var saved)) return GameEventHandlerOutcome.Refused;
            target = SessionLifeTarget.Critter(entity.Code, facts, saved.State, _passWorld.CritterStoredEffects(new(entity.Map), entity.Code));
        }
        if (Resolve(target, out var record, out var lifeFacts, out _) != GameSessionFailure.None) return GameEventHandlerOutcome.Refused;
        var state = record.State;
        var dead = LifeRules.Evaluate(state, lifeFacts!).IsDead;
        var scheduledAt = e.Payload.Values[0];
        var now = firing.NowMs;
        SessionLifeResult result;
        switch (timer)
        {
            case LifeTimer.Fatigue:
                if (dead || state.FatigueDamage == 0) return GameEventHandlerOutcome.Completed;
                result = Life(Version, target, scheduledAt <= now,
                    (s, f, _) => LifeRules.RecoverFatigue(s, f, LifeRules.FatigueRecoverySteps(scheduledAt, now)),
                    (_, after) => after.FatigueDamage > 0 ? [LifeTimer.Fatigue] : [], map);
                break;
            case LifeTimer.PoisonDamage:
                if (state.PoisonLevel == 0) return GameEventHandlerOutcome.Completed;
                // ARC-COMBAT-1141 (GT210, GT211): the tick's damage step asks the victim's taking-damage script first, with no attacker; a veto writes nothing and the tick goes on.
                // A dead victim is not asked (the tick stays the silent rules call it was; whether 0x4B1170 gates on death before the apply is unread).
                var poisonVersion = Version;
                var goes = dead || TakingDamageGoesOn(target, ref poisonVersion, map);
                result = Life(poisonVersion, target, true, (s, f, _) => goes ? LifeRules.PoisonDamage(s, f) : LifeRules.PoisonDamageVetoed(s, f), (_, _) => [LifeTimer.PoisonDamage], map);
                break;
            case LifeTimer.PoisonRecovery:
                if (state.PoisonLevel == 0) return GameEventHandlerOutcome.Completed;
                // TE10: in the Original mode a timer that stands for two source events applies the tick twice, the second
                // only while poison remains (as the second event finds it). The next timer stands for two either way.
                var twice = _rules.Events.PoisonRecoveryTwice && e.Payload.Values[1] == 2;
                result = Life(Version, target, true, (s, f, _) =>
                    {
                        var first = LifeRules.PoisonRecoveryTick(s, f);
                        return twice && first.After.PoisonLevel > 0 ? LifeRules.PoisonRecoveryTick(first.After, f) with { Before = s } : first;
                    },
                    (_, after) => after.PoisonLevel > 0 ? [LifeTimer.PoisonRecovery] : [], map, recoveryCopies: 2);
                break;
            case LifeTimer.Resting:
                // ARC-COMBAT-1927 (VC21): the original's gate walks the whole leader chain (0x45DDA0), so an NPC that follows a follower of the hero is not healed here either.
                if (hero || dead || PcLeads(target.Entity!)) return GameEventHandlerOutcome.Completed;
                result = Life(Version, target, scheduledAt <= now,
                    (s, f, _) => LifeRules.RestHeal(s, f, LifeRules.RestingHours(scheduledAt, now)),
                    (before, after) => RestingWrites(before, after), map);
                break;
            default:
                return GameEventHandlerOutcome.Refused;
        }
        _passFirings?.Add(new(e, result));
        return result.Disposition == GameSessionDisposition.Rejected ? GameEventHandlerOutcome.Refused : GameEventHandlerOutcome.Completed;

        // The source's resting heal writes hit-point and fatigue damage that were positive, and each positive write
        // schedules its timer again.
        static IEnumerable<LifeTimer> RestingWrites(LifeState before, LifeState after)
        {
            if (before.HitPointDamage > 0 && after.HitPointDamage > 0) yield return LifeTimer.Resting;
            if (before.FatigueDamage > 0 && after.FatigueDamage > 0) yield return LifeTimer.Fatigue;
        }
    }

    // The timers a life step sets (docs/world/life-state-runtime.md: a positive fatigue-damage write schedules recovery in 80 s, a positive poison write
    // the 15-second damage and 120-second recovery ticks, a positive hit-point-damage write an NPC's hourly resting), as
    // changes from the stored state, plus the writes of a timer's own handler. One per critter and kind: a pending one stays.
    [OriginalFunction(0x45EAB0, OriginalFunctionScope.Partial)]
    [OriginalFunction(0x45E820, OriginalFunctionScope.Partial)]
    private static IEnumerable<LifeTimer> Timers(bool hero, LifeState before, LifeState after, Func<LifeState, LifeState, IEnumerable<LifeTimer>>? handler)
    {
        var timers = new SortedSet<LifeTimer>();
        if (after.FatigueDamage > 0 && after.FatigueDamage != before.FatigueDamage) timers.Add(LifeTimer.Fatigue);
        if (after.PoisonLevel > 0 && after.PoisonLevel != before.PoisonLevel)
        {
            timers.Add(LifeTimer.PoisonDamage);
            timers.Add(LifeTimer.PoisonRecovery);
        }
        if (!hero && after.HitPointDamage > 0 && after.HitPointDamage != before.HitPointDamage) timers.Add(LifeTimer.Resting);
        if (handler is not null) timers.UnionWith(handler(before, after));
        if (hero) timers.Remove(LifeTimer.Resting);
        return timers;
    }

    // The PC moves to another map: the pending timers of its followers go with it. Atomic: a key collision (which the
    // one-map-per-NPC rule leaves no way to reach) is EventConflict, a call from the host's world port during a pass
    // InvalidEventPass, and either moves nothing.
    // ARC-DEV-073: with a move list only its travellers go (a follower ordered to wait stays, a follower of a follower goes) and their
    // AI ticks go with them (RL28: the carry comes before the payload; one tick, not two, as the destination's first AI start
    // finds it pending); without one every follower's events move and every tick is dropped, as before.
    private GameSessionFailure MoveFollowerEvents(SessionMapId to, IReadOnlyCollection<string>? travelling = null)
    {
        if (to == _actor.Map) return GameSessionFailure.None;
        var followers = (travelling ?? _party.Order).ToHashSet(StringComparer.Ordinal);
        // ARC-MAGIC-2400 (BC10, TL33): the recharge events of the items that travel with the PC go too; the others stay parked on the map left.
        var items = TravellingRechargeItems(followers);
        var failure = _events.Relocate(_actor.Map.RuntimeMap, to.RuntimeMap, entity => followers.Contains(entity.Code) || items.Contains(entity.Code), SessionEventKinds.MovesWithNpc).Failure;
        // ARC-SCRIPT-4120 (ledger PC1; park 0x45C500, carry 0x45C720): a deferred call travels only when both its roles do, each the PC, a travelling follower or an item one of them holds (an absent role does not);
        // any other stays with the map left and fires on the return to it. Both steps refuse only during a pass, which the first one already reports, and a call has no unique key, so the second cannot fail.
        if (failure == GameEventFailure.None)
            failure = _events.Relocate(_actor.Map.RuntimeMap, to.RuntimeMap, entity => entity.Code == SessionEventKinds.PlayerEntity || followers.Contains(entity.Code) || HeldByTravellers(entity.Code, followers),
                kind => kind == SessionEventKinds.ScriptCall).Failure;
        // ARC-WORLD-084: the AI ticks of the map left go (the followers' too, which the relocation carried); the host's sector
        // fold wakes the new map's NPCs. So do the danger records that hold only the gate's check bits: the fold's wake-up sets
        // "check wield" again, whose full re-wield covers "check weapon" too, so dropping them changes nothing an NPC does and
        // keeps the danger budget from filling with NPCs woken on earlier maps.
        if (failure == GameEventFailure.None)
        {
            _events.RemoveAll(SessionEventKinds.AiTick, e => travelling is null || e.ScopeMap != to.RuntimeMap);
            DropCheckOnlyDanger();
        }
        return failure switch
        {
            GameEventFailure.None => GameSessionFailure.None,
            GameEventFailure.PassInProgress => GameSessionFailure.InvalidEventPass,
            _ => GameSessionFailure.EventConflict,
        };
    }

    // The danger records that hold only the gate's check bits (see MoveFollowerEvents).
    private void DropCheckOnlyDanger()
    {
        foreach (var record in _danger.Records.Values.Where(r => (r with { Flags = r.Flags & ~CheckBits }).IsBaseline && !r.IsBaseline).ToArray())
            _danger.Put(record with { Flags = Arcanum.Simulation.Ai.DangerFlags.None });
    }

    /// <summary>Copies every component at this call boundary into one detached snapshot. Under the Original setting it also does what the original's save does to the
    /// sector cache's own history (<see cref="LifecycleRuleProfile.SaveStampsLoadedSectors"/>, ARC-DEV-106): derived data, no revision.</summary>
    public GameSessionSnapshot Capture()
    {
        ThrowIfDisposed();
        var clock = _clock.QueryClockSnapshot();
        var flags = _flags.CaptureSnapshot();
        var maps = _maps.CaptureMaps();
        return new(GameSessionSnapshot.CurrentSchemaVersion, _flags.Binding.Identity, _revision,
            new(clock.ProfileBinding, clock.GameTimestampMs, clock.PauseDisposition, clock.Revision, _frame.RealMs, _frame.AnimationMs),
            new(flags.Version.Revision, flags.Entries.ToArray()), _actor, maps, _story.Capture(), _party.Capture(), _hero?.State,
            _inventory.Capture(), _equipment.Capture(), _durability.Capture(), new(_foundSchematics), _effects.Capture(), _experience.Capture(), _advancement.Capture(),new(_random.Seed, _random.Draws), _life.Capture(), _reactions.Capture(), _combat.Round?.Capture(_combat.SubturnStarts), CaptureCombatMode(), CaptureConcealment(), _danger.CaptureBits(), CaptureEvents(), _lighting, _sound.Capture(),
            QueryHotkeys(), _inventory.Objects.Capture().WithState(_maps.CaptureFields()).WithLinks(_danger.CaptureLinks()), _scripts.Capture(_hero), CaptureResidency(), CaptureGoals(), CaptureSpells(), CaptureNewspaper(), CaptureFlights(), CaptureGenerators(), CaptureEncounters(), _barLights, _gamblingRoll, _spellCollege, _heroOffset);
    }

    /// <summary>Idempotent; disposes the clock and flag owners with the session.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        GameSessionTrace.Recorder?.Closing(this);
        _disposed = true;
        _clock.Dispose();
        _flags.Dispose();
    }

    // ARC-DEV-092 (MIG7a, schema 62), ARC-DEV-093 (MIG7b, schema 63): the maps section holds the per-map changes only; the fields of mobile and
    // static map-data objects are the objects section's (an older save's step moved them), so an object field in the maps section is a damaged
    // save. Both count against one budget.
    private static GameSessionFailure ImportMaps(IReadOnlyList<SessionMapState> saved, IReadOnlyList<SessionObjectField> fields,
        GameSessionLimits limits, out SessionMapChanges maps)
    {
        maps = new();
        if (saved.Count > limits.MaxMaps) return GameSessionFailure.BudgetExceeded;
        var total = 0;
        foreach (var map in saved)
        {
            if (!SessionValidation.Map(map.Map) || map.Changes.Count == 0) return GameSessionFailure.InvalidMap;
            if (map.Changes.Count > limits.MaxChangesPerMap) return GameSessionFailure.BudgetExceeded;
            total += map.Changes.Count;
            if (total > limits.MaxTotalChanges) return GameSessionFailure.BudgetExceeded;
            foreach (var change in map.Changes)
            {
                if (!SessionValidation.Key(change.Key)) return GameSessionFailure.InvalidChangeKey;
                if (ObjectStateVocabulary.Routed(change.Key) || maps.Get(map.Map, change.Key) is not null) return GameSessionFailure.InvalidSnapshot;
                maps.Set(map.Map, change.Key, change.Value);
            }
        }
        foreach (var field in fields)
        {
            if (!SessionValidation.Map(field.Map)) return GameSessionFailure.InvalidMap;
            if (!SessionValidation.Entity(field.Entity) || !ObjectStateVocabulary.Routed(field.Entity, field.Property)) return GameSessionFailure.InvalidChangeKey;
            var key = MapChangeKey.ForEntity(field.Entity, field.Property);
            // A mobile object has one record whatever map it names; a static object's record is one per map.
            if (ObjectStateVocabulary.Static(key) ? maps.Get(field.Map, key) is not null : maps.RecordMap(key) is not null) return GameSessionFailure.InvalidSnapshot;
            if (maps.CountOf(field.Map) >= limits.MaxChangesPerMap || maps.Total >= limits.MaxTotalChanges ||
                (maps.CountOf(field.Map) == 0 && maps.MapCount >= limits.MaxMaps)) return GameSessionFailure.BudgetExceeded;
            maps.Set(field.Map, key, field.Value);
        }
        return GameSessionFailure.None;
    }

    // Beyond each record's own range, the records must agree with the rules: no time after the saved clock, a PC
    // record Completed/OtherCompleted only under a shared Completed state, a botched one only under shared Botched,
    // and an open PC record (Accepted, Unknown or one not completed) under any shared state, since a script can finish a quest game-wide
    // before the PC record follows (ARC-SCRIPT-1165). A shared state without a PC record is kept
    // (the source's shared state is not owned by one PC).
    private static GameSessionFailure ImportStory(SessionStoryState saved, long clockMs, out Story story)
    {
        story = new();
        foreach (var quest in saved.Quests)
        {
            if (!SessionStoryLimits.IsQuest(quest.Quest)) return GameSessionFailure.InvalidQuest;
            // The stored state is never Botched itself, and an untouched quest is not listed.
            if (quest.State is < SessionQuestState.Unknown or > SessionQuestState.OtherCompleted || quest.TimestampMs < 0 ||
                (quest.State == SessionQuestState.Unknown && !quest.Botched)) return GameSessionFailure.InvalidQuestState;
            if (quest.TimestampMs > clockMs) return GameSessionFailure.InvalidSnapshot;
            if (!story.Quests.TryAdd(quest.Quest, quest)) return GameSessionFailure.InvalidSnapshot;
        }
        foreach (var quest in saved.GlobalQuests)
        {
            if (!SessionStoryLimits.IsQuest(quest.Quest)) return GameSessionFailure.InvalidQuest;
            if (quest.State is not (SessionQuestState.Completed or SessionQuestState.Botched)) return GameSessionFailure.InvalidQuestState;
            if (!story.GlobalQuests.TryAdd(quest.Quest, quest.State)) return GameSessionFailure.InvalidSnapshot;
        }
        foreach (var rumor in saved.Rumors)
        {
            if (!SessionStoryLimits.IsRumor(rumor.Rumor)) return GameSessionFailure.InvalidRumor;
            if (rumor.TimestampMs < 0 || rumor.TimestampMs > clockMs) return GameSessionFailure.InvalidSnapshot;
            if (!story.Rumors.TryAdd(rumor.Rumor, rumor.TimestampMs)) return GameSessionFailure.InvalidSnapshot;
        }
        foreach (var rumor in saved.QuelledRumors)
        {
            if (!SessionStoryLimits.IsRumor(rumor)) return GameSessionFailure.InvalidRumor;
            if (!story.QuelledRumors.Add(rumor)) return GameSessionFailure.InvalidSnapshot;
        }
        // ARC-WORLD-056: known areas, and a last discovered area that the PC knows (the original sets it with the known bit).
        foreach (var area in saved.KnownAreas)
            if (!SessionStoryLimits.IsArea(area) || !story.KnownAreas.Add(area)) return GameSessionFailure.InvalidSnapshot;
        if (saved.LastArea != 0 && !story.KnownAreas.Contains(saved.LastArea)) return GameSessionFailure.InvalidSnapshot;
        story.LastArea = saved.LastArea;
        if (saved.StoryState < 0) return GameSessionFailure.InvalidSnapshot;
        story.StoryState = saved.StoryState;
        // ARC-DEV-205: the town maps revealed whole, each a town-map number once.
        foreach (var townMap in saved.RevealedTownMaps)
            if (!SessionStoryLimits.IsTownMap(townMap) || !story.RevealedTownMaps.Add(townMap)) return GameSessionFailure.InvalidSnapshot;
        // ARC-WORLD-122: the cells walked into, ascending town maps, each a bitmap with no trailing zero byte (the codec checks the shape).
        foreach (var cells in saved.TownMapCells)
        {
            if (!SessionStoryLimits.IsTownMap(cells.TownMap) || cells.Bits.Count == 0 || cells.Bits.Count > SessionStoryLimits.LastTownMapCell / 8 + 1
                || cells.Bits[^1] == 0 || story.TownMapCells.Count >= SessionStoryLimits.MaxTownMapsWithCells
                || !story.TownMapCells.TryAdd(cells.TownMap, [.. cells.Bits])) return GameSessionFailure.InvalidSnapshot;
        }
        // ARC-UI-104: the notes of each town map, ascending town maps, each valid (the codec checks the shape too).
        var lastNotesTown = 0;
        foreach (var notes in saved.TownNotes)
        {
            if (!notes.IsValid() || notes.TownMap <= lastNotesTown || story.TownNotes.Count >= SessionStoryLimits.MaxTownMapsWithCells) return GameSessionFailure.InvalidSnapshot;
            lastNotesTown = notes.TownMap;
            story.TownNotes[notes.TownMap] = notes;
        }
        // ARC-UI-110: the notes of each world-map view, ascending views, each valid.
        var lastNotesView = 0;
        foreach (var notes in saved.MapNotes)
        {
            if (!notes.IsValid() || notes.View <= lastNotesView) return GameSessionFailure.InvalidSnapshot;
            lastNotesView = notes.View;
            story.MapNotes[notes.View] = notes;
        }
        // ARC-UI-081: the PC's key numbers, in the stored order, within the policy limit.
        if (saved.HeroKeys.Count > SessionStoryLimits.MaxKeys || saved.HeroKeys.Any(key => !SessionStoryLimits.IsKey(key))) return GameSessionFailure.InvalidSnapshot;
        story.HeroKeys.AddRange(saved.HeroKeys);
        // ARC-UI-082: the PC's kill log, the numbers non-negative, the injuries within the policy limit and of a known kind.
        var log = saved.KillLog;
        var records = new[] { log.HighestLevel, log.LowestLevel, log.MostPositiveAlignment, log.MostNegativeAlignment, log.HighestAptitude, log.LowestAptitude };
        if (log.Total < 0 || records.Any(record => record.NameId < 0) || log.Injuries.Count > SessionStoryLimits.MaxInjuries
            || log.Injuries.Any(injury => injury.NameId < 1 || injury.Kind is < 0 or >= SessionStoryLimits.InjuryKinds)) return GameSessionFailure.InvalidSnapshot;
        story.KillTotal = log.Total;
        for (var i = 0; i < records.Length; i++) story.KillRecords[i] = records[i];
        story.Injuries.AddRange(log.Injuries);
        var reputations = ImportReputations(saved.Reputations, clockMs, story.Reputations);
        if (reputations != GameSessionFailure.None) return reputations;
        foreach (var quest in story.Quests.Values)
        {
            // A quest the PC completed or botched has that shared state; one the PC holds in any other state may have a final shared state too (the script action
            // set quest global state, ARC-SCRIPT-1165, writes it without the PC's record).
            var shared = quest.Effective switch
            {
                SessionQuestState.Botched => SessionQuestState.Botched,
                SessionQuestState.Completed or SessionQuestState.OtherCompleted => SessionQuestState.Completed,
                _ => (SessionQuestState?)null,
            };
            if (shared is { } required && story.GlobalQuests.GetValueOrDefault(quest.Quest, SessionQuestState.Accepted) != required) return GameSessionFailure.InvalidQuestState;
        }
        return GameSessionFailure.None;
    }

    // With a hero the session owns the PC's side of the check (ARC-SKILLS-002, ARC-WORLD-067, HeroPartySide): its persuasion training,
    // effective charisma, level and alignment (dialog alignment changes write it, ChangeHeroAlignment), and the max followers they
    // give; the caller's values stand in only without a hero.
    private FollowConsent Consent(PartyConsentFacts facts, bool forcedFollower, bool ignoreLimit)
    {
        var (persuasion, charisma, alignment, level, maxFollowers) = HeroPartySide() is { } pc
            ? (pc.Persuasion, pc.Charisma, pc.Alignment, pc.Level, pc.MaxFollowers)
            : (facts.PcPersuasion, facts.PcCharisma, facts.PcAlignment, facts.PcLevel, facts.MaxFollowers);
        return FollowConsentRules.Evaluate(new(facts.MindControlledByPc, persuasion, charisma, alignment, level,
            facts.OtherLeaderCharisma, forcedFollower, facts.Reaction, facts.Thresholds, facts.NpcAlignment, facts.NpcLevel, maxFollowers,
            _party.NonForcedFollowers, ignoreLimit));
    }

    private static bool ValidFacts(PartyConsentFacts facts) => Enum.IsDefined(facts.PcPersuasion);

    // Join and unwait share the commit: leave any standing, append at the end of the array. A waiting NPC's wait timer is
    // removed (OL25: join leaves first, and unwait cancels it).
    private PartyMutationResult Append(SessionCompanion current, bool forced, FollowConsent? consent, bool clearWait = false)
    {
        // ARC-SCRIPT-1136 (CF9): the join (0x45DE90) neither tests nor clears the WAIT bit itself, so a free NPC that carries the flag joins with it. An NPC that already has the PC as leader is left first
        // (0x45DFC0 runs the forced unwait 0x4AA8C0), which clears the bit: a follower or waiting NPC joining again loses it, and so does a follower of an NPC (ARC-WORLD-2116: its flag is a wait under that leader).
        var next = current with { Standing = CompanionStanding.Following, Forced = forced, Jilted = false, WaitFlag = !clearWait && current.Standing == CompanionStanding.Free && current.WaitFlag && !_party.NpcLed.ContainsKey(current.Entity) };
        var order = _party.Order;
        if (next == current && order.Count > 0 && order[^1] == current.Entity)
            return new(GameSessionDisposition.NoChange, GameSessionFailure.None, consent, new(_identity, _revision));
        if (!_party.Records.ContainsKey(current.Entity) && _party.Records.Count >= _limits.MaxCompanions)
            return RejectParty(GameSessionFailure.BudgetExceeded, consent);
        // ARC-MAGIC-1190 (XR7, TF3): the join (0x45DE90) first leaves an existing leader (0x45DFC0: the flag is cleared) and then copies the leader's Tempus Fugit flag; the copy needs room in the
        // written-flags bound, so a full bound refuses before anything changes (a clear only edits an entry that exists).
        var copyTempus = JoinCopiesTempusFugit(current.Entity);
        if (copyTempus && !_objectFlags.ContainsKey(current.Entity) && _objectFlags.Count >= MaxObjectFlagCritters)
            return RejectParty(GameSessionFailure.BudgetExceeded, consent);
        if (_revision == long.MaxValue) return RejectParty(GameSessionFailure.RevisionExhausted, consent);
        // ARC-WORLD-1840: a follower of an NPC leaves that leader first (0x45DFC0 inside the join; its Tempus Fugit flag is cleared, then the hero's copied below).
        if (_party.NpcLed.ContainsKey(current.Entity)) LeaveNpcLeader(current.Entity);
        _party.Put(next, true);
        if (current.Standing != CompanionStanding.Free) ClearTempusFugitOnLeave(current.Entity);
        if (copyTempus) WriteTempusFugitOnJoin(current.Entity);
        // Not modelled (ARC-SCRIPT-1136): the original keeps the timer of a free NPC that joins with the flag, and its expiry would jilt the follower in the array; here the join removes it.
        if (current.WaitBit) CancelWaitTimers(current.Entity);
        // ARC-SKILLS-008 (ST2): a new follower takes its leader's concealment (0x45EE30 reaches its own followers too, ARC-WORLD-2118).
        TakeLeaderConcealment(current.Entity, SessionEventKinds.PlayerEntity);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, consent, new(_identity, _revision));
    }

    // ARC-AI-1312 (VA15, VAG1, OL25, C11; 0x4AA1B0 calls 0x4AA8C0 with force 1 on the victim): an NPC with a leader and AI_WAIT_HERE loses the flag, its "NPC Wait Here" events go and
    // it joins its leader again (0x45DE90): re-appended at the end of the follower array, FORCED_FOLLOWER set, JILTED cleared, the leader's Tempus Fugit flag copied and the leader's
    // concealment taken, as every join does. The forced unwait runs no follow check that could refuse (the death cannot be refused), and the death's commit cannot fail, so a Tempus Fugit
    // copy that would overflow the written-flags bound is left out (the join's own check refuses the whole join there). A follower that carries the wait flag (ARC-SCRIPT-1136) is unwaited the same way; a free NPC (also one with the flag, whose timer goes) and a follower without it are unchanged.
    // The caller's revision covers the writes.
    private void ForceUnwaitOnDeath(string entity)
    {
        var current = _party.Get(entity);
        CancelWaitTimers(entity);
        // ARC-WORLD-2116: a follower waiting under an NPC leader joins that leader again (forced, at the end of its array).
        if (WaitsUnderNpcLeader(entity)) { RejoinNpcLeader(entity); return; }
        // ARC-SCRIPT-1136 (CF9): the forced unwait (0x4AA8C0) acts for any NPC with a leader and the WAIT bit, so a follower that carries the flag loses it and joins again too; a free one has no leader: unchanged.
        if (current.Standing != CompanionStanding.Waiting && !(current.Standing == CompanionStanding.Following && current.WaitFlag)) return;
        _party.Put(current with { Standing = CompanionStanding.Following, Forced = true, Jilted = false, WaitFlag = false }, true);
        // A waiting NPC lost the flag at the wait (0x4AA7A0), so the leave half of the join has nothing to clear; the clear keeps the join's order all the same.
        ClearTempusFugitOnLeave(entity);
        if (JoinCopiesTempusFugit(entity) && (_objectFlags.ContainsKey(entity) || _objectFlags.Count < MaxObjectFlagCritters)) WriteTempusFugitOnJoin(entity);
        TakeLeaderConcealment(entity, SessionEventKinds.PlayerEntity);
    }

    private PartyMutationResult RejectParty(GameSessionFailure failure, FollowConsent? consent = null) =>
        new(GameSessionDisposition.Rejected, failure, consent, new(_identity, _revision));

    // Followers keep their saved array order; the others are waiting NPCs or free NPCs with a flag, in ordinal order.
    // Every record must be one the transitions can produce, and the total stays within the caller's limit.
    private static GameSessionFailure ImportParty(SessionPartyState saved, GameSessionLimits limits, out PartyDomain party)
    {
        party = new();
        if (saved.Followers.Count + saved.Others.Count > limits.MaxCompanions) return GameSessionFailure.BudgetExceeded;
        foreach (var record in saved.Followers)
        {
            if (!SessionValidation.Entity(record.Entity) || record.Standing != CompanionStanding.Following || record.Jilted ||
                !CompanionLoyaltyRules.IsValid(record.Loyalty)) return GameSessionFailure.InvalidCompanion;
            if (party.Records.ContainsKey(record.Entity)) return GameSessionFailure.InvalidSnapshot;
            party.Put(record, true);
        }
        string? previous = null;
        foreach (var record in saved.Others)
        {
            if (!SessionValidation.Entity(record.Entity) || record.Forced || record.IsBaseline || !CompanionLoyaltyRules.IsValid(record.Loyalty) ||
                record.Standing is not (CompanionStanding.Waiting or CompanionStanding.Free) ||
                // A waiting standing is the bit itself (the flag is never set with it).
                (record.Standing == CompanionStanding.Waiting && (record.Jilted || record.WaitFlag))) return GameSessionFailure.InvalidCompanion;
            if (party.Records.ContainsKey(record.Entity) ||
                (previous is not null && string.CompareOrdinal(previous, record.Entity) >= 0)) return GameSessionFailure.InvalidSnapshot;
            previous = record.Entity;
            party.Put(record, false);
        }
        // ARC-WORLD-1840: the followers of NPC leaders, grouped by leader in ordinal order, each once, none the hero's follower or waiting NPC, none the hero, none its own leader, and no cycle of leaders.
        if (saved.NpcLed.Count > MaxNpcFollowers) return GameSessionFailure.BudgetExceeded;
        string? leaderBefore = null;
        foreach (var record in saved.NpcLed)
        {
            if (!SessionValidation.Entity(record.Entity) || !SessionValidation.Entity(record.Leader) || record.Entity == SessionEventKinds.PlayerEntity ||
                record.Leader == SessionEventKinds.PlayerEntity || record.Entity == record.Leader || !record.Forced) return GameSessionFailure.InvalidCompanion;
            if (party.NpcLed.ContainsKey(record.Entity) || party.Get(record.Entity).Standing != CompanionStanding.Free ||
                (leaderBefore is not null && string.CompareOrdinal(leaderBefore, record.Leader) > 0)) return GameSessionFailure.InvalidSnapshot;
            leaderBefore = record.Leader;
            party.PutNpcLed(record);
        }
        foreach (var record in saved.NpcLed)
        {
            // Climbing from each follower must leave the NPC-led set within its size, else the leaders close a cycle.
            var at = record.Leader;
            for (var step = 0; party.NpcLed.TryGetValue(at, out var up); step++)
            {
                if (step > party.NpcLed.Count) return GameSessionFailure.InvalidSnapshot;
                at = up.Leader;
            }
        }
        return GameSessionFailure.None;
    }

    // Pickup, loot and IN share the item rules and the commit: every refusal precedes the insert check, which runs after
    // the other checks, and the item's insert-item script, which runs last. Both are host callbacks, so a call back into the
    // owner from either (a transfer, a placement, a new seed) makes this transfer stale instead of committing over the
    // changed state.
    // ARC-WORLD-059: a placed item back to the list it came from (a kit item at its number's place). A world item whose attached origin
    // seed of another map shows a get or insert-item script is refused (ItemScriptUnsupported). ARC-SCRIPT-4002 (IE1, IF10), ARC-SCRIPT-4011:
    // the get and insert-item scripts of the shown map's row, and those a made or kit item kept or inherits, run as a loose item's pickup does
    // (0x4617F0, 0x461810), through the host; without one such an item is refused.
    // With <paramref name="pile"/> the item comes out of that junk pile, which is a transfer from a holder (0x461CA0, ledger JP6, IE2, IE3): the recipient's transfer script instead of get, then the removal's remove-item
    // script with the pile as the triggerer, then insert item.
    private InventoryMutationResult TakePlaced(SessionPlacedItem placed, SessionInsertCheck insertCheck, ISessionItemScriptHost? scripts, string? pile = null)
    {
        var result = TakePlacedMove(placed, insertCheck, scripts, pile, out var gate);
        // ARC-SCRIPT-4396 (IE1): a gate script that ran at its line keeps its effects when the move is refused after it.
        return gate is not null && result.Disposition == GameSessionDisposition.Rejected ? GateKept(gate, result) : result;
    }

    private InventoryMutationResult TakePlacedMove(SessionPlacedItem placed, SessionInsertCheck insertCheck, ISessionItemScriptHost? scripts, string? pile, out ItemScriptRuns? gateAtLine)
    {
        gateAtLine = null;
        // ARC-UI-091: a gold pile the hero dropped merges its coins into the hero's pile (0x466640, ledger JP8, NT1) and is deleted. Coins weigh
        // nothing, so the insert check is not asked; the first pile of a hero with no coin needs a grid place (ARC-WORLD-1132).
        if (placed.Kind.Type == SessionItemType.Gold) return TakePlacedGold(placed);
        var listed = placed.Origin is { } origin && _inventory.Seeds.TryGetValue(origin, out var seed) && seed.Items.TryGetValue(placed.Entity, out var item)
            ? item : null;
        // ARC-SCRIPT-4011: the get and insert-item scripts of the shown map's row run below; a row of another map is not run, so it is refused.
        if (listed is not null && placed.Origin != _actor.Map && !ReadsCarriedRow(placed.Entity, scripts) &&
            (HasLiveScript(placed.Entity, listed.Facts, SessionScriptPoint.Get) || HasLiveScript(placed.Entity, listed.Facts, SessionScriptPoint.InsertItem)))
            return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        // ARC-WORLD-066: a placed ammunition stack merges into the hero's stack of the same prototype when it holds one.
        var into = placed.Kind.Type == SessionItemType.Ammo ? HeroStackOfPrototype(placed.Kind.Prototype) : null;
        if (into is { } target && ((long)target.Units + _inventory.Ammo[placed.Entity].Units > int.MaxValue ||
            !_durability.Records.ContainsKey(placed.Entity) && _durability.Count >= _limits.MaxDurabilityRecords)) return RejectItem(GameSessionFailure.BudgetExceeded);
        // ARC-WORLD-5752: a key of another map's data goes onto the key ring as a loose key of this map does (ARC-WORLD-123, 0x466A00, ledger KY2); its number is its row's, so one no attached seed lists stays on the ground.
        var folds = placed.Kind.Type == SessionItemType.Key;
        if (folds && (!HeroHoldsKeyRing || listed?.Facts.KeyId is not { } keyNumber || !SessionStoryLimits.IsKey(keyNumber))) return RejectItem(GameSessionFailure.InvalidItem);
        if (folds && _story.HeroKeys.Count >= SessionStoryLimits.MaxKeys) return RejectItem(GameSessionFailure.KeyRingFull);
        if (folds && !_durability.Records.ContainsKey(placed.Entity) && _durability.Count >= _limits.MaxDurabilityRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
        // ARC-WORLD-081: a created item enters the hero's list, so it needs the hero's room.
        if (placed.Source == SessionPlacedSource.Created && _inventory.Held >= _limits.MaxPcItems) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        var (revision, map, flagVersion) = (_revision, _actor.Map, _flags.Version);
        // ARC-WORLD-069: a seed item keeps its seed's complexity for the Technophobia refusal; ARC-WORLD-083: a made item the one it was
        // placed with (the original's drop and pickup leave field 0x60 alone, ledger MC1); a kit item has none in the session (0).
        var complexity = _inventory.PlacedComplexity(placed);
        var placedFacts = WithMoveScripts(placed.Entity, _inventory.WithAmmo(placed.Entity, InventoryDomain.MadeFacts(placed.Kind, complexity)), scripts);
        var hasGet = pile is null && placedFacts.HasScript(SessionScriptPoint.Get);
        var hasRemove = pile is not null && placedFacts.HasScript(SessionScriptPoint.RemoveItem);
        var hasInsert = placedFacts.HasScript(SessionScriptPoint.InsertItem);
        var scripted = hasGet || hasRemove || hasInsert;
        // The script host answers for the shown map's rows: an item whose row is another map's seed row is not run, so it is refused.
        if (scripted && (scripts is null || ItemRowOfOtherMap(placed.Entity, scripts))) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        bool Stale() => _revision != revision || _actor.Map != map || _flags.Version != flagVersion || _inventory.PlacedItem(placed.Entity) != placed;
        // ARC-SCRIPT-4396 (ledger IAT22): the gate runs at its line and the move is made before its scripts.
        if (scripted && _revision >= long.MaxValue - TransferMoveRevisions) return RejectItem(GameSessionFailure.RevisionExhausted);
        var runs = scripted ? new ItemScriptRuns(this, scripts!, map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [placed.Entity] = complexity }) : null;
        gateAtLine = runs;
        if (runs is not null && (hasGet || pile is not null))
        {
            var gatePoint = pile is null ? SessionScriptPoint.Get : SessionScriptPoint.Transfer;
            var gate = pile is null ? runs.Run(gatePoint, placed.Entity, SessionEventKinds.PlayerEntity, null) : runs.Run(gatePoint, SessionEventKinds.PlayerEntity, pile, placed.Entity);
            ThrowIfDisposed();
            if (runs.Failure != GameSessionFailure.None) return RejectItem(runs.Failure) with { Scripts = runs.Runs };
            if (gate?.Outcome == ScrOutcome.SkipDefault) return Declined(gatePoint, runs);
            // The gate's lines changed the session: what the later checks compare against starts from here. A gate that took the item away, changed the stack it merges into or moved the hero ends the move.
            (revision, flagVersion) = (_revision, _flags.Version);
            if (Stale() || _durability.Destroyed.Contains(placed.Entity) || StackChanged(into)) return RejectItem(GameSessionFailure.StaleVersion) with { Scripts = runs.Runs };
        }
        // ARC-DEV-333 (B48): the room test of the insert check (WE4): a pickup needs a free grid place unless the ammunition joins a held stack.
        var verdict = folds ? HeroInsertVerdict(SessionInsertVerdict.Accepted, complexity)
            : HeroInsertVerdict(insertCheck(new SessionInventoryItem(placed.Entity, placedFacts)), complexity, Incoming(placed.Entity, placedFacts), room: HeroTakeRoom(placed.Entity, into is not null));
        ThrowIfDisposed();
        if (_revision != revision || _inventory.PlacedItem(placed.Entity) != placed || _actor.Map != placed.Map || runs is not null && _flags.Version != flagVersion)
            return RejectItem(GameSessionFailure.StaleVersion, verdict) with { Scripts = runs?.Runs ?? [] };
        if (verdict != SessionInsertVerdict.Accepted) return RejectItem(GameSessionFailure.InsertRefused, verdict) with { Scripts = runs?.Runs ?? [] };
        if (runs is not null)
        {
            // The original's order (0x461810, 0x461CA0 from a pile): the move is made, then remove item 28 (from a pile) and insert item 21 run at their lines; a merge into a stack deletes the incoming item after them.
            if (folds) _story.HeroKeys.Add(listed!.Facts.KeyId!.Value);
            else if (into is { } joined) _inventory.Ammo[joined.Entity] = joined with { Units = joined.Units + _inventory.Ammo[placed.Entity].Units };
            else _inventory.Return(placed);
            Revise();
            var moved = _revision;
            ScrRunResult? lineInsert = null;
            if (hasRemove) runs.Run(SessionScriptPoint.RemoveItem, placed.Entity, pile!, null);
            if (runs.Failure == GameSessionFailure.None && hasInsert && !_durability.Destroyed.Contains(placed.Entity)) lineInsert = runs.Run(SessionScriptPoint.InsertItem, placed.Entity, SessionEventKinds.PlayerEntity, null);
            ThrowIfDisposed();
            if ((folds || into is not null) && !_durability.Destroyed.Contains(placed.Entity)) DestroyObject(placed.Entity);
            return AtLineEnded(runs, placed.Entity, verdict, lineInsert, moved);
        }
        if (folds)
        {
            DestroyObject(placed.Entity);
            _story.HeroKeys.Add(listed!.Facts.KeyId!.Value);
        }
        else if (into is { } stack)
        {
            var units = _inventory.Ammo[placed.Entity].Units;
            DestroyObject(placed.Entity);
            _inventory.Ammo[stack.Entity] = stack with { Units = stack.Units + units };
        }
        else _inventory.Return(placed);
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, placed.Entity, verdict, new(_identity, _revision));
    }

    private InventoryMutationResult TakePlacedGold(SessionPlacedItem placed)
    {
        if (_hero is null) return RejectItem(GameSessionFailure.GoldUnavailable);
        if (!_inventory.Piles.TryGetValue(placed.Entity, out var coins)) return RejectItem(GameSessionFailure.ItemNotAvailable);
        // The destroyed item keeps a durability tombstone, so the record budget has to hold it as the other destroyers check.
        if ((long)_inventory.Gold + coins > int.MaxValue ||
            !_durability.Records.ContainsKey(placed.Entity) && _durability.Count >= _limits.MaxDurabilityRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        // ARC-WORLD-1132: a ground pile is picked up through the insert path itself (0x4617F0 -> 0x461810 -> check 0x466510), not through the gold transfer: a
        // hero that holds a pile takes the coins into it (JP8, no room needed), one that holds none needs a free grid place for the pile, and without it the
        // insert is refused (code 2) and the pile stays on the ground untouched (junk pile and decay timer kept).
        if (HeroGoldNeedsGround()) return RejectItem(GameSessionFailure.InsertRefused, SessionInsertVerdict.NoRoom);
        DestroyObject(placed.Entity);
        _inventory.Gold += coins;
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, placed.Entity, null, new(_identity, _revision));
    }

    /// <summary>
    /// ARC-WORLD-059: places one of the hero's items (its kit, a taken or a made item) on the ground of the actor's map at
    /// <paramref name="cell"/>: a worn item leaves its slot, the item leaves its list and joins the placed items, and stays taken.
    /// One revision. The caller checked the item and the cell. ARC-COMBAT-017: a thrown item is laid down without the drop's decay
    /// (<paramref name="decays"/> false: the throw's plain placement 0x4415C0 schedules none, ledger ID4).
    /// </summary>
    internal void PlaceHeroItem(string entity, Arcanum.Simulation.Movement.CellCoord cell, bool decays = true)
    {
        SessionPlacedItem placed;
        if (_inventory.Hero.KitItem(entity) is { } kit)
        {
            _inventory.Hero.Remove(entity);
            placed = new(entity, kit.Kind, SessionPlacedSource.Kit, null, _actor.Map, cell);
        }
        else if (_inventory.Hero.PcItem(entity) is { } pc)
        {
            _inventory.Hero.Remove(entity);
            placed = new(entity, pc.Kind, SessionPlacedSource.Pc, pc.Origin, _actor.Map, cell);
        }
        else if (_inventory.Hero.MadeItem(entity) is { } made)
        {
            _inventory.Hero.Remove(entity);
            placed = new(entity, made.Kind, SessionPlacedSource.Made, null, _actor.Map, cell, made.Complexity);
        }
        else throw new InvalidOperationException("PLACED_ITEM_NOT_HELD");
        if (_equipment.SlotOf(entity) is { } slot) _equipment.Worn.Remove(slot);
        _inventory.Hero.AddPlaced(placed);
        // ARC-WORLD-063: the drop's placement may put it into a junk pile; ARC-WORLD-062: every drop on the ground then schedules the
        // item's decay (ledger ID4). A thrown item's plain placement does neither.
        if (decays)
        {
            SettleDrop(entity, placed.Map, cell);
            ScheduleDecay(entity, placed.Map);
        }
        Revise();
    }

    /// <summary>ARC-WORLD-059: the hero's items the session placed on the ground, on every map, in placing order.</summary>
    public IReadOnlyList<SessionPlacedItem> QueryPlacedItems() { ThrowIfDisposed(); return Array.AsReadOnly(_inventory.Placed.ToArray()); }

    /// <summary>
    /// ARC-SCRIPT-2594 (ledger IV8): the tile the item last lay on after the session dropped it (or a script created it on the ground) and a pickup took it up again, or null when it never did (an item still on the ground reads
    /// its placed cell, <see cref="QueryPlacedItems"/>). In the original a held item keeps this stale location field; an insert-item script's vicinity scans and distance between centre on it. A read of the current state, in no revision.
    /// </summary>
    public Arcanum.Simulation.Movement.CellCoord? QueryItemLastDrop(string entity)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        return _inventory.Hero.LastDrops.TryGetValue(entity, out var cell) ? cell : null;
    }

    /// <summary>
    /// ARC-SCRIPT-2701 (ledger IV8): the tile a map-data item of the hero's map lies loose on now when that is not the tile its map data holds (a spilled container's, where a critical dropped it or a push left it), or null for an item on its own
    /// data tile, held, taken, destroyed, in flight or not on the map's ground. Before its pickup commits this is the item's location field the insert-item run's scans centre on. A read of the current state, in no revision.
    /// </summary>
    public Arcanum.Simulation.Movement.CellCoord? QueryItemLooseCell(string entity)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(entity);
        if (_inventory.Taken.Contains(entity) || _durability.Destroyed.Contains(entity) || ItemInFlight(entity)) return null;
        return _inventory.Seeds.TryGetValue(_actor.Map, out var seed) && seed.Items.TryGetValue(entity, out var row) && LooseCell(_actor.Map, seed, entity) is { } cell && cell != row.Cell ? cell : null;
    }

    // The insertion (0x466640): since ARC-WORLD-066 its merge of ammunition into a held stack of the same prototype. ARC-SCRIPT-041:
    // the item events of the two transfers in the original's order (ledger IE1–IE4): from the ground (0x461810) the item's get
    // script, which can cancel, then the insert check, then the insertion's insert-item script; from a holder (0x461CA0) the
    // recipient's transfer script with the holder as triggerer and the item as extra object, which can cancel, then the insert
    // check, the removal's remove-item script (0x467860, the holder as triggerer) and the insert-item script.
    [Arcanum.Simulation.OriginalFunction(0x466640, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    [Arcanum.Simulation.OriginalFunction(0x466A00, Arcanum.Simulation.OriginalFunctionScope.Partial)]
    private InventoryMutationResult Take(InventoryDomain.Seed seed, SessionInventoryItem item, string? holder, SessionInsertCheck insertCheck,
        ISessionItemScriptHost? scripts, SessionMapId? seedMap = null, bool unwield = false, bool toFeet = false, SessionNpcWieldScripts? npcWearer = null)
    {
        var result = TakeMove(seed, item, holder, insertCheck, scripts, seedMap, unwield, toFeet, npcWearer, out var gate);
        // ARC-SCRIPT-4396 (IE1): a gate script that ran at its line keeps its effects when the move is refused after it.
        return gate is not null && result.Disposition == GameSessionDisposition.Rejected ? GateKept(gate, result) : result;
    }

    private InventoryMutationResult TakeMove(InventoryDomain.Seed seed, SessionInventoryItem item, string? holder, SessionInsertCheck insertCheck,
        ISessionItemScriptHost? scripts, SessionMapId? seedMap, bool unwield, bool toFeet, SessionNpcWieldScripts? npcWearer, out ItemScriptRuns? gateAtLine)
    {
        gateAtLine = null;
        // ARC-DEV-087 (MIG6e): the map whose seed lists the item; it is the actor's unless the holder is another map's NPC (a carried companion).
        var origin = seedMap ?? _actor.Map;
        var parented = holder is not null;
        // ARC-SCRIPT-4002: a script-made item's row holds no script point; its prototype's (or a run's) get, insert-item and remove-item scripts run on this move too.
        var facts = WithMoveScripts(item.Entity, item.Facts, scripts);
        item = item with { Facts = facts };
        // ARC-WORLD-1283 (NT2, VP5, VPG2): a transfer from a holder (0x461CA0) runs the item's remove check (0x466DA0) after the recipient's transfer script and before
        // the insert check: the no-drop flag refuses it (worn or not), with message 111 for the PC. Only the dialog's negative IN goes on, to the PC's feet.
        var noDrop = parented && HolderItemNoDrop(seed, item);
        if (noDrop && scripts is null && !toFeet) return NoDropRefusal();
        // ARC-WORLD-123: a key item goes onto the key ring the hero holds (the insertion's last step, 0x466A00, ledger KY2); no other key is modelled.
        var folds = facts.Kind.Type == SessionItemType.Key && HeroHoldsKeyRing;
        if (!folds && !InventoryDomain.Admitted(facts.Kind.Type)) return RejectItem(GameSessionFailure.ItemTypeUnsupported);
        if (folds && (facts.KeyId is not { } keyNumber || !SessionStoryLimits.IsKey(keyNumber))) return RejectItem(GameSessionFailure.InvalidItem);
        if (folds && _story.HeroKeys.Count >= SessionStoryLimits.MaxKeys) return RejectItem(GameSessionFailure.KeyRingFull);
        // ARC-DEV-202 (B03): the removal 0x466E00 → 0x467860 of a looted body's item takes a worn one off its slot (wield-off event 25, then
        // remove-item 28; PI2, NT3); the transfer 0x461CA0 and Take all (0x579770) test no worn state. The loot and the dialog's negative IN (ARC-SCRIPT-1987, `unwield`) take worn
        // items; the other paths of a parented move keep refusing them.
        var worn = parented && facts.Worn;
        if (worn && !unwield) return RejectItem(GameSessionFailure.WornItemUnsupported);
        if (worn)
        {
            // The unwield leaves the item at no location (-1), so the insert check and the hero's list see an unworn item.
            facts = WithWieldScripts(item.Entity, facts with { InventoryLocation = -1 }, scripts);
            item = item with { Facts = facts };
        }
        var wieldOff = worn && facts.HasScript(SessionScriptPoint.WieldOff);
        // The item's own points on this path; the session runs them only through a host.
        var own = parented ? SessionScriptPoint.RemoveItem : SessionScriptPoint.Get;
        if (scripts is null && (facts.HasScript(own) || facts.HasScript(SessionScriptPoint.InsertItem) || wieldOff)) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        // ARC-DEV-087 (MIG6e): the script host answers for the shown map's rows (every script object of a run stands on it), so the remove-item,
        // get and insert-item scripts of an item whose row is another map's seed row are not run: such a move is refused, never moved with a
        // script skipped. (The gate of a move from a holder is the PC's transfer script, not the holder's, so a holder's own scripts do not matter.)
        if (origin != _actor.Map && seed.Items.ContainsKey(item.Entity) && (facts.HasScript(own) || facts.HasScript(SessionScriptPoint.InsertItem) || wieldOff) && !ReadsCarriedRow(item.Entity, scripts))
            return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        // ARC-SCRIPT-4018 (IV96): the wield-off script of a worn item the hero gave runs from its own row; one the host reads nothing of here refuses the take whole, as its wield-on run is refused.
        if (wieldOff && RowUnread(item.Entity, _actor.Map, scripts)) return RejectItem(GameSessionFailure.ItemScriptUnsupported);
        // ARC-WORLD-066: ammunition merges into the hero's stack of the same prototype (its units added, the item deleted, 0x466640),
        // else enters the list as a new stack. The sum must fit 32 bits (the original wraps: crash class, refused in both settings).
        SessionAmmoRecord? ammo = null, into = null;
        if (facts.Kind.Type == SessionItemType.Ammo)
        {
            if (AmmoOf(item.Entity, facts) is not { } brought) return RejectItem(GameSessionFailure.InvalidItem);
            ammo = brought;
            into = HeroStackOfPrototype(facts.Kind.Prototype);
            if (into is { } target)
            {
                if ((long)target.Units + brought.Units > int.MaxValue) return RejectItem(GameSessionFailure.BudgetExceeded);
                if (!_durability.Records.ContainsKey(item.Entity) && _durability.Count >= _limits.MaxDurabilityRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
            }
            else if (!_inventory.Ammo.ContainsKey(item.Entity) && AmmoRecordCount >= _limits.MaxAmmoRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
        }
        // A folded key takes no place in the list, but its deletion is a durability record like an ammunition stack's.
        if (folds && !_durability.Records.ContainsKey(item.Entity) && _durability.Count >= _limits.MaxDurabilityRecords) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (into is null && !folds && _inventory.Held >= _limits.MaxPcItems) return RejectItem(GameSessionFailure.BudgetExceeded);
        if (_revision == long.MaxValue) return RejectItem(GameSessionFailure.RevisionExhausted);
        var (revision, map, flagVersion) = (_revision, _actor.Map, _flags.Version);
        // ARC-WORLD-055: a made item comes from the NPC that holds it (and is in Taken while it does), any other from a seed.
        var npc = _inventory.NpcOf(item.Entity);
        bool Stale() => _revision != revision || _actor.Map != map || _flags.Version != flagVersion || !_inventory.Seeds.TryGetValue(origin, out var current) ||
            !ReferenceEquals(current, seed) || (npc is null ? _inventory.Taken.Contains(item.Entity) : _inventory.NpcOf(item.Entity) != npc);

        // ARC-MAGIC-1743 (IE3, IE5, IE6): the wearer of a looted worn item's wield-off run is its NPC when the host gives its context (its effect list the run changes, its stats the run reads); the NPC is then the
        // triggerer of the gate, wield-off and remove-item runs (the insert-item run keeps the hero as the triggerer). Without the context the run is the hero-wearer run of before.
        var wearer = worn && wieldOff && npcWearer is not null && holder is not null && KnownNpc(holder) ? new NpcWearer(holder, npcWearer.Target, NpcStatsOverSheet(holder, npcWearer.Stored)) : null;
        // ARC-SCRIPT-4396, ARC-SCRIPT-4628 (ledger IAT22; 0x461CA0): the gate runs at its line and the move is made before its scripts, the looted NPC's wield-off run included; a dry run runs none of them (ARC-SCRIPT-4094).
        var atLine = !_transferDryRun && scripts is not null;
        if (atLine && _revision >= long.MaxValue - TransferMoveRevisions) return RejectItem(GameSessionFailure.RevisionExhausted);
        // ARC-SCRIPT-4094 (IAT50): the plan runs no gate (the hero's transfer script, the item's get script), so what the move checks after it is the move's to answer.
        if (_transferDryRun && scripts is not null && (parented ? scripts.Slot(new(map.RuntimeMap, SessionEventKinds.PlayerEntity), SessionScriptPoint.Transfer) is not null : facts.HasScript(SessionScriptPoint.Get)))
            return new(GameSessionDisposition.NoChange, GameSessionFailure.None, null, null, Version);
        var runs = !atLine ? null : new ItemScriptRuns(this, scripts!, map.RuntimeMap, new Dictionary<string, int>(StringComparer.Ordinal) { [item.Entity] = facts.Complexity }, wearer);
        gateAtLine = runs;
        if (runs is not null && wearer is not null) runs.NpcTriggerer = true;
        if (runs is not null)
        {
            // The gate: the item's get script, or the recipient's transfer script (the PC's slot is the host's to answer). The
            // original consults neither the insert check nor the item's other scripts after skip default.
            var gatePoint = parented ? SessionScriptPoint.Transfer : SessionScriptPoint.Get;
            var gate = parented
                ? runs.Run(SessionScriptPoint.Transfer, SessionEventKinds.PlayerEntity, holder!, item.Entity)
                : facts.HasScript(SessionScriptPoint.Get) ? runs.Run(SessionScriptPoint.Get, item.Entity, SessionEventKinds.PlayerEntity, null) : null;
            ThrowIfDisposed();
            if (runs.Failure != GameSessionFailure.None) return RejectItem(runs.Failure) with { Scripts = runs.Runs };
            // The gate's lines changed the session: what the later checks compare against starts from here. A gate that took the item away, changed the stack it merges into or moved the hero ends the move.
            (revision, flagVersion) = (_revision, _flags.Version);
            if (Stale() || _durability.Destroyed.Contains(item.Entity) || StackChanged(into)) return RejectItem(GameSessionFailure.StaleVersion) with { Scripts = runs.Runs };
            if (gate?.Outcome == ScrOutcome.SkipDefault) return Declined(gatePoint, runs);
        }
        if (noDrop && !toFeet) return NoDropRefusal(runs?.Runs);
        // ARC-WORLD-069: the Technophobia refusal between the host's weight and room answers (0x466510).
        // ARC-WORLD-085: the weight is the session's for an item it can weigh (its seed facts or the row it keeps).
        // ARC-WORLD-123: a key going onto the ring the hero holds skips the weight and the room (slot 0, 0x466510); the background still applies.
        // ARC-DEV-333 (B48): and the room: a take needs a free grid place for the item (code 2, WE4) unless the ammunition joins a held stack; a refused item stays where it was.
        // ARC-WORLD-1283: a dialog IN -name whose item the remove check refused never reaches the insert check (0x461CA0 returns first): the item is laid at the PC's feet.
        var verdict = noDrop ? SessionInsertVerdict.Accepted : folds ? HeroInsertVerdict(SessionInsertVerdict.Accepted, facts.Complexity)
            : HeroInsertVerdict(insertCheck(item), facts.Complexity, Incoming(item.Entity, facts), room: HeroTakeRoom(item.Entity, into is not null));
        SessionInsertVerdict? shown = noDrop ? null : verdict;
        ThrowIfDisposed();
        if (Stale()) return RejectItem(GameSessionFailure.StaleVersion, shown) with { Scripts = runs?.Runs ?? [] };
        // Any answer but Accepted refuses, an undefined one included. Session policy: a refused transfer changes nothing, so a
        // gate script's writes are dropped with it (the original keeps them; census: no installed item or PC carries such a script).
        var refused = noDrop || verdict != SessionInsertVerdict.Accepted;
        if (refused && !toFeet) return RejectItem(GameSessionFailure.InsertRefused, verdict) with { Scripts = runs?.Runs ?? [] };
        if (refused)
        {
            // ARC-WORLD-1131 (0x415BA0 case 9, n < 0): the transfer did not end with the PC, so the item is taken out of the NPC's list (0x466E00, its remove-item script)
            // and laid on the PC's tile (0x466E50: a junk pile or a new one, then the decay timer). The insertion never happened: no ring, no stack merge, no insert-item script.
            if (!DropCellFits(_actor.Cell)) return RejectItem(GameSessionFailure.DropTileUnfit, shown) with { Scripts = runs?.Runs ?? [] };
            (folds, into) = (false, null);
            if (_inventory.Held >= _limits.MaxPcItems) return RejectItem(GameSessionFailure.BudgetExceeded, shown) with { Scripts = runs?.Runs ?? [] };
            if (ammo is not null && !_inventory.Ammo.ContainsKey(item.Entity) && AmmoRecordCount >= _limits.MaxAmmoRecords)
                return RejectItem(GameSessionFailure.BudgetExceeded, shown) with { Scripts = runs?.Runs ?? [] };
        }

        void Move(bool destroy)
        {
            if (folds)
            {
                // The key number goes to the end of the ring's list and the key item is destroyed (0x466A00 → 0x466A50, ledger LB20).
                if (destroy) DestroyObject(item.Entity);
                _story.HeroKeys.Add(facts.KeyId!.Value);
            }
            else if (into is { } stack)
            {
                // The inserted stack's units join the held one and the inserted item is deleted (from the NPC's added items too).
                if (destroy) DestroyObject(item.Entity);
                _inventory.Ammo[stack.Entity] = stack with { Units = stack.Units + ammo!.Value.Units };
            }
            else if (npc is not null)
            {
                // A made item keeps its entity and kind: it leaves the NPC's added items and joins the hero's made items; ARC-WORLD-071: a kit
                // or taken item the hero gave the NPC returns to the list it came from.
                _inventory.RemoveFromNpc(item.Entity);
                _inventory.ReturnGiven(item.Entity, facts.Kind, facts.Complexity);
            }
            else
            {
                // ARC-SCRIPT-2701 (IV8): a map-data item that lay loose on another tile than its data holds (an NPC's critical drop, a spill, a throw's landing, a push) keeps that tile as its location field.
                if (seed.Items.TryGetValue(item.Entity, out var seeded) && LooseCell(origin, seed, item.Entity) is { } lying && lying != seeded.Cell) _inventory.Hero.NoteLastDrop(item.Entity, lying);
                _inventory.Add(new SessionPcItem(item.Entity, origin, facts.Kind));
                // ARC-WORLD-085: the item keeps its seed's weight facts wherever it goes.
                _inventory.SetWeight(item.Entity, facts.WeightFacts);
            }
            if (into is null && ammo is { } added) _inventory.Ammo[item.Entity] = added;
            // ARC-WORLD-1284 (VPG1): the removal 0x467860 sets NPC flag 0x40 on the giver, a merge of the item into the hero's stack included (the removal comes first).
            if (holder is not null && KnownNpc(holder)) MarkCheckWield(holder);
        }
        if (atLine)
        {
            // The original's order (0x461CA0: the removal 0x467860 or the ground, then the insertion 0x466640): the move is made, then wield off 25 (a worn item), remove item 28 (from a holder) and insert item 21 run at their lines.
            // A merge into a stack and a key's fold destroy the incoming item after its scripts. A refused insertion laid at the feet (IN, toFeet) never reaches the insert-item script.
            Move(false);
            if (refused) PlaceHeroItem(item.Entity, _actor.Cell);
            else Revise();
            var moved = _revision;
            ScrRunResult? lineInsert = null;
            if (wieldOff) runs!.Run(SessionScriptPoint.WieldOff, item.Entity, holder!, null);
            if (runs!.Failure == GameSessionFailure.None && parented && facts.HasScript(SessionScriptPoint.RemoveItem) && !_durability.Destroyed.Contains(item.Entity)) runs.Run(SessionScriptPoint.RemoveItem, item.Entity, holder!, null);
            if (wearer is not null) runs.NpcTriggerer = false;
            if (runs.Failure == GameSessionFailure.None && !refused && facts.HasScript(SessionScriptPoint.InsertItem) && !_durability.Destroyed.Contains(item.Entity))
                lineInsert = runs.Run(SessionScriptPoint.InsertItem, item.Entity, SessionEventKinds.PlayerEntity, null);
            ThrowIfDisposed();
            if ((folds || into is not null) && !_durability.Destroyed.Contains(item.Entity)) DestroyObject(item.Entity);
            var ended = AtLineEnded(runs, item.Entity, shown, lineInsert, moved);
            return noDrop ? ended with { PcMessage = NoDropMessage } : ended;
        }
        if (_transferDryRun) return new(GameSessionDisposition.NoChange, GameSessionFailure.None, item.Entity, shown, Version);
        Move(true);
        if (refused) PlaceHeroItem(item.Entity, _actor.Cell);
        else Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, item.Entity, shown, new(_identity, _revision))
            { PcMessage = noDrop ? NoDropMessage : null };
    }

    /// <summary>ARC-MAGIC-022: the pickup executor (0x4CBAA0, IU10) through <paramref name="triggers"/> for an item that entered the hero's
    /// list (not for an ammunition item merged into a stack: it is deleted, and the original returns before the pickup).</summary>
    private InventoryMutationResult PickedUp(InventoryMutationResult result, ISessionItemTriggers? triggers)
    {
        // ARC-WORLD-1131: an item the insert check refused was laid on the ground, not inserted: no pickup.
        if (triggers is null || result.Disposition != GameSessionDisposition.Changed || result.Item is not { } item || _durability.Destroyed.Contains(item) ||
            result.Verdict is not null and not SessionInsertVerdict.Accepted || result.PcMessage is not null)
            return result;
        return result with { ItemSpells = [triggers.Fire(Arcanum.Simulation.Magic.ItemSpellTriggerRules.Pickup, item, SessionSpellCaster.Hero)], Version = Version };
    }

    private InventoryMutationResult RejectItem(GameSessionFailure failure, SessionInsertVerdict? verdict = null) =>
        new(GameSessionDisposition.Rejected, failure, null, verdict, new(_identity, _revision));

    // The hero is rebuilt from its saved fields under the same checks as a new one.
    private static GameSessionFailure ImportHero(SessionHeroState? saved, out HeroDomain? hero)
    {
        hero = null;
        if (saved is null) return GameSessionFailure.None;
        hero = HeroDomain.Build(saved.Prototype, saved.Race, saved.Gender, saved.Stats, saved.Level, saved.UnspentPoints, saved.Alignment,
            saved.RaceEffect, saved.GenderEffect, saved.Experience, saved.Advancement, saved.InnateSkills, saved.Fate, saved.Background,
            saved.BackgroundDescription, saved.PlayerName, saved.Portrait, saved.Resistances, saved.Age, saved.ItemStolen);
        return hero is null ? GameSessionFailure.InvalidHero : GameSessionFailure.None;
    }

    // The PC's items keep their saved order; each must be one the session can produce: a kit item, which only a hero has,
    // named kit:1, kit:2, … in order (no transfer removes items yet), and an admitted type taken from a valid map. Gold,
    // too, only comes with a hero.
    private static GameSessionFailure ImportInventory(SessionInventoryState saved, bool hero, GameSessionLimits limits, IReadOnlySet<string> destroyed,
        out InventoryDomain inventory)
    {
        inventory = new();
        if (saved.Gold < 0 || (saved.Gold > 0 && !hero) || (saved.Kit.Count > 0 && !hero)) return GameSessionFailure.InvalidSnapshot;
        inventory.Gold = saved.Gold;
        // ARC-WORLD-081: the items scripts created on the ground have a budget of their own.
        var created = saved.Placed.Count(item => item?.Source == SessionPlacedSource.Created);
        if (saved.Kit.Count + saved.Pc.Count + saved.Made.Count + saved.Placed.Count - created > limits.MaxPcItems || created > limits.MaxCreatedItems)
            return GameSessionFailure.BudgetExceeded;
        // Kit items are kit:1, kit:2, … in order; a deleted one (ARC-WORLD-053) or one placed on the ground (ARC-WORLD-059) leaves
        // its number out.
        // ARC-WORLD-071: a kit item the hero gave an NPC leaves its number out too.
        var placedKit = saved.Placed.Where(item => item?.Source == SessionPlacedSource.Kit).Select(item => item.Entity)
            .Concat(saved.Given.Where(item => item.Origin is null && HeroDomain.KitNumber(item.Entity) is not null).Select(item => item.Entity))
            .ToHashSet(StringComparer.Ordinal);
        var next = 0;
        foreach (var item in saved.Kit)
        {
            if (!Enum.IsDefined(item.Kind.Type) || !InventoryDomain.KitAdmitted(item.Kind.Type)) return GameSessionFailure.InvalidItem;
            while (next < limits.MaxPcItems + destroyed.Count + placedKit.Count &&
                (destroyed.Contains(HeroDomain.KitEntity(next)) || placedKit.Contains(HeroDomain.KitEntity(next)))) next++;
            if (item.Entity != HeroDomain.KitEntity(next++)) return GameSessionFailure.InvalidSnapshot;
            inventory.Add(item);
        }
        foreach (var item in saved.Pc)
        {
            if (!SessionValidation.Entity(item.Entity) || !SessionValidation.Map(item.Origin) || !Enum.IsDefined(item.Kind.Type) ||
                !InventoryDomain.Admitted(item.Kind.Type)) return GameSessionFailure.InvalidItem;
            if (inventory.Taken.Contains(item.Entity) || destroyed.Contains(item.Entity) ||
                item.Entity.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal)) return GameSessionFailure.InvalidSnapshot;
            inventory.Add(item);
        }
        // Made items (ARC-TECHNOLOGY-004): made:n, an admitted type, not deleted, each once. Since ARC-WORLD-055 the PC can take a made
        // item from an NPC (with or without a hero), so the list keeps entry order, not number order.
        foreach (var item in saved.Made)
        {
            if (!Enum.IsDefined(item.Kind.Type) || !InventoryDomain.Admitted(item.Kind.Type)) return GameSessionFailure.InvalidItem;
            if (SessionMadeItem.Number(item.Entity) is null || destroyed.Contains(item.Entity) || inventory.Taken.Contains(item.Entity))
                return GameSessionFailure.InvalidSnapshot;
            inventory.Add(item);
        }
        // ARC-WORLD-071: the given items by entity: a kit item only with a hero and within the kit's numbers (checked below), a taken item
        // with a valid origin map; the gold piles by entity, 1 or more coins, not deleted.
        if (saved.Given.Count > limits.MaxNpcItems || saved.Piles.Count > limits.MaxGoldRecords) return GameSessionFailure.BudgetExceeded;
        string? lastGiven = null;
        foreach (var item in saved.Given)
        {
            if (!SessionValidation.Entity(item.Entity) || lastGiven is not null && string.CompareOrdinal(lastGiven, item.Entity) >= 0 || destroyed.Contains(item.Entity))
                return GameSessionFailure.InvalidSnapshot;
            lastGiven = item.Entity;
            var fits = item.Origin is { } origin
                ? SessionValidation.Map(origin) && HeroDomain.KitNumber(item.Entity) is null && !item.Entity.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal)
                : hero && HeroDomain.KitNumber(item.Entity) is not null;
            if (!fits) return GameSessionFailure.InvalidSnapshot;
            inventory.Hero.SetGiven(item);
        }
        string? lastPile = null;
        foreach (var pile in saved.Piles)
        {
            // A move that empties a pile destroys it, so a tracked pile holds a coin or more.
            if (!SessionValidation.Entity(pile.Entity) || lastPile is not null && string.CompareOrdinal(lastPile, pile.Entity) >= 0 || pile.Quantity < 1 ||
                destroyed.Contains(pile.Entity)) return GameSessionFailure.InvalidSnapshot;
            lastPile = pile.Entity;
            inventory.Piles[pile.Entity] = pile.Quantity;
        }
        // ARC-WORLD-055: the made items added to NPCs, by NPC entity in ordinal order, each list non-empty and within one list's bound;
        // the same item rules as the hero's made items, and no item held twice. ARC-WORLD-071: an entry may also be a given item (its
        // record above) or a made gold pile (with its pile record).
        if (saved.Npcs.Sum(npc => (long)(npc.Items?.Count ?? 0)) > limits.MaxNpcItems) return GameSessionFailure.BudgetExceeded;
        string? previous = null;
        foreach (var npc in saved.Npcs)
        {
            if (npc?.Items is null || !SessionValidation.Entity(npc.Npc) || npc.Npc.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal) ||
                npc.Items.Count is 0 or > SessionMapInventorySeed.MaxListLength || previous is not null && string.CompareOrdinal(previous, npc.Npc) >= 0)
                return GameSessionFailure.InvalidSnapshot;
            previous = npc.Npc;
            // ARC-WORLD-090: a container's list (a barter window's sales).
            foreach (var item in npc.Items)
            {
                // A gold item is only a made pile with its record.
                var pile = item.Kind.Type == SessionItemType.Gold && inventory.Piles.ContainsKey(item.Entity);
                if (!Enum.IsDefined(item.Kind.Type) || !InventoryDomain.Admitted(item.Kind.Type) && !pile) return GameSessionFailure.InvalidItem;
                var given = inventory.Hero.IsGiven(item.Entity);
                // ARC-WORLD-083: only a made item keeps a complexity of its own (a given item's seed answers; a pile has none).
                if ((SessionMadeItem.Number(item.Entity) is null) != given || pile && given || (given || pile) && item.Complexity != 0 ||
                    given && !InventoryDomain.KitAdmitted(item.Kind.Type) && HeroDomain.KitNumber(item.Entity) is not null ||
                    destroyed.Contains(item.Entity) || inventory.Taken.Contains(item.Entity))
                    return GameSessionFailure.InvalidSnapshot;
                if (npc.Container) inventory.AddToContainer(npc.Npc, item); else inventory.AddToNpc(npc.Npc, item);
                inventory.Taken.Add(item.Entity);
            }
        }
        // ARC-WORLD-059: the hero's items placed on the ground: a kit item only with a hero, a taken item with its origin map, a made
        // item by its number; a valid map and cell; not deleted and listed once in the whole inventory. Each stays taken.
        // A placed kit item's number lies within the kit's numbers (the kit, its placed and its deleted items together).
        var kitNumbers = saved.Kit.Count + placedKit.Count + destroyed.Count(entity => HeroDomain.KitNumber(entity) is not null);
        foreach (var item in saved.Placed)
        {
            // Only the hero's drops place an item; ARC-WORLD-081: a script creates an item with or without a hero.
            if (!hero && item?.Source != SessionPlacedSource.Created) return GameSessionFailure.InvalidSnapshot;
            // ARC-UI-091: a gold pile the hero dropped is a made item with a coin record.
            var droppedGold = item?.Kind.Type == SessionItemType.Gold && item.Source == SessionPlacedSource.Made && inventory.Piles.ContainsKey(item.Entity);
            // ARC-WORLD-5752 (owner decision 2026-12-25): a key of a map's data lies on another map where the body of its holder decayed; its origin is checked below.
            var mapKey = item is { Kind.Type: SessionItemType.Key, Source: SessionPlacedSource.Pc };
            if (item is null || !SessionValidation.Entity(item.Entity) || !Enum.IsDefined(item.Source) || !Enum.IsDefined(item.Kind.Type) ||
                !InventoryDomain.Admitted(item.Kind.Type) && !droppedGold && !mapKey) return GameSessionFailure.InvalidItem;
            var sourceFits = item.Source switch
            {
                SessionPlacedSource.Kit => HeroDomain.KitNumber(item.Entity) is { } number && number <= kitNumbers && item.Origin is null,
                SessionPlacedSource.Made or SessionPlacedSource.Created => SessionMadeItem.Number(item.Entity) is not null && item.Origin is null &&
                    (item.Source == SessionPlacedSource.Made || InventoryDomain.KitAdmitted(item.Kind.Type)),
                _ => item.Origin is { } origin && SessionValidation.Map(origin) && HeroDomain.KitNumber(item.Entity) is null &&
                    !item.Entity.StartsWith(SessionMadeItem.Prefix, StringComparison.Ordinal),
            };
            if (!sourceFits || !SessionValidation.Map(item.Map) || !DropCellFits(item.Cell) || destroyed.Contains(item.Entity) ||
                inventory.Taken.Contains(item.Entity)) return GameSessionFailure.InvalidSnapshot;
            inventory.Hero.AddPlaced(item);
            inventory.Taken.Add(item.Entity);
        }
        // ARC-SCRIPT-2594 (IV8): a last-drop tile names an item that exists, is off the ground now and is held by the hero or an NPC (or still taken), within the bound.
        if (saved.LastDrops.Count > HeroLists.MaxLastDrops) return GameSessionFailure.BudgetExceeded;
        foreach (var drop in saved.LastDrops)
        {
            if (!SessionValidation.Entity(drop.Entity) || !DropCellFits(drop.Cell) || destroyed.Contains(drop.Entity) || inventory.PlacedItem(drop.Entity) is not null ||
                inventory.Hero.PlaceOf(drop.Entity) is null && inventory.NpcOf(drop.Entity) is null && !inventory.Taken.Contains(drop.Entity)) return GameSessionFailure.InvalidSnapshot;
            if (!inventory.Hero.RestoreLastDrop(drop.Entity, drop.Cell)) return GameSessionFailure.InvalidSnapshot;
        }
        // ARC-WORLD-071: every given item is in an NPC's list, and a given kit item lies within the kit's numbers; a pile record names no
        // item of the hero's (a seed pile, or a made pile in an NPC's list).
        foreach (var item in inventory.Hero.GivenAll)
            if (inventory.NpcOf(item.Entity) is null || item.Origin is null && HeroDomain.KitNumber(item.Entity) > kitNumbers) return GameSessionFailure.InvalidSnapshot;
        foreach (var entity in inventory.Piles.Keys)
        {
            // ARC-UI-091: a pile may lie on the ground, a gold item the hero dropped.
            if (inventory.PlacedItem(entity) is { } lying)
            {
                if (lying.Kind.Type != SessionItemType.Gold || lying.Source != SessionPlacedSource.Made) return GameSessionFailure.InvalidSnapshot;
                continue;
            }
            if (SessionMadeItem.Number(entity) is not null && inventory.NpcOf(entity) is null || inventory.Hero.InPack(entity) ||
                inventory.NpcOf(entity) is { } holder && inventory.AddedTo(holder).First(item => item.Entity == entity).Kind.Type != SessionItemType.Gold)
                return GameSessionFailure.InvalidSnapshot;
        }
        // A deleted item is hidden from every seed, from pickup and from loot, like a taken one.
        foreach (var entity in destroyed) inventory.Taken.Add(entity);
        // ARC-WORLD-090: the identified items by entity in ordinal order, within the bound, none deleted.
        if (saved.Identified.Count > SessionInventoryState.MaxIdentified) return GameSessionFailure.BudgetExceeded;
        string? lastIdentified = null;
        foreach (var entity in saved.Identified)
        {
            if (!SessionValidation.Entity(entity) || lastIdentified is not null && string.CompareOrdinal(lastIdentified, entity) >= 0 || destroyed.Contains(entity))
                return GameSessionFailure.InvalidSnapshot;
            lastIdentified = entity;
            inventory.Identified.Add(entity);
        }
        // ARC-SCRIPT-1279: the item fields by entity in ordinal order, within the bound, none empty, none of a deleted item.
        if (saved.ItemFields.Count > SessionInventoryState.MaxItemFields) return GameSessionFailure.BudgetExceeded;
        string? lastFielded = null;
        foreach (var row in saved.ItemFields)
        {
            if (row is null || !SessionValidation.Entity(row.Entity) || row.Writes.IsEmpty || lastFielded is not null && string.CompareOrdinal(lastFielded, row.Entity) >= 0 || destroyed.Contains(row.Entity))
                return GameSessionFailure.InvalidSnapshot;
            lastFielded = row.Entity;
            inventory.ItemFields.Add(row.Entity, row.Writes);
        }
        // ARC-RES-1441 (schema 95): the arranged slots of seed holders by holder entity in ordinal order, within the bound, none empty: a holder (a container or an NPC of a map),
        // its items in strictly ascending ordinal order, none deleted, each in a cell of the largest grid.
        if (saved.HolderSlots.Count > SessionInventoryState.MaxHolderSlots) return GameSessionFailure.BudgetExceeded;
        string? lastArranged = null;
        foreach (var row in saved.HolderSlots)
        {
            if (row?.Slots is null || row.Slots.Count == 0 || row.Slots.Count > InventoryGridRules.Columns * InventoryGridRules.ContainerRows || !SessionEventKinds.RestockHolder(row.Holder) ||
                lastArranged is not null && string.CompareOrdinal(lastArranged, row.Holder) >= 0) return GameSessionFailure.InvalidSnapshot;
            lastArranged = row.Holder;
            var slots = new SortedDictionary<string, int>(StringComparer.Ordinal);
            string? lastItem = null;
            foreach (var slot in row.Slots)
            {
                if (!SessionValidation.Entity(slot.Item) || slot.Slot is < 0 or >= InventoryGridRules.Columns * InventoryGridRules.ContainerRows || destroyed.Contains(slot.Item) ||
                    lastItem is not null && string.CompareOrdinal(lastItem, slot.Item) >= 0) return GameSessionFailure.InvalidSnapshot;
                lastItem = slot.Item;
                slots.Add(slot.Item, slot.Slot);
            }
            inventory.HolderSlots.Add(row.Holder, slots);
        }
        // ARC-WORLD-094: the highest discarded made number.
        if (saved.LastDiscardedMade < 0) return GameSessionFailure.InvalidSnapshot;
        inventory.LastDiscardedMade = saved.LastDiscardedMade;
        // ARC-WORLD-100: the generated-once containers by map and then entity in ordinal order, within the bound.
        if (saved.Generated.Count > SessionInventoryState.MaxGenerated) return GameSessionFailure.BudgetExceeded;
        SessionGeneratedContainer? lastGenerated = null;
        foreach (var row in saved.Generated)
        {
            if (row.Map.RuntimeMap < 1 || !SessionEventKinds.RestockHolder(row.Entity) || lastGenerated is { } before &&
                (before.Map.RuntimeMap > row.Map.RuntimeMap || before.Map == row.Map && string.CompareOrdinal(before.Entity, row.Entity) >= 0))
                return GameSessionFailure.InvalidSnapshot;
            lastGenerated = row;
            inventory.Generated.Add(row);
        }
        // ARC-WORLD-103: the dressed NPCs by entity in ordinal order, within the bound: an NPC (an object of a map), its worn items in
        // ascending slots, each item worn once and not deleted.
        if (saved.NpcWorn.Count > SessionInventoryState.MaxNpcWorn) return GameSessionFailure.BudgetExceeded;
        string? lastDressed = null;
        var wornItems = new HashSet<string>(StringComparer.Ordinal);
        foreach (var npc in saved.NpcWorn)
        {
            if (npc?.Worn is null || !SessionEventKinds.RestockHolder(npc.Npc) || lastDressed is not null && string.CompareOrdinal(lastDressed, npc.Npc) >= 0)
                return GameSessionFailure.InvalidSnapshot;
            lastDressed = npc.Npc;
            var record = new SortedDictionary<Arcanum.Simulation.Equipment.EquipmentSlot, string>();
            foreach (var worn in npc.Worn)
                if (!Enum.IsDefined(worn.Slot) || !SessionValidation.Entity(worn.Item) || destroyed.Contains(worn.Item) || !wornItems.Add(worn.Item) ||
                    !record.TryAdd(worn.Slot, worn.Item) || record.Keys.Last() != worn.Slot) return GameSessionFailure.InvalidSnapshot;
            inventory.NpcWorn.Add(npc.Npc, record);
        }
        // ARC-RENDER-4176: the NPCs whose body art the hooks wrote name a holder, in ascending order, within the dressed NPCs' bound.
        if (saved.NpcBodyArt.Count > SessionInventoryState.MaxNpcWorn) return GameSessionFailure.BudgetExceeded;
        string? lastBodyArt = null;
        foreach (var npc in saved.NpcBodyArt)
        {
            // The session marks only an NPC it holds a worn record for (the record can be empty), so a mark without one is no save of this session.
            if (!SessionEventKinds.RestockHolder(npc) || !inventory.NpcWorn.ContainsKey(npc) || lastBodyArt is not null && string.CompareOrdinal(lastBodyArt, npc) >= 0) return GameSessionFailure.InvalidSnapshot;
            lastBodyArt = npc;
            inventory.NpcBodyArt.Add(npc);
        }
        // ARC-SCRIPT-042: the kept item script slots by entity in ordinal order and then by point, within the bound; a slot of an object
        // point (not the dialog-override one) of an item that was not deleted, with a script number 0..99999.
        if (saved.ScriptSlots.Count > SessionItemScripts.MaxStoredSlots) return GameSessionFailure.BudgetExceeded;
        SessionItemScriptSlot? lastSlot = null;
        foreach (var slot in saved.ScriptSlots)
        {
            if (slot is null || !SessionValidation.Entity(slot.Entity) || slot.Point is < 0 or >= ScrPoint.Count || slot.Point == ScrPoint.DialogOverride ||
                slot.Script is < 0 or > Arcanum.Data.Scripts.ScrCatalogue.MaxScriptNumber || destroyed.Contains(slot.Entity) || lastSlot is not null &&
                (string.CompareOrdinal(lastSlot.Entity, slot.Entity) is var order && (order > 0 || order == 0 && lastSlot.Point >= slot.Point)))
                return GameSessionFailure.InvalidSnapshot;
            lastSlot = slot;
            inventory.ScriptSlots[(slot.Entity, slot.Point)] = new(slot.Script, slot.LocalFlags, slot.Counters);
        }
        // ARC-WORLD-066: the ammunition stacks by entity in ordinal order, within the budget, each of a type 0..3 with 0 or more units and
        // not deleted; every ammunition item the hero holds or placed, and every one added to an NPC, has its stack; a stack of the
        // hero's, the NPC store's or a placed item is of an ammunition item.
        if (saved.Ammo.Count > limits.MaxAmmoRecords) return GameSessionFailure.BudgetExceeded;
        string? last = null;
        foreach (var stack in saved.Ammo)
        {
            if (!SessionValidation.Entity(stack.Entity) || last is not null && string.CompareOrdinal(last, stack.Entity) >= 0 ||
                stack.AmmoType is < 0 or >= SessionAmmoRecord.AmmoTypes || stack.Units < 0 || destroyed.Contains(stack.Entity))
                return GameSessionFailure.InvalidSnapshot;
            last = stack.Entity;
            inventory.Ammo[stack.Entity] = stack;
        }
        var tracked = inventory.Pc.Select(item => (item.Entity, item.Kind)).Concat(inventory.Made.Select(item => (item.Entity, item.Kind)))
            .Concat(inventory.Placed.Select(item => (item.Entity, item.Kind)))
            .Concat(inventory.Lists.All.Select(item => (item.Entity, item.Kind)));
        foreach (var (entity, kind) in tracked)
            if ((kind.Type == SessionItemType.Ammo) != inventory.Ammo.ContainsKey(entity)) return GameSessionFailure.InvalidSnapshot;
        // ARC-WORLD-085: the weight rows by entity in ordinal order, each of an object the inventory holds (the hero's, a placed one or
        // one in an NPC's added list) with valid facts and a non-zero weight or adjustment (or, ARC-WORLD-4191, the item traits of a hexed or magickal item).
        string? lastWeight = null;
        foreach (var row in saved.Weights)
        {
            if (!SessionValidation.Entity(row.Entity) || lastWeight is not null && string.CompareOrdinal(lastWeight, row.Entity) >= 0 || !row.Facts.IsValid ||
                row.Facts.Weight == 0 && row.Facts.MagicWeight == 0 && !row.Facts.HasItemTraits || destroyed.Contains(row.Entity) || !inventory.Hero.InPack(row.Entity) &&
                inventory.PlacedItem(row.Entity) is null && inventory.NpcOf(row.Entity) is null)
                return GameSessionFailure.InvalidSnapshot;
            lastWeight = row.Entity;
            inventory.Weights[row.Entity] = row.Facts;
        }
        return GameSessionFailure.None;
    }

    // ARC-DEV-084 (TM1): the high-water marks of the junk and pool numbers, after the piles and pools are in: a mark never sits below
    // a number a saved pile or pool holds (the older schema's load had no mark, so its piles and pools set it).
    private static GameSessionFailure ImportObjectMarks(SessionObjectRecords saved, InventoryDomain inventory)
    {
        if (saved.LastJunkNumber < 0 || saved.LastPoolNumber < 0) return GameSessionFailure.InvalidSnapshot;
        inventory.Objects.LastJunkNumber = Math.Max(saved.LastJunkNumber, inventory.Objects.Piles.Select(pile => SessionJunkPile.Number(pile.Entity) ?? 0).DefaultIfEmpty(0).Max());
        inventory.Objects.LastPoolNumber = Math.Max(saved.LastPoolNumber, inventory.Objects.Pools.Select(pool => SessionBloodPool.Number(pool.Entity) ?? 0).DefaultIfEmpty(0).Max());
        return GameSessionFailure.None;
    }

    // ARC-WORLD-063: the junk piles within the bounds, each a pile entity (junk:n) once, on a valid map and cell, its items once in all
    // piles with rectangles inside the grid that do not overlap; a placed item in a pile lies on the pile's map and cell, any other
    // item in a pile is no item of the hero's, of an NPC's added list or deleted (a seed item, checked when its seed attaches).
    private static GameSessionFailure RestoreJunkPiles(InventoryDomain inventory, IReadOnlyList<SessionJunkPile> saved, IReadOnlySet<string> destroyed)
    {
        if (saved.Count > SessionJunkPile.MaxPiles || saved.Sum(pile => (long)(pile?.Items?.Count ?? 0)) > SessionJunkPile.MaxItems) return GameSessionFailure.BudgetExceeded;
        var piles = new HashSet<string>(StringComparer.Ordinal);
        var items = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pile in saved)
        {
            if (pile?.Items is null || SessionJunkPile.Number(pile.Entity) is null || !piles.Add(pile.Entity) || !SessionValidation.Map(pile.Map) ||
                !DropCellFits(pile.Cell)) return GameSessionFailure.InvalidSnapshot;
            foreach (var item in pile.Items)
            {
                if (item is null || !SessionValidation.Entity(item.Entity) || !items.Add(item.Entity) || piles.Contains(item.Entity) ||
                    !InventoryGridRules.Fits(item.Grid, InventoryGridRules.ContainerRows) || destroyed.Contains(item.Entity))
                    return GameSessionFailure.InvalidSnapshot;
                var held = inventory.PlacedItem(item.Entity) is { } placed ? placed.Map != pile.Map || placed.Cell != pile.Cell
                    : inventory.Taken.Contains(item.Entity) || inventory.NpcOf(item.Entity) is not null;
                if (held) return GameSessionFailure.InvalidSnapshot;
            }
            // Rectangles inside the grid (checked above) overlap when they cover fewer cells than their areas add up to.
            if (pile.Items.Sum(item => (long)item.Width * item.Height) !=
                InventoryGridRules.Occupied(pile.Items.Select(item => item.Grid), InventoryGridRules.ContainerRows).Count(cell => cell))
                return GameSessionFailure.InvalidSnapshot;
            inventory.Objects.AddPile(pile with { Items = Array.AsReadOnly(pile.Items.ToArray()) });
        }
        return GameSessionFailure.None;
    }

    // Every life call: target, input and version checks, then the step on a trial copy of the generator, then NoChange (the
    // trial's draws are adopted, as the source spends them), then the record budget and revision capacity. A refusal never
    // adopts the trial copy, so it draws nothing.
    private SessionLifeResult Life(GameSessionVersion expected, SessionLifeTarget target, bool validInput,
        Func<LifeState, LifeFacts, ICombatRollSource, LifeOutcome> step,
        Func<LifeState, LifeState, IEnumerable<LifeTimer>>? handlerTimers = null, int eventMap = 0, int recoveryCopies = 1,
        (LifeDamage Damage, SessionDamageParties Parties)? damageStep = null, string? killer = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        var failure = Resolve(target, out var record, out var facts, out var recorded);
        if (failure != GameSessionFailure.None) return RejectLife(failure);
        if (!validInput) return RejectLife(GameSessionFailure.InvalidLifeAmount);
        if (!IsCurrent(expected)) return RejectLife(GameSessionFailure.StaleVersion);

        var rolls = new TrialCombatRolls(new SeededRandom(_random.Seed, _random.Draws));
        LifeOutcome outcome;
        try { outcome = step(record.State, facts!, rolls); }
        catch (TrialCombatRolls.ExhaustedException) { return RejectLife(GameSessionFailure.RandomExhausted); }
        var now = _clock.QueryClockSnapshot().GameTimestampMs;
        // ARC-DEV-312: a critter's death waits for its dying script (0x45DA57), which runs after the hit points are written and before the death
        // processing stamps the death time: the stamp comes below, after the script allowed it.
        var dying = outcome.Events.HasFlag(LifeEvents.Died) && !target.IsHero && DyingScript is not null;
        var next = new SessionLifeRecord(outcome.After, outcome.Events.HasFlag(LifeEvents.Died) && !dying ? now : record.DeathTimeMs);
        // An NPC's timers belong to the map it is on: the timer's own map, else the actor's (the map where the step happened).
        var map = target.IsHero ? 0 : eventMap > 0 ? eventMap : _actor.Map.RuntimeMap;
        var timers = Timers(target.IsHero, record.State, next.State, handlerTimers)
            .Select(timer => TimerEvent(timer, target, map, now, recoveryCopies)).Where(pending => !IsPending(pending.Kind, target.Entity)).ToArray();
        // One map per NPC's timers: a step on another map than its pending timers' (a teleport the session did not see)
        // takes them along, as the NPC is evidently here now.
        var stray = target.IsHero ? [] : StrayMaps(target.Entity!, map);
        // A move needs the queue outside a pass: a life call from the host's world port during one is refused.
        if (stray.Length > 0 && _passWorld is not null) return RejectLife(GameSessionFailure.InvalidEventPass);
        if (timers.Length > 0 && (_events.Count > _events.Limits.MaxPending - timers.Length ||
            _events.NextSequence > long.MaxValue - timers.Length || now > long.MaxValue - SessionEventKinds.RestingDelayMs))
            return RejectLife(GameSessionFailure.EventBudgetExceeded);
        var changed = next != record;
        if (changed && !target.IsHero && !recorded && _life.Critters.Count >= _limits.MaxLifeRecords) return RejectLife(GameSessionFailure.BudgetExceeded);
        if (changed && _revision == long.MaxValue) return RejectLife(GameSessionFailure.RevisionExhausted);

        // All refusals precede the commit; the timers fit, so scheduling cannot fail.
        _random = rolls.Trial;
        foreach (var from in stray)
            if (_events.Relocate(from, map, entity => entity.Code == target.Entity, SessionEventKinds.MovesWithNpc).Failure != GameEventFailure.None)
                throw new InvalidOperationException("Timer relocation failed after admission.");
        foreach (var (kind, payload) in timers)
        {
            var scheduled = _events.ScheduleAfter(kind, payload, SessionEventKinds.Delay(TimerOf(kind)), EventClocks(now));
            if (scheduled.Disposition != GameEventScheduleDisposition.Added) throw new InvalidOperationException("Timer scheduling failed after admission.");
        }
        var itemEvents = LifeItemEvents(target, facts!, outcome, damageStep);
        if (!changed)
        {
            // ARC-DEV-137: a knock-down result that changes no stored value (no damage with it) still starts the knock-down in the original.
            if ((target.IsHero || map == _actor.Map.RuntimeMap) && (outcome.Events & LifeEvents.KnockedDown) != 0) StartCritterStates(target, outcome, facts!);
            return new(GameSessionDisposition.NoChange, GameSessionFailure.None, outcome, new(_identity, _revision)) { ItemEvents = itemEvents };
        }
        if (target.IsHero) _life.Hero = next;
        else _life.Critters[target.Entity!] = next;
        EndSubturnOnIncapacitation(target, outcome);
        TellCritterRunEnds(target, outcome, facts!, killRuns: !dying);
        // ARC-UI-5728 (TB34): the kill's first call comes before the script. The hit points are committed: a host that throws changes nothing here.
        if (KillStarted is { } killStarted && outcome.Events.HasFlag(LifeEvents.Died))
        {
            try { killStarted(target.IsHero ? SessionSpellCaster.Hero : target.Entity!); }
            catch (Exception error) when (SessionHostErrors.CaughtAny(error, nameof(KillStarted))) { }
        }
        // ARC-DEV-312 (exe read 2026-11-10, DY1–DY3, GT34): the dying script of the NPC with the killer as its triggerer; skip default stops the whole death processing.
        // A host that throws counts as run default: the commit below must still happen.
        var deathStopped = false;
        if (dying)
        {
            try { deathStopped = !DyingScript!(new(target.Entity!, map, killer ?? damageStep?.Parties.Killer)); }
            catch (Exception error) when (SessionHostErrors.Caught(error, nameof(DyingScript))) { deathStopped = false; }
        }
        // GT34 order: out of combat mode (4), the death time (5), the spell runs' ending (6), then the kill notice's unwaiting of the NPC (8).
        if (outcome.Events.HasFlag(LifeEvents.Died) && !deathStopped) LeaveCombatModeOnDeath(target);
        if (dying && !deathStopped)
        {
            if (_life.Critters.TryGetValue(target.Entity!, out var current)) _life.Critters[target.Entity!] = current with { DeathTimeMs = now };
            TellCritterRunEnds(target, outcome, facts!, killRuns: true, demaintain: false);
        }
        // OL25, ARC-AI-1312 (VA15, VAG1; 0x4AA1B0 → 0x4AA8C0 with force 1): the kill notification unwaits the NPC: its wait timers go and a waiting companion joins its leader again.
        var npcDied = outcome.Events.HasFlag(LifeEvents.Died) && !target.IsHero && !deathStopped;
        if (npcDied) ForceUnwaitOnDeath(target.Entity!);
        // ARC-AI-1134 (DY3, 0x45DA20 after the death time): the NPC's combat focus (0x11B) := the killer, whatever its danger state; the kill notification follows the commit below.
        var killedBy = killer ?? damageStep?.Parties.Killer;
        // ARC-MAGIC-1146 (0x45ED70, before the focus write in the original): the Combat-Focus Wipe event, ten game minutes on.
        if (npcDied) ScheduleFocusWipe(target.Entity!, map, now);
        if (npcDied) FocusOnKiller(target.Entity!, killedBy);
        // ARC-WORLD-1157 (PO7): a critter a generator made releases its slot's live count (0x4BAB30 from the death, after the party-leave helpers).
        if (npcDied) ReleaseGeneratorSlot(target.Entity!);
        // ARC-WORLD-1158 (PO10, 0x45EBE0): the death queues the body's Decay Dead Bodies event one game day on, on the NPC's map.
        if (npcDied) ScheduleBodyDecay(target.Entity!, map, now, facts!);
        // ARC-SCRIPT-2948 (0x45DA20 → 0x459740 → 0x463860): a summoned critter's death empties its inventory at once.
        if (npcDied) EmptySummonedAtDeath(target.Entity!, new SessionMapId(map));
        // ARC-MAGIC-1146 (0x45EC80, the callers of the cancel): a body healed back to life no longer decays, so its pending Decay Dead Bodies event goes.
        if (outcome.Events.HasFlag(LifeEvents.Resurrected) && !target.IsHero) CancelBodyDecay(target.Entity!);
        // ARC-COMBAT-3984 (BP10, 0x4B58C0 → 0x4B5E90): the raise removes the pool of blood on the raised critter's tile.
        if (outcome.Events.HasFlag(LifeEvents.Resurrected)) RemoveRaisedPool(target.IsHero ? SessionEventKinds.PlayerEntity : target.Entity!, record.DeathTimeMs);
        Revise();
        if (npcDied && KillNotice is { } notice)
        {
            // The host applies its plan to the session (a new revision of its own). The death is committed: a host that throws anything counts as no notification, so the step's own tail (the dying goal, the callers' award) still runs.
            try { notice(new(target.Entity!, map, killedBy)); }
            catch (Exception error) when (SessionHostErrors.CaughtAny(error, nameof(KillNotice))) { }
        }
        // ARC-DEV-137 (MIG13 S6): the NPC's critter-state goals the step starts (its map is the active one: the table holds this map's runs only).
        // ARC-DEV-187 (MIG13 S13a): the hero's stun starts on the table too (the other states of the hero stay the viewer's until S13b/S13c).
        // ARC-DEV-312 (GT34): the dying goal is started by the kill itself, so a stopped death starts none (the step's other events still do).
        var started = deathStopped ? outcome with { Events = outcome.Events & ~LifeEvents.Died } : outcome;
        if ((target.IsHero || map == _actor.Map.RuntimeMap) && started.Events != LifeEvents.None) StartCritterStates(target, started, facts!);
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, outcome, new(_identity, _revision)) { ItemEvents = itemEvents, DeathStopped = deathStopped };
    }

    // The kill's focus step (0x45DA20 → 0x406F20 on field 0x11B): the focus handle becomes the killer, none for a damage with no source. A record that would be new at the record budget is not written.
    private void FocusOnKiller(string victim, string? killer)
    {
        SessionCombatant? focus = killer is null ? null
            : killer == SessionSpellCaster.Hero ? SessionCombatant.Hero
            : SessionValidation.Entity(killer) ? SessionCombatant.Critter(killer) : null;
        var held = _danger.Get(victim);
        if (held.Focus == focus) return;
        if (_danger.Records.Count >= _limits.MaxDangerRecords && !_danger.Records.ContainsKey(victim)) return;
        _danger.Put(held with { Focus = focus });
    }

    private static (string Kind, GameEventPayload Payload) TimerEvent(LifeTimer timer, SessionLifeTarget target, int map, long now,
        int recoveryCopies)
    {
        long[] values = timer == LifeTimer.PoisonRecovery ? [now, recoveryCopies] : [now];
        return target.IsHero
            ? (SessionEventKinds.Kind(timer, true), new([], [.. values]))
            : (SessionEventKinds.Kind(timer, false), new([new GameEventEntity(map, target.Entity!)], [.. values]));
    }

    private static readonly string[] NpcKinds = [SessionEventKinds.NpcFatigue, SessionEventKinds.NpcPoisonDamage,
        SessionEventKinds.NpcPoisonRecovery, SessionEventKinds.NpcResting, SessionEventKinds.NpcEncumbrance];

    // The kinds the one-map rule holds together: an NPC's timers of these lie on one map (a save that splits them is refused).
    private static readonly string[] OneMapKinds = [.. NpcKinds, SessionEventKinds.PartyWait, SessionEventKinds.BodyDecay, SessionEventKinds.FocusWipe];

    // The maps other than this one where the NPC has pending timers (none while the one-map rule holds); its wait timer
    // (ARC-WORLD-045) counts too.
    private int[] StrayMaps(string entity, int map)
    {
        var maps = new SortedSet<int>();
        foreach (var kind in OneMapKinds)
            _events.Any(kind, e =>
            {
                var at = e.Payload.Entities[0];
                if (at.Code == entity && at.Map != map) maps.Add(at.Map);
                return false;
            });
        return maps.ToArray();
    }

    // One per critter and kind, whatever map the pending one is on (an NPC keeps all its timers on one map).
    private bool IsPending(string kind, string? entity) =>
        _events.Any(kind, e => entity is null || e.Payload.Entities[0].Code == entity);

    private static bool RechargePayload(System.Collections.Immutable.ImmutableArray<GameEventEntity> entities, System.Collections.Immutable.ImmutableArray<long> values) =>
        values.Length == 2 && values[0] >= 0 && values[1] is >= int.MinValue and <= int.MaxValue && SessionValidation.Entity(entities[0].Code) && entities[0].Code != SessionEventKinds.AbsentRole;

    private static LifeTimer TimerOf(string kind) => kind switch
    {
        SessionEventKinds.HeroFatigue or SessionEventKinds.NpcFatigue => LifeTimer.Fatigue,
        SessionEventKinds.HeroPoisonDamage or SessionEventKinds.NpcPoisonDamage => LifeTimer.PoisonDamage,
        SessionEventKinds.HeroPoisonRecovery or SessionEventKinds.NpcPoisonRecovery => LifeTimer.PoisonRecovery,
        SessionEventKinds.NpcResting => LifeTimer.Resting,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    // The record and facts of a target: the hero's own, or an NPC's record (else its loaded state) under the host's facts.
    private GameSessionFailure Resolve(SessionLifeTarget target, out SessionLifeRecord record, out LifeFacts? facts, out bool recorded)
    {
        record = default;
        facts = null;
        recorded = false;
        if (target.IsHero)
        {
            if (_hero is null) return GameSessionFailure.InvalidLifeTarget;
            record = _life.Hero!.Value;
            facts = HeroLifeFacts(record.State);
            recorded = true;
            return GameSessionFailure.None;
        }
        if (!SessionValidation.Entity(target.Entity)) return GameSessionFailure.InvalidLifeTarget;
        if (!LifeRules.IsValid(target.Facts)) return GameSessionFailure.InvalidLifeFacts;
        if (!LifeRules.IsValid(target.Loaded)) return GameSessionFailure.InvalidLifeState;
        recorded = _life.Critters.TryGetValue(target.Entity!, out record);
        if (!recorded) record = new(target.Loaded, null);
        facts = WithWrittenHolds(target.Entity!, target.Facts!, target.LoadedEffects);
        return GameSessionFailure.None;
    }

    private SessionLifeResult RejectLife(GameSessionFailure failure) =>
        new(GameSessionDisposition.Rejected, failure, null, new(_identity, _revision));

    private SessionEventState CaptureEvents()
    {
        var saved = _events.CaptureSnapshot();
        var runs = SavedSpellRunSlots();
        return new(saved.RegistryVersion, saved.NextSequence, saved.Events.Where(e => KeepEvent(e, runs))
            .Select(e => new SessionPendingEvent(e.Sequence, e.Kind, e.DeadlineMs, e.Payload.Entities, e.Payload.Values)).ToArray());
    }

    // Saved timers: the queue's strict restore (registry version, kinds, sequences, order, payloads, keys), plus what only
    // the session knows: a hero timer needs the hero, an NPC timer a life record of its NPC, and every timer was set at a
    // game time no later than the saved clock, exactly its kind's delay before its deadline.
    private static GameSessionFailure ImportEvents(SessionEventState saved, SessionHeroState? heroState, LifeDomain life, PartyDomain party,
        SessionMapChanges mapChanges, SessionClockState clock, int actorMap,
        SessionEventSink sink, GameEventQueueProfile profile, IReadOnlySet<int> spellRuns, out GameEventQueue? events)
    {
        var clockMs = clock.GameTimestampMs;
        events = null;
        var hero = heroState is not null;
        var registry = SessionEventKinds.Build(sink);
        var converted = ImmutableArray.CreateBuilder<GameEvent>(saved.Pending.Count);
        var maps = new Dictionary<string, int>(StringComparer.Ordinal);
        var decaying = new HashSet<string>(StringComparer.Ordinal);
        var restocking = new HashSet<GameEventEntity>();
        foreach (var read in saved.Pending)
        {
            var pending = read is null ? null : OnFollowersMap(read, party, mapChanges, actorMap);
            if (pending is null || !registry.TryGet(pending.Kind, out var kind) || pending.Entities.IsDefault || pending.Values.IsDefault ||
                pending.Values.Length != kind.ValueCount) return GameSessionFailure.InvalidEvents;
            if (pending.Kind == SessionEventKinds.ScriptCall)
            {
                // A deferred call: set at a game time no later than the saved clock, exactly its delay before its
                // deadline, two roles (each a valid entity or the absent marker). Its objects are checked when it fires.
                if (pending.Entities.Length != 2 || pending.Values[0] < 0 || pending.Values[0] > clockMs ||
                    pending.Values[1] is < 1 or > SessionEventKinds.MaxScriptCallDelayMs || pending.DeadlineMs != pending.Values[0] + pending.Values[1] ||
                    !pending.Entities.All(e => e.Map >= 1 && SessionValidation.Entity(e.Code))) return GameSessionFailure.InvalidEvents;
                var park = SessionEventKinds.ScriptCallMap(pending.Entities, actorMap);
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, park,
                    new(pending.Entities.Select(e => e with { Map = park }).ToImmutableArray(), pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.HeroEncumbrance)
            {
                // The hero's encumbrance timer (ARC-WORLD-087): set no later than the saved clock, one of the drain intervals before its
                // deadline (the registry keeps one). The level it found is read when it fires.
                if (heroState is null || !pending.Entities.IsEmpty || pending.Values[0] < 0 || pending.Values[0] > clockMs ||
                    !Enumerable.Range(0, CarryRules.Levels).Any(level => CarryRules.DrainIntervalMs(level) == pending.DeadlineMs - pending.Values[0]))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, 0, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.NpcEncumbrance)
            {
                // An NPC's encumbrance timer (ARC-MAGIC-1568): one NPC with a life record, set no later than the saved clock, one of the drain intervals before its deadline, one per NPC
                // (the queue's key check), on the one map of the NPC's timers. The level it finds is read when it fires.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !life.Critters.ContainsKey(pending.Entities[0].Code) || pending.Values[0] < 0 || pending.Values[0] > clockMs ||
                    !Enumerable.Range(0, CarryRules.Levels).Any(level => CarryRules.DrainIntervalMs(level) == pending.DeadlineMs - pending.Values[0]) ||
                    (!maps.TryAdd(pending.Entities[0].Code, pending.Entities[0].Map) && maps[pending.Entities[0].Code] != pending.Entities[0].Map))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.LockReset)
            {
                // A Lock event (ARC-WORLD-050): one object whose lock state the saved map changes record, set no later than
                // the saved clock, an hour (unlock) or a day (jam) before its deadline.
                if (pending.Entities.Length != 1 || pending.Entities[0].Code == SessionEventKinds.AbsentRole ||
                    RecordedIn(mapChanges, new(new(pending.Entities[0].Map), pending.Entities[0].Code)) is null ||
                    pending.Values[0] < 0 || pending.Values[0] > clockMs ||
                    (pending.DeadlineMs - pending.Values[0]) is not (Arcanum.Simulation.Locks.LockRules.UnlockResetDelayMs or Arcanum.Simulation.Locks.LockRules.JamResetDelayMs))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.AiTick)
            {
                // An AI tick (ARC-WORLD-084): one NPC of the actor's map, set no later than the saved clock, its delay before its
                // deadline, one per NPC (the queue's key check). Whether the NPC is still there is asked when it fires.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map != actorMap || !SessionValidation.Entity(pending.Entities[0].Code) ||
                    !SessionEventKinds.AiTickPayload(new(pending.Entities, pending.Values)) || pending.Values[0] > clockMs ||
                    pending.DeadlineMs != pending.Values[0] + pending.Values[1])
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.ItemDecay)
            {
                // An Item Decay event (ARC-WORLD-062): one item on a map, set no later than the saved clock, the decay delay or the
                // retry's before its deadline, one per item. Whether the item still lies there is asked when it fires (seeds are host
                // data the restore does not have).
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !SessionValidation.Entity(pending.Entities[0].Code) ||
                    !SessionEventKinds.DecayPayload(new(pending.Entities, pending.Values)) || pending.Values[0] > clockMs ||
                    pending.DeadlineMs != pending.Values[0] + pending.Values[1] || !decaying.Add(pending.Entities[0].Code))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.ItemRecharge)
            {
                // A recharge event of a worn mana store (ARC-MAGIC-2371): one item, set no later than the saved clock, the fixed delay before its deadline (a merge keeps the first stamp and deadline). Whether the item
                // still has a store copy is asked when it fires. Scoped to the map it was scheduled on or parked on (ARC-MAGIC-2400).
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 ||
                    !RechargePayload(pending.Entities, pending.Values) || pending.Values[0] > clockMs || pending.DeadlineMs != pending.Values[0] + SessionEventKinds.ItemRechargeDelayMs)
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.Restock)
            {
                // A restock event (ARC-WORLD-094): one NPC or container on a map, set no later than the saved clock, a restock delay or
                // the retry's before its deadline, one per object. Whether the object is still there is asked when it fires.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !SessionEventKinds.RestockPayload(new(pending.Entities, pending.Values)) ||
                    pending.Values[0] > clockMs || pending.DeadlineMs != pending.Values[0] + pending.Values[1] || !restocking.Add(pending.Entities[0]))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.ObjectRespawn)
            {
                // A respawn event (ARC-COMBAT-008): one scenery the saved map changes record switched off, set no later than the
                // saved clock, its delay before its deadline.
                if (pending.Entities.Length != 1 || pending.Entities[0].Code == SessionEventKinds.AbsentRole ||
                    RecordedObject(mapChanges, new(pending.Entities[0].Map), pending.Entities[0].Code) is not { Condition: SessionObjectCondition.Off } ||
                    pending.Values[0] < 0 || pending.Values[0] > clockMs || pending.Values[1] is < 1 or > SessionEventKinds.MaxRespawnDelayMs ||
                    pending.DeadlineMs != pending.Values[0] + pending.Values[1])
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.BodyDecay)
            {
                // A Decay Dead Bodies event (ARC-WORLD-1158): one NPC with a life record, set no later than the saved clock, the decay delay or the retry's before its deadline, one per NPC
                // (the queue's key check), on the one map of the NPC's timers.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !SessionEventKinds.BodyDecayPayload(new(pending.Entities, pending.Values)) ||
                    !life.Critters.ContainsKey(pending.Entities[0].Code) || pending.Values[0] > clockMs || pending.DeadlineMs != pending.Values[0] + pending.Values[1] ||
                    converted.Any(e => e.Kind == SessionEventKinds.BodyDecay && SessionEventKinds.NamesNpc(e, pending.Entities[0].Code)) ||
                    (!maps.TryAdd(pending.Entities[0].Code, pending.Entities[0].Map) && maps[pending.Entities[0].Code] != pending.Entities[0].Map))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.FocusWipe)
            {
                // A Combat-Focus Wipe event (ARC-MAGIC-1146): one NPC with a life record, set no later than the saved clock, the fixed delay before its deadline, on the one map of the NPC's timers (several per NPC are allowed).
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !SessionEventKinds.FocusWipePayload(new(pending.Entities, pending.Values)) ||
                    !life.Critters.ContainsKey(pending.Entities[0].Code) || pending.Values[0] > clockMs || pending.DeadlineMs != pending.Values[0] + pending.Values[1] ||
                    (!maps.TryAdd(pending.Entities[0].Code, pending.Entities[0].Map) && maps[pending.Entities[0].Code] != pending.Entities[0].Map))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.TrapDevice)
            {
                // A trap fuse (ARC-WORLD-124): one entity on a valid map, set no later than the saved clock, the fuse or the retry before its deadline, a spell record, a cell.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !SessionValidation.Entity(pending.Entities[0].Code) ||
                    !SessionEventKinds.TrapDevicePayload(new(pending.Entities, pending.Values)) || pending.Values[0] > clockMs ||
                    pending.DeadlineMs != pending.Values[0] + pending.Values[1])
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.PartyWait)
            {
                // A wait timer (ARC-WORLD-045): one NPC the saved party records waiting (or free with the wait flag, ARC-SCRIPT-1136), set no later than the saved clock, its
                // duration of the wait table (0 stored as 1 ms) before its deadline, any charisma; one per NPC.
                if (pending.Entities.Length != 1 || pending.Entities[0].Map < 1 || !party.Get(pending.Entities[0].Code).HoldsWaitTimer ||
                    pending.Values[0] < 0 || pending.Values[0] > clockMs || !CompanionLoyaltyRules.WaitDurationsMs.Contains(pending.Values[1]) ||
                    pending.DeadlineMs != pending.Values[0] + Math.Max(pending.Values[1], 1) || pending.Values[2] is < int.MinValue or > int.MaxValue ||
                    converted.Any(e => e.Kind == SessionEventKinds.PartyWait && SessionEventKinds.NamesNpc(e, pending.Entities[0].Code)) ||
                    // One map per NPC's timers, as for the life timers.
                    (!maps.TryAdd(pending.Entities[0].Code, pending.Entities[0].Map) && maps[pending.Entities[0].Code] != pending.Entities[0].Map))
                    return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, pending.Entities[0].Map, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.RandomEncounter)
            {
                // A Random Encounters event (ARC-WORLD-1159): global, set no later than the saved clock, whole game minutes before its deadline, 300 to 700 of them (0x559640).
                var delay = pending.DeadlineMs - pending.Values[0];
                if (!pending.Entities.IsEmpty || pending.Values[0] < 0 || pending.Values[0] > clockMs || delay % EncounterRules.MinuteMs != 0 ||
                    delay / EncounterRules.MinuteMs is < EncounterRules.MinDelayMinutes or > EncounterRules.MaxDelayMinutes) return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, 0, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.Newspaper)
            {
                // A Newspapers event (ARC-UI-1739): global, set no later than the saved clock, at most a day before its deadline (the first one is the time left to midnight, the chain's others a whole day).
                var delay = pending.DeadlineMs - pending.Values[0];
                if (!pending.Entities.IsEmpty || pending.Values[0] < 0 || pending.Values[0] > clockMs || delay is < 1 or > SessionEventKinds.NewspaperDayMs) return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, 0, new(pending.Entities, pending.Values)));
                continue;
            }
            if (pending.Kind == SessionEventKinds.SpellRun)
            {
                // ARC-DEV-210: [game ms it was set at, run slot, code]; global, so no entity; the run is in the saved table and the deadline is not before its setting.
                if (!pending.Entities.IsEmpty || pending.Values[0] < 0 || pending.Values[0] > clockMs || pending.Values[1] is < 0 or >= Arcanum.Simulation.Magic.SpellRunTable.Slots ||
                    !spellRuns.Contains((int)pending.Values[1]) || pending.DeadlineMs < pending.Values[0]) return GameSessionFailure.InvalidEvents;
                converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, 0, new(pending.Entities, pending.Values)));
                continue;
            }
            var scheduledAt = pending.Values[0];
            if (scheduledAt < 0 || scheduledAt > clockMs || scheduledAt > long.MaxValue - SessionEventKinds.Delay(TimerOf(kind.Name)) ||
                pending.DeadlineMs != scheduledAt + SessionEventKinds.Delay(TimerOf(kind.Name))) return GameSessionFailure.InvalidEvents;
            if (pending.Entities.IsEmpty ? !hero : !pending.Entities.All(entity => entity.Code is not null && life.Critters.ContainsKey(entity.Code)))
                return GameSessionFailure.InvalidEvents;
            // One map per NPC's timers.
            foreach (var entity in pending.Entities)
                if (!maps.TryAdd(entity.Code, entity.Map) && maps[entity.Code] != entity.Map) return GameSessionFailure.InvalidEvents;
            var scope = kind.Scope == GameEventScopeRule.Global || pending.Entities.IsEmpty ? 0 : pending.Entities[0].Map;
            converted.Add(new(pending.Sequence, pending.Kind, kind.Domain, pending.DeadlineMs, scope, new(pending.Entities, pending.Values)));
        }
        if (converted.Count(e => e.Kind == SessionEventKinds.ScriptCall) > SessionEventKinds.MaxScriptCalls ||
            converted.Count(e => e.Kind == SessionEventKinds.AiTick) > SessionEventKinds.MaxAiTicks ||
            converted.Count(e => e.Kind == SessionEventKinds.LockReset) > SessionEventKinds.MaxLockResets ||
            converted.Count(e => e.Kind == SessionEventKinds.ObjectRespawn) > SessionEventKinds.MaxObjectRespawns ||
            converted.Count(e => e.Kind == SessionEventKinds.ItemDecay) > SessionEventKinds.MaxItemDecays ||
            converted.Count(e => e.Kind == SessionEventKinds.ItemRecharge) > SessionEventKinds.MaxItemRecharges ||
            converted.Count(e => e.Kind == SessionEventKinds.BodyDecay) > SessionEventKinds.MaxBodyDecays ||
            converted.Count(e => e.Kind == SessionEventKinds.RandomEncounter) > SessionEventKinds.MaxRandomEncounters ||
            converted.Count(e => e.Kind == SessionEventKinds.Newspaper) > SessionEventKinds.MaxNewspapers ||
            converted.Count(e => e.Kind == SessionEventKinds.FocusWipe) > SessionEventKinds.MaxFocusWipes ||
            converted.Count(e => e.Kind == SessionEventKinds.Restock) > SessionEventKinds.MaxRestocks ||
            converted.Count(e => e.Kind == SessionEventKinds.TrapDevice) > SessionEventKinds.MaxTrapDevices ||
            converted.Count(e => e.Kind == SessionEventKinds.SpellRun) > SessionEventKinds.MaxSpellRunEvents) return GameSessionFailure.EventBudgetExceeded;
        var result = GameEventQueue.Restore(registry, new(saved.Registry, saved.NextSequence, converted.ToImmutable()), profile,
            SessionEventKinds.Limits);
        if (result.Queue is null)
            return result.Failure == GameEventFailure.QueueFull ? GameSessionFailure.EventBudgetExceeded : GameSessionFailure.InvalidEvents;
        // OQ2's Original setting rebuilds the AI ticks as the original's load does when it folds the sectors in: each NPC's tick
        // becomes a wake-up tick 1 ms after the restored clock (ARC-WORLD-084), in snapshot order. They only replace what was
        // dropped, so they fit.
        foreach (var dropped in result.Rebuild)
            if (result.Queue.ScheduleAfter(SessionEventKinds.AiTick, GameEventPayload.Of(dropped.Payload.Entities, clockMs, 1, 1), 1,
                    new(clock.RealMs, clockMs, clock.AnimationMs)).Disposition != GameEventScheduleDisposition.Added)
                return GameSessionFailure.InvalidEvents;
        events = result.Queue;
        return GameSessionFailure.None;
    }

    // The hero's record exists exactly when the hero does; NPC records are valid states with a death time no later than the
    // saved clock, unique, in ordinal order and within the caller's budget.
    private static GameSessionFailure ImportLife(SessionLifeState saved, bool hero, long clockMs, GameSessionLimits limits, out LifeDomain life, bool heroStunRun = false)
    {
        life = new();
        if (saved.Hero.HasValue != hero) return GameSessionFailure.InvalidSnapshot;
        if (saved.Hero is { } heroRecord)
        {
            if (!LifeDomain.ValidRecord(heroRecord, clockMs)) return GameSessionFailure.InvalidLifeState;
            // ARC-DEV-187: a stunned bit saved between the hit and the stun goal's first step clears only at that goal's end. ARC-DEV-290: the hero's stun run is saved, so the bit stays with it; a save
            // without the run (an older one, or a run the save could not keep) would keep the bit for ever: the load drops it.
            if (!heroStunRun && heroRecord.State.Conditions.HasFlag(LifeConditions.Stunned))
                heroRecord = heroRecord with { State = heroRecord.State with { Conditions = heroRecord.State.Conditions & ~LifeConditions.Stunned } };
            life.Hero = heroRecord;
        }
        if (saved.Critters.Count > limits.MaxLifeRecords) return GameSessionFailure.BudgetExceeded;
        string? previous = null;
        foreach (var critter in saved.Critters)
        {
            if (!SessionValidation.Entity(critter.Entity)) return GameSessionFailure.InvalidLifeTarget;
            if (!LifeDomain.ValidRecord(critter.Record, clockMs)) return GameSessionFailure.InvalidLifeState;
            if (previous is not null && string.CompareOrdinal(previous, critter.Entity) >= 0) return GameSessionFailure.InvalidSnapshot;
            previous = critter.Entity;
            life.Critters.Add(critter.Entity, critter.Record);
        }
        return GameSessionFailure.None;
    }

    private bool IsCurrent(GameSessionVersion expected) =>
        ReferenceEquals(expected.Owner, _identity) && expected.Revision == _revision;

    private GameSessionMutationResult Changed()
    {
        Revise();
        return new(GameSessionDisposition.Changed, GameSessionFailure.None, new(_identity, _revision));
    }

    private GameSessionMutationResult NoChange() =>
        new(GameSessionDisposition.NoChange, GameSessionFailure.None, new(_identity, _revision));

    private GameSessionMutationResult Reject(GameSessionFailure failure) =>
        new(GameSessionDisposition.Rejected, failure, new(_identity, _revision));

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    private static GameSessionCreationResult Rejected(GameSessionFailure failure,
        ClockFailure clockFailure = ClockFailure.None, GlobalFlagReason flagReason = GlobalFlagReason.None) =>
        new(null, failure, clockFailure, flagReason);
}

/// <summary>Forwarding view, so callers cannot reach the owner's Dispose.</summary>
internal sealed class SessionFlags(GlobalFlagOwner owner) : IVersionedGlobalFlagOwner
{
    public GlobalFlagBinding Binding => owner.Binding;
    public GlobalFlagVersion Version => owner.Version;
    public GlobalFlagReadResult Read(GlobalFlagReadRequest request) => owner.Read(request);
    public GlobalFlagWriteReceipt Write(GlobalFlagWriteRequest request) => owner.Write(request);
}

/// <summary>Mutable story domain of one owner; bounded by the quest and rumor number ranges.</summary>
internal sealed class Story
{
    internal Dictionary<int, SessionQuest> Quests { get; } = [];
    internal Dictionary<int, SessionQuestState> GlobalQuests { get; } = [];
    internal Dictionary<int, long> Rumors { get; } = [];
    internal HashSet<int> QuelledRumors { get; } = [];
    internal HashSet<int> KnownAreas { get; } = [];
    internal int LastArea { get; set; }
    /// <summary>ARC-WORLD-044: the PC's reputations in acquisition order.</summary>
    internal List<SessionReputation> Reputations { get; } = [];
    /// <summary>ARC-SCRIPT-019: the story-state number (SS1).</summary>
    internal int StoryState { get; set; }
    /// <summary>ARC-DEV-205: the town maps revealed whole (UF1).</summary>
    internal HashSet<int> RevealedTownMaps { get; } = [];
    /// <summary>ARC-WORLD-122: the cells walked into, a bitmap per town map (WM78).</summary>
    internal Dictionary<int, byte[]> TownMapCells { get; } = [];
    /// <summary>ARC-UI-104: the notes of each town map that has any.</summary>
    internal Dictionary<int, SessionTownNotes> TownNotes { get; } = [];
    /// <summary>ARC-UI-110: the notes of each world-map view that has any.</summary>
    internal Dictionary<int, SessionMapNotes> MapNotes { get; } = [];
    /// <summary>ARC-UI-081: the PC's key numbers in the order added.</summary>
    internal List<int> HeroKeys { get; } = [];
    /// <summary>ARC-UI-082: the PC's kill statistics.</summary>
    internal int KillTotal { get; set; }
    internal SessionKillRecord[] KillRecords { get; } = new SessionKillRecord[6];
    internal List<SessionInjury> Injuries { get; } = [];

    internal SessionStoryState Capture() => new(
        Quests.Values.OrderBy(quest => quest.Quest).ToArray(),
        GlobalQuests.OrderBy(pair => pair.Key).Select(pair => new SessionGlobalQuest(pair.Key, pair.Value)).ToArray(),
        Rumors.OrderBy(pair => pair.Key).Select(pair => new SessionRumor(pair.Key, pair.Value)).ToArray(),
        QuelledRumors.Order().ToArray(), KnownAreas.Order().ToArray(), LastArea,
        Reputations.ToArray(), StoryState, RevealedTownMaps.Order().ToArray(),
        TownMapCells.OrderBy(pair => pair.Key).Select(pair => new SessionTownMapCells(pair.Key, Trim(pair.Value))).ToArray(), HeroKeys.ToArray(),
        new SessionKillLog(KillTotal, KillRecords[0], KillRecords[1], KillRecords[2], KillRecords[3], KillRecords[4], KillRecords[5], Injuries.ToArray()),
        TownNotes.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray(), MapNotes.OrderBy(pair => pair.Key).Select(pair => pair.Value).ToArray());

    private static byte[] Trim(byte[] bits)
    {
        var length = bits.Length;
        while (length > 0 && bits[length - 1] == 0) length--;
        return bits[..length];
    }
}
