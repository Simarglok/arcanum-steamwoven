namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-4183 (ledger FG6, FG9): whom the AI gate (0x4A8570) sees as the hero's conversation partner (0x4C1110). A dialog holds its speaker. A barter
/// opened from a dialog leaves the dialog mode first (0x551A80, 0x5678D0), whose end clears the partner, and one opened from the follower's portrait has no
/// dialog at all, so in the original no barter holds a partner (FG6, GT139; ARC-WORLD-4184). Original mode follows it
/// (<c>DialogRuleProfile.BarterHoldsNoPartner</c>); Steamwoven keeps the merchant of a merchant's barter held while the window is open. A follower's exchange window holds nobody, so the follower wields what it is given while the window is open, and the window shows it.
/// </summary>
public static class AreaAiPartnerRules
{
    /// <summary>The partner's entity, or null.</summary>
    public static string? Partner(string? dialogSpeaker, string? barterMerchant, bool barterWithFollower, string? serviceMerchant, bool barterHoldsNoPartner = false)
    {
        if (barterHoldsNoPartner) barterMerchant = null;
        if (barterMerchant is not null && barterWithFollower) return null;
        return dialogSpeaker ?? barterMerchant ?? serviceMerchant;
    }
}
