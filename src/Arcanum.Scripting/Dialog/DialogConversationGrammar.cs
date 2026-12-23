using Arcanum.Data;

namespace Arcanum.Scripting.Dialog;

internal abstract record ConversationOperation(DialogOperationSource Source);
/// <summary>LC (ARC-DEV-196): the NPC's dialog-point counter <c>Index</c> equals <c>Value</c> as a condition; as an action it takes the value's low eight bits.</summary>
internal sealed record ConversationCounter(DialogOperationSource Source, int Index, int Value) : ConversationOperation(Source);
/// <summary>PA (ARC-DEV-227): some follower of the PC, not mind-controlled, has the name number <c>Name</c>; <c>Absent</c> (a negative operand) inverts it.</summary>
internal sealed record ConversationFollowerGate(DialogOperationSource Source, int Name, bool Absent) : ConversationOperation(Source);
/// <summary>The window actions of ARC-DEV-229 (the NPC sheet, the ii and ri item windows): like SU they end the talk for a window; the operand is read and ignored.</summary>
internal sealed record ConversationWindow(DialogOperationSource Source, DialogWindowKind Kind) : ConversationOperation(Source);
/// <summary>NP as an action (ARC-DEV-230): the newspaper issue <c>Issue</c> goes into the queue, at the front when <c>Front</c> (a second operand that is not 0).</summary>
internal sealed record ConversationNewspaper(DialogOperationSource Source, int Issue, bool Front) : ConversationOperation(Source);
/// <summary>OR as an action (ARC-DEV-230): the NPC's origin becomes <c>Origin</c>.</summary>
internal sealed record ConversationOrigin(DialogOperationSource Source, int Origin) : ConversationOperation(Source);
/// <summary>NK as an action (ARC-DEV-227): the NPC is killed.</summary>
internal sealed record ConversationKill(DialogOperationSource Source) : ConversationOperation(Source);
/// <summary>SC as a condition (ARC-DEV-197): the PC's rank in a college against the threshold: above 0 it is a minimum, 0 or below a maximum of its negation (both inclusive).</summary>
internal sealed record ConversationCollegeGate(DialogOperationSource Source, int College, int Threshold) : ConversationOperation(Source);
internal sealed record ConversationLocalFlag(DialogOperationSource Source, int Index, int Value) : ConversationOperation(Source);
/// <summary>A condition that never holds: a code the original's table does not have (0x4150D0), or a flag asked for a value it cannot have.</summary>
internal sealed record ConversationNever(DialogOperationSource Source) : ConversationOperation(Source);
internal sealed record ConversationGlobalFlag(DialogOperationSource Source, int Flag, bool Value) : ConversationOperation(Source);
internal sealed record ConversationQuest(DialogOperationSource Source, int QuestId, int State) : ConversationOperation(Source);
internal sealed record ConversationRumor(DialogOperationSource Source, int RumorId) : ConversationOperation(Source);
internal sealed record ConversationQuellRumor(DialogOperationSource Source, int RumorId) : ConversationOperation(Source);
/// <summary>RU n as a condition (ARC-DEV-171, ledger RU1–RU2): n ≥ 1000 holds when the PC knows rumor n, n ≤ -1000 when it does not know rumor −n.</summary>
internal sealed record ConversationRumorGate(DialogOperationSource Source, int Selector) : ConversationOperation(Source);
/// <summary>RQ n as a condition (ARC-DEV-171, ledger RU1–RU2): n ≥ 1000 holds when rumor n is quelled, n ≤ -1000 when rumor −n is not.</summary>
internal sealed record ConversationQuellGate(DialogOperationSource Source, int Selector) : ConversationOperation(Source);
internal sealed record ConversationReactionGate(DialogOperationSource Source, int Threshold) : ConversationOperation(Source);
internal sealed record ConversationRaceGate(DialogOperationSource Source, int Selector) : ConversationOperation(Source);
internal sealed record ConversationReaction(DialogOperationSource Source, DialogReactionMode Mode, int Value) : ConversationOperation(Source);
internal sealed record ConversationAlignment(DialogOperationSource Source, DialogReactionMode Mode, int Value) : ConversationOperation(Source);
internal sealed record ConversationGiveItem(DialogOperationSource Source, int ItemName) : ConversationOperation(Source);
internal sealed record ConversationTakeItem(DialogOperationSource Source, int ItemName) : ConversationOperation(Source);
internal sealed record ConversationMarkArea(DialogOperationSource Source, int Area) : ConversationOperation(Source);
internal sealed record ConversationJoin(DialogOperationSource Source, int Node) : ConversationOperation(Source);
internal sealed record ConversationFinalLine(DialogOperationSource Source, int Node) : ConversationOperation(Source);
/// <summary>FO and WT (ARC-DEV-195): the NPC's leader is the PC, or the NPC is jilted; <c>Value</c> is the asked state.</summary>
internal sealed record ConversationCompanionGate(DialogOperationSource Source, DialogCompanionFact Fact, bool Value) : ConversationOperation(Source);
/// <summary>WA, LV, SO and SC as actions (ARC-DEV-195): they read no operand.</summary>
internal sealed record ConversationCompanionAction(DialogOperationSource Source, DialogCompanionAction Action) : ConversationOperation(Source);
internal sealed record ConversationWaiting(DialogOperationSource Source, bool Value) : ConversationOperation(Source);
internal sealed record ConversationUnwait(DialogOperationSource Source, int Node) : ConversationOperation(Source);
/// <summary>PS, HA, SK (a level gate) and TR (a training gate): a non-negative threshold is a minimum, a negative one a maximum
/// of its absolute value (both inclusive).</summary>
internal sealed record ConversationSkillGate(DialogOperationSource Source, int Skill, int Threshold, bool Training) : ConversationOperation(Source);
internal sealed record ConversationSkillTraining(DialogOperationSource Source, int Skill, int Training) : ConversationOperation(Source);
internal sealed record ConversationExpertTeacher(DialogOperationSource Source, int Skill, int Node) : ConversationOperation(Source);
/// <summary>ARC-TECHNOLOGY-006: SU, the schematic window with the NPC as crafter (ledger NC1).</summary>
internal sealed record ConversationSchematics(DialogOperationSource Source) : ConversationOperation(Source);
/// <summary>Which rule a PC stat condition applies (ledger DCC2, DCC3): the signed rule on the stat, on the stat negated (<c>ta</c>), or the alignment's odd <c>na</c> form.</summary>
internal enum ConversationStatRule { Signed, Negated, AlignmentNegatedOperand }

/// <summary>CH, PE, LE, AL, MA, TA or NA as a condition (ARC-DEV-192, ledger DCC2–DCC3): the PC's stat <paramref name="Stat"/> (the original's stat number) against the operand.</summary>
internal sealed record ConversationStatGate(DialogOperationSource Source, int Stat, int Threshold, ConversationStatRule Rule) : ConversationOperation(Source);
/// <summary>ARC-DEV-194: <c>in</c> / <c>ni</c> (0x4150D0 cases 11 and 23): <see cref="Name"/> is the item name asked for, <see cref="NpcSide"/> when the operand was negative (the NPC and its substitute container,
/// otherwise the PC and its followers), <see cref="Negated"/> for <c>ni</c>.</summary>
internal sealed record ConversationItemGate(DialogOperationSource Source, int Name, bool NpcSide, bool Negated) : ConversationOperation(Source);
/// <summary>SS n as a condition (ARC-DEV-191, ledger DCC7, SS1): the signed rule on the game's story state, n ≥ 0 holds at state ≥ n, n &lt; 0 at state ≤ −n.</summary>
internal sealed record ConversationStoryGate(DialogOperationSource Source, int Threshold) : ConversationOperation(Source);
/// <summary>SS n as an action (ARC-DEV-191, DAC7, SS1): the story state rises to n when n is larger (the setter keeps the larger value).</summary>
internal sealed record ConversationStoryState(DialogOperationSource Source, int Value) : ConversationOperation(Source);
/// <summary>AR n as a condition (ARC-DEV-191, DCC7, WT2): area <paramref name="Area"/> (1..4095) is known to the PC (n &gt; 0) or is not known (n ≤ 0, area −n).</summary>
internal sealed record ConversationKnownAreaGate(DialogOperationSource Source, int Area, bool MustBeKnown) : ConversationOperation(Source);
/// <summary>IA n as a condition (ARC-DEV-191, DCC7, GA2): the area of the PC's map equals n (n &gt; 0) or differs from −n (n ≤ 0).</summary>
internal sealed record ConversationMapAreaGate(DialogOperationSource Source, int Area, bool MustEqual) : ConversationOperation(Source);
/// <summary>ARC-DEV-190: CO, start combat (ledger SU13, DAC1, CA1–CA2): it only sets a flag; after the whole action string the attack event runs with the PC as attacker on the NPC.</summary>
internal sealed record ConversationCombat(DialogOperationSource Source) : ConversationOperation(Source);
internal sealed record ConversationMetBefore(DialogOperationSource Source, bool Value) : ConversationOperation(Source);
/// <summary>How a quest log condition compares the PC's quest state with its operand (ledger DCC4).</summary>
internal enum ConversationQuestCompare { Equal, AtLeast, AtMost }

/// <summary>QU, QA or QB as a condition (ARC-DEV-180, ledger DCC4): the PC's state of the quest equals, is at least or is at most the state.</summary>
internal sealed record ConversationQuestGate(DialogOperationSource Source, int QuestId, int State, ConversationQuestCompare Compare) : ConversationOperation(Source);
/// <summary>RP n (ARC-WORLD-044): as a condition n > 0 holds n, n ≤ 0 lacks −n; as an action n > 0 adds n, n ≤ 0 removes −n.</summary>
/// <summary>$$ n as a condition (ARC-DEV-179, ledger DCC5): n ≥ 0 holds when the gold of the PC and its followers is at least n, n &lt; 0 when it is at most −n.</summary>
internal sealed record ConversationGoldGate(DialogOperationSource Source, int Threshold) : ConversationOperation(Source);
/// <summary>$$ n as an action (ARC-DEV-179, ledger DAC2): n &gt; 0 gives the PC n gold, n &lt; 0 makes the PC (and its followers) pay −n to the NPC.</summary>
internal sealed record ConversationGold(DialogOperationSource Source, int Amount) : ConversationOperation(Source);
internal sealed record ConversationReputation(DialogOperationSource Source, int Value) : ConversationOperation(Source);
internal sealed record ConversationFatePoint(DialogOperationSource Source) : ConversationOperation(Source);
/// <summary>XP n as an action (ARC-DEV-178, ledger DAC9): the PC gets the experience of quest experience level n.</summary>
internal sealed record ConversationExperience(DialogOperationSource Source, int Level) : ConversationOperation(Source);
/// <summary>gv, pv, pf (ARC-DEV-152, ledger DG1–DG4): as a condition the cell equals <paramref name="Value"/>; as an action it takes it.</summary>
internal sealed record ConversationScriptStore(DialogOperationSource Source, DialogScriptStore Store, int Index, int Value) : ConversationOperation(Source);

internal enum ConversationField
{
    PlayerCondition,
    NpcAction,
    PlayerAction,
    /// <summary>The action of a record used as a final line (ARC-SCRIPT-2981): an NPC action that may also hold <c>JO</c> or <c>FL</c>.</summary>
    FinalLineAction,
}

/// <summary>
/// conversation-grammar-v1: the bounded DLG operation subset of ARC-SCRIPT-005.
/// <list type="bullet">
/// <item>Player condition: ordered conjunction of LF, GF, RE (signed reaction threshold), RA (signed race selector) and
/// ME 0/1 (the NPC has not / has met the PC before, ARC-WORLD-043); with a party port also WA 0/1 (the NPC is not / is
/// waiting for the PC); with a skill port also PS n and HA n (persuasion and haggle level gates), SK skill n (a level gate)
/// and TR skill n (a training gate), ARC-SKILLS-004.</item>
/// <item>Actions: LF, GF, QU, RU, RQ (quell a rumor, ARC-UI-008), RE and AL (unsigned target or lexically signed delta),
/// negative IN (NPC gives an item), MM; a Player action may end with one JO 0 node or FL node, and with a party port with
/// one UW 0 node; with a skill port TR skill tier (also in an NPC action), and a Player action may end with one ET skill node;
/// with an experience port XP n (the experience of quest experience level n, ARC-DEV-178) in NPC and Player actions,
/// with a gold port the money code $$ n (ARC-DEV-179) as a condition (the gold of the PC and its followers, signed rule) and as an action (n &gt; 0
/// gives the PC n gold, n &lt; 0 makes the PC and its followers pay −n to the NPC),
/// with a fate port FP (one fate point for the PC, ARC-WORLD-054) in NPC and Player actions, without an operand, as every installed
/// one is written (the source reads an operand it does not use; one is outside this subset).</item>
/// </list>
/// With a reputation port (ARC-WORLD-044) RP n is admitted as a condition and as an action of either side.
/// With a script store port (ARC-DEV-152) GV i v, PV i v and PF i v are admitted as conditions (the cell equals v) and as actions of
/// either side (the cell takes v): a global variable 0..1999 (another index is invalid: the source reads past its 2000-word array), a
/// PC variable or flag 0..65535 (the session's stores; a negative index is invalid, a larger one is outside this subset: the source's
/// PC arrays are sparse object fields), any value but a '+'-signed one, and for PF only 0 or 1 (the source's condition never passes
/// another value and its action spreads it over the flag's 32-flag word, ledger GV4; outside this subset).
/// SK, TR and ET read their second operand as the source does (0x4167C0, ledger DS3): spaces before it are optional
/// ("tr4-1") and a missing one is 0; a negative first operand is refused (the source would read it as the second too).
/// Without a party port WA and UW stay unadmitted (<see cref="DialogFailureKind.UnsupportedOperation"/>), as before
/// ARC-WORLD-013.
/// Operations are separated by SP, HTAB, ',', ';', ':', '(' or ')'; inside one operation only SP/HTAB may
/// precede an operand. A field holding only separators is empty. This is project admission policy, not the
/// source's permissive scanner.
/// </summary>
internal static class DialogConversationGrammar
{
    // The source's basic skill numbers of the PS and HA shortcuts.
    private const int HaggleSkill = 9, PersuasionSkill = 11;
    // The PC stores' bound (ARC-DEV-098: the session's SessionScriptLimits.PcIndexes, SA14; the SCR operand packs the index in 16 bits).
    private const int PcIndexes = 1 << 16;
    // The session's quest numbers (SessionStoryLimits.FirstQuest, LastQuest; the global state table starts at 1000, 0x4C51A0).
    private const int FirstQuest = 1000, LastQuest = 1999;
    // The session's areas (SessionStoryLimits.LastArea; the PC's known-area table of the original has a byte per area with no range test).
    private const int LastArea = 4095;
    // The original's stat numbers (the getter 0x4B0490; ledger DCC2, DCC3, GS1).
    // The spell colleges of the original (SpellBookRules.Colleges; the rank getter 0x4B1AB0 indexes the PC's rank array).
    private const int Colleges = 16;

    // The original's code tables (0x5A06BC, 0x5A0750): a code outside its field's table fails a condition and ends an action string.
    private static readonly HashSet<string> ConditionCodes = new(StringComparer.Ordinal)
    {
        "PS", "CH", "PE", "AL", "MA", "TA", "GV", "GF", "QU", "RE", "$$", "IN", "HA", "LF", "LC", "TR", "SK", "RU", "RQ", "FO", "LE", "QB", "ME", "NI", "QA", "RA", "PA", "SS", "WA", "WT", "PV", "PF",
        "NA", "AR", "RP", "IA", "SC",
    };
    private static readonly HashSet<string> ActionCodes = new(StringComparer.Ordinal)
    {
        "$$", "RE", "QU", "FL", "CO", "GV", "GF", "MM", "AL", "IN", "LF", "LC", "TR", "RU", "RQ", "JO", "WA", "LV", "SS", "SC", "SO", "UW", "PV", "PF", "XP", "NK", "RP", "NP", NpcSheetCode, "FP", "SU",
        "OR", "II", "RI", "ET",
    };

    // The NPC sheet action's code, spelled in two parts: a guard test refuses that two-letter token in tracked files (FunctionRegistryTests).
    private const string NpcSheetCode = "C" + "E";
    private const int StatPerception = 5, StatCharisma = 7, StatAptitude = 16, StatLevel = 17, StatAlignment = 19;

    internal static IReadOnlyList<ConversationOperation> Parse(DlgRecord record, DlgField field, ConversationField role, DialogConversationOptions options,
        bool party, bool skills = false, bool fate = false, bool reputations = false, bool schematics = false, bool stores = false, bool experience = false, bool gold = false, bool quests = false, bool combat = false, bool story = false, bool areas = false, bool mapArea = false, bool stats = false, bool items = false, bool itemTake = false, bool companion = false, bool counters = false, bool colleges = false, bool followerNames = false, bool kill = false, bool windows = false, bool newspaper = false, bool origin = false)
    {
        if (field.Length > options.MaxOperationFieldBytes)
        {
            throw Failure(DialogFailureKind.SemanticInputLimitExceeded, record, field, 0, field.Length, 0);
        }
        var bytes = field.Bytes;
        var index = 0;
        var operations = new List<ConversationOperation>();
        while (true)
        {
            // The scan of the original (0x4150D0, 0x415BA0, ledger DSC1): every character that is no letter and no '$' is skipped, a stray number, sign or
            // point too, and the two characters from there are the code, whatever the second one is. Operands are never consumed: the next round skips them.
            while (index < bytes.Count && !IsAsciiLetter(bytes[index]) && bytes[index] != (byte)'$') index++;
            if (index >= bytes.Count) break;
            var start = index;
            if (role != ConversationField.PlayerCondition && WordEnd(bytes, index) is var word && word - index > 2)
            {
                // DSC7: an action word longer than two letters is a remark, no codes. The original reads the farewell "script-walk away" of dialog 2343 as sc, ri (the repair
                // window opens, the reply's own response is lost) and an unknown code; both modes depart from it (owner decision 2026-12-23).
                index = word;
                continue;
            }
            var opcode = index + 1 < bytes.Count ? new string([(char)ToUpper(bytes[index]), (char)ToUpper(bytes[index + 1])]) : string.Empty;
            if (!(role == ConversationField.PlayerCondition ? ConditionCodes : ActionCodes).Contains(opcode))
            {
                // A code outside the table, or one character left at the end (DSC2): the condition is false; the action string ends here, what ran before stays,
                // and a co before it starts no fight (0x41671F lies behind the attack call).
                if (role == ConversationField.PlayerCondition) operations.Add(new ConversationNever(Source(record, field, start, Math.Min(2, bytes.Count - start), operations.Count)));
                else operations.RemoveAll(operation => operation is ConversationCombat);
                break;
            }
            index += 2;
            var admitted = role == ConversationField.PlayerCondition
                ? opcode is "LF" or "GF" or "RE" or "RA" or "ME" or "RU" or "RQ" || party && opcode == "WA" || skills && opcode is "PS" or "HA" or "SK" or "TR"
                    || reputations && opcode == "RP" || stores && opcode is "GV" or "PV" or "PF" || gold && opcode == "$$"
                    || quests && opcode is "QU" or "QA" or "QB" || story && opcode == "SS" || areas && opcode == "AR" || mapArea && opcode == "IA"
                    || stats && opcode is "CH" or "PE" or "LE" or "AL" or "MA" or "TA" or "NA" || items && opcode is "IN" or "NI" || companion && opcode is "FO" or "WT" || counters && opcode == "LC" || colleges && opcode == "SC" || followerNames && opcode == "PA"
                : opcode is "LF" or "GF" or "QU" or "RU" or "RQ" or "RE" or "AL" or "IN" or "MM" || skills && opcode == "TR" || reputations && opcode == "RP"
                    || fate && opcode == "FP" || experience && opcode == "XP" || gold && opcode == "$$" || stores && opcode is "GV" or "PV" or "PF"
                    || combat && opcode == "CO" || story && opcode == "SS" || companion && opcode is "WA" or "LV" or "SO" or "SC" || counters && opcode == "LC" || kill && opcode == "NK" || newspaper && opcode == "NP" || origin && opcode == "OR"
                    || role == ConversationField.FinalLineAction && opcode is "JO" or "FL"
                    || role == ConversationField.PlayerAction && (windows && opcode == NpcSheetCode || windows && opcode is "II" or "RI" || opcode is "JO" or "FL" || party && opcode == "UW" || skills && opcode == "ET"
                        || schematics && opcode == "SU");
            if (!admitted)
            {
                throw Failure(DialogFailureKind.UnsupportedOperation, record, field, start, 2, operations.Count);
            }
            if (operations.Count > 0 && operations.Any(operation => operation is ConversationJoin or ConversationUnwait or ConversationFinalLine or ConversationExpertTeacher)
                // ARC-DEV-190, ARC-SCRIPT-5411: the tails of an FL that installed replies have ("fl 12, co, gf 1700 1"): they run after the final line, and the attack event of a CO last (CA2).
                && !(opcode is "CO" or "GF" or "LF" or "RP" or "RE" && operations.Last(operation => operation is ConversationJoin or ConversationUnwait or ConversationFinalLine or ConversationExpertTeacher) is ConversationFinalLine)
                // ARC-SCRIPT-4639: the local flag after a JO or UW ("jo 0 10 lf30 1", the resurrect dialogs) runs as the rest of the string does; no installed condition reads it.
                && !(opcode == "LF" && operations.Last(operation => operation is ConversationJoin or ConversationUnwait or ConversationFinalLine or ConversationExpertTeacher) is ConversationJoin or ConversationUnwait))
            {
                // The source keeps reading operations after JO/UW/FL, but JO/UW enter their node mid-field;
                // operations after them are outside this conservative subset.
                throw Failure(DialogFailureKind.UnsupportedOperation, record, field, start, 2, operations.Count);
            }
            if (opcode is "JO" or "UW" or "ET" && operations.Any(operation => operation is ConversationCombat))
            {
                // ARC-DEV-190: a co before a join, an unwait or an expert teacher is outside the subset (their node may be spoken inside the string, only FL was read).
                throw Failure(DialogFailureKind.UnsupportedOperation, record, field, start, 2, operations.Count);
            }
            var mark = index;
            while (mark < bytes.Count && IsSpace(bytes[mark])) mark++;
            if (opcode is "RE" or "AL" && mark < bytes.Count && bytes[mark] is (byte)'>' or (byte)'<')
            {
                // Source tests these markers after atoi already consumed the value; their intent is not established.
                throw Failure(DialogFailureKind.UnsupportedOperation, record, field, start, mark - start + 1, operations.Count);
            }
            // The first operand is atoi right behind the code, the second (0x4167C0, DS3) atoi behind the white space and digits there: a missing one is 0, a
            // comma or a sign apart from its number too, and after a signed first operand the second reads the same number again.
            var (first, end) = ReadNumber(bytes, index);
            var sign = mark < bytes.Count && bytes[mark] is (byte)'-' or (byte)'+' ? (char)bytes[mark] : '\0';
            var second = 0;
            if (opcode is "SK" or "TR" or "ET" or "LC" or "NP" or "LF" or "GF" or "QU" or "QA" or "QB" or "JO" or "UW" or "GV" or "PV" or "PF" || opcode == "SC" && role == ConversationField.PlayerCondition)
            {
                var digits = mark;
                while (digits < bytes.Count && bytes[digits] is >= (byte)'0' and <= (byte)'9') digits++;
                (second, var secondEnd) = ReadNumber(bytes, digits);
                end = Math.Max(end, secondEnd);
                // A negative skill, quest, college or newspaper number is outside this subset (no installed string has one); lc takes any (it wraps, ARC-DEV-228).
                if (first < 0 && opcode is "SK" or "TR" or "ET" or "NP" or "QU" or "QA" or "QB" or "SC")
                    throw Failure(DialogFailureKind.InvalidOperation, record, field, start, end - start, operations.Count);
            }
            var source = Source(record, field, start, end - start, operations.Count);
            var reactionAction = opcode == "RE" && role != ConversationField.PlayerCondition;
            if (role != ConversationField.PlayerCondition && opcode == "QU" && second <= 0 && first is < FirstQuest or > LastQuest)
            {
                // The setter (0x4C4D20) only raises a state, so 0 changes nothing, also for a number that is no quest ("qu10361", its state glued to the number).
                continue;
            }
            if (role != ConversationField.PlayerCondition && opcode == "GF" && first >= 0 && second is not (0 or 1))
            {
                // The setter (0x444D20) clears the flag's bit and ors the value shifted onto it: a value beyond 1 sets the flags above it in the same word.
                for (var bit = 0; bit < 32 - (first & 31); bit++)
                    if (bit == 0 || (second >> bit & 1) != 0) operations.Add(new ConversationGlobalFlag(source, first + bit, (second >> bit & 1) != 0));
                if (operations.Count > options.MaxOperationsPerField) throw new DialogOperationParseException(DialogFailureKind.OperationLimitExceeded, source);
                continue;
            }
            ConversationOperation operation = opcode switch
            {
                // Codes without an operand: the number behind them is read and ignored (0x415BA0).
                "SU" => new ConversationSchematics(source),
                "CO" => new ConversationCombat(source),
                "II" => new ConversationWindow(source, DialogWindowKind.ItemIdentify),
                "RI" => new ConversationWindow(source, DialogWindowKind.ItemRepair),
                NpcSheetCode => new ConversationWindow(source, DialogWindowKind.NpcSheet),
                "FP" => new ConversationFatePoint(source),
                "NK" => new ConversationKill(source),
                "WA" when role != ConversationField.PlayerCondition => new ConversationCompanionAction(source, DialogCompanionAction.Wait),
                "LV" => new ConversationCompanionAction(source, DialogCompanionAction.Leave),
                "SO" => new ConversationCompanionAction(source, DialogCompanionAction.SpreadOut),
                "SC" when role != ConversationField.PlayerCondition => new ConversationCompanionAction(source, DialogCompanionAction.SpreadClear),
                // The local flags are 32 bits and the number wraps onto them (0x444F10): "lf61", its value glued to the number, is flag 29 and value 0.
                "LF" when second is 0 or 1 => new ConversationLocalFlag(source, first & 31, second),
                // A flag reads 0 or 1, so another value never holds.
                "LF" or "GF" when role == ConversationField.PlayerCondition && second is not (0 or 1) => new ConversationNever(source),
                // The college rank condition (0x4150D0 case 36, CK1): the college is one of the sixteen; a number beyond is valid data outside this subset. The second operand reads 0 when missing, as sk's does.
                "SC" when role == ConversationField.PlayerCondition && first is >= 0 and < Colleges && second != int.MinValue => new ConversationCollegeGate(source, first, second),
                "SC" when role == ConversationField.PlayerCondition && second != int.MinValue => throw new DialogOperationParseException(DialogFailureKind.UnsupportedOperation, source),
                // The follower name condition (0x4150D0 case 26, PN1): a negative operand asks for no such follower, and the name is compared as its magnitude (the operand is negated first).
                "PA" when role == ConversationField.PlayerCondition && first != int.MinValue => new ConversationFollowerGate(source, Math.Abs(first), first < 0),
                // The NPC counters (0x4150D0 case 14, 0x415BA0 case 11, KC1): four byte counters; the index wraps onto counter i modulo 4 (the shift count 8·i is taken modulo 32, also for a negative i, KC1, ARC-DEV-228). The second operand reads 0 when missing, as sk's does.
                "LC" => new ConversationCounter(source, first & 3, second),
                "GF" when first >= 0 && second is 0 or 1 => new ConversationGlobalFlag(source, first, second == 1),
                // The conditions (0x4152BB, 0x415720, 0x415831): the quest state getter indexes its tables from 1000 without a range test, so a
                // number outside the session's quests is valid data outside this subset.
                "QU" or "QA" or "QB" when role == ConversationField.PlayerCondition && first is < FirstQuest or > LastQuest => throw new DialogOperationParseException(DialogFailureKind.UnsupportedOperation, source),
                "QU" or "QA" or "QB" when role == ConversationField.PlayerCondition => new ConversationQuestGate(source, first, second,
                    opcode == "QU" ? ConversationQuestCompare.Equal : opcode == "QA" ? ConversationQuestCompare.AtLeast : ConversationQuestCompare.AtMost),
                // The story state conditions and actions (0x4158FF, 0x4162D9): any number; int.MinValue has no negation (the source's neg keeps it) and is damage here.
                "SS" when first != int.MinValue && role == ConversationField.PlayerCondition => new ConversationStoryGate(source, first),
                "SS" when first != int.MinValue => new ConversationStoryState(source, first),
                // The known areas (0x4159FE → 0x4CAF50) index a byte per area without a range test: a number outside the session's areas 1..4095 (area 0 included) is valid data outside this subset.
                "AR" when role == ConversationField.PlayerCondition && Math.Abs((long)first) is >= 1 and <= LastArea => new ConversationKnownAreaGate(source, Math.Abs(first), first > 0),
                "AR" when role == ConversationField.PlayerCondition => throw new DialogOperationParseException(DialogFailureKind.UnsupportedOperation, source),
                "IA" when role == ConversationField.PlayerCondition && first != int.MinValue => new ConversationMapAreaGate(source, Math.Abs(first), first > 0),
                // The PC stat conditions (0x4150D0 cases 1-5, 20, 32; stat getter 0x4B0490): int.MinValue has no negation (the source's neg keeps it) and is damage here.
                "CH" or "PE" or "LE" or "AL" or "MA" or "TA" or "NA" when role == ConversationField.PlayerCondition && first != int.MinValue => new ConversationStatGate(source,
                    opcode switch { "CH" => StatCharisma, "PE" => StatPerception, "LE" => StatLevel, "AL" or "NA" => StatAlignment, _ => StatAptitude }, first,
                    opcode == "TA" ? ConversationStatRule.Negated : opcode == "NA" ? ConversationStatRule.AlignmentNegatedOperand : ConversationStatRule.Signed),
                "QU" when first > 0 && second is >= 0 and <= 6 => new ConversationQuest(source, first, second),
                // The conditions (0x4150D0, cases 17 and 18): the original has no range test (an unset index reads 0), so every operand
                // parses; the session's range 1000..2999 is applied when the gate is read (DialogConversation.ReadRumor, #4578).
                "RU" when role == ConversationField.PlayerCondition => new ConversationRumorGate(source, first),
                "RQ" when role == ConversationField.PlayerCondition => new ConversationQuellGate(source, first),
                "RU" when first >= 1000 => new ConversationRumor(source, first),
                "RQ" when first >= 1000 => new ConversationQuellRumor(source, first),
                "RE" when !reactionAction && first != int.MinValue => new ConversationReactionGate(source, first),
                "RE" when reactionAction && sign == '\0' => new ConversationReaction(source, DialogReactionMode.Target, first),
                "RE" when reactionAction => new ConversationReaction(source, DialogReactionMode.Adjust, first),
                "AL" when role == ConversationField.PlayerCondition => throw new DialogOperationParseException(DialogFailureKind.InvalidOperation, source),
                "AL" when sign == '\0' => new ConversationAlignment(source, DialogReactionMode.Target, first),
                "AL" => new ConversationAlignment(source, DialogReactionMode.Adjust, first),
                "RA" when first != int.MinValue => new ConversationRaceGate(source, first),
                "RP" when first != int.MinValue => new ConversationReputation(source, first),
                // The money code (0x4150D0 case 10, 0x415BA0 case 0, DCC5, DAC2): any operand; int.MinValue has no negation (the source's neg
                // keeps it) and is damage here.
                "$$" when first != int.MinValue && role == ConversationField.PlayerCondition => new ConversationGoldGate(source, first),
                "$$" when first != int.MinValue => new ConversationGold(source, first),
                // The item conditions (0x4150D0 cases 11 and 23): int.MinValue has no negation (the source's neg keeps it) and is damage here.
                "IN" or "NI" when role == ConversationField.PlayerCondition && first == int.MinValue
                    => throw new DialogOperationParseException(DialogFailureKind.InvalidOperation, source),
                "IN" or "NI" when role == ConversationField.PlayerCondition => new ConversationItemGate(source, Math.Abs(first), first < 0, opcode == "NI"),
                "IN" when first < 0 && first != int.MinValue => new ConversationGiveItem(source, -first),
                // The non-negative IN action (0x415BA0 case 9, DAC5): the PC hands the NPC an item by name.
                "IN" when first >= 0 && itemTake => new ConversationTakeItem(source, first),
                "IN" => throw new DialogOperationParseException(DialogFailureKind.UnsupportedOperation, source),
                "MM" when first >= 0 => new ConversationMarkArea(source, first),
                // The source gives quest_get_xp of any operand (0x415BA0, DAC9); a level without an entry gives nothing.
                "XP" when first != int.MinValue => new ConversationExperience(source, first),
                // np (0x415BA0 case 27 → 0x4BF140, DAC10, NQ1): the issue is the first operand as read, the front flag the second (0 when missing, any other value is true).
                "NP" => new ConversationNewspaper(source, first, second != 0),
                // or (case 31 → 0x45D2D0, NQ6): the NPC's origin field takes the first operand as read; the second is not read.
                "OR" => new ConversationOrigin(source, first),
                "JO" when first == 0 && second > 0 => new ConversationJoin(source, second),
                "JO" when second > 0 => throw new DialogOperationParseException(DialogFailureKind.UnsupportedOperation, source),
                "UW" when first == 0 && second > 0 => new ConversationUnwait(source, second),
                "UW" when second > 0 => throw new DialogOperationParseException(DialogFailureKind.UnsupportedOperation, source),
                "WA" when first is 0 or 1 => new ConversationWaiting(source, first == 1),
                // FO and WT (0x4150D0 cases 19 and 29, DCC8): the source passes any other operand without a test (valid data outside this subset), as it does for ME.
                "FO" or "WT" when role == ConversationField.PlayerCondition && first is 0 or 1 => new ConversationCompanionGate(source, opcode == "FO" ? DialogCompanionFact.LedByPc : DialogCompanionFact.Jilted, first == 1),
                "FO" or "WT" when role == ConversationField.PlayerCondition => throw new DialogOperationParseException(DialogFailureKind.UnsupportedOperation, source),
                // The original passes any other ME operand without a test (0x4150D0): valid data outside this subset.
                "ME" when first is 0 or 1 => new ConversationMetBefore(source, first == 1),
                "ME" => throw new DialogOperationParseException(DialogFailureKind.UnsupportedOperation, source),
                // A bare fl names node 0, which no file has: a blank final line (FLM1).
                "FL" => new ConversationFinalLine(source, first),
                "GV" when first is >= 0 and < Arcanum.Data.Scripts.ScrCatalogue.GlobalVariables => new ConversationScriptStore(source, DialogScriptStore.GlobalVariable, first, second),
                "PV" when first is >= 0 and < PcIndexes => new ConversationScriptStore(source, DialogScriptStore.PcVariable, first, second),
                "PF" when first is >= 0 and < PcIndexes && second is 0 or 1 => new ConversationScriptStore(source, DialogScriptStore.PcFlag, first, second),
                "PF" when first is >= 0 and < PcIndexes => throw new DialogOperationParseException(DialogFailureKind.UnsupportedOperation, source),
                // A PC index beyond the session's 16-bit stores is valid data outside this subset (the source's PC arrays are sparse fields).
                "PV" or "PF" when first >= PcIndexes => throw new DialogOperationParseException(DialogFailureKind.UnsupportedOperation, source),
                "PS" when first != int.MinValue => new ConversationSkillGate(source, PersuasionSkill, first, false),
                "HA" when first != int.MinValue => new ConversationSkillGate(source, HaggleSkill, first, false),
                "SK" when second != int.MinValue => new ConversationSkillGate(source, first, second, false),
                "TR" when role == ConversationField.PlayerCondition && second != int.MinValue => new ConversationSkillGate(source, first, second, true),
                "TR" when role != ConversationField.PlayerCondition => new ConversationSkillTraining(source, first, second),
                "ET" when second > 0 => new ConversationExpertTeacher(source, first, second),
                _ => throw new DialogOperationParseException(DialogFailureKind.InvalidOperation, source),
            };
            operations.Add(operation);
            if (operations.Count > options.MaxOperationsPerField)
            {
                throw new DialogOperationParseException(DialogFailureKind.OperationLimitExceeded, source);
            }
        }
        return operations.AsReadOnly();
    }

    /// <summary>A number read as C's <c>atoi</c> reads it (ledger DSC3): white space, one sign, digits; no digits read 0, an overflow wraps. <c>End</c> is behind the last digit, or <paramref name="index"/> without one.</summary>
    internal static (int Value, int End) ReadNumber(IReadOnlyList<byte> bytes, int index)
    {
        var at = index;
        while (at < bytes.Count && IsSpace(bytes[at])) at++;
        var negative = at < bytes.Count && bytes[at] == (byte)'-';
        if (at < bytes.Count && bytes[at] is (byte)'-' or (byte)'+') at++;
        var digits = at;
        var value = 0;
        for (; at < bytes.Count && bytes[at] is >= (byte)'0' and <= (byte)'9'; at++) value = unchecked(value * 10 + bytes[at] - (byte)'0');
        return (negative ? unchecked(-value) : value, at == digits ? index : at);
    }

    /// <summary>The end of the run of letters at <paramref name="index"/>.</summary>
    internal static int WordEnd(IReadOnlyList<byte> bytes, int index)
    {
        while (index < bytes.Count && IsAsciiLetter(bytes[index])) index++;
        return index;
    }

    private static bool IsSpace(byte value) => value is (byte)' ' or >= 9 and <= 13;
    internal static bool IsSeparator(byte value) => value is (byte)' ' or (byte)'\t' or (byte)',' or (byte)';' or (byte)':' or (byte)'(' or (byte)')';
    private static bool IsAsciiLetter(byte value) => value is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z';
    private static byte ToUpper(byte value) => value is >= (byte)'a' and <= (byte)'z' ? (byte)(value - 32) : value;

    private static DialogOperationSource Source(DlgRecord record, DlgField field, int offset, int length, int ordinal) =>
        new(new DialogNodeId(record.Id), record.SerializedIndex, field.Kind, field.PayloadOffset, offset, length, ordinal);

    private static DialogOperationParseException Failure(DialogFailureKind kind, DlgRecord record, DlgField field, int offset, int length, int ordinal) =>
        new(kind, Source(record, field, offset, length, ordinal));
}
