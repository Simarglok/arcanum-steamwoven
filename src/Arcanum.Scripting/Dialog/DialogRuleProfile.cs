namespace Arcanum.Scripting.Dialog;

/// <summary>
/// The dialog switches of the two rule modes (owner decision D8, contract docs/world/rule-modes.md). Each switch is a behaviour of
/// the original 1.0.7.4 executable confirmed in the verification ledger; the original's behaviour is the <c>true</c> value.
/// </summary>
public sealed record DialogRuleProfile
{
    /// <summary>Stable setting name, <c>steamwoven</c> or <c>original</c>. A profile changed with <c>with</c> is a custom
    /// mix and should get its own name.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// GD-A1 (ARC-WORLD-058, 0x4D4550 with the generators 0x418480, 0x4185F0, 0x418780): a generated line is the first number of
    /// its range plus a random offset below the count of entries stored from it, so in a block with a gap it can be a missing
    /// number, shown as the original's missing-line message (here a project-worded text with the number and file), and the block's last entries are never said; without the
    /// first entry the count is 0. Steamwoven picks uniformly among the entries stored in the range and says nothing when there
    /// is none (owner decision 2026-10-21).
    /// </summary>
    public bool GeneratedLinePickSpansGaps { get; init; }

    /// <summary>
    /// GM3 (ARC-DEV-179, <c>$$ −n</c>, 0x415BA0 case 0 with the transfer 0x464830): the action moves the PC's gold to the NPC in one call that does
    /// nothing when the PC holds less than the whole amount, yet it lowers the amount still owed by the PC's whole gold before the followers are
    /// asked, and asks each follower the same way for what is left. So a PC with less than the debt keeps all its gold and the NPC gets only what
    /// the followers pay (the debt less the PC's gold): a hole that lets the PC off; and a payer with no gold stack at all is not refused but credits the NPC the whole
    /// amount owed from nothing. Steamwoven makes each payer pay the lesser of its gold and what is owed, in the same order, a payer without gold nothing.
    /// </summary>
    public bool ShortPayerPaysNothing { get; init; }

    /// <summary>
    /// No function of the talk asks what kind of creature the NPC is, so the hero walks up to an animal without a dialog script and it says the generic greeting,
    /// a sentence of a person. In Steamwoven such an animal (critter flag 0x8) is no talk target: the click walks on the ground as beside it. Doubtful behaviour (owner rule 2026-12-27): an animal does not speak.
    /// </summary>
    public bool AnimalsGreetInWords { get; init; }

    /// <summary>
    /// R6729-3 (0x567460, 0x4AD800, 0x424070): a talk a script asks for is refused silently while the NPC still has its combat focus or flees, while a run of priority 3 (a blow, a spell, a door it opens) does not yield, or while
    /// the hero may not leave combat mode, and nothing asks again: a script that asks once loses its talk to the moment. Doc Roberts' payment after the Shrouded Hills robbery is asked for while he still has the last robber as
    /// his focus. In Steamwoven the talk waits until the reason is gone (<c>AreaWaitingTalks</c>). Doubtful behaviour (owner rule 2026-12-27): a quest's talk should not hang on the timing of one blow.
    /// </summary>
    public bool RefusedScriptTalkIsLost { get; init; }

    /// <summary>
    /// R6905-1 (0x568430, 0x568540): a bark that is refused is displayed as an empty text all the same, so the bubble its speaker has goes, the line of the open dialog too, while the replies stay.
    /// In Steamwoven the bubble stays. Doubtful behaviour (owner rule 2026-12-27): nothing was said, and the player still has to read the line to answer.
    /// </summary>
    public bool RefusedBarkBlanksBubble { get; init; }

    /// <summary>Recorded fixes; the default setting.</summary>
    public static readonly DialogRuleProfile Steamwoven = new() { Name = "steamwoven" };

    /// <summary>The retail behaviour.</summary>
    public static readonly DialogRuleProfile Original = new() { Name = "original", GeneratedLinePickSpansGaps = true, ShortPayerPaysNothing = true, AnimalsGreetInWords = true, RefusedScriptTalkIsLost = true, RefusedBarkBlanksBubble = true };

    /// <summary>Both settings, default first.</summary>
    public static IReadOnlyList<DialogRuleProfile> All { get; } = new[] { Steamwoven, Original };

    /// <summary>The setting with this name, or null when there is none.</summary>
    public static DialogRuleProfile? FromName(string? name) => All.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
}
