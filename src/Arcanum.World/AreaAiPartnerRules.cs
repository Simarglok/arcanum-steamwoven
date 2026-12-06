namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-4183 (ledger FG6, FG9): whom the AI gate (0x4A8570) sees as the hero's conversation partner (0x4C1110). A dialog holds its speaker and a
/// merchant's barter holds the merchant (the dialog is suspended under it with the partner kept, GT139). The exchange window of a follower holds nobody:
/// from a dialog it first leaves the dialog mode, whose end clears the partner (0x551A80, 0x5678D0), and from the follower's portrait there is no dialog at
/// all. No other test of the gate reads a window, so the follower puts on a received item while that window is open, and the window shows it.
/// </summary>
public static class AreaAiPartnerRules
{
    /// <summary>The partner's entity, or null.</summary>
    public static string? Partner(string? dialogSpeaker, string? barterMerchant, bool barterWithFollower, string? serviceMerchant)
    {
        if (barterMerchant is not null && barterWithFollower) return null;
        return dialogSpeaker ?? barterMerchant ?? serviceMerchant;
    }
}
