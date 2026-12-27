namespace Arcanum.Session;

/// <summary>
/// The sound rule settings of owner decision D8 (docs/world/rule-modes.md). Each switch is a bug of the original game
/// confirmed in its executable (audio study).
/// </summary>
public sealed record SoundRuleProfile
{
    public required string Name { get; init; }

    /// <summary>
    /// Ledger SN18: a save made while combat music plays stores empty slots; on load the combat flag defers that empty pair
    /// over the saved pre-combat pair, so combat stays silent and leaving it restores silence, as the retail executable does
    /// (save 0x41B1D0, load 0x41B0F0). Steamwoven keeps the saved pre-combat pair.
    /// </summary>
    public bool CombatSaveLosesSchemes { get; init; }

    /// <summary>
    /// Ledger SN14: a scheme sound's hour window is inclusive and never wraps, so a reversed window (20 installed night
    /// entries such as <c>19-0</c>) never plays, as the retail executable does (0x41BAF0). Steamwoven runs it past midnight.
    /// The scheme player reads it (ARC-UI-041).
    /// </summary>
    public bool HourWindowsNeverWrap { get; init; }

    /// <summary>
    /// Ledger SN23: a weapon hit falls back to the material sound only when its id is in no sound table; an id held with an
    /// empty record counts as held and plays nothing, so 128 installed weapons hit silently, as the retail executable does
    /// (0x4F0BF0). Steamwoven lets an empty record fall back too. The viewer's cue player reads it (ARC-UI-042).
    /// </summary>
    public bool EmptyHitRecordSilent { get; init; }

    /// <summary>
    /// Ledger SN40: a movie played during combat music saves the empty slots, and the unlock's request replaces the saved
    /// pre-combat pair with them, so leaving combat restores silence, as the retail executable does (0x41C610, 0x41C660,
    /// 0x41BD50). Steamwoven keeps the saved pre-combat pair.
    /// </summary>
    public bool CombatMovieLosesSchemes { get; init; }

    /// <summary>
    /// Ledger R5757-2: a journey over the world map empties the scheme slots and its end asks for none, so a landing in the
    /// sector it began in, or in one whose record is 0/0, stays silent until a later sector, script or map asks, as in the
    /// retail executable (0x5615D0, 0x4F2330). Steamwoven plays the landing map's schemes as its opening does.
    /// </summary>
    public bool JourneyLosesSchemes { get; init; }

    /// <summary>
    /// Ledger R5771-3: the distance to a looping scenery decides its sound only when its loop begins, i.e. when its sector loads
    /// (0x42DA50), so one that lay beyond its range then stays silent for a player who walks up to it. Steamwoven decides it
    /// again at every step of the player character: the sound begins within the range and ends beyond it.
    /// </summary>
    public bool SceneryLoopSoundDecidedAtBeginOnly { get; init; }

    /// <summary>
    /// Ledger R5771-5: switching a scenery off leaves its loop and its sound alone, so a street lamp that burnt at night crackles on
    /// unseen by day (0x43D0E0). Steamwoven lets a scenery sound only while it is there.
    /// </summary>
    public bool SwitchedOffSceneryKeepsSounding { get; init; }

    public static readonly SoundRuleProfile Steamwoven = new() { Name = "steamwoven" };
    public static readonly SoundRuleProfile Original = new()
    {
        Name = "original", CombatSaveLosesSchemes = true, HourWindowsNeverWrap = true, EmptyHitRecordSilent = true, CombatMovieLosesSchemes = true,
        JourneyLosesSchemes = true,
        SceneryLoopSoundDecidedAtBeginOnly = true, SwitchedOffSceneryKeepsSounding = true,
    };
    public static IReadOnlyList<SoundRuleProfile> All { get; } = new[] { Steamwoven, Original };
    public static SoundRuleProfile? FromName(string? name) => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
