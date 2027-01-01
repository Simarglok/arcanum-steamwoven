namespace Arcanum.Scripting.Scr;

/// <summary>
/// The SCR switches of the two rule modes (owner decision D8, contract docs/world/rule-modes.md). Each switch is a bug of
/// the original 1.0.7.4 executable confirmed in the verification ledger (ARC-RES-048) with a fix recorded by
/// ARC-SCRIPT-008 under decision D2; the original's behaviour is the <c>true</c> value. Readings of the reconstruction that the
/// original does not share are not switches: divide stores the quotient (X7) and counter writes are masked to a byte (X8) in both modes.
/// </summary>
public sealed record ScrRuleProfile
{
    /// <summary>Stable setting name, <c>steamwoven</c> or <c>original</c>. A profile changed with <c>with</c> is a custom
    /// mix and should get its own name.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// X10 (original bug, 0x444D20): writing a value into a global flag clears the flag's
    /// bit and ORs the whole value shifted to that bit into the flag's 32-flag word, so 2 sets the next flag and a
    /// negative value every higher flag of the word. Steamwoven writes only the value's low bit into the flag, which is
    /// what the original stores in the flag itself.
    /// </summary>
    public bool GlobalFlagWriteSpills { get; init; }

    /// <summary>
    /// X3, tile (original bug, 0x4C0980): after a tile script runs the unmodified record is
    /// stored back, so nothing the script changes about itself persists, "remove this script" included. Steamwoven
    /// writes the changed number, flags and counters back, as it does for objects and sectors.
    /// </summary>
    public bool TileScriptChangesDiscarded { get; init; }

    /// <summary>
    /// TE1 (original bug at the edges, ARC-RES-048): call script in turns its seconds into game milliseconds as a 32-bit
    /// <c>seconds × 1000</c> (0 raised to 1) times 8, which wraps above 536,870 seconds and turns a negative count into a
    /// delay of weeks. Steamwoven computes <c>seconds × 8000</c> without wrapping and reads a negative count as 0 (8 ms,
    /// as the original's 0 seconds).
    /// </summary>
    public bool CallDelayWraps { get; init; }

    /// <summary>
    /// PG3 (original, 0x44B4E0): an object list over a vicinity (focus kind 15) copies only the first <see cref="ScrWorld.VicinityListCap"/>
    /// objects and drops the rest silently, so a crowded view can leave out the plant generator's marker. Steamwoven keeps every object
    /// of the vicinity (ARC-WORLD-081).
    /// </summary>
    public bool VicinityListCapped { get; init; }

    /// <summary>
    /// ARC-WORLD-081 (owner decision 2026-10-28): the original's create object (52, PG1) adds an object every time, and the items the
    /// plant generator creates never decay (ledger ID9), so crossing a sector border again and again piles them up without bound.
    /// Steamwoven creates nothing next to an object that already has <c>CreatedItemRules.Limit</c> created items lying within
    /// <c>CreatedItemRules.Reach</c> tiles of it (the host and the session apply it).
    /// </summary>
    public bool CreatedItemsUnbounded { get; init; }

    /// <summary>
    /// ARC-SCRIPT-4041 (gameplay bug in the installed data, ledger IV115): the wield-off script 30294 of the helmet 8224 call-exes line 6
    /// of its wield-on script 30293, the goto of the adding loop, instead of line 7, where the removal loop starts, so every unwield
    /// leaves the effects 216 the wield added and every rewield adds more. The original runs the line as written (0x44B170); Steamwoven
    /// runs that one call from line 7.
    /// </summary>
    public bool HelmetUnwieldKeepsEffect { get; init; }

    /// <summary>
    /// ARC-SCRIPT-4083 (gameplay bug in the installed data, ledger LLT4): the Crash Site tile script 1779 jumps to
    /// <c>random(0, 2) × 2 + 5</c>, one line before each of its three run-to lines (6, 8, 10), so the creature never runs: line 5 is the
    /// jump itself and lines 7 and 9 return. The original runs the jump as computed; Steamwoven makes that one jump land one line later.
    /// </summary>
    public bool CreatureRunTileNeverRuns { get; init; }

    /// <summary>
    /// ARC-SCRIPT-5301 (gameplay bug, ledger TG10, owner decision 2026-12-22): the dialog action opens the talk inside the run, so the first
    /// NPC line's <c>lf</c> and <c>lc</c> writes are done when the run ends; a point-9 run on that same NPC that changed its local flags or
    /// counters then stores its working copy (0x441980) over them. The original loses those writes; Steamwoven keeps them. Read from the
    /// exports, not run: no function oracle covers 0x441980, 0x567460 or the dialog action (ledger TG10).
    /// </summary>
    public bool DialogEndStoreOverwritesFirstLine { get; init; }

    /// <summary>
    /// ARC-MAGIC-5646 (gameplay bug in the installed data, ledger VL11): the tile script 1387 completes quest 1079 only for a PC its loop over the critters in vicinity meets before any NPC, and the list has the critter that entered the
    /// sector last first, so a follower that walks behind the hero into the sector keeps the quest from being completed. The original lists them so in every run (0x440B40, 0x4E3A70); Steamwoven puts the PC first of its sector in the
    /// run of a tile script (for the other 21 installed tile scripts that read the list the PC's place changes nothing). Every other run keeps the original's order in both modes.
    /// </summary>
    public bool TileVicinityKeepsEntryOrder { get; init; }

    /// <summary>
    /// A reply that hands the word to a companion runs a script loop over everyone in the vicinity, 10 tiles around the one who spoke, for the critter of his name. A companion who lags farther behind is
    /// not in it: the talk ends, and an NPC whose heartbeat asks for the talk begins it anew until the companion has come near (the assassin at the way out of the Crash Site and Virgil). In Steamwoven the companion hears his word wherever
    /// he stands on the map, and finds the one he hands it back to; he walks up while he talks. A word he cannot take at once waits for him.
    /// </summary>
    public bool FarCompanionMissesHisWord { get; init; }

    /// <summary>
    /// Virgil's scripts after his death in the party (ledger R6934): his thanks name a line his dialog lacks, so one space is floated; after Caladon he gets the words of his first self and that self's dialog, while the script written for
    /// his later self is given by nobody; and a fight before the talk takes the thanks or the offer to return away. Steamwoven says the thanks, gives the later self its own words and dialog, and lets the talk outlast a fight
    /// (<see cref="ScrRepairs"/>).
    /// </summary>
    public bool RaisedVirgilLosesHisWords { get; init; }

    /// <summary>
    /// Slips in the scripts of three companions after their raise (ledger R6935): Dante's offer opens again when he has taken it, and its local flag then holds him to one line for good; Waromon, left behind, gives the thanks of a follower and
    /// never makes his offer; Torian Kel's thanks float over everybody near. Steamwoven has them speak as the other companions do (<see cref="ScrRepairs"/>). The slip of Magnus and Raven is in their dialog files
    /// (<see cref="Arcanum.Data.Fixes.DataFixProfile.RaisedCompanionRefusalForgotten"/>).
    /// </summary>
    public bool RaisedCompanionOfferSlips { get; init; }

    /// <summary>
    /// The raise script of Loghaire sets the flag of his death once more (ledger R6933), so the ending shows the slide of a dead king while he lives. Steamwoven takes the flag off at his raise (<see cref="ScrRepairs"/>).
    /// </summary>
    public bool RaisedLoghaireCountsAsDead { get; init; }

    /// <summary>
    /// The spirits of 13 companions, of Dr. Tristan Fenwick and of Elder Joachim say the general line of the dead, though their dialog scripts have words for them: the files lack the death speech flag (ledger R6955). Steamwoven has them say those
    /// words (<see cref="ScrSpirits"/>), and Joachim's second answer is his own line, not a reply of the hero's (<see cref="ScrRepairs"/>).
    /// </summary>
    public bool SpiritWordsUnheard { get; init; }

    /// <summary>
    /// The scripts written for the raise of four people do not work where the data has them (ledger R6956): Vollinger's refuses every raise, Jyheirad's asks for his thanks while he is still dead, and those of Sogg Mead Mug and Gilbert Bates
    /// stand nowhere. Steamwoven raises Vollinger and has all four say their words (<see cref="ScrPlacements"/>, <see cref="ScrRepairs"/>, <see cref="ScrSpirits"/>).
    /// </summary>
    public bool RaiseScriptsMisplaced { get; init; }

    /// <summary>
    /// Elder Joachim's spirit in the hideout under Caladon, asked again, says its last line, and then the window of the living man opens: the installed script 1912 has no return after the line (ledger R6924-2). In Steamwoven the spirit says the
    /// line and is silent, as every other (<see cref="ScrRepairs"/>).
    /// </summary>
    public bool SpokenOutJoachimGreetsAsAlive { get; init; }

    /// <summary>Recorded fixes; the default setting.</summary>
    public static readonly ScrRuleProfile Steamwoven = new() { Name = "steamwoven" };

    /// <summary>The retail behaviour.</summary>
    public static readonly ScrRuleProfile Original = new() { Name = "original", GlobalFlagWriteSpills = true, TileScriptChangesDiscarded = true, CallDelayWraps = true,
        VicinityListCapped = true, CreatedItemsUnbounded = true, HelmetUnwieldKeepsEffect = true,
        CreatureRunTileNeverRuns = true, DialogEndStoreOverwritesFirstLine = true, TileVicinityKeepsEntryOrder = true, FarCompanionMissesHisWord = true, RaisedVirgilLosesHisWords = true,
        RaisedCompanionOfferSlips = true, RaisedLoghaireCountsAsDead = true, SpiritWordsUnheard = true, RaiseScriptsMisplaced = true, SpokenOutJoachimGreetsAsAlive = true };

    /// <summary>Both settings, default first.</summary>
    public static IReadOnlyList<ScrRuleProfile> All { get; } = new[] { Steamwoven, Original };

    /// <summary>The setting with this name, or null when there is none.</summary>
    public static ScrRuleProfile? FromName(string? name) => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
