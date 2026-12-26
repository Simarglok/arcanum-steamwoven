using System.Collections.Immutable;
using Arcanum.Scripting.GlobalFlags;
using Arcanum.Simulation.Clock;
using Arcanum.Simulation.Events;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Hotkeys;
using Arcanum.Simulation.Magic;
using Arcanum.Simulation.Party;
using Arcanum.Simulation.Residency;

namespace Arcanum.Session;

/// <summary>
/// Reads a saved session back: checks the snapshot part by part, in one fixed order, and builds the parts of the new session. The first thing that is wrong refuses the whole
/// save, and nothing is left alive then. It never sees a session: <see cref="GameSessionOwner.Restore"/> makes one from the parts. A state class reads its own part back, and a
/// part of <see cref="GameSessionOwner"/> is read back in the file that also captures it.
/// </summary>
internal static partial class SessionRestore
{
    /// <summary>The refusal, or null with the parts in <paramref name="read"/>. <paramref name="heroMap"/> answers only once the session is there: the map its hero stands on.</summary>
    internal static GameSessionCreationResult? Read(GameSessionSnapshot? snapshot, GameSessionRestoreOptions? options, Func<SessionMapId> heroMap, out RestoredSession? read)
    {
        read = null;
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
        failure = Story.Restore(snapshot.Story, snapshot.Clock.GameTimestampMs, out var story);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportParty(snapshot.Party, limits, out var party);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ImportHero(snapshot.Hero, out var hero);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // ARC-UI-081: the PC's key numbers need a PC (a session without a hero has no key ring).
        if (hero is null && snapshot.Story.HeroKeys.Count > 0) return Rejected(GameSessionFailure.InvalidSnapshot);
        // ARC-UI-082: the PC's kill log needs a PC too.
        if (hero is null && !snapshot.Story.KillLog.IsEmpty) return Rejected(GameSessionFailure.InvalidSnapshot);
        failure = GameSessionOwner.ImportScripts(snapshot.Scripts, hero, out var scripts);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = GameSessionOwner.ImportGoals(snapshot.Goals, snapshot.Clock.AnimationMs, hero is not null, out var goalTable);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // ARC-DEV-288: the projectiles in flight and their shots, each projectile with its one flight run.
        failure = FlightDomain.ImportFlights(snapshot.Flights, snapshot.Actor.Map, hero is not null);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = FlightDomain.CheckFlightRuns(snapshot.Flights, goalTable);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // ARC-DEV-289: the spell missiles in flight, each with its one flight run.
        failure = GameSessionOwner.ImportMissiles(snapshot.Flights, snapshot.Actor.Map, hero is not null);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = GameSessionOwner.CheckMissileRuns(snapshot.Flights, goalTable);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = SpellRunDomain.ImportSpells(snapshot.Spells, out var spellTable, out var maintainBar);
        var objectFlags = ImmutableSortedDictionary.Create<string, SessionObjectFlags>(StringComparer.Ordinal);
        if (failure == GameSessionFailure.None) failure = ObjectFlagDomain.ImportObjectFlags(snapshot.Spells.ObjectFlags, out objectFlags);
        var traitArt = ImmutableSortedDictionary.Create<string, SessionTraitArt>(StringComparer.Ordinal);
        if (failure == GameSessionFailure.None) failure = ObjectFlagDomain.ImportTraitArt(snapshot.Spells.TraitArt, out traitArt);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = GameSessionOwner.ImportNewspaper(snapshot.Newspaper);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = GameSessionOwner.ImportGenerators(snapshot.Generators, snapshot.Objects, out var generators);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = GameSessionOwner.ImportEncounters(snapshot.Encounters, out var encounterUses);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = GameSessionOwner.ImportResidency(snapshot.Residency, snapshot.Actor.Map, snapshot.Clock.GameTimestampMs, out var pendingHistory);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = DurabilityDomain.Restore(snapshot.Durability, limits, out var durability);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = InventoryDomain.Restore(snapshot.Inventory, hero is not null, limits, durability.Destroyed, out var inventory);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = inventory.RestoreJunkPiles(snapshot.Objects.JunkPiles, durability.Destroyed);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = EquipmentDomain.Restore(snapshot.Equipment, inventory, hero is not null, out var equipment);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = equipment.CheckConditions(durability);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = GameSessionOwner.ImportHotkeys(snapshot.Hotkeys, hero is not null, inventory, equipment, out var hotkeys, out var recentActions);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = inventory.RestoreGrid(snapshot.Inventory.Grid, equipment, hotkeys);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = GameSessionOwner.ImportSchematics(snapshot.Schematics, hero is not null, limits, out var found);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = LifeDomain.Restore(snapshot.Life, hero is not null, snapshot.Clock.GameTimestampMs, limits, out var life,
            GameSessionOwner.HoldsHeroStun(goalTable));
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = inventory.RestoreBloodPools(snapshot.Objects.BloodPools, hero is not null, snapshot.Clock.GameTimestampMs);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = inventory.RestoreObjectMarks(snapshot.Objects);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = inventory.RestoreCreatedObjects(snapshot.Objects, snapshot.Clock.GameTimestampMs);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        inventory.LetGoOfLostRuns(run => spellTable[run] is not null);
        failure = EffectDomain.Restore(snapshot.Effects, hero, life, snapshot.Clock.GameTimestampMs, out var effects);
        if (failure == GameSessionFailure.None) failure = effects.RestoreCritters(snapshot.Effects.Critters);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ExperienceDomain.Restore(snapshot.Experience, options.Experience, limits, out var experience);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = AdvancementDomain.Restore(snapshot.Advancement, options.AutoLevel, limits, out var advancement);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = ReactionDomain.Restore(snapshot.Reactions, limits, out var reactions);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = CombatDomain.Restore(snapshot.Combat, snapshot.CombatMode, snapshot.Concealment, hero is not null, out var combat);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // The danger records ask for the hero's map when a link is written: only the finished session does that, and by then it is there.
        failure = GameSessionOwner.ImportDanger(snapshot.Danger, snapshot.Objects.Links, limits, heroMap, out var danger);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        failure = GameSessionOwner.ImportSound(snapshot.Sound, GameRules.For(options.Rules).Sound, options.SoundMapDefault, out var sound);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // MIG12 S3 (schema 70): the saved real and animation stamps; the world milliseconds and the admission reference start fresh.
        if (FrameClockKeeper.Restore(snapshot.Clock.RealMs, snapshot.Clock.AnimationMs).Keeper is not { } frame)
            return Rejected(GameSessionFailure.ClockRejected, ClockFailure.InvalidState);
        var sink = new SessionEventSink();
        failure = ImportEvents(snapshot.Events, hero?.State, life, party, maps, snapshot.Clock, snapshot.Actor.Map.RuntimeMap, sink,
            GameRules.For(options.Rules).Events, spellTable.Runs.Select(run => run.Id).ToHashSet(), out var events);
        if (failure != GameSessionFailure.None) return Rejected(failure);
        // ARC-DEV-289: a spell run before its BEGIN comes with what waits to begin it (a casting goal, a missile, its BEGIN event).
        failure = GameSessionOwner.CheckCastRuns(spellTable, goalTable, snapshot.Flights, snapshot.Events);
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
        read = new()
        {
            Saved = snapshot,
            Options = options,
            Limits = limits,
            Clock = clock.Owner,
            Flags = flags.Owner,
            Frame = frame,
            Random = random,
            EventSink = sink,
            Events = events!,
            Maps = maps,
            Story = story,
            Party = party,
            Hero = hero,
            Scripts = scripts,
            Inventory = inventory,
            Equipment = equipment,
            Durability = durability,
            FoundSchematics = found,
            Effects = effects,
            Experience = experience,
            Advancement = advancement,
            Life = life,
            Reactions = reactions,
            Combat = combat,
            Danger = danger,
            Sound = sound,
            Goals = goalTable,
            Spells = spellTable,
            MaintainBar = maintainBar,
            ObjectFlags = objectFlags,
            TraitArt = traitArt,
            Generators = generators,
            EncounterUses = encounterUses,
            Hotkeys = hotkeys,
            RecentActions = recentActions,
            PendingHistory = pendingHistory,
        };
        return null;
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
        if (saved.NpcLed.Count > GameSessionOwner.MaxNpcFollowers) return GameSessionFailure.BudgetExceeded;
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

    private static GameSessionCreationResult Rejected(GameSessionFailure failure,
        ClockFailure clockFailure = ClockFailure.None, GlobalFlagReason flagReason = GlobalFlagReason.None) =>
        GameSessionOwner.Rejected(failure, clockFailure, flagReason);
}

/// <summary>What a save that passed every check became: the parts <see cref="GameSessionOwner.Restore"/> builds the new session from. It lives for that one call only.</summary>
internal sealed class RestoredSession
{
    public required GameSessionSnapshot Saved { get; init; }
    public required GameSessionRestoreOptions Options { get; init; }
    public required GameSessionLimits Limits { get; init; }
    public required GameClockOwner Clock { get; init; }
    public required GlobalFlagOwner Flags { get; init; }
    public required FrameClockKeeper Frame { get; init; }
    public required SessionRandomState Random { get; init; }
    public required SessionEventSink EventSink { get; init; }
    public required GameEventQueue Events { get; init; }
    public required SessionMapChanges Maps { get; init; }
    public required Story Story { get; init; }
    public required PartyDomain Party { get; init; }
    public required HeroDomain? Hero { get; init; }
    public required ScriptStores Scripts { get; init; }
    public required InventoryDomain Inventory { get; init; }
    public required EquipmentDomain Equipment { get; init; }
    public required DurabilityDomain Durability { get; init; }
    public required ImmutableArray<int> FoundSchematics { get; init; }
    public required EffectDomain Effects { get; init; }
    public required ExperienceDomain Experience { get; init; }
    public required AdvancementDomain Advancement { get; init; }
    public required LifeDomain Life { get; init; }
    public required ReactionDomain Reactions { get; init; }
    public required CombatDomain Combat { get; init; }
    public required DangerDomain Danger { get; init; }
    public required SoundDomain Sound { get; init; }
    public required GoalRunTable Goals { get; init; }
    public required SpellRunTable Spells { get; init; }
    public required MaintainBar MaintainBar { get; init; }
    public required ImmutableSortedDictionary<string, SessionObjectFlags> ObjectFlags { get; init; }
    public required ImmutableSortedDictionary<string, SessionTraitArt> TraitArt { get; init; }
    public required GeneratorBook Generators { get; init; }
    public required IReadOnlyDictionary<int, int> EncounterUses { get; init; }
    public required HotkeyEntry[] Hotkeys { get; init; }
    public required HotkeyEntry[] RecentActions { get; init; }
    public required (SessionMapId Map, ImmutableArray<SectorEvictionRecord> History)? PendingHistory { get; init; }
}
