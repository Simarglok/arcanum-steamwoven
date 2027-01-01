using System.Security.Cryptography;

namespace Arcanum.Data.Fixes;

/// <summary>
/// The data-fix switches of the two rule modes (owner decision D8, contract docs/world/rule-modes.md; mechanism
/// docs/formats/data-fixes.md). Each switch is a defect in the installed game data that makes the 1.0.7.4 game lose
/// content, confirmed in the verification ledger with a fix recorded by ARC-DATA-022 under decision D2; the original's
/// behaviour is the <c>true</c> value.
/// </summary>
public sealed record DataFixProfile
{
    /// <summary>Stable setting name, <c>steamwoven</c> or <c>original</c>. A profile changed with <c>with</c> is a custom
    /// mix and should get its own name.</summary>
    public required string Name { get; init; }

    /// <summary>DF1: four stone-examination dialogs hold one record without its effects field, so the game opens no
    /// file and the print line shows nothing. Steamwoven completes the record with an empty effects field.</summary>
    public bool StoneExamineTextLost { get; init; }

    /// <summary>DF2: an NPC line whose effects are written in its response field (an NPC line's response is never
    /// read), so the game never applies them. Steamwoven moves them to the effects field.</summary>
    public bool NpcLineEffectsInResponseLost { get; init; }

    /// <summary>DF3: a player reply whose final-line action (<c>fl N</c>) is written in its response field, which
    /// <c>atoi</c> reads as 0, so the reply ends the talk without the final line. Steamwoven appends it to the effects.</summary>
    public bool ReplyFinalLineInResponseLost { get; init; }

    /// <summary>MP7 (ARC-DATA-037, owner decision 2026-10-20): a <c>map.patch</c> line <c>script N 0</c> attaches nothing, since
    /// script 0 names no file, so it cannot clear the attachment it evidently means to clear (five installed lines: the dialog
    /// slot of four Iron Clan HQ NPCs and one in the Ashbury underground). Steamwoven clears the slot.</summary>
    public bool MapPatchScriptZeroIgnored { get; init; }

    /// <summary>DF4 (ARC-MAGIC-012, decided 2026-10-21): a spell component line that repeats <c>Dmg_Flags:</c> (record 221's Damage
    /// component in the installed data) loses the repeated value, since the original reads each key once. Steamwoven reads the
    /// repeated values and ORs them in. Under the original's damage rules the restored <c>Scaled</c> changes nothing for record 221
    /// (a full death hit with a 0–0 range).</summary>
    public bool RepeatedDamageFlagsLost { get; init; }

    /// <summary>DF5 (ARC-SCRIPT-3787, owner decision 2026-12-03, ledger TZ30): item prototype 6050's wield-on script adds an effect, but its wield-off
    /// slot holds a bow's miss script (30077) that removes nothing and now and then damages the wearer, so the effect stays and adds up with every wear.
    /// Steamwoven leaves that slot empty (no damage) and takes the effect off with the item (<see cref="ItemWieldOffFix"/>).</summary>
    public bool ItemWieldOffEffectsStay { get; init; }

    /// <summary>DF11 (ARC-SCRIPT-6935, ledger R6935): the replies that ask the raised Magnus and Raven back write local flag 1 (one of Raven's writes 0 into it), while their scripts ask for flag 30, so each talk after a refusal begins
    /// with the first thanks. Steamwoven has the replies set flag 30, as those of the other companions do.</summary>
    public bool RaisedCompanionRefusalForgotten { get; init; }

    /// <summary>DF13 (ARC-SCRIPT-6961, ledger R6942-4): while a test for a mastery in Tulla is pending, a master whose offer was left unanswered offers a second one and gives its medallion; the end of the test then counts both and the mastery
    /// goes to the lower college. In Steamwoven no master offers a test while one is pending (<see cref="MasteryTestFix"/>).</summary>
    public bool SecondMasteryTestWhilePending { get; init; }

    /// <summary>DF14 (ARC-SCRIPT-7001, ledger R6942-7): a hero who lost the medallion of a pending test in Tulla never gets it again, and the way to the mastery is closed. In Steamwoven the master who set the test gives one again to a hero
    /// who has none, himself or with a follower (<see cref="MasteryTestFix"/>).</summary>
    public bool LostTestMedallionStaysLost { get; init; }

    /// <summary>Recorded fixes; the default setting.</summary>
    public static readonly DataFixProfile Steamwoven = new() { Name = "steamwoven" };

    /// <summary>The retail data as the game reads it.</summary>
    public static readonly DataFixProfile Original = new()
    {
        Name = "original", StoneExamineTextLost = true, NpcLineEffectsInResponseLost = true, ReplyFinalLineInResponseLost = true,
        MapPatchScriptZeroIgnored = true, RepeatedDamageFlagsLost = true, ItemWieldOffEffectsStay = true, RaisedCompanionRefusalForgotten = true, SecondMasteryTestWhilePending = true, LostTestMedallionStaysLost = true,
    };

    /// <summary>Both settings, default first.</summary>
    public static IReadOnlyList<DataFixProfile> All { get; } = new[] { Steamwoven, Original };

    /// <summary>The ledger rows this profile has a switch for.</summary>
    public static IReadOnlySet<string> Rows { get; } = new HashSet<string>(StringComparer.Ordinal) { "DF1", "DF2", "DF3", "DF4", "DF5", "DF11", MasteryTestFix.PendingRow, MasteryTestFix.LostRow, "MP7" };

    /// <summary>The rows fixed in both rule modes without a switch: a technical bug (owner rule 2026-10-28) or an owner decision for that row. DF6 (ARC-SCRIPT-5426): the response of
    /// reply 66 of dialog 1718 names a Player record, one past the NPC line its twin names, so the talk after the refused expert teacher has no NPC line.
    /// DF7 (ARC-SCRIPT-5437, owner decision 2026-12-23): reply 294 of dialog 1605 joins with <c>jo 300</c>, one operand short, so the join names no node and the NPC's acceptance, record 300, is never said.
    /// DF8 (ARC-TECHNOLOGY-6774, owner decision 2026-12-30): schematic 5040 makes a dead twin of the working Medical Arachnid (<see cref="SchematicProductFix"/>).
    /// DF9 and DF10 (ARC-TECHNOLOGY-6636, the same decision): schematic 5050 makes that twin too instead of the Illuminated Decoy, and no stock list holds its paper (<see cref="InventoryStockFix"/>).
    /// DF12 (ARC-SCRIPT-6942, owner decision 2027-01-01): the masters of the colleges offer the test of the mastery without the five spells it needs (<see cref="MasteryTestFix"/>).</summary>
    public static IReadOnlySet<string> BothModesRows { get; } = new HashSet<string>(StringComparer.Ordinal) { "DF6", "DF7", MasteryTestFix.Row, SchematicProductFix.MedicalArachnidRow, SchematicProductFix.IlluminatedDecoyRow, InventoryStockFix.IlluminatedDecoyPaperRow };

    /// <summary>The rows whose fixes are DLG catalogue entries (MP7 is applied by the map patch, not by a catalogue entry).</summary>
    public static IReadOnlySet<string> DialogRows { get; } = new HashSet<string>(StringComparer.Ordinal) { "DF1", "DF2", "DF3", "DF6", "DF7", "DF11", MasteryTestFix.Row, MasteryTestFix.PendingRow, MasteryTestFix.LostRow };

    /// <summary>Whether the fixes of a ledger row apply under this profile (a row of <see cref="BothModesRows"/> under every one); an unknown row never does.</summary>
    public bool Applies(string ledgerId) => ledgerId switch
    {
        "DF1" => !StoneExamineTextLost,
        "DF2" => !NpcLineEffectsInResponseLost,
        "DF3" => !ReplyFinalLineInResponseLost,
        "MP7" => !MapPatchScriptZeroIgnored,
        "DF4" => !RepeatedDamageFlagsLost,
        "DF5" => !ItemWieldOffEffectsStay,
        "DF11" => !RaisedCompanionRefusalForgotten,
        MasteryTestFix.PendingRow => !SecondMasteryTestWhilePending,
        MasteryTestFix.LostRow => !LostTestMedallionStaysLost,
        _ => BothModesRows.Contains(ledgerId),
    };
}

/// <summary>
/// DF5 (ARC-SCRIPT-3787): the one installed item whose wield-off slot holds a script that does not undo its wield-on. The numbers are the
/// installed prototype, script and effect numbers (no game text). Under the fix the slot is empty and each wear's <see cref="EffectCount"/>
/// entries of <see cref="Effect"/> leave the hero's list at the take-off.
/// </summary>
public static class ItemWieldOffFix
{
    public const int Prototype = 6050;
    public const int WieldOffScript = 30077;
    public const int Effect = 222;
    /// <summary>Entries one wear adds (read on the installed data by the real-data test).</summary>
    public const int EffectCount = 2;
}

/// <summary>How a DLG fix edits its file. Operations name fields, never carry game text.</summary>
public enum DlgFixOperation
{
    /// <summary>The file's only record lacks its last (effects) field: an empty field is appended.</summary>
    CompleteLastRecord,
    /// <summary>The record's response field holds an action list: it is moved to the end of the effects field
    /// (after <c>", "</c> when that field is not empty) and the response field is left empty.</summary>
    MoveResponseToActions,
    /// <summary>A player reply's response names a Player record: it is lowered by one, to the NPC record there.</summary>
    LowerResponseToNpcRecord,
    /// <summary>A player reply's whole action is <c>jo n</c>, where n names an NPC record: it becomes <c>jo 1 n</c>. The original reads n as the first operand, and any but 0 forces
    /// the join (ledger DFJ1), so the join stays the forced one and only gets its node.</summary>
    NameJoinNode,
    /// <summary>A player reply's action begins with <c>lf1 1,</c> or with <c>lf 1,</c>, which lacks its second operand: it begins with <c>lf30 1,</c> then, the flag the script of the raised companions asks for.</summary>
    SetAskedFlag,
    /// <summary>The player replies that lead to the NPC record named ask for the five spells of the fix's college (<see cref="MasteryTestFix"/>).</summary>
    AskFiveSpells,
    /// <summary>The player replies that lead to the NPC record named ask that no test for a mastery is pending (<see cref="MasteryTestFix"/>).</summary>
    AskNoPendingTest,
    /// <summary>The NPC record named, which does nothing, hands over the medallion of the fix's college (<see cref="MasteryTestFix"/>).</summary>
    GiveMedallionAgain,
}

/// <summary>One fix: the file it was written for (content-stack key and SHA-256 of that exact copy), the operation, the
/// record it edits (every operation but <see cref="DlgFixOperation.CompleteLastRecord"/>) and its ledger row, which says in which modes it applies.</summary>
public sealed record DlgDataFix(string LedgerId, string Path, string Sha256, DlgFixOperation Operation, int RecordId = 0)
{
    /// <summary>The college of <see cref="DlgFixOperation.AskFiveSpells"/> and <see cref="DlgFixOperation.GiveMedallionAgain"/>.</summary>
    public int College { get; init; }
}

public enum DlgFixOutcome { Applied, Refused }

/// <summary>What a fix did: <see cref="DlgFixOutcome.Refused"/> when the file did not have the defect the fix expects
/// (the bytes are then left as they were).</summary>
public sealed record DlgFixAttempt(DlgDataFix Fix, DlgFixOutcome Outcome);

/// <summary>The bytes after the fixes, and every fix that matched the file.</summary>
public sealed record DlgFixResult(byte[] Bytes, IReadOnlyList<DlgFixAttempt> Attempts)
{
    public IEnumerable<DlgDataFix> Applied => Attempts.Where(a => a.Outcome == DlgFixOutcome.Applied).Select(a => a.Fix);
}

/// <summary>
/// A catalogue of DLG data fixes (ARC-DATA-022). A fix applies only to the copy it was written for: the path and the
/// SHA-256 of the file as read must both match, so a changed file, a patch or a mod is never edited. The fixes of a file
/// are matched against its unedited digest and applied in catalogue order; each checks the defect it expects first.
/// </summary>
public sealed class DlgDataFixCatalogue
{
    private readonly ILookup<string, DlgDataFix> _byPath;

    public DlgDataFixCatalogue(IEnumerable<DlgDataFix> fixes)
    {
        ArgumentNullException.ThrowIfNull(fixes);
        var list = fixes.ToArray();
        foreach (var fix in list)
        {
            ArgumentNullException.ThrowIfNull(fix);
            if (fix.LedgerId is null || !DataFixProfile.DialogRows.Contains(fix.LedgerId))
                throw new ArgumentException($"Fix {fix.LedgerId} names no ledger row of a dialog fix.", nameof(fixes));
            if (fix.Path is null || fix.Sha256 is null) throw new ArgumentException($"Fix {fix.LedgerId} lacks its path or digest.", nameof(fixes));
            if (Content.ContentStack.NormalizeQuery(fix.Path) != fix.Path)
                throw new ArgumentException($"Fix path {fix.Path} is not a normalized content-stack key.", nameof(fixes));
            if (fix.Sha256.Length != 64 || fix.Sha256.Any(c => c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f'))))
                throw new ArgumentException($"Fix {fix.LedgerId} {fix.Path}: the digest must be 64 lower-case hex digits.", nameof(fixes));
            if (!Enum.IsDefined(fix.Operation) || (fix.Operation != DlgFixOperation.CompleteLastRecord) != (fix.RecordId != 0))
                throw new ArgumentException($"Fix {fix.LedgerId} {fix.Path}: a record is named exactly when the operation edits one.", nameof(fixes));
            if (fix.Operation is DlgFixOperation.AskFiveSpells or DlgFixOperation.GiveMedallionAgain ? fix.College is < 0 or >= MasteryTestFix.Colleges : fix.College != 0)
                throw new ArgumentException($"Fix {fix.LedgerId} {fix.Path}: a college is named exactly when the operation needs one.", nameof(fixes));
        }
        if (list.Distinct().Count() != list.Length) throw new ArgumentException("A fix is listed twice.", nameof(fixes));
        Fixes = Array.AsReadOnly(list);
        _byPath = list.ToLookup(fix => fix.Path, StringComparer.Ordinal);
    }

    public IReadOnlyList<DlgDataFix> Fixes { get; }

    /// <summary>The fixes for the installed 1.0.7.4 game (module Arcanum), checked by ARC-DATA-022's real-data test.</summary>
    public static DlgDataFixCatalogue Installed { get; } = new(
    [
        new("DF1", "dlg/03042blue_stone_exa.dlg", "c41151dbcbe4aa8567eacb522fc9ce515b31afe1522c4cd786213536e42d0b1b", DlgFixOperation.CompleteLastRecord),
        new("DF1", "dlg/03043red_stone_exa.dlg", "e07c657070951a33920d2091fe1bd7ad103c96e3db64c5ace2931d56ee1eb376", DlgFixOperation.CompleteLastRecord),
        new("DF1", "dlg/03044green_stone_exa.dlg", "57affa83a428d7885d31f18a7ced00b2af2c2f182e27a4880bdf75130278448d", DlgFixOperation.CompleteLastRecord),
        new("DF1", "dlg/03045yellow_stone_exa.dlg", "4bf7f4be804f6a885d22128d9902db20ad85c65de316aff757451ead188dcc7f", DlgFixOperation.CompleteLastRecord),
        new("DF2", "dlg/01306benjamin_gershwin.dlg", "d4f2fa3aac3ce797a97902660bcb8f67b8628b4f8ce8d5cf975c8ca90fabde89", DlgFixOperation.MoveResponseToActions, 315),
        new("DF3", "dlg/01009mayor_blackroot.dlg", "fc3acfae557c1de492d63de44aae066fac9d8542b50cfc49785a7d06120eee43", DlgFixOperation.MoveResponseToActions, 361),
        new("DF6", "dlg/01718theo_brightstart.dlg", "32494da8dd0e0727ba665d3c5c0dc13c1add2f57a221732a19d063d8ab5499a0", DlgFixOperation.LowerResponseToNpcRecord, 66),
        new("DF7", "dlg/01605gar.dlg", "d911b1b01d8e0d4f0b857a1ae98ac4a3271138b35c39ab862853deb852110c7c", DlgFixOperation.NameJoinNode, 294),
        .. new[] { 2, 3, 8, 9 }.Select(reply => new DlgDataFix("DF11", "dlg/01869magnus_ressurect.dlg", "3c8aed59637dacccc254985033b971f324ea88840040d5fc3830867d792677e8", DlgFixOperation.SetAskedFlag, reply)),
        .. new[] { 2, 3, 8, 9 }.Select(reply => new DlgDataFix("DF11", "dlg/01874raven _resurrect.dlg", "5807fd1d88fb6dcd910818035dbaeda2e62fb88b930f2d27b8b3f21825caa693", DlgFixOperation.SetAskedFlag, reply)),
        .. MasteryTestFix.Fixes,
    ]);

    /// <summary>Applies the fixes the profile enables to one file read through the content stack; a file no fix names
    /// comes back as it was (the same array).</summary>
    public DlgFixResult Apply(string path, byte[] bytes, DataFixProfile profile)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(profile);
        var candidates = _byPath[path].Where(fix => profile.Applies(fix.LedgerId)).ToArray();
        if (candidates.Length == 0) return new(bytes, Array.Empty<DlgFixAttempt>());
        var digest = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var attempts = new List<DlgFixAttempt>();
        var current = bytes;
        foreach (var fix in candidates.Where(fix => fix.Sha256 == digest))
        {
            var edited = fix.Operation switch
            {
                DlgFixOperation.CompleteLastRecord => CompleteLastRecord(current),
                DlgFixOperation.MoveResponseToActions => MoveResponseToActions(current, fix.RecordId),
                DlgFixOperation.LowerResponseToNpcRecord => LowerResponseToNpcRecord(current, fix.RecordId),
                DlgFixOperation.AskFiveSpells => TryRead(current) is { } document && MasteryTestFix.AskFiveSpells(current, document, fix.RecordId, fix.College) is { } asked
                    && TryRead(asked) is { } after && after.Records.Count == document.Records.Count && after.StopReason == document.StopReason ? asked : null,
                DlgFixOperation.AskNoPendingTest => TryRead(current) is { } document && MasteryTestFix.AskNoPendingTest(current, document, fix.RecordId) is { } asked
                    && TryRead(asked) is { } after && after.Records.Count == document.Records.Count && after.StopReason == document.StopReason ? asked : null,
                DlgFixOperation.GiveMedallionAgain => TryRead(current) is { } document && MasteryTestFix.GiveMedallionAgain(current, document, fix.RecordId, fix.College) is { } given
                    && TryRead(given) is { } after && after.Records.Count == document.Records.Count && after.StopReason == document.StopReason ? given : null,
                DlgFixOperation.NameJoinNode => NameJoinNode(current, fix.RecordId),
                _ => SetAskedFlag(current, fix.RecordId),
            };
            attempts.Add(new(fix, edited is null ? DlgFixOutcome.Refused : DlgFixOutcome.Applied));
            current = edited ?? current;
        }
        return new(current, attempts.AsReadOnly());
    }

    private static readonly DlgReaderOptions Original = new() { Mode = DlgReadMode.Original };

    private static DlgDocument? TryRead(byte[] bytes)
    {
        try { return DlgReader.Read(bytes, Original); }
        catch (DlgException) { return null; }
    }

    // The defect: no record read, the read ended inside the first record. The fix must yield exactly one record whose
    // effects field is the empty one appended (an unterminated field before it would swallow the brace).
    private static byte[]? CompleteLastRecord(byte[] bytes)
    {
        if (TryRead(bytes) is not { Records.Count: 0, StopReason: DlgStopReason.IncompleteRecord }) return null;
        var edited = bytes.Concat("{}"u8.ToArray()).ToArray();
        return TryRead(edited) is { Records.Count: 1, StopReason: DlgStopReason.EndOfInput } after && after.Records[0].Action.Length == 0 ? edited : null;
    }

    // The defect: one record with this id, whose response field starts (after white space) with a letter, so the game's
    // atoi reads it as 0. A response with leading digits is a real jump and is never moved.
    private static byte[]? MoveResponseToActions(byte[] bytes, int recordId)
    {
        if (TryRead(bytes) is not { } document || document.Records.Count(r => r.Id == recordId) != 1) return null;
        var record = document.Records.Single(r => r.Id == recordId);
        var response = record.Response; var actions = record.Action;
        var text = response.Bytes.ToArray();
        var trimmed = System.Text.Encoding.Latin1.GetString(text).TrimStart(' ', '\t', '\r', '\n', '\v', '\f');
        if (trimmed.Length == 0 || !char.IsAsciiLetter(trimmed[0])) return null;
        var separator = actions.Length > 0 ? ", "u8.ToArray() : Array.Empty<byte>();
        var actionsEnd = actions.PayloadOffset + actions.Length;
        var edited = bytes[..response.PayloadOffset].Concat(bytes[(response.PayloadOffset + response.Length)..actionsEnd])
            .Concat(separator).Concat(text).Concat(bytes[actionsEnd..]).ToArray();
        // The edit keeps every record and its order.
        return TryRead(edited) is { } after && after.Records.Count == document.Records.Count && after.StopReason == document.StopReason ? edited : null;
    }

    // The defect: one player reply with this id, whose response is a plain number that names a Player record while the number before it names an NPC record.
    private static byte[]? LowerResponseToNpcRecord(byte[] bytes, int recordId)
    {
        if (TryRead(bytes) is not { } document || document.Records.Count(r => r.Id == recordId) != 1) return null;
        var record = document.Records.Single(r => r.Id == recordId);
        var response = record.Response;
        if (record.Role != DlgRecordRole.Player || record.ResponseValue is not { } value || value <= 1
            || System.Text.Encoding.Latin1.GetString(response.Bytes.ToArray()) != value.ToString(System.Globalization.CultureInfo.InvariantCulture)
            || !document.TryGetRecord(value, out var named) || named!.Role != DlgRecordRole.Player
            || !document.TryGetRecord(value - 1, out var before) || before!.Role != DlgRecordRole.Npc) return null;
        var text = System.Text.Encoding.Latin1.GetBytes((value - 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
        var edited = bytes[..response.PayloadOffset].Concat(text).Concat(bytes[(response.PayloadOffset + response.Length)..]).ToArray();
        return TryRead(edited) is { } after && after.Records.Count == document.Records.Count && after.StopReason == document.StopReason ? edited : null;
    }

    // The defect: one player reply with this id, whose whole action is "jo" and one plain number that names an NPC record.
    private static byte[]? NameJoinNode(byte[] bytes, int recordId)
    {
        if (TryRead(bytes) is not { } document || document.Records.Count(r => r.Id == recordId) != 1) return null;
        var record = document.Records.Single(r => r.Id == recordId);
        var text = System.Text.Encoding.Latin1.GetString(record.Action.Bytes.ToArray());
        if (record.Role != DlgRecordRole.Player || !text.StartsWith("jo ", StringComparison.Ordinal)
            || !int.TryParse(text.AsSpan(3), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var node) || node <= 0
            || !document.TryGetRecord(node, out var named) || named!.Role != DlgRecordRole.Npc) return null;
        var operand = record.Action.PayloadOffset + "jo ".Length;
        var edited = bytes[..operand].Concat("1 "u8.ToArray()).Concat(bytes[operand..]).ToArray();
        return TryRead(edited) is { } after && after.Records.Count == document.Records.Count && after.StopReason == document.StopReason ? edited : null;
    }

    // The defect: one player reply with this id, whose action begins with the flag 1 of the living companion's dialog, with its value or without.
    private static byte[]? SetAskedFlag(byte[] bytes, int recordId)
    {
        if (TryRead(bytes) is not { } document || document.Records.Count(r => r.Id == recordId) != 1) return null;
        var record = document.Records.Single(r => r.Id == recordId);
        var text = System.Text.Encoding.Latin1.GetString(record.Action.Bytes.ToArray());
        if (record.Role != DlgRecordRole.Player || new[] { "lf1 1,", "lf 1," }.FirstOrDefault(head => text.StartsWith(head, StringComparison.Ordinal)) is not { } slip) return null;
        var action = record.Action.PayloadOffset;
        var edited = bytes[..action].Concat("lf30 1,"u8.ToArray()).Concat(bytes[(action + slip.Length)..]).ToArray();
        return TryRead(edited) is { } after && after.Records.Count == document.Records.Count && after.StopReason == document.StopReason ? edited : null;
    }
}
