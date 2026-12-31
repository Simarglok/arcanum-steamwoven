using Arcanum.Input;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>The answer to one quick save. <see cref="Status"/> is the HUD line.</summary>
public sealed record AreaQuickSaveResult(bool Saved, SaveSlotWriteResult? Write, GameSessionFailure PlaceFailure, string Status,
    GameSaveWriteResult? Library = null);

/// <summary>The answer to one quick load. On success <see cref="Owner"/> is a new session the caller adopts;
/// on any failure there is no owner and the caller's session was not touched.</summary>
public sealed record AreaQuickLoadResult(GameSessionOwner? Owner, SaveSlotReadResult? Read, GameSessionFailure RestoreFailure, string Status);

/// <summary>ARC-DEV-4423: why a save or load is refused before the session is touched.</summary>
public enum QuickBusy { None, NoActor, Lifecycle, TransferPending, MapLoading, LoadPending }

/// <summary>Why the player's quick save is refused before anything closes (<see cref="AreaQuickSave.KeyRefusal"/>).</summary>
public enum QuickSaveRefusal { None, HeroDead, AnotherTurn, Busy }

/// <summary>ARC-DEV-4423: the facts of the host <see cref="AreaQuickSave.Busy"/> decides from.</summary>
public readonly record struct SaveBusyFacts(bool HasActor, bool Lifecycle, bool MapLoading, bool LoadPending, bool TransferPending);

/// <summary>
/// ARC-WORLD-011 quick save and quick load (the original F7 and F8, one slot, no save list). A save records the
/// actor's committed cell and facing in the session (<see cref="GameSessionOwner.PlaceActor"/>), captures the whole
/// session and writes it atomically to the slot; the in-flight step, a click route and other host state are not
/// saved. The placement stays recorded when the write then fails: it only mirrors where the actor already stands,
/// and the previous save file is kept. A load reads and decodes the slot, lets the host refuse a placement it cannot stand the actor on, then
/// restores a new owner. The load continues the saved playthrough: it takes the save's world id, while the module
/// id and the exact clock profile must equal the running session's, so a save from another module or other source
/// data is refused before anything changes. The slot and the codec carry every snapshot section, so a domain added
/// to the session snapshot is saved and loaded here unchanged. Caller-serialized; no Godot.
/// </summary>
public static class AreaQuickSave
{
    /// <summary>ARC-DEV-4423: why the host cannot save or load now, from the facts it holds: the first that applies, in this order.</summary>
    public static QuickBusy Busy(SaveBusyFacts facts) =>
        !facts.HasActor ? QuickBusy.NoActor
        : facts.Lifecycle ? QuickBusy.Lifecycle
        : facts.MapLoading ? QuickBusy.MapLoading
        : facts.LoadPending ? QuickBusy.LoadPending
        : facts.TransferPending ? QuickBusy.TransferPending
        : QuickBusy.None;

    /// <summary>R6914-6: a quick save of the player's is refused first and closes the open windows only then: a dead hero, another participant's turn in a round,
    /// and what makes the host itself busy (project).</summary>
    public static QuickSaveRefusal KeyRefusal(bool heroDead, bool anotherHasTheTurn, QuickBusy busy) =>
        heroDead ? QuickSaveRefusal.HeroDead
        : anotherHasTheTurn ? QuickSaveRefusal.AnotherTurn
        : busy != QuickBusy.None ? QuickSaveRefusal.Busy
        : QuickSaveRefusal.None;

    public static string Describe(QuickSaveRefusal refusal, QuickBusy busy) => refusal switch
    {
        QuickSaveRefusal.HeroDead => "the hero is dead",
        QuickSaveRefusal.AnotherTurn => "another participant has the turn",
        _ => Describe(busy),
    };

    public static string Describe(QuickBusy busy) => busy switch
    {
        QuickBusy.NoActor => "no area actor",
        QuickBusy.Lifecycle => "reset/reload in progress",
        QuickBusy.TransferPending => "map transfer pending",
        QuickBusy.MapLoading => "another map is loading",
        QuickBusy.LoadPending => "a load is starting",
        _ => "ready",
    };

    /// <summary>ARC-SCRIPT-3613, ARC-DEV-4423: what the host and its AI still hold for a later frame that no save holds, or null (<see cref="SettleHeldWork"/>'s host queues).</summary>
    public static string? HostWaiting(bool createdInventory, bool npcTeleport, bool tileScript) =>
        createdInventory ? CreatedInventoryWaiting : npcTeleport ? NpcTeleportWaiting : tileScript ? TileScriptWaiting : null;

    public static AreaQuickSaveResult Save(GameSessionOwner session, ActorPlacement actor, GameSessionSaveSlot slot)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(slot);
        if (SessionWaiting(session) is { } waiting) return new(false, null, GameSessionFailure.None, "quick save refused: " + waiting);
        var placed = session.PlaceActor(session.Version, actor);
        if (placed.Disposition == GameSessionDisposition.Rejected)
            return new(false, null, placed.Failure, $"quick save refused: actor placement {placed.Failure}");
        var write = slot.Write(session.Capture());
        return write.Saved
            ? new(true, write, GameSessionFailure.None,
                $"quick saved: map {actor.Map.RuntimeMap} cell ({actor.Cell.X},{actor.Cell.Y}), session rev {session.Version.Revision}")
            : new(false, write, GameSessionFailure.None, $"quick save FAILED ({write.Failure} {write.Detail}); the previous save is kept");
    }

    /// <summary>ARC-UI-010: a save into the save list. <paramref name="name"/> is the save to write (the auto slot for F7, an existing
    /// save the player agreed to overwrite) or null for a new numbered save. The placement is recorded as for a quick save; the summary
    /// is built after it, so it names the saved place. A details or preview write that fails after the snapshot is written still saves.</summary>
    public static AreaQuickSaveResult Save(GameSessionOwner session, ActorPlacement actor, GameSaveLibrary library, string? name,
        Func<GameSessionOwner, GameSaveSummary> summary, byte[]? thumbnail = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(summary);
        if (SessionWaiting(session) is { } waiting) return new(false, null, GameSessionFailure.None, "save refused: " + waiting);
        var placed = session.PlaceActor(session.Version, actor);
        if (placed.Disposition == GameSessionDisposition.Rejected)
            return new(false, null, placed.Failure, $"save refused: actor placement {placed.Failure}");
        var details = summary(session);
        var write = name is null ? library.Create(session.Capture(), details, thumbnail) : library.Write(name, session.Capture(), details, thumbnail);
        if (!write.Saved)
            return new(false, write.Snapshot, GameSessionFailure.None, $"save FAILED ({Describe(write)}); the previous save is kept", write);
        var where = $"map {actor.Map.RuntimeMap} cell ({actor.Cell.X},{actor.Cell.Y}), session rev {session.Version.Revision}";
        var verb = write.Name == GameSaveLibrary.AutoName ? "quick saved" : "saved " + write.Name;
        return new(true, write.Snapshot, GameSessionFailure.None, $"{verb}: {where}" + (write.Warning is null ? "" : $" (warning: {write.Warning})"), write);
    }

    /// <summary>ARC-SCRIPT-3599: why a save is refused while a committed item move waits for the host.</summary>
    public const string ItemRunsWaiting = "an item script's effects are not applied yet";

    /// <summary>ARC-SCRIPT-3613: why a save is refused while an NPC's change of place waits: the session's one slot is in no save.</summary>
    public const string NpcTeleportWaiting = "an NPC's teleport is not made yet";

    /// <summary>ARC-SCRIPT-3613: why a save is refused while a critter a run created still waits for its inventory (the barter data is loading, or its map is not shown).</summary>
    public const string CreatedInventoryWaiting = "a created critter's inventory is not generated yet";

    /// <summary>ARC-SCRIPT-3613: why a save is refused while the tile script of a created or teleported critter waits (a conversation is open, or the tile scripts go on creating).</summary>
    public const string TileScriptWaiting = "the tile script of a created or teleported critter has not run yet";

    /// <summary>ARC-SCRIPT-3613: why a save is refused when a tile script run for it opened a conversation (F7 does nothing in one).</summary>
    public const string TileScriptOpenedConversation = "a tile script opened a conversation";

    /// <summary>ARC-SCRIPT-3599: the most passes <see cref="SettleHeldWork"/> makes: applying one hand-up or tile script may leave more work.</summary>
    public const int MaxSettlePasses = 8;

    /// <summary>ARC-SCRIPT-3613: the most NPC changes of place one pass of the host makes (one per request, as the frames make them).</summary>
    public const int MaxChangesOfPlacePerPass = 512;

    /// <summary>What the session holds for the host that no save holds (the writers refuse it), or null.</summary>
    public static string? SessionWaiting(GameSessionOwner session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.HasUnappliedItemRunEffects ? ItemRunsWaiting
            : session.QueryChangeOfPlace() is { IsPlayerCharacter: false } ? NpcTeleportWaiting : null;
    }

    /// <summary>
    /// ARC-SCRIPT-3599, ARC-SCRIPT-3613: before a save, has the host do what applied script runs left for a later frame, which no save holds (<see cref="SessionWaiting"/>, and the host's own queues,
    /// <paramref name="hostWaiting"/>): a save taken before that frame would keep a run's flags and quests and lose the rest. <paramref name="apply"/> is one pass of the host's frame steps; it is
    /// repeated while something is left, at most <see cref="MaxSettlePasses"/> times. Null when nothing is left; otherwise why the save is refused. A pass may start a map transfer, so the caller
    /// asks again whether it may save.
    /// </summary>
    public static string? SettleHeldWork(GameSessionOwner session, Action apply, Func<string?>? hostWaiting = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(apply);
        string? Waiting() => SessionWaiting(session) ?? hostWaiting?.Invoke();
        var waiting = Waiting();
        for (var pass = 0; pass < MaxSettlePasses && waiting is not null; pass++) { apply(); waiting = Waiting(); }
        return waiting;
    }

    public static string Describe(GameSaveWriteResult write) => write.Failure switch
    {
        GameSaveFailure.SlotNumbersExhausted => "no free save number below 9999; delete or overwrite a save",
        GameSaveFailure.SnapshotFailed => $"{write.Snapshot?.Failure} {write.Snapshot?.Detail}",
        _ => $"{write.Failure} {write.Detail}",
    };

    /// <param name="placementRefusal">The host's reason it cannot stand the actor at the saved placement
    /// (map not loaded, cell not admitted), or null when it can.</param>
    /// <param name="mapSound">The default music and ambient pair of the saved actor's map (ARC-WORLD-040: the original opens
    /// the map before it loads the sound state), or null when the host has no sound catalogue.</param>
    /// <param name="heroTables">ARC-UI-011: a ready hero load whose game-wide experience and auto-level data a save with a hero
    /// takes when the running session has none (the main menu's placeholder session); null keeps the running session's.</param>
    public static AreaQuickLoadResult Load(GameSessionSaveSlot slot, GameSessionOwner current, Func<ActorPlacement, string?> placementRefusal,
        Func<ActorPlacement, SessionMapSound?>? mapSound = null, AreaHeroLoad? heroTables = null)
    {
        ArgumentNullException.ThrowIfNull(slot);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(placementRefusal);
        var read = slot.Read();
        if (read.Snapshot is not { } snapshot) return new(null, read, GameSessionFailure.None, "quick load FAILED: " + Describe(read));
        if (placementRefusal(snapshot.Actor) is { } refusal)
            return new(null, read, GameSessionFailure.None,
                $"quick load REFUSED: saved actor on map {snapshot.Actor.Map.RuntimeMap} cell ({snapshot.Actor.Cell.X},{snapshot.Actor.Cell.Y}): {refusal}");
        var options = new GameSessionRestoreOptions(new(snapshot.Identity.World, current.Flags.Binding.Identity.Module),
            current.QueryClockSnapshot().ProfileBinding, new(Guid.NewGuid()), current.Limits, current.Rules.Mode,
            current.Experience ?? HeroTable(snapshot, heroTables)?.Experience, current.Difficulty, current.AutoLevel ?? HeroTable(snapshot, heroTables)?.AutoLevel,
            mapSound?.Invoke(snapshot.Actor), current.Reputations, current.QueryRandom());
        var restored = GameSessionOwner.Restore(snapshot, options);
        if (restored.Owner is null)
            return new(null, read, restored.Failure, "quick load REFUSED: " + Describe(restored.Failure));
        // The player's options are the game's, not the save's: the loaded session goes on with those of the running one.
        restored.Owner.SelectRules(current.Rules);
        var actor = restored.Owner.QueryActor();
        return new(restored.Owner, read, GameSessionFailure.None,
            $"quick loaded: map {actor.Map.RuntimeMap} cell ({actor.Cell.X},{actor.Cell.Y}), session rev {restored.Owner.Version.Revision}");
    }

    /// <summary>
    /// ARC-MAGIC-1724 (the recorded limit (a) of ARC-MAGIC-1700): a hero loaded from a save of schema 98 or before has no stored age (stat 25: the TraitIdx component treats it as not read), and no build could have
    /// changed it before schema 99, so it is still its prototype's: this stores the age of <paramref name="tables"/> (the hero's own pre-made or new-character load, read as at its creation) through
    /// <see cref="GameSessionOwner.WriteHeroAge"/>. Nothing happens (null) for a session without a hero, a hero whose age is stored, tables that are not ready or are another prototype's, or a prototype without an age.
    /// </summary>
    /// <returns>A one-line account of what was written or why nothing could be, or null when there was nothing to do.</returns>
    public static string? FillHeroAge(GameSessionOwner loaded, AreaHeroLoad? tables)
    {
        ArgumentNullException.ThrowIfNull(loaded);
        if (loaded.QueryHero() is not { } hero || loaded.QueryHeroStoredAge() is not null) return null;
        if (tables is not { Status: AreaHeroStatus.Ready, Definition: { } definition } || definition.Prototype != hero.Prototype)
            return "hero age not read: the hero's prototype tables are not available (stat 25 stays not ready for it)";
        if (definition.Age is not { } age) return "hero age not read: the prototype has none (stat 25 stays not ready for it)";
        var written = loaded.WriteHeroAge(loaded.Version, age);
        return written.Disposition == GameSessionDisposition.Changed
            ? $"hero age {age} read from its prototype (a save without a stored age)"
            : $"hero age not stored: {written.Disposition} {written.Failure}";
    }

    /// <summary>ARC-WORLD-120: true when <paramref name="cell"/> lies in one of the shown map's core sectors. A map too large to load
    /// whole shows a window of sectors around the actor (ARC-RENDER-024), and a save on that map but beyond the window is loaded with
    /// the window moved to its cell, as a save on another map is loaded with that map, instead of being refused as not admitted.</summary>
    public static bool InShownSectors(IEnumerable<Arcanum.Data.Area.AreaSectorCoordinate> coreSectors, Arcanum.Simulation.Movement.CellCoord cell)
    {
        ArgumentNullException.ThrowIfNull(coreSectors);
        if (cell.X < 0 || cell.Y < 0) return false;
        var (x, y) = (cell.X >> 6, cell.Y >> 6);
        return coreSectors.Any(sector => sector.X == x && sector.Y == y);
    }

    private static AreaHeroLoad? HeroTable(GameSessionSnapshot snapshot, AreaHeroLoad? tables) =>
        snapshot.Hero is not null && tables is { Status: AreaHeroStatus.Ready } ? tables : null;

    public static string Describe(SaveSlotReadResult read) => read.Failure switch
    {
        SaveSlotFailure.None => "read",
        SaveSlotFailure.NoSave => "no save yet (F7 saves)",
        SaveSlotFailure.TooLarge => "the save file is too large (" + read.Detail + ")",
        SaveSlotFailure.ReadFailed => "the save file could not be read (" + read.Detail + ")",
        SaveSlotFailure.NotUtf8 => "the save file is damaged (not UTF-8)",
        SaveSlotFailure.Corrupt when read.DecodeFailure == SnapshotDecodeFailure.UnsupportedSchema =>
            "the save was written by an incompatible version (" + read.Detail + ")",
        SaveSlotFailure.Corrupt when read.DecodeFailure == SnapshotDecodeFailure.WrongFormat => "the file is not a session save (" + read.Detail + ")",
        SaveSlotFailure.Corrupt => "the save file is damaged (" + read.Detail + ")",
        _ => read.Failure + " " + read.Detail,
    };

    public static string Describe(GameSessionFailure failure) => failure switch
    {
        GameSessionFailure.WrongModule => "the save belongs to another module (WrongModule)",
        GameSessionFailure.IncompatibleClockProfile => "the save was made with other game data (IncompatibleClockProfile)",
        GameSessionFailure.UnsupportedSchema => "the save was written by an incompatible version (UnsupportedSchema)",
        GameSessionFailure.BudgetExceeded => "the save exceeds this session's limits (BudgetExceeded)",
        _ => "the save state was not accepted (" + failure + ")",
    };
}

public enum QuickKeyAction
{
    /// <summary>Not F7/F8: the key keeps its other routing.</summary>
    NotQuickKey,
    /// <summary>F7/F8 with nothing to do now (echo, a press that armed, a release that was not armed).</summary>
    None,
    /// <summary>F7/F8 under the palette, a dialog or UI focus: the HUD says it was ignored.</summary>
    Ignored,
    Save,
    Load,
}

/// <summary>
/// ARC-WORLD-011 F7/F8 key gate. The original acts on key release; here a key acts on its release only when its
/// fresh press and its release both came while world input was allowed (focused window, no palette, dialog or UI
/// focus). Echo repeats do nothing. A press of the other quick key re-arms the gate for that key. Modifiers are
/// not checked (the source's handling of modified F7/F8 is not verified). Caller-serialized; no Godot.
/// </summary>
public sealed class QuickKeyGate
{
    public WorldKey? Armed { get; private set; }

    public QuickKeyAction Route(WorldKey key, bool pressed, bool echo, bool allowed)
    {
        if (key is not (WorldKey.F7 or WorldKey.F8)) return QuickKeyAction.NotQuickKey;
        if (echo) return QuickKeyAction.None;
        if (pressed)
        {
            Armed = allowed ? key : null;
            return allowed ? QuickKeyAction.None : QuickKeyAction.Ignored;
        }
        var armed = Armed == key;
        Armed = null;
        if (!armed) return QuickKeyAction.None;
        if (!allowed) return QuickKeyAction.Ignored;
        return key == WorldKey.F7 ? QuickKeyAction.Save : QuickKeyAction.Load;
    }

    /// <summary>Forget an armed key at a lifecycle boundary.</summary>
    public void Reset() => Armed = null;
}
