namespace Arcanum.Session;

/// <summary>
/// The interface settings of owner decision D8 (docs/world/rule-modes.md): what the game shows the player where the original
/// shows something that does not match what it does.
/// </summary>
public sealed record InterfaceRuleProfile
{
    /// <summary>Stable setting name, <c>steamwoven</c> or <c>original</c>; a profile changed with <c>with</c> is a custom mix
    /// and should get its own name.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// Ledger CUA1 (ARC-UI-056): in combat mode the original's cursor refresh (0x553990) shows the called-shot cursor by the held
    /// key, <c>,</c> the head (art 818), <c>.</c> the leg picture (819) and <c>/</c> the arm picture (820), while the attack aims
    /// <c>.</c> at the arm (location 2) and <c>/</c> at the leg (location 3, ledger FA4). Steamwoven shows the picture of the
    /// location the attack aims at.
    /// </summary>
    public bool CalledShotCursorsSwapped { get; init; }

    /// <summary>
    /// Ledger CH6 (ARC-UI-1114): the original's combat interface shows no turn order, no list of participants and no name of whoever
    /// acts (only the action-point lamps and, on another participant's subturn, three running lights). Steamwoven adds a list of the
    /// round's participants with the current one marked (owner decision 2026-10-28, a Steamwoven addition); Original hides it.
    /// </summary>
    public bool TurnOrderListHidden { get; init; }

    /// <summary>
    /// ARC-UI-2019: the original's dialog reads only mouse messages (dialog-conversation-runtime, F0): it shows no digit before a reply
    /// and a digit key chooses nothing. Steamwoven adds the number of each reply (as the diagnostic panel always drew it) and the choice of
    /// a reply by its digit key (a Steamwoven addition, owner request 2026-11-14); Original keeps neither.
    /// </summary>
    public bool DialogRepliesUnnumbered { get; init; }

    /// <summary>
    /// ARC-UI-2025, ledger DH3: the original's dialog reply band picks the pressed row as y / 20 although the rows are drawn every 19 px, so the
    /// click bands of the lower rows lie up to 4 px lower than the rows seen (an arithmetic slip of the original, never an intended
    /// feature). Steamwoven picks the row whose drawn pixels the pointer is on (owner classification proposed with the fix, 2026-11-14);
    /// Original keeps the slip.
    /// </summary>
    public bool DialogReplyRowsDrift { get; init; }

    /// <summary>
    /// Ledger OH24 (ARC-UI-4072): a text written centred into the message window (0x550A10 with flags 0xC) that holds one word wider
    /// than the area, with no space or hyphen to break at, is not drawn at all, so a typed map note of that kind vanishes. Steamwoven
    /// breaks the word by characters at the area's width (a gameplay bug of the original, owner decision 2026-12-04); Original draws nothing.
    /// </summary>
    public bool WideWordBlanksWrittenText { get; init; }

    /// <summary>
    /// Ledger HK14 (ARC-UI-5240): the hot key bar's small lamp (art 182) is a button nothing reads, and its lit art 183 is never shown.
    /// Steamwoven lights it while the key that makes a hot key use its item on the hero (Shift, ledger HK1) is held (a Steamwoven addition,
    /// owner decision 2026-12-22); Original keeps it unlit.
    /// </summary>
    public bool HotkeyLampNeverLit { get; init; }

    /// <summary>
    /// ARC-MAGIC-5564, ledger SPM6: the original says nothing when it refuses the player's cast for too few action points in a turn-based round.
    /// Steamwoven posts one line to the message window (a Steamwoven addition, owner decision 2026-12-24); Original keeps the silence.
    /// </summary>
    public bool CastActionPointRefusalSilent { get; init; }

    /// <summary>
    /// ARC-UI-5430, ledger CHW29: on the character sheet's technology and spells pages a step taken remakes the + and the − and puts the opposite one under the
    /// pointer, so the original's next repeat of a held button (251 ms) takes the step back, and so on in turn. Steamwoven takes one step for a press and does nothing
    /// more until the release (a gameplay bug of the original, owner rule 2026-10-28); Original keeps the alternation.
    /// </summary>
    public bool HeldDegreeStepAlternates { get; init; }

    /// <summary>
    /// ARC-UI-5614, ledger IW49: the barter window's follower cycle buttons (757, 758) make no sound in the original: its open (0x5727B0) clears the button descriptor's sounds for the other party's hot spots and does not
    /// set them again. Steamwoven gives them the press and release sounds of the window's other push buttons (owner decision 2026-12-24); Original keeps them silent.
    /// </summary>
    public bool FollowerCycleButtonsSilent { get; init; }

    /// <summary>
    /// ARC-UI-5598, ledger ALP16 and CHW29: the original answers every repeat of a held press (251 ms) as a new press. A held scroll track whose page passed the pointer pages back
    /// at the next repeat, so a short list flips between two places; a held scheme row sets whatever scheme the wheel has moved into it, and a press that began on no button and strays
    /// onto a scheme row or a button of the save windows presses it, as does one that began on no push button and strays onto a button of the inventory, loot, steal, barter, identify and repair windows. Steamwoven stops the track once a page has passed the pointer, sets a scheme once, on the press, and presses these only when the press began on them (gameplay bugs of the original, owner rule 2026-10-28; the inventory windows by the owner's decision of 2026-12-24, ARC-UI-5667); Original keeps the repeats.
    /// </summary>
    public bool HeldListPressRepeats { get; init; }

    /// <summary>
    /// Ledger R6394-2 (ARC-UI-6394): with the bar hidden by F10 inside an item window the original asks a stack's quantity in the hidden strip: nothing is seen, and only the keys answer (a gameplay bug of the
    /// original, owner rule 2026-10-28). Steamwoven brings the bar back with the question, as the windows do; Original keeps the unseen question.
    /// </summary>
    public bool QuantityAskedInHiddenBar { get; init; }

    /// <summary>
    /// Ledger R6394-1 (ARC-UI-6457): while the opening shop asks how many of a stack move, the original's Escape is the menu's (0x546EE0): it leaves the shop for the character editor, and the shop's next
    /// opening makes the pack anew, so what was bought is lost (a gameplay trap of the original, owner rules 2026-10-28 and 2026-12-27). Steamwoven's Escape cancels the question and the shop stays; Original keeps the leave.
    /// </summary>
    public bool EscapeLeavesAskingShop { get; init; }

    /// <summary>
    /// Ledger HK16 (ARC-UI-6588): a click on a quick slot has no turn test in the original (its key has one, HK8), so in a turn-based round it uses the slot's item on another critter's turn, and for no action points.
    /// Steamwoven refuses that use as the key and the inventory window do (doubtful behaviour, owner rule 2026-12-27); Original keeps it.
    /// </summary>
    public bool QuickSlotClickIgnoresTurn { get; init; }

    /// <summary>
    /// Ledger IA4 (ARC-UI-6588): an item whose spell takes an item of the pack for its target, used from a quick slot with the inventory window closed, puts its cursor over the game view, where nothing can be picked.
    /// Steamwoven opens the inventory window under the cursor, as the original does for the spell itself (0x57BC70; doubtful behaviour, owner rule 2026-12-27); Original keeps the window closed.
    /// </summary>
    public bool QuickSlotPackTargetUnseen { get; init; }

    /// <summary>
    /// The original tells the chance of an action before it is made only on its combat panel (0x554830). Steamwoven tells it for each action the rules give a number for, on the
    /// screens of the pad (<see cref="ActionChances"/>, a Steamwoven addition, owner decision 2026-12-29); Original keeps to the panel.
    /// </summary>
    public bool ActionChancesHidden { get; init; }

    /// <summary>
    /// Ledger WM126, WM131, WM132 (ARC-UI-6688): the original has a quill for notes on its maps and no control that takes it in hand, so only the things of a town make notes there. Steamwoven gives it the
    /// key Q and the pad's R3 (a Steamwoven addition, owner decision 2026-11-08); Original keeps it out of reach, and notes the player wrote before are shown and read, not changed.
    /// </summary>
    public bool MapQuillUnreachable { get; init; }

    /// <summary>
    /// Ledger R6875-1 to R6875-4 (ARC-UI-6875): the open of the hero's own character sheet (0x5597C0) ends his knock-down and his get-up: from the get-up he stands at once, in the fall he stays on its frame until his next order.
    /// Steamwoven lets both play on behind the sheet (doubtful behaviour, owner rule 2026-12-27: a window does not lift the hero from the ground).
    /// </summary>
    public bool SheetEndsHeroFall { get; init; }

    /// <summary>
    /// Ledger R6918-5 (ARC-UI-6918): F7 on another participant's turn saves nothing, but the original has closed an open world map before it asks whose turn it is (0x401560), so a journey ends there without a save.
    /// Steamwoven's refused quick save leaves the map open and the journey on its way, as every other window (doubtful behaviour, owner rule 2026-12-27); Original closes the map.
    /// </summary>
    public bool RefusedQuickSaveClosesMap { get; init; }

    /// <summary>
    /// Ledger MG2 (ARC-UI-6936): the original's windows tell a spell's cost by 0x4B1660, which halves an odd cost in the mastered college downwards, while the cast (0x4507D0) halves it upwards: 2 told, 3 taken.
    /// Steamwoven tells what the cast takes (doubtful behaviour, owner rule 2026-12-27); Original keeps the lower number. The payment is the same.
    /// </summary>
    public bool MasteredSpellCostToldShort { get; init; }

    /// <summary>The original with every recorded fix and addition; the default setting.</summary>
    public static readonly InterfaceRuleProfile Steamwoven = new() { Name = "steamwoven" };

    /// <summary>The retail 1.0.7.4 behaviour.</summary>
    public static readonly InterfaceRuleProfile Original = new() { Name = "original", MasteredSpellCostToldShort = true, RefusedQuickSaveClosesMap = true, SheetEndsHeroFall = true, CalledShotCursorsSwapped = true, TurnOrderListHidden = true, DialogRepliesUnnumbered = true, DialogReplyRowsDrift = true, WideWordBlanksWrittenText = true, HotkeyLampNeverLit = true, CastActionPointRefusalSilent = true, HeldDegreeStepAlternates = true, HeldListPressRepeats = true, QuantityAskedInHiddenBar = true, EscapeLeavesAskingShop = true, ActionChancesHidden = true, FollowerCycleButtonsSilent = true, QuickSlotClickIgnoresTurn = true, QuickSlotPackTargetUnseen = true, MapQuillUnreachable = true };

    /// <summary>Both settings, default first.</summary>
    public static IReadOnlyList<InterfaceRuleProfile> All { get; } = new[] { Steamwoven, Original };

    /// <summary>The setting with this name, or null when there is none.</summary>
    public static InterfaceRuleProfile? FromName(string? name) =>
        All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
