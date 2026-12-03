using Arcanum.Data.Characters;
using Arcanum.Data.Messages;
using Arcanum.Session;

namespace Arcanum.World;

/// <summary>
/// ARC-UI-3873: the message-window entry of a blessing or curse the hero received (0x4C42F0, 0x4C3E40, drawn by 0x5529C0 cases 2 and 3; ledger BC7):
/// the title is line 1000 of <c>mes\gamebless.mes</c> or <c>mes\gamecurse.mes</c>, the body that table's line <c>number × 10 + 2</c>, both as they
/// stand. The type gives the icon (interface art 441 or 440) and the sound (3002 or 3003). A number below 50 or a missing line leaves the body empty;
/// without line 1000 the title is the project's label (the original shows its "missing line" text, which no installed table reaches). Godot-free.
/// </summary>
public static class AreaBlessingMessages
{
    public static AreaMessageEntry Entry(SessionBlessingReceipt receipt, LogbookTexts texts)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        ArgumentNullException.ThrowIfNull(texts);
        var curse = receipt.Kind == SessionBlessingKind.Curse;
        var table = curse ? texts.Curses : texts.Blessings;
        var body = receipt.Number is >= BlessingRules.FirstNumber and <= (int.MaxValue - BlessingRules.DescriptionField) / BlessingRules.Bank
            ? Text(table, receipt.Number * BlessingRules.Bank + BlessingRules.DescriptionField) : null;
        return new(curse ? AreaMessageKind.Curse : AreaMessageKind.Blessing,
            Text(table, BlessingRules.ReceivedMessage) ?? (curse ? "You have been cursed" : "You have been blessed"), Detail: body ?? "");
    }

    private static string? Text(MesFile? table, int number)
    {
        if (table?.Find(number) is not { } message) return null;
        var decoded = MesText.Decode(message, AreaHoverIndex.TextProfile);
        return decoded.Status == MesDecodeStatus.Decoded ? decoded.Text : null;
    }
}
