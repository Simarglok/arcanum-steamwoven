namespace Arcanum.World;

/// <summary>
/// ARC-WORLD-4184 (ledger FG6, FG9, FG13, GT139): whom the AI gate (0x4A8570) sees as the hero's conversation partner (0x4C1110). Only an open dialog holds its
/// speaker. A barter or an item service opened from a dialog leaves the dialog mode first (0x551A80(0)), whose end 0x5678D0 clears the partner, and one opened
/// from the follower's portrait has no dialog at all; nothing else in the window's open or close sets a partner or any AI hold. So in the original (and, by
/// the owner's decision of 2026-12-20, in both rule modes) the merchant of an open barter or item service is free: it keeps its heartbeat and goals, and the
/// window stays usable at any distance and over a dead merchant.
/// </summary>
public static class AreaAiPartnerRules
{
    /// <summary>The partner's entity: the open dialog's speaker (or the NPC of a talk accepted in this pump, <see cref="AreaDialogFlow.AcceptedPartner"/>), or null (a barter or an item service holds nobody).</summary>
    public static string? Partner(string? dialogSpeaker) => dialogSpeaker;
}
