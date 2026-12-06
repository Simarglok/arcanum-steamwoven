namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-4183 (ledger FG6, FG9): whom the AI gate (0x4A8570) sees as the hero's conversation partner (0x4C1110). A dialog holds its speaker. A barter
/// opened from a dialog leaves the dialog mode first (0x551A80, 0x5678D0), whose end clears the partner, and one opened from the follower's portrait has no
/// dialog at all, so in the original no barter holds a partner (FG6). The port keeps the merchant hold of a merchant's barter for now (a known slip, found
/// need filed); a follower's exchange window holds nobody, so the follower wields what it is given while the window is open, and the window shows it.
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
