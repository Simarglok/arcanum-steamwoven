namespace Arcanum.Session;

/// <summary>
/// The game-lifecycle settings of owner decision D8 (docs/world/rule-modes.md): what a load keeps and what follows the end
/// of a game. Each switch keeps the retail behaviour where Steamwoven adds to it at the owner's request.
/// </summary>
public sealed record LifecycleRuleProfile
{
    /// <summary>Stable setting name, <c>steamwoven</c> or <c>original</c>; a profile changed with <c>with</c> is a custom mix
    /// and should get its own name.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// Ledger PD8: after the hero's death slides the original resets the game to the main menu at once, with no window and no
    /// choice (a load is the main menu's). Steamwoven first asks, in a box like the original's quit box, whether to load the newest
    /// save; No (or no save at all) resets as the original (a project addition the owner asked for, ARC-UI-028).
    /// </summary>
    public bool DeathResetsToMainMenu { get; init; }

    /// <summary>
    /// Gap review GI6 (PS14, PS32): the original never saves its random generator (the Random module has no save or load hook;
    /// it is seeded once from the clock at start-up), so a load goes on with the generator the running process already had
    /// and every later draw differs from the save's own continuation. Under this switch a restore takes the host's running
    /// generator (<see cref="GameSessionRestoreOptions.LoadRandom"/>) in place of the saved one. Steamwoven restores the saved
    /// seed and position, so a reload repeats the same results and save-scumming does not help (owner decision 2026-11-04,
    /// ARC-RES-088; ARC-DEV-077). The original's one saved roll, the skill module's pre-rolled gambling value, is a separate
    /// datum and stays in both modes once the session holds it.
    /// </summary>
    public bool LoadKeepsRunningRandom { get; init; }

    /// <summary>
    /// Gap review GR36 (OM30, OM31, FM7), owner decision GQ7 B (2026-11-04, ARC-RES-088; ARC-DEV-095): a link from an object of map A to an object
    /// that has since left for another map (an NPC's focus, who hit it last, who it flees from, its enemy list naming a companion who went
    /// away) becomes null in the original when A opens again, because the target's handle is not found among the objects then loaded; the group
    /// that travels with the hero arrives together and rebinds. Under this switch the session erases such a link when the hero's map opens
    /// (a change of place, a load). Steamwoven keeps the identity: the link stays, and the NPC can take up the fight when the target returns.
    /// </summary>
    public bool OpeningMapNullsLinksToLeftObjects { get; init; }

    /// <summary>
    /// Ledger CX4, CX7 (ARC-DEV-104, a bug of the game): a sector that loads again folds with the wake-up marker when it was away 3,000 ms of
    /// game time or more, but the original's elapsed time (0x45A7D0) subtracts the day and millisecond words of the clock without a borrow, so
    /// any return on another game day folds, a return across midnight after a moment too: its NPCs are put back on their waypoints or
    /// standpoints and run script point 10. Under this switch the session keeps that; Steamwoven folds after 3 s of true elapsed time
    /// (<see cref="Arcanum.Simulation.Residency.SectorCacheRules.FoldDueAfter"/>).
    /// </summary>
    public bool FoldOnDayChange { get; init; }

    /// <summary>
    /// Ledger CX10 (ARC-DEV-106, a bug of the game): the sector module's save hook (0x4D1150) appends a record, stamped with the save's time, for
    /// every loaded sector that has none, to the <b>live</b> eviction history, not to a copy for the file, and the sector stays loaded. When it is
    /// evicted later the history holds two records of it (the free checks no duplicate), and its next load takes the older one, the save's: the
    /// time away is then measured from the save, not from the eviction, so a sector evicted and reloaded within 3 s folds after any save made 3 s
    /// or more before. Under this switch a save (<see cref="GameSessionOwner.Capture"/>) stamps the loaded sectors in the session's history too;
    /// Steamwoven stamps them in the saved copy only, which is what a load needs (a sector the file lists is not away), and measures every time
    /// away from the real eviction.
    /// </summary>
    public bool SaveStampsLoadedSectors { get; init; }

    /// <summary>
    /// Ledger CP12 (RL15, RL22, R3 Q5; ARC-DEV-114): a non-player object sent to another map without the hero leaves a destroyed, extinct live copy
    /// behind and arrives as a new record with no events, so the timers that named it die when the dispatcher finds their object destroyed (the AI
    /// tick goes in both settings: the object loses its AI events as it leaves, FM6). Under this switch the session drops the events that name only the NPC
    /// (its life timers, a wait timer, a restock timer; not spell runs). Steamwoven keeps them: they move with the NPC to the map it arrives on, parked there until the hero is
    /// on that map, as the session's one-map rule for an NPC's timers already does.
    /// </summary>
    public bool NonPlayerMoveDropsEvents { get; init; }

    /// <summary>
    /// Ledger RL21 (ARC-DEV-116): the one request slot takes a non-player's request over a pending non-player's, so two NPCs asked to change place before
    /// the next ping (two former followers that went home in the same fold of a map) lose the first: only the last goes. Under this switch an NPC's request
    /// is made at once and overwrites the pending one. Steamwoven holds the requests of NPCs and makes them one per frame, so every former follower goes home.
    /// </summary>
    public bool NonPlayerRequestsOverwriteEachOther { get; init; }

    /// <summary>
    /// Ledger R5759-3, R6292-1 (a gameplay slip of the game): the sector fold (0x4F7940) switches night scenery on by the hour and the tile without asking whether it is broken and waits for its respawn, which the hourly
    /// refresh (0x4DDD90) does ask. Under this switch a broken night lamp stands and burns again after its sector loads by night or on an indoor tile. Steamwoven keeps it away until its respawn event.
    /// </summary>
    public bool SectorLoadReturnsBrokenNightScenery { get; init; }

    /// <summary>The original with every recorded fix and addition; the default setting.</summary>
    public static readonly LifecycleRuleProfile Steamwoven = new() { Name = "steamwoven" };

    /// <summary>The retail 1.0.7.4 behaviour.</summary>
    public static readonly LifecycleRuleProfile Original = new() { Name = "original", DeathResetsToMainMenu = true, LoadKeepsRunningRandom = true, OpeningMapNullsLinksToLeftObjects = true,
        FoldOnDayChange = true, SaveStampsLoadedSectors = true, NonPlayerMoveDropsEvents = true, NonPlayerRequestsOverwriteEachOther = true, SectorLoadReturnsBrokenNightScenery = true };

    /// <summary>Both settings, default first.</summary>
    public static IReadOnlyList<LifecycleRuleProfile> All { get; } = new[] { Steamwoven, Original };

    /// <summary>The setting with this name, or null when there is none.</summary>
    public static LifecycleRuleProfile? FromName(string? name) =>
        All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
